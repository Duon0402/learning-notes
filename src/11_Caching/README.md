# Mục 11: Caching — IMemoryCache, Distributed Cache, Redis

> Roadmap: [roadmap.sh/aspnet-core](https://roadmap.sh/aspnet-core) → Caching · Kế hoạch TECH: buổi #29–30, #32–33
>
> **Trạng thái:** xong buổi 29–30. Buổi #32–33 (Redis) làm **trên TicketHub** ([repo](https://github.com/Duon0402/TicketHub)). Buổi 32 xong — nháp [drafts/buoi-32.md](drafts/buoi-32.md). Buổi 33 xong — nháp [drafts/buoi-33.md](drafts/buoi-33.md).
>
> Phiên bản: .NET 10, `Microsoft.Extensions.Caching.Memory` / `IDistributedCache` (có sẵn trong ASP.NET Core), EF Core 10.0.14 + SQLite, Scrutor 7.0.0.
>
> Mục này có 2 project chép từ `TodoApi` mục 10 (Controller → Service → Repository): [CachingApi/](CachingApi/) (buổi 29, cổng **5111**) và [DistributedCacheDemo/](DistributedCacheDemo/) (buổi 30, cổng **5112**, instance thứ hai 5113).

---

## 1. Mục tiêu bài học (Why & What)

- **Vấn đề giải quyết**:
  - *(Buổi 29)* Cache một endpoint đọc nhiều bằng `IMemoryCache`, **đo** thời gian trước / sau thay vì đoán.
  - *(Buổi 29)* Hiểu hai câu hỏi khó nhất của cache: **khi nào hết hạn** và **xóa cache khi dữ liệu đổi** (invalidation).
  - *(Buổi 29)* Biết giới hạn của cache trong RAM — nền cho buổi 30 (Distributed Cache).
  - *(Buổi 30)* Thấy tận mắt vấn đề của cache trong RAM khi chạy **nhiều instance**: mỗi instance một cache, ghi ở instance này thì instance kia vẫn trả dữ liệu cũ.
  - *(Buổi 30)* Viết cache-aside bằng `IDistributedCache`: `byte[]` + tự serialize, không có `GetOrCreateAsync`.
  - *(Buổi 30)* Biết khi nào phải chuyển sang distributed cache, khi nào `IMemoryCache` vẫn đủ.

- **Vị trí trong lộ trình**:
  - Dựa trên mục 10: `IMemoryCache` là Singleton inject vào service Scoped (dài vào ngắn — không phải captive dependency).
  - Sau mục này: Docker (#31) → Redis bằng Docker trên TicketHub (#32–33), rồi Kubernetes nhiều replica (#109) — lúc đó mới thật sự cần cache chung.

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

---

## 6. Các buổi trong mục

- [x] **Buổi 29:** IMemoryCache — cache 1 endpoint đọc nhiều *(mục 2.A–C, 3.A, 4.A–E)*
- [x] **Buổi 30:** Distributed Cache — khái niệm và khi nào cần trong hệ nhiều instance *(mục 2.D–F, 3.B, 4.F–J)*
- [x] **Buổi 32:** Cài Redis bằng Docker và kết nối `IDistributedCache` *(làm trên TicketHub · xong — nháp: [drafts/buoi-32.md](drafts/buoi-32.md))*
- [x] **Buổi 33:** Áp dụng Redis cho endpoint danh sách và xử lý cache invalidation khi update *(làm trên TicketHub · xong — nháp: [drafts/buoi-33.md](drafts/buoi-33.md))*
