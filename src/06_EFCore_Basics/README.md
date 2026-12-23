# Mục 6: EF Core Nền Tảng — DbContext, Code-First & Migrations

> Roadmap: [roadmap.sh/aspnet-core](https://roadmap.sh/aspnet-core) → Object Relational Mapping — EF Core · Kế hoạch TECH: buổi #13–15
>
> Tra nhanh: [CHEATSHEET.md](CHEATSHEET.md)

---

## 1. Mục tiêu bài học (Why & What)

- **Vấn đề giải quyết**:
  - Hiểu sâu sắc bản chất kiến trúc của **Entity Framework Core (EF Core)** đóng vai trò là một Object-Relational Mapper (O/RM), giải quyết bài toán chênh lệch trở kháng (Object-Relational Impedance Mismatch) giữa mô hình hướng đối tượng C# và mô hình quan hệ SQL.
  - Làm chủ vòng đời của **`DbContext`** trong kiến trúc ASP.NET Core (Scoped Lifetime), cơ chế quản lý Database Connection ngầm định và nguyên tắc Thread-Safety.
  - Phân định rõ ràng ranh giới và cách sử dụng giữa **Data Annotations** (nhanh, trực quan) và **Fluent API** (mạnh mẽ, phân tách ranh giới Domain Entity thuần túy).
  - Vận hành thành thạo toàn bộ vòng đời của **Database Migrations** thông qua .NET CLI (`dotnet ef migrations add`, `script`, `database update`) để kiểm soát phiên bản cấu trúc lược đồ database trong môi trường CI/CD.

- **Vị trí trong lộ trình (aspnet-core.pdf)**:
  - Là trọng tâm cốt lõi của nhánh **"Databases & ORMs"**.
  - Đây là nền tảng bắt buộc để xây dựng tầng Data Access trong kiến trúc phân tầng (Clean Architecture / N-Tier), trước khi bước vào các kỹ thuật truy vấn nâng cao (ChangeTracker, AsNoTracking, Eager/Lazy/Explicit Loading).

---

## 2. Bản chất kỹ thuật & Cơ chế bên dưới (Under the Hood)

### A. Bản chất kiến trúc O/RM & Vai trò của `DbContext`

- **Object-Relational Mapping (O/RM)**:
  - EF Core đóng vai trò là cầu nối tự động chuyển dịch giữa các Class/Property C# và Bảng/Cột trong cơ sở dữ liệu.
  - Nó dịch các biểu thức LINQ (Expression Trees) thành các câu lệnh SQL cụ thể của từng Database Provider (SQL Server, PostgreSQL, SQLite).

- **Cơ chế hoạt động của `DbContext`**:
  - `DbContext` đại diện cho một phiên làm việc (Session) kết nối với cơ sở dữ liệu vật lý.
  - Đóng vai trò là sự kết hợp của hai mẫu thiết kế kinh điển:
    - **Unit of Work**: Gom cụm các thao tác thay đổi dữ liệu để thực thi trong một transaction duy nhất khi gọi `SaveChangesAsync`.
    - **Repository**: Thông qua các thuộc tính `DbSet<T>`.

- **Vòng đời Scoped & Nguyên tắc Thread-Safety**:
  - `DbContext` **KHÔNG an toàn theo luồng (Not Thread-Safe)**. Tuyệt đối không được chia sẻ một instance `DbContext` giữa nhiều thread chạy song song.
  - Trong ASP.NET Core, `DbContext` luôn được đăng ký với vòng đời **Scoped** (mỗi HTTP Request nhận một instance riêng biệt và được tự động giải phóng/Dispose kết nối khi request kết thúc).

### B. Cấu hình thực thể: Data Annotations vs. Fluent API

- **Data Annotations**:
  - Sử dụng các Attributes đặt trực tiếp lên Entity class và thuộc tính (`[Table]`, `[Key]`, `[Required]`, `[MaxLength]`, `[ForeignKey]`).
  - *Ưu điểm*: Đơn giản, dễ đọc, phù hợp với các ứng dụng nhỏ hoặc CRUD cơ bản.
  - *Nhược điểm*: Xâm lấn và làm ô nhiễm tầng Domain Models bởi các thư viện hạ tầng cơ sở dữ liệu; không hỗ trợ được các cấu hình nâng cao (Shadow Properties, Composite Keys, Sequence, TPH/TPT inheritance).

- **Fluent API (Ghi đè trong `OnModelCreating`)**:
  - Cấu hình tập trung thông qua `ModelBuilder` hoặc các class triển khai interface `IEntityTypeConfiguration<T>`.
  - *Ưu điểm*: Giữ Entity POCO (Plain Old CLR Object) hoàn toàn sạch sẽ; có quyền ưu tiên cao nhất (ghi đè lên cả quy ước Conventions mặc định và Data Annotations); hỗ trợ 100% các tính năng phức tạp của database schema.
  - *Thứ tự ưu tiên cấu hình*: **Fluent API > Data Annotations > Conventions mặc định**.

### C. Cơ chế vận hành của Database Migrations

Khi chạy lệnh tạo migration, EF Core thực hiện quy trình ngầm định sau:

1. So sánh `Model Snapshot` hiện tại (file `...ModelSnapshot.cs`) với cấu trúc các Entity C# vừa thay đổi trong code.
2. Tạo ra một file C# Migration mới kế thừa từ class `Migration`, bên trong chứa 2 phương thức:
   - `Up(MigrationBuilder)`: Chứa các lệnh tạo bảng, sửa cột, thêm constraint khi tiến hành cập nhật.
   - `Down(MigrationBuilder)`: Chứa các lệnh hoàn tác (rollback) chính xác những gì `Up` đã làm.
3. Khi thực thi `database update`, EF Core đọc bảng ngầm định mang tên **`__EFMigrationsHistory`** trong database để kiểm tra những migration nào chưa được áp dụng, sau đó chạy tuần tự các migration còn thiếu. Transaction tùy phiên bản: EF 8 và EF 10 bọc **mỗi migration một transaction** (migration lỗi giữa chừng thì các migration trước đó vẫn giữ); riêng EF 9 bọc **tất cả trong một transaction**. Từ EF 9, EF còn lấy khóa database để hai tiến trình không cùng migrate.

---

## 3. Code & Kịch Bản Thực Hành (Code & Verify)

### A. Thiết kế Entity POCO thuần túy

*File: `src/06_EFCore_Basics/Entities/User.cs`*

```csharp
namespace EFCoreBasics.Entities;

public class User
{
    public int Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }

    // Navigation Property: Quan hệ 1-N (1 User có nhiều Posts)
    public ICollection<Post> Posts { get; set; } = new List<Post>();
}
```

*File: `src/06_EFCore_Basics/Entities/Post.cs`*

```csharp
namespace EFCoreBasics.Entities;

public class Post
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public bool IsPublished { get; set; }

    // Foreign Key
    public int UserId { get; set; }

    // Navigation Property trỏ về User
    public User User { get; set; } = null!;
}
```

### B. Cấu hình Fluent API chuyên biệt (`IEntityTypeConfiguration`)

*File: `src/06_EFCore_Basics/Data/Configurations/PostConfiguration.cs`*

```csharp
using EFCoreBasics.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EFCoreBasics.Data.Configurations;

public class PostConfiguration : IEntityTypeConfiguration<Post>
{
    public void Configure(EntityTypeBuilder<Post> builder)
    {
        // 1. Chỉ định tên bảng
        builder.ToTable("Posts");

        // 2. Cấu hình Khóa chính
        builder.HasKey(p => p.Id);

        // 3. Ràng buộc các thuộc tính
        builder.Property(p => p.Title)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(p => p.Content)
            .IsRequired();

        // 4. Thiết lập Quan hệ 1-N (User - Posts)
        builder.HasOne(p => p.User)
            .WithMany(u => u.Posts)
            .HasForeignKey(p => p.UserId)
            .OnDelete(DeleteBehavior.Cascade); // Xóa User sẽ tự động xóa các Posts liên quan
    }
}
```

### C. Triển khai `DbContext` với `ModelBuilder`

*File: `src/06_EFCore_Basics/Data/AppDbContext.cs`*

```csharp
using System.Reflection;
using EFCoreBasics.Entities;
using Microsoft.EntityFrameworkCore;

namespace EFCoreBasics.Data;

public class AppDbContext : DbContext
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Post> Posts => Set<Post>();

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        // Sử dụng SQLite cục bộ phục vụ lab thực hành
        optionsBuilder.UseSqlite("Data Source=efcore_basics.db");
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Cấu hình bảng Users bằng Fluent API trực tiếp
        modelBuilder.Entity<User>(entity =>
        {
            entity.ToTable("Users");
            entity.HasKey(u => u.Id);

            entity.Property(u => u.Username)
                .IsRequired()
                .HasMaxLength(50);

            entity.Property(u => u.Email)
                .IsRequired()
                .HasMaxLength(150);

            // Đặt Unique Index lên Email
            entity.HasIndex(u => u.Email).IsUnique();

            entity.Property(u => u.CreatedAt)
                .HasDefaultValueSql("CURRENT_TIMESTAMP");
        });

        // Tự động quét và nạp toàn bộ các class cấu hình triển khai IEntityTypeConfiguration trong Assembly
        modelBuilder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());
    }
}
```

### D. Kịch bản kiểm chứng thực thi CRUD và Quan hệ

*File: `src/06_EFCore_Basics/Program.cs`*

```csharp
using EFCoreBasics.Data;
using EFCoreBasics.Entities;
using Microsoft.EntityFrameworkCore;

namespace EFCoreBasics;

public static class Program
{
    public static async Task Main()
    {
        Console.WriteLine("=============================================================");
        Console.WriteLine(" KIỂM CHỨNG EF CORE: DBCONTEXT, CODE-FIRST VÀ FLUENT API");
        Console.WriteLine("=============================================================");

        using var context = new AppDbContext();

        // Đảm bảo database được tạo theo Model Schema
        await context.Database.EnsureDeletedAsync();
        await context.Database.EnsureCreatedAsync();
        Console.WriteLine("1. Database SQLite đã được khởi tạo thành công theo Schema.");

        // 1. Thêm mới User kèm theo Posts trong cùng một Unit of Work
        var user = new User
        {
            Username = "developer_pro",
            Email = "dev@example.com",
            Posts = new List<Post>
            {
                new Post
                {
                    Title = "Tìm hiểu DbContext trong EF Core",
                    Content = "Bản chất Unit of Work...",
                    IsPublished = true
                },
                new Post
                {
                    Title = "Fluent API vs Data Annotations",
                    Content = "Tại sao nên dùng Fluent API...",
                    IsPublished = false
                }
            }
        };

        context.Users.Add(user);
        await context.SaveChangesAsync();

        Console.WriteLine($"2. Đã lưu User Id = {user.Id} kèm theo {user.Posts.Count} Posts vào DB.");

        // 2. Truy vấn dữ liệu có nạp quan hệ
        var savedUser = await context.Users
            .Include(u => u.Posts)
            .FirstOrDefaultAsync(u => u.Id == user.Id);

        if (savedUser != null)
        {
            Console.WriteLine($"\n[Truy vấn kiểm tra] User: {savedUser.Username} (Email: {savedUser.Email})");

            foreach (var post in savedUser.Posts)
            {
                Console.WriteLine($"  - Post ID: {post.Id} | Title: {post.Title} | Published: {post.IsPublished}");
            }
        }
    }
}
```

### E. Các lệnh kiểm chứng thực tế

Tại thư mục gốc của giải pháp `learning-notes`, có thể chạy các lệnh sau:

**1. Biên dịch và chạy thử kiểm chứng code:**

```cmd
dotnet run --project src\06_EFCore_Basics
```

**2. Thử nghiệm sinh Migration bằng .NET CLI (yêu cầu cài `dotnet-ef` global):**

```cmd
dotnet ef migrations add InitialCreate --project src\06_EFCore_Basics --startup-project src\06_EFCore_Basics
```

---

## 4. Bẫy thường gặp & Best Practices (Gotchas)

### A. Bẫy lạm dụng `Database.EnsureCreated()` trên môi trường Production

- **Vấn đề**:
  - `EnsureCreated()` chỉ kiểm tra xem database có tồn tại hay chưa. Nếu đã có database, nó sẽ bỏ qua hoàn toàn và **không bao giờ cập nhật các thay đổi mới của Schema**, đồng thời không tạo bảng `__EFMigrationsHistory`.

- **Best Practice**:
  - Chỉ dùng `EnsureCreated()` cho unit test hoặc lab nhỏ.
  - Trên môi trường thực tế, bắt buộc phải dùng luồng **Migrations** (`dotnet ef database update` hoặc sinh script SQL với `dotnet ef migrations script`).

### B. Bẫy rò rỉ hoặc chia sẻ `DbContext` giữa nhiều Thread (Multithreading Violation)

- **Vấn đề**:
  - Gọi đồng thời `Task.WhenAll` trên cùng một instance `DbContext` (ví dụ: chạy 2 câu truy vấn LINQ bất đồng bộ cùng lúc) sẽ gây ra lỗi:

```text
InvalidOperationException: A second operation was started on this context instance before a previous operation completed.
```

- **Best Practice**:
  - Mỗi tác vụ song song phải tự tạo hoặc yêu cầu một scope `DbContext` độc lập thông qua `IServiceScopeFactory` hoặc `IDbContextFactory<T>`.

### C. Cấu hình `OnModelCreating` phình to quá mức (God Context)

- **Vấn đề**:
  - Viết hàng trăm dòng cấu hình Fluent API dồn hết vào phương thức `OnModelCreating` trong file `DbContext` sẽ gây khó bảo trì và dễ xung đột code khi làm việc nhóm.

- **Best Practice**:
  - Luôn tách riêng từng thực thể ra một class cấu hình chuyên biệt triển khai `IEntityTypeConfiguration<T>` và gọi `modelBuilder.ApplyConfigurationsFromAssembly(...)`.

---

## 5. Câu hỏi tự vấn kiểm tra (Self-Check Q&A)

### A. Cấu hình Model & DbContext

**Câu hỏi 1: Khi nào ta nên sử dụng phương thức `ApplyConfigurationsFromAssembly` trong `OnModelCreating`?**

- **Trả lời**:
  - Khi dự án có nhiều bảng dữ liệu và ta đã chia nhỏ cấu hình của từng thực thể thành các class riêng biệt kế thừa `IEntityTypeConfiguration<T>`.
  - Phương thức này sử dụng Reflection quét toàn bộ Assembly để tự động đăng ký tất cả cấu hình mà không cần phải gọi thủ công từng dòng `modelBuilder.ApplyConfiguration(new UserConfiguration())`.

**Câu hỏi 2: Sự khác biệt giữa `DeleteBehavior.Cascade` và `DeleteBehavior.Restrict` trong Fluent API là gì?**

- **Trả lời**:
  - `Cascade` nghĩa là khi xóa bản ghi cha (User), EF Core và database sẽ tự động xóa tất cả các bản ghi con (Posts) đang trỏ về khóa ngoại của User đó.
  - Ngược lại, `Restrict` sẽ ngăn chặn thao tác xóa bản ghi cha nếu vẫn còn tồn tại ít nhất một bản ghi con đang tham chiếu tới nó, ném ra ngoại lệ vi phạm khóa ngoại.

### B. Database Migrations & Production

**Câu hỏi 3: Làm thế nào để triển khai Database Migrations an toàn trên môi trường Production mà không cần cấp quyền cho ứng dụng Web tự ý chỉnh sửa cấu trúc bảng tại runtime?**

- **Trả lời**:
  - Thay vì gọi `context.Database.Migrate()` khi ứng dụng khởi động, phương pháp an toàn chuẩn doanh nghiệp là dùng lệnh `dotnet ef migrations script -i -o update.sql` trong pipeline CI/CD để sinh ra file script SQL thuần túy (idempotent script).
  - File script này sau đó sẽ được DBA review và thực thi bằng công cụ quản trị cơ sở dữ liệu chuyên dụng.