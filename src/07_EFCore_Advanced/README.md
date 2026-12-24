# Mục 7: EF Core Nâng Cao — ChangeTracker, AsNoTracking & Loading Strategies

> Roadmap: [roadmap.sh/aspnet-core](https://roadmap.sh/aspnet-core) → Object Relational Mapping — EF Core · Kế hoạch TECH: buổi #16–18
>
> Tra nhanh: [CHEATSHEET.md](CHEATSHEET.md)

---

## 1. Mục tiêu bài học (Why & What)

- **Vấn đề giải quyết**:
  - Hiểu sâu sắc cơ chế theo dõi trạng thái thực thể của **ChangeTracker** (`EntityState`: `Unchanged`, `Added`, `Modified`, `Deleted`, `Detached`), cơ chế chụp ảnh bộ nhớ (Snapshot Change Tracking), và giải thuật nhận diện khóa (Identity Resolution).
  - Làm chủ kỹ thuật tối ưu hóa bộ nhớ và tốc độ truy vấn với **`AsNoTracking()`** và **`AsNoTrackingWithIdentityResolution()`** cho các API đọc dữ liệu (Read-Only / GET Endpoints).
  - Phân định rõ ràng bản chất, ưu nhược điểm và ranh giới sử dụng của 3 chiến lược nạp dữ liệu liên quan: **Eager Loading** (`Include`, `ThenInclude`), **Explicit Loading** (`Entry().Reference().Load()`), và **Lazy Loading** (IL Proxies).
  - Khắc phục triệt để hai thảm họa hiệu năng kinh điển trong ORM: **Vấn đề N+1 Queries** và **Bùng nổ tích Descartes (Cartesian Explosion)** bằng kỹ thuật **Split Queries** (`AsSplitQuery`).

- **Vị trí trong lộ trình (aspnet-core.pdf)**:
  - Nằm ở cấp độ chuyên sâu của nhánh **"Databases & ORMs"**.
  - Là kiến thức bắt buộc để tối ưu hóa hiệu năng ứng dụng Web API phục vụ tải cao, ngăn ngừa hiện tượng cạn kiệt bộ nhớ RAM (Memory Leak) và nghẽn I/O Database.

---

## 2. Bản chất kỹ thuật & Cơ chế bên dưới (Under the Hood)

### A. Cơ chế Snapshot Change Tracking & Vòng đời EntityState

- Khi một thực thể được truy vấn từ Database (ở chế độ Tracking mặc định):
  1. EF Core tạo đối tượng trong bộ nhớ heap và lưu một bản sao ảnh chụp ban đầu (**Snapshot**) vào cấu trúc dữ liệu nội bộ của `ChangeTracker`.
  2. Thực thể được gán trạng thái `EntityState.Unchanged`.

- Khi bạn thay đổi giá trị một thuộc tính và gọi `SaveChangesAsync()`:
  1. EF Core kích hoạt phương thức **`DetectChanges()`**, tiến hành duyệt qua toàn bộ các đối tượng đang được theo dõi và so sánh giá trị hiện tại với bản Snapshot ban đầu.
  2. Nếu phát hiện sai lệch, trạng thái chuyển thành `EntityState.Modified`.
  3. Dựa trên trạng thái, EF Core sinh ra câu lệnh SQL tương ứng (`INSERT` cho `Added`, `UPDATE` chỉ cho các cột bị sửa đổi, `DELETE` cho `Deleted`) và thực thi trong một Database Transaction duy nhất.

- **Identity Resolution**:
  - Trong cùng một scope `DbContext`, nếu nhiều câu truy vấn cùng đọc một dòng dữ liệu có cùng Primary Key, ChangeTracker sẽ luôn trả về duy nhất **cùng một tham chiếu đối tượng trong bộ nhớ** (tránh nhân bản đối tượng không cần thiết).

### B. Tối ưu hóa hiệu năng với `AsNoTracking()`

- Mặc định, mọi câu truy vấn LINQ đều được gắn kèm ChangeTracker. Điều này đòi hỏi chi phí:
  - Cấp phát thêm bộ nhớ heap để lưu Snapshot.
  - Tốn CPU cycles để chạy thuật toán so sánh `DetectChanges()`.
  - Giữ tham chiếu đối tượng trong bộ nhớ, làm chậm quá trình thu gom rác của Garbage Collector (GC).

- Khi sử dụng **`AsNoTracking()`**:
  - EF Core hoàn toàn bỏ qua bước tạo Snapshot và không đưa thực thể vào danh bạ của ChangeTracker (trạng thái thực thể là `Detached`).
  - Dữ liệu đọc xong được chuyển giao trực tiếp cho ứng dụng. Bộ nhớ được giải phóng ngay khi ra khỏi scope.
  - Đọc nhanh hơn và ít cấp phát bộ nhớ hơn (bớt snapshot, bớt áp lực GC). Mức chênh tùy truy vấn và số dòng — muốn biết con số thì đo bằng BenchmarkDotNet, tài liệu chính thức không đưa tỷ lệ cố định.

- **`AsNoTrackingWithIdentityResolution()`**:
  - Vẫn không theo dõi thay đổi (No-Tracking), nhưng vẫn duy trì bảng băm tạm thời để đảm bảo nếu một bản ghi xuất hiện nhiều lần trong câu truy vấn (ví dụ quan hệ 1-N lặp lại bản ghi cha) thì chỉ có một instance duy nhất của thực thể đó được khởi tạo.

### C. 3 Chiến lược nạp dữ liệu liên quan (Loading Related Data)

**1. Eager Loading (`Include` / `ThenInclude`)**

- Nạp dữ liệu của thực thể chính và các bảng liên quan ngay trong một truy vấn duy nhất thông qua mệnh đề `LEFT JOIN` trong SQL.
- *Ưu điểm*: Dự đoán được thời điểm và số lượng câu lệnh SQL thực thi, không sợ rò rỉ kết nối.
- *Nguy cơ*: JOIN một collection làm **lặp dữ liệu** của bảng cha trên mỗi dòng con (data duplication); `Include` từ **hai collection ngang hàng** trở lên thì thành **Cartesian Explosion** (số dòng = tích các collection).

**2. Explicit Loading**

- Thực thể chính được truy vấn trước. Sau đó, tùy theo logic nghiệp vụ, ta chủ động gọi `context.Entry(user).Collection(u => u.Posts).LoadAsync()` hoặc `.Reference(p => p.Author).LoadAsync()` để nạp thêm dữ liệu theo yêu cầu.
- *Ưu điểm*: Kiểm soát hoàn toàn thời điểm phát sinh câu lệnh SQL, tránh nạp dư thừa dữ liệu.

**3. Lazy Loading**

- Sử dụng thư viện dynamic proxies (`Microsoft.EntityFrameworkCore.Proxies`) hoặc `ILazyLoader`. Dữ liệu quan hệ chỉ được nạp từ database khi thuộc tính navigation được truy cập lần đầu tiên trong code (yêu cầu thuộc tính phải có từ khóa `virtual`).
- *Nguy cơ*: Dễ rơi vào bẫy **N+1 Queries** khi duyệt vòng lặp `foreach`.

### D. Bùng nổ tích Descartes (Cartesian Explosion) & Giải pháp Split Queries

- **Nguyên nhân**:
  - **Lặp dữ liệu (data duplication)** — một chuỗi `Include(b => b.Posts).ThenInclude(p => p.Comments)`: Blog có 100 Posts, mỗi Post 10 Comments → `1 * 100 * 10 = 1,000` dòng; cột của Blog lặp 1.000 lần, cột của Post lặp 10 lần. Số dòng bằng số Comment, chỉ là mỗi dòng mang thừa dữ liệu cha.
  - **Cartesian Explosion** — `Include` **hai collection ngang hàng** của cùng một cha, ví dụ `Include(b => b.Posts).Include(b => b.Contributors)`: 100 Posts × 50 Contributors → `5,000` dòng dù chỉ có 150 bản ghi con, vì JOIN ghép mọi Post với mọi Contributor.

- **Giải pháp Split Queries (`AsSplitQuery()`)**:
  - EF Core sẽ tự động tách câu truy vấn LINQ phức tạp thành **nhiều câu lệnh SQL độc lập**:
    - Query 1: `SELECT b.* FROM Blogs b WHERE b.Id = @id ORDER BY b.Id`
    - Query 2: `SELECT p.* FROM Blogs b JOIN Posts p ON p.BlogId = b.Id WHERE b.Id = @id ORDER BY b.Id, p.Id`
    - Query 3: `SELECT c.* FROM Blogs b JOIN Posts p ON ... JOIN Comments c ON c.PostId = p.Id WHERE b.Id = @id ORDER BY b.Id, p.Id`
    - Mỗi câu sau **JOIN lại từ gốc** với cùng điều kiện lọc (không dùng `IN (...)` danh sách id).
  - EF Core tự ráp nối các đối tượng lại với nhau trên RAM thông qua Identity Resolution.
  - *Kết quả*: Hết dữ liệu trùng lặp, giảm băng thông. *Đổi lại*: nhiều round-trip hơn, và các câu chạy riêng nên không cùng một ảnh chụp dữ liệu nếu không bọc transaction.

---

## 3. Code & Kịch Bản Thực Hành (Code & Verify)

### A. Thiết kế mô hình dữ liệu thực thể

*File: `src/07_EFCore_Advanced/Entities/Blog.cs`*

```csharp
namespace EFCoreAdvanced.Entities;

public class Blog
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;

    public ICollection<Post> Posts { get; set; } = new List<Post>();
}
```

*File: `src/07_EFCore_Advanced/Entities/Post.cs`*

```csharp
namespace EFCoreAdvanced.Entities;

public class Post
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;

    public int BlogId { get; set; }
    public Blog Blog { get; set; } = null!;

    public ICollection<Tag> Tags { get; set; } = new List<Tag>();
}
```

*File: `src/07_EFCore_Advanced/Entities/Tag.cs`*

```csharp
namespace EFCoreAdvanced.Entities;

public class Tag
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;

    public ICollection<Post> Posts { get; set; } = new List<Post>();
}
```

### B. Cấu hình DbContext ghi log câu lệnh SQL

*File: `src/07_EFCore_Advanced/Data/AdvancedDbContext.cs`*

```csharp
using EFCoreAdvanced.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EFCoreAdvanced.Data;

public class AdvancedDbContext : DbContext
{
    public DbSet<Blog> Blogs => Set<Blog>();
    public DbSet<Post> Posts => Set<Post>();
    public DbSet<Tag> Tags => Set<Tag>();

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        optionsBuilder
            .UseSqlite("Data Source=efcore_advanced.db")
            // Ghi log câu lệnh SQL sinh ra ra màn hình Console để quan sát
            .LogTo(
                Console.WriteLine,
                new[] { DbLoggerCategory.Database.Command.Name },
                LogLevel.Information)
            .EnableSensitiveDataLogging();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Thiết lập quan hệ N-N giữa Post và Tag (EF Core tự sinh bảng trung gian PostTag)
        modelBuilder.Entity<Post>()
            .HasMany(p => p.Tags)
            .WithMany(t => t.Posts);
    }
}
```

### C. Kịch bản thực nghiệm ChangeTracker, AsNoTracking & Split Query

*File: `src/07_EFCore_Advanced/Program.cs`*

```csharp
using EFCoreAdvanced.Data;
using EFCoreAdvanced.Entities;
using Microsoft.EntityFrameworkCore;

namespace EFCoreAdvanced;

public static class Program
{
    public static async Task Main()
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;

        using var context = new AdvancedDbContext();

        await context.Database.EnsureDeletedAsync();
        await context.Database.EnsureCreatedAsync();

        // 1. Tạo dữ liệu mẫu
        var blog = new Blog
        {
            Name = "Lập Trình .NET Chuyên Sâu",
            Url = "https://example.com",
            Posts = new List<Post>
            {
                new Post
                {
                    Title = "Làm chủ ChangeTracker",
                    Content = "Bản chất Snapshot...",
                    Tags = new List<Tag>
                    {
                        new Tag { Name = "C#" },
                        new Tag { Name = "EFCore" }
                    }
                },
                new Post
                {
                    Title = "Chiến lược Split Query",
                    Content = "Giải quyết Cartesian Explosion...",
                    Tags = new List<Tag>
                    {
                        new Tag { Name = "Performance" }
                    }
                }
            }
        };

        context.Blogs.Add(blog);
        await context.SaveChangesAsync();

        Console.WriteLine("\n=== [HOÀN TẤT KHỞI TẠO DỮ LIỆU] ===\n");

        // 2. Thí nghiệm ChangeTracker: Quan sát biến đổi EntityState
        Console.WriteLine("=== [THÍ NGHIỆM 1: CHANGETRACKER VÀ ENTITYSTATE] ===");

        var trackingBlog = await context.Blogs.FirstAsync(b => b.Id == blog.Id);
        Console.WriteLine($"Trạng thái ban đầu: {context.Entry(trackingBlog).State}"); // Unchanged

        trackingBlog.Name = "Lập Trình .NET Thực Chiến (Đã đổi tên)";
        Console.WriteLine($"Trạng thái sau khi sửa thuộc tính: {context.Entry(trackingBlog).State}"); // Modified

        // 3. Thí nghiệm AsNoTracking
        Console.WriteLine("\n=== [THÍ NGHIỆM 2: TRUY VẤN ASNOTRACKING] ===");

        var noTrackingBlog = await context.Blogs
            .AsNoTracking()
            .FirstAsync(b => b.Id == blog.Id);

        Console.WriteLine($"Trạng thái với AsNoTracking: {context.Entry(noTrackingBlog).State}"); // Detached

        // 4. Thí nghiệm Eager Loading vs Split Queries
        Console.WriteLine("\n=== [THÍ NGHIỆM 3: SINGLE QUERY (MẶC ĐỊNH)] ===");

        var singleQuery = await context.Blogs
            .Include(b => b.Posts)
                .ThenInclude(p => p.Tags)
            .FirstOrDefaultAsync(b => b.Id == blog.Id);

        Console.WriteLine("\n=== [THÍ NGHIỆM 4: SPLIT QUERY (TÁCH CÂU LỆNH SQL)] ===");

        var splitQuery = await context.Blogs
            .AsSplitQuery()
            .Include(b => b.Posts)
                .ThenInclude(p => p.Tags)
            .FirstOrDefaultAsync(b => b.Id == blog.Id);

        // 5. Thí nghiệm Explicit Loading
        Console.WriteLine("\n=== [THÍ NGHIỆM 5: EXPLICIT LOADING] ===");

        var explicitBlog = await context.Blogs.FirstAsync(b => b.Id == blog.Id);

        // Chưa nạp Posts
        Console.WriteLine($"Số bài viết trước khi nạp Explicit: {explicitBlog.Posts.Count}"); // 0

        // Chủ động nạp collection Posts
        await context.Entry(explicitBlog)
            .Collection(b => b.Posts)
            .LoadAsync();

        Console.WriteLine($"Số bài viết sau khi nạp Explicit: {explicitBlog.Posts.Count}"); // 2
    }
}
```

### D. Quy trình thực nghiệm bằng CMD

Sau khi lưu file `README.md` và mã nguồn, mở **CMD** tại thư mục gốc `learning-notes` và chạy:

```cmd
dotnet run --project src\07_EFCore_Advanced
```

---

## 4. Bẫy thường gặp & Best Practices (Gotchas)

### A. Bẫy N+1 Queries khi dùng Lazy Loading

- **Vấn đề**:
  - Khi bật Lazy Loading, việc duyệt qua 100 Blog và truy cập thuộc tính `blog.Posts` sẽ kích hoạt 101 câu lệnh SQL riêng biệt (1 câu lấy danh sách Blog + 100 câu lấy Posts cho từng Blog).
  - Điều này làm tắc nghẽn kết nối và gây sập Database Server dưới tải cao.

- **Best Practice**:
  - Tắt Lazy Loading mặc định trong các ứng dụng Web API.
  - Ưu tiên sử dụng Eager Loading (`Include`) hoặc LINQ Projection (`Select(b => new { b.Name, PostCount = b.Posts.Count })`).

### B. Bẫy cập nhật dữ liệu thất bại khi sử dụng AsNoTracking

- **Vấn đề**:
  - Một lỗi phổ biến của người mới bắt đầu: Đọc dữ liệu ra bằng `AsNoTracking()`, sau đó thay đổi giá trị thuộc tính rồi gọi `await context.SaveChangesAsync()`.
  - Dữ liệu sẽ không được cập nhật xuống database vì thực thể đang ở trạng thái `Detached`.

- **Best Practice**:
  - Nếu muốn cập nhật thực thể sau khi dùng No-Tracking, bạn phải chủ động gắn lại thực thể vào Context thông qua `context.Update(entity)` hoặc `context.Attach(entity)` kèm thiết lập `IsModified = true`.

### C. Bẫy rò rỉ bộ nhớ (Memory Leak) do ChangeTracker trong Background Service

- **Vấn đề**:
  - Khi chạy một `IHostedService` hoặc Worker chạy ngầm kéo dài cả ngày, nếu sử dụng một instance `DbContext` duy nhất để xử lý hàng triệu bản ghi, ChangeTracker sẽ tích lũy và giữ tham chiếu của hàng triệu đối tượng đó trong RAM, dẫn tới lỗi Out Of Memory (OOM).

- **Best Practice**:
  - Trong Background Service, luôn tạo scope ngắn hạn (`using var scope = serviceScopeFactory.CreateScope()`), dùng `AsNoTracking()` khi đọc, hoặc chủ động giải phóng theo dõi bằng `context.ChangeTracker.Clear()`.

---

## 5. Câu hỏi tự vấn kiểm tra (Self-Check Q&A)

### A. ChangeTracker & AsNoTracking

**Câu hỏi 1: Tại sao `AsNoTracking()` lại giúp tăng tốc độ truy vấn và giảm áp lực lên Garbage Collection (GC)?**

- **Trả lời**:
  - Khi dùng `AsNoTracking()`, EF Core bỏ qua hoàn toàn việc tạo đối tượng bản sao (Snapshot) trong bộ nhớ và không đăng ký thực thể vào danh sách theo dõi của ChangeTracker.
  - Điều này giúp tiết kiệm CPU cycles (không phải chạy thuật toán `DetectChanges`), giảm thiểu đáng kể số lượng đối tượng lưu trữ trên Heap, từ đó giúp Garbage Collector thu gom bộ nhớ nhanh hơn mà không bị giữ lại bởi tham chiếu vòng đời của `DbContext`.

**Câu hỏi 2: Sự khác biệt giữa `AsNoTracking()` và `AsNoTrackingWithIdentityResolution()` là gì?**

- **Trả lời**:
  - `AsNoTracking()` thông thường sẽ khởi tạo một instance C# mới mỗi khi một dòng dữ liệu được đọc lên từ database (ngay cả khi các dòng đó có cùng Primary Key).
  - Ngược lại, `AsNoTrackingWithIdentityResolution()` vẫn không theo dõi thay đổi để ghi (No-Tracking), nhưng sử dụng một bảng băm tạm thời trong quá trình thực thi câu query để đảm bảo rằng tất cả các bản ghi có cùng Primary Key sẽ chỉ trỏ về đúng duy nhất một tham chiếu đối tượng trong bộ nhớ.

### B. Loading Strategies & Split Queries

**Câu hỏi 3: Khi nào ta NÊN và KHÔNG NÊN sử dụng kỹ thuật Split Queries (`AsSplitQuery()`)?**

- **Trả lời**:

  - **NÊN DÙNG**:
    - Khi câu truy vấn thực hiện Include từ hai collection độc lập trở lên ở mức độ dữ liệu lớn, nhằm triệt tiêu hiện tượng nhân chéo tích Descartes (Cartesian Explosion).

  - **KHÔNG NÊN DÙNG**:
    - Khi tính nhất quán dữ liệu (Data Consistency) ở mức tuyệt đối là bắt buộc, vì việc chạy nhiều câu lệnh SQL riêng biệt có thể gặp rủi ro dữ liệu bị thay đổi giữa thời điểm thực thi query thứ nhất và query thứ hai nếu không được bọc trong một Snapshot/Serializable Transaction.