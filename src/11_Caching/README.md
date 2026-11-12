# Mục 11: Caching — IMemoryCache, Distributed Cache, Redis

> Roadmap: [roadmap.sh/aspnet-core](https://roadmap.sh/aspnet-core) → Caching · Kế hoạch TECH: buổi #29–30, #32–33
>
> Phiên bản: .NET 10, `Microsoft.Extensions.Caching.Memory` / `IDistributedCache` (có sẵn trong ASP.NET Core), EF Core 10.0.14 + SQLite, Scrutor 7.0.0; buổi 32–33: Redis 8.10 (`redis:8-alpine`), `Microsoft.Extensions.Caching.StackExchangeRedis` 10.0.14.
>
> Buổi 29–30 dùng 2 project chép từ `TodoApi` mục 10 (Controller → Service → Repository): [CachingApi/](CachingApi/) (buổi 29, cổng **5111**) và [DistributedCacheDemo/](DistributedCacheDemo/) (buổi 30, cổng **5112**, instance thứ hai 5113). Buổi 32–33 làm **trên repo [TicketHub](https://github.com/Duon0402/TicketHub)** (cache chi tiết + danh sách sự kiện, module Events).
>
> Tra nhanh: [CHEATSHEET.md](CHEATSHEET.md)

---

## 1. Mục tiêu bài học (Why & What)

- **Vấn đề giải quyết**:
  - *(Buổi 29)* Cache một endpoint đọc nhiều bằng `IMemoryCache`, **đo** thời gian trước / sau thay vì đoán.
  - *(Buổi 29)* Hiểu hai câu hỏi khó nhất của cache: **khi nào hết hạn** và **xóa cache khi dữ liệu đổi** (invalidation).
  - *(Buổi 29)* Biết giới hạn của cache trong RAM — nền cho buổi 30 (Distributed Cache).
  - *(Buổi 30)* Thấy tận mắt vấn đề của cache trong RAM khi chạy **nhiều instance**: mỗi instance một cache, ghi ở instance này thì instance kia vẫn trả dữ liệu cũ.
  - *(Buổi 30)* Viết cache-aside bằng `IDistributedCache`: `byte[]` + tự serialize, không có `GetOrCreateAsync`.
  - *(Buổi 30)* Biết khi nào phải chuyển sang distributed cache, khi nào `IMemoryCache` vẫn đủ.
  - *(Buổi 32)* Chạy Redis bằng Docker, tự gõ lệnh trong `redis-cli` để hiểu Redis là gì chứ không chỉ "một cái cache"; soi xem `IDistributedCache` thực sự ghi gì vào Redis.
  - *(Buổi 32)* Cache chi tiết sự kiện TicketHub bằng **decorator** — đặt cache đúng tầng, không sửa endpoint hay lớp query; chỉ cache thứ ai xem cũng như nhau.
  - *(Buổi 32)* Thấy tận mắt: hai instance dùng chung một cache; dữ liệu cũ khi chưa có invalidation; Redis sập thì API ra sao.
  - *(Buổi 33)* Cache danh sách có phân trang — **một thay đổi ảnh hưởng nhiều key** → key phiên bản.
  - *(Buổi 33)* Xóa cache đúng lúc: **lưu DB → xóa cache**, các khe hở còn lại, vì sao vẫn giữ TTL làm lưới an toàn.

- **Vị trí trong lộ trình**:
  - Dựa trên mục 10: `IMemoryCache` là Singleton inject vào service Scoped (dài vào ngắn — không phải captive dependency).
  - Buổi 32–33 học sau Docker (mục 12) và Clean Architecture (mục 13), làm trên TicketHub (mục 14).
  - Sau mục này: Outbox (#68) giải quyết "lưu DB rồi việc phụ (xóa cache, gửi message) lỗi"; Kubernetes nhiều replica (#109) — lúc đó cache chung là bắt buộc.

---

## 2. Bản chất kỹ thuật & Cơ chế bên dưới (Under the Hood)

### A. Cache là gì, cache cái gì (buổi 29)

Cache = giữ **bản sao kết quả** ở chỗ đọc nhanh hơn nguồn gốc, để lần sau khỏi tính / query lại.

```
Request ──► Service ──► cache có key? ──có──► trả bản trong RAM            (~0,4 ms)
                              │
                              └─không─► Repository ──► SQLite ──► lưu vào cache ──► trả  (~17 ms)
```

Đáng cache khi:
- **Đọc nhiều, ghi ít** — summary category: ai mở trang cũng gọi, dữ liệu ít đổi.
- **Tốn công tạo** — query đếm trên 100.000 todo, gọi API ngoài, tính toán nặng.
- **Chấp nhận được dữ liệu cũ trong một khoảng ngắn** — số liệu thống kê lệch vài giây không sao; số dư tài khoản thì không.

### B. `IMemoryCache` (buổi 29)

- Đăng ký: `builder.Services.AddMemoryCache();` → **Singleton**, dữ liệu nằm trong **RAM của chính process** đang chạy. `AddControllers()` **không** tự đăng ký (đã thử: thiếu dòng này → app không khởi động, `Unable to resolve service for type 'Microsoft.Extensions.Caching.Memory.IMemoryCache'`).
- Lưu **tham chiếu** tới object (không serialize) → đọc gần như tức thì, nhưng ai sửa object lấy ra là sửa luôn bản trong cache (bẫy 4.B).

| API | Dùng khi |
|---|---|
| `GetOrCreateAsync(key, async entry => { ...; return value; })` | Cách hay dùng nhất: có thì trả, không có thì chạy factory rồi lưu |
| `TryGetValue(key, out value)` + `Set(key, value, options)` | Tự viết luồng "đọc → không có → tạo → lưu" |
| `Remove(key)` | Xóa khi dữ liệu nguồn đổi (invalidation) |

Hết hạn (đặt trên `entry` trong factory, hoặc qua `MemoryCacheEntryOptions`):

| Kiểu | Ý nghĩa | Rủi ro |
|---|---|---|
| `AbsoluteExpirationRelativeToNow = 60s` | Hết hạn sau đúng 60 giây kể từ lúc lưu | Dữ liệu cũ tối đa 60 giây |
| `SlidingExpiration = 2s` | Hết hạn nếu **không ai đọc** trong 2 giây; mỗi lần đọc gia hạn | Được đọc liên tục thì **không bao giờ** hết hạn (đã thử: đọc mỗi giây trong 6 giây → factory chỉ chạy 1 lần) |
| Cả hai | Sliding cho dữ liệu hay dùng, absolute làm trần | Cách an toàn khi dùng sliding |

### C. Invalidation — xóa cache khi dữ liệu đổi (buổi 29)

Hết hạn theo thời gian chỉ giới hạn **độ cũ**; muốn người dùng thấy ngay thay đổi của mình thì **mọi chỗ ghi** dữ liệu mà cache phụ thuộc phải `Remove(key)` sau khi lưu thành công.

Summary category đếm todo → phụ thuộc **hai bảng**:

| Thao tác | Ở đâu | Làm summary cũ? |
|---|---|---|
| Tạo / xóa category | `CategoryService` | Có |
| Tạo / sửa / xóa todo | `TodoService` | Có — dễ quên nhất (đã thử: thêm todo, summary vẫn số cũ) |

Đặt key ở một chỗ (`CacheKeys.CategorySummary`) để nơi ghi và nơi xóa không lệch nhau.

### D. Cache trong RAM khi có nhiều instance (buổi 30)

```
                 ┌──► Instance A (RAM: summary total = 500)  ← vẫn cũ
Client ──► LB ───┤
                 └──► Instance B (RAM: summary total = 501)  ← vừa ghi ở đây, đã Remove
                           │
                     cùng 1 database
```

- `IMemoryCache` nằm trong RAM của **từng process**. `Remove` ở instance B chỉ xóa cache của B; A không biết gì → trả dữ liệu cũ tới khi hết hạn.
- Load balancer chia request lần lượt → cùng một người dùng F5 hai lần có thể thấy hai con số khác nhau.
- Restart / deploy instance → cache của nó mất sạch, request đầu lại chạm database.

### E. `IDistributedCache` — một kho cache chung (buổi 30)

Distributed cache là cache nằm **ngoài** process (Redis, SQL Server…), mọi instance cùng đọc / ghi một chỗ → `Remove` ở B thì A cũng thấy.

`IDistributedCache` là interface chung cho các kho đó. Code service viết một lần, đổi kho chỉ đổi một dòng đăng ký:

```csharp
builder.Services.AddDistributedMemoryCache();      // RAM của process — chỉ để dev / test
// builder.Services.AddStackExchangeRedisCache(o => o.Configuration = "localhost:6379");   // buổi #32
```

API chỉ làm việc với `byte[]` theo key:

| Hàm | Ý nghĩa |
|---|---|
| `GetAsync(key)` | trả `byte[]`, **`null` khi không có / hết hạn** |
| `SetAsync(key, bytes, options)` | lưu, options là `DistributedCacheEntryOptions` (absolute / sliding như buổi 29) |
| `RemoveAsync(key)` | xóa — dùng cho invalidation |
| `RefreshAsync(key)` | gia hạn sliding mà không đọc dữ liệu |
| `GetStringAsync` / `SetStringAsync` | extension có sẵn cho `string` (UTF-8). **Không** có bản generic `GetAsync<T>` |

Vì kho nằm ngoài process nên không lưu được object .NET, phải **serialize** (vd. `JsonSerializer.SerializeToUtf8Bytes`) khi ghi và **deserialize** khi đọc.

### F. So sánh và khi nào cần (buổi 30)

| | `IMemoryCache` | `IDistributedCache` (Redis) |
|---|---|---|
| Nằm ở đâu | RAM của từng process | Kho riêng, mọi instance dùng chung |
| Lưu gì | tham chiếu object | `byte[]` — phải serialize |
| Sửa object lấy ra | sửa luôn bản trong cache (bẫy 4.B buổi 29) | không ảnh hưởng — mỗi lần đọc là object mới |
| API | `GetOrCreateAsync` có sẵn | tự viết get → miss → query → set |
| Restart app | mất cache | còn (kho nằm ngoài app) |
| Nhiều instance | mỗi instance một bản, lệch nhau | một bản chung |
| Tốc độ | nhanh nhất | thêm serialize + một lượt mạng tới kho |

- **Một instance**, dữ liệu nhỏ, chấp nhận mất cache khi restart → `IMemoryCache` là đủ, đơn giản hơn.
- **Từ 2 instance trở lên** (scale ngang, Kubernetes) mà dữ liệu cache phải nhất quán, hoặc muốn cache sống qua deploy → distributed cache (thường là Redis).
- Còn có `HybridCache` (.NET 9+): RAM làm tầng 1, distributed làm tầng 2, có sẵn chống stampede — nhắc tên để biết, chưa học.


### G. Redis là gì (buổi 32)

**Redis** (REmote DIctionary Server) là một **server** lưu dữ liệu dạng **key → value trong RAM**, nói chuyện qua mạng (cổng mặc định **6379**).

```
 TicketHub :5200 ──┐                          ┌──────────── Redis (một process riêng) ──────────────┐
                   ├── TCP 6379 ── lệnh ──►   │  RAM:  "tickethub:events:detail:6f1c…" → hash        │
 TicketHub :5201 ──┘   (SET, GET, HMGET…)     │        "greeting" → "xin chao"                       │
                                              │  (tùy chọn) chụp RAM xuống đĩa: dump.rdb             │
                                              └─────────────────────────────────────────────────────┘
```

| Đặc điểm | Ý nghĩa với mình |
|---|---|
| Dữ liệu nằm trong **RAM** | đọc / ghi cỡ micro giây; tốn RAM, không hợp để chứa dữ liệu gốc |
| Là **process riêng**, truy cập qua mạng | mọi instance của app dùng **chung** → đúng thứ buổi 30 cần (mục 2.D) |
| Mỗi lệnh chạy **lần lượt trên một luồng chính** | mỗi lệnh là nguyên tử (`INCR` hai client cùng lúc không mất số); nhưng một lệnh chậm (`KEYS *` trên triệu key) chặn **mọi** client (bẫy 4.M) |
| Key có **TTL** (thời gian sống) | Redis tự xóa key hết hạn — hợp với cache |
| Nhiều **kiểu value** (mục I) | không chỉ string: hash, list, set, sorted set… |

Redis thường dùng làm: **cache** (buổi này), lưu session, đếm / rate limit, khóa phân tán, hàng đợi đơn giản, pub/sub. Bản thân Redis **không phải** database chính — dữ liệu gốc vẫn ở PostgreSQL.

> Biết tên: Redis 7.4 đổi giấy phép, cộng đồng tách ra bản **Valkey** (tương thích lệnh); Redis 8 thêm lại giấy phép mã nguồn mở AGPL và gộp sẵn các module (search, JSON, time series — thấy trong log khi container khởi động). Với `IDistributedCache` cả hai dùng như nhau.

### H. Chạy Redis bằng Docker — dữ liệu sống tới đâu (buổi 32)

```
docker run -d --name tickethub-redis -p 6379:6379 redis:8-alpine
```

Giống PostgreSQL ở buổi 31 nhưng **không gắn volume** — có chủ ý: đây là cache, mất thì app hỏi lại database.

Redis mặc định vẫn **chụp RAM xuống file** `/data/dump.rdb` (kiểu lưu RDB, cấu hình `save 3600 1 300 100 60 10000` = "sau 3600 giây nếu có ≥1 thay đổi…") và chụp thêm lần cuối khi tắt êm. File này nằm trong **lớp ghi của container** (buổi 31 mục 2.C), nên:

| Thao tác | Key còn không | Vì sao |
|---|---|---|
| `docker stop` → `docker start` | **còn** | tắt êm → ghi `dump.rdb`; khởi động lại → log `Done loading RDB, keys loaded: 1` |
| `docker rm` → `docker run` mới | **mất** | container mới, lớp ghi mới, không có `dump.rdb` |

TTL tiếp tục đếm qua lần khởi động lại (Redis lưu thời điểm hết hạn, không phải "còn bao nhiêu giây").

### I. Nói chuyện với Redis: `redis-cli` và các kiểu dữ liệu (buổi 32)

`redis-cli` là client dòng lệnh có sẵn trong image. Lệnh cơ bản (gõ thử ở bước 2):

| Lệnh | Làm gì | Ví dụ kết quả |
|---|---|---|
| `PING` | kiểm tra kết nối | `PONG` |
| `SET k v` / `GET k` | ghi / đọc **string** | `OK` / `"xin chao"` |
| `EXPIRE k 10` / `TTL k` | đặt / xem thời gian sống (giây) | `TTL`: số giây còn lại · **-1** = không hết hạn · **-2** = key không tồn tại |
| `INCR k` | cộng 1, nguyên tử | `(integer) 6` |
| `DEL k` | xóa | số key đã xóa |
| `TYPE k` | kiểu của value | `string`, `hash`… |
| `KEYS pattern` / `SCAN 0 MATCH pattern` | liệt kê key | `KEYS` duyệt hết một lèo; `SCAN` duyệt từng đợt (bẫy 4.M) |
| `MONITOR` | in **mọi lệnh** server nhận được, theo thời gian thực | công cụ debug — xem app gửi gì |

Các kiểu value hay gặp:

| Kiểu | Giống gì trong C# | Dùng khi |
|---|---|---|
| **string** | `byte[]` / `string` | cache một giá trị, bộ đếm |
| **hash** | `Dictionary<string, string>` (các field) | một object nhiều trường — `IDistributedCache` dùng kiểu này (mục J) |
| list | `LinkedList<string>` | hàng đợi |
| set | `HashSet<string>` | tập không trùng |
| sorted set | `SortedSet` có điểm số | bảng xếp hạng |

Lệnh phải đúng kiểu: `GET` một key kiểu hash → `WRONGTYPE Operation against a key holding the wrong kind of value` (bẫy 4.N).

### J. `IDistributedCache` trên Redis — .NET ghi gì vào đó (buổi 32)

Đổi kho chỉ là đổi dòng đăng ký (buổi 30 mục 2.E):

```csharp
// Program.cs (Api) — composition root chọn kho
builder.Services.AddStackExchangeRedisCache(options =>
{
    options.Configuration = builder.Configuration.GetConnectionString("Redis");   // "localhost:6379"
    options.InstanceName = "tickethub:";                                           // tiền tố mọi key
});
```

Một lần `SetStringAsync("events:detail:6f1c…", json, 5 phút)` — xem bằng `MONITOR` (đã chạy thật):

```
HMGET  "tickethub:events:detail:6f1c…" "absexp" "sldexp" "data"          ← GetStringAsync: đọc 3 field, miss → (nil)
HMSET  "tickethub:events:detail:6f1c…" "absexp" "639298911155762697" "sldexp" "-1" "data" "{\"Id\":…}"
EXPIRE "tickethub:events:detail:6f1c…" "300"                              ← Redis tự xóa sau 300 giây
HMGET  "tickethub:events:detail:6f1c…" "absexp" "sldexp" "data"          ← lần sau: hit
```

| Thấy gì | Nghĩa là |
|---|---|
| Key = `InstanceName` + key của mình | `tickethub:` + `events:detail:{id}` → nhiều app chung một Redis không đè nhau (buổi 30 bẫy 4.I). Dấu `:` chỉ là quy ước đặt tên, Redis không có thư mục |
| Kiểu **hash**, 3 field | `data` = bytes mình đưa; `absexp` = hạn tuyệt đối (ticks, `-1` = không có); `sldexp` = sliding (ticks, `-1` = không có) |
| `EXPIRE` | Redis tự dọn khi hết hạn; với sliding, mỗi lần đọc thư viện gọi lại `EXPIRE` để gia hạn |
| Kết nối **lười** | kết nối mở ở **request đầu tiên** dùng cache (không phải lúc app khởi động) → request đầu chậm hơn (đo được ~0,65 s gồm kết nối Redis + hỏi DB, các lần sau ~15 ms) |

`IDistributedCache` chỉ là interface; Redis còn làm được nhiều thứ hơn (INCR, list, pub/sub…) — khi cần thì dùng thẳng `IConnectionMultiplexer` của StackExchange.Redis. Buổi này chỉ cần cache.

### K. Đặt cache ở đâu: decorator ở Infrastructure (buổi 32)

Ba chỗ có thể chèn cache cho chi tiết sự kiện:

| Chỗ | Vấn đề |
|---|---|
| Trong endpoint | endpoint phình ra, chi tiết kỹ thuật lẫn vào tầng giao tiếp |
| Trong `EventQueries` | lớp đọc database kiêm luôn cache → khó test riêng, khó tắt cache |
| **Decorator** `CachedEventQueries : IEventQueries` bọc `EventQueries` | ✅ endpoint vẫn xin `IEventQueries`, `EventQueries` không đổi một dòng; bỏ cache = sửa một dòng đăng ký |

```
Endpoint ──IEventQueries──► CachedEventQueries ──miss──► EventQueries ──► PostgreSQL
                                   │ hit
                                   └──► IDistributedCache ──► Redis
```

Đăng ký (đã làm sẵn trong `EventsModule`):

```csharp
services.AddScoped<EventQueries>();                            // lớp thật, đăng ký theo chính kiểu của nó
services.AddScoped<IEventQueries, CachedEventQueries>();       // ai xin IEventQueries nhận bản có cache
```

Theo dependency rule (mục 13, 2.B): Infrastructure chỉ phụ thuộc **interface** `IDistributedCache`; chọn Redis là việc của Api. (Scrutor — buổi 28 — có sẵn `Decorate<IEventQueries, CachedEventQueries>()` làm việc này; ở đây đăng ký tay cho thấy rõ cơ chế.)

**Cache cái gì — chỉ thứ ai xem cũng giống nhau.** `GetDetailAsync(id, viewerSub)` trả kết quả **phụ thuộc người xem**: bản nháp chỉ chủ sự kiện thấy. Key chỉ có `id` → nếu cache bản nháp khi chủ xem, khách đọc trúng key đó là **lộ bản nháp** (đã chạy thử: khách vô danh nhận 200 kèm nội dung nháp thay vì 404). Quy tắc:

- Chỉ ghi cache khi kết quả **công khai** (Status khác Draft).
- Không cache `null` (id không tồn tại) — để đơn giản; hệ thật có khi cache cả "không có" trong thời gian ngắn để chặn bị dò id liên tục.
- `GetByOrganizerAsync` (sự kiện của tôi) không cache — ban tổ chức cần thấy thay đổi ngay.

### L. Hết hạn thay cho invalidation — và cái giá (buổi 32)

Buổi này chỉ đặt **hết hạn tuyệt đối 5 phút**, chưa xóa cache khi dữ liệu đổi. Hậu quả có thể thấy ngay: hủy một sự kiện đang bán → trang chi tiết vẫn báo `Published` tới khi hết 5 phút. Buổi #33 thêm invalidation (xóa key khi cập nhật / hủy).

Còn một rủi ro mới: **Redis thành một phụ thuộc lúc chạy**. Đã chạy thử `docker stop` Redis:

- `GET /api/events/{id}` (có cache) → chờ ~5,5 giây rồi **500** (`RedisConnectionException ... ConnectTimeout`, mặc định chờ kết nối 5000 ms).
- `GET /api/events` (chưa cache) → vẫn 200.
- Bật Redis lại → API **tự nối lại**, không cần khởi động lại app.

Cache là thứ "có thì nhanh, không có vẫn chạy" — để cache sập kéo cả API sập là ngược (bẫy 4.L).


### M. Cache-aside đủ vòng: đọc và ghi (buổi 33)

Buổi 29–32 mới làm nửa **đọc** của cache-aside. Đủ vòng:

```
Đọc:  app ──GET key──► cache ── hit ──► trả
                          └── miss ──► DB ──► SET key (TTL) ──► trả
Ghi:  app ──► DB (lưu, commit) ──► XÓA key liên quan ──► lần đọc sau miss, lấy dữ liệu mới
```

Khi ghi, có hai lựa chọn với cache:

| Cách | Làm gì | Vấn đề |
|---|---|---|
| **Xóa** key (chọn cách này) | `RemoveAsync(key)` | lần đọc sau tốn một lượt DB — chấp nhận được |
| Cập nhật key | dựng lại DTO rồi `SetAsync` | phải biết đúng mọi key bị ảnh hưởng và dựng đúng DTO ở chỗ ghi (trùng code query); hai request ghi cùng lúc có thể ghi đè bản cũ lên bản mới |

Xóa đơn giản và an toàn hơn: chỗ ghi chỉ cần biết **key nào**, không cần biết **dữ liệu mới trông ra sao**.

### N. Danh sách: nhiều key, xóa không xuể → key phiên bản (buổi 33)

Danh sách có phân trang → mỗi tổ hợp `page`, `pageSize` là một key. Hủy một sự kiện thì nó có thể nằm ở **bất kỳ trang nào** → phải xóa **mọi** key danh sách.

`IDistributedCache` chỉ có `RemoveAsync(key)` từng key, **không** có "xóa theo mẫu" (`events:list:*`). Dùng thẳng Redis thì có `SCAN` + `DEL` nhưng chậm và rắc rối (bẫy 4.M buổi 32).

Cách lách — **key phiên bản** (namespace versioning):

```
events:list:version  = "0"                   ← một key nhỏ, không hết hạn

Đọc trang 1:  version = GET events:list:version  → "0"
              key     = events:list:v0:p1:s20    → cache-aside như thường

Hủy sự kiện:  SET events:list:version = "2395292c…"    (Guid mới)

Đọc trang 1:  version = "2395292c…" → key = events:list:v2395292c…:p1:s20 → miss → DB → dữ liệu mới
              events:list:v0:p1:s20 vẫn còn trong Redis nhưng KHÔNG ai đọc nữa → tự hết hạn theo TTL
```

| | |
|---|---|
| Được | "xóa" mọi trang bằng **một** lệnh, không cần biết có bao nhiêu key |
| Mất | mỗi lần đọc danh sách thêm một lượt đọc key phiên bản; key cũ nằm thừa tới hết TTL (đã chạy thử: thấy `v0`, `v2395…`, `v9bc9…` cùng tồn tại) |
| Bắt buộc | key danh sách **phải có TTL** — không thì key cũ nằm mãi, Redis đầy dần |

Hai quyết định đi kèm (có trong khung):

- **Key tạo từ giá trị đã kẹp** (`EventQueries.Normalize`): `pageSize=1000` và `pageSize=50` cho cùng dữ liệu → cùng key `…:s50`. Tạo key từ input thô thì client gửi `pageSize=51, 52, 53…` đẻ ra vô số key giống hệt nhau.
- **Không cache khi có lọc ngày** (`from` / `to`): tổ hợp ngày gần như vô hạn, ít người dùng → cache chỉ tốn RAM. Cache **đường nóng** (trang chủ, vài trang đầu), phần còn lại hỏi DB.

Danh sách chỉ gồm sự kiện **chưa diễn ra** (`StartsAt > now`) → kể cả không ai sửa gì, kết quả vẫn đổi theo thời gian. TTL danh sách để ngắn (**1 phút**): sự kiện vừa bắt đầu có thể còn hiện tối đa 1 phút — chấp nhận được.

### O. Xóa cache ở đâu: Application gọi, Infrastructure làm (buổi 33)

Chỗ biết "dữ liệu vừa đổi" là **use case** trong `OrganizerEventService` (Application). Nhưng Application không được biết Redis hay key (dependency rule) → thêm một interface theo đúng kiểu đảo chiều phụ thuộc:

```csharp
// Application — chỉ nói "sự kiện này vừa đổi"
public interface IEventCacheInvalidator
{
    Task InvalidateAsync(Guid eventId, CancellationToken cancellationToken);
}

// Infrastructure — biết cache gì, key nào
public class EventCacheInvalidator(IDistributedCache cache) : IEventCacheInvalidator { ... }
```

Mọi key đặt ở **một chỗ** (`EventCacheKeys`): chỗ đọc (`CachedEventQueries`) và chỗ xóa (`EventCacheInvalidator`) dùng chung hàm tạo key — gõ tay chuỗi ở hai nơi thì sửa một nơi, quên nơi kia là cache không bao giờ bị xóa.

**Use case nào cần xóa?** Chỉ những thay đổi mà **khách có thể đang xem từ cache**. Bản nháp không bao giờ được cache (buổi 32 mục 2.K), và Domain chỉ cho sửa / thêm hạng vé khi còn nháp → câu đoán 4.

### P. Thứ tự lưu DB và xóa cache — các khe hở (buổi 33)

**Xóa TRƯỚC khi lưu — sai:**

```
Request ghi (hủy):   xóa cache ─────────────── lưu DB (Cancelled)
Request đọc:                    miss → đọc DB (còn Published) → ghi cache "Published"
                                                                    ↑ cache cũ, sống tới hết TTL
```

**Xóa SAU khi lưu — đúng**, nhưng vẫn còn khe hẹp:

```
Request đọc:   miss → đọc DB (Published) ................................ ghi cache "Published"
Request ghi:                         lưu DB (Cancelled) → xóa cache
```

Request đọc đọc DB trước khi ghi xong, nhưng ghi cache **sau** khi cache đã bị xóa → cache cũ. Hiếm (cần hai request đan nhau đúng khoảnh khắc) → chấp nhận, **TTL là lưới an toàn** cuối cùng: tệ nhất sai bằng đúng TTL.

**Xóa cache lỗi sau khi DB đã lưu** (đã chạy thử — tắt Redis rồi hủy sự kiện):

- DB đã `Cancelled` nhưng client nhận **500** sau ~6 giây → client tưởng chưa hủy, bấm lại → `400 Event is already cancelled`.
- Phiên bản danh sách không đổi → danh sách vẫn hiện sự kiện tới hết TTL (1 phút).

DB và Redis là **hai hệ riêng**, không có transaction chung → không bao giờ "lưu cả hai hoặc không gì cả". Hệ thật xử lý bằng: bắt lỗi xóa cache, ghi log, trả thành công (dữ liệu chính đã đúng, cache tự lành theo TTL); hoặc ghi "việc cần xóa cache" vào DB cùng transaction rồi job nền làm sau (Outbox — buổi #68).

---

## 3. Code & Kịch Bản Thực Hành (Code & Verify)

### A. Cache summary category bằng `IMemoryCache` — `CachingApi` (buổi 29)

**Đã tạo sẵn:**
- Thư mục mục mới `src/11_Caching/`, project [CachingApi/](CachingApi/) chép từ `TodoApi` mục 10 (namespace `CachingApi`, cổng **5111**), đã thêm vào `learning-notes.slnx`.
- `Middleware/RequestTimingMiddleware.cs`: đo thời gian mỗi request, trả header **`X-Elapsed-Ms`**.
- `Services/CacheKeys.cs`: hằng `CacheKeys.CategorySummary`.
- `CategoryService`, `TodoService`: đã nhận `IMemoryCache` qua constructor, chỗ cần viết đánh dấu `TODO (bước N)`.
- `CachingApi.http`: request seed 100.000 todo, summary, thêm todo.

**Bước 0 — tạo database và dữ liệu.** Đứng ở thư mục gốc `learning-notes`:

```powershell
dotnet ef database update --project src/11_Caching/CachingApi
dotnet run --project src/11_Caching/CachingApi --launch-profile http
```

Gọi `POST /api/dev/seed?categories=200&todosPerCategory=500` (file `.http` hoặc Postman).

**Bước 1 — đăng ký cache (tự viết).** `Program.cs`, chỗ `TODO (bước 1)`.

**Bước 2 — đo trước khi cache.** Gọi `GET /api/categories/summary` khoảng 8 lần, ghi lại `X-Elapsed-Ms` (bỏ lần đầu: JIT, mở kết nối).

**Bước 3 — cache summary (tự viết).** `CategoryService.GetSummaryAsync`: dùng `_cache.GetOrCreateAsync(CacheKeys.CategorySummary, ...)`, trong factory đặt `entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(60)` rồi trả kết quả `_categories.GetSummaryAsync()`.

**Bước 4 — xóa cache khi dữ liệu đổi (tự viết).** `_cache.Remove(CacheKeys.CategorySummary)` sau khi lưu thành công ở 5 chỗ `TODO (bước 4)`: tạo / xóa category, tạo / sửa / xóa todo.

**Bước 5 — đo sau và kiểm tra.** Restart app, gọi summary 8 lần, so `X-Elapsed-Ms` với bước 2. Thêm todo vào một category → gọi summary → `total` của category đó phải tăng **ngay**.

Kết quả đo khi soạn bài (Release, 100.000 todo, `X-Elapsed-Ms` các lần sau lần đầu):

| | Lần 2–8 |
|---|---|
| Không cache | ~17–38 ms |
| `IMemoryCache` | ~0,4–4,7 ms (đa số ~0,4 ms) |

**Đoán trước khi chạy:**
1. Sau khi cache, lần gọi **đầu tiên** và các lần sau nhanh hơn bước 2 khoảng bao nhiêu?
2. Làm bước 4 ở `CategoryService` nhưng **quên** ở `TodoService`. Thêm một todo đã xong (`isDone: true`) rồi gọi summary: `total` / `done` có đổi không? Bao giờ mới đổi?
3. Một chỗ lấy `List<CategorySummary>` từ cache rồi đổi `Name` của phần tử đầu và `RemoveAt(1)`. Request sau gọi summary thấy gì?
4. Cache đang rỗng, **10 request đồng thời** gọi summary. Factory trong `GetOrCreateAsync` chạy mấy lần?
5. Đổi sang `SlidingExpiration = 2 giây`, cứ mỗi giây gọi summary một lần trong 6 giây. Factory chạy mấy lần?
6. `AddMemoryCache(o => o.SizeLimit = 100)` nhưng entry không gọi `SetSize`. Chuyện gì xảy ra?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. Lần đầu **không** nhanh hơn — vẫn query database (cache rỗng) rồi mới lưu. Các lần sau ~0,4 ms so với ~17 ms: nhanh hơn khoảng **40 lần** (Release, 100.000 todo).
2. **Không đổi** — cache vẫn giữ summary cũ tới khi hết 60 giây. Chỉ đổi ngay khi có thao tác `Remove` key (vd. tạo category: `total` 500 → 501, `done` 166 → 167 của category đã thêm todo).
3. Thấy dữ liệu **đã bị sửa**: `Name = "HACKED"`, còn 199 category thay vì 200. `IMemoryCache` lưu tham chiếu, ai sửa object lấy ra là sửa luôn bản trong cache.
4. **10 lần** (factory giả lập chậm 500 ms) — `GetOrCreateAsync` của `IMemoryCache` **không khóa**: mọi request thấy cache rỗng đều tự chạy query (cache stampede).
5. **1 lần** — mỗi lần đọc gia hạn thêm 2 giây nên entry không hết hạn. Ngừng đọc 3 giây rồi gọi lại → factory chạy lần thứ 2.
6. Request lỗi **500**: `InvalidOperationException: Cache entry must specify a value for Size when SizeLimit is set.`

</details>

### B. `IDistributedCache` và hai instance — `DistributedCacheDemo` (buổi 30)

**Đã tạo sẵn:**
- Project [DistributedCacheDemo/](DistributedCacheDemo/) chép từ `CachingApi` (namespace `DistributedCacheDemo`, cổng **5112**, database `todo-distributed.db`), đã thêm vào `learning-notes.slnx`.
- `CategoryService`, `TodoService` đã nhận `IDistributedCache` qua constructor, chỗ cần viết đánh dấu `TODO (bước N)`.
- `DistributedCacheDemo.http`: seed, summary, thêm todo, các request cho 2 instance (`@a` = 5112, `@b` = 5113).

**Bước 0 — tạo database và dữ liệu.** Đứng ở thư mục gốc `learning-notes`:

```powershell
dotnet ef database update --project src/11_Caching/DistributedCacheDemo
```

**Bước 1 — đăng ký cache (tự viết).** `Program.cs`, chỗ `TODO (bước 1)`. Chưa đăng ký thì app không khởi động được (service cần `IDistributedCache`).

Chạy app rồi gọi request seed trong file `.http`:

```powershell
dotnet run --project src/11_Caching/DistributedCacheDemo --launch-profile http
```

**Bước 2 — đo trước khi cache.** Gọi `GET /api/categories/summary` khoảng 8 lần, ghi `X-Elapsed-Ms` (bỏ lần đầu).

**Bước 3 — cache-aside (tự viết).** `CategoryService.GetSummaryAsync`:
1. `GetAsync(key)` → có `byte[]` thì `JsonSerializer.Deserialize<List<CategorySummary>>(bytes)` rồi trả.
2. `null` → query `_categories.GetSummaryAsync()`.
3. `JsonSerializer.SerializeToUtf8Bytes(list)` → `SetAsync` với `AbsoluteExpirationRelativeToNow = 60 giây` → trả list.

**Bước 4 — invalidation (tự viết).** `await _cache.RemoveAsync(CacheKeys.CategorySummary)` ở 5 chỗ `TODO (bước 4)` — giống buổi 29, chỉ khác là async.

**Bước 5 — đo sau và kiểm tra trên một instance.** Restart app, gọi summary khoảng 8 lần, so với bước 2 và với `IMemoryCache` buổi 29. Thêm todo → summary phải đổi ngay.

**Bước 6 — hai instance.** Giữ instance 5112 đang chạy, mở terminal thứ hai chạy instance 5113 (`--no-build` vì file `.exe` đang bị instance đầu khóa):

```powershell
dotnet run --project src/11_Caching/DistributedCacheDemo --no-build --launch-profile http --urls http://localhost:5113
```

Hai instance dùng chung `todo-distributed.db` nhưng mỗi cái một `AddDistributedMemoryCache` riêng. Làm theo các request bước 6 trong file `.http`: gọi summary ở cả hai → thêm todo qua 5113 → gọi lại summary ở cả hai, so `total` của category 1.

Kết quả đo khi soạn bài (Release, 100.000 todo, `X-Elapsed-Ms` sau lần đầu):

| | Lần cache hit |
|---|---|
| Không cache (buổi 29) | ~17–38 ms |
| `IMemoryCache` (buổi 29) | ~0,4 ms |
| `IDistributedCache` — `AddDistributedMemoryCache` | ~0,3–0,6 ms (20 lần, đa số ~0,4 ms) |

**Đoán trước khi chạy:**
1. Cache hit bằng `IDistributedCache` (bản RAM, phải deserialize) chậm hơn `IMemoryCache` bao nhiêu?
2. List summary 200 category sau khi serialize JSON nặng khoảng bao nhiêu byte?
3. Lấy list summary từ cache, đổi `Name` phần tử đầu và `RemoveAt(1)`. Request sau thấy gì? (So với câu 3 buổi 29.)
4. Cache rỗng, 10 request đồng thời gọi summary. Đoạn query database chạy mấy lần?
5. Bước 6: sau khi thêm todo qua 5113, summary ở 5112 và 5113 trả `total` bao nhiêu? Khi nào 5112 mới đúng?
6. Viết `await _cache.GetAsync<List<CategorySummary>>(key)` thì sao?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. **Gần như không chậm hơn** — ~0,3–0,6 ms, cùng cỡ `IMemoryCache`. Deserialize 11 KB rất rẻ; distributed cache chậm thật là do **lượt mạng** tới Redis, bản RAM không có lượt đó.
2. **10.985 byte** (~11 KB) — mỗi phần tử dạng `{"id":1,"name":"Category 1","total":500,"done":166}`.
3. **Không ảnh hưởng** — request sau vẫn đủ 200 category, tên đúng. Mỗi lần `GetAsync` deserialize ra list mới, nên bẫy "sửa object trong cache" của buổi 29 không còn.
4. **10 lần** (query giả lập chậm 500 ms) — `IDistributedCache` cũng không khóa, vẫn stampede.
5. **5113: 501** (đã `Remove` cache của chính nó). **5112: vẫn 500** — `Remove` ở 5113 không chạm được RAM của 5112. 5112 chỉ đúng khi entry của nó hết hạn: đợi 62 giây gọi lại → 501. Chữ "Distributed" trong `AddDistributedMemoryCache` chỉ là **interface**, không phải chia sẻ.
6. **Lỗi biên dịch** CS0308: `GetAsync` không có bản generic. Chỉ có `byte[]` và extension `GetStringAsync` — muốn generic thì tự viết extension.

</details>


### C. Redis cho chi tiết sự kiện — TicketHub (buổi 32)

**Đã tạo sẵn** (repo TicketHub):

| File | Có gì |
|---|---|
| `TicketHub.Api.csproj` | gói `Microsoft.Extensions.Caching.StackExchangeRedis` 10.0.14 |
| `appsettings.Development.json` | `ConnectionStrings:Redis = "localhost:6379"` |
| `Persistence/CachedEventQueries.cs` | decorator: `DetailOptions` (5 phút), `DetailKey(id)`, hai hàm chuyển thẳng xuống `inner` — **TODO bước 4** |
| `EventsModule.cs` | đăng ký decorator (mục 2.K) |
| `TicketHub.Api.http` | mục "Cache (buổi #32)": gọi chi tiết qua 5200 và 5201 |
| `README.md` | lệnh `docker run` Redis |

**Bạn viết:** bước 3 (`Program.cs`), bước 4 (`GetDetailAsync`).

> Mỗi lệnh dưới đây là **một dòng** — dán được vào cả cmd lẫn PowerShell (bẫy 4.H buổi 31).

**Bước 1 — chạy Redis (mục H).**

```
docker run -d --name tickethub-redis -p 6379:6379 redis:8-alpine
docker ps
docker logs tickethub-redis
```

Trong log tìm dòng `Ready to accept connections tcp`.

**Bước 2 — làm quen `redis-cli` (mục I).** Mở phiên tương tác:

```
docker exec -it tickethub-redis redis-cli
```

Gõ lần lượt, đoán kết quả trước mỗi lệnh:

```
PING
SET greeting "xin chao"
GET greeting
TTL greeting
EXPIRE greeting 20
TTL greeting
TTL khong-co-key-nay
SET counter 5
INCR counter
TYPE counter
KEYS *
```

Chờ 20 giây rồi `GET greeting` — còn không? Gõ `exit` để thoát.

**Bước 3 — đăng ký Redis (mục J, tự viết).** `Program.cs`, chỗ TODO. Trước khi viết: chạy API **như hiện tại** (chưa đăng ký) → quan sát (câu đoán 1).

**Bước 4 — cache-aside cho chi tiết (mục K, tự viết).** `CachedEventQueries.GetDetailAsync` theo 4 gạch trong TODO. (Khi làm bài gặp 3 lỗi ở phần ghi cache — bẫy 4.P.)

**Bước 5 — xem .NET ghi gì vào Redis (mục J).** Cần một sự kiện **đã mở bán** (dùng lại sự kiện buổi 49 hoặc tạo → thêm hạng vé → publish trong `.http`), đặt `@eventId`.

1. Mở terminal thứ hai, bật theo dõi: `docker exec -it tickethub-redis redis-cli MONITOR`
2. Chạy API, gửi `GET {{host}}/api/events/{{eventId}}` **hai lần**. So sánh: terminal MONITOR in gì mỗi lần? Log API lần nào có `Executed DbCommand`?
3. `Ctrl+C` tắt MONITOR, vào `redis-cli`:

```
KEYS *
TYPE tickethub:events:detail:<id>
GET tickethub:events:detail:<id>
HGETALL tickethub:events:detail:<id>
TTL tickethub:events:detail:<id>
```

**Bước 6 — hai instance, một cache (mục G).** Giữ instance 5200 đang chạy, mở terminal khác ở thư mục TicketHub:

```
dotnet run --no-build --project src/TicketHub.Api --urls http://localhost:5201
```

(`--no-build` vì instance 5200 đang khóa `bin`: build lại sẽ không ghi đè được file đang chạy.) Gửi `GET {{host2}}/api/events/{{eventId}}` → log của 5201 có SQL không (câu đoán 3)? Xong thì `Ctrl+C` tắt 5201.

**Bước 7 — dữ liệu cũ (mục L).** Hủy sự kiện đó (`POST .../cancel` trong `.http`) → gọi lại chi tiết → `status` là gì? Xóa key bằng tay (`DEL tickethub:events:detail:<id>` trong `redis-cli`) → gọi lại.

**Bước 8 — Redis sập (mục H, L).**

```
docker stop tickethub-redis
```

Gửi chi tiết sự kiện (đếm thời gian chờ) và `GET /api/events`. Rồi:

```
docker start tickethub-redis
```

Gửi lại chi tiết — có cần khởi động lại API không? Vào `redis-cli` xem `KEYS *` — key cũ còn không (câu đoán 6)?

**Đoán trước khi chạy:**
1. Bước 3: đã đăng ký `CachedEventQueries` (cần `IDistributedCache`) nhưng **chưa** gọi `AddStackExchangeRedisCache` → chạy API thì sao?
2. Bước 5: key trong Redis tên gì? `GET` key đó trong `redis-cli` ra gì?
3. Bước 6: lần **đầu tiên** gọi chi tiết qua 5201 — có câu SQL không?
4. Bước 7: hủy sự kiện rồi xem chi tiết ngay → `status`?
5. Bước 8: Redis tắt → chi tiết sự kiện trả gì, sau bao lâu? Danh sách `GET /api/events`?
6. Bước 8: `docker stop` → `docker start` thì key cache còn không? Nếu là `docker rm -f` rồi `docker run` lại?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. **App không khởi động được**: `Unhandled exception. System.AggregateException: Some services are not able to be constructed (... CachedEventQueries': Unable to resolve service for type 'Microsoft.Extensions.Caching.Distributed.IDistributedCache' ...)`. Môi trường Development bật `ValidateOnBuild` — kiểm tra toàn bộ đăng ký DI lúc `Build()` → lỗi lộ ngay khi chạy, không đợi tới request đầu tiên. ASP.NET Core **không** tự đăng ký `IDistributedCache`.
2. `tickethub:events:detail:<id>` (`InstanceName` + key). `GET` → **`WRONGTYPE Operation against a key holding the wrong kind of value`** — key kiểu **hash**; dùng `HGETALL` thấy 3 field `absexp`, `sldexp` (`-1`), `data` (JSON). `TTL` ≈ 300 giảm dần.
3. **Không** — 5201 gửi `HMGET` và nhận dữ liệu 5200 đã ghi; log 5201 chỉ có SQL của health check (nếu gọi `/health`). Request đầu ở 5201 vẫn chậm hơn (~0,16 s) vì 5201 phải tự mở kết nối Redis của nó.
4. Vẫn **`Published`** — dữ liệu cũ (stale) tới khi key hết hạn 5 phút. `DEL` key → lần sau miss → hỏi DB → `Cancelled`. Buổi #33 xóa key tự động khi hủy / sửa.
5. Chi tiết: **500** sau ~**5,5 giây** — log `StackExchange.Redis.RedisConnectionException: ... no connection became available (5000ms) ... ConnectTimeout, command=HMGET`. Danh sách: **200** bình thường (chưa dùng cache). Bật Redis lại → chi tiết 200 ngay, API tự nối lại.
6. `stop` / `start`: **còn**, TTL vẫn đếm tiếp — log Redis `Done loading RDB, keys loaded: 1` (tắt êm thì ghi `dump.rdb` trong lớp ghi của container). `rm -f` + `run`: **mất** — container mới, `DBSIZE` = 0.

</details>


### D. Cache danh sách và invalidation — TicketHub (buổi 33)

**Đã tạo sẵn** (repo TicketHub):

| File | Có gì |
|---|---|
| `Application/Abstractions.cs` | `IEventCacheInvalidator` |
| `Application/OrganizerEventService.cs` | nhận `IEventCacheInvalidator` qua constructor (`_cache`) — **TODO bước 4** |
| `Persistence/EventCacheKeys.cs` | `Detail(id)`, `ListVersion`, `List(version, page, pageSize)` |
| `Persistence/EventCacheInvalidator.cs` | khung — **TODO bước 3** |
| `Persistence/EventQueries.cs` | tách `Normalize(query)` (kẹp page / pageSize) để decorator dùng chung |
| `Persistence/CachedEventQueries.cs` | `ListOptions` (1 phút), `DetailKey` chuyển sang `EventCacheKeys` — **TODO bước 2** |
| `EventsModule.cs` | đăng ký `IEventCacheInvalidator` |
| `TicketHub.Api.http` | mục "Cache danh sách + invalidation (buổi #33)" |

**Bạn viết:** bước 2, 3, 4.

**Bước 1 — chuẩn bị.** Redis đang chạy (`docker ps` thấy `tickethub-redis`). Cần **ít nhất 2 sự kiện đã mở bán** (tạo → thêm hạng vé → publish trong `.http`) và một sự kiện **nháp** có hạng vé (để publish ở bước 6).

**Bước 2 — cache danh sách (mục N, tự viết).** `CachedEventQueries.GetPublishedAsync` theo 4 gạch trong TODO.

**Bước 3 — `InvalidateAsync` (mục N, O, tự viết).** `EventCacheInvalidator`: xóa key chi tiết + đổi phiên bản danh sách.

**Bước 4 — gọi xóa cache trong use case (mục O, P, tự viết).** `OrganizerEventService`: tự chọn method cần gọi và đặt trước hay sau `SaveChangesAsync` (câu đoán 4, 5).

**Bước 5 — xem cache danh sách hoạt động.** Chạy API (5200) và instance thứ hai (5201, lệnh ở buổi 32 bước 6). Terminal thứ ba: `docker exec -it tickethub-redis redis-cli MONITOR`.

1. Gửi lần lượt 4 request trong mục "Cache danh sách" của `.http`. Log 5200 / 5201 lần nào có `Executed DbCommand`?
2. `Ctrl+C` MONITOR, vào `redis-cli` gõ `KEYS *` — có những key danh sách nào (câu đoán 2)?

**Bước 6 — invalidation.**

1. Gọi danh sách (5201) và chi tiết một sự kiện đang bán → đã nằm trong cache.
2. Bật lại MONITOR. Hủy sự kiện đó qua **5200** → MONITOR in gì?
3. Ngay lập tức gọi chi tiết + danh sách qua **5201** → status? còn trong danh sách không?
4. Publish sự kiện nháp ở bước 1 → gọi danh sách → có ngay không?
5. `KEYS *` — key `v0` cũ còn không? Phiên bản hiện tại: `HGET tickethub:events:list:version data` (key phiên bản cũng là hash — buổi 32 mục 2.J).

**Bước 7 — Redis sập lúc đang hủy (mục P).** Chọn một sự kiện đang bán, gọi danh sách cho nó vào cache, rồi:

```
docker stop tickethub-redis
```

Hủy sự kiện đó → status code? thời gian? Xem trong DB: `docker exec tickethub-db psql -U postgres -d tickethub -c "select title, status from events.events"`. Rồi `docker start tickethub-redis`, gọi danh sách ngay → sự kiện còn không? Chờ hơn 1 phút gọi lại. Thử hủy lại lần nữa → ?

**Đoán trước khi chạy:**
1. Làm xong bước 2, **chưa** làm bước 3–4: hủy một sự kiện đang bán → danh sách và chi tiết ra sao, trong bao lâu?
2. Bước 5: `?page=1&pageSize=20`, `?page=0&pageSize=1000`, `?from=…` — tạo ra những key nào?
3. Bước 6: sau khi hủy, `KEYS *` có gì? Key `v0` cũ có bị xóa không?
4. Bước 4: trong `Create`, `Update`, `AddTicketType`, `Publish`, `Cancel`, method nào **thật sự cần** gọi `InvalidateAsync`?
5. Bước 4: gọi `InvalidateAsync` **trước** `SaveChangesAsync` thì có thể sai thế nào?
6. Bước 7: Redis tắt, hủy sự kiện → client nhận gì? DB có đổi không? Danh sách sau khi bật lại Redis? Hủy lần hai?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. Chi tiết: vẫn **`Published`** tới 5 phút (như buổi 32). Danh sách: vẫn có sự kiện đó, `status: Published` tới **1 phút** (TTL danh sách) → TTL ngắn giới hạn thời gian sai, nhưng không làm hết sai.
2. `tickethub:events:list:v0:p1:s20` và `tickethub:events:list:v0:p1:s50` (`page=0` → 1, `pageSize=1000` → 50 — key từ giá trị đã kẹp). Có `from` → **không** key nào. Lần đầu có SQL (hai câu: đếm + lấy trang), lần sau / qua 5201 không có.
3. MONITOR khi hủy: `UNLINK "tickethub:events:detail:<id>"` (`RemoveAsync` dùng `UNLINK` — xóa không chặn) rồi `HMSET "tickethub:events:list:version" … "data" "<guid>"` **không** kèm `EXPIRE`. `KEYS *`: key `v0:…` **vẫn còn** (bị bỏ rơi, hết hạn sau ≤ 1 phút), thêm `events:list:version` và key `v<guid>:p1:s20` mới khi có người đọc lại. Chi tiết qua 5201: `Cancelled` ngay; danh sách không còn sự kiện. Publish sự kiện mới → có trong danh sách ngay.
4. **Chỉ `Publish` và `Cancel`.** `Create` tạo bản nháp; `UpdateDetails`, `AddTicketType` chỉ chạy khi còn nháp (Domain ném `DomainException` nếu không) — bản nháp không nằm trong cache nào. Gọi thêm ở `Update` / `AddTicketType` không sai (chỉ thừa một lượt Redis), và an toàn hơn nếu sau này luật Domain đổi (cho sửa sự kiện đang bán) — đánh đổi giữa "đúng tối thiểu" và "phòng xa".
5. Mục 2.P: request đọc chen vào giữa "xóa cache" và "lưu DB" → đọc DB cũ, ghi lại cache cũ → sai tới hết TTL. Ngoài ra nếu `SaveChangesAsync` lỗi (409 concurrency, 400 domain) thì cache đã bị xóa oan (vô hại nhưng vô ích).
6. **500** sau ~**6 giây** (`RedisConnectionException`), nhưng DB **đã** `Cancelled` (lưu xong mới xóa cache). Bật Redis lại → danh sách **vẫn còn** sự kiện (phiên bản chưa đổi) tới hết TTL 1 phút; chi tiết đúng nếu trước đó chưa cache. Hủy lần hai → **400** `Event is already cancelled` — client nhận 500 tưởng chưa hủy, thử lại thì bị báo lỗi khác.

</details>

---

## 4. Bẫy thường gặp & Best Practices (Gotchas)

### A. Quên invalidation ở chỗ ghi "xa" (buổi 29)

- **Vấn đề**: nhớ `Remove` ở `CategoryService` nhưng summary còn phụ thuộc bảng `Todos` do `TodoService` ghi → thêm / sửa / xóa todo mà summary vẫn cũ tới khi hết hạn (đã thử).
- **Best Practice**: liệt kê **mọi bảng** mà dữ liệu cache phụ thuộc, rồi tìm mọi chỗ ghi vào các bảng đó; key đặt ở một chỗ (`CacheKeys`). Luôn có thêm absolute expiration làm lưới an toàn cho chỗ bị quên.

### B. Sửa object lấy từ cache (buổi 29)

- **Vấn đề**: `IMemoryCache` giữ tham chiếu → code nào đó sửa / xóa phần tử trong list lấy ra thì mọi request sau nhận dữ liệu sai (đã thử: `Name = "HACKED"`, mất 1 phần tử). Không có lỗi nào báo.
- **Best Practice**: coi dữ liệu trong cache là **chỉ đọc**: dùng `record` / kiểu bất biến, trả `IReadOnlyList<T>`, hoặc copy trước khi sửa.

### C. Cache stampede (buổi 29)

- **Vấn đề**: cache hết hạn đúng lúc đông người → mọi request cùng thấy rỗng, cùng chạy query nặng (đã thử: 10 request đồng thời → factory chạy 10 lần). Database bị dồn tải đúng lúc cache lẽ ra phải đỡ.
- **Best Practice**: với tải lớn dùng **`HybridCache`** (package `Microsoft.Extensions.Caching.Hybrid`, ra cùng thời .NET 9) — chỉ một request chạy factory, các request khác chờ kết quả; hoặc tự khóa bằng `SemaphoreSlim` theo key. Endpoint nhỏ như bài này thì chấp nhận được.

### D. Chỉ dùng `SlidingExpiration` (buổi 29)

- **Vấn đề**: entry được đọc liên tục thì không bao giờ hết hạn (đã thử) → nếu quên invalidation ở đâu đó, dữ liệu cũ sống mãi.
- **Best Practice**: sliding luôn đi kèm `AbsoluteExpirationRelativeToNow` làm trần.

### E. Cache không giới hạn kích thước (buổi 29)

- **Vấn đề**: mặc định `IMemoryCache` không giới hạn → cache theo key động (vd. mỗi user, mỗi trang tìm kiếm) làm RAM tăng dần. Đặt `SizeLimit` mà quên `SetSize` cho entry → lỗi 500 `Cache entry must specify a value for Size when SizeLimit is set` (đã thử).
- **Best Practice**: chỉ cache key hữu hạn, luôn có expiration; nếu đặt `SizeLimit` thì **mọi** entry phải `SetSize(...)` (đơn vị do mình quy ước).

### F. Tưởng `AddDistributedMemoryCache` là cache chung (buổi 30)

- **Vấn đề**: tên có chữ "Distributed" nhưng dữ liệu vẫn nằm trong RAM của từng process. Deploy 2 instance với nó thì y như `IMemoryCache` — dữ liệu lệch nhau (đã thử ở bước 6).
- **Best Practice**: chỉ dùng cho dev / test hoặc app một instance. Nhiều instance thì đăng ký Redis (`AddStackExchangeRedisCache`), code service không đổi.

### G. Quên kiểm tra `null` khi miss (buổi 30)

- **Vấn đề**: `GetAsync` trả `null` khi chưa có hoặc hết hạn. `Deserialize(bytes!)` thẳng tay → `JsonException: The input does not contain any JSON tokens` (lỗi 500) ở request đầu tiên hoặc ngay sau mỗi lần invalidation.
- **Best Practice**: luôn `if (bytes != null)` trước khi deserialize. Nếu dùng ở nhiều chỗ, viết một extension `GetOrSetAsync<T>` gói get → miss → set để khỏi lặp.

### H. Đổi class mà cache cũ vẫn còn (buổi 30)

- **Vấn đề**: với Redis, cache sống lâu hơn app. Deploy bản mới đổi tên / kiểu property của `CategorySummary` → deserialize dữ liệu cũ ra giá trị mặc định hoặc lỗi, tới khi entry hết hạn.
- **Best Practice**: luôn có absolute expiration; đổi cấu trúc thì đổi key (vd. thêm `:v2`).

### I. Dùng chung một Redis cho nhiều app / môi trường (buổi 30)

- **Vấn đề**: key `categories:summary` của dev và staging (hoặc của hai service) đè lên nhau.
- **Best Practice**: thêm tiền tố cho key theo app / môi trường — `AddStackExchangeRedisCache` có sẵn `InstanceName` cho việc này (buổi #32).

### J. Quên xóa cache ở API seed / script dữ liệu (buổi 30, gặp khi làm bài)

- **Vấn đề**: `DevController.Seed` xóa hết rồi tạo lại category (Id **không quay lại 1** — SQLite `AUTOINCREMENT` đánh số tiếp) nhưng không xóa cache summary → summary trong cache còn Id category đã bị xóa → Postman lấy Id đó POST todo → 500 `FOREIGN KEY constraint failed`.
- **Best Practice**: seed, import, job sửa dữ liệu cũng là "chỗ ghi" như bẫy A — phải `Remove` key cache. Đừng ghi cứng Id trong file `.http` / test, lấy Id từ response trước đó.


### K. Cache kết quả phụ thuộc người xem (buổi 32)

- **Vấn đề**: `GetDetailAsync` trả bản nháp cho chủ sự kiện; key chỉ có `id` → chủ xem bản nháp, cache lưu lại, khách vô danh đọc trúng → **lộ dữ liệu** (đã chạy thử: khách nhận 200 thay vì 404). Cache bỏ qua mọi kiểm tra quyền nằm trong query.
- **Best Practice**: chỉ cache kết quả giống nhau với mọi người (công khai); nếu bắt buộc cache theo người dùng thì đưa người dùng vào key (`...:{id}:{sub}`) — và cân nhắc xem có đáng không.

### L. Redis sập kéo API sập (buổi 32)

- **Vấn đề**: Redis tắt → mọi request đụng cache chờ 5 giây rồi 500, dù PostgreSQL vẫn sống.
- **Best Practice**: coi lỗi cache là "miss": bắt exception của cache, ghi log cảnh báo, hỏi thẳng database; giảm thời gian chờ kết nối (`connectTimeout` trong connection string); thêm health check cho Redis. `HybridCache` (.NET 9+) có sẵn tầng RAM phía trước nên đỡ hơn. Học kỹ ở phần resilience (Polly).

### M. Dùng `KEYS *` trên Redis production (buổi 32)

- **Vấn đề**: Redis chạy lệnh lần lượt trên một luồng chính; `KEYS` duyệt **toàn bộ** key một lèo → hàng triệu key thì Redis đứng hình, mọi client chờ.
- **Best Practice**: `KEYS` chỉ dùng khi dev; production dùng `SCAN 0 MATCH tickethub:* COUNT 100` (duyệt từng đợt, trả con trỏ để gọi tiếp).

### N. `GET` key của `IDistributedCache` ra `WRONGTYPE` (buổi 32)

- **Vấn đề**: tưởng cache lưu string nên `GET` trong `redis-cli` → lỗi `WRONGTYPE`.
- **Best Practice**: `TYPE key` trước; key của `IDistributedCache` là hash → `HGETALL` / `HGET key data`.

### O. Chưa có invalidation mà để TTL dài (buổi 32)

- **Vấn đề**: chỉ dựa vào hết hạn → mọi thay đổi (hủy sự kiện, đổi giá) bị chậm đúng bằng TTL; TTL càng dài càng sai lâu.
- **Best Practice**: chưa xóa được cache khi ghi thì để TTL ngắn, chấp nhận được với nghiệp vụ; có invalidation (buổi #33) thì mới kéo TTL dài ra.

### P. Ghi cache sai cách (buổi 32, gặp khi làm bài)

- **Vấn đề**: ba lỗi trong một lệnh ghi: (1) `SetStringAsync(key, detail.ToString())` — `ToString()` của record là chuỗi để đọc (`EventDetailDto { Id = …, TicketTypes = System.Collections.Generic.List`1[…] }`), không phải JSON → lần đầu 200 (lấy từ DB), lần sau `Deserialize` ném `JsonException` → 500; (2) không truyền `DetailOptions` → không có `EXPIRE`, key sống mãi, dữ liệu cũ mãi; (3) thiếu điều kiện `Status != Draft` → lộ bản nháp (bẫy 4.K).
- **Best Practice**: đọc bằng gì thì ghi bằng đúng cái đó (`JsonSerializer.Serialize` ↔ `Deserialize`); luôn truyền options hết hạn; sau khi viết xem lại bằng `HGETALL` / `TTL` trong `redis-cli`.

### Q. `?? throw` đặt trong lambda options (buổi 32, gặp khi làm bài)

- **Vấn đề**: `AddStackExchangeRedisCache(options => { options.Configuration = config.GetConnectionString("Redis") ?? throw ...; })` — lambda options chỉ chạy khi `RedisCache` được tạo lần đầu → thiếu connection string thì app **vẫn khởi động**, `/health` 200, tới request chi tiết đầu tiên mới 500 (đã chạy thử).
- **Best Practice**: đọc và kiểm tra config **ngoài** lambda (`var redis = ... ?? throw ...;`) rồi mới gán vào options → app dừng ngay lúc khởi động. Cách đầy đủ hơn: `AddOptions<T>().ValidateOnStart()` — học ở phần Options pattern.


### R. Xóa cache trước khi lưu DB (buổi 33)

- **Vấn đề**: request đọc chen vào giữa → ghi lại dữ liệu cũ vào cache, sai tới hết TTL (mục 2.P).
- **Best Practice**: lưu DB (commit) **rồi** mới xóa cache; giữ TTL làm lưới an toàn cho khe hở còn lại.

### S. Quên xóa cache ở một đường ghi (buổi 33)

- **Vấn đề**: thêm use case mới (ví dụ "đổi giờ sự kiện đang bán", job nền tự hủy sự kiện, script SQL sửa tay) mà quên gọi `InvalidateAsync` → cache cũ. Giống bẫy 4.A buổi 29 và 4.J buổi 30, nay ở quy mô nhiều module.
- **Best Practice**: một chỗ duy nhất biết key (`EventCacheKeys`, `IEventCacheInvalidator`); khi thêm đường ghi, rà "khách có đang xem dữ liệu này từ cache không"; sửa DB bằng tay thì xóa cache bằng tay (`DEL` / đổi phiên bản).

### T. Key cache tạo từ input thô (buổi 33)

- **Vấn đề**: `pageSize=50`, `51`, `1000`… cùng dữ liệu nhưng khác key → cache phình, tỉ lệ hit thấp; client có thể cố ý đẻ key để làm đầy Redis.
- **Best Practice**: chuẩn hóa input trước (kẹp, làm tròn, sắp xếp tham số) rồi mới tạo key; không cache các tổ hợp hiếm (lọc tự do).

### U. Lỗi xóa cache biến thành lỗi của request (buổi 33)

- **Vấn đề**: DB đã lưu nhưng Redis lỗi → 500 → client tưởng thất bại, thử lại (bước 7).
- **Best Practice**: dữ liệu chính đã đúng thì lỗi cache chỉ nên ghi log cảnh báo (cache tự lành theo TTL); việc cần chắc chắn thì đưa vào Outbox (buổi #68). Cùng ý với bẫy 4.L buổi 32 nhưng ở chiều ghi.

### V. Miss xong gọi DB hai lần (buổi 33, gặp khi làm bài)

- **Vấn đề**: `var list = await inner.GetPublishedAsync(...); await cache.SetStringAsync(..., list, ...); return await inner.GetPublishedAsync(...);` — mỗi lần miss chạy 4 câu SQL thay vì 2, và dữ liệu trả về có thể khác bản vừa ghi cache. Kèm theo: `?? new PagedResult([], 0, 0, 0)` khi deserialize ra `null` → bịa một trang trống thay vì báo lỗi / hỏi lại DB.
- **Best Practice**: miss → gọi nguồn **một lần**, ghi cache, trả **chính biến đó**; không bịa dữ liệu khi cache hỏng — coi như miss.

---

## 5. Câu hỏi tự vấn kiểm tra (Self-Check Q&A)

**Câu hỏi 1 (buổi 29): Khi nào nên cache một endpoint? `IMemoryCache` lưu dữ liệu ở đâu, lifetime gì?**

- **Trả lời**:
  - Khi dữ liệu đọc nhiều, ít thay đổi, **tạo ra tốn công** (query / tính toán nặng) và chấp nhận được dữ liệu cũ trong một khoảng ngắn. Không cache dữ liệu cần chính xác tuyệt đối (số dư, tồn kho lúc đặt hàng).
  - `IMemoryCache` lưu tham chiếu object trong **RAM của chính process**, đăng ký **Singleton** → restart là mất, mỗi instance một cache riêng.

**Câu hỏi 2 (buổi 29): Absolute và sliding expiration khác nhau thế nào? Vì sao không nên chỉ dùng sliding?**

- **Trả lời**:
  - Absolute: hết hạn sau một khoảng cố định tính từ lúc lưu. Sliding: hết hạn nếu **không ai đọc** trong một khoảng; mỗi lần đọc gia hạn lại.
  - Chỉ sliding thì dữ liệu được đọc liên tục không bao giờ hết hạn → dữ liệu cũ sống mãi nếu quên invalidation. Kết hợp sliding + absolute làm trần.

**Câu hỏi 3 (buổi 29): Cache invalidation là gì? Với summary category, phải xóa cache ở những đâu?**

- **Trả lời**:
  - Xóa bản trong cache khi dữ liệu nguồn thay đổi (thêm / sửa / xóa), để không phải chờ hết hạn mới thấy dữ liệu mới.
  - Summary phụ thuộc cả `Categories` lẫn `Todos` → 5 chỗ: tạo / xóa category, tạo / sửa / xóa todo; `Remove` **sau khi lưu thành công**. Cách tìm: liệt kê bảng mà cache phụ thuộc → tìm mọi chỗ ghi vào các bảng đó.

**Câu hỏi 4 (buổi 30): Hệ thống có 3 instance sau load balancer, mỗi instance dùng `IMemoryCache` cho summary. Chuyện gì xảy ra khi một instance thêm todo? Sửa thế nào?**

- **Trả lời**:
  - Instance ghi tự `Remove` cache của nó → thấy số mới; 2 instance kia vẫn giữ bản cũ tới khi hết hạn → cùng người dùng F5 có thể thấy hai con số khác nhau (đã thử ở bước 6).
  - Sửa: chuyển sang distributed cache (Redis) — mọi instance dùng chung một kho, `RemoveAsync` ở đâu cũng có tác dụng, code service gần như không đổi. Nếu buộc giữ `IMemoryCache`: rút ngắn expiration (chỉ giảm thời gian lệch).

**Câu hỏi 5 (buổi 30): `IDistributedCache` khác `IMemoryCache` ở những điểm nào khi viết code? Vì sao nó chỉ nhận `byte[]`?**

- **Trả lời**:
  - Không có `GetOrCreateAsync` → tự viết get → `null` thì query → set; không có `GetAsync<T>`, phải tự serialize / deserialize; options qua `DistributedCacheEntryOptions`; mỗi lần đọc ra object mới nên sửa object lấy ra không ảnh hưởng cache.
  - `byte[]` vì kho nằm ngoài process (Redis, SQL Server) không hiểu object C#; interface dùng kiểu chung nhất để đổi kho không phải sửa code. Có chia sẻ giữa instance hay không là do **kho**, không do interface (`AddDistributedMemoryCache` không chia sẻ).

**Câu hỏi 6 (buổi 30): Khi nào vẫn nên dùng `IMemoryCache` thay vì Redis?**

- **Trả lời**:
  - Một instance; hoặc nhiều instance nhưng dữ liệu gần như không đổi / chấp nhận lệch vài giây (cấu hình, danh mục ít sửa).
  - Nhanh nhất, không thêm hạ tầng. Cần nhất quán ngay giữa nhiều instance hoặc sống qua deploy → Redis. Kết hợp cả hai (RAM tầng 1, Redis tầng 2) = `HybridCache`.


**Câu hỏi 7 (buổi 32): Redis là gì? Vì sao nhanh, vì sao hợp làm distributed cache? Dữ liệu trong Redis mất khi nào?**

- **Trả lời**: Redis (REmote DIctionary Server) là một **server riêng** lưu key → value trong **RAM**, app nối tới qua mạng (TCP 6379). Nhanh vì dữ liệu trong RAM và mỗi lệnh chạy lần lượt trên một luồng chính, không khóa qua lại (mỗi lệnh nguyên tử; đổi lại một lệnh chậm chặn mọi client). Hợp làm distributed cache vì nằm **ngoài** process → mọi instance đọc / ghi chung một chỗ (khác `IMemoryCache` nằm trong RAM từng process). Dữ liệu mất khi: key hết TTL (chủ ý), Redis sập đột ngột (mất phần đổi từ lần chụp `dump.rdb` gần nhất), `docker rm` khi không có volume, RAM chạm `maxmemory` (Redis xóa bớt key — eviction). `stop` / `start` êm thì còn. → Không để dữ liệu gốc chỉ nằm trong Redis.

**Câu hỏi 8 (buổi 32): `IDistributedCache` lưu một entry vào Redis thế nào (kiểu dữ liệu, field, hết hạn)? `InstanceName` để làm gì?**

- **Trả lời**: Mỗi entry là một **hash** (không phải string — `GET` báo `WRONGTYPE`, xem bằng `HGETALL`) với 3 field: `data` (bytes mình đưa, ở đây JSON), `absexp` (hạn tuyệt đối, ticks, `-1` nếu không đặt), `sldexp` (sliding, ticks, `-1` nếu không đặt); kèm lệnh `EXPIRE` để Redis tự xóa khi tới hạn (sliding: mỗi lần đọc gửi lại `EXPIRE`). Không truyền options → không có `EXPIRE`, key sống mãi. `InstanceName` là tiền tố ghép trước mọi key (`tickethub:` + `events:detail:{id}`) → nhiều app / môi trường chung một Redis không đè key nhau, lọc / dọn theo app được (`SCAN 0 MATCH tickethub:*`).

**Câu hỏi 9 (buổi 32): Vì sao cache chi tiết sự kiện đặt trong decorator ở Infrastructure? Cái gì được cache, cái gì không, vì sao?**

- **Trả lời**: Decorator bọc `EventQueries` → endpoint vẫn xin `IEventQueries`, `EventQueries` không sửa một dòng, bỏ cache = sửa một dòng đăng ký, test query không dính cache. Ở Infrastructure vì cache là chi tiết kỹ thuật, chỉ phụ thuộc interface `IDistributedCache`; chọn Redis hay kho khác là việc của Api. Cache thứ đọc nhiều, ít đổi **và giống nhau với mọi người xem**: chi tiết sự kiện công khai (khác Draft). Không cache: bản nháp (kết quả phụ thuộc người xem, key chỉ có `id` → khách đọc trúng, lộ dữ liệu — cache bỏ qua mọi kiểm tra quyền trong query), `null`, sự kiện của tôi (ban tổ chức cần thấy ngay), danh sách (chờ invalidation ở #33).


**Câu hỏi 10 (buổi 33): Cache-aside đủ vòng gồm những bước nào? Khi dữ liệu đổi, vì sao chọn xóa key thay vì cập nhật key?**

- **Trả lời**: Đọc: tạo key → hỏi cache → có thì trả; không có → query DB → ghi cache kèm TTL → trả. Ghi: lưu, commit DB → **sau đó** xóa key liên quan → lần đọc sau miss, lấy dữ liệu mới. Chọn xóa vì chỗ ghi chỉ cần biết **key**, không cần biết dữ liệu mới trông ra sao. Cập nhật key thì: phải dựng lại DTO giống hệt query (trùng code, query đổi quên sửa là lệch); không dựng lại được mọi trang danh sách bị ảnh hưởng; hai request ghi cùng lúc có thể ghi bản cũ đè bản mới — xóa hai lần vẫn chỉ là xóa, không có vấn đề thứ tự.

**Câu hỏi 11 (buổi 33): Vì sao không xóa được "mọi trang danh sách" bằng `IDistributedCache`? Key phiên bản giải quyết thế nào, cái giá là gì?**

- **Trả lời**: `IDistributedCache` chỉ có `RemoveAsync(key)` từng key, không có xóa theo mẫu (`events:list:*`), và chỗ ghi không biết đang tồn tại những key trang nào (`p1 s20`, `p2 s20`, `p1 s50`…); `SCAN` + `DEL` của Redis thì chậm và gắn code vào Redis. Key phiên bản: ghép phiên bản vào mọi key danh sách (`v0:p1:s20`); invalidation chỉ cần **một lệnh** đổi phiên bản → mọi lần đọc sau tạo key mới, miss, lấy DB; key cũ không bị xóa mà không còn ai đọc. Cái giá: key cũ nằm thừa tới hết TTL (key danh sách **bắt buộc** có TTL); mỗi lần đọc thêm một lượt đọc key phiên bản (hai `HMGET`); key phiên bản không được hết hạn (mất thì quay về `"0"`, có thể đọc trúng `v0` cũ).

**Câu hỏi 12 (buổi 33): Xóa cache trước hay sau khi lưu DB? Sau khi làm đúng thứ tự, còn những khe hở nào, và vì sao vẫn cần TTL?**

- **Trả lời**: **Sau.** Xóa trước thì request đọc chen vào giữa "xóa" và "lưu" đọc DB cũ, ghi lại cache cũ → sai tới hết TTL (lý do chính; còn "save lỗi thì đã xóa oan" chỉ tốn một lượt query, vô hại vì dữ liệu cũ vẫn đúng). Làm đúng thứ tự vẫn còn: (1) race hẹp — request đọc đọc DB trước khi commit nhưng ghi cache sau khi đã xóa; (2) xóa cache lỗi sau khi DB đã lưu (bước 7: DB `Cancelled`, client 500, danh sách vẫn hiện) — DB và Redis không có transaction chung. TTL là lưới an toàn cuối cùng: rơi vào khe nào thì cache sai tối đa bằng TTL (bước 7: 40 giây sau tự đúng).

---

## 6. Các buổi trong mục

- [x] **Buổi 29:** IMemoryCache — cache 1 endpoint đọc nhiều *(mục 2.A–C, 3.A, 4.A–E)*
- [x] **Buổi 30:** Distributed Cache — khái niệm và khi nào cần trong hệ nhiều instance *(mục 2.D–F, 3.B, 4.F–J)*
- [x] **Buổi 32:** Cài Redis bằng Docker và kết nối `IDistributedCache` *(mục 2.G–L, 3.C, 4.K–Q · làm trên TicketHub)*
- [x] **Buổi 33:** Áp dụng Redis cho endpoint danh sách và xử lý cache invalidation khi update *(mục 2.M–P, 3.D, 4.R–V · làm trên TicketHub)*
