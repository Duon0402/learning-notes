# Nháp buổi 30: Distributed Cache — khi nào cần trong hệ nhiều instance

> Kế hoạch TECH: buổi #30 (⭐ · 🔴 Bắt buộc) · Kết quả cần có: **note giải thích khác biệt với Memory Cache** — mục 2.F và câu hỏi 4–6.
>
> File nháp — khi xong mục 11 sẽ gộp vào [README.md](../README.md) theo vị trí ghi ở từng phần, rồi xóa thư mục `drafts/`.
>
> Phiên bản: .NET 10, `IDistributedCache` (có sẵn trong ASP.NET Core). Bài này dùng `AddDistributedMemoryCache()` (lưu trong RAM) để học API, chưa cài Redis — Redis là buổi #32. Project: [DistributedCacheDemo/](../DistributedCacheDemo/).

---

## 1. Mục tiêu (→ README mục 1)

- Thấy tận mắt vấn đề của cache trong RAM khi chạy **nhiều instance**: mỗi instance một cache, ghi ở instance này thì instance kia vẫn trả dữ liệu cũ.
- Viết cache-aside bằng `IDistributedCache`: `byte[]` + tự serialize, không có `GetOrCreateAsync`.
- Biết khi nào phải chuyển sang distributed cache, khi nào `IMemoryCache` vẫn đủ.

---

## 2. Bản chất kỹ thuật (→ README mục 2.D–F)

### D. Cache trong RAM khi có nhiều instance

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

### E. `IDistributedCache` — một kho cache chung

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

### F. So sánh và khi nào cần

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

## 3. Thực hành (→ README mục 3.B)

**Đã tạo sẵn:**
- Project [DistributedCacheDemo/](../DistributedCacheDemo/) chép từ `CachingApi` (namespace `DistributedCacheDemo`, cổng **5112**, database `todo-distributed.db`), đã thêm vào `learning-notes.slnx`.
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

## 4. Bẫy thường gặp (→ README mục 4.F–I)

### F. Tưởng `AddDistributedMemoryCache` là cache chung

- **Vấn đề**: tên có chữ "Distributed" nhưng dữ liệu vẫn nằm trong RAM của từng process. Deploy 2 instance với nó thì y như `IMemoryCache` — dữ liệu lệch nhau (đã thử ở bước 6).
- **Best Practice**: chỉ dùng cho dev / test hoặc app một instance. Nhiều instance thì đăng ký Redis (`AddStackExchangeRedisCache`), code service không đổi.

### G. Quên kiểm tra `null` khi miss

- **Vấn đề**: `GetAsync` trả `null` khi chưa có hoặc hết hạn. `Deserialize(bytes!)` thẳng tay → `JsonException: The input does not contain any JSON tokens` (lỗi 500) ở request đầu tiên hoặc ngay sau mỗi lần invalidation.
- **Best Practice**: luôn `if (bytes != null)` trước khi deserialize. Nếu dùng ở nhiều chỗ, viết một extension `GetOrSetAsync<T>` gói get → miss → set để khỏi lặp.

### H. Đổi class mà cache cũ vẫn còn

- **Vấn đề**: với Redis, cache sống lâu hơn app. Deploy bản mới đổi tên / kiểu property của `CategorySummary` → deserialize dữ liệu cũ ra giá trị mặc định hoặc lỗi, tới khi entry hết hạn.
- **Best Practice**: luôn có absolute expiration; đổi cấu trúc thì đổi key (vd. thêm `:v2`).

### I. Dùng chung một Redis cho nhiều app / môi trường

- **Vấn đề**: key `categories:summary` của dev và staging (hoặc của hai service) đè lên nhau.
- **Best Practice**: thêm tiền tố cho key theo app / môi trường — `AddStackExchangeRedisCache` có sẵn `InstanceName` cho việc này (buổi #32).

---

## 5. Câu hỏi tự kiểm tra (→ README mục 5, câu 4–6)

**Câu hỏi 4: Hệ thống có 3 instance sau load balancer, mỗi instance dùng `IMemoryCache` cho summary. Chuyện gì xảy ra khi một instance thêm todo? Sửa thế nào?**

- **Trả lời**:
  - Instance ghi tự `Remove` cache của nó → thấy số mới; 2 instance kia vẫn giữ bản cũ tới khi hết hạn → cùng người dùng F5 có thể thấy hai con số khác nhau (đã thử ở bước 6).
  - Sửa: chuyển sang distributed cache (Redis) — mọi instance dùng chung một kho, `RemoveAsync` ở đâu cũng có tác dụng, code service gần như không đổi. Nếu buộc giữ `IMemoryCache`: rút ngắn expiration (chỉ giảm thời gian lệch).

**Câu hỏi 5: `IDistributedCache` khác `IMemoryCache` ở những điểm nào khi viết code? Vì sao nó chỉ nhận `byte[]`?**

- **Trả lời**:
  - Không có `GetOrCreateAsync` → tự viết get → `null` thì query → set; không có `GetAsync<T>`, phải tự serialize / deserialize; options qua `DistributedCacheEntryOptions`; mỗi lần đọc ra object mới nên sửa object lấy ra không ảnh hưởng cache.
  - `byte[]` vì kho nằm ngoài process (Redis, SQL Server) không hiểu object C#; interface dùng kiểu chung nhất để đổi kho không phải sửa code. Có chia sẻ giữa instance hay không là do **kho**, không do interface (`AddDistributedMemoryCache` không chia sẻ).

**Câu hỏi 6: Khi nào vẫn nên dùng `IMemoryCache` thay vì Redis?**

- **Trả lời**:
  - Một instance; hoặc nhiều instance nhưng dữ liệu gần như không đổi / chấp nhận lệch vài giây (cấu hình, danh mục ít sửa).
  - Nhanh nhất, không thêm hạ tầng. Cần nhất quán ngay giữa nhiều instance hoặc sống qua deploy → Redis. Kết hợp cả hai (RAM tầng 1, Redis tầng 2) = `HybridCache`.
