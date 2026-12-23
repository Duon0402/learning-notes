# EF Core nâng cao — Sổ tay tra cứu (Mục 07)

> **Dùng khi:** cần nhớ lại Change Tracker, tracking / no-tracking, cách nạp dữ liệu liên quan, N+1, split query, bulk update, concurrency, transaction, interceptor; tra cú pháp; ôn phỏng vấn.
> **Phiên bản:** code mục này: .NET 10 (`net10.0`) · EF Core 8.0.33 + `Microsoft.EntityFrameworkCore.Sqlite` 8.0.33. Cú pháp giữ nguyên trên EF Core 10 (mục 09); tính năng mới hơn ghi rõ `(EF 9+)`, `(EF 10)`. Entity trong ví dụ: `Blog` 1-N `Post` N-N `Tag`. SQL minh họa là SQL **SQLite** do EF sinh ra, đã rút gọn danh sách cột.
> **Bài học đầy đủ + số đo thật:** [README.md](README.md) · **Code thật:** `src/07_EFCore_Advanced/` — `Program.cs`, `Data/AdvancedDbContext.cs`, `Entities/`.

## Mục lục

- [0. Tra nhanh](#0-tra-nhanh)
- **Khái niệm**
  - [1. Change Tracker và năm trạng thái](#1-change-tracker-và-năm-trạng-thái)
  - [2. Snapshot, DetectChanges và Entry API](#2-snapshot-detectchanges-và-entry-api)
  - [3. Identity resolution, Find và FirstOrDefault](#3-identity-resolution-find-và-firstordefault)
  - [4. Tracking và no-tracking](#4-tracking-và-no-tracking)
  - [5. Cập nhật entity không được track](#5-cập-nhật-entity-không-được-track)
  - [6. Nạp dữ liệu liên quan: eager, explicit, lazy](#6-nạp-dữ-liệu-liên-quan-eager-explicit-lazy)
  - [7. N+1 query](#7-n1-query)
  - [8. Cartesian explosion, data duplication và split query](#8-cartesian-explosion-data-duplication-và-split-query)
  - [9. Projection](#9-projection)
  - [10. Raw SQL](#10-raw-sql)
  - [11. ExecuteUpdate và ExecuteDelete](#11-executeupdate-và-executedelete)
  - [12. Global query filter](#12-global-query-filter)
  - [13. Optimistic concurrency](#13-optimistic-concurrency)
  - [14. Transaction](#14-transaction)
- **Thực hành**
  - [15. Lab của mục: model, DbContext ghi log, kịch bản](#15-lab-của-mục-model-dbcontext-ghi-log-kịch-bản)
  - [16. Log SQL và interceptor](#16-log-sql-và-interceptor)
  - [17. Compiled query, DbContext pooling, batching](#17-compiled-query-dbcontext-pooling-batching)
- **Tra cứu**
  - [18. Chọn cái nào](#18-chọn-cái-nào)
  - [19. Bảng API và cấu hình hay dùng](#19-bảng-api-và-cấu-hình-hay-dùng)
  - [20. Checklist hiệu năng](#20-checklist-hiệu-năng)
  - [21. Bẫy hay gặp](#21-bẫy-hay-gặp)
  - [22. Câu hỏi phỏng vấn](#22-câu-hỏi-phỏng-vấn)
  - [23. Nguồn](#23-nguồn)

---

## 0. Tra nhanh

| Cần làm gì | Lệnh / API / cú pháp | Xem |
|---|---|---|
| Xem trạng thái một entity | `context.Entry(x).State` | [1](#1-change-tracker-và-năm-trạng-thái) |
| Xem mọi thứ context đang track | `context.ChangeTracker.DebugView.LongView` | [2](#2-snapshot-detectchanges-và-entry-api) |
| Bỏ theo dõi tất cả (job dài, xử lý theo lô) | `context.ChangeTracker.Clear()` | [2](#2-snapshot-detectchanges-và-entry-api) |
| Đọc chỉ để hiển thị (API GET) | `.AsNoTracking()` hoặc `Select` ra DTO | [4](#4-tracking-và-no-tracking) |
| No-tracking nhưng cùng PK cùng object | `.AsNoTrackingWithIdentityResolution()` | [4](#4-tracking-và-no-tracking) |
| Mặc định no-tracking cho cả context | `UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking)` | [4](#4-tracking-và-no-tracking) |
| Cập nhật 1 cột không cần SELECT | `Attach(x)` + `Entry(x).Property(p => p.Name).IsModified = true` | [5](#5-cập-nhật-entity-không-được-track) |
| Nạp kèm con / cháu | `.Include(b => b.Posts).ThenInclude(p => p.Tags)` | [6](#6-nạp-dữ-liệu-liên-quan-eager-explicit-lazy) |
| Nạp con có lọc / giới hạn | `.Include(b => b.Posts.Where(...).OrderBy(...).Take(5))` | [6](#6-nạp-dữ-liệu-liên-quan-eager-explicit-lazy) |
| Nạp con sau khi đã có cha | `Entry(blog).Collection(b => b.Posts).LoadAsync()` | [6](#6-nạp-dữ-liệu-liên-quan-eager-explicit-lazy) |
| Đếm con mà không nạp | `Select(b => new { b.Name, PostCount = b.Posts.Count })` | [7](#7-n1-query) |
| Include 2+ collection | `.AsSplitQuery()` | [8](#8-cartesian-explosion-data-duplication-và-split-query) |
| Raw SQL an toàn | `FromSql($"... WHERE Name = {name}")` | [10](#10-raw-sql) |
| Sửa / xóa hàng loạt 1 lệnh | `ExecuteUpdateAsync(s => s.SetProperty(...))` / `ExecuteDeleteAsync()` | [11](#11-executeupdate-và-executedelete) |
| Soft delete, multi-tenant | `HasQueryFilter(p => !p.IsDeleted)`; tắt: `IgnoreQueryFilters()` | [12](#12-global-query-filter) |
| Chống ghi đè khi 2 người cùng sửa | `[Timestamp]` / `[ConcurrencyCheck]` → bắt `DbUpdateConcurrencyException` | [13](#13-optimistic-concurrency) |
| Gộp nhiều `SaveChanges` trong 1 transaction | `await using var tx = await context.Database.BeginTransactionAsync()` | [14](#14-transaction) |
| In SQL ra console | `.LogTo(Console.WriteLine, new[] { DbLoggerCategory.Database.Command.Name }, LogLevel.Information)` | [16](#16-log-sql-và-interceptor) |
| Xem SQL mà không chạy | `query.ToQueryString()` | [16](#16-log-sql-và-interceptor) |
| Audit / soft delete khi lưu | `SaveChangesInterceptor` + `AddInterceptors(...)` | [16](#16-log-sql-và-interceptor) |
| Tái dùng DbContext giữa các request | `AddDbContextPool<T>(...)` | [17](#17-compiled-query-dbcontext-pooling-batching) |

---

## 1. Change Tracker và năm trạng thái

**Là gì** — Mỗi entity mà `DbContext` biết có một `EntityState`. `SaveChanges` đọc trạng thái để sinh SQL, rồi chạy tất cả trong **một transaction**.

| State | Nghĩa | `SaveChanges` sinh |
|---|---|---|
| `Detached` | Context không theo dõi | Không gì |
| `Added` | Mới, chưa có trong DB | `INSERT` |
| `Unchanged` | Giống DB | Không gì |
| `Modified` | Có property bị đổi | `UPDATE` **chỉ các cột đổi** |
| `Deleted` | Đánh dấu xóa | `DELETE` |

**Sơ đồ**

```mermaid
stateDiagram-v2
    [*] --> Detached: new Blog()
    Detached --> Added: Add()
    Detached --> Unchanged: query tracking / Attach()
    Detached --> Modified: Update()
    Unchanged --> Modified: sửa property + DetectChanges
    Unchanged --> Deleted: Remove()
    Modified --> Deleted: Remove()
    Added --> Detached: Remove() trước khi lưu
    Added --> Unchanged: SaveChanges
    Modified --> Unchanged: SaveChanges
    Deleted --> Detached: SaveChanges
```

**Ví dụ** (lab của mục, đã chạy)

```csharp
var blog = await context.Blogs.FirstAsync(b => b.Id == 1);
Console.WriteLine(context.Entry(blog).State);   // Unchanged

blog.Name = "Lập Trình .NET Thực Chiến (Đã đổi tên)";
Console.WriteLine(context.Entry(blog).State);   // Modified

var nt = await context.Blogs.AsNoTracking().FirstAsync(b => b.Id == 1);
Console.WriteLine(context.Entry(nt).State);     // Detached
```

```sql
-- SaveChanges chỉ UPDATE cột đã đổi
UPDATE "Blogs" SET "Name" = @p0 WHERE "Id" = @p1;
```

**Lưu ý**
- `Update(entity)` với key **chưa đặt** (giá trị mặc định, key tự sinh) → `Added`, không phải `Modified`.
- `Remove()` một entity `Added` chưa lưu → `Detached` (không sinh `DELETE`).

→ README [2.A](README.md#a-cơ-chế-snapshot-change-tracking--vòng-đời-entitystate)

## 2. Snapshot, DetectChanges và Entry API

**Là gì**
- Query tracking → EF lưu **bản chụp (snapshot)** giá trị gốc của entity.
- `DetectChanges()` so giá trị hiện tại với snapshot → đánh dấu `Modified` + property nào đổi.
- `DetectChanges` tự chạy trong `SaveChanges`, `Entry()`, `Entries()`, `Local`… → vì thế vừa gán `blog.Name = "..."` rồi gọi `Entry(blog).State` đã thấy `Modified`.
- Chi phí: snapshot tốn bộ nhớ heap; `DetectChanges` duyệt **mọi** entity đang track → càng track nhiều càng chậm, GC càng nặng.

**Cú pháp — Entry API**

```csharp
var entry = context.Entry(blog);
entry.State = EntityState.Modified;                         // đặt trạng thái thủ công
entry.Property(b => b.Name).IsModified = true;              // chỉ đánh dấu 1 cột
var original = entry.Property(b => b.Name).OriginalValue;   // giá trị gốc (snapshot)
var current = entry.Property(b => b.Name).CurrentValue;
await entry.ReloadAsync();                                  // đọc lại từ DB, bỏ thay đổi

foreach (var e in context.ChangeTracker.Entries<Post>())
{
    Console.WriteLine($"{e.Entity.Title}: {e.State}");
}

Console.WriteLine(context.ChangeTracker.DebugView.LongView); // xem toàn bộ đang track
context.ChangeTracker.Clear();                               // bỏ theo dõi tất cả
```

**Lưu ý**
- Thêm rất nhiều entity trong vòng lặp: có thể tắt `context.ChangeTracker.AutoDetectChangesEnabled = false` (mặc định `true`) rồi gọi `DetectChanges()` / `SaveChanges` một lần. Nhớ bật lại.
- Ngoài snapshot, EF còn hỗ trợ entity tự báo thay đổi (`INotifyPropertyChanged`, change-tracking proxy) — hiếm dùng trong Web API.

→ README [2.A](README.md#a-cơ-chế-snapshot-change-tracking--vòng-đời-entitystate)

## 3. Identity resolution, Find và FirstOrDefault

**Là gì** — Trong **một** context, một dòng (một PK) chỉ có **một** instance. Query lại dòng đã track → EF trả **instance cũ**, không ghi đè giá trị đang sửa dở.

**Ví dụ**

```csharp
var a = await context.Blogs.FirstAsync(b => b.Id == 1);
a.Name = "Mới";                                    // chưa SaveChanges
var b = await context.Blogs.FirstAsync(x => x.Id == 1);
Console.WriteLine(ReferenceEquals(a, b));          // True
Console.WriteLine(b.Name);                         // "Mới" — giá trị DB bị bỏ qua
```

**Find vs FirstOrDefault**

| | `Find(id)` / `FindAsync(id)` | `FirstOrDefault(b => b.Id == id)` |
|---|---|---|
| Tìm theo | Chỉ PK | Mọi điều kiện |
| Xem Change Tracker trước | **Có** — đã track thì không query | Không — luôn query (nhưng vẫn trả instance đã track) |
| `Include` | Không | Có |
| Thấy entity `Added` chưa lưu | Có | Không |

**Lưu ý** — Muốn giá trị mới nhất từ DB trong cùng context: `entry.ReloadAsync()` hoặc dùng context mới.

→ README [2.A](README.md#a-cơ-chế-snapshot-change-tracking--vòng-đời-entitystate)

## 4. Tracking và no-tracking

**Là gì** — Mặc định mọi query trả entity đều **tracking**. `AsNoTracking()` bỏ snapshot và không đưa entity vào Change Tracker (entity ở trạng thái `Detached`).

| | Tracking (mặc định) | `AsNoTracking()` | `AsNoTrackingWithIdentityResolution()` |
|---|---|---|---|
| Snapshot, Change Tracker | Có | Không | Không |
| Cùng PK → cùng instance | Có | **Không** (mỗi dòng 1 object) | Có (trong phạm vi 1 query) |
| `SaveChanges` thấy thay đổi | Có | Không | Không |
| Tốc độ / bộ nhớ | Chậm nhất | Nhanh nhất | Ở giữa |
| Dùng khi | Đọc để sửa | API GET, báo cáo | Đọc graph có cha lặp lại nhiều lần |

**Ví dụ** — 2 post cùng thuộc blog 1:

```csharp
var p1 = await db.Posts.AsNoTracking().Include(p => p.Blog).ToListAsync();
ReferenceEquals(p1[0].Blog, p1[1].Blog);   // False — 2 object Blog giống nhau

var p2 = await db.Posts.AsNoTrackingWithIdentityResolution().Include(p => p.Blog).ToListAsync();
ReferenceEquals(p2[0].Blog, p2[1].Blog);   // True
```

**Cú pháp — đổi mặc định cho cả context**

```csharp
// Mọi query mặc định no-tracking
optionsBuilder.UseSqlite(cs).UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking);

// Chỗ cần ghi thì bật lại
var blog = await db.Blogs.AsTracking().FirstAsync(b => b.Id == id);
```

**Lưu ý**
- `Select` ra DTO / kiểu ẩn danh → không có entity để track → **không cần** `AsNoTracking()`. Nếu projection chứa nguyên entity (vd `Select(b => new { b, b.Posts.Count })`) thì entity đó **vẫn** bị track.
- Lợi ích no-tracking: không snapshot, không `DetectChanges`, context không giữ tham chiếu → GC thu được sớm. Mức nhanh hơn tùy dữ liệu — đo, đừng đoán.

→ README [2.B](README.md#b-tối-ưu-hóa-hiệu-năng-với-asnotracking)

## 5. Cập nhật entity không được track

**Là gì** — Entity đến từ client (DTO map ra) hoặc từ query `AsNoTracking` đang `Detached`; phải cho context biết thì `SaveChanges` mới sinh SQL.

| Cách | Trạng thái sau | SQL | Ghi chú |
|---|---|---|---|
| Nạp (tracking) rồi gán property | `Modified` cột đổi | SELECT + `UPDATE` cột đổi | 2 lệnh; biết được không tồn tại → 404 |
| `Update(entity)` | `Modified` **mọi cột** | `UPDATE` mọi cột | Ghi đè cả cột client không gửi; Id không có trong DB → `DbUpdateConcurrencyException` (0 dòng) |
| `Attach(entity)` + `IsModified` | `Unchanged` → `Modified` cột chọn | `UPDATE` cột chọn | Cập nhật một phần, không cần nạp |
| `ExecuteUpdateAsync` | Không track | `UPDATE ... WHERE` | 1 lệnh chạy ngay ([11](#11-executeupdate-và-executedelete)) |

**Cú pháp**

```csharp
// Cập nhật đúng 1 cột mà không SELECT trước
var blog = new Blog { Id = 1, Name = "Tên mới" };
context.Attach(blog);                                         // Unchanged
context.Entry(blog).Property(b => b.Name).IsModified = true;  // Modified
await context.SaveChangesAsync();   // UPDATE "Blogs" SET "Name" = @p0 WHERE "Id" = @p1
```

**Ví dụ — lỗi kinh điển**

```csharp
var b = await context.Blogs.AsNoTracking().FirstAsync();
b.Name = "X";
await context.SaveChangesAsync();   // 0 dòng — b đang Detached
```

→ README [4.B](README.md#b-bẫy-cập-nhật-dữ-liệu-thất-bại-khi-sử-dụng-asnotracking)

## 6. Nạp dữ liệu liên quan: eager, explicit, lazy

**Là gì** — Mặc định EF **không** nạp navigation. `blog.Posts` rỗng (`Count == 0`) nếu không nạp — trừ khi context đã track sẵn các post đó (**relationship fixup** tự nối vào).

| Chiến lược | Cách | Số query | Ưu | Nhược |
|---|---|---|---|---|
| **Eager** | `Include` / `ThenInclude` | 1 (hoặc nhiều nếu split) | Biết trước SQL | Dễ nạp thừa, cartesian explosion |
| **Explicit** | `Entry(x).Collection(...).LoadAsync()` | +1 mỗi lần gọi | Nạp đúng lúc cần, lọc được | Dễ thành N+1 nếu gọi trong vòng lặp |
| **Lazy** | Proxy / `ILazyLoader`, truy cập navigation là query | +1 mỗi navigation | Viết ít code | N+1 ẩn, query ngoài ý muốn, đồng bộ |
| **Projection** | `Select(...)` | 1 | Chỉ lấy cột cần | Không ra entity để sửa |

**Cú pháp — Eager**

```csharp
var blog = await context.Blogs
    .Include(b => b.Posts)
        .ThenInclude(p => p.Tags)         // cấp 2: Post → Tags
    .FirstOrDefaultAsync(b => b.Id == 1);

// Nhiều nhánh ngang hàng: mỗi nhánh một Include
var posts = await context.Posts
    .Include(p => p.Blog)
    .Include(p => p.Tags)
    .ToListAsync();

// Theo chuỗi tên (ít dùng)
var x = await context.Blogs.Include("Posts.Tags").ToListAsync();
```

```sql
-- Single query: LEFT JOIN, cột Blog lặp lại ở mọi dòng
SELECT "b"."Id", "b"."Name", "b"."Url", "s"."Id", "s"."Title", "s"."BlogId", "s"."Name0" ...
FROM "Blogs" AS "b"
LEFT JOIN (
    SELECT "p"."Id", "p"."Title", "p"."BlogId", "t"."Name" AS "Name0" ...
    FROM "Posts" AS "p"
    LEFT JOIN (SELECT ... FROM "PostTag" AS "p0" INNER JOIN "Tags" AS "t" ON "p0"."TagsId" = "t"."Id") AS "t" ON "p"."Id" = "t"."PostsId"
) AS "s" ON "b"."Id" = "s"."BlogId"
WHERE "b"."Id" = @id
ORDER BY "b"."Id", "s"."Id" ...
```

**Cú pháp — Filtered include (EF 5+)** — hỗ trợ `Where`, `OrderBy(Descending)`, `ThenBy(Descending)`, `Skip`, `Take`.

```csharp
var blogs = await context.Blogs
    .Include(b => b.Posts
        .Where(p => p.Title.Contains("EF"))
        .OrderByDescending(p => p.Id)
        .Take(5))
    .ToListAsync();
```

**Cú pháp — Explicit** (lab: `Count` trước 0, sau 2)

```csharp
var blog = await context.Blogs.FirstAsync(b => b.Id == 1);
Console.WriteLine(blog.Posts.Count);                              // 0

await context.Entry(blog).Collection(b => b.Posts).LoadAsync();   // collection
Console.WriteLine(blog.Posts.Count);                              // 2

var post = await context.Posts.FirstAsync();
await context.Entry(post).Reference(p => p.Blog).LoadAsync();     // reference

// Chỉ nạp một phần / chỉ đếm, không nạp
await context.Entry(blog).Collection(b => b.Posts).Query()
    .Where(p => p.Title.StartsWith("Chiến")).LoadAsync();
var count = await context.Entry(blog).Collection(b => b.Posts).Query().CountAsync();
```

**Cú pháp — Lazy (proxy)**

```powershell
dotnet add package Microsoft.EntityFrameworkCore.Proxies
```

```csharp
optionsBuilder.UseLazyLoadingProxies().UseSqlite(cs);

public class Blog
{
    public int Id { get; set; }
    public virtual ICollection<Post> Posts { get; set; } = new List<Post>();  // phải virtual
}
```

**Lưu ý**
- Lazy cần: package Proxies + `UseLazyLoadingProxies()` + navigation `virtual` + class `public`, không `sealed` + entity lấy từ context (không `new`). Chỉ chạy khi context còn sống. Không dùng proxy thì inject `ILazyLoader` vào entity.
- Web API thường **tắt** lazy loading: N+1 ẩn, query đồng bộ chặn thread, serializer JSON duyệt navigation là kích hoạt query (thậm chí vòng lặp).
- Filtered include với query **tracking**: post đã được track từ trước vẫn bị fixup vào `blog.Posts` dù không khớp filter → dùng no-tracking hoặc context mới khi cần kết quả chính xác.

→ README [2.C](README.md#c-3-chiến-lược-nạp-dữ-liệu-liên-quan-loading-related-data)

## 7. N+1 query

**Là gì** — 1 query lấy danh sách cha + **N** query lấy con (mỗi cha một query). Số round-trip tăng theo dữ liệu. Nguyên nhân: query trong vòng lặp, explicit load trong vòng lặp, hoặc lazy loading.

**Sơ đồ**

```mermaid
sequenceDiagram
    participant App
    participant DB
    App->>DB: SELECT * FROM Blogs
    DB-->>App: 100 blogs
    loop mỗi blog
        App->>DB: SELECT * FROM Posts WHERE BlogId = @id
        DB-->>App: posts
    end
    Note over App,DB: 101 query. Sửa: Include hoặc Select → 1 query
```

**Ví dụ**

```csharp
// SAI: query trong vòng lặp (hoặc lazy loading)
var blogs = await context.Blogs.ToListAsync();
foreach (var b in blogs)
{
    var n = await context.Posts.CountAsync(p => p.BlogId == b.Id);   // N query
}

// ĐÚNG: 1 query
var stats = await context.Blogs
    .Select(b => new { b.Name, PostCount = b.Posts.Count })
    .ToListAsync();
```

```sql
SELECT "b"."Name", (
    SELECT COUNT(*) FROM "Posts" AS "p" WHERE "b"."Id" = "p"."BlogId") AS "PostCount"
FROM "Blogs" AS "b"
```

**Lưu ý** — Nhận biết: bật log SQL ([16](#16-log-sql-và-interceptor)), thấy **cùng một câu SQL lặp lại** chỉ khác tham số.

→ README [4.A](README.md#a-bẫy-n1-queries-khi-dùng-lazy-loading)

## 8. Cartesian explosion, data duplication và split query

**Là gì**
- `Include` collection = `JOIN`. Hai vấn đề khác nhau:
  - **Cartesian explosion**: Include **2+ collection ngang hàng** (cùng cấp, vd `Blog.Posts` và `Blog.Contributors`) → DB trả **tích chéo**: 50 posts × 20 contributors = 1000 dòng cho một blog thay vì 70.
  - **Data duplication**: chuỗi `Include(...).ThenInclude(...)` (khác cấp) **không** nhân chéo — mỗi lá (tag) một dòng — nhưng cột của cha / ông lặp lại ở mọi dòng. Chỉ đáng lo khi bảng cha có cột rất lớn.
- `AsSplitQuery()` tách thành nhiều câu SQL — mỗi collection một câu — rồi ghép object trong RAM. Navigation 1-1 / reference vẫn nạp bằng JOIN trong cùng câu.

**Ví dụ — data duplication** (seed của lab)

| Blog | Post | Tags của post |
|---|---|---|
| Lập Trình .NET Chuyên Sâu | Làm chủ ChangeTracker | C#, EFCore |
| | Chiến lược Split Query | Performance |

Single query `Include(Posts).ThenInclude(Tags)` — Blog lặp lại ở mọi dòng:

| Blog.Id | Blog.Name | Post.Id | Post.Title | Tag.Name |
|---|---|---|---|---|
| 1 | Lập Trình .NET Chuyên Sâu | 1 | Làm chủ ChangeTracker | C# |
| 1 | Lập Trình .NET Chuyên Sâu | 1 | Làm chủ ChangeTracker | EFCore |
| 1 | Lập Trình .NET Chuyên Sâu | 2 | Chiến lược Split Query | Performance |

**Cú pháp**

```csharp
var blog = await context.Blogs
    .AsSplitQuery()
    .Include(b => b.Posts)
        .ThenInclude(p => p.Tags)
    .FirstOrDefaultAsync(b => b.Id == 1);

// Mặc định split cho cả context, chỗ cần thì AsSingleQuery()
optionsBuilder.UseSqlite(cs, o => o.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery));
var one = await context.Blogs.Include(b => b.Posts).AsSingleQuery().ToListAsync();
```

```sql
-- 1
SELECT "b"."Id", "b"."Name", "b"."Url" FROM "Blogs" AS "b" WHERE "b"."Id" = @id ORDER BY "b"."Id" LIMIT 1;
-- 2: không dùng IN (...) mà JOIN lại câu 1 làm subquery
SELECT "p"."Id", "p"."Title", "p"."BlogId", "b0"."Id" FROM (...blog...) AS "b0"
INNER JOIN "Posts" AS "p" ON "b0"."Id" = "p"."BlogId" ORDER BY "b0"."Id", "p"."Id";
-- 3
SELECT "s"."PostsId", "s"."TagsId", "s"."Name", ... FROM (...blog...) AS "b0"
INNER JOIN "Posts" AS "p" ON ... INNER JOIN (SELECT ... FROM "PostTag" ... JOIN "Tags" ...) AS "s" ON ...;
```

**Sơ đồ**

```mermaid
flowchart LR
    Q["Include Posts.ThenInclude Tags"] --> S{"Chế độ"}
    S -->|"Single (mặc định)"| A["1 SQL, LEFT JOIN, cột cha lặp lại"]
    S -->|"AsSplitQuery"| B["SQL Blogs"]
    S -->|"AsSplitQuery"| C["SQL Posts"]
    S -->|"AsSplitQuery"| D["SQL Tags"]
    B --> R["Ghép object trong RAM"]
    C --> R
    D --> R
```

**Lưu ý**
- Mặc định là single query. EF ghi **cảnh báo** vào log khi query nạp nhiều collection mà chưa chọn chế độ (cả global lẫn `AsSingleQuery` / `AsSplitQuery`).
- Split query không nhất quán tuyệt đối: dữ liệu đổi giữa các câu → kết quả lệch, trừ khi bọc transaction snapshot / serializable.
- `Skip` / `Take` + split query trên EF **trước 10** (lab dùng EF 8): `OrderBy` phải **duy nhất** (vd thêm `.ThenBy(b => b.Id)`), không thì mỗi câu SQL có thể lấy tập khác nhau. EF 10 tự giữ thứ tự nhất quán giữa các câu.
- Phần lớn DB chỉ cho một query chạy cùng lúc → kết quả câu trước phải buffer hết trong RAM rồi mới chạy câu sau.

→ README [2.D](README.md#d-bùng-nổ-tích-descartes-cartesian-explosion--giải-pháp-split-queries)

## 9. Projection

**Là gì** — `Select` chỉ lấy cột cần → ít dữ liệu, không tracking, không cartesian explosion, không N+1. Cách tốt nhất cho API đọc.

**Cú pháp**

```csharp
public record BlogSummary(int Id, string Name, int PostCount, List<string> LatestTitles);

var list = await context.Blogs
    .OrderBy(b => b.Id)
    .Select(b => new BlogSummary(
        b.Id,
        b.Name,
        b.Posts.Count,
        b.Posts.OrderByDescending(p => p.Id).Select(p => p.Title).Take(3).ToList()))
    .ToListAsync();
```

| | `Include` rồi map bằng C# | `Select` ra DTO |
|---|---|---|
| Cột lấy về | Mọi cột của mọi bảng include | Chỉ cột dùng |
| Tracking | Có (trừ `AsNoTracking`) | Không |
| Số tổng hợp | Đếm trong RAM sau khi nạp hết | `COUNT` trong SQL |

**Lưu ý**
- `Include` đứng trước `Select` **bị bỏ qua** — projection tự quyết cột nào cần.
- Chỉ dùng hàm C# EF dịch được sang SQL trong `Select` / `Where`; gọi method tự viết ở `Select` **cuối cùng** thì EF chạy phía client (được), ở `Where` thì lỗi `could not be translated`.

## 10. Raw SQL

**Là gì** — Viết SQL tay khi LINQ không diễn đạt được (hàm riêng của DB, stored procedure, query đã tối ưu tay).

| API | Trả về | Ghi chú |
|---|---|---|
| `DbSet.FromSql($"...")` (EF 7+) | Entity, ghép LINQ tiếp được | Interpolated → **tự thành tham số**, an toàn |
| `DbSet.FromSqlInterpolated($"...")` | như trên | Tên cũ (EF 3–6) |
| `DbSet.FromSqlRaw("... {0}", value)` | Entity | Placeholder `{0}` an toàn; **nối chuỗi thì không** |
| `Database.SqlQuery<T>($"...")` | Scalar (EF 7+), kiểu không map (EF 8+) | Cột scalar phải đặt alias `Value` nếu ghép LINQ tiếp |
| `Database.ExecuteSqlAsync($"...")` (EF 7+) | Số dòng | `INSERT/UPDATE/DELETE`, gọi stored procedure |
| `Database.ExecuteSqlRawAsync(...)` | Số dòng | Như trên, dạng raw |

**Cú pháp**

```csharp
var name = "Lập Trình .NET Chuyên Sâu";
var blogs = await context.Blogs
    .FromSql($"SELECT * FROM Blogs WHERE Name = {name}")   // → WHERE Name = @p0
    .Include(b => b.Posts)
    .Where(b => b.Url != "")
    .ToListAsync();

var ids = await context.Database
    .SqlQuery<int>($"SELECT Id AS Value FROM Blogs")
    .ToListAsync();

var rows = await context.Database
    .ExecuteSqlAsync($"UPDATE Posts SET Content = {""} WHERE BlogId = {1}");
```

**Ví dụ — injection**

```csharp
// NGUY HIỂM: nối chuỗi → SQL injection
context.Blogs.FromSqlRaw("SELECT * FROM Blogs WHERE Name = '" + input + "'");
// AN TOÀN
context.Blogs.FromSqlRaw("SELECT * FROM Blogs WHERE Name = {0}", input);
context.Blogs.FromSql($"SELECT * FROM Blogs WHERE Name = {input}");
```

**Lưu ý**
- `FromSql` phải trả **đủ cột** của entity, tên cột khớp mapping. Tên bảng / cột không tham số hóa được — muốn động thì tự whitelist.
- Kết quả `FromSql` mặc định vẫn **tracking** như query thường.
- (EF 10) Có analyzer cảnh báo khi nối chuỗi bên trong lời gọi raw SQL.

## 11. ExecuteUpdate và ExecuteDelete

**Là gì** — `ExecuteUpdateAsync` / `ExecuteDeleteAsync` (EF 7+) dịch thẳng thành **một** `UPDATE` / `DELETE`, chạy **ngay**, bỏ qua Change Tracker và `SaveChanges`, trả số dòng ảnh hưởng.

**Cú pháp**

```csharp
await context.Posts
    .Where(p => p.BlogId == 1)
    .ExecuteUpdateAsync(s => s
        .SetProperty(p => p.Title, p => p.Title + " (cũ)")   // dùng giá trị cột hiện tại
        .SetProperty(p => p.Content, ""));                    // hằng số

var deleted = await context.Tags.Where(t => !t.Posts.Any()).ExecuteDeleteAsync();
```

```sql
UPDATE "Posts" AS "p"
SET "Title" = "p"."Title" || ' (cũ)',
    "Content" = @p
WHERE "p"."BlogId" = 1;

DELETE FROM "Tags" AS "t"
WHERE NOT EXISTS (
    SELECT 1 FROM "PostTag" AS "p" WHERE "t"."Id" = "p"."TagsId");
```

```csharp
// EF 10: lambda dạng khối (không còn phải là expression tree), set có điều kiện
await context.Posts.ExecuteUpdateAsync(s =>
{
    s.SetProperty(p => p.Content, "");
    if (renameTitle)
    {
        s.SetProperty(p => p.Title, "Draft");
    }
});
```

| | Nạp + sửa + `SaveChanges` | `ExecuteUpdate/Delete` |
|---|---|---|
| Số lệnh | SELECT + UPDATE (mỗi dòng, có gom lô) | 1 lệnh cho mọi dòng |
| Change Tracker | Cập nhật | **Không biết** — entity đang track vẫn giữ giá trị cũ |
| Interceptor `SaveChanges`, audit | Chạy | **Không** chạy |
| Cascade delete | EF xử lý con đang track | Chỉ cascade ở DB (`ON DELETE CASCADE`) |
| Concurrency token | Kiểm tra | Không tự kiểm tra |
| Transaction chung với `SaveChanges` | Tự có | Phải `BeginTransaction` nếu cần |

## 12. Global query filter

**Là gì** — Điều kiện `WHERE` tự thêm vào **mọi** query của entity — soft delete, multi-tenant.

**Cú pháp**

```csharp
public class Post
{
    // ...
    public bool IsDeleted { get; set; }
}

modelBuilder.Entity<Post>().HasQueryFilter(p => !p.IsDeleted);

// Multi-tenant: filter tham chiếu field của context → giá trị lấy theo từng instance
public class AdvancedDbContext(ITenantProvider tenant) : DbContext
{
    private readonly int _tenantId = tenant.TenantId;
    protected override void OnModelCreating(ModelBuilder mb) =>
        mb.Entity<Blog>().HasQueryFilter(b => b.TenantId == _tenantId);
}
```

```csharp
var visible = await context.Posts.ToListAsync();                         // WHERE NOT "p"."IsDeleted"
var all = await context.Posts.IgnoreQueryFilters().ToListAsync();        // bỏ filter
```

```csharp
// EF 10: filter có tên, tắt riêng từng cái
modelBuilder.Entity<Blog>()
    .HasQueryFilter("SoftDelete", b => !b.IsDeleted)
    .HasQueryFilter("Tenant", b => b.TenantId == _tenantId);
var withDeleted = await context.Blogs.IgnoreQueryFilters(["SoftDelete"]).ToListAsync();
```

**Lưu ý**
- Filter áp dụng cả với `Include`. EF 8/9: mỗi entity chỉ **một** filter (gọi lần 2 ghi đè lần 1) — gộp bằng `&&`.
- Soft delete thường đi kèm interceptor đổi `Deleted` → `Modified` + `IsDeleted = true` ([16](#16-log-sql-và-interceptor)).
- Cha bị lọc nhưng con không (hoặc ngược lại) → navigation bắt buộc thành null, EF cảnh báo trong log.

## 13. Optimistic concurrency

**Là gì** — Không khóa dòng. Khi `UPDATE` / `DELETE`, EF thêm điều kiện `WHERE Token = @originalValue`. Không dòng nào khớp → người khác đã sửa → `DbUpdateConcurrencyException`.

**Sơ đồ**

```mermaid
sequenceDiagram
    participant A as User A
    participant B as User B
    participant DB
    A->>DB: SELECT Blog 1 (Version = 1)
    B->>DB: SELECT Blog 1 (Version = 1)
    A->>DB: UPDATE ... SET Version = 2 WHERE Id = 1 AND Version = 1
    DB-->>A: 1 row
    B->>DB: UPDATE ... SET Version = 2 WHERE Id = 1 AND Version = 1
    DB-->>B: 0 row
    Note over B: DbUpdateConcurrencyException
```

**Cú pháp — khai báo token**

| Database | Cách | Ai tăng giá trị |
|---|---|---|
| SQL Server | `[Timestamp] public byte[] RowVersion { get; set; } = [];` hoặc `.IsRowVersion()` | DB tự tăng (`rowversion`) |
| PostgreSQL (Npgsql) | `[Timestamp] public uint Version { get; set; }` → cột hệ thống `xmin` | DB tự đổi |
| SQLite / mọi DB | `[ConcurrencyCheck] public int Version { get; set; }` hoặc `.IsConcurrencyToken()` | **App** phải tự tăng (interceptor / trước `SaveChanges`) |

```csharp
public class Blog
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;

    [ConcurrencyCheck]
    public int Version { get; set; }
}
```

```sql
UPDATE "Blogs" SET "Name" = @p0, "Version" = @p1 WHERE "Id" = @p2 AND "Version" = @p3;
```

**Cú pháp — xử lý xung đột**

```csharp
try
{
    await context.SaveChangesAsync();
}
catch (DbUpdateConcurrencyException ex)
{
    foreach (var entry in ex.Entries)
    {
        var dbValues = await entry.GetDatabaseValuesAsync();
        if (dbValues is null)
        {
            continue;   // dòng đã bị xóa
        }

        // Client wins: lấy giá trị DB làm "gốc" rồi lưu lại giá trị của mình
        entry.OriginalValues.SetValues(dbValues);
        // Database wins: entry.CurrentValues.SetValues(dbValues); hoặc await entry.ReloadAsync();
    }
    await context.SaveChangesAsync();
}
```

**Lưu ý** — Web API thường trả **409 Conflict** (hoặc 412 khi dùng ETag / `If-Match`) để client tải lại rồi thử lại. Pessimistic lock: xem [18](#18-chọn-cái-nào).

## 14. Transaction

**Là gì** — Mỗi `SaveChanges` tự chạy trong **một transaction** — hoặc lưu hết, hoặc không gì cả. Chỉ cần transaction thủ công khi gộp **nhiều** `SaveChanges` / `ExecuteUpdate` / raw SQL.

**Cú pháp**

```csharp
await using var tx = await context.Database.BeginTransactionAsync();
try
{
    context.Tags.Add(new Tag { Name = "Mới" });
    await context.SaveChangesAsync();

    await context.Posts.Where(p => p.Id == 1)
        .ExecuteUpdateAsync(s => s.SetProperty(p => p.Title, "Đã gắn tag"));

    await tx.CommitAsync();
}
catch
{
    await tx.RollbackAsync();   // dispose không commit cũng tự rollback
    throw;
}
```

```csharp
// Savepoint
await tx.CreateSavepointAsync("BeforeTags");
// ...
await tx.RollbackToSavepointAsync("BeforeTags");

// Chọn isolation level (namespace System.Data)
await using var tx2 = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
```

```csharp
// Có EnableRetryOnFailure (SQL Server, Npgsql) thì transaction tự mở phải bọc trong execution strategy
var strategy = context.Database.CreateExecutionStrategy();
await strategy.ExecuteAsync(async () =>
{
    await using var tx = await context.Database.BeginTransactionAsync();
    // ... SaveChanges
    await tx.CommitAsync();
});
```

**Lưu ý** — Bảng isolation level ở [19](#19-bảng-api-và-cấu-hình-hay-dùng).

---

## 15. Lab của mục: model, DbContext ghi log, kịch bản

**Model** — `Blog` 1-N `Post`, `Post` N-N `Tag` (EF tự sinh bảng nối `PostTag`).

```csharp
public class Blog
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public ICollection<Post> Posts { get; set; } = new List<Post>();
}

public class Post
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public int BlogId { get; set; }
    public Blog Blog { get; set; } = null!;
    public ICollection<Tag> Tags { get; set; } = new List<Tag>();
}

public class Tag
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public ICollection<Post> Posts { get; set; } = new List<Post>();
}
```

**DbContext ghi log SQL** (`Data/AdvancedDbContext.cs`)

```csharp
protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
{
    optionsBuilder
        .UseSqlite("Data Source=efcore_advanced.db")
        .LogTo(Console.WriteLine, new[] { DbLoggerCategory.Database.Command.Name }, LogLevel.Information)
        .EnableSensitiveDataLogging();
}

protected override void OnModelCreating(ModelBuilder modelBuilder)
{
    modelBuilder.Entity<Post>().HasMany(p => p.Tags).WithMany(t => t.Posts);
}
```

**Kịch bản** (`Program.cs`, chạy `dotnet run --project src\07_EFCore_Advanced`)

| Thí nghiệm | Làm gì | Kết quả |
|---|---|---|
| Seed | `EnsureDeleted` + `EnsureCreated`, 1 blog, 2 post, 3 tag | Một `SaveChanges` |
| 1. ChangeTracker | `FirstAsync` → sửa `Name` | `Unchanged` → `Modified` |
| 2. AsNoTracking | `AsNoTracking().FirstAsync` | `Detached` |
| 3. Single query | `Include(Posts).ThenInclude(Tags)` | 1 câu SQL có JOIN |
| 4. Split query | như trên + `AsSplitQuery()` | 3 câu SQL |
| 5. Explicit loading | `Collection(b => b.Posts).LoadAsync()` | `Posts.Count` 0 → 2 |

→ README [3.C](README.md#c-kịch-bản-thực-nghiệm-changetracker-asnotracking--split-query)

## 16. Log SQL và interceptor

**Cú pháp — xem SQL EF sinh ra**

```csharp
optionsBuilder
    .UseSqlite("Data Source=efcore_advanced.db")
    .LogTo(Console.WriteLine,
        new[] { DbLoggerCategory.Database.Command.Name },
        LogLevel.Information)
    .EnableSensitiveDataLogging()   // hiện giá trị tham số — CHỈ dùng ở dev
    .EnableDetailedErrors();        // lỗi đọc dữ liệu chi tiết hơn — chỉ dev (lab không bật)

// Không chạy, chỉ xem SQL
string sql = context.Blogs.Where(b => b.Name == "B1").ToQueryString();
```

```json
// ASP.NET Core: bật/tắt qua appsettings
"Logging": {
  "LogLevel": {
    "Microsoft.EntityFrameworkCore.Database.Command": "Information"
  }
}
```

**Interceptor** — chặn và sửa hành vi EF ở các điểm: lưu thay đổi, gửi lệnh SQL, mở connection, transaction.

| Interceptor | Dùng cho |
|---|---|
| `SaveChangesInterceptor` | Audit (`CreatedAt`, `UpdatedBy`), soft delete, tăng version, outbox |
| `DbCommandInterceptor` | Log / đo câu SQL chậm, thêm query hint |
| `DbConnectionInterceptor` | Đặt access token, session setting khi mở connection |
| `DbTransactionInterceptor` | Theo dõi commit / rollback |

```csharp
public class AuditInterceptor : SaveChangesInterceptor
{
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken ct = default)
    {
        foreach (var entry in eventData.Context!.ChangeTracker.Entries<Blog>())
        {
            if (entry.State == EntityState.Modified)
            {
                entry.Entity.Version++;
            }
        }
        return base.SavingChangesAsync(eventData, result, ct);
    }
}

optionsBuilder.UseSqlite(cs).AddInterceptors(new AuditInterceptor());
```

**Ví dụ — soft delete bằng interceptor**

```csharp
foreach (var entry in context.ChangeTracker.Entries<Post>().Where(e => e.State == EntityState.Deleted))
{
    entry.State = EntityState.Modified;
    entry.Entity.IsDeleted = true;
}
```

Kết hợp global query filter `!p.IsDeleted` ([12](#12-global-query-filter)) → `Remove()` thành "ẩn" thay vì xóa thật.

**Lưu ý** — Mặc định EF **không** log giá trị tham số; `EnableSensitiveDataLogging` bật lên — không dùng ở production.

## 17. Compiled query, DbContext pooling, batching

**Compiled query** — EF cache bản dịch LINQ → SQL theo hình dạng query, nhưng mỗi lần vẫn phải tính khóa cache từ expression tree. Compiled query bỏ luôn bước đó — đáng dùng cho query **rất nóng**.

```csharp
public static class Queries
{
    public static readonly Func<AdvancedDbContext, int, Task<Post?>> PostById =
        EF.CompileAsyncQuery((AdvancedDbContext db, int id) =>
            db.Posts.FirstOrDefault(p => p.Id == id));
}

var post = await Queries.PostById(context, 1);
```

Luôn dùng **tham số** thay vì nhúng hằng số thay đổi vào LINQ: biến C# trong `Where(p => p.Id == id)` thành `@id` → một bản SQL cache cho mọi giá trị.

**DbContext pooling**

```csharp
builder.Services.AddDbContextPool<AppDbContext>(o => o.UseSqlite(cs), poolSize: 1024);   // 1024 là mặc định
// Ngoài request (Blazor, background, nhiều luồng): factory, tự tạo / dispose context
builder.Services.AddPooledDbContextFactory<AppDbContext>(o => o.UseSqlite(cs));
await using var db = await factory.CreateDbContextAsync();
```

Tái dùng instance context (reset state) thay vì tạo mới mỗi request. Context không được giữ state riêng theo request (field gán trong constructor từ service scoped).

**Batching** — `SaveChanges` gom nhiều `INSERT` / `UPDATE` / `DELETE` thành ít round-trip; kích thước lô do provider quyết định, chỉnh bằng `o.MaxBatchSize(n)` trong `UseSqlServer(...)` / `UseNpgsql(...)`. Vì vậy `AddRange` + **một** `SaveChanges` nhanh hơn `SaveChanges` trong vòng lặp.

**Lưu ý** — `DbContext` **không thread-safe**: không chạy hai query song song trên cùng một context (`Task.WhenAll`) — mỗi luồng một context.

---

## 18. Chọn cái nào

**Nạp dữ liệu liên quan**

| Tình huống | Chọn |
|---|---|
| API GET trả DTO | `Select` projection |
| Cần entity để sửa cả graph | `Include` / `ThenInclude` (tracking) |
| Include 2+ collection ngang hàng hoặc collection lớn | `Include` + `AsSplitQuery()` |
| Chỉ đôi khi cần con, tùy điều kiện | Explicit loading |
| Web API | Tắt lazy loading |

**Single query hay split query**

| | Single query | Split query |
|---|---|---|
| Round-trip | 1 | 1 + số collection |
| Dữ liệu trùng | Nhiều (nhân dòng, cột cha lặp) | Không |
| Nhất quán | Một snapshot | Có thể lệch nếu dữ liệu đổi giữa các câu (trừ khi bọc transaction snapshot / serializable) |
| `Skip/Take` | An toàn | EF < 10: cần `OrderBy` duy nhất |
| Dùng khi | Include reference / 1 collection nhỏ | 2+ collection, collection lớn |

**Cập nhật**

| Tình huống | Chọn |
|---|---|
| Sửa một entity từ form, cần biết 404 | Nạp tracking rồi gán property |
| Cập nhật một phần, đã chắc tồn tại | `Attach` + `IsModified` |
| Thay toàn bộ (PUT đủ trường) | `Update(entity)` |
| Cùng một thay đổi cho nhiều dòng | `ExecuteUpdateAsync` / `ExecuteDeleteAsync` |
| Cần audit / interceptor / concurrency check | `SaveChanges` (không dùng `ExecuteUpdate`) |

**Optimistic hay pessimistic**

| | Optimistic | Pessimistic |
|---|---|---|
| Cơ chế | Token, kiểm tra lúc ghi | Khóa dòng khi đọc (`SELECT ... FOR UPDATE`, `UPDLOCK`) |
| EF Core hỗ trợ sẵn | Có | Không — dùng raw SQL trong transaction |
| Hợp với | Xung đột hiếm, web | Xung đột thường xuyên, đoạn ngắn (đặt vé, trừ kho) |

## 19. Bảng API và cấu hình hay dùng

**Cấu hình context**

| Cấu hình | Mặc định | Ghi chú |
|---|---|---|
| `UseQueryTrackingBehavior(...)` | `TrackAll` | `NoTracking`, `NoTrackingWithIdentityResolution` |
| `UseQuerySplittingBehavior(...)` | `SingleQuery` | đặt trong lambda của provider (`UseSqlite(cs, o => ...)`) |
| `ChangeTracker.AutoDetectChangesEnabled` | `true` | tắt khi thêm rất nhiều entity |
| `EnableSensitiveDataLogging()` | tắt | chỉ dev |
| `EnableDetailedErrors()` | tắt | chỉ dev |
| `UseLazyLoadingProxies()` | không có | cần package Proxies |
| `AddDbContextPool(..., poolSize)` | 1024 | |
| `EnableRetryOnFailure()` | tắt | SQL Server / Npgsql; bắt buộc bọc transaction bằng execution strategy |

**Isolation level**

| Isolation level | Chặn được | Ghi chú |
|---|---|---|
| Read Uncommitted | — | Đọc được dữ liệu chưa commit (dirty read) |
| Read Committed | Dirty read | Mặc định SQL Server, PostgreSQL |
| Repeatable Read | + Non-repeatable read | |
| Serializable | + Phantom read | Chặt nhất, dễ deadlock / lỗi serialization |
| Snapshot (SQL Server) | Như Serializable về đọc, dùng row versioning | Cần bật trên DB |

**Tính năng theo phiên bản**

| Tính năng | Từ |
|---|---|
| Filtered include | EF 5 |
| `FromSql`, `ExecuteSql`, `SqlQuery<scalar>`, `ExecuteUpdate/Delete` | EF 7 |
| `SqlQuery<T>` kiểu không map | EF 8 |
| Named query filter, `ExecuteUpdate` lambda khối, split query giữ thứ tự nhất quán, `Contains` trên collection tham số dịch thành nhiều tham số `IN (@ids1, @ids2, ...)` | EF 10 |

## 20. Checklist hiệu năng

| Việc | Vì sao |
|---|---|
| `AsNoTracking()` / projection cho API đọc | Bỏ snapshot, giảm GC |
| `Select` chỉ cột cần | Ít dữ liệu, không cartesian |
| Tránh N+1: không query trong vòng lặp, tắt lazy loading | Giảm round-trip |
| `AsSplitQuery()` khi Include 2+ collection | Tránh nhân dòng |
| Phân trang `Skip/Take` + `OrderBy` ổn định; trang sâu dùng keyset (`Where(p => p.Id > lastId)`) | `OFFSET` lớn phải quét bỏ nhiều dòng |
| `AnyAsync()` thay `CountAsync() > 0` | `EXISTS` dừng ở dòng đầu |
| `ExecuteUpdate/Delete` cho thao tác hàng loạt | 1 lệnh thay vì N |
| `AddRange` + 1 `SaveChanges` thay vì `SaveChanges` trong vòng lặp | EF gom lệnh (batching) |
| Index cho cột hay `Where` / `OrderBy` / FK | Tránh full scan |
| Luôn dùng API async trong web (`ToListAsync`...) | Không chặn thread pool |
| Context ngắn hạn; job dài thì scope ngắn / `ChangeTracker.Clear()` theo lô | Tránh phình bộ nhớ |
| Query nóng: tham số thay hằng số, compiled query, pooling | Giảm chi phí dịch query / tạo context |
| Đo bằng log SQL + `ToQueryString` + BenchmarkDotNet, không đoán | Tối ưu đúng chỗ |

## 21. Bẫy hay gặp

| Triệu chứng | Nguyên nhân | Cách sửa | README |
|---|---|---|---|
| Duyệt 100 blog đọc `blog.Posts` → 101 query | N+1 do lazy loading | Tắt lazy loading; `Include` hoặc `Select` | [4.A](README.md#a-bẫy-n1-queries-khi-dùng-lazy-loading) |
| Sửa rồi `SaveChanges` nhưng DB không đổi | Entity đọc bằng `AsNoTracking` → `Detached` | Query tracking, hoặc `Attach` + `IsModified`, hoặc `Update` | [4.B](README.md#b-bẫy-cập-nhật-dữ-liệu-thất-bại-khi-sử-dụng-asnotracking) |
| Background service ngốn RAM dần → OOM | Một DbContext sống lâu, Change Tracker giữ hàng triệu entity | Scope ngắn, `AsNoTracking`, `ChangeTracker.Clear()` theo lô | [4.C](README.md#c-bẫy-rò-rỉ-bộ-nhớ-memory-leak-do-changetracker-trong-background-service) |
| Payload phình, query chậm khi Include nhiều collection | Cartesian explosion (collection ngang hàng) | `AsSplitQuery()` hoặc projection | [2.D](README.md#d-bùng-nổ-tích-descartes-cartesian-explosion--giải-pháp-split-queries) |
| Trang dữ liệu lệch / thiếu con khi split + phân trang | Split query + `Skip/Take` không `OrderBy` duy nhất (EF < 10) | `OrderBy` kèm khóa duy nhất | — |
| Tưởng đã nạp navigation nhưng không | `Include` trước `Select` bị bỏ qua | Projection lấy cột qua navigation | — |
| Query lại sau khi sửa vẫn thấy giá trị đang sửa | Identity resolution trả instance đang track | `ReloadAsync()` hoặc context mới | — |
| Đọc lại sau `ExecuteUpdate` vẫn giá trị cũ, audit không chạy | `ExecuteUpdate` bỏ qua Change Tracker và interceptor | Reload; chỉ dùng cho thao tác không cần tracking | — |
| SQL injection | `FromSqlRaw` nối chuỗi | `FromSql($"...")` hoặc placeholder `{0}` | — |
| Cột client không gửi bị ghi thành null / mặc định | `Update(entity)` đánh dấu mọi cột | Nạp rồi gán, hoặc `Attach` + `IsModified` | — |
| Không bao giờ phát hiện xung đột trên SQLite | `[ConcurrencyCheck]` mà app không tăng `Version` | Tăng `Version` trong interceptor / trước `SaveChanges` | — |
| Màn admin không thấy bản ghi đã xóa | Global query filter | `IgnoreQueryFilters()` | — |
| Lộ dữ liệu người dùng trong log | `EnableSensitiveDataLogging` ở production | Chỉ bật ở Development | — |
| `InvalidOperationException ... could not be translated` | Hàm C# không dịch được trong `Where` | Viết lại bằng biểu thức EF hiểu, hoặc lọc sau `ToListAsync()` khi dữ liệu nhỏ | — |
| `A second operation was started on this context instance...` | Hai query song song trên một context | Mỗi luồng một context (factory) | — |

## 22. Câu hỏi phỏng vấn

1. **Change Tracker là gì? Entity có những trạng thái nào?** Theo dõi các entity context biết. 5 trạng thái: `Detached`, `Added` (→ `INSERT`), `Unchanged`, `Modified` (→ `UPDATE` chỉ cột đổi), `Deleted` (→ `DELETE`). `SaveChanges` chạy tất cả trong một transaction. → [1](#1-change-tracker-và-năm-trạng-thái)
2. **EF biết cột nào đã đổi bằng cách nào?** Query tracking lưu snapshot giá trị gốc; `DetectChanges()` (tự chạy trong `SaveChanges`, `Entry()`) so giá trị hiện tại với snapshot. → [2](#2-snapshot-detectchanges-và-entry-api)
3. **Identity resolution là gì? `Find` khác `FirstOrDefault`?** Trong một context, một PK chỉ một instance; query lại trả instance cũ. `Find` xem Change Tracker trước, đã track thì không query, chỉ theo PK, không `Include`. → [3](#3-identity-resolution-find-và-firstordefault)
4. **`AsNoTracking()` là gì, khi nào dùng?** Không snapshot, không track → nhanh, ít bộ nhớ, GC nhẹ. Dùng cho API GET, báo cáo; `Select` ra DTO thì không cần. Graph có cha lặp lại → `AsNoTrackingWithIdentityResolution()`. → [4](#4-tracking-và-no-tracking)
5. **Đọc bằng `AsNoTracking`, sửa rồi `SaveChanges` nhưng DB không đổi — vì sao?** Entity `Detached`, Change Tracker không biết → 0 dòng. Sửa: query tracking, `Attach` + `IsModified`, hoặc `Update`. → [5](#5-cập-nhật-entity-không-được-track)
6. **Cập nhật entity từ DTO thế nào? `Update()` có vấn đề gì?** Nạp rồi gán (biết 404, chỉ cột đổi); `Update` đánh dấu mọi cột → ghi đè cột client không gửi; `Attach` + `IsModified` cập nhật một phần; `ExecuteUpdateAsync` một lệnh. → [5](#5-cập-nhật-entity-không-được-track)
7. **Eager, explicit, lazy loading khác nhau thế nào?** Eager: `Include` cùng query. Explicit: `Entry(...).Collection(...).LoadAsync()` khi cần. Lazy: proxy, truy cập navigation là query (Proxies + `virtual`). Web API thường tắt lazy. → [6](#6-nạp-dữ-liệu-liên-quan-eager-explicit-lazy)
8. **N+1 query là gì? Phát hiện và sửa?** 1 query cha + N query con; do query / load trong vòng lặp hoặc lazy loading. Phát hiện bằng log SQL (cùng câu lặp lại). Sửa: `Include` hoặc `Select` (`b.Posts.Count` → subquery `COUNT`). → [7](#7-n1-query)
9. **Cartesian explosion là gì? Khác data duplication thế nào?** Include 2+ collection ngang hàng → tích chéo (50 × 20 = 1000 dòng thay vì 70). Chuỗi `ThenInclude` khác cấp không nhân chéo, chỉ lặp cột cha (data duplication). → [8](#8-cartesian-explosion-data-duplication-và-split-query)
10. **Split query giải quyết gì, đánh đổi gì?** Mỗi collection một câu SQL, ghép trong RAM → không trùng dữ liệu. Đổi lại: nhiều round-trip, có thể lệch dữ liệu giữa các câu, `Skip/Take` cần `OrderBy` duy nhất (EF < 10), buffer kết quả. → [8](#8-cartesian-explosion-data-duplication-và-split-query)
11. **Vì sao projection thường tốt hơn `Include` cho API đọc?** Chỉ lấy cột cần, không tracking, không cartesian, không N+1, `COUNT` chạy trong SQL. `Include` trước `Select` bị bỏ qua. → [9](#9-projection)
12. **Raw SQL trong EF Core thế nào cho an toàn?** `FromSql($"...{name}")` tự tham số hóa; `FromSqlRaw("... {0}", v)` an toàn, nối chuỗi thì injection. Tên bảng / cột tự whitelist. → [10](#10-raw-sql)
13. **`ExecuteUpdateAsync` / `ExecuteDeleteAsync` khác nạp + `SaveChanges` thế nào?** Một lệnh SQL chạy ngay, trả số dòng; bỏ qua Change Tracker, interceptor, concurrency token; cascade chỉ ở DB; cần chung transaction thì `BeginTransaction`. → [11](#11-executeupdate-và-executedelete)
14. **Làm soft delete thế nào?** Cột `IsDeleted` + `HasQueryFilter(p => !p.IsDeleted)` + `SaveChangesInterceptor` đổi `Deleted` → `Modified`. Admin dùng `IgnoreQueryFilters()`; EF 10 có filter có tên. → [12](#12-global-query-filter)
15. **Hai user cùng sửa một bản ghi — EF xử lý thế nào?** Optimistic: concurrency token (`rowversion`, `xmin`, `[ConcurrencyCheck]`), EF thêm `WHERE Token = @original`, 0 dòng → `DbUpdateConcurrencyException` → client wins / database wins hoặc trả 409. Pessimistic phải raw SQL. → [13](#13-optimistic-concurrency)
16. **`SaveChanges` có transaction không? Khi nào cần thủ công?** Có, mỗi lần gọi một transaction. Thủ công khi gộp nhiều `SaveChanges` / `ExecuteUpdate` / raw SQL; có savepoint, isolation level; với retry thì bọc trong execution strategy. → [14](#14-transaction)
17. **Xem SQL EF sinh ra thế nào? Interceptor dùng làm gì?** `LogTo`, category `Microsoft.EntityFrameworkCore.Database.Command`, `ToQueryString()`. Interceptor: audit, soft delete, tăng version (`SaveChangesInterceptor`), đo SQL chậm (`DbCommandInterceptor`). → [16](#16-log-sql-và-interceptor)
18. **DbContext có thread-safe không? Pooling, factory dùng khi nào?** Không — mỗi luồng / request một context. `AddDbContextPool` tái dùng instance (mặc định 1024); `AddDbContextFactory` / `AddPooledDbContextFactory` cho Blazor, background, nhiều luồng. → [17](#17-compiled-query-dbcontext-pooling-batching)
19. **API dùng EF chậm hoặc background service ngốn RAM — kiểm tra gì?** Log SQL tìm N+1 / cartesian / lấy thừa cột → projection, `AsSplitQuery`, `AsNoTracking`; `AnyAsync`, keyset pagination, batching, index; context sống lâu → scope ngắn, `ChangeTracker.Clear()`. Đo, không đoán. → [20](#20-checklist-hiệu-năng)

## 23. Nguồn

- Change tracking: https://learn.microsoft.com/en-us/ef/core/change-tracking/ · Identity resolution: https://learn.microsoft.com/en-us/ef/core/change-tracking/identity-resolution
- Tracking vs no-tracking: https://learn.microsoft.com/en-us/ef/core/querying/tracking
- Nạp dữ liệu liên quan: https://learn.microsoft.com/en-us/ef/core/querying/related-data/ · Lazy loading: https://learn.microsoft.com/en-us/ef/core/querying/related-data/lazy
- Single vs split query: https://learn.microsoft.com/en-us/ef/core/querying/single-split-queries
- Raw SQL: https://learn.microsoft.com/en-us/ef/core/querying/sql-queries
- ExecuteUpdate / ExecuteDelete: https://learn.microsoft.com/en-us/ef/core/saving/execute-insert-update-delete
- Global query filter: https://learn.microsoft.com/en-us/ef/core/querying/filters
- Concurrency: https://learn.microsoft.com/en-us/ef/core/saving/concurrency
- Transaction: https://learn.microsoft.com/en-us/ef/core/saving/transactions · Connection resiliency: https://learn.microsoft.com/en-us/ef/core/miscellaneous/connection-resiliency
- Logging: https://learn.microsoft.com/en-us/ef/core/logging-events-diagnostics/simple-logging · Interceptor: https://learn.microsoft.com/en-us/ef/core/logging-events-diagnostics/interceptors
- Hiệu năng (pooling, compiled query, batching): https://learn.microsoft.com/en-us/ef/core/performance/advanced-performance-topics · https://learn.microsoft.com/en-us/ef/core/performance/efficient-querying · https://learn.microsoft.com/en-us/ef/core/performance/efficient-updating
- DbContext lifetime, thread-safety: https://learn.microsoft.com/en-us/ef/core/dbcontext-configuration/
- Có gì mới EF Core 10: https://learn.microsoft.com/en-us/ef/core/what-is-new/ef-core-10.0/whatsnew
- Mã nguồn EF Core: https://github.com/dotnet/efcore
