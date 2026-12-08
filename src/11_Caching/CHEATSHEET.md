# Caching — Sổ tay tra cứu (Mục 11)

> Ôn nhanh: lý thuyết ngắn, cú pháp, ví dụ, sơ đồ. Bài học chi tiết và thực hành: [README.md](README.md).
>
> Phiên bản: .NET 10, `Microsoft.Extensions.Caching.Memory`, `Microsoft.Extensions.Caching.StackExchangeRedis` 10.0.14, `Microsoft.Extensions.Caching.Hybrid`, Redis 8 (`redis:8-alpine`).

## Mục lục

- [1. Khái niệm cache](#1-khái-niệm-cache)
- [2. Các pattern đọc ghi cache](#2-các-pattern-đọc-ghi-cache)
- [3. IMemoryCache](#3-imemorycache)
- [4. IDistributedCache](#4-idistributedcache)
- [5. HybridCache](#5-hybridcache)
- [6. Output caching và response caching](#6-output-caching-và-response-caching)
- [7. Redis](#7-redis)
- [8. Invalidation và tính nhất quán](#8-invalidation-và-tính-nhất-quán)
- [9. Cache stampede](#9-cache-stampede)
- [10. Ví dụ TicketHub: decorator cache](#10-ví-dụ-tickethub-decorator-cache)
- [11. Chọn loại cache nào](#11-chọn-loại-cache-nào)
- [12. Bẫy hay gặp](#12-bẫy-hay-gặp)
- [13. Câu hỏi phỏng vấn hay gặp](#13-câu-hỏi-phỏng-vấn-hay-gặp)

---

## 1. Khái niệm cache

### 1.1 Cache là gì
Giữ **bản sao kết quả** ở chỗ đọc nhanh hơn nguồn gốc (RAM, Redis) để lần sau khỏi query / tính lại. Đánh đổi: nhanh hơn ↔ dữ liệu có thể **cũ** (stale).

Đáng cache khi đủ cả ba:
- **Đọc nhiều, ghi ít** (trang chủ, danh mục, cấu hình).
- **Tốn công tạo** (query nặng, gọi API ngoài, tính toán).
- **Chấp nhận dữ liệu cũ** một khoảng ngắn. Không cache: số dư tài khoản, tồn kho lúc đặt hàng, kết quả phụ thuộc người xem.

Đo thật (README 3.A): summary 100.000 todo ~17 ms → cache hit ~0,4 ms. Lần gọi **đầu tiên** không nhanh hơn (cache rỗng).

### 1.2 Thuật ngữ

| Thuật ngữ | Nghĩa |
|---|---|
| **Hit / Miss** | Có / không có trong cache. Hit ratio = hit / tổng lượt đọc |
| **TTL** (time to live) | Thời gian sống của một entry |
| **Absolute expiration** | Hết hạn tại một mốc cố định (vd. 60 giây sau khi lưu) |
| **Sliding expiration** | Hết hạn nếu **không ai đọc** trong khoảng X; mỗi lần đọc gia hạn |
| **Eviction** | Cache tự đẩy entry ra khi đầy (LRU, LFU…) |
| **Invalidation** | Chủ động xóa entry khi dữ liệu nguồn đổi |
| **Stale data** | Dữ liệu cũ trong cache, nguồn đã đổi |
| **Cache stampede** | Key hết hạn → nhiều request cùng miss, cùng đập vào DB |
| **Warm-up** | Nạp sẵn cache lúc khởi động để request đầu không chậm |

### 1.3 Các tầng cache trong một hệ web

```mermaid
flowchart LR
    B["Browser cache"] --> CDN["CDN / reverse proxy"]
    CDN --> OC["Output cache - cả response"]
    OC --> APP["App: IMemoryCache / HybridCache"]
    APP --> R["Redis - distributed cache"]
    R --> DB[("Database")]
```

| Tầng | Cache cái gì | Ai điều khiển |
|---|---|---|
| Browser / CDN | Cả response HTTP | Header `Cache-Control` (response caching) |
| Output cache | Cả response, lưu ở server | Middleware `UseOutputCache` |
| In-memory | Object .NET | `IMemoryCache` |
| Distributed | `byte[]` theo key | `IDistributedCache` (Redis) |
| Database | Page / plan cache | DB tự làm |

---

## 2. Các pattern đọc ghi cache

| Pattern | Đọc | Ghi | Ai nói chuyện với DB | Dùng khi |
|---|---|---|---|---|
| **Cache-aside** (lazy loading) | App đọc cache, miss thì đọc DB rồi set | App ghi DB rồi **xóa** key | App | Mặc định trong .NET — phổ biến nhất |
| **Read-through** | App chỉ gọi cache; cache tự load từ DB khi miss | — | Cache (loader) | Thư viện có loader (`GetOrCreateAsync` gần giống) |
| **Write-through** | — | Ghi cache, cache ghi DB **đồng bộ** | Cache | Cần cache luôn khớp DB, chấp nhận ghi chậm |
| **Write-behind** (write-back) | — | Ghi cache, DB được ghi **sau** (bất đồng bộ, gom lô) | Cache / job nền | Ghi rất nhiều (đếm view), chấp nhận mất dữ liệu khi sập |
| **Refresh-ahead** | Làm mới entry **trước** khi hết hạn | — | Cache / job nền | Key nóng, không muốn ai gặp miss |

### 2.1 Cache-aside
App tự lo: đọc cache → miss → DB → set kèm TTL. Ghi: lưu DB → xóa key. Cache sập thì app vẫn đọc DB được.

```mermaid
sequenceDiagram
    participant App
    participant Cache
    participant DB
    App->>Cache: GET key
    alt hit
        Cache-->>App: value
    else miss
        Cache-->>App: null
        App->>DB: SELECT
        DB-->>App: rows
        App->>Cache: SET key value TTL
    end
    Note over App,DB: Ghi - App UPDATE DB, commit, rồi DEL key
```

### 2.2 Read-through
App chỉ thấy cache; cache được cấu hình một loader để tự nạp khi miss. `IMemoryCache.GetOrCreateAsync` / `HybridCache.GetOrCreateAsync` cho cảm giác read-through (factory chính là loader).

```mermaid
sequenceDiagram
    participant App
    participant Cache
    participant DB
    App->>Cache: Get key
    alt miss
        Cache->>DB: loader đọc DB
        DB-->>Cache: rows
        Cache->>Cache: lưu kèm TTL
    end
    Cache-->>App: value
```

### 2.3 Write-through
Mỗi lần ghi đi qua cache, cache ghi DB đồng bộ rồi mới trả. Cache luôn mới nhưng ghi chậm hơn và cache đầy cả dữ liệu ít ai đọc.

```mermaid
sequenceDiagram
    participant App
    participant Cache
    participant DB
    App->>Cache: SET key value
    Cache->>DB: UPDATE
    DB-->>Cache: OK
    Cache-->>App: OK
```

### 2.4 Write-behind
Ghi vào cache rồi trả ngay; một job gom thay đổi ghi DB sau. Ghi rất nhanh, nhưng cache sập trước khi flush là **mất dữ liệu**.

```mermaid
sequenceDiagram
    participant App
    participant Cache
    participant Worker
    participant DB
    App->>Cache: INCR views
    Cache-->>App: OK ngay
    Worker->>Cache: đọc lô thay đổi mỗi 10 giây
    Worker->>DB: UPDATE gom lô
```

---

## 3. IMemoryCache

### 3.1 Đăng ký và đặc điểm
Cache trong **RAM của chính process**, lưu **tham chiếu** object (không serialize) → nhanh nhất, nhưng mỗi instance một bản, restart là mất. `AddControllers()` **không** tự đăng ký.

**Cú pháp**
```csharp
builder.Services.AddMemoryCache();                          // Singleton
builder.Services.AddMemoryCache(o => o.SizeLimit = 1024);   // giới hạn theo "đơn vị" tự quy ước
```

### 3.2 API

| API | Dùng khi |
|---|---|
| `GetOrCreateAsync(key, async entry => ...)` | Hay dùng nhất: có thì trả, không thì chạy factory rồi lưu |
| `TryGetValue(key, out T? value)` | Tự viết luồng đọc → miss → tạo → `Set` |
| `Set(key, value, options)` / `Set(key, value, TimeSpan)` | Ghi |
| `Get<T>(key)` | Đọc, miss → `default` |
| `Remove(key)` | Invalidation |

**Ví dụ — `GetOrCreateAsync`**
```csharp
public async Task<IReadOnlyList<CategorySummary>> GetSummaryAsync()
{
    var list = await _cache.GetOrCreateAsync(CacheKeys.CategorySummary, async entry =>
    {
        entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(60);
        return await _categories.GetSummaryAsync();
    }) ?? [];
    return list.AsReadOnly();   // cache giữ tham chiếu → trả read-only
}
```

**Ví dụ — `TryGetValue` + `Set`**
```csharp
if (_cache.TryGetValue(CacheKeys.CategorySummary, out List<CategorySummary>? cached))
    return cached!;

var list = await _categories.GetSummaryAsync();
_cache.Set(CacheKeys.CategorySummary, list, TimeSpan.FromSeconds(60));
return list;
```

Key đặt ở **một chỗ** để nơi đọc và nơi xóa không lệch:
```csharp
public static class CacheKeys
{
    public const string CategorySummary = "categories:summary";
    public static string Category(int id) => $"categories:{id}";
}
```

### 3.3 Expiration

| Kiểu | Cú pháp | Rủi ro |
|---|---|---|
| Absolute tương đối | `AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(60)` | Dữ liệu cũ tối đa 60 giây |
| Absolute mốc giờ | `AbsoluteExpiration = DateTimeOffset.UtcNow.Date.AddDays(1)` | — |
| Sliding | `SlidingExpiration = TimeSpan.FromMinutes(1)` | Đọc liên tục → **không bao giờ** hết hạn |
| Sliding + absolute | Đặt cả hai | Cách an toàn: absolute làm trần |

```mermaid
stateDiagram-v2
    [*] --> Fresh: Set
    Fresh --> Fresh: đọc trong sliding window - gia hạn
    Fresh --> Expired: hết sliding hoặc chạm absolute
    Fresh --> Removed: Remove hoặc bị eviction
    Expired --> [*]
    Removed --> [*]
```

### 3.4 Options đầy đủ, size limit, eviction

```csharp
var options = new MemoryCacheEntryOptions()
    .SetAbsoluteExpiration(TimeSpan.FromMinutes(5))
    .SetSlidingExpiration(TimeSpan.FromMinutes(1))
    .SetSize(1)                                   // bắt buộc khi có SizeLimit
    .SetPriority(CacheItemPriority.High)          // Low bị đẩy trước; NeverRemove không bị đẩy khi nén
    .RegisterPostEvictionCallback((key, value, reason, state) =>
        Console.WriteLine($"{key} bị xóa: {reason}"));   // Expired, Removed, Capacity...

_cache.Set("greeting", "xin chao", options);
```

- `SizeLimit` **không** có đơn vị: mình tự quy ước (1 entry = 1, hoặc ước lượng KB). Đặt `SizeLimit` mà entry không `SetSize` → `InvalidOperationException: Cache entry must specify a value for Size when SizeLimit is set`.
- Vượt `SizeLimit` → entry mới **không được thêm** và cache nén (compact) bỏ bớt entry ưu tiên thấp / cũ.
- Hết hạn được kiểm tra **lười** (khi đọc) + quét định kỳ (`ExpirationScanFrequency`), không có timer chính xác từng entry.

---

## 4. IDistributedCache

### 4.1 Là gì
Interface chung cho cache **ngoài process** (Redis, SQL Server…): mọi instance đọc / ghi một chỗ, sống qua restart app. Chỉ làm việc với `byte[]` → phải **serialize**. Không có `GetOrCreateAsync`, không có generic `GetAsync<T>`.

**Cú pháp — chọn kho ở composition root**
```csharp
builder.Services.AddDistributedMemoryCache();   // RAM từng process — chỉ dev / test, KHÔNG chia sẻ

builder.Services.AddStackExchangeRedisCache(options =>
{
    options.Configuration = builder.Configuration.GetConnectionString("Redis");   // "localhost:6379"
    options.InstanceName = "tickethub:";                                           // tiền tố mọi key
});
```

| Hàm | Ý nghĩa |
|---|---|
| `GetAsync(key)` | `byte[]?` — **`null` khi miss / hết hạn** |
| `SetAsync(key, bytes, DistributedCacheEntryOptions)` | Lưu kèm absolute / sliding |
| `RemoveAsync(key)` | Xóa — invalidation |
| `RefreshAsync(key)` | Gia hạn sliding, không đọc dữ liệu |
| `GetStringAsync` / `SetStringAsync` | Extension cho `string` UTF-8 |

### 4.2 Cache-aside với IDistributedCache
```csharp
var cached = await _cache.GetAsync(CacheKeys.CategorySummary, ct);
if (cached != null)
    return JsonSerializer.Deserialize<List<CategorySummary>>(cached) ?? [];

var list = await _categories.GetSummaryAsync();
await _cache.SetAsync(CacheKeys.CategorySummary, JsonSerializer.SerializeToUtf8Bytes(list),
    new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(60) }, ct);
return list;
```

### 4.3 Extension generic tự viết
```csharp
public static class DistributedCacheJsonExtensions
{
    public static async Task<T?> GetJsonAsync<T>(this IDistributedCache cache, string key, CancellationToken ct = default)
    {
        var bytes = await cache.GetAsync(key, ct);
        return bytes is null ? default : JsonSerializer.Deserialize<T>(bytes);
    }

    public static Task SetJsonAsync<T>(this IDistributedCache cache, string key, T value,
        DistributedCacheEntryOptions options, CancellationToken ct = default)
        => cache.SetAsync(key, JsonSerializer.SerializeToUtf8Bytes(value), options, ct);
}
```

### 4.4 IMemoryCache vs IDistributedCache

| | `IMemoryCache` | `IDistributedCache` (Redis) |
|---|---|---|
| Nằm ở đâu | RAM từng process | Kho riêng, mọi instance dùng chung |
| Lưu gì | Tham chiếu object | `byte[]` — phải serialize |
| Sửa object lấy ra | Sửa luôn bản trong cache | Không ảnh hưởng (mỗi lần đọc là object mới) |
| API | `GetOrCreateAsync` có sẵn | Tự viết get → miss → query → set |
| Restart app | Mất | Còn |
| Nhiều instance | Mỗi instance một bản, lệch nhau | Một bản chung |
| Tốc độ | Nhanh nhất | Thêm serialize + một lượt mạng |
| Chống stampede | Không | Không |

```mermaid
flowchart LR
    C["Client"] --> LB["Load balancer"]
    LB --> A["Instance A - RAM cache cũ"]
    LB --> B["Instance B - vừa Remove"]
    A --> R[("Redis - một bản chung")]
    B --> R
```
Với `IMemoryCache`, `Remove` ở B không chạm RAM của A → A trả dữ liệu cũ tới hết TTL. Dùng Redis thì cả hai đọc một chỗ.

### 4.5 .NET ghi gì vào Redis
Mỗi entry là một **hash** 3 field + `EXPIRE` (đã soi bằng `MONITOR`):

```text
HMGET  "tickethub:events:detail:6f1c…" "absexp" "sldexp" "data"     ← đọc, miss → nil
HMSET  "tickethub:events:detail:6f1c…" "absexp" "6392…" "sldexp" "-1" "data" "{…}"
EXPIRE "tickethub:events:detail:6f1c…" "300"
```

- Key thật = `InstanceName` + key. `GET` key đó → `WRONGTYPE` (là hash) → dùng `HGETALL`.
- `SetStringAsync` **không** truyền options → không `EXPIRE` → key sống mãi.
- Kết nối **lười**: mở ở request đầu dùng cache. Redis tắt → chờ ~5 s (connect timeout) rồi **500** `RedisConnectionException`; bật lại thì tự nối lại.

---

## 5. HybridCache

### 5.1 Là gì
Thư viện cache mới (.NET 9+, gói `Microsoft.Extensions.Caching.Hybrid`): tầng 1 RAM (L1) + tầng 2 `IDistributedCache` (L2, nếu có đăng ký). Có sẵn `GetOrCreateAsync`, tự serialize, **chống stampede** (cùng key chỉ một factory chạy), xóa theo **tag**.

```mermaid
flowchart LR
    App["GetOrCreateAsync"] --> L1{"L1 RAM có?"}
    L1 -- "có" --> Ret["trả"]
    L1 -- "không" --> L2{"L2 Redis có?"}
    L2 -- "có" --> Fill1["ghi L1"] --> Ret
    L2 -- "không" --> F["factory - DB, một lần cho mỗi key"] --> Fill2["ghi L2 và L1"] --> Ret
```

**Cú pháp**
```csharp
builder.Services.AddStackExchangeRedisCache(o => o.Configuration = "localhost:6379");   // L2 (tùy chọn)
builder.Services.AddHybridCache(options =>
{
    options.DefaultEntryOptions = new HybridCacheEntryOptions
    {
        Expiration = TimeSpan.FromMinutes(5),             // L2
        LocalCacheExpiration = TimeSpan.FromMinutes(1)    // L1
    };
});
```

**Ví dụ**
```csharp
public async Task<EventDetail?> GetDetailAsync(Guid id, CancellationToken ct)
    => await _cache.GetOrCreateAsync(
        $"events:detail:{id}",
        async cancel => await _inner.GetDetailAsync(id, cancel),
        tags: ["events"],
        cancellationToken: ct);

await _cache.RemoveAsync($"events:detail:{id}", ct);   // xóa một key
await _cache.RemoveByTagAsync("events", ct);           // xóa theo tag
```

- L1 của các instance **không** tự đồng bộ: xóa ở instance B thì L1 của A vẫn còn tới hết `LocalCacheExpiration` → để L1 ngắn.

---

## 6. Output caching và response caching

### 6.1 So sánh

| | Response caching | Output caching (.NET 7+) |
|---|---|---|
| Cơ chế | Đặt header `Cache-Control`; middleware cache theo chuẩn HTTP | Server tự lưu cả response, **không** phụ thuộc header client |
| Ai cache | Browser, CDN, proxy (+ middleware) | Server (RAM, hoặc Redis) |
| Client gửi `no-cache` | Bị bỏ qua cache | Vẫn dùng cache |
| Invalidation | Không có (chờ `max-age`) | `EvictByTagAsync(tag)` |
| Chống stampede | Không | Có (resource locking) |
| Dùng khi | Dữ liệu công khai, muốn CDN / browser cache | Cache cả endpoint trong API của mình |

### 6.2 Response caching
```csharp
builder.Services.AddResponseCaching();
app.UseResponseCaching();

[HttpGet]
[ResponseCache(Duration = 60, Location = ResponseCacheLocation.Any, VaryByQueryKeys = ["page"])]
public IActionResult Get(int page) => Ok(page);
// → Cache-Control: public,max-age=60
```

### 6.3 Output caching
```csharp
builder.Services.AddOutputCache(options =>
{
    options.AddPolicy("Events", b => b
        .Expire(TimeSpan.FromMinutes(1))
        .SetVaryByQuery("page", "pageSize")
        .Tag("events"));
});
app.UseOutputCache();   // sau UseCors / UseRouting nếu có

app.MapGet("/api/events", GetEvents).CacheOutput("Events");
app.MapPost("/api/events/{id:guid}/cancel", async (Guid id, IOutputCacheStore store, CancellationToken ct) =>
{
    // ... hủy sự kiện, lưu DB
    await store.EvictByTagAsync("events", ct);
    return Results.NoContent();
});
```
Controller: `[OutputCache(Duration = 30, Tags = ["products"])]`. Mặc định chỉ cache `GET` / `HEAD` trả 200, **không** cache request có `Authorization` hoặc response set cookie.

---

## 7. Redis

### 7.1 Là gì
Server key → value **trong RAM**, nói chuyện qua TCP (cổng **6379**). Lệnh chạy **lần lượt trên một luồng chính** → mỗi lệnh nguyên tử, nhưng một lệnh chậm chặn mọi client. Dùng cho: cache, session, rate limit / bộ đếm, khóa phân tán, hàng đợi đơn giản, pub/sub, bảng xếp hạng. Không phải database chính.

```mermaid
flowchart LR
    A1["TicketHub :5200"] -- "TCP 6379" --> R["Redis process - RAM"]
    A2["TicketHub :5201"] -- "TCP 6379" --> R
    R -. "RDB / AOF" .-> D[("đĩa")]
```

### 7.2 Chạy bằng Docker
```powershell
docker run -d --name tickethub-redis -p 6379:6379 redis:8-alpine
docker exec -it tickethub-redis redis-cli            # phiên tương tác
docker exec -it tickethub-redis redis-cli MONITOR    # xem mọi lệnh app gửi
docker exec tickethub-redis redis-cli -n 15 DBSIZE   # -n: chọn database số 15 (0–15)
```

| Thao tác (không volume) | Key còn không |
|---|---|
| `docker stop` → `docker start` | **Còn** — tắt êm ghi `dump.rdb` vào lớp ghi; TTL đếm tiếp |
| `docker rm -f` → `docker run` mới | **Mất** — lớp ghi mới |

### 7.3 Kiểu dữ liệu

| Kiểu | Giống C# | Dùng khi | Lệnh chính |
|---|---|---|---|
| **string** | `string` / `byte[]` | Giá trị cache, bộ đếm, khóa | `SET` `GET` `INCR` `MGET` |
| **hash** | `Dictionary<string,string>` | Object nhiều field (`IDistributedCache` dùng) | `HSET` `HGET` `HGETALL` `HDEL` |
| **list** | `LinkedList<string>` | Hàng đợi, log gần nhất | `LPUSH` `RPUSH` `LPOP` `RPOP` `LRANGE` |
| **set** | `HashSet<string>` | Tập không trùng, tag | `SADD` `SMEMBERS` `SISMEMBER` `SREM` |
| **sorted set** | `SortedSet` có điểm | Bảng xếp hạng, hàng đợi theo thời gian | `ZADD` `ZRANGE` `ZINCRBY` `ZREM` |

### 7.4 Lệnh redis-cli hay dùng

**Ví dụ** (đã chạy trên Redis 8):
```text
> SET greeting "xin chao" EX 60      # ghi kèm TTL 60 giây
OK
> SET lock:order:1 token NX EX 10    # chỉ ghi nếu chưa có — khóa đơn giản
OK
> SET lock:order:1 token NX EX 10    # lần hai: đã có
(nil)
> INCR counter                       # +1 nguyên tử
(integer) 1
> HSET user:1 name Rock city HN
(integer) 2
> HGETALL user:1
1) "name"  2) "Rock"  3) "city"  4) "HN"
> ZADD top 10 an 30 binh 20 chi
(integer) 3
> ZRANGE top 0 1 REV WITHSCORES      # 2 người điểm cao nhất
1) "binh"  2) "30"  3) "chi"  4) "20"
```

| Lệnh | Làm gì |
|---|---|
| `PING` | → `PONG` |
| `EXISTS k` / `DEL k1 k2` / `TYPE k` | Có không / xóa / kiểu value |
| `EXPIRE k 60` / `PEXPIRE k 500` | Đặt TTL (giây / ms) |
| `TTL k` | Giây còn lại · **-1** không hết hạn · **-2** không tồn tại |
| `PERSIST k` | Bỏ TTL |
| `SCAN 0 MATCH tickethub:* COUNT 100` | Liệt kê từng đợt — trả cursor mới, lặp tới khi cursor = `0` |
| `KEYS pattern` | Liệt kê một lèo — **chỉ dev** |
| `DBSIZE` / `INFO memory` | Số key / dùng bao nhiêu RAM |
| `FLUSHDB` | Xóa mọi key database hiện tại — **cẩn thận** |
| `PUBLISH ch msg` / `SUBSCRIBE ch` | Pub/sub |
| `MONITOR` | In mọi lệnh server nhận — debug, không bật ở production |

### 7.5 KEYS vs SCAN

| | `KEYS pattern` | `SCAN cursor MATCH pattern COUNT n` |
|---|---|---|
| Cách chạy | Duyệt **toàn bộ** key một lần | Từng đợt nhỏ, trả cursor để gọi tiếp |
| Ảnh hưởng | Chặn server (một luồng) — triệu key là đứng hình | Không chặn lâu |
| Kết quả | Chính xác tại thời điểm | Có thể trả trùng, key thêm / xóa giữa chừng có thể thiếu |
| Dùng | Dev, debug | Production |

### 7.6 Persistence: RDB và AOF

| | RDB (snapshot) | AOF (append-only file) |
|---|---|---|
| Cách lưu | Chụp toàn bộ RAM ra `dump.rdb` theo lịch | Ghi **mọi lệnh ghi** vào file, phát lại khi khởi động |
| Cấu hình | `save 3600 1 300 100 60 10000` (mặc định) | `appendonly yes`, `appendfsync everysec` |
| Mất dữ liệu khi sập | Từ lần chụp cuối (có thể vài phút) | Tối đa ~1 giây (`everysec`) |
| File / khởi động | Nhỏ, nạp nhanh | Lớn hơn, nạp chậm hơn (có rewrite nén lại) |

- Mặc định image: RDB bật, AOF tắt (`appendonly no`). Dùng Redis **chỉ làm cache** → có thể tắt hết; làm store chính (session, hàng đợi) → bật AOF + volume.
- `save 3600 1 ...` = "sau 3600 giây nếu ≥ 1 thay đổi, sau 300 giây nếu ≥ 100…".

### 7.7 Eviction khi đầy RAM
Đặt `maxmemory 256mb` + `maxmemory-policy`. Mặc định `noeviction`: đầy là lệnh ghi bị **lỗi**.

| Policy | Đẩy ra |
|---|---|
| `noeviction` | Không đẩy, ghi lỗi `OOM` (mặc định) |
| `allkeys-lru` | Key ít được dùng gần đây nhất, trong **mọi** key — hợp cho cache thuần |
| `allkeys-lfu` | Key ít được dùng **thường xuyên** nhất |
| `volatile-lru` / `volatile-lfu` | Như trên nhưng chỉ trong key **có TTL** |
| `volatile-ttl` | Key có TTL sắp hết nhất |
| `allkeys-random` / `volatile-random` | Ngẫu nhiên |

```bash
redis-cli CONFIG SET maxmemory 256mb
redis-cli CONFIG SET maxmemory-policy allkeys-lru
redis-cli CONFIG GET maxmemory-policy
```

### 7.8 Dùng thẳng StackExchange.Redis
`IDistributedCache` chỉ có get / set / remove. Cần `INCR`, khóa, hash, pub/sub → `IConnectionMultiplexer` (đăng ký **Singleton**, tạo một lần).

```csharp
builder.Services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect("localhost:6379"));

var db = redis.GetDatabase();
await db.StringSetAsync("greeting", "xin chao", TimeSpan.FromSeconds(30));
long count = await db.StringIncrementAsync("counter");
bool acquired = await db.StringSetAsync("lock:order:1", "token", TimeSpan.FromSeconds(10), When.NotExists);
string? text = await db.StringGetAsync("greeting");
await db.KeyDeleteAsync("greeting");
```

---

## 8. Invalidation và tính nhất quán

### 8.1 Các chiến lược

| Chiến lược | Cách làm | Ưu | Nhược |
|---|---|---|---|
| **Chỉ TTL** | Không xóa, chờ hết hạn | Đơn giản nhất | Cũ tối đa bằng TTL |
| **Xóa key khi ghi** | Lưu DB → `RemoveAsync(key)` | Thay đổi thấy ngay | Phải biết mọi key bị ảnh hưởng, mọi chỗ ghi |
| **Cập nhật key khi ghi** | Lưu DB → `SetAsync(key, mới)` | Lần đọc sau vẫn hit | Trùng code dựng DTO; hai ghi đồng thời có thể đè bản cũ lên mới |
| **Key phiên bản** | Đổi `version` → mọi key cũ bị bỏ | "Xóa" cả nhóm bằng một lệnh | Thêm một lượt đọc version; key cũ nằm tới hết TTL |
| **Tag** | `RemoveByTagAsync` / `EvictByTagAsync` | Gọn | Chỉ có ở HybridCache / output cache |
| **Event / pub-sub** | Ghi xong phát event, các instance tự xóa | Đồng bộ L1 nhiều instance | Thêm hạ tầng |

Luôn giữ **TTL làm lưới an toàn** kể cả khi đã xóa chủ động.

Checklist invalidation:
1. Cache phụ thuộc **những bảng nào**? (summary → `Categories` + `Todos`)
2. Tìm **mọi chỗ ghi** vào các bảng đó — kể cả seed, import, job nền, script SQL tay.
3. Xóa **sau khi** `SaveChangesAsync` thành công.

### 8.2 Thứ tự lưu DB và xóa cache

| Cách | Kết quả |
|---|---|
| Xóa cache → lưu DB | **Sai**: request đọc chen giữa nạp lại bản cũ, sai tới hết TTL |
| Lưu DB → xóa cache | **Đúng**; còn khe hẹp + lỗi xóa cache sau commit → TTL là lưới an toàn |

Xóa trước khi lưu — vì sao sai:
```mermaid
sequenceDiagram
    participant W as Request ghi
    participant R as Request đọc
    participant C as Cache
    participant DB
    W->>C: DEL key
    R->>C: GET key - miss
    R->>DB: SELECT - còn Published
    W->>DB: UPDATE Cancelled, commit
    R->>C: SET key Published
    Note over C: cache cũ sống tới hết TTL
```

Lưu rồi xóa — khe hẹp còn lại:
```mermaid
sequenceDiagram
    participant R as Request đọc
    participant W as Request ghi
    participant C as Cache
    participant DB
    R->>C: GET key - miss
    R->>DB: SELECT - Published
    W->>DB: UPDATE Cancelled, commit
    W->>C: DEL key
    R->>C: SET key Published - muộn
    Note over C: hiếm, chấp nhận, TTL tự lành
```

DB và Redis là **hai hệ riêng**, không có transaction chung. Xóa cache lỗi sau khi DB đã lưu → bắt lỗi, ghi log, vẫn trả thành công (cache tự lành theo TTL); cần chắc chắn → **Outbox** (ghi "việc cần xóa cache" cùng transaction, job nền làm).

### 8.3 Key phiên bản cho danh sách phân trang
Danh sách phân trang → mỗi `page`/`pageSize` một key. `IDistributedCache` không có "xóa theo mẫu" → đổi **phiên bản** thay vì xóa.

```text
events:list:version = "0"                          ← key nhỏ, không hết hạn
Đọc trang 1:  key = events:list:v0:p1:s20          ← cache-aside, TTL 1 phút (bắt buộc)
Hủy sự kiện:  SET events:list:version = <Guid mới>
Đọc trang 1:  key = events:list:v<Guid>:p1:s20     ← miss → DB → dữ liệu mới
              key v0 không ai đọc nữa → tự hết hạn
```

```mermaid
flowchart LR
    R["Đọc danh sách"] --> V["GET events:list:version"]
    V --> K["key = list:v + version + page + size"]
    K --> CA["cache-aside như thường"]
    W["Ghi: publish hoặc cancel"] --> S["SET version = Guid mới"]
    S -. "mọi key cũ thành rác, hết TTL tự dọn" .-> K
```

- Key tạo từ giá trị **đã chuẩn hóa** (`pageSize=1000` bị kẹp → `s50`), không từ input thô.
- Không cache tổ hợp hiếm (lọc `from` / `to`) — chỉ cache **đường nóng**.

### 8.4 Khi đổi cấu trúc DTO
Deploy bản mới đổi class mà cache còn JSON cũ → deserialize sai / lỗi. Có TTL, và đổi tiền tố key khi đổi cấu trúc (`events:detail:v2:{id}`).

---

## 9. Cache stampede

### 9.1 Là gì
Key nóng hết hạn → hàng trăm request cùng miss, cùng query DB → DB quá tải. `IMemoryCache.GetOrCreateAsync` và `IDistributedCache` **không khóa** (đo: 10 request đồng thời → factory chạy 10 lần).

```mermaid
sequenceDiagram
    participant R1 as Request 1
    participant R2 as Request 2..10
    participant C as Cache
    participant DB
    R1->>C: GET - miss
    R2->>C: GET - miss
    R1->>DB: query nặng
    R2->>DB: 9 query nặng giống hệt
```

### 9.2 Cách chống

| Cách | Ý tưởng |
|---|---|
| `HybridCache` / output cache | Có sẵn: cùng key chỉ một factory chạy |
| Khóa theo key (`SemaphoreSlim`) | Một request nạp, số còn lại chờ rồi đọc cache |
| TTL ngẫu nhiên (jitter) | `60s + random(0..15s)` → các key không hết hạn cùng lúc |
| Refresh-ahead / warm-up | Làm mới trước khi hết hạn, nạp sẵn lúc khởi động |
| Khóa phân tán | `SET lock NX EX` trên Redis khi nhiều instance |

```csharp
private static readonly ConcurrentDictionary<string, SemaphoreSlim> Locks = new();

public async Task<string> GetAsync(string key, Func<Task<string>> load)
{
    if (_cache.TryGetValue(key, out string? hit)) return hit!;

    var gate = Locks.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
    await gate.WaitAsync();
    try
    {
        if (_cache.TryGetValue(key, out hit)) return hit!;   // kiểm lại sau khi có khóa
        var value = await load();
        _cache.Set(key, value, TimeSpan.FromSeconds(60 + Random.Shared.Next(0, 15)));
        return value;
    }
    finally { gate.Release(); }
}
```
`SemaphoreSlim` chỉ khóa trong **một** instance; nhiều instance thì mỗi instance vẫn nạp một lần (thường chấp nhận được).

---

## 10. Ví dụ TicketHub: decorator cache

### 10.1 Đặt cache ở đâu

| Chỗ | Vấn đề |
|---|---|
| Trong endpoint | Endpoint phình ra, chi tiết kỹ thuật lẫn vào tầng HTTP |
| Trong `EventQueries` | Lớp đọc DB kiêm cache → khó test riêng, khó tắt cache |
| **Decorator** `CachedEventQueries : IEventQueries` | Endpoint vẫn xin `IEventQueries`, `EventQueries` không đổi; bỏ cache = sửa một dòng đăng ký |

```mermaid
flowchart LR
    E["Endpoint"] -- "IEventQueries" --> D["CachedEventQueries"]
    D -- "hit" --> C["IDistributedCache"] --> R[("Redis")]
    D -- "miss" --> Q["EventQueries"] --> P[("PostgreSQL")]
```

### 10.2 Đăng ký — TicketHub đăng ký tay, không dùng Scrutor
```csharp
// EventsModule (Infrastructure)
services.AddScoped<EventQueries>();                            // lớp thật, theo chính kiểu của nó
services.AddScoped<IEventQueries, CachedEventQueries>();       // ai xin IEventQueries nhận bản có cache
```
Nếu dùng Scrutor (mục 10) thì một dòng: `services.Decorate<IEventQueries, CachedEventQueries>();` — TicketHub **không** dùng để thấy rõ cơ chế.

### 10.3 Decorator (rút gọn)
```csharp
public class CachedEventQueries(EventQueries inner, IDistributedCache cache) : IEventQueries
{
    private static readonly DistributedCacheEntryOptions DetailOptions =
        new() { AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5) };

    public async Task<EventDetailDto?> GetDetailAsync(Guid id, string? viewerSub, CancellationToken ct)
    {
        var key = EventCacheKeys.Detail(id);
        var cached = await cache.GetStringAsync(key, ct);
        if (cached is not null) return JsonSerializer.Deserialize<EventDetailDto>(cached);

        var detail = await inner.GetDetailAsync(id, viewerSub, ct);
        if (detail is not null && detail.Status != nameof(EventStatus.Draft))   // chỉ cache dữ liệu công khai
            await cache.SetStringAsync(key, JsonSerializer.Serialize(detail), DetailOptions, ct);
        return detail;   // trả chính biến đã query, không gọi DB lần hai
    }

    // GetPublishedAsync: key phiên bản (8.3), TTL 1 phút; GetByOrganizerAsync: chuyển thẳng xuống inner
}
```
Quy tắc: chỉ cache thứ **ai xem cũng như nhau** (không cache bản nháp, không cache `null`, không cache "sự kiện của tôi"); luôn truyền options (detail 5 phút, list 1 phút).

### 10.4 Xóa cache: Application gọi, Infrastructure làm
```csharp
// Application — chỉ nói "sự kiện này vừa đổi"
public interface IEventCacheInvalidator
{
    Task InvalidateAsync(Guid eventId, CancellationToken cancellationToken);
}

// Infrastructure — biết key nào: xóa detail + đổi phiên bản danh sách
public class EventCacheInvalidator(IDistributedCache cache) : IEventCacheInvalidator
{
    public async Task InvalidateAsync(Guid eventId, CancellationToken cancellationToken)
    {
        await cache.RemoveAsync(EventCacheKeys.Detail(eventId), cancellationToken);
        await cache.SetStringAsync(EventCacheKeys.ListVersion, Guid.NewGuid().ToString("N"), cancellationToken);
    }
}

// Use case OrganizerEventService.CancelAsync (Application)
@event.Cancel();
await _unitOfWork.SaveChangesAsync(cancellationToken);
await _cache.InvalidateAsync(eventId, cancellationToken);   // SAU khi lưu
```
Chỉ `Publish` và `Cancel` cần gọi (bản nháp không bao giờ nằm trong cache). Key tạo ở một chỗ (`EventCacheKeys`) cho cả đọc và xóa.

---

## 11. Chọn loại cache nào

| Tình huống | Chọn |
|---|---|
| Một instance, dữ liệu nhỏ, mất khi restart không sao | `IMemoryCache` |
| Nhiều instance (scale ngang, Kubernetes), cần nhất quán, sống qua deploy | Redis qua `IDistributedCache` |
| Muốn nhanh như RAM + chung như Redis + chống stampede + tag | `HybridCache` |
| Cache cả response một endpoint GET công khai | Output caching |
| Muốn browser / CDN cache | Response caching (`Cache-Control`) |
| Cần bộ đếm, khóa, hàng đợi, pub/sub | StackExchange.Redis trực tiếp |
| Dữ liệu phải luôn chính xác (số dư, tồn kho khi đặt) | **Không cache** |

Câu trả lời phỏng vấn "cache có nhược điểm gì": dữ liệu cũ, invalidation khó, thêm một phụ thuộc lúc chạy (Redis sập), tốn RAM, stampede, bug khó tái hiện.

---

## 12. Bẫy hay gặp

- **Quên invalidation ở chỗ ghi xa** — chỉ `Remove` ở `CategoryService`, quên `TodoService` → liệt kê mọi bảng phụ thuộc, tìm mọi chỗ ghi ([README 4.A](README.md))
- **Sửa object lấy từ `IMemoryCache`** — sửa luôn bản trong cache → trả `IReadOnlyList<T>`, property `init`, hoặc copy ([README 4.B](README.md))
- **Cache stampede** — `GetOrCreateAsync` không khóa, 10 request = 10 query → `HybridCache` hoặc `SemaphoreSlim` theo key ([README 4.C](README.md))
- **Chỉ dùng sliding** — đọc liên tục thì sống mãi → luôn kèm absolute làm trần ([README 4.D](README.md))
- **`SizeLimit` mà không `SetSize`** — 500 `Cache entry must specify a value for Size` → mọi entry `SetSize(...)` ([README 4.E](README.md))
- **Tưởng `AddDistributedMemoryCache` là cache chung** — vẫn RAM từng process → nhiều instance dùng Redis ([README 4.F](README.md))
- **Deserialize khi miss** — `GetAsync` trả `null` → lỗi → luôn `if (bytes != null)` ([README 4.G](README.md))
- **Đổi class mà cache cũ còn** — deserialize sai sau deploy → có TTL, đổi key (`:v2`) khi đổi cấu trúc ([README 4.H](README.md))
- **Nhiều app chung Redis đè key** — → `InstanceName` làm tiền tố ([README 4.I](README.md))
- **Seed / script không xóa cache** — Id cũ trong cache → FK fail → seed cũng phải xóa cache ([README 4.J](README.md))
- **Cache kết quả phụ thuộc người xem** — key chỉ có `id` → lộ bản nháp → chỉ cache dữ liệu công khai ([README 4.K](README.md))
- **Redis sập kéo API sập** — chờ 5 s rồi 500 → bắt lỗi cache coi như miss, giảm `connectTimeout`, health check ([README 4.L](README.md))
- **`KEYS *` trên production** — chặn server → `SCAN` ([README 4.M](README.md))
- **`GET` key của `IDistributedCache`** — `WRONGTYPE` → `TYPE` rồi `HGETALL` ([README 4.N](README.md))
- **Chưa có invalidation mà TTL dài** — thay đổi chậm đúng bằng TTL → chưa xóa được thì để TTL ngắn ([README 4.O](README.md))
- **Ghi cache sai** — `ToString()` thay JSON, thiếu options (key sống mãi), thiếu điều kiện Draft → `Serialize` ↔ `Deserialize`, luôn có TTL ([README 4.P](README.md))
- **`?? throw` trong lambda options** — lambda chạy lười, app vẫn khởi động → kiểm tra config **ngoài** lambda ([README 4.Q](README.md))
- **Xóa cache trước khi lưu DB** — request đọc nạp lại bản cũ → lưu rồi mới xóa ([README 4.R](README.md))
- **Quên xóa cache ở đường ghi mới** — job nền, script SQL tay → một chỗ biết key (`EventCacheKeys`, `IEventCacheInvalidator`) ([README 4.S](README.md))
- **Key từ input thô** — `pageSize=51, 52…` đẻ vô số key → chuẩn hóa input trước khi tạo key ([README 4.T](README.md))
- **Lỗi xóa cache thành 500** — DB đã lưu, client tưởng thất bại, bấm lại → chỉ log, TTL tự lành, Outbox ([README 4.U](README.md))
- **Miss rồi gọi DB hai lần** — trả kết quả query lần hai → gọi nguồn một lần, trả chính biến đó ([README 4.V](README.md))
- **Redis không đặt `maxmemory`** — key không TTL tích tụ, RAM đầy, `noeviction` làm lệnh ghi lỗi → mọi key cache có TTL, cache thuần dùng `allkeys-lru`
- **`IConnectionMultiplexer` tạo mỗi request** — mở kết nối liên tục, cạn socket → đăng ký Singleton

---

## 13. Câu hỏi phỏng vấn hay gặp

**Câu 1: Khi nào nên cache, khi nào không?**
Nên cache khi đủ ba điều: đọc nhiều ghi ít, tốn công tạo (query nặng, gọi API ngoài), chấp nhận dữ liệu cũ một khoảng ngắn.
Không cache: số dư tài khoản, tồn kho lúc đặt hàng, kết quả phụ thuộc người xem. Đo thực tế: summary 100.000 todo ~17 ms → cache hit ~0,4 ms. → xem [mục 1](#1-khái-niệm-cache)

**Câu 2: Cache có nhược điểm gì?**
Dữ liệu cũ (stale), invalidation khó, thêm một phụ thuộc lúc chạy (Redis sập), tốn RAM, cache stampede, bug khó tái hiện. → xem [mục 11](#11-chọn-loại-cache-nào)

**Câu 3: `IMemoryCache` và `IDistributedCache` khác nhau thế nào?**
- `IMemoryCache`: RAM của chính process, lưu tham chiếu object, nhanh nhất, có `GetOrCreateAsync`; mỗi instance một bản, restart là mất.
- `IDistributedCache` (Redis): kho chung cho mọi instance, sống qua restart, chỉ làm việc với `byte[]` → phải serialize, thêm một lượt mạng.
Chạy nhiều instance mà dùng `IMemoryCache` thì `Remove` ở instance B không xóa RAM của A → A trả dữ liệu cũ tới hết TTL. → xem [mục 4](#4-idistributedcache)

**Câu 4: Absolute expiration và sliding expiration khác nhau thế nào? Bẫy của sliding?**
Absolute: hết hạn tại một mốc cố định. Sliding: hết hạn nếu không ai đọc trong khoảng X, mỗi lần đọc gia hạn.
Bẫy: chỉ dùng sliding thì key được đọc liên tục **không bao giờ** hết hạn → dữ liệu cũ mãi. Luôn đặt kèm absolute làm trần. → xem [mục 3](#3-imemorycache)

**Câu 5: Kể các pattern cache. Cache-aside hoạt động thế nào?**
Cache-aside (phổ biến nhất), read-through, write-through, write-behind, refresh-ahead.
Cache-aside: app đọc cache → miss thì đọc DB rồi set kèm TTL; khi ghi thì lưu DB rồi **xóa** key. Cache sập app vẫn đọc DB được. → xem [mục 2](#2-các-pattern-đọc-ghi-cache)

**Câu 6: Khi cập nhật dữ liệu, xóa cache trước hay lưu DB trước?**
Lưu DB trước, **sau đó** xóa cache. Xóa trước thì một request đọc chen giữa sẽ nạp lại bản cũ vào cache, sai tới hết TTL.
Vẫn còn khe hẹp hiếm, và xóa cache có thể lỗi sau commit (DB và Redis không có transaction chung) → luôn giữ TTL làm lưới an toàn; cần chắc chắn thì dùng Outbox. → xem [mục 8](#8-invalidation-và-tính-nhất-quán)

**Câu 7: Làm sao invalidate một danh sách phân trang có rất nhiều key?**
`IDistributedCache` không có "xóa theo mẫu". Dùng **key phiên bản**: lưu `events:list:version`, key danh sách chứa version; khi ghi thì đổi version sang Guid mới → mọi key cũ không ai đọc nữa và tự hết TTL. Trong TicketHub làm đúng như vậy cho danh sách sự kiện.
Với HybridCache / output cache có thể xóa theo tag. → xem [mục 8](#8-invalidation-và-tính-nhất-quán)

**Câu 8: Cache stampede là gì? Chống thế nào?**
Key nóng hết hạn → nhiều request cùng miss, cùng query DB → DB quá tải. `IMemoryCache.GetOrCreateAsync` và `IDistributedCache` không khóa (đo: 10 request đồng thời → factory chạy 10 lần).
Chống: `HybridCache` / output cache (cùng key chỉ một factory chạy), `SemaphoreSlim` theo key + kiểm lại sau khi có khóa, TTL có jitter, refresh-ahead, khóa phân tán `SET NX EX` khi nhiều instance. → xem [mục 9](#9-cache-stampede)

**Câu 9: HybridCache là gì, giải quyết vấn đề gì?**
Thư viện .NET 9+: L1 RAM + L2 `IDistributedCache` (nếu có). Có sẵn `GetOrCreateAsync`, tự serialize, chống stampede, xóa theo tag.
Lưu ý: L1 của các instance không tự đồng bộ → xóa ở B thì L1 của A còn tới hết `LocalCacheExpiration` → để L1 ngắn. → xem [mục 5](#5-hybridcache)

**Câu 10: Output caching và response caching khác nhau thế nào?**
Response caching chỉ đặt header `Cache-Control` theo chuẩn HTTP → browser / CDN cache; không invalidate được (chờ `max-age`). Output caching (.NET 7+) lưu cả response ở server, không phụ thuộc header client, xóa được bằng `EvictByTagAsync`, có chống stampede. Mặc định output cache không cache request có `Authorization`. → xem [mục 6](#6-output-caching-và-response-caching)

**Câu 11: Vì sao Redis nhanh? Redis có phải database chính không?**
Dữ liệu nằm trong RAM, lệnh chạy lần lượt trên **một luồng chính** → mỗi lệnh nguyên tử, không cần khóa. Đổi lại một lệnh chậm (`KEYS *`) chặn mọi client → production dùng `SCAN`.
Redis dùng cho cache, session, bộ đếm, khóa phân tán, pub/sub, bảng xếp hạng; không phải database chính. → xem [mục 7](#7-redis)

**Câu 12: Redis có mất dữ liệu khi restart không? RDB và AOF khác nhau thế nào?**
RDB chụp toàn bộ RAM ra file theo lịch → nhỏ, nạp nhanh, nhưng mất dữ liệu từ lần chụp cuối. AOF ghi mọi lệnh ghi vào file → mất tối đa ~1 giây (`everysec`), file lớn hơn.
Image mặc định: RDB bật, AOF tắt. Chỉ làm cache thì có thể tắt hết; làm store chính thì bật AOF + volume. → xem [mục 7](#7-redis)

**Câu 13: Redis đầy RAM thì chuyện gì xảy ra?**
Mặc định `maxmemory-policy noeviction`: đầy thì lệnh ghi lỗi `OOM`. Với cache thuần nên đặt `maxmemory` + `allkeys-lru` (đẩy key ít dùng gần đây nhất), và mọi key cache phải có TTL. → xem [mục 7](#7-redis)

**Câu 14: Redis sập thì API của bạn có sập theo không? Xử lý thế nào?**
Mặc định có: kết nối chờ ~5 s rồi 500 `RedisConnectionException` (đã thử trong TicketHub). Nên bắt lỗi cache và coi như miss để đọc DB, giảm `connectTimeout`, thêm health check. Cache là tối ưu, không được thành điểm chết của hệ thống. → xem [mục 12](#12-bẫy-hay-gặp)

**Câu 15: Trong project bạn đặt code cache ở đâu?**
TicketHub dùng **decorator**: `CachedEventQueries : IEventQueries` bọc `EventQueries`. Endpoint vẫn xin `IEventQueries`, lớp đọc DB không đổi, bỏ cache chỉ sửa một dòng đăng ký. Chỉ cache dữ liệu công khai (không cache bản nháp, không cache `null`), detail TTL 5 phút, list 1 phút; `IEventCacheInvalidator` xóa cache **sau** `SaveChangesAsync` khi Publish / Cancel. → xem [mục 10](#10-ví-dụ-tickethub-decorator-cache)
