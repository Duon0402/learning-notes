# Caching — Sổ tay tra cứu (Mục 11)

> **Dùng khi:** cần chọn loại cache, nhớ lại API `IMemoryCache` / `IDistributedCache` / `HybridCache` / output cache, tra lệnh `redis-cli`, xử lý invalidation, ôn phỏng vấn.
> **Phiên bản:** .NET 10 · `Microsoft.Extensions.Caching.Memory` / `IDistributedCache` (có sẵn trong ASP.NET Core) · EF Core 10.0.14 + SQLite · Scrutor 7.0.0 · Redis 8.10 (`redis:8-alpine`) · `Microsoft.Extensions.Caching.StackExchangeRedis` 10.0.14.
> **Bài học đầy đủ + số đo thật:** [README.md](README.md) · **Code thật:** [CachingApi/](CachingApi/) (buổi 29, cổng 5111), [DistributedCacheDemo/](DistributedCacheDemo/) (buổi 30, cổng 5112 / 5113), TicketHub — module Events: `Persistence/CachedEventQueries.cs`, `Persistence/EventCacheKeys.cs`, `Persistence/EventCacheInvalidator.cs`, `Application/OrganizerEventService.cs`.

## Mục lục

- [0. Tra nhanh](#0-tra-nhanh)
- **Khái niệm**
  - [1. Cache là gì, khi nào nên cache](#1-cache-là-gì-khi-nào-nên-cache)
  - [2. Các tầng cache trong một hệ web](#2-các-tầng-cache-trong-một-hệ-web)
  - [3. Pattern đọc ghi cache](#3-pattern-đọc-ghi-cache)
  - [4. Expiration, TTL và eviction](#4-expiration-ttl-và-eviction)
  - [5. Invalidation](#5-invalidation)
  - [6. Thứ tự lưu DB và xóa cache](#6-thứ-tự-lưu-db-và-xóa-cache)
  - [7. Stampede, penetration, avalanche](#7-stampede-penetration-avalanche)
- **Thực hành**
  - [8. IMemoryCache](#8-imemorycache)
  - [9. IDistributedCache](#9-idistributedcache)
  - [10. HybridCache](#10-hybridcache)
  - [11. Output caching và response caching](#11-output-caching-và-response-caching)
  - [12. Redis: khái niệm, Docker, kiểu dữ liệu](#12-redis-khái-niệm-docker-kiểu-dữ-liệu)
  - [13. Redis: lệnh redis-cli](#13-redis-lệnh-redis-cli)
  - [14. Redis: persistence và eviction](#14-redis-persistence-và-eviction)
  - [15. Dùng thẳng StackExchange.Redis](#15-dùng-thẳng-stackexchangeredis)
  - [16. TicketHub: decorator, key phiên bản, invalidator](#16-tickethub-decorator-key-phiên-bản-invalidator)
- **Tra cứu**
  - [17. Chọn loại cache nào](#17-chọn-loại-cache-nào)
  - [18. Bảng cấu hình và mặc định](#18-bảng-cấu-hình-và-mặc-định)
  - [19. Bẫy hay gặp](#19-bẫy-hay-gặp)
  - [20. Câu hỏi phỏng vấn](#20-câu-hỏi-phỏng-vấn)
  - [21. Nguồn](#21-nguồn)

---

## 0. Tra nhanh

| Cần làm gì | Lệnh / API / cú pháp | Xem |
|---|---|---|
| Cache trong RAM một process | `AddMemoryCache()` + `GetOrCreateAsync(key, entry => …)` | [8](#8-imemorycache) |
| Cache chung nhiều instance | `AddStackExchangeRedisCache(o => { o.Configuration = …; o.InstanceName = "app:"; })` | [9](#9-idistributedcache) |
| L1 RAM + L2 Redis + chống stampede + tag | `AddHybridCache()` + `HybridCache.GetOrCreateAsync` | [10](#10-hybridcache) |
| Cache cả response một endpoint GET | `AddOutputCache` + `UseOutputCache` + `.CacheOutput("Policy")` | [11](#11-output-caching-và-response-caching) |
| Cho browser / CDN cache | `[ResponseCache(Duration = 60)]` → `Cache-Control: public,max-age=60` | [11](#11-output-caching-và-response-caching) |
| Đặt hạn an toàn | Absolute làm trần, sliding chỉ đi kèm | [4](#4-expiration-ttl-và-eviction) |
| Dữ liệu đổi → cache mới ngay | Lưu DB (commit) **rồi** `RemoveAsync(key)` | [6](#6-thứ-tự-lưu-db-và-xóa-cache) |
| Xóa mọi trang danh sách một lần | Key phiên bản `list:v{version}:p{page}:s{size}`, đổi version | [16](#16-tickethub-decorator-key-phiên-bản-invalidator) |
| Xóa theo nhóm | `HybridCache.RemoveByTagAsync` / `IOutputCacheStore.EvictByTagAsync` | [5](#5-invalidation) |
| Chống stampede tự làm | `SemaphoreSlim` theo key + kiểm lại + TTL jitter | [7](#7-stampede-penetration-avalanche) |
| Chạy Redis local | `docker run -d --name tickethub-redis -p 6379:6379 redis:8-alpine` | [12](#12-redis-khái-niệm-docker-kiểu-dữ-liệu) |
| Xem app gửi gì cho Redis | `docker exec -it tickethub-redis redis-cli MONITOR` | [13](#13-redis-lệnh-redis-cli) |
| Đọc entry của `IDistributedCache` | `HGETALL tickethub:<key>` (không phải `GET`) | [9](#9-idistributedcache) |
| Liệt kê key trên production | `SCAN 0 MATCH app:* COUNT 100` (không `KEYS *`) | [13](#13-redis-lệnh-redis-cli) |
| Redis làm cache thuần | `maxmemory 256mb` + `maxmemory-policy allkeys-lru` | [14](#14-redis-persistence-và-eviction) |
| Bộ đếm, khóa, pub/sub | `IConnectionMultiplexer` (Singleton) | [15](#15-dùng-thẳng-stackexchangeredis) |

---

## 1. Cache là gì, khi nào nên cache

**Là gì** — Giữ **bản sao kết quả** ở chỗ đọc nhanh hơn nguồn gốc (RAM, Redis) để lần sau khỏi query / tính lại. Đánh đổi: nhanh hơn ↔ dữ liệu có thể **cũ** (stale), thêm một chỗ phải giữ đồng bộ.

Đáng cache khi đủ cả ba:
- **Đọc nhiều, ghi ít** (trang chủ, danh mục, cấu hình, chi tiết sự kiện).
- **Tốn công tạo** (query nặng, gọi API ngoài, tính toán).
- **Chấp nhận dữ liệu cũ** một khoảng ngắn.

Không cache: số dư tài khoản, tồn kho lúc đặt hàng, kết quả **phụ thuộc người xem** (trừ khi người xem nằm trong key).

**Ví dụ** (đo thật, Release, 100.000 todo, `X-Elapsed-Ms`)

| | Lần 2–8 |
|---|---|
| Không cache | ~17–38 ms |
| `IMemoryCache` | ~0,4–4,7 ms (đa số ~0,4 ms) → nhanh hơn ~40 lần |
| `IDistributedCache` bản RAM (`AddDistributedMemoryCache`) | ~0,3–0,6 ms (đa số ~0,4 ms) |

Lần gọi **đầu tiên** không nhanh hơn — cache rỗng, vẫn query DB rồi mới lưu.

**Thuật ngữ**

| Thuật ngữ | Nghĩa |
|---|---|
| **Hit / Miss** | Có / không có trong cache. Hit ratio = hit / tổng lượt đọc (Redis: `keyspace_hits / (keyspace_hits + keyspace_misses)` trong `INFO stats`) |
| **TTL** (time to live) | Thời gian sống của một entry |
| **Absolute expiration** | Hết hạn tại một mốc cố định (vd. 60 giây sau khi lưu) |
| **Sliding expiration** | Hết hạn nếu **không ai đọc** trong khoảng X; mỗi lần đọc gia hạn |
| **Eviction** | Cache tự đẩy entry ra khi đầy (LRU, LFU…) |
| **Invalidation** | Chủ động xóa entry khi dữ liệu nguồn đổi |
| **Stale data** | Dữ liệu cũ trong cache, nguồn đã đổi |
| **Cache stampede** | Key nóng hết hạn → nhiều request cùng miss, cùng đập vào DB |
| **Warm-up** | Nạp sẵn cache lúc khởi động để request đầu không chậm |

→ README [2.A](README.md#a-cache-là-gì-cache-cái-gì-buổi-29), [3.A](README.md#a-cache-summary-category-bằng-imemorycache--cachingapi-buổi-29)

## 2. Các tầng cache trong một hệ web

**Sơ đồ**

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
| Browser / CDN | Cả response HTTP | Header `Cache-Control`, `ETag` (response caching) |
| Output cache | Cả response, lưu ở server | Middleware `UseOutputCache` |
| In-memory | Object .NET | `IMemoryCache` |
| Distributed | `byte[]` theo key | `IDistributedCache` (Redis, SQL Server…) |
| Database | Page / plan cache | DB tự làm |

**Lưu ý** — Càng gần client càng nhanh nhưng càng khó xóa (browser / CDN chỉ chờ `max-age`).

## 3. Pattern đọc ghi cache

| Pattern | Đọc | Ghi | Ai nói chuyện với DB | Dùng khi |
|---|---|---|---|---|
| **Cache-aside** (lazy loading) | App đọc cache, miss thì đọc DB rồi set | App ghi DB rồi **xóa** key | App | Mặc định trong .NET — phổ biến nhất |
| **Read-through** | App chỉ gọi cache; cache tự load khi miss | — | Cache (loader) | Thư viện có loader (`GetOrCreateAsync` gần giống) |
| **Write-through** | — | Ghi cache, cache ghi DB **đồng bộ** | Cache | Cần cache luôn khớp DB, chấp nhận ghi chậm |
| **Write-behind** (write-back) | — | Ghi cache, DB được ghi **sau** (bất đồng bộ, gom lô) | Cache / job nền | Ghi rất nhiều (đếm view), chấp nhận mất khi sập |
| **Refresh-ahead** | Làm mới entry **trước** khi hết hạn | — | Cache / job nền | Key nóng, không muốn ai gặp miss |

**Cache-aside** — App tự lo: đọc cache → miss → DB → set kèm TTL. Ghi: lưu DB → xóa key. Cache sập thì app vẫn đọc DB được (nếu bắt lỗi cache, xem [19](#19-bẫy-hay-gặp)).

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

**Read-through** — App chỉ thấy cache; cache có loader tự nạp khi miss. `IMemoryCache.GetOrCreateAsync` / `HybridCache.GetOrCreateAsync` cho cảm giác read-through (factory chính là loader).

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

**Write-through** — Mỗi lần ghi đi qua cache, cache ghi DB đồng bộ rồi mới trả. Cache luôn mới nhưng ghi chậm hơn và cache đầy cả dữ liệu ít ai đọc.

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

**Write-behind** — Ghi vào cache rồi trả ngay; job gom thay đổi ghi DB sau. Ghi rất nhanh, nhưng cache sập trước khi flush là **mất dữ liệu**.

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

**Ghi: xóa key hay cập nhật key?**

| Cách | Làm gì | Vấn đề |
|---|---|---|
| **Xóa** key (TicketHub chọn) | `RemoveAsync(key)` | Lần đọc sau tốn một lượt DB — chấp nhận được |
| Cập nhật key | Dựng lại DTO rồi `SetAsync` | Trùng code query; phải biết mọi key bị ảnh hưởng; hai ghi đồng thời có thể đè bản cũ lên mới |

Xóa đơn giản hơn: chỗ ghi chỉ cần biết **key nào**, không cần biết dữ liệu mới trông ra sao; xóa hai lần vẫn chỉ là xóa.

→ README [2.M](README.md#m-cache-aside-đủ-vòng-đọc-và-ghi-buổi-33)

## 4. Expiration, TTL và eviction

**Là gì** — Expiration giới hạn **độ cũ** tối đa; eviction là cache tự đẩy entry khi **đầy**. Cả hai khác invalidation (chủ động xóa khi dữ liệu đổi).

| Kiểu | Cú pháp (.NET) | Rủi ro |
|---|---|---|
| Absolute tương đối | `AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(60)` | Dữ liệu cũ tối đa 60 giây |
| Absolute mốc giờ | `AbsoluteExpiration = DateTimeOffset.UtcNow.Date.AddDays(1)` | — |
| Sliding | `SlidingExpiration = TimeSpan.FromMinutes(1)` | Đọc liên tục → **không bao giờ** hết hạn |
| Sliding + absolute | Đặt cả hai | Cách an toàn: absolute làm trần |

**Ví dụ** (đo thật) — `SlidingExpiration = 2 giây`, đọc mỗi giây trong 6 giây → factory chỉ chạy **1 lần**; ngừng đọc 3 giây rồi gọi lại → chạy lần 2.

**Sơ đồ** — vòng đời một entry

```mermaid
stateDiagram-v2
    [*] --> Fresh: Set
    Fresh --> Fresh: đọc trong sliding window - gia hạn
    Fresh --> Expired: hết sliding hoặc chạm absolute
    Fresh --> Removed: Remove hoặc bị eviction
    Expired --> [*]
    Removed --> [*]
```

**Lưu ý**
- Luôn có TTL, kể cả khi đã có invalidation — **TTL là lưới an toàn** cho chỗ quên xóa và các khe race ([6](#6-thứ-tự-lưu-db-và-xóa-cache)).
- Chưa có invalidation thì TTL **ngắn**: mọi thay đổi trễ đúng bằng TTL (đo thật: hủy sự kiện, chi tiết vẫn `Published` tới 5 phút).
- Dữ liệu tự đổi theo thời gian (danh sách chỉ gồm sự kiện `StartsAt > now`) → TTL ngắn (TicketHub: 1 phút).
- Eviction: `IMemoryCache` nén theo `SizeLimit` + priority ([8](#8-imemorycache)); Redis theo `maxmemory-policy` ([14](#14-redis-persistence-và-eviction)).

→ README [2.B](README.md#b-imemorycache-buổi-29), [2.L](README.md#l-hết-hạn-thay-cho-invalidation--và-cái-giá-buổi-32)

## 5. Invalidation

**Là gì** — Xóa / làm mất hiệu lực bản trong cache khi dữ liệu nguồn đổi, để người dùng thấy thay đổi **ngay** thay vì chờ hết hạn.

| Chiến lược | Cách làm | Ưu | Nhược |
|---|---|---|---|
| **Chỉ TTL** | Không xóa, chờ hết hạn | Đơn giản nhất | Cũ tối đa bằng TTL |
| **Xóa key khi ghi** | Lưu DB → `RemoveAsync(key)` | Thay đổi thấy ngay | Phải biết mọi key bị ảnh hưởng, mọi chỗ ghi |
| **Cập nhật key khi ghi** | Lưu DB → `SetAsync(key, mới)` | Lần đọc sau vẫn hit | Trùng code dựng DTO; race đè bản cũ |
| **Key phiên bản** | Đổi `version` → mọi key cũ bị bỏ | "Xóa" cả nhóm bằng một lệnh | Thêm một lượt đọc version; key cũ nằm tới hết TTL |
| **Tag** | `RemoveByTagAsync` / `EvictByTagAsync` | Gọn | Chỉ có ở HybridCache / output cache |
| **Event / pub-sub** | Ghi xong phát event, các instance tự xóa | Đồng bộ L1 nhiều instance | Thêm hạ tầng |

**Checklist invalidation**
1. Cache phụ thuộc **những bảng nào**? (summary category → `Categories` + `Todos`).
2. Tìm **mọi chỗ ghi** vào các bảng đó — kể cả seed, import, job nền, script SQL tay.
3. Xóa **sau khi** `SaveChangesAsync` thành công.
4. Key tạo ở **một chỗ** (`CacheKeys`, `EventCacheKeys`) cho cả đọc và xóa.

**Ví dụ** (đo thật)
- Quên `Remove` ở `TodoService` → thêm todo, summary **không đổi** tới hết 60 giây.
- Seed xóa rồi tạo lại category (SQLite `AUTOINCREMENT` không quay về 1) mà không xóa cache → Id cũ trong cache → POST todo 500 `FOREIGN KEY constraint failed`.

**Khi đổi cấu trúc DTO** — Deploy bản mới đổi class mà cache còn JSON cũ → deserialize ra giá trị mặc định hoặc lỗi. Có TTL, và đổi tiền tố key khi đổi cấu trúc (`events:detail:v2:{id}`).

→ README [2.C](README.md#c-invalidation--xóa-cache-khi-dữ-liệu-đổi-buổi-29), [2.N](README.md#n-danh-sách-nhiều-key-xóa-không-xuể--key-phiên-bản-buổi-33)

## 6. Thứ tự lưu DB và xóa cache

| Cách | Kết quả |
|---|---|
| Xóa cache → lưu DB | **Sai**: request đọc chen giữa nạp lại bản cũ, sai tới hết TTL; `SaveChanges` lỗi thì đã xóa oan |
| Lưu DB → xóa cache | **Đúng**; còn khe hẹp + lỗi xóa cache sau commit → TTL là lưới an toàn |

**Sơ đồ** — xóa trước khi lưu, vì sao sai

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

**Sơ đồ** — lưu rồi xóa, khe hẹp còn lại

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

**Ví dụ** (đo thật, Redis tắt rồi hủy sự kiện) — DB đã `Cancelled` nhưng client nhận **500** sau ~6 giây; danh sách vẫn hiện sự kiện tới hết TTL 1 phút; client hủy lại → **400** `Event is already cancelled`.

**Lưu ý** — DB và Redis là **hai hệ riêng**, không có transaction chung. Xóa cache lỗi sau khi DB đã lưu → bắt lỗi, ghi log, vẫn trả thành công (cache tự lành theo TTL); cần chắc chắn → **Outbox** (ghi "việc cần xóa cache" cùng transaction, job nền làm).

→ README [2.P](README.md#p-thứ-tự-lưu-db-và-xóa-cache--các-khe-hở-buổi-33)

## 7. Stampede, penetration, avalanche

**Là gì**

| Hiện tượng | Xảy ra khi | Cách chống |
|---|---|---|
| **Stampede** (thundering herd, dogpile) | Một key nóng hết hạn → nhiều request cùng miss, cùng query | Một request nạp, số còn lại chờ (HybridCache, output cache, `SemaphoreSlim`, khóa phân tán); refresh-ahead |
| **Avalanche** | Nhiều key hết hạn **cùng lúc** (cùng TTL, nạp cùng lúc) hoặc cache sập | TTL ngẫu nhiên (jitter), warm-up dần, coi lỗi cache là miss + giới hạn tải DB |
| **Penetration** | Request dò id **không tồn tại** → luôn miss, luôn chạm DB | Cache cả "không có" trong thời gian ngắn (negative caching), kiểm tra id hợp lệ, Bloom filter |

**Ví dụ** (đo thật) — `IMemoryCache.GetOrCreateAsync` và `IDistributedCache` **không khóa**: cache rỗng, 10 request đồng thời (factory giả lập 500 ms) → factory chạy **10 lần**.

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

**Cú pháp** — khóa theo key trong một instance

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
        _cache.Set(key, value, TimeSpan.FromSeconds(60 + Random.Shared.Next(0, 15)));   // jitter
        return value;
    }
    finally { gate.Release(); }
}
```

**Lưu ý**
- `SemaphoreSlim` và cả `HybridCache` chỉ gom request **trong một instance**; N instance thì tối đa N lần nạp (thường chấp nhận được). Cần một lần cho cả cụm → khóa phân tán `SET lock NX EX` ([15](#15-dùng-thẳng-stackexchangeredis)).
- TicketHub hiện **không** cache `null` (cho đơn giản) → chưa chống penetration.

→ README [4.C](README.md#c-cache-stampede-buổi-29), [2.K](README.md#k-đặt-cache-ở-đâu-decorator-ở-infrastructure-buổi-32)

---

## 8. IMemoryCache

**Là gì** — Cache trong **RAM của chính process**, đăng ký **Singleton**, lưu **tham chiếu** object (không serialize) → nhanh nhất, nhưng mỗi instance một bản, restart là mất. `AddControllers()` **không** tự đăng ký (đo thật: thiếu `AddMemoryCache()` → app không khởi động, `Unable to resolve service for type '…IMemoryCache'`).

**Cú pháp**

```csharp
builder.Services.AddMemoryCache();                          // Singleton
builder.Services.AddMemoryCache(o => o.SizeLimit = 1024);   // giới hạn theo "đơn vị" tự quy ước
```

| API | Dùng khi |
|---|---|
| `GetOrCreateAsync(key, async entry => ...)` | Hay dùng nhất: có thì trả, không thì chạy factory rồi lưu (**không khóa**) |
| `TryGetValue(key, out T? value)` | Tự viết luồng đọc → miss → tạo → `Set` |
| `Set(key, value, options)` / `Set(key, value, TimeSpan)` | Ghi |
| `Get<T>(key)` | Đọc, miss → `default` |
| `Remove(key)` | Invalidation |

**Ví dụ** — `GetOrCreateAsync` (CachingApi)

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

**Ví dụ** — `TryGetValue` + `Set`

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

**Options đầy đủ, size limit, eviction**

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

**Lưu ý**
- Mặc định **không giới hạn** kích thước → chỉ cache key hữu hạn, luôn có expiration.
- `SizeLimit` **không** có đơn vị: tự quy ước (1 entry = 1, hoặc ước lượng KB). Đặt `SizeLimit` mà entry không `SetSize` → 500 `InvalidOperationException: Cache entry must specify a value for Size when SizeLimit is set.` (đo thật).
- Vượt `SizeLimit` → entry mới **không được thêm**, cache nén (compact) bỏ bớt entry hết hạn / ưu tiên thấp / ít dùng.
- Hết hạn được kiểm tra **lười** (khi đọc) + quét định kỳ (`ExpirationScanFrequency`), không có timer chính xác từng entry.
- **Sửa object lấy ra là sửa luôn bản trong cache** (đo thật: đổi `Name = "HACKED"`, `RemoveAt(1)` → request sau thấy tên bị sửa, còn 199 / 200 category) → trả `IReadOnlyList<T>`, `record` bất biến, hoặc copy.

→ README [2.B](README.md#b-imemorycache-buổi-29), [3.A](README.md#a-cache-summary-category-bằng-imemorycache--cachingapi-buổi-29)

## 9. IDistributedCache

**Là gì** — Interface chung cho cache **ngoài process** (Redis, SQL Server, Postgres…): mọi instance đọc / ghi một chỗ, sống qua restart app. Chỉ làm việc với `byte[]` → phải **serialize**. Không có `GetOrCreateAsync`, không có generic `GetAsync<T>` (viết `GetAsync<T>` → lỗi biên dịch CS0308).

**Cú pháp** — chọn kho ở composition root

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
| `RemoveAsync(key)` | Xóa — invalidation (bản Redis gửi `UNLINK`, đo thật bằng `MONITOR`) |
| `RefreshAsync(key)` | Gia hạn sliding, không đọc dữ liệu |
| `GetStringAsync` / `SetStringAsync` | Extension cho `string` UTF-8 |

**Ví dụ** — cache-aside (DistributedCacheDemo)

```csharp
var cached = await _cache.GetAsync(CacheKeys.CategorySummary, ct);
if (cached != null)
    return JsonSerializer.Deserialize<List<CategorySummary>>(cached) ?? [];

var list = await _categories.GetSummaryAsync();
await _cache.SetAsync(CacheKeys.CategorySummary, JsonSerializer.SerializeToUtf8Bytes(list),
    new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(60) }, ct);
return list;
```

**Ví dụ** — extension generic tự viết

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

**IMemoryCache vs IDistributedCache**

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

**Sơ đồ** — vì sao nhiều instance cần cache chung

```mermaid
flowchart LR
    C["Client"] --> LB["Load balancer"]
    LB --> A["Instance A - RAM cache cũ"]
    LB --> B["Instance B - vừa Remove"]
    A --> R[("Redis - một bản chung")]
    B --> R
```

**Ví dụ** (đo thật, 2 instance, mỗi cái một `AddDistributedMemoryCache`) — thêm todo qua 5113 → 5113 trả `total` **501**, 5112 vẫn **500**; đợi 62 giây (hết TTL 60 giây) 5112 mới ra 501. Chữ "Distributed" chỉ là **interface**, có chia sẻ hay không là do **kho**. List 200 category serialize JSON = **10.985 byte**; deserialize rẻ (~0,3–0,6 ms) — distributed cache chậm thật là do **lượt mạng**.

**.NET ghi gì vào Redis** — mỗi entry là một **hash** 3 field + `EXPIRE` (đo thật bằng `MONITOR`):

```text
HMGET  "tickethub:events:detail:6f1c…" "absexp" "sldexp" "data"     ← đọc, miss → nil
HMSET  "tickethub:events:detail:6f1c…" "absexp" "6392…" "sldexp" "-1" "data" "{…}"
EXPIRE "tickethub:events:detail:6f1c…" "300"
```

| Thấy gì | Nghĩa là |
|---|---|
| Key = `InstanceName` + key | `tickethub:` + `events:detail:{id}`; dấu `:` chỉ là quy ước, Redis không có thư mục |
| Hash 3 field | `data` = bytes mình đưa; `absexp` / `sldexp` = ticks, `-1` = không đặt |
| `EXPIRE` | Redis tự xóa; sliding thì mỗi lần đọc thư viện gửi lại `EXPIRE` |
| Kết nối **lười** | Mở ở request đầu dùng cache: request đầu ~0,65 s (kết nối Redis + DB), sau đó ~15 ms; instance thứ hai request đầu ~0,16 s |

**Lưu ý**
- `GET` key đó → `WRONGTYPE` (là hash) → `TYPE` rồi `HGETALL` / `HGET key data`.
- `SetStringAsync` **không** truyền options → không `EXPIRE` → key sống mãi.
- Chưa đăng ký kho mà service cần `IDistributedCache` → app không khởi động (Development bật `ValidateOnBuild`, đo thật); ASP.NET Core **không** tự đăng ký `IDistributedCache`.
- Redis tắt → request đụng cache chờ ~5,5 giây rồi **500** `RedisConnectionException … ConnectTimeout` (mặc định chờ 5000 ms); endpoint không dùng cache vẫn 200; bật lại thì tự nối lại (đo thật).

→ README [2.D](README.md#d-cache-trong-ram-khi-có-nhiều-instance-buổi-30), [2.E](README.md#e-idistributedcache--một-kho-cache-chung-buổi-30), [2.F](README.md#f-so-sánh-và-khi-nào-cần-buổi-30), [2.J](README.md#j-idistributedcache-trên-redis--net-ghi-gì-vào-đó-buổi-32), [3.B](README.md#b-idistributedcache-và-hai-instance--distributedcachedemo-buổi-30)

## 10. HybridCache

**Là gì** — Thư viện cache mới (gói `Microsoft.Extensions.Caching.Hybrid`, ra cùng thời .NET 9; chạy được cả trên .NET Framework 4.7.2 / .NET Standard 2.0): tầng 1 `MemoryCache` (L1) + tầng 2 `IDistributedCache` (L2, nếu có đăng ký kho ngoài process). Có sẵn `GetOrCreateAsync`, tự serialize (`string` / `byte[]` xử lý riêng, còn lại `System.Text.Json`), **chống stampede** (cùng key trong một instance chỉ một factory chạy), xóa theo **tag**.

**Sơ đồ**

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
        Expiration = TimeSpan.FromMinutes(5),             // tổng (L2)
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

await _cache.RemoveAsync($"events:detail:{id}", ct);   // xóa một key (L1 instance này + L2)
await _cache.RemoveByTagAsync("events", ct);           // xóa theo tag
await _cache.RemoveByTagAsync("*", ct);                // mọi entry
```

**Lưu ý**
- L1 của các instance **không** tự đồng bộ: xóa ở B thì L1 của A còn tới hết `LocalCacheExpiration` → để L1 ngắn.
- `RemoveByTagAsync` là xóa **logic** ("bỏ mọi entry tạo trước thời điểm này"), giá trị cũ vẫn nằm trong L1 / L2 tới hết hạn. Không có wildcard kiểu `"foo*"`.
- `AddDistributedMemoryCache` **không** được dùng làm L2 (trùng L1) → muốn chia sẻ giữa instance phải đăng ký kho ngoài process (Redis).
- Giới hạn mặc định: `MaximumPayloadBytes` 1 MB, `MaximumKeyLength` 1024 ký tự — vượt thì ghi log và **không** cache.
- Mặc định mỗi lần đọc từ L2 deserialize ra object mới; type `sealed` + `[ImmutableObject(true)]` thì được tái dùng instance.

→ README [2.F](README.md#f-so-sánh-và-khi-nào-cần-buổi-30) (chỉ nhắc tên), [4.C](README.md#c-cache-stampede-buổi-29)

## 11. Output caching và response caching

**Là gì**

| | Response caching | Output caching (.NET 7+) |
|---|---|---|
| Cơ chế | Đặt header `Cache-Control`; middleware cache theo chuẩn HTTP | Server tự lưu cả response, **không** phụ thuộc header client |
| Ai cache | Browser, CDN, proxy (+ middleware) | Server (RAM mặc định, hoặc Redis) |
| Client gửi `no-cache` | Bị bỏ qua cache | Vẫn dùng cache |
| Invalidation | Không có (chờ `max-age`) | `EvictByTagAsync(tag)` |
| Chống stampede | Không | Có (resource locking, bật mặc định) |
| Dùng khi | Dữ liệu công khai, muốn CDN / browser cache | Cache cả endpoint trong API của mình |

**Cú pháp** — response caching

```csharp
builder.Services.AddResponseCaching();
app.UseResponseCaching();

[HttpGet]
[ResponseCache(Duration = 60, Location = ResponseCacheLocation.Any, VaryByQueryKeys = ["page"])]
public IActionResult Get(int page) => Ok(page);
// → Cache-Control: public,max-age=60
```

**Cú pháp** — output caching

```csharp
builder.Services.AddOutputCache(options =>
{
    options.AddPolicy("Events", b => b
        .Expire(TimeSpan.FromMinutes(1))
        .SetVaryByQuery("page", "pageSize")
        .Tag("events"));
});
app.UseOutputCache();   // sau UseCors, UseRouting, UseAuthentication, UseAuthorization

app.MapGet("/api/events", GetEvents).CacheOutput("Events");
app.MapPost("/api/events/{id:guid}/cancel", async (Guid id, IOutputCacheStore store, CancellationToken ct) =>
{
    // ... hủy sự kiện, lưu DB
    await store.EvictByTagAsync("events", ct);
    return Results.NoContent();
});
```

Controller: `[OutputCache(Duration = 30, Tags = ["products"])]`. Lưu ở Redis: gói `Microsoft.AspNetCore.OutputCaching.StackExchangeRedis` + `AddStackExchangeRedisOutputCache` (không phải `AddStackExchangeRedisCache`).

**Lưu ý** — Mặc định output cache:
- Chỉ cache `GET` / `HEAD` trả **200**; không cache response set cookie; không cache request **đã xác thực** (có `Authorization` / user authenticated).
- Hết hạn mặc định **60 giây**; key mặc định = toàn bộ URL (scheme, host, port, path, query).
- `UseOutputCache` đặt **trước** `UseAuthentication` / `UseAuthorization` → có thể trả nội dung đã cache cho người không có quyền.

## 12. Redis: khái niệm, Docker, kiểu dữ liệu

**Là gì** — Redis (REmote DIctionary Server) là **server** key → value **trong RAM**, nói chuyện qua TCP (cổng **6379**). Lệnh chạy **lần lượt trên một luồng chính** → mỗi lệnh nguyên tử (`INCR` hai client cùng lúc không mất số), nhưng một lệnh chậm chặn mọi client. Dùng cho: cache, session, rate limit / bộ đếm, khóa phân tán, hàng đợi đơn giản, pub/sub, bảng xếp hạng. **Không** phải database chính.

**Sơ đồ**

```mermaid
flowchart LR
    A1["TicketHub :5200"] -- "TCP 6379" --> R["Redis process - RAM"]
    A2["TicketHub :5201"] -- "TCP 6379" --> R
    R -. "RDB / AOF" .-> D[("đĩa")]
```

**Cú pháp** — chạy bằng Docker (không volume, có chủ ý: đây là cache)

```powershell
docker run -d --name tickethub-redis -p 6379:6379 redis:8-alpine
docker logs tickethub-redis                          # tìm "Ready to accept connections tcp"
docker exec -it tickethub-redis redis-cli            # phiên tương tác
docker exec -it tickethub-redis redis-cli MONITOR    # xem mọi lệnh app gửi
docker exec tickethub-redis redis-cli -n 15 DBSIZE   # -n: chọn database số 15 (0–15)
```

**Ví dụ** — dữ liệu sống tới đâu (đo thật, không volume)

| Thao tác | Key còn không | Vì sao |
|---|---|---|
| `docker stop` → `docker start` | **Còn**, TTL đếm tiếp | Tắt êm ghi `dump.rdb` vào lớp ghi; log `Done loading RDB, keys loaded: 1` |
| `docker rm -f` → `docker run` mới | **Mất** (`DBSIZE` = 0) | Container mới, lớp ghi mới |

TTL đếm tiếp qua restart vì Redis lưu **thời điểm** hết hạn, không phải "còn bao nhiêu giây".

**Kiểu dữ liệu**

| Kiểu | Giống C# | Dùng khi | Lệnh chính |
|---|---|---|---|
| **string** | `string` / `byte[]` | Giá trị cache, bộ đếm, khóa | `SET` `GET` `INCR` `MGET` |
| **hash** | `Dictionary<string,string>` | Object nhiều field (`IDistributedCache` dùng) | `HSET` `HGET` `HGETALL` `HDEL` |
| **list** | `LinkedList<string>` | Hàng đợi, log gần nhất | `LPUSH` `RPUSH` `LPOP` `RPOP` `LRANGE` |
| **set** | `HashSet<string>` | Tập không trùng, tag | `SADD` `SMEMBERS` `SISMEMBER` `SREM` |
| **sorted set** | `SortedSet` có điểm | Bảng xếp hạng, hàng đợi theo thời gian | `ZADD` `ZRANGE` `ZINCRBY` `ZREM` |

Lệnh phải đúng kiểu: `GET` một key hash → `WRONGTYPE Operation against a key holding the wrong kind of value`.

**Lưu ý**
- Redis 7.4 đổi giấy phép → cộng đồng tách **Valkey** (tương thích lệnh); Redis 8 thêm lại lựa chọn AGPL và gộp sẵn module (search, JSON, time series). Với `IDistributedCache` dùng như nhau.
- Mở rộng / chịu lỗi (biết tên): **replication** (primary → replica), **Sentinel** (tự chuyển primary khi sập), **Cluster** (chia key theo 16384 hash slot ra nhiều node).

→ README [2.G](README.md#g-redis-là-gì-buổi-32), [2.H](README.md#h-chạy-redis-bằng-docker--dữ-liệu-sống-tới-đâu-buổi-32), [2.I](README.md#i-nói-chuyện-với-redis-redis-cli-và-các-kiểu-dữ-liệu-buổi-32)

## 13. Redis: lệnh redis-cli

**Ví dụ** (đã chạy trên Redis 8)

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
| `EXISTS k` / `DEL k1 k2` / `UNLINK k` / `TYPE k` | Có không / xóa / xóa không chặn (giải phóng ở nền) / kiểu value |
| `EXPIRE k 60` / `PEXPIRE k 500` | Đặt TTL (giây / ms) |
| `TTL k` | Giây còn lại · **-1** không hết hạn · **-2** không tồn tại |
| `PERSIST k` | Bỏ TTL |
| `SCAN 0 MATCH tickethub:* COUNT 100` | Liệt kê từng đợt — trả cursor mới, lặp tới khi cursor = `0` |
| `KEYS pattern` | Liệt kê một lèo — **chỉ dev** |
| `DBSIZE` / `INFO memory` / `INFO stats` | Số key / RAM / hit, miss, evicted |
| `FLUSHDB` | Xóa mọi key database hiện tại — **cẩn thận** |
| `PUBLISH ch msg` / `SUBSCRIBE ch` | Pub/sub |
| `MONITOR` | In mọi lệnh server nhận — debug, không bật ở production |

**KEYS vs SCAN**

| | `KEYS pattern` | `SCAN cursor MATCH pattern COUNT n` |
|---|---|---|
| Cách chạy | Duyệt **toàn bộ** key một lần (O(N)) | Từng đợt nhỏ, trả cursor để gọi tiếp |
| Ảnh hưởng | Chặn server (một luồng) — triệu key là đứng hình | Không chặn lâu |
| Kết quả | Chính xác tại thời điểm | Có thể trả trùng; key thêm / xóa giữa chừng có thể thiếu |
| Dùng | Dev, debug | Production |

→ README [2.I](README.md#i-nói-chuyện-với-redis-redis-cli-và-các-kiểu-dữ-liệu-buổi-32), [3.C](README.md#c-redis-cho-chi-tiết-sự-kiện--tickethub-buổi-32)

## 14. Redis: persistence và eviction

**Persistence**

| | RDB (snapshot) | AOF (append-only file) |
|---|---|---|
| Cách lưu | Chụp toàn bộ RAM ra `dump.rdb` theo lịch | Ghi **mọi lệnh ghi** vào file, phát lại khi khởi động |
| Cấu hình | `save 3600 1 300 100 60 10000` (mặc định) | `appendonly yes`, `appendfsync everysec` (mặc định khi bật) |
| Mất dữ liệu khi sập | Từ lần chụp cuối (có thể vài phút) | Tối đa ~1 giây (`everysec`) |
| File / khởi động | Nhỏ, nạp nhanh | Lớn hơn, nạp chậm hơn (có rewrite nén lại) |

- `save 3600 1 300 100 60 10000` = "sau 3600 giây nếu ≥ 1 thay đổi, sau 300 giây nếu ≥ 100, sau 60 giây nếu ≥ 10000".
- Mặc định: RDB bật, AOF tắt (`appendonly no`). Redis **chỉ làm cache** → có thể tắt hết; làm store chính (session, hàng đợi) → bật AOF + volume.

**Eviction khi đầy RAM** — đặt `maxmemory` + `maxmemory-policy`. Mặc định 64-bit `maxmemory 0` (không giới hạn) và policy `noeviction`: chạm giới hạn thì lệnh ghi bị **lỗi OOM**, lệnh đọc vẫn chạy.

| Policy | Đẩy ra |
|---|---|
| `noeviction` | Không đẩy, ghi lỗi `OOM` (mặc định) |
| `allkeys-lru` | Key ít được dùng gần đây nhất, trong **mọi** key — mặc định hợp lý cho cache thuần |
| `allkeys-lfu` | Key ít được dùng **thường xuyên** nhất |
| `allkeys-lrm` | Key lâu nhất không bị **ghi** (Redis 8.6+) |
| `volatile-lru` / `volatile-lfu` / `volatile-lrm` | Như trên nhưng chỉ trong key **có TTL** |
| `volatile-ttl` | Key có TTL sắp hết nhất |
| `allkeys-random` / `volatile-random` | Ngẫu nhiên |

```bash
redis-cli CONFIG SET maxmemory 256mb
redis-cli CONFIG SET maxmemory-policy allkeys-lru
redis-cli CONFIG GET maxmemory-policy
```

**Lưu ý**
- `volatile-*` mà không key nào có TTL → hành xử như `noeviction`.
- LRU / LFU của Redis là **xấp xỉ** (lấy mẫu `maxmemory-samples`, mặc định 5), không phải LRU chính xác.

## 15. Dùng thẳng StackExchange.Redis

**Là gì** — `IDistributedCache` chỉ có get / set / refresh / remove. Cần `INCR`, khóa, hash, pub/sub → `IConnectionMultiplexer` (đăng ký **Singleton**, tạo một lần, thread-safe).

**Cú pháp**

```csharp
builder.Services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect("localhost:6379"));

var db = redis.GetDatabase();
await db.StringSetAsync("greeting", "xin chao", TimeSpan.FromSeconds(30));
long count = await db.StringIncrementAsync("counter");
bool acquired = await db.StringSetAsync("lock:order:1", "token", TimeSpan.FromSeconds(10), When.NotExists);
string? text = await db.StringGetAsync("greeting");
await db.KeyDeleteAsync("greeting");
```

**Lưu ý**
- Khóa phân tán: giá trị khóa là **token riêng** của người giữ; nhả khóa phải kiểm token rồi mới xóa (một lệnh nguyên tử, vd. script Lua / `LockReleaseAsync` của StackExchange.Redis) — không thì có thể xóa khóa của người khác khi khóa mình đã hết hạn.
- Connection string có `connectTimeout` (mặc định 5000 ms) — giảm để Redis sập không kéo request chờ lâu.

## 16. TicketHub: decorator, key phiên bản, invalidator

**Đặt cache ở đâu**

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

**Đăng ký** — TicketHub đăng ký tay, không dùng Scrutor

```csharp
// EventsModule (Infrastructure)
services.AddScoped<EventQueries>();                            // lớp thật, theo chính kiểu của nó
services.AddScoped<IEventQueries, CachedEventQueries>();       // ai xin IEventQueries nhận bản có cache
```

Dùng Scrutor (mục 10) thì một dòng: `services.Decorate<IEventQueries, CachedEventQueries>();`. Infrastructure chỉ phụ thuộc **interface** `IDistributedCache`; chọn Redis là việc của Api (composition root).

**Decorator** (rút gọn)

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

    // GetPublishedAsync: key phiên bản, TTL 1 phút; GetByOrganizerAsync: chuyển thẳng xuống inner
}
```

**Cache cái gì** — chỉ thứ **ai xem cũng như nhau**: không cache bản nháp (đo thật: cache bản nháp khi chủ xem → khách vô danh nhận **200** nội dung nháp thay vì 404), không cache `null`, không cache "sự kiện của tôi"; luôn truyền options (detail 5 phút, list 1 phút).

**Key phiên bản cho danh sách phân trang** — mỗi `page` / `pageSize` một key; `IDistributedCache` không có "xóa theo mẫu" → đổi **phiên bản** thay vì xóa.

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

| | |
|---|---|
| Được | "Xóa" mọi trang bằng **một** lệnh |
| Mất | Mỗi lần đọc thêm một lượt đọc key phiên bản; key cũ nằm thừa tới hết TTL (đo thật: `v0`, `v2395…`, `v9bc9…` cùng tồn tại) |
| Bắt buộc | Key danh sách **phải có TTL**; key phiên bản **không** hết hạn (mất thì quay về `"0"`, có thể đọc trúng `v0` cũ) |

- Key tạo từ giá trị **đã chuẩn hóa** (`EventQueries.Normalize`): `?page=0&pageSize=1000` → `v0:p1:s50` (đo thật).
- Không cache tổ hợp hiếm (lọc `from` / `to` → không tạo key nào) — chỉ cache **đường nóng**.

**Xóa cache: Application gọi, Infrastructure làm**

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

**Ví dụ** (đo thật bằng `MONITOR` khi hủy) — `UNLINK "tickethub:events:detail:<id>"` rồi `HMSET "tickethub:events:list:version" … "data" "<guid>"` **không** kèm `EXPIRE`. Ngay sau đó qua instance 5201: chi tiết `Cancelled`, danh sách không còn sự kiện; publish sự kiện mới → có trong danh sách ngay.

**Lưu ý** — Chỉ `Publish` và `Cancel` cần gọi: `Create` tạo nháp, `UpdateDetails` / `AddTicketType` chỉ chạy khi còn nháp — bản nháp không nằm trong cache nào. Gọi thêm ở đó không sai (thừa một lượt Redis) và an toàn hơn nếu luật Domain đổi.

→ README [2.K](README.md#k-đặt-cache-ở-đâu-decorator-ở-infrastructure-buổi-32), [2.N](README.md#n-danh-sách-nhiều-key-xóa-không-xuể--key-phiên-bản-buổi-33), [2.O](README.md#o-xóa-cache-ở-đâu-application-gọi-infrastructure-làm-buổi-33), [3.D](README.md#d-cache-danh-sách-và-invalidation--tickethub-buổi-33)

---

## 17. Chọn loại cache nào

| Tình huống | Chọn |
|---|---|
| Một instance, dữ liệu nhỏ, mất khi restart không sao | `IMemoryCache` |
| Nhiều instance (scale ngang, Kubernetes), cần nhất quán, sống qua deploy | Redis qua `IDistributedCache` |
| Muốn nhanh như RAM + chung như Redis + chống stampede + tag | `HybridCache` |
| Cache cả response một endpoint GET công khai | Output caching |
| Muốn browser / CDN cache | Response caching (`Cache-Control`) |
| Cần bộ đếm, khóa, hàng đợi, pub/sub | StackExchange.Redis trực tiếp |
| Dữ liệu phải luôn chính xác (số dư, tồn kho khi đặt) | **Không cache** |

**Nhược điểm của cache** (câu hỏi hay gặp): dữ liệu cũ, invalidation khó, thêm một phụ thuộc lúc chạy (Redis sập), tốn RAM, stampede, bug khó tái hiện, nguy cơ lộ dữ liệu nếu key thiếu người xem.

→ README [2.F](README.md#f-so-sánh-và-khi-nào-cần-buổi-30)

## 18. Bảng cấu hình và mặc định

**.NET**

| Cấu hình | Mặc định | Ghi chú |
|---|---|---|
| `MemoryCacheOptions.SizeLimit` | không giới hạn | Đặt thì mọi entry phải `SetSize` |
| `MemoryCacheOptions.ExpirationScanFrequency` | 1 phút | Quét entry hết hạn |
| `MemoryCacheEntryOptions.Priority` | `Normal` | `Low` / `Normal` / `High` / `NeverRemove` |
| `RedisCacheOptions.InstanceName` | trống | Tiền tố mọi key |
| StackExchange.Redis `connectTimeout` | 5000 ms | Redis sập → request chờ ngần này |
| `HybridCacheOptions.MaximumPayloadBytes` | 1 MB | Vượt → không cache |
| `HybridCacheOptions.MaximumKeyLength` | 1024 ký tự | Vượt → không cache |
| Output cache `DefaultExpirationTimeSpan` | 60 giây | |
| Output cache `SizeLimit` / `MaximumBodySize` | 100 MB / 64 MB | |
| Output cache resource locking | bật | `SetLocking(false)` để tắt |

**Redis**

| Cấu hình | Mặc định | Ghi chú |
|---|---|---|
| `port` | 6379 | |
| `databases` | 16 (0–15) | `redis-cli -n 15` |
| `maxmemory` | 0 (không giới hạn, 64-bit) | Cache thuần nên đặt |
| `maxmemory-policy` | `noeviction` | Cache thuần: `allkeys-lru` |
| `maxmemory-samples` | 5 | Độ chính xác LRU / LFU xấp xỉ |
| `save` | `3600 1 300 100 60 10000` | RDB |
| `appendonly` | `no` | AOF tắt |
| `appendfsync` | `everysec` | Khi bật AOF |

## 19. Bẫy hay gặp

| Triệu chứng | Nguyên nhân | Cách sửa | README |
|---|---|---|---|
| Thêm todo mà summary vẫn cũ | Chỉ `Remove` ở `CategoryService`, quên `TodoService` | Liệt kê mọi bảng phụ thuộc, tìm mọi chỗ ghi; TTL làm lưới | [4.A](README.md#a-quên-invalidation-ở-chỗ-ghi-xa-buổi-29) |
| Request sau thấy `Name = "HACKED"`, mất phần tử | Sửa object lấy từ `IMemoryCache` (cùng tham chiếu) | `IReadOnlyList<T>`, `record` bất biến, copy | [4.B](README.md#b-sửa-object-lấy-từ-cache-buổi-29) |
| 10 request đồng thời → 10 query | `GetOrCreateAsync` / `IDistributedCache` không khóa (stampede) | `HybridCache`, `SemaphoreSlim` theo key | [4.C](README.md#c-cache-stampede-buổi-29) |
| Dữ liệu cũ không bao giờ hết hạn | Chỉ dùng sliding, key đọc liên tục | Luôn kèm absolute làm trần | [4.D](README.md#d-chỉ-dùng-slidingexpiration-buổi-29) |
| 500 `Cache entry must specify a value for Size…` / RAM tăng dần | Đặt `SizeLimit` mà không `SetSize`; key động không giới hạn | Mọi entry `SetSize(...)`; chỉ cache key hữu hạn | [4.E](README.md#e-cache-không-giới-hạn-kích-thước-buổi-29) |
| 2 instance trả 2 con số khác nhau | Tưởng `AddDistributedMemoryCache` là cache chung | Redis (`AddStackExchangeRedisCache`) | [4.F](README.md#f-tưởng-adddistributedmemorycache-là-cache-chung-buổi-30) |
| `JsonException: The input does not contain any JSON tokens` | Deserialize khi `GetAsync` trả `null` | Luôn `if (bytes != null)` | [4.G](README.md#g-quên-kiểm-tra-null-khi-miss-buổi-30) |
| Sau deploy property ra mặc định / lỗi | Đổi class mà JSON cũ còn trong Redis | TTL; đổi key (`:v2`) khi đổi cấu trúc | [4.H](README.md#h-đổi-class-mà-cache-cũ-vẫn-còn-buổi-30) |
| Key của dev / staging / app khác đè nhau | Chung Redis, không tiền tố | `InstanceName` | [4.I](README.md#i-dùng-chung-một-redis-cho-nhiều-app--môi-trường-buổi-30) |
| 500 `FOREIGN KEY constraint failed` sau seed | Seed không xóa cache, Id cũ còn trong cache | Seed / import / job cũng phải xóa cache | [4.J](README.md#j-quên-xóa-cache-ở-api-seed--script-dữ-liệu-buổi-30-gặp-khi-làm-bài) |
| Khách vô danh thấy bản nháp (200 thay vì 404) | Cache kết quả phụ thuộc người xem, key chỉ có `id` | Chỉ cache dữ liệu công khai, hoặc đưa người xem vào key | [4.K](README.md#k-cache-kết-quả-phụ-thuộc-người-xem-buổi-32) |
| Redis tắt → chờ ~5,5 s rồi 500 | Lỗi cache ném thẳng ra ngoài | Bắt lỗi, coi như miss; giảm `connectTimeout`; health check | [4.L](README.md#l-redis-sập-kéo-api-sập-buổi-32) |
| Redis đứng hình, mọi client chờ | `KEYS *` trên nhiều key | `SCAN` | [4.M](README.md#m-dùng-keys--trên-redis-production-buổi-32) |
| `WRONGTYPE` khi `GET` key cache | Entry của `IDistributedCache` là hash | `TYPE` rồi `HGETALL` | [4.N](README.md#n-get-key-của-idistributedcache-ra-wrongtype-buổi-32) |
| Hủy sự kiện mà chi tiết vẫn `Published` 5 phút | Chưa có invalidation, TTL dài | Chưa xóa được thì TTL ngắn | [4.O](README.md#o-chưa-có-invalidation-mà-để-ttl-dài-buổi-32) |
| Lần 2 lỗi `JsonException`; key sống mãi; lộ nháp | `ToString()` thay JSON; thiếu options; thiếu điều kiện Draft | `Serialize` ↔ `Deserialize`, luôn truyền options; soi `HGETALL` / `TTL` | [4.P](README.md#p-ghi-cache-sai-cách-buổi-32-gặp-khi-làm-bài) |
| Thiếu connection string mà app vẫn chạy, `/health` 200 | `?? throw` nằm trong lambda options (chạy lười) | Đọc + kiểm config **ngoài** lambda; `ValidateOnStart` | [4.Q](README.md#q--throw-đặt-trong-lambda-options-buổi-32-gặp-khi-làm-bài) |
| Cache cũ sống tới hết TTL sau khi sửa | Xóa cache **trước** khi lưu DB | Lưu (commit) rồi mới xóa | [4.R](README.md#r-xóa-cache-trước-khi-lưu-db-buổi-33) |
| Use case / job / SQL tay mới → cache cũ | Quên gọi `InvalidateAsync` ở đường ghi mới | Một chỗ biết key (`EventCacheKeys`, `IEventCacheInvalidator`) | [4.S](README.md#s-quên-xóa-cache-ở-một-đường-ghi-buổi-33) |
| Cache phình, hit thấp, bị cố ý làm đầy | Key tạo từ input thô (`pageSize=51, 52…`) | Chuẩn hóa input trước khi tạo key | [4.T](README.md#t-key-cache-tạo-từ-input-thô-buổi-33) |
| DB đã lưu mà client nhận 500, bấm lại → 400 | Lỗi xóa cache thành lỗi request | Chỉ log, TTL tự lành; Outbox | [4.U](README.md#u-lỗi-xóa-cache-biến-thành-lỗi-của-request-buổi-33) |
| Mỗi miss 4 câu SQL thay vì 2 | Miss rồi gọi DB lần hai để trả | Gọi nguồn một lần, trả chính biến đó | [4.V](README.md#v-miss-xong-gọi-db-hai-lần-buổi-33-gặp-khi-làm-bài) |
| Lệnh ghi Redis lỗi `OOM` | Không đặt `maxmemory` / policy `noeviction`, key không TTL tích tụ | Mọi key cache có TTL; `allkeys-lru` | — |
| Cạn socket, kết nối liên tục | Tạo `IConnectionMultiplexer` mỗi request | Đăng ký Singleton | — |
| Output cache trả nội dung cho người không có quyền | `UseOutputCache` đặt trước `UseAuthentication` / `UseAuthorization` | Đặt sau | — |

## 20. Câu hỏi phỏng vấn

1. **Khi nào nên cache, khi nào không?** Đọc nhiều ghi ít, tốn công tạo, chấp nhận cũ một khoảng ngắn. Không cache số dư, tồn kho lúc đặt, kết quả phụ thuộc người xem. Đo: ~17 ms → ~0,4 ms. → [1](#1-cache-là-gì-khi-nào-nên-cache)
2. **Cache có nhược điểm gì?** Dữ liệu cũ, invalidation khó, thêm phụ thuộc lúc chạy, tốn RAM, stampede, bug khó tái hiện. → [17](#17-chọn-loại-cache-nào)
3. **`IMemoryCache` khác `IDistributedCache`?** RAM từng process, lưu tham chiếu, có `GetOrCreateAsync` ↔ kho chung, `byte[]` phải serialize, thêm lượt mạng. Nhiều instance dùng `IMemoryCache` thì `Remove` ở B không xóa RAM của A. → [9](#9-idistributedcache)
4. **Absolute và sliding? Bẫy của sliding?** Absolute hết hạn tại mốc cố định; sliding gia hạn mỗi lần đọc → đọc liên tục thì không bao giờ hết hạn; luôn kèm absolute. → [4](#4-expiration-ttl-và-eviction)
5. **Kể các pattern cache. Cache-aside hoạt động thế nào?** Cache-aside, read-through, write-through, write-behind, refresh-ahead. Cache-aside: đọc cache → miss thì DB → set kèm TTL; ghi thì lưu DB rồi xóa key. → [3](#3-pattern-đọc-ghi-cache)
6. **Khi ghi, xóa key hay cập nhật key?** Xóa: chỗ ghi chỉ cần biết key, không trùng code dựng DTO, không race đè bản cũ. → [3](#3-pattern-đọc-ghi-cache)
7. **Xóa cache trước hay lưu DB trước?** Lưu (commit) trước rồi xóa. Xóa trước → request đọc chen giữa nạp lại bản cũ. Vẫn còn khe hẹp và lỗi xóa sau commit → TTL làm lưới, cần chắc chắn thì Outbox. → [6](#6-thứ-tự-lưu-db-và-xóa-cache)
8. **Invalidate danh sách phân trang có rất nhiều key?** Key phiên bản: đổi version → mọi key cũ không ai đọc, tự hết TTL. Hoặc tag (HybridCache / output cache). → [16](#16-tickethub-decorator-key-phiên-bản-invalidator)
9. **Cache stampede, avalanche, penetration là gì?** Một key nóng hết hạn → dồn DB; nhiều key hết hạn cùng lúc; dò key không tồn tại. Chống: một request nạp (lock / HybridCache), TTL jitter, negative caching / Bloom filter. → [7](#7-stampede-penetration-avalanche)
10. **HybridCache giải quyết gì?** L1 RAM + L2 distributed, `GetOrCreateAsync` có sẵn, tự serialize, chống stampede trong một instance, tag. L1 các instance không tự đồng bộ → L1 ngắn. → [10](#10-hybridcache)
11. **Output caching khác response caching?** Response caching chỉ đặt `Cache-Control` cho browser / CDN, không invalidate được. Output caching lưu response ở server, xóa theo tag, có resource locking, mặc định không cache request đã xác thực. → [11](#11-output-caching-và-response-caching)
12. **Vì sao Redis nhanh? Có phải database chính không?** RAM + lệnh chạy lần lượt trên một luồng chính (nguyên tử, không khóa); một lệnh chậm chặn mọi client → `SCAN` thay `KEYS`. Không phải DB chính. → [12](#12-redis-khái-niệm-docker-kiểu-dữ-liệu)
13. **RDB và AOF?** RDB chụp theo lịch, nhỏ, mất từ lần chụp cuối; AOF ghi mọi lệnh ghi, mất tối đa ~1 giây với `everysec`. Mặc định RDB bật, AOF tắt. → [14](#14-redis-persistence-và-eviction)
14. **Redis đầy RAM thì sao?** Mặc định `noeviction`: ghi lỗi OOM. Cache thuần: `maxmemory` + `allkeys-lru`, mọi key có TTL. → [14](#14-redis-persistence-và-eviction)
15. **`IDistributedCache` lưu gì trong Redis? `InstanceName` để làm gì?** Hash 3 field `data` / `absexp` / `sldexp` + `EXPIRE`; `InstanceName` là tiền tố để nhiều app / môi trường không đè key. → [9](#9-idistributedcache)
16. **Redis sập thì API có sập theo không?** Mặc định có: chờ ~5,5 s rồi 500. Bắt lỗi cache coi như miss, giảm `connectTimeout`, health check — cache là tối ưu, không được thành điểm chết. → [9](#9-idistributedcache)
17. **Trong project bạn đặt cache ở đâu?** Decorator `CachedEventQueries : IEventQueries` ở Infrastructure; chỉ cache dữ liệu công khai; detail 5 phút, list 1 phút; `IEventCacheInvalidator` gọi **sau** `SaveChangesAsync` khi Publish / Cancel. → [16](#16-tickethub-decorator-key-phiên-bản-invalidator)
18. **Làm khóa phân tán bằng Redis thế nào?** `SET lock token NX EX 10`; nhả khóa kiểm đúng token rồi mới xóa (nguyên tử); khóa có hạn để người giữ sập không khóa mãi. → [15](#15-dùng-thẳng-stackexchangeredis)
19. **Đo hiệu quả cache thế nào?** Hit ratio (`keyspace_hits / (hits + misses)`), `evicted_keys`, thời gian phản hồi trước / sau (`X-Elapsed-Ms`). → [1](#1-cache-là-gì-khi-nào-nên-cache)

## 21. Nguồn

- Caching overview (ASP.NET Core): https://learn.microsoft.com/aspnet/core/performance/caching/overview
- In-memory cache: https://learn.microsoft.com/aspnet/core/performance/caching/memory
- Distributed cache (Redis, SQL Server, Postgres): https://learn.microsoft.com/aspnet/core/performance/caching/distributed
- HybridCache: https://learn.microsoft.com/aspnet/core/performance/caching/hybrid
- Output caching: https://learn.microsoft.com/aspnet/core/performance/caching/output
- Response caching middleware: https://learn.microsoft.com/aspnet/core/performance/caching/middleware
- Redis — key eviction: https://redis.io/docs/latest/develop/reference/eviction/
- Redis — persistence (RDB, AOF): https://redis.io/docs/latest/operate/oss_and_stack/management/persistence/
- Redis — lệnh (`SET`, `SCAN`, `UNLINK`…): https://redis.io/docs/latest/commands/
- Redis — distributed lock: https://redis.io/docs/latest/develop/clients/patterns/distributed-locks/
- StackExchange.Redis — cấu hình: https://stackexchange.github.io/StackExchange.Redis/Configuration
- Image Docker chính thức: https://hub.docker.com/_/redis
