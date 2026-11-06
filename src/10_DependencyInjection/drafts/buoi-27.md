# Nháp buổi 27: Repository pattern và Unit of Work — có nên dùng cùng EF Core không

> Kế hoạch TECH: buổi #27 · Kết quả cần có: **note nêu quan điểm của mình kèm lý do** (mục 3.C, phần "Quan điểm của tôi").
>
> File nháp — khi xong mục 10 sẽ gộp vào [README.md](../README.md) theo vị trí ghi ở từng phần, rồi xóa thư mục `drafts/`.
>
> Buổi này không đổi code `TodoApi` — chọn thiết kế ở đây, buổi 28 cài đặt. Thí nghiệm chạy trên bản sao `TodoApi` (EF Core 10, SQLite).

---

## 1. Mục tiêu (→ README mục 1)

- Hiểu **Repository** và **Unit of Work** giải quyết vấn đề gì, và vì sao **EF Core đã có sẵn cả hai**.
- Nhận ra các kiểu repository bọc EF Core **làm hại** (generic repository, `SaveChanges` trong repository, trả `IEnumerable`) và kiểu **có ích**.
- Tự đưa ra quan điểm: project của mình có nên thêm tầng repository không.

---

## 2. Bản chất kỹ thuật (→ README mục 2.G–J)

### G. Repository và Unit of Work là gì

- **Repository**: một "bộ sưu tập trong bộ nhớ" của một loại đối tượng — `Add`, `Remove`, lấy theo điều kiện — che đi việc dữ liệu thật nằm ở database nào, viết SQL gì.
- **Unit of Work**: ghi nhận mọi thay đổi trong một nghiệp vụ, rồi **lưu tất cả trong một transaction** — hoặc tất cả thành công, hoặc không gì cả.

```
Service ──► Repository (TodoRepository, CategoryRepository)   ← lấy / thêm / xóa
       └──► Unit of Work.Commit()                              ← lưu mọi thay đổi một lần
```

### H. EF Core đã là Repository + Unit of Work

| Pattern | Trong EF Core |
|---|---|
| Repository | `DbSet<TodoItem>` — `Add`, `Remove`, `Find`, LINQ `Where`... |
| Unit of Work | `DbContext` — Change Tracker ghi nhận thay đổi, **`SaveChanges()` lưu tất cả trong một transaction** |

Đã thử: thêm 2 todo rồi `SaveChanges()` một lần, todo thứ hai vi phạm `NOT NULL` → `SQLite Error 19: 'NOT NULL constraint failed: Todos.Title'` và todo thứ nhất **cũng không được lưu** (rollback cả lô).

DI giúp UoW chạy đúng: `AppDbContext` là Scoped → mọi service / repository trong **một request** nhận **cùng một** context (đã thử: `ReferenceEquals` = `true`; request khác thì `ContextId` khác).

### I. Repository bọc EF Core: kiểu gây hại

**Generic repository** — `IRepository<T>` với `GetAll`, `GetById`, `Add`, `Update`, `Delete`, `Save` cho mọi entity:

| Vấn đề | Vì sao |
|---|---|
| Lặp lại thứ `DbSet<T>` đã có | Thêm một tầng mà không thêm khả năng nào |
| Mất các tính năng EF | `Include`, projection `Select`, `AsNoTracking`, `ExecuteDeleteAsync`... không có trong interface chung → hoặc bỏ không dùng (chậm hơn, N+1), hoặc thêm dần tham số cho đến khi interface phình to |
| Trả `IEnumerable<T>` | `.Where` chạy **trong bộ nhớ**: đã thử `GetAll().Where(t => t.IsDone).Count()` → SQL `SELECT ... FROM "Todos"` **không có `WHERE`**, kéo cả bảng về |
| Trả `IQueryable<T>` | SQL đúng (`SELECT COUNT(*) ... WHERE "t"."IsDone"`), nhưng service lại viết LINQ của EF → abstraction "thủng", không còn che được gì |
| `Save()` trong từng repository | Phá Unit of Work: đã thử `categoryRepo.Save()` thành công rồi `todoRepo.Save()` lỗi → category **đã lưu**, todo không → dữ liệu nửa vời |

### J. Khi nào repository có ích

**Repository riêng theo nghiệp vụ** (không generic), method đặt tên theo **ý định**, cài đặt bên trong dùng đủ sức mạnh của EF Core:

```csharp
public interface ICategoryRepository
{
    Task<Category?> GetByIdAsync(int id);
    Task<bool> HasTodosAsync(int categoryId);            // ý định rõ, query tối ưu bên trong
    Task<List<CategorySummary>> GetSummaryAsync();       // projection một query — service không cần biết
    void Add(Category category);
    void Remove(Category category);
}
// Không có Save(): lưu bằng Unit of Work (DbContext.SaveChangesAsync) ở service
```

Có giá trị khi:
- Query phức tạp / lặp lại ở nhiều service → đặt tên, gom một chỗ.
- Trộn nguồn dữ liệu: EF Core cho ghi, Dapper cho một query nặng (mục 09) — service không cần biết.
- DDD: repository theo **aggregate root**, chặn việc sửa entity con không qua root.
- Muốn unit test service bằng mock repository (dù thường test với SQLite in-memory / Testcontainers thực tế hơn — buổi 52).

Ba lựa chọn hay gặp:

| | Service dùng thẳng `DbContext` | Repository riêng theo nghiệp vụ + `DbContext` làm UoW | Generic repository + class UoW tự viết |
|---|---|---|---|
| Code | Ít nhất | Vừa | Nhiều nhất |
| Dùng hết tính năng EF | ✅ | ✅ (bên trong repository) | ❌ thường mất |
| Service phụ thuộc EF | Có | Không | Không |
| Hợp với | CRUD, project nhỏ – vừa | Nghiệp vụ nhiều, query phức tạp, nhiều nguồn dữ liệu | Hiếm khi đáng — thường là thói quen từ thời ADO.NET |

---

## 3. Thí nghiệm và quan điểm (→ README mục 3.C)

> Claude chạy thí nghiệm trên bản sao `TodoApi` (thêm tạm `Repo<T>` generic có `Add`, `SaveAsync`, `GetAllEnumerable`, `GetAllQueryable`), bật log SQL. Bạn đoán trước rồi đối chiếu.

**Đoán:**
1. Thêm todo hợp lệ A và todo không hợp lệ B (Title `null`), gọi `SaveChanges()` **một lần**. A có được lưu không?
2. `categoryRepo.Add(...)` + `categoryRepo.Save()`, rồi `todoRepo.Add(B không hợp lệ)` + `todoRepo.Save()`. Category có được lưu không?
3. Repository trả `IEnumerable<TodoItem> GetAll()`, service viết `GetAll().Where(t => t.IsDone).Count()`. SQL gửi xuống có `WHERE` không? Nếu trả `IQueryable<TodoItem>` thì sao?
4. Trong một request, `TodoRepository` và `CategoryRepository` nhận `AppDbContext` qua constructor — cùng một instance hay hai instance?

<details>
<summary>Kết quả (đã chạy)</summary>

1. **Không** — `SaveChanges()` là một transaction: B lỗi (`NOT NULL constraint failed: Todos.Title`) → cả lô rollback, A không được lưu. `DbContext` chính là Unit of Work.
2. **Có** — category đã lưu ở lần `Save()` đầu (transaction riêng), todo lỗi ở lần sau → dữ liệu nửa vời. Repository tự `Save()` phá Unit of Work.
3. `IEnumerable`: SQL `SELECT "t"."Id", "t"."CategoryId", "t"."IsDone", "t"."Title" FROM "Todos" AS "t"` — **không có `WHERE`**, kéo cả bảng rồi lọc trong bộ nhớ. `IQueryable`: `SELECT COUNT(*) FROM "Todos" AS "t" WHERE "t"."IsDone"` — đúng, nhưng service đang viết LINQ của EF.
4. **Cùng một instance** (`ReferenceEquals` = `true`) — `AppDbContext` Scoped; vì vậy một `SaveChanges()` lưu được thay đổi của cả hai repository.

</details>

**Quan điểm của tôi** *(điền sau phần Q&A — đây là kết quả cần có của buổi)*:

- **Không dùng generic repository quanh EF Core.**
  - Ban đầu tôi nghĩ nên dùng vì `GetAll`, `GetById`, `Add`, `Update`, `Delete` lặp lại ở mọi service, viết generic thì đỡ công. Nhưng các hàm đó `DbSet<T>` đã có sẵn (`FindAsync`, `ToListAsync`, `Add`, `Remove`, Change Tracker tự phát hiện sửa), nên generic repo không bớt được code lặp mà còn thêm một tầng phải bảo trì.
  - Cái giá đã thấy trong thí nghiệm: `Save()` trong repository phá Unit of Work (dữ liệu nửa vời); trả `IEnumerable` kéo cả bảng về; interface chung mất `Include`, projection, `AsNoTracking` — hoặc phải trả `IQueryable` và lớp bọc bị thủng.
- **CRUD nhỏ – vừa:** service dùng thẳng `AppDbContext` (`DbSet` là repository, `DbContext` là Unit of Work).
- **Nghiệp vụ nhiều / query phức tạp / trộn EF + Dapper:** repository **riêng theo nghiệp vụ**, method đặt tên theo ý định (`HasTodosAsync`, `GetSummaryAsync`), bên trong dùng đủ tính năng EF, trả kết quả đã lọc, **không có `Save()`** — service gọi `SaveChangesAsync()` một lần ở cuối nghiệp vụ.
- Generic repository chỉ đáng cân nhắc khi team / framework đã thống nhất dùng (vd. ABP) — khi đó vẫn giữ các nguyên tắc trên.

---

## 4. Bẫy thường gặp (→ README mục 4.K–N)

### K. Repository tự gọi `SaveChanges()`

- **Vấn đề**: mỗi repository có `Save()` → một nghiệp vụ chạm 2 repository thành 2 transaction; lỗi ở giữa để lại dữ liệu nửa vời (đã thử).
- **Best Practice**: repository chỉ thêm / sửa / xóa trong Change Tracker; **service** gọi `SaveChangesAsync()` một lần ở cuối nghiệp vụ (hoặc qua `IUnitOfWork.SaveChangesAsync()` nếu không muốn service thấy `DbContext`).

### L. Repository trả `IEnumerable<T>`

- **Vấn đề**: mọi `Where` / `Count` / `OrderBy` phía sau chạy trong bộ nhớ sau khi đã kéo **cả bảng** (đã thử: SQL không có `WHERE`). Dữ liệu nhỏ thì không thấy, lên vài trăm nghìn dòng là sập.
- **Best Practice**: điều kiện lọc nằm **trong** method repository (`GetDoneTodosAsync()`, `CountDoneAsync()`), trả kết quả đã lọc (`List<T>`, số...).

### M. Generic repository làm mất tính năng EF Core

- **Vấn đề**: `IRepository<T>.GetById / GetAll` không có `Include`, projection, `AsNoTracking`, `ExecuteDelete` → hoặc chịu chậm (thêm query, N+1), hoặc thêm dần `includes`, `asNoTracking`, `selector`... cho đến khi interface còn phức tạp hơn chính `DbSet<T>`.
- **Best Practice**: repository riêng theo nghiệp vụ, method theo ý định; bên trong dùng thoải mái API của EF.

### N. Repository trả `IQueryable<T>` "cho linh hoạt"

- **Vấn đề**: SQL đúng, nhưng service viết `Include`, `AsNoTracking`, LINQ chỉ EF dịch được → service vẫn phụ thuộc EF, đổi nguồn dữ liệu là vỡ; query rải khắp service — đúng thứ repository định gom lại.
- **Best Practice**: đã cho service dùng `IQueryable` thì dùng thẳng `DbContext` cho thật thà; còn đã có repository thì giữ query bên trong nó.

---

## 5. Câu hỏi tự kiểm tra (→ README mục 5, câu 7–9)

**Câu hỏi 7: Repository và Unit of Work là gì? EF Core có sẵn chưa?**

- **Trả lời**:
  - Repository: tập hợp đối tượng kiểu "trong bộ nhớ" (thêm, xóa, lấy theo điều kiện), che chi tiết lưu trữ. Unit of Work: ghi nhận thay đổi của một nghiệp vụ và lưu tất cả trong một transaction.
  - EF Core có sẵn cả hai: `DbSet<T>` là repository, `DbContext` + `SaveChanges()` là Unit of Work (một transaction cho cả lô thay đổi); `DbContext` Scoped nên mọi nơi trong một request dùng chung.

**Câu hỏi 8: Có nên bọc generic repository quanh EF Core không? Quan điểm của bạn?**

- **Trả lời** (gợi ý — câu trả lời của bạn sẽ thành "Quan điểm của tôi" ở mục 3.C):
  - Generic repository thường **không nên**: lặp lại `DbSet<T>`, mất tính năng EF (`Include`, projection, `AsNoTracking`, bulk), dễ trả `IEnumerable` kéo cả bảng hoặc trả `IQueryable` làm abstraction thủng; `Save()` trong repository phá Unit of Work.
  - Project CRUD nhỏ – vừa: service dùng thẳng `DbContext` là đủ. Nghiệp vụ nhiều, query phức tạp, trộn EF + Dapper, DDD: repository riêng theo nghiệp vụ, method theo ý định, `DbContext` làm Unit of Work.

**Câu hỏi 9: Nếu có repository, ai gọi `SaveChanges()`? Vì sao?**

- **Trả lời**:
  - Service (hoặc `IUnitOfWork` mà service gọi), một lần ở cuối nghiệp vụ — vì một nghiệp vụ có thể chạm nhiều repository, cần lưu chung một transaction. Repository tự `Save()` thì lỗi giữa chừng để lại dữ liệu nửa vời.
  - Không chia "một bảng thì repository lưu, nhiều bảng thì service lưu": repository không biết mình đang nằm trong nghiệp vụ nào; nghiệp vụ một bảng hôm nay mai thêm bảng thứ hai (vd. ghi log, audit) là thành hai transaction mà không ai để ý. Một quy tắc duy nhất — service lưu — thì không phải nhớ ngoại lệ.
