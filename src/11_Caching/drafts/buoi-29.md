# Nháp buổi 29: IMemoryCache — cache 1 endpoint đọc nhiều

> Kế hoạch TECH: buổi #29 (🟡 Nên học) · Kết quả cần có: **endpoint có cache, đo được thời gian trước và sau**.
>
> File nháp — khi xong mục 11 sẽ gộp vào [README.md](../README.md) theo vị trí ghi ở từng phần, rồi xóa thư mục `drafts/`.
>
> Phiên bản: .NET 10, `Microsoft.Extensions.Caching.Memory` (có sẵn trong ASP.NET Core). Endpoint được cache: `GET /api/categories/summary` của [CachingApi/](../CachingApi/).

---

## 1. Mục tiêu (→ README mục 1)

- Cache một endpoint đọc nhiều bằng `IMemoryCache`, **đo** thời gian trước / sau thay vì đoán.
- Hiểu hai câu hỏi khó nhất của cache: **khi nào hết hạn** và **xóa cache khi dữ liệu đổi** (invalidation).
- Biết giới hạn của cache trong RAM — nền cho buổi 30 (Distributed Cache).

---

## 2. Bản chất kỹ thuật (→ README mục 2.A–C)

### A. Cache là gì, cache cái gì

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

### B. `IMemoryCache`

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

### C. Invalidation — xóa cache khi dữ liệu đổi

Hết hạn theo thời gian chỉ giới hạn **độ cũ**; muốn người dùng thấy ngay thay đổi của mình thì **mọi chỗ ghi** dữ liệu mà cache phụ thuộc phải `Remove(key)` sau khi lưu thành công.

Summary category đếm todo → phụ thuộc **hai bảng**:

| Thao tác | Ở đâu | Làm summary cũ? |
|---|---|---|
| Tạo / xóa category | `CategoryService` | Có |
| Tạo / sửa / xóa todo | `TodoService` | Có — dễ quên nhất (đã thử: thêm todo, summary vẫn số cũ) |

Đặt key ở một chỗ (`CacheKeys.CategorySummary`) để nơi ghi và nơi xóa không lệch nhau.

---

## 3. Thực hành (→ README mục 3.A)

**Đã tạo sẵn:**
- Thư mục mục mới `src/11_Caching/`, project [CachingApi/](../CachingApi/) chép từ `TodoApi` mục 10 (namespace `CachingApi`, cổng **5111**), đã thêm vào `learning-notes.slnx`.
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

---

## 4. Bẫy thường gặp (→ README mục 4.A–E)

### A. Quên invalidation ở chỗ ghi "xa"

- **Vấn đề**: nhớ `Remove` ở `CategoryService` nhưng summary còn phụ thuộc bảng `Todos` do `TodoService` ghi → thêm / sửa / xóa todo mà summary vẫn cũ tới khi hết hạn (đã thử).
- **Best Practice**: liệt kê **mọi bảng** mà dữ liệu cache phụ thuộc, rồi tìm mọi chỗ ghi vào các bảng đó; key đặt ở một chỗ (`CacheKeys`). Luôn có thêm absolute expiration làm lưới an toàn cho chỗ bị quên.

### B. Sửa object lấy từ cache

- **Vấn đề**: `IMemoryCache` giữ tham chiếu → code nào đó sửa / xóa phần tử trong list lấy ra thì mọi request sau nhận dữ liệu sai (đã thử: `Name = "HACKED"`, mất 1 phần tử). Không có lỗi nào báo.
- **Best Practice**: coi dữ liệu trong cache là **chỉ đọc**: dùng `record` / kiểu bất biến, trả `IReadOnlyList<T>`, hoặc copy trước khi sửa.

### C. Cache stampede

- **Vấn đề**: cache hết hạn đúng lúc đông người → mọi request cùng thấy rỗng, cùng chạy query nặng (đã thử: 10 request đồng thời → factory chạy 10 lần). Database bị dồn tải đúng lúc cache lẽ ra phải đỡ.
- **Best Practice**: với tải lớn dùng **`HybridCache`** (package `Microsoft.Extensions.Caching.Hybrid`, ra cùng thời .NET 9) — chỉ một request chạy factory, các request khác chờ kết quả; hoặc tự khóa bằng `SemaphoreSlim` theo key. Endpoint nhỏ như bài này thì chấp nhận được.

### D. Chỉ dùng `SlidingExpiration`

- **Vấn đề**: entry được đọc liên tục thì không bao giờ hết hạn (đã thử) → nếu quên invalidation ở đâu đó, dữ liệu cũ sống mãi.
- **Best Practice**: sliding luôn đi kèm `AbsoluteExpirationRelativeToNow` làm trần.

### E. Cache không giới hạn kích thước

- **Vấn đề**: mặc định `IMemoryCache` không giới hạn → cache theo key động (vd. mỗi user, mỗi trang tìm kiếm) làm RAM tăng dần. Đặt `SizeLimit` mà quên `SetSize` cho entry → lỗi 500 `Cache entry must specify a value for Size when SizeLimit is set` (đã thử).
- **Best Practice**: chỉ cache key hữu hạn, luôn có expiration; nếu đặt `SizeLimit` thì **mọi** entry phải `SetSize(...)` (đơn vị do mình quy ước).

---

## 5. Câu hỏi tự kiểm tra (→ README mục 5, câu 1–3)

**Câu hỏi 1: Khi nào nên cache một endpoint? `IMemoryCache` lưu dữ liệu ở đâu, lifetime gì?**

- **Trả lời**:
  - Khi dữ liệu đọc nhiều, ít thay đổi, **tạo ra tốn công** (query / tính toán nặng) và chấp nhận được dữ liệu cũ trong một khoảng ngắn. Không cache dữ liệu cần chính xác tuyệt đối (số dư, tồn kho lúc đặt hàng).
  - `IMemoryCache` lưu tham chiếu object trong **RAM của chính process**, đăng ký **Singleton** → restart là mất, mỗi instance một cache riêng.

**Câu hỏi 2: Absolute và sliding expiration khác nhau thế nào? Vì sao không nên chỉ dùng sliding?**

- **Trả lời**:
  - Absolute: hết hạn sau một khoảng cố định tính từ lúc lưu. Sliding: hết hạn nếu **không ai đọc** trong một khoảng; mỗi lần đọc gia hạn lại.
  - Chỉ sliding thì dữ liệu được đọc liên tục không bao giờ hết hạn → dữ liệu cũ sống mãi nếu quên invalidation. Kết hợp sliding + absolute làm trần.

**Câu hỏi 3: Cache invalidation là gì? Với summary category, phải xóa cache ở những đâu?**

- **Trả lời**:
  - Xóa bản trong cache khi dữ liệu nguồn thay đổi (thêm / sửa / xóa), để không phải chờ hết hạn mới thấy dữ liệu mới.
  - Summary phụ thuộc cả `Categories` lẫn `Todos` → 5 chỗ: tạo / xóa category, tạo / sửa / xóa todo; `Remove` **sau khi lưu thành công**. Cách tìm: liệt kê bảng mà cache phụ thuộc → tìm mọi chỗ ghi vào các bảng đó.
