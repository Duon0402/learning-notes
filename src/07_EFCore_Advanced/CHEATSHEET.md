# EF Core nâng cao — Sổ tay tra cứu (Mục 07)

> Ôn nhanh: lý thuyết ngắn, cú pháp, ví dụ, sơ đồ. Bài học chi tiết và thực hành: [README.md](README.md).
>
> Phiên bản: code mục này dùng **EF Core 8** + SQLite. Cú pháp giữ nguyên trên EF Core 10 (mục 09); tính năng mới hơn ghi rõ `(EF 9+)`, `(EF 10)`. Entity dùng trong ví dụ là `Blog` 1-N `Post` N-N `Tag` của mục này. SQL minh họa là SQL **SQLite** do EF sinh ra, đã rút gọn danh sách cột.

## Mục lục

- [1. Change Tracker và trạng thái entity](#1-change-tracker-và-trạng-thái-entity)
- [2. Tracking và no-tracking](#2-tracking-và-no-tracking)
- [3. Cập nhật entity không được track](#3-cập-nhật-entity-không-được-track)
- [4. Nạp dữ liệu liên quan](#4-nạp-dữ-liệu-liên-quan)
- [5. N+1 query](#5-n1-query)
- [6. Single query, split query và cartesian explosion](#6-single-query-split-query-và-cartesian-explosion)
- [7. Projection](#7-projection)
- [8. Raw SQL](#8-raw-sql)
- [9. ExecuteUpdate và ExecuteDelete](#9-executeupdate-và-executedelete)
- [10. Global query filter](#10-global-query-filter)
- [11. Concurrency token](#11-concurrency-token)
- [12. Transaction](#12-transaction)
- [13. Log SQL và interceptor](#13-log-sql-và-interceptor)
- [14. Compiled query và DbContext pooling](#14-compiled-query-và-dbcontext-pooling)
- [15. Checklist hiệu năng](#15-checklist-hiệu-năng)
- [16. Bẫy hay gặp](#16-bẫy-hay-gặp)
- [17. Câu hỏi phỏng vấn hay gặp](#17-câu-hỏi-phỏng-vấn-hay-gặp)

---

## 1. Change Tracker và trạng thái entity

### 1.1 Năm trạng thái

Mỗi entity mà `DbContext` biết có một `EntityState`. `SaveChanges` dựa vào trạng thái để sinh SQL.

| State | Nghĩa | `SaveChanges` sinh |
|---|---|---|
| `Detached` | Context không theo dõi | Không gì |
| `Added` | Mới, chưa có trong DB | `INSERT` |
| `Unchanged` | Giống DB | Không gì |
| `Modified` | Có property bị đổi | `UPDATE` chỉ các cột đổi |
| `Deleted` | Đánh dấu xóa | `DELETE` |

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

### 1.2 Snapshot change tracking

- Query tracking → EF lưu **bản chụp (snapshot)** giá trị gốc của entity.
- `DetectChanges()` so giá trị hiện tại với snapshot → đánh dấu `Modified` + property nào đổi.
- `DetectChanges` tự chạy trong `SaveChanges`, `Entry()`, `Entries()`, `Local`... → vì thế vừa gán `blog.Name = "..."` rồi gọi `Entry(blog).State` đã thấy `Modified`.

**Ví dụ** (code thật của mục)
```csharp
var blog = await context.Blogs.FirstAsync(b => b.Id == 1);
Console.WriteLine(context.Entry(blog).State);   // Unchanged

blog.Name = "Lập Trình .NET Thực Chiến";
Console.WriteLine(context.Entry(blog).State);   // Modified

var nt = await context.Blogs.AsNoTracking().FirstAsync(b => b.Id == 1);
Console.WriteLine(context.Entry(nt).State);     // Detached
```

```sql
-- SaveChanges chỉ UPDATE cột đã đổi
UPDATE "Blogs" SET "Name" = @p0 WHERE "Id" = @p1;
```

### 1.3 Entry API

```csharp
var entry = context.Entry(blog);
entry.State = EntityState.Modified;                         // đặt trạng thái thủ công
entry.Property(b => b.Name).IsModified = true;              // chỉ đánh dấu 1 cột
var original = entry.Property(b => b.Name).OriginalValue;   // giá trị gốc
var current = entry.Property(b => b.Name).CurrentValue;
await entry.ReloadAsync();                                  // đọc lại từ DB, bỏ thay đổi

foreach (var e in context.ChangeTracker.Entries<Post>())
{
    Console.WriteLine($"{e.Entity.Title}: {e.State}");
}

Console.WriteLine(context.ChangeTracker.DebugView.LongView); // xem toàn bộ đang track
context.ChangeTracker.Clear();                               // bỏ theo dõi tất cả
```

### 1.4 Identity resolution

Trong **một** context, một dòng (một PK) chỉ có **một** instance. Query lại dòng đã track → EF trả **instance cũ**, không ghi đè giá trị đang sửa dở.

```csharp
var a = await context.Blogs.FirstAsync(b => b.Id == 1);
a.Name = "Mới";                                    // chưa SaveChanges
var b = await context.Blogs.FirstAsync(x => x.Id == 1);
Console.WriteLine(ReferenceEquals(a, b));          // True
Console.WriteLine(b.Name);                         // "Mới" — giá trị DB bị bỏ qua
```

### 1.5 Find vs FirstOrDefault

| | `Find(id)` / `FindAsync(id)` | `FirstOrDefault(b => b.Id == id)` |
|---|---|---|
| Tìm theo | Chỉ PK | Mọi điều kiện |
| Xem Change Tracker trước | **Có** — đã track thì không query | Không — luôn query (nhưng vẫn trả instance đã track) |
| `Include` | Không | Có |
| Thấy entity `Added` chưa lưu | Có | Không |

---

## 2. Tracking và no-tracking

### 2.1 Ba chế độ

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

### 2.2 Đổi mặc định cho cả context

```csharp
// Mọi query mặc định no-tracking
optionsBuilder.UseSqlite(cs).UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking);

// Chỗ cần ghi thì bật lại
var blog = await db.Blogs.AsTracking().FirstAsync(b => b.Id == id);
```

### 2.3 Projection không bị track

`Select` ra DTO / kiểu ẩn danh → không có entity nào để track → **không cần** `AsNoTracking()`. (Nếu projection chứa nguyên entity, vd `Select(b => new { b, b.Posts.Count })`, entity đó **vẫn** bị track.)

---

## 3. Cập nhật entity không được track

Tình huống: entity đến từ client (DTO map ra) hoặc từ query `AsNoTracking`.

| Cách | Trạng thái sau | SQL | Ghi chú |
|---|---|---|---|
| Nạp rồi gán property | `Modified` cột đổi | `UPDATE` cột đổi | 2 lệnh SQL; biết được không tồn tại → 404 |
| `Update(entity)` | `Modified` **mọi cột** | `UPDATE` mọi cột | Ghi đè cả cột client không gửi; Id không có → `DbUpdateConcurrencyException` |
| `Attach(entity)` + `IsModified` | `Unchanged` → `Modified` cột chọn | `UPDATE` cột chọn | Cập nhật một phần, không cần nạp |
| `ExecuteUpdateAsync` | Không track | `UPDATE ... WHERE` | 1 lệnh chạy ngay (mục 9) |

```csharp
// Cập nhật đúng 1 cột mà không SELECT trước
var blog = new Blog { Id = 1, Name = "Tên mới" };
context.Attach(blog);                                   // Unchanged
context.Entry(blog).Property(b => b.Name).IsModified = true;  // Modified
await context.SaveChangesAsync();                       // UPDATE "Blogs" SET "Name" = @p0 WHERE "Id" = @p1
```

```csharp
// Lỗi kinh điển: đọc no-tracking, sửa, SaveChanges → không có gì xảy ra
var b = await context.Blogs.AsNoTracking().FirstAsync();
b.Name = "X";
await context.SaveChangesAsync();   // 0 dòng — b đang Detached
```

---

## 4. Nạp dữ liệu liên quan

Mặc định EF **không** nạp navigation. `blog.Posts` rỗng (`Count == 0`) nếu không nạp — trừ khi context đã track sẵn các post đó (**relationship fixup** tự nối vào).

| Chiến lược | Cách | Số query | Ưu | Nhược |
|---|---|---|---|---|
| **Eager** | `Include` / `ThenInclude` | 1 (hoặc N nếu split) | Biết trước SQL | Dễ nạp thừa, cartesian explosion |
| **Explicit** | `Entry(x).Collection(...).LoadAsync()` | +1 mỗi lần gọi | Nạp đúng lúc cần, lọc được | Dễ thành N+1 nếu gọi trong vòng lặp |
| **Lazy** | Proxy, truy cập navigation là query | +1 mỗi navigation | Viết ít code | N+1 ẩn, query ngoài ý muốn, không async |
| **Projection** | `Select(...)` | 1 | Chỉ lấy cột cần | Không ra entity để sửa |

### 4.1 Eager loading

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

### 4.2 Filtered include (EF 5+)

Lọc / sắp xếp / giới hạn collection ngay trong `Include`. Hỗ trợ `Where`, `OrderBy(Descending)`, `ThenBy`, `Skip`, `Take`.

```csharp
var blogs = await context.Blogs
    .Include(b => b.Posts
        .Where(p => p.Title.Contains("EF"))
        .OrderByDescending(p => p.Id)
        .Take(5))
    .ToListAsync();
```

> Với query **tracking**, post đã được track từ trước vẫn bị fixup vào `blog.Posts` dù không khớp filter → dùng no-tracking hoặc context mới khi cần kết quả chính xác.

### 4.3 Explicit loading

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

### 4.4 Lazy loading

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

Yêu cầu: package Proxies + `UseLazyLoadingProxies()` + navigation `virtual` + class `public`, không `sealed` + entity lấy từ context (không `new`). Chỉ chạy khi context còn sống.

> Web API thường **tắt** lazy loading: N+1 ẩn, query đồng bộ chặn thread, serializer JSON duyệt navigation là kích hoạt query (thậm chí vòng lặp).

---

## 5. N+1 query

1 query lấy danh sách cha + **N** query lấy con (mỗi cha một query). Số round-trip tăng theo dữ liệu.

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

Nhận biết: bật log SQL (mục 13), thấy **cùng một câu SQL lặp lại** chỉ khác tham số.

---

## 6. Single query, split query và cartesian explosion

### 6.1 Cartesian explosion

`Include` collection = `JOIN`; mỗi dòng con lặp lại toàn bộ cột của cha. Include **2 collection** trở lên → số dòng nhân nhau.

**Dữ liệu mẫu** (seed của mục):

| Blog | Post | Tags của post |
|---|---|---|
| Lập Trình .NET Chuyên Sâu | Làm chủ ChangeTracker | C#, EFCore |
| | Chiến lược Split Query | Performance |

**Kết quả single query** `Include(Posts).ThenInclude(Tags)` — Blog lặp lại ở mọi dòng:

| Blog.Id | Blog.Name | Post.Id | Post.Title | Tag.Name |
|---|---|---|---|---|
| 1 | Lập Trình .NET Chuyên Sâu | 1 | Làm chủ ChangeTracker | C# |
| 1 | Lập Trình .NET Chuyên Sâu | 1 | Làm chủ ChangeTracker | EFCore |
| 1 | Lập Trình .NET Chuyên Sâu | 2 | Chiến lược Split Query | Performance |

Hai collection **ngang hàng**: Blog có 50 `Posts` và 20 `Contributors` → `1 × 50 × 20 = 1000` dòng thay vì 70.

### 6.2 Split query

`AsSplitQuery()` tách thành nhiều câu SQL — mỗi collection một câu — rồi ghép object trong RAM.

```csharp
var blog = await context.Blogs
    .AsSplitQuery()
    .Include(b => b.Posts)
        .ThenInclude(p => p.Tags)
    .FirstOrDefaultAsync(b => b.Id == 1);
```

```sql
-- 1
SELECT "b"."Id", "b"."Name", "b"."Url" FROM "Blogs" AS "b" WHERE "b"."Id" = @id ORDER BY "b"."Id" LIMIT 1;
-- 2
SELECT "p"."Id", "p"."Title", "p"."BlogId", "b0"."Id" FROM (...blog...) AS "b0"
INNER JOIN "Posts" AS "p" ON "b0"."Id" = "p"."BlogId" ORDER BY "b0"."Id", "p"."Id";
-- 3
SELECT "s"."PostsId", "s"."TagsId", "s"."Name", ... FROM (...blog...) AS "b0"
INNER JOIN "Posts" AS "p" ON ... INNER JOIN (SELECT ... FROM "PostTag" ... JOIN "Tags" ...) AS "s" ON ...;
```

```mermaid
flowchart LR
    Q["Include Posts.ThenInclude Tags"] --> S{"Chế độ"}
    S -->|"Single (mặc định)"| A["1 SQL, LEFT JOIN, dòng nhân lên"]
    S -->|"AsSplitQuery"| B["SQL Blogs"]
    S -->|"AsSplitQuery"| C["SQL Posts"]
    S -->|"AsSplitQuery"| D["SQL Tags"]
    B --> R["Ghép object trong RAM"]
    C --> R
    D --> R
```

| | Single query | Split query |
|---|---|---|
| Round-trip | 1 | 1 + số collection |
| Dữ liệu trùng | Nhiều (nhân dòng) | Không |
| Nhất quán | Một snapshot | Có thể lệch nếu dữ liệu đổi giữa các câu (trừ khi bọc transaction snapshot/serializable) |
| `Skip/Take` | An toàn | Cần `OrderBy` duy nhất, nếu không kết quả có thể sai |
| Dùng khi | Include reference / 1 collection nhỏ | 2+ collection, collection lớn |

```csharp
// Mặc định split cho cả context, chỗ cần thì AsSingleQuery()
optionsBuilder.UseSqlite(cs, o => o.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery));
var one = await context.Blogs.Include(b => b.Posts).AsSingleQuery().ToListAsync();
```

> EF cảnh báo trong log khi một query Include nhiều collection mà chưa chọn chế độ (`MultipleCollectionIncludeWarning`).

---

## 7. Projection

`Select` chỉ lấy cột cần → ít dữ liệu, không tracking, không cartesian explosion, không N+1. Cách tốt nhất cho API đọc.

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

> `Include` đứng trước `Select` **bị bỏ qua** — projection tự quyết cột nào cần.
>
> Chỉ dùng hàm C# EF dịch được sang SQL trong `Select`/`Where`; gọi method tự viết ở cuối `Select` thì EF chạy phía client (được), ở `Where` thì lỗi `could not be translated`.

---

## 8. Raw SQL

| API | Trả về | Ghi chú |
|---|---|---|
| `DbSet.FromSql($"...")` (EF 7+) | Entity, ghép LINQ tiếp được | Interpolated → **tự thành tham số**, an toàn |
| `DbSet.FromSqlInterpolated($"...")` | như trên | Tên cũ (EF 3–6) |
| `DbSet.FromSqlRaw("... {0}", value)` | Entity | Placeholder `{0}` an toàn; **nối chuỗi thì không** |
| `Database.SqlQuery<T>($"...")` | Scalar (EF 7+), kiểu không map (EF 8+) | Cột scalar phải đặt alias `Value` nếu ghép LINQ tiếp |
| `Database.ExecuteSqlAsync($"...")` (EF 7+) | Số dòng | `INSERT/UPDATE/DELETE`, gọi stored procedure |
| `Database.ExecuteSqlRawAsync(...)` | Số dòng | Như trên, dạng raw |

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

```csharp
// NGUY HIỂM: nối chuỗi → SQL injection
context.Blogs.FromSqlRaw("SELECT * FROM Blogs WHERE Name = '" + input + "'");
// AN TOÀN
context.Blogs.FromSqlRaw("SELECT * FROM Blogs WHERE Name = {0}", input);
context.Blogs.FromSql($"SELECT * FROM Blogs WHERE Name = {input}");
```

> `FromSql` phải trả **đủ cột** của entity, tên cột khớp mapping. Tên bảng/cột không tham số hóa được — muốn động thì tự whitelist.

---

## 9. ExecuteUpdate và ExecuteDelete

`ExecuteUpdateAsync` / `ExecuteDeleteAsync` (EF 7+) dịch thẳng thành **một** `UPDATE`/`DELETE`, chạy **ngay**, bỏ qua Change Tracker và `SaveChanges`, trả số dòng ảnh hưởng.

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
// EF 10: lambda dạng khối, set có điều kiện
await context.Posts.ExecuteUpdateAsync(s =>
{
    s.SetProperty(p => p.Content, "");
    if (renameTitle) s.SetProperty(p => p.Title, "Draft");
});
```

| | Nạp + sửa + `SaveChanges` | `ExecuteUpdate/Delete` |
|---|---|---|
| Số lệnh | SELECT + UPDATE (mỗi dòng) | 1 lệnh cho mọi dòng |
| Change Tracker | Cập nhật | **Không biết** — entity đang track vẫn giữ giá trị cũ |
| Interceptor `SaveChanges`, audit | Chạy | **Không** chạy |
| Cascade delete | EF xử lý con đang track | Chỉ cascade ở DB (`ON DELETE CASCADE`) |
| Concurrency token | Kiểm tra | Không tự kiểm tra |
| Transaction chung với `SaveChanges` | Tự có | Phải `BeginTransaction` nếu cần |

---

## 10. Global query filter

Điều kiện `WHERE` tự thêm vào **mọi** query của entity — soft delete, multi-tenant.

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

- Filter áp dụng cả với `Include`. Mỗi entity chỉ **một** filter ở EF 8/9 (gọi lần 2 ghi đè lần 1) — gộp bằng `&&`. EF 10 thêm filter có tên: `HasQueryFilter("SoftDelete", p => !p.IsDeleted)` rồi `IgnoreQueryFilters(["SoftDelete"])` để tắt riêng từng cái.
- Soft delete thường đi kèm interceptor đổi `Deleted` → `Modified` + `IsDeleted = true` (mục 13.3).
- Cẩn thận: cha bị lọc nhưng con không (hoặc ngược lại) → navigation bắt buộc thành null, cảnh báo trong log.

---

## 11. Concurrency token

### 11.1 Optimistic concurrency

Không khóa dòng. Khi `UPDATE/DELETE`, EF thêm điều kiện `WHERE Token = @originalValue`. Không dòng nào khớp → người khác đã sửa → `DbUpdateConcurrencyException`.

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

### 11.2 Khai báo token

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

### 11.3 Xử lý xung đột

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
        if (dbValues is null) { /* dòng đã bị xóa */ continue; }

        // Client wins: lấy giá trị DB làm "gốc" rồi lưu lại giá trị của mình
        entry.OriginalValues.SetValues(dbValues);
        // Database wins: entry.CurrentValues.SetValues(dbValues); hoặc await entry.ReloadAsync();
    }
    await context.SaveChangesAsync();
}
```

Web API: thường trả **409 Conflict** (hoặc 412 khi dùng ETag) để client tải lại rồi thử lại.

| | Optimistic | Pessimistic |
|---|---|---|
| Cơ chế | Token, kiểm tra lúc ghi | Khóa dòng khi đọc (`SELECT ... FOR UPDATE`, `UPDLOCK`) |
| EF Core hỗ trợ sẵn | Có | Không — dùng raw SQL trong transaction |
| Hợp với | Xung đột hiếm, web | Xung đột thường xuyên, đoạn ngắn (đặt vé, trừ kho) |

---

## 12. Transaction

### 12.1 Mặc định

Mỗi `SaveChanges` tự chạy trong **một transaction** — hoặc lưu hết, hoặc không gì cả. Chỉ cần transaction thủ công khi gộp **nhiều** `SaveChanges` / `ExecuteUpdate` / raw SQL.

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

### 12.2 Savepoint, isolation level, retry

```csharp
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

| Isolation level | Chặn được | Ghi chú |
|---|---|---|
| Read Uncommitted | — | Đọc được dữ liệu chưa commit (dirty read) |
| Read Committed | Dirty read | Mặc định SQL Server, PostgreSQL |
| Repeatable Read | + Non-repeatable read | |
| Serializable | + Phantom read | Chặt nhất, dễ deadlock / lỗi serialization |
| Snapshot (SQL Server) | Như Serializable về đọc, dùng row versioning | Cần bật trên DB |

---

## 13. Log SQL và interceptor

### 13.1 Xem SQL EF sinh ra

```csharp
// Code thật của mục — ghi log lệnh SQL ra console
optionsBuilder
    .UseSqlite("Data Source=efcore_advanced.db")
    .LogTo(Console.WriteLine,
        new[] { DbLoggerCategory.Database.Command.Name },
        LogLevel.Information)
    .EnableSensitiveDataLogging()   // hiện giá trị tham số — CHỈ dùng ở dev
    .EnableDetailedErrors();        // lỗi đọc dữ liệu chi tiết hơn — chỉ dev
```

```csharp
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

### 13.2 Interceptor

Chặn và sửa hành vi EF ở các điểm: lưu thay đổi, gửi lệnh SQL, mở connection, transaction.

| Interceptor | Dùng cho |
|---|---|
| `SaveChangesInterceptor` | Audit (`CreatedAt`, `UpdatedBy`), soft delete, tăng version, outbox |
| `DbCommandInterceptor` | Log/đo câu SQL chậm, thêm query hint |
| `DbConnectionInterceptor` | Đặt access token, session setting khi mở connection |
| `DbTransactionInterceptor` | Theo dõi commit/rollback |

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

### 13.3 Soft delete bằng interceptor

```csharp
foreach (var entry in context.ChangeTracker.Entries<Post>().Where(e => e.State == EntityState.Deleted))
{
    entry.State = EntityState.Modified;
    entry.Entity.IsDeleted = true;
}
```

Kết hợp global query filter `!p.IsDeleted` (mục 10) → `Remove()` thành "ẩn" thay vì xóa thật.

---

## 14. Compiled query và DbContext pooling

### 14.1 Compiled query

EF cache bản dịch LINQ → SQL theo hình dạng query, nhưng mỗi lần vẫn phải tính khóa cache từ expression tree. Compiled query bỏ luôn bước đó — đáng dùng cho query **rất nóng**.

```csharp
public static class Queries
{
    public static readonly Func<AdvancedDbContext, int, Task<Post?>> PostById =
        EF.CompileAsyncQuery((AdvancedDbContext db, int id) =>
            db.Posts.FirstOrDefault(p => p.Id == id));
}

var post = await Queries.PostById(context, 1);
```

> Luôn dùng **tham số** thay vì nhúng hằng số thay đổi vào LINQ: biến C# trong `Where(p => p.Id == id)` thành `@id` → một bản SQL cache cho mọi giá trị.

### 14.2 DbContext pooling

```csharp
builder.Services.AddDbContextPool<AppDbContext>(o => o.UseSqlite(cs), poolSize: 1024);
```

Tái dùng instance context (reset state) thay vì tạo mới mỗi request. Context không được giữ state riêng theo request (field gán trong constructor từ service scoped).

---

## 15. Checklist hiệu năng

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
| Context ngắn hạn; job dài thì `ChangeTracker.Clear()` theo lô | Tránh phình bộ nhớ |
| Đo bằng log SQL + `ToQueryString` + BenchmarkDotNet, không đoán | Tối ưu đúng chỗ |

---

## 16. Bẫy hay gặp

- **N+1 do lazy loading** — duyệt 100 blog, đọc `blog.Posts` → 101 query → tắt lazy loading, dùng `Include` hoặc `Select` ([README 4.A](README.md#a-bẫy-n1-queries-khi-dùng-lazy-loading)).
- **Sửa entity đọc bằng `AsNoTracking` rồi `SaveChanges`** — không có gì được lưu (`Detached`) → query tracking, hoặc `Attach` + `IsModified`, hoặc `Update` ([README 4.B](README.md#b-bẫy-cập-nhật-dữ-liệu-thất-bại-khi-sử-dụng-asnotracking)).
- **Một DbContext sống lâu trong background service** — Change Tracker giữ hàng triệu entity → OOM → scope ngắn, `AsNoTracking`, `ChangeTracker.Clear()` theo lô ([README 4.C](README.md#c-bẫy-rò-rỉ-bộ-nhớ-memory-leak-do-changetracker-trong-background-service)).
- **Include nhiều collection trong single query** — cartesian explosion, payload phình → `AsSplitQuery()` hoặc projection.
- **Split query + `Skip/Take` không `OrderBy` duy nhất** — các câu SQL lấy tập khác nhau → luôn `OrderBy` theo khóa.
- **`Include` trước `Select`** — vô tác dụng, tưởng đã nạp → projection tự lấy cột qua navigation.
- **Query lại sau khi sửa (cùng context) tưởng lấy giá trị DB** — identity resolution trả instance đang sửa → `ReloadAsync()` hoặc context mới.
- **`ExecuteUpdate` rồi đọc entity đang track** — vẫn giá trị cũ, interceptor audit không chạy → reload hoặc chỉ dùng cho thao tác không cần tracking.
- **`FromSqlRaw` nối chuỗi** — SQL injection → `FromSql($"...")` hoặc placeholder `{0}`.
- **`Update(entity)` từ client** — ghi đè mọi cột, kể cả cột client không gửi → nạp rồi gán từng property, hoặc `Attach` + `IsModified`.
- **`[ConcurrencyCheck]` trên SQLite mà không tăng giá trị** — không bao giờ phát hiện xung đột → tăng `Version` trong interceptor / trước `SaveChanges`.
- **Quên `IgnoreQueryFilters()` ở màn admin** — không thấy bản ghi đã soft delete.
- **`EnableSensitiveDataLogging` ở production** — lộ dữ liệu người dùng trong log → chỉ bật ở Development.
- **Dùng hàm C# không dịch được trong `Where`** — `InvalidOperationException ... could not be translated` → viết lại bằng biểu thức EF hiểu, hoặc lọc sau `ToListAsync()` khi dữ liệu nhỏ.

---

## 17. Câu hỏi phỏng vấn hay gặp

**Câu 1: Change Tracker là gì? Entity có những trạng thái nào?**
- Change Tracker theo dõi các entity mà context biết. 5 trạng thái: `Detached`, `Added` (→ `INSERT`), `Unchanged`, `Modified` (→ `UPDATE` chỉ cột đổi), `Deleted` (→ `DELETE`).
- Query tracking → EF lưu snapshot giá trị gốc. `DetectChanges()` (tự chạy trong `SaveChanges`) so giá trị hiện tại với snapshot để biết cột nào đổi.
- Identity resolution: trong một context, một PK chỉ có một instance; query lại trả instance cũ, không lấy giá trị DB. → xem [mục 1](#1-change-tracker-và-trạng-thái-entity)

**Câu 2: `AsNoTracking()` là gì? Khi nào dùng?**
- Không lưu snapshot, không đưa vào Change Tracker → nhanh hơn, ít bộ nhớ hơn.
- Dùng cho API GET, báo cáo (đọc không sửa). Đọc để sửa thì dùng tracking (mặc định).
- `Select` ra DTO thì không có entity để track → không cần `AsNoTracking()`.
- Graph có cha lặp lại nhiều lần → `AsNoTrackingWithIdentityResolution()` để cùng PK là cùng object. → xem [mục 2](#2-tracking-và-no-tracking)

**Câu 3: Đọc entity bằng `AsNoTracking`, sửa property rồi `SaveChanges` nhưng DB không đổi. Vì sao?**
- Entity đang `Detached`, Change Tracker không biết nó → `SaveChanges` không sinh gì (0 dòng).
- Sửa: query tracking, hoặc `Attach` + đánh dấu `IsModified`, hoặc `Update`. → xem [mục 3](#3-cập-nhật-entity-không-được-track)

**Câu 4: Cập nhật entity từ DTO client gửi lên thế nào? `Update()` có vấn đề gì?**
- Nạp rồi gán property: 2 lệnh SQL, chỉ `UPDATE` cột đổi, biết được không tồn tại để trả 404.
- `Update(entity)`: đánh dấu mọi cột `Modified` → ghi đè cả cột client không gửi.
- `Attach` + `Property(...).IsModified = true`: cập nhật một phần, không cần nạp trước.
- `ExecuteUpdateAsync`: một lệnh `UPDATE ... WHERE`, không qua tracking. → xem [mục 3](#3-cập-nhật-entity-không-được-track)

**Câu 5: Eager, explicit, lazy loading khác nhau thế nào?**
- Mặc định EF không nạp navigation.
- Eager: `Include`/`ThenInclude`, nạp cùng query. Explicit: `Entry(x).Collection(...).LoadAsync()`, nạp khi cần. Lazy: proxy, truy cập navigation là query (cần package Proxies + `virtual`).
- Web API thường tắt lazy loading: N+1 ẩn, query đồng bộ chặn thread, serializer JSON duyệt navigation là kích hoạt query. → xem [mục 4](#4-nạp-dữ-liệu-liên-quan)

**Câu 6: N+1 query là gì? Phát hiện và sửa thế nào?**
- 1 query lấy danh sách cha + N query lấy con (mỗi cha một query). Nguyên nhân: query trong vòng lặp hoặc lazy loading.
- Phát hiện: bật log SQL, thấy cùng một câu SQL lặp lại chỉ khác tham số.
- Sửa: `Include` hoặc `Select` (vd `b.Posts.Count` trong projection → 1 query có subquery `COUNT`). → xem [mục 5](#5-n1-query)

**Câu 7: Cartesian explosion là gì? Split query giải quyết thế nào, đánh đổi gì?**
- `Include` collection là `JOIN`, mỗi dòng con lặp lại cột cha. Include 2+ collection ngang hàng → số dòng nhân nhau (50 posts × 20 contributors = 1000 dòng thay vì 70).
- `AsSplitQuery()`: mỗi collection một câu SQL, ghép object trong RAM → không trùng dữ liệu.
- Đánh đổi: nhiều round-trip hơn; có thể lệch dữ liệu nếu DB đổi giữa các câu; `Skip/Take` cần `OrderBy` duy nhất. → xem [mục 6](#6-single-query-split-query-và-cartesian-explosion)

**Câu 8: Vì sao projection (`Select` ra DTO) thường tốt hơn `Include` cho API đọc?**
- Chỉ lấy cột cần, không tracking, không cartesian explosion, không N+1; số tổng hợp (`Count`) chạy trong SQL.
- `Include` trước `Select` bị bỏ qua — projection tự quyết cột nào cần.
- Không ra entity nên không dùng để sửa. → xem [mục 7](#7-projection)

**Câu 9: Dùng raw SQL trong EF Core thế nào cho an toàn?**
- `FromSql($"... WHERE Name = {name}")`: giá trị interpolated tự thành tham số → an toàn, ghép LINQ tiếp được.
- `FromSqlRaw("... {0}", value)`: placeholder an toàn; nối chuỗi `"... '" + input + "'"` → SQL injection.
- `FromSql` phải trả đủ cột của entity. Tên bảng/cột không tham số hóa được → tự whitelist. → xem [mục 8](#8-raw-sql)

**Câu 10: `ExecuteUpdateAsync`/`ExecuteDeleteAsync` khác nạp + `SaveChanges` thế nào?**
- Dịch thẳng thành một `UPDATE`/`DELETE`, chạy ngay, trả số dòng → hợp thao tác hàng loạt.
- Bỏ qua Change Tracker: entity đang track vẫn giữ giá trị cũ; interceptor `SaveChanges` (audit) không chạy; không tự kiểm tra concurrency token; cascade chỉ ở DB.
- Cần chung transaction với `SaveChanges` → `BeginTransaction`. → xem [mục 9](#9-executeupdate-và-executedelete)

**Câu 11: Làm soft delete trong EF Core thế nào?**
- Cột `IsDeleted` + global query filter `HasQueryFilter(p => !p.IsDeleted)` → mọi query tự thêm `WHERE`.
- `SaveChangesInterceptor` đổi entry `Deleted` → `Modified` + `IsDeleted = true` → `Remove()` thành "ẩn".
- Màn admin cần thấy bản ghi đã xóa → `IgnoreQueryFilters()`. Cùng cơ chế dùng cho multi-tenant (`TenantId`). → xem [mục 10](#10-global-query-filter)

**Câu 12: Hai user cùng sửa một bản ghi. EF Core xử lý concurrency thế nào?**
- Optimistic: khai báo concurrency token (`[Timestamp]`/`rowversion` trên SQL Server, `xmin` trên PostgreSQL, `[ConcurrencyCheck]` với version app tự tăng).
- EF thêm `WHERE Token = @original` vào `UPDATE/DELETE`; 0 dòng khớp → `DbUpdateConcurrencyException`.
- Xử lý: client wins / database wins qua `GetDatabaseValuesAsync`, hoặc Web API trả 409 để client tải lại.
- Pessimistic (`FOR UPDATE`, `UPDLOCK`) EF không hỗ trợ sẵn → raw SQL trong transaction. → xem [mục 11](#11-concurrency-token)

**Câu 13: `SaveChanges` có transaction không? Khi nào cần transaction thủ công?**
- Mỗi `SaveChanges` tự chạy trong một transaction.
- Cần thủ công khi gộp nhiều `SaveChanges` / `ExecuteUpdate` / raw SQL: `BeginTransactionAsync` → `CommitAsync` (dispose không commit thì tự rollback). Chọn isolation level hoặc savepoint được.
- Bật `EnableRetryOnFailure` thì transaction tự mở phải bọc trong `CreateExecutionStrategy().ExecuteAsync(...)`. → xem [mục 12](#12-transaction)

**Câu 14: Làm sao xem SQL EF sinh ra? Interceptor dùng để làm gì?**
- `LogTo(...)` hoặc bật category `Microsoft.EntityFrameworkCore.Database.Command` trong appsettings; `ToQueryString()` để xem SQL không chạy. `EnableSensitiveDataLogging` chỉ bật ở dev.
- Interceptor chặn các điểm của EF: `SaveChangesInterceptor` (audit `CreatedAt`, soft delete, tăng version), `DbCommandInterceptor` (đo SQL chậm), `DbConnectionInterceptor`. → xem [mục 13](#13-log-sql-và-interceptor)

**Câu 15: API dùng EF Core chậm hoặc background service ngốn RAM dần. Bạn kiểm tra những gì?**
- Bật log SQL: N+1? cartesian explosion? lấy thừa cột? → projection, `AsSplitQuery`, `AsNoTracking`.
- `AnyAsync` thay `CountAsync() > 0`; phân trang có `OrderBy` ổn định, trang sâu dùng keyset; `AddRange` + 1 `SaveChanges` thay vì `SaveChanges` trong vòng lặp; index cho cột hay lọc/FK.
- Background service giữ một context sống lâu → Change Tracker giữ hàng triệu entity → OOM. Sửa: scope ngắn, `AsNoTracking`, `ChangeTracker.Clear()` theo lô.
- Đo bằng log SQL, `ToQueryString`, BenchmarkDotNet, không đoán. → xem [mục 15](#15-checklist-hiệu-năng)
