# Nháp buổi 32: Redis bằng Docker, nối `IDistributedCache` trên TicketHub

> Kế hoạch TECH: buổi #32 (⭐ 🔴 Bắt buộc) · Kết quả cần có: **Redis chạy được, API đọc ghi cache thành công**.
>
> Làm trên repo [TicketHub](https://github.com/Duon0402/TicketHub) (không dùng `CachingApi` / `DistributedCacheDemo` nữa). Phiên bản: Redis 8.10 (`redis:8-alpine`), `Microsoft.Extensions.Caching.StackExchangeRedis` 10.0.14 (bên trong dùng StackExchange.Redis 2.7).
>
> Nối tiếp buổi 30 (mục 2.D–F, 3.B): khái niệm `IDistributedCache` đã học, buổi này thay `AddDistributedMemoryCache` bằng **Redis thật**.

---

## 1. Mục tiêu (→ README mục 1)

- Chạy Redis bằng Docker, tự tay gõ lệnh trong `redis-cli` để hiểu Redis là gì chứ không chỉ "một cái cache".
- Đổi `IDistributedCache` sang Redis chỉ bằng một dòng đăng ký; soi xem .NET thực sự ghi gì vào Redis.
- Cache chi tiết sự kiện (US-05) bằng **decorator** — đặt cache đúng tầng theo Clean Architecture, không sửa endpoint hay `EventQueries`.
- Thấy tận mắt: hai instance dùng chung một cache; dữ liệu cũ khi chưa có invalidation (để #33); Redis sập thì API ra sao.

---

## 2. Bản chất (→ README mục 2.G–L)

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

---

## 3. Thực hành (→ README mục 3.C)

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

---

## 4. Bẫy thường gặp (→ README mục 4.K–Q)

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

---

## 5. Câu hỏi tự kiểm tra (→ README mục 5, câu 7–9)

**Câu hỏi 7 (buổi 32): Redis là gì? Vì sao nhanh, vì sao hợp làm distributed cache? Dữ liệu trong Redis mất khi nào?**

- **Trả lời**: Redis (REmote DIctionary Server) là một **server riêng** lưu key → value trong **RAM**, app nối tới qua mạng (TCP 6379). Nhanh vì dữ liệu trong RAM và mỗi lệnh chạy lần lượt trên một luồng chính, không khóa qua lại (mỗi lệnh nguyên tử; đổi lại một lệnh chậm chặn mọi client). Hợp làm distributed cache vì nằm **ngoài** process → mọi instance đọc / ghi chung một chỗ (khác `IMemoryCache` nằm trong RAM từng process). Dữ liệu mất khi: key hết TTL (chủ ý), Redis sập đột ngột (mất phần đổi từ lần chụp `dump.rdb` gần nhất), `docker rm` khi không có volume, RAM chạm `maxmemory` (Redis xóa bớt key — eviction). `stop` / `start` êm thì còn. → Không để dữ liệu gốc chỉ nằm trong Redis.

**Câu hỏi 8 (buổi 32): `IDistributedCache` lưu một entry vào Redis thế nào (kiểu dữ liệu, field, hết hạn)? `InstanceName` để làm gì?**

- **Trả lời**: Mỗi entry là một **hash** (không phải string — `GET` báo `WRONGTYPE`, xem bằng `HGETALL`) với 3 field: `data` (bytes mình đưa, ở đây JSON), `absexp` (hạn tuyệt đối, ticks, `-1` nếu không đặt), `sldexp` (sliding, ticks, `-1` nếu không đặt); kèm lệnh `EXPIRE` để Redis tự xóa khi tới hạn (sliding: mỗi lần đọc gửi lại `EXPIRE`). Không truyền options → không có `EXPIRE`, key sống mãi. `InstanceName` là tiền tố ghép trước mọi key (`tickethub:` + `events:detail:{id}`) → nhiều app / môi trường chung một Redis không đè key nhau, lọc / dọn theo app được (`SCAN 0 MATCH tickethub:*`).

**Câu hỏi 9 (buổi 32): Vì sao cache chi tiết sự kiện đặt trong decorator ở Infrastructure? Cái gì được cache, cái gì không, vì sao?**

- **Trả lời**: Decorator bọc `EventQueries` → endpoint vẫn xin `IEventQueries`, `EventQueries` không sửa một dòng, bỏ cache = sửa một dòng đăng ký, test query không dính cache. Ở Infrastructure vì cache là chi tiết kỹ thuật, chỉ phụ thuộc interface `IDistributedCache`; chọn Redis hay kho khác là việc của Api. Cache thứ đọc nhiều, ít đổi **và giống nhau với mọi người xem**: chi tiết sự kiện công khai (khác Draft). Không cache: bản nháp (kết quả phụ thuộc người xem, key chỉ có `id` → khách đọc trúng, lộ dữ liệu — cache bỏ qua mọi kiểm tra quyền trong query), `null`, sự kiện của tôi (ban tổ chức cần thấy ngay), danh sách (chờ invalidation ở #33).
