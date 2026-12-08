# EF Core nền tảng — Sổ tay tra cứu (Mục 06)

> Ôn nhanh: lý thuyết ngắn, cú pháp, ví dụ, sơ đồ. Bài học chi tiết và thực hành: [README.md](README.md).
>
> Phiên bản: code mục này dùng **EF Core 8** + SQLite (`Microsoft.EntityFrameworkCore.Sqlite` 8.0.33). Cú pháp giữ nguyên trên EF Core 10 (mục 09); tính năng mới hơn được ghi rõ `(EF 9+)`. SQL minh họa là SQL **SQLite** do EF sinh ra, có ghi chú khác biệt SQL Server / PostgreSQL khi cần.

## Mục lục

- [1. ORM và EF Core](#1-orm-và-ef-core)
- [2. Cài đặt: package và dotnet-ef](#2-cài-đặt-package-và-dotnet-ef)
- [3. DbContext và DbSet](#3-dbcontext-và-dbset)
- [4. Conventions — quy ước mặc định](#4-conventions--quy-ước-mặc-định)
- [5. Data Annotations và Fluent API](#5-data-annotations-và-fluent-api)
- [6. Khóa, index, giá trị sinh tự động](#6-khóa-index-giá-trị-sinh-tự-động)
- [7. Quan hệ 1-N, 1-1, N-N](#7-quan-hệ-1-n-1-1-n-n)
- [8. Delete behavior](#8-delete-behavior)
- [9. Owned type, value conversion, kế thừa](#9-owned-type-value-conversion-kế-thừa)
- [10. Migrations](#10-migrations)
- [11. Seeding dữ liệu](#11-seeding-dữ-liệu)
- [12. EnsureCreated và Migrate](#12-ensurecreated-và-migrate)
- [13. CRUD cơ bản](#13-crud-cơ-bản)
- [14. Bẫy hay gặp](#14-bẫy-hay-gặp)
- [15. Câu hỏi phỏng vấn hay gặp](#15-câu-hỏi-phỏng-vấn-hay-gặp)

---

## 1. ORM và EF Core

### 1.1 ORM là gì

**ORM (Object-Relational Mapper)** tự ánh xạ class/property C# ↔ bảng/cột. Bạn viết LINQ, ORM dịch thành SQL, đọc kết quả thành object và theo dõi thay đổi để sinh `INSERT/UPDATE/DELETE`. Giải quyết *impedance mismatch*: object có tham chiếu, collection, kế thừa; database chỉ có bảng, cột, khóa.

```mermaid
flowchart LR
    A["Code C#: LINQ"] --> B["DbContext"]
    B --> C["Provider: Sqlite / SqlServer / Npgsql"]
    C -->|"SQL + parameters"| D[("Database")]
    D -->|"rows"| C
    C -->|"materialize"| E["Entity objects"]
    E --> F["Change Tracker"]
```

### 1.2 EF Core vs Dapper vs ADO.NET

| | ADO.NET | Dapper (micro-ORM) | EF Core (full ORM) |
|---|---|---|---|
| Viết SQL | Tự viết, tự đọc `DataReader` | Tự viết, Dapper map object | LINQ → EF sinh SQL |
| Change tracking | Không | Không | Có (`SaveChanges`) |
| Migration, quan hệ | Không | Không | Có |
| Overhead | Thấp nhất | Gần ADO.NET | Cao hơn (dựng query, tracking) |
| Hợp với | Code hạ tầng | Query đọc nặng, báo cáo | CRUD, nghiệp vụ nhiều bảng |

Chi tiết Dapper: [mục 09](../09_Orm_WebApi/CHEATSHEET.md).

### 1.3 Code-First vs Database-First

| | Code-First | Database-First |
|---|---|---|
| Nguồn sự thật | Class entity + cấu hình | Schema database có sẵn |
| Tạo schema | `dotnet ef migrations add` + `database update` | DBA/script tạo trước |
| Sinh code | — | `dotnet ef dbcontext scaffold` (mục 10.8) |
| Dùng khi | Dự án mới, team dev tự quản schema | Database legacy, DBA quản schema |

### 1.4 Thuật ngữ

| Thuật ngữ | Nghĩa |
|---|---|
| **Entity** | Class map thành bảng, có khóa (vd `User`, `Post`) |
| **Navigation property** | Property trỏ tới entity khác: reference (`Post.User`) hoặc collection (`User.Posts`) |
| **Principal / Dependent** | Bên được tham chiếu (có PK, vd `User`) / bên giữ FK (vd `Post`) |
| **Model** | Siêu dữ liệu EF dựng từ entity + conventions + cấu hình, cache theo loại `DbContext` |
| **Provider** | Package dịch sang SQL của từng database (`UseSqlite`, `UseSqlServer`, `UseNpgsql`) |

---

## 2. Cài đặt: package và dotnet-ef

### 2.1 Package

| Package | Dùng để |
|---|---|
| `Microsoft.EntityFrameworkCore` | Lõi: `DbContext`, LINQ, `HasKey`, `HasOne`... |
| `Microsoft.EntityFrameworkCore.Relational` | API quan hệ: `ToTable`, `HasColumnName`, `HasDefaultValueSql` (provider tự kéo theo) |
| `Microsoft.EntityFrameworkCore.Sqlite` | Provider SQLite (`UseSqlite`) |
| `Microsoft.EntityFrameworkCore.SqlServer` | Provider SQL Server (`UseSqlServer`) |
| `Npgsql.EntityFrameworkCore.PostgreSQL` | Provider PostgreSQL (`UseNpgsql`) — của bên thứ ba Npgsql |
| `Microsoft.EntityFrameworkCore.Design` | Cài ở **startup project** để `dotnet ef` chạy được |
| `Microsoft.EntityFrameworkCore.Tools` | Lệnh PowerShell trong Visual Studio (`Add-Migration`, `Update-Database`) |

**Cú pháp**
```powershell
dotnet add package Microsoft.EntityFrameworkCore.Sqlite --version 8.0.33
dotnet add package Microsoft.EntityFrameworkCore.Design --version 8.0.33
```

> Các package EF trong một project phải **cùng phiên bản** (8.0.x đi với 8.0.x).

### 2.2 Công cụ `dotnet-ef`

```powershell
dotnet tool install --global dotnet-ef      # cài global
dotnet tool update --global dotnet-ef       # nâng cấp
dotnet ef --version

# Hoặc tool cục bộ theo repo (ghi vào .config/dotnet-tools.json)
dotnet new tool-manifest
dotnet tool install dotnet-ef
```

| Lệnh CLI | Lệnh Package Manager Console (VS) |
|---|---|
| `dotnet ef migrations add Init` | `Add-Migration Init` |
| `dotnet ef database update` | `Update-Database` |
| `dotnet ef migrations remove` | `Remove-Migration` |
| `dotnet ef migrations script` | `Script-Migration` |

---

## 3. DbContext và DbSet

### 3.1 DbContext

`DbContext` = một phiên làm việc với database: giữ connection, **Change Tracker**, và `SaveChanges` gom mọi thay đổi vào một transaction (**Unit of Work**). Mỗi `DbSet<T>` là điểm truy vấn/thêm/xóa cho một entity (vai trò **Repository**).

**Cú pháp — cấu hình trong class (console, lab — như code mục này)**
```csharp
public class AppDbContext : DbContext
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Post> Posts => Set<Post>();

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        optionsBuilder.UseSqlite("Data Source=efcore_basics.db");
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}
```

**Cú pháp — nhận options qua DI (Web API — mục 09)**
```csharp
public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
}

// Program.cs
builder.Services.AddDbContext<AppDbContext>(o =>
    o.UseSqlite(builder.Configuration.GetConnectionString("Default")));
```

| Cách khai báo DbSet | Ghi chú |
|---|---|
| `public DbSet<User> Users { get; set; } = null!;` | Kiểu cũ, cần `= null!` để tắt cảnh báo nullable |
| `public DbSet<User> Users => Set<User>();` | Gọn, không cảnh báo nullable — khuyên dùng |

### 3.2 Vòng đời và thread-safety

- `DbContext` **không thread-safe**: không chạy 2 query song song trên cùng instance (`Task.WhenAll`) → `InvalidOperationException: A second operation was started...`
- Nên **ngắn hạn**: Web API = Scoped (mỗi request một instance). Console: `using var db = new AppDbContext();`
- Cần nhiều context song song / trong Singleton, background job → `IDbContextFactory<T>`.

```csharp
builder.Services.AddDbContextFactory<AppDbContext>(o => o.UseSqlite(cs));

public class ReportJob(IDbContextFactory<AppDbContext> factory)
{
    public async Task RunAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        var count = await db.Users.CountAsync();
    }
}
```

| Đăng ký | Lifetime | Dùng khi |
|---|---|---|
| `AddDbContext<T>` | Scoped | Controller, service theo request |
| `AddDbContextFactory<T>` | Factory Singleton, context tự quản | Singleton, Blazor Server, job chạy song song |
| `AddDbContextPool<T>` | Scoped, instance tái dùng từ pool | Tải cao, giảm chi phí khởi tạo context |

### 3.3 SaveChanges hoạt động thế nào

```mermaid
sequenceDiagram
    participant App
    participant Ctx as DbContext
    participant CT as ChangeTracker
    participant DB as Database
    App->>Ctx: Users.Add(user)
    Ctx->>CT: user = Added
    App->>Ctx: SaveChangesAsync()
    Ctx->>CT: DetectChanges()
    Ctx->>DB: BEGIN
    Ctx->>DB: INSERT Users ... RETURNING Id
    Ctx->>DB: INSERT Posts ...
    Ctx->>DB: COMMIT
    Ctx->>CT: mọi entity = Unchanged
    Ctx-->>App: số dòng bị ảnh hưởng
```

Chi tiết Change Tracker và trạng thái entity: [mục 07](../07_EFCore_Advanced/CHEATSHEET.md).

---

## 4. Conventions — quy ước mặc định

Không cấu hình gì, EF tự suy ra model theo quy ước sau. Chỉ cấu hình khi muốn khác.

| Thứ | Quy ước | Ví dụ |
|---|---|---|
| Tên bảng | Tên property `DbSet`; không có DbSet thì tên class | `DbSet<User> Users` → bảng `Users` |
| Tên cột | Tên property | `Username` → cột `Username` |
| Khóa chính | Property `Id` hoặc `<TênClass>Id` | `User.Id`, `Product.ProductId` |
| PK số nguyên | Tự tăng (SQLite `AUTOINCREMENT`, SQL Server `IDENTITY`, PostgreSQL identity) | `int Id` |
| Khóa ngoại | `<TênNavigation><TênPK>` hoặc `<TênPrincipal><TênPK>` | `Post.User` + `Post.UserId` → FK |
| NULL / NOT NULL | Theo kiểu: `int`, `bool`, `string` (khi bật NRT) → NOT NULL; `int?`, `string?` → NULL | `string? Bio` → NULL |
| Độ dài chuỗi | Không giới hạn (SQL Server `nvarchar(max)`, SQLite `TEXT`) | Nên đặt `HasMaxLength` |
| `decimal` | SQL Server mặc định `decimal(18,2)` + cảnh báo | Nên đặt `HasPrecision(18, 2)` |
| Property chỉ đọc / `[NotMapped]` | Không map | `public string FullName => ...` |

**Ví dụ** — `Post` không cấu hình gì vẫn đủ để EF hiểu quan hệ:

```csharp
public class Post
{
    public int Id { get; set; }              // PK, tự tăng
    public string Title { get; set; } = "";  // NOT NULL (NRT bật)
    public int UserId { get; set; }          // FK (tên = User + Id)
    public User User { get; set; } = null!;  // navigation bắt buộc
}
```

> `= null!` trên navigation bắt buộc: báo compiler "EF sẽ gán khi nạp" — không có tác dụng gì với database.

---

## 5. Data Annotations và Fluent API

### 5.1 Data Annotations

Attribute đặt trên entity — nhanh, dễ đọc nhưng làm entity phụ thuộc thư viện hạ tầng và không làm được mọi thứ.

```csharp
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

[Table("Users")]
[Index(nameof(Email), IsUnique = true)]   // EF 5+, namespace Microsoft.EntityFrameworkCore
public class User
{
    [Key]
    public int Id { get; set; }

    [Required, MaxLength(50)]
    public string Username { get; set; } = string.Empty;

    [Column("email_address")]
    public string Email { get; set; } = string.Empty;

    [Precision(18, 2)]
    public decimal Balance { get; set; }

    [NotMapped]
    public string Display => $"{Username} <{Email}>";
}
```

| Attribute | Tác dụng |
|---|---|
| `[Key]` | Khóa chính |
| `[PrimaryKey(nameof(A), nameof(B))]` | Khóa ghép, đặt trên class (EF 7+) |
| `[Required]` | NOT NULL |
| `[MaxLength(n)]` / `[StringLength(n)]` | Độ dài cột (StringLength còn dùng cho validation) |
| `[Column("name", TypeName = "...")]` | Tên/kiểu cột |
| `[Table("name")]` | Tên bảng |
| `[ForeignKey(nameof(UserId))]` | Chỉ định FK cho navigation |
| `[InverseProperty]` | Ghép cặp navigation khi có nhiều quan hệ giữa 2 entity |
| `[NotMapped]` | Không map |
| `[DatabaseGenerated(...)]` | `None` / `Identity` / `Computed` |
| `[ConcurrencyCheck]`, `[Timestamp]` | Concurrency token (mục 07) |

### 5.2 Fluent API

Cấu hình trong `OnModelCreating` hoặc class `IEntityTypeConfiguration<T>` — entity sạch (POCO), làm được **mọi thứ**.

**Ví dụ** (code thật của mục — `PostConfiguration.cs`)
```csharp
public class PostConfiguration : IEntityTypeConfiguration<Post>
{
    public void Configure(EntityTypeBuilder<Post> builder)
    {
        builder.ToTable("Posts");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Title).IsRequired().HasMaxLength(200);
        builder.Property(p => p.Content).IsRequired();

        builder.HasOne(p => p.User)
            .WithMany(u => u.Posts)
            .HasForeignKey(p => p.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

// trong OnModelCreating
modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
```

| Fluent API hay dùng | Tương đương |
|---|---|
| `ToTable("Users")` | `[Table]` |
| `HasKey(x => x.Id)` / `HasKey(x => new { x.A, x.B })` | `[Key]` / `[PrimaryKey]` |
| `Property(x => x.Name).IsRequired().HasMaxLength(50)` | `[Required, MaxLength(50)]` |
| `HasColumnName("email")`, `HasColumnType("varchar(100)")` | `[Column]` |
| `HasPrecision(18, 2)` | `[Precision(18, 2)]` |
| `HasDefaultValue(0)`, `HasDefaultValueSql("CURRENT_TIMESTAMP")` | — chỉ Fluent |
| `HasIndex(x => x.Email).IsUnique()` | `[Index(..., IsUnique = true)]` |
| `HasAlternateKey`, `HasConversion`, `OwnsOne`, `HasQueryFilter`, `HasData` | — chỉ Fluent |
| `Ignore(x => x.Display)` | `[NotMapped]` |

### 5.3 So sánh và thứ tự ưu tiên

| | Data Annotations | Fluent API |
|---|---|---|
| Đặt ở | Trên entity | `OnModelCreating` / `IEntityTypeConfiguration` |
| Entity sạch | Không (phụ thuộc attribute) | Có |
| Độ phủ | Cơ bản | Toàn bộ |
| Dùng khi | App nhỏ, validation dùng chung (`[Required]`) | Dự án thật, Clean Architecture |

```mermaid
flowchart LR
    A["Conventions"] -->|"bị ghi đè bởi"| B["Data Annotations"]
    B -->|"bị ghi đè bởi"| C["Fluent API"]
```

Vd: `[MaxLength(100)]` + `.HasMaxLength(200)` → cột dài **200**.

---

## 6. Khóa, index, giá trị sinh tự động

### 6.1 Khóa chính, khóa ghép, alternate key

```csharp
modelBuilder.Entity<User>().HasKey(u => u.Id);

// Khóa ghép (bảng nối OrderItem)
modelBuilder.Entity<OrderItem>().HasKey(oi => new { oi.OrderId, oi.ProductId });

// Alternate key = UNIQUE constraint, có thể làm đích của FK
modelBuilder.Entity<User>().HasAlternateKey(u => u.Username);

// Khóa do app tự sinh (Guid), không để database tự tăng
modelBuilder.Entity<Order>().Property(o => o.Id).ValueGeneratedNever();
```

| Kiểu PK | Ưu | Nhược |
|---|---|---|
| `int` / `long` tự tăng | Nhỏ, index gọn, dễ đọc | Lộ số lượng, chỉ biết Id sau `INSERT` |
| `Guid` | Sinh ở client, merge nhiều nguồn dễ | 16 byte, Guid ngẫu nhiên làm phân mảnh clustered index (SQL Server) |

### 6.2 Index

```csharp
modelBuilder.Entity<User>().HasIndex(u => u.Email).IsUnique();
modelBuilder.Entity<Post>().HasIndex(p => new { p.UserId, p.IsPublished });   // index ghép
modelBuilder.Entity<Post>().HasIndex(p => p.Title).HasDatabaseName("IX_Post_Title");
```

```sql
-- SQL migration sinh ra (SQLite)
CREATE UNIQUE INDEX "IX_Users_Email" ON "Users" ("Email");
```

> EF tự tạo index cho mọi cột FK (`IX_Posts_UserId`).

### 6.3 Giá trị mặc định, computed, generated

```csharp
entity.Property(u => u.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");  // database tự điền
entity.Property(u => u.IsActive).HasDefaultValue(true);
entity.Property(u => u.FullName).HasComputedColumnSql("[FirstName] || ' ' || [LastName]");  // SQLite
```

| Database | Thời gian hiện tại | Nối chuỗi |
|---|---|---|
| SQLite | `CURRENT_TIMESTAMP` | `a \|\| b` |
| SQL Server | `GETUTCDATE()` / `SYSUTCDATETIME()` | `a + b` |
| PostgreSQL | `now()` | `a \|\| b` |

---

## 7. Quan hệ 1-N, 1-1, N-N

### 7.1 Một - nhiều (1-N)

Một `User` có nhiều `Post`; FK `UserId` nằm ở bảng con. Chỉ cần cấu hình **một phía**.

```mermaid
erDiagram
    USERS ||--o{ POSTS : "viết"
    USERS {
        int Id PK
        string Username
        string Email UK
        datetime CreatedAt
    }
    POSTS {
        int Id PK
        string Title
        string Content
        bool IsPublished
        int UserId FK
    }
```

```csharp
modelBuilder.Entity<Post>()
    .HasOne(p => p.User)          // Post có 1 User
    .WithMany(u => u.Posts)       // User có nhiều Post
    .HasForeignKey(p => p.UserId)
    .IsRequired();                // int UserId → bắt buộc; int? UserId → tùy chọn
```

| FK | Quan hệ | Delete mặc định |
|---|---|---|
| `int UserId` | Bắt buộc (required) | `Cascade` |
| `int? UserId` | Tùy chọn (optional) | `ClientSetNull` |

### 7.2 Một - một (1-1)

Phải chỉ rõ bên nào giữ FK bằng `HasForeignKey<TDependent>`. FK được đặt UNIQUE index.

```mermaid
erDiagram
    USERS ||--o| USER_PROFILES : "có"
    USERS {
        int Id PK
        string Username
    }
    USER_PROFILES {
        int Id PK
        string Bio
        int UserId FK
    }
```

```csharp
public class UserProfile
{
    public int Id { get; set; }
    public string Bio { get; set; } = string.Empty;
    public int UserId { get; set; }
    public User User { get; set; } = null!;
}

modelBuilder.Entity<User>()
    .HasOne(u => u.Profile)
    .WithOne(p => p.User)
    .HasForeignKey<UserProfile>(p => p.UserId);
```

### 7.3 Nhiều - nhiều (N-N)

**Skip navigation** (EF 5+): hai bên chỉ có collection, EF tự tạo bảng nối (ví dụ `Post`–`Tag` ở mục 07).

```mermaid
erDiagram
    POSTS ||--o{ POST_TAG : "gắn"
    TAGS ||--o{ POST_TAG : "gắn"
    POSTS {
        int Id PK
        string Title
    }
    POST_TAG {
        int PostsId PK
        int TagsId PK
    }
    TAGS {
        int Id PK
        string Name
    }
```

```csharp
// Tự động: bảng nối "PostTag" với khóa ghép (PostsId, TagsId)
modelBuilder.Entity<Post>().HasMany(p => p.Tags).WithMany(t => t.Posts);

// Đổi tên bảng nối
modelBuilder.Entity<Post>().HasMany(p => p.Tags).WithMany(t => t.Posts)
    .UsingEntity(j => j.ToTable("PostTags"));
```

**Bảng nối có thêm cột (payload)** → tạo entity riêng, thành 2 quan hệ 1-N:

```csharp
public class Enrollment
{
    public int StudentId { get; set; }
    public Student Student { get; set; } = null!;
    public int CourseId { get; set; }
    public Course Course { get; set; } = null!;
    public DateTime EnrolledAt { get; set; }   // payload
}

modelBuilder.Entity<Enrollment>().HasKey(e => new { e.StudentId, e.CourseId });
```

### 7.4 Thêm dữ liệu có quan hệ

```csharp
var user = new User
{
    Username = "developer_pro",
    Email = "dev@example.com",
    Posts = { new Post { Title = "DbContext", Content = "..." } }
};
db.Users.Add(user);           // cả object graph thành Added
await db.SaveChangesAsync();  // INSERT User → lấy Id → INSERT Post với UserId đó
```

---

## 8. Delete behavior

Quyết định chuyện gì xảy ra với bản ghi con khi xóa cha. Cấu hình bằng `.OnDelete(DeleteBehavior.X)`.

| `DeleteBehavior` | Con đang được track | Ràng buộc FK trong DB | Dùng khi |
|---|---|---|---|
| `Cascade` | EF xóa luôn | `ON DELETE CASCADE` | Con không có nghĩa khi thiếu cha (Order → OrderItem). Mặc định cho FK bắt buộc |
| `Restrict` | EF ném lỗi nếu còn con | `ON DELETE RESTRICT` (SQL Server: `NO ACTION`) | Không cho xóa cha khi còn con |
| `NoAction` | EF không làm gì | `NO ACTION` → DB báo lỗi nếu còn con | Như Restrict, để DB kiểm tra |
| `SetNull` | EF gán FK = null | `ON DELETE SET NULL` | FK tùy chọn, giữ con lại |
| `ClientSetNull` | EF gán FK = null | `NO ACTION` | Mặc định cho FK tùy chọn — con **không** track thì DB báo lỗi |

**Ví dụ** — `Users` và `Posts` trước khi `DELETE FROM Users WHERE Id = 1`:

| Users.Id | Username |
|---|---|
| 1 | an |
| 2 | binh |

| Posts.Id | Title | UserId |
|---|---|---|
| 10 | A | 1 |
| 11 | B | 2 |

| Behavior | Posts sau khi xóa |
|---|---|
| `Cascade` | Chỉ còn `11 / B / 2` |
| `SetNull` | `10 / A / NULL`, `11 / B / 2` |
| `Restrict` / `NoAction` | Lỗi FK, không xóa được User 1 |

> SQL Server từ chối nhiều đường cascade tới cùng một bảng (*multiple cascade paths*) → đổi một nhánh sang `Restrict`/`NoAction`.

---

## 9. Owned type, value conversion, kế thừa

### 9.1 Owned type (value object)

Class không có khóa riêng, sống trong entity chủ. `OwnsOne` → các cột nằm chung bảng chủ, tên `Address_City`.

```csharp
public class Address
{
    public string City { get; set; } = string.Empty;
    public string Street { get; set; } = string.Empty;
}

modelBuilder.Entity<User>().OwnsOne(u => u.Address);
// Bảng Users: ..., Address_City, Address_Street

modelBuilder.Entity<Order>().OwnsMany(o => o.Lines);              // bảng riêng, FK về Order
modelBuilder.Entity<User>().OwnsOne(u => u.Settings, s => s.ToJson()); // lưu 1 cột JSON (EF 8+ với SQLite)
```

> EF 8+ có thêm **complex type** (`ComplexProperty`) cho value object thuần — không có identity, so sánh theo giá trị.

### 9.2 Value conversion

Chuyển giá trị khi ghi/đọc: enum ↔ string, value object ↔ cột đơn, `List<string>` ↔ chuỗi.

```csharp
public enum PostStatus { Draft, Published }

// Enum lưu dạng chữ "Published" thay vì số 1
modelBuilder.Entity<Post>().Property(p => p.Status).HasConversion<string>().HasMaxLength(20);

// Chuyển đổi tự viết: Email (value object) ↔ string
modelBuilder.Entity<User>().Property(u => u.Email)
    .HasConversion(e => e.Value, s => new Email(s));
```

| Cách lưu enum | Ưu | Nhược |
|---|---|---|
| Số (mặc định) | Nhỏ, nhanh | Đọc DB khó hiểu; đổi thứ tự enum là hỏng dữ liệu |
| Chuỗi (`HasConversion<string>()`) | Dễ đọc, bền khi thêm giá trị | Tốn chỗ hơn; đổi tên enum là hỏng |

### 9.3 Shadow property

Cột có trong DB nhưng không có property trong class. Đọc/ghi qua `EF.Property` / `Entry`.

```csharp
modelBuilder.Entity<Post>().Property<DateTime>("UpdatedAt");

var recent = db.Posts.OrderByDescending(p => EF.Property<DateTime>(p, "UpdatedAt"));
db.Entry(post).Property("UpdatedAt").CurrentValue = DateTime.UtcNow;
```

### 9.4 Kế thừa: TPH, TPT, TPC

| Chiến lược | Bảng | Cấu hình | Ghi chú |
|---|---|---|---|
| **TPH** (Table per Hierarchy) | 1 bảng chung + cột `Discriminator` | Mặc định | Nhanh nhất, cột con phải nullable |
| **TPT** (Table per Type) | Mỗi class 1 bảng, JOIN theo PK | `.UseTptMappingStrategy()` | Chuẩn hóa, query chậm vì JOIN |
| **TPC** (Table per Concrete type) | Mỗi class cụ thể 1 bảng đủ cột | `.UseTpcMappingStrategy()` (EF 7+) | Không JOIN, Id phải duy nhất giữa các bảng |

```csharp
public abstract class Payment { public int Id { get; set; } public decimal Amount { get; set; } }
public class CardPayment : Payment { public string Last4 { get; set; } = ""; }
public class CashPayment : Payment { }

modelBuilder.Entity<Payment>().HasDiscriminator<string>("Type")
    .HasValue<CardPayment>("card")
    .HasValue<CashPayment>("cash");
```

---

## 10. Migrations

### 10.1 Cơ chế

Migration = file C# mô tả thay đổi schema giữa 2 phiên bản model. `migrations add` so **model hiện tại** với **`ModelSnapshot.cs`** (không đọc database), sinh `Up` (áp dụng) và `Down` (hoàn tác). `database update` đọc bảng `__EFMigrationsHistory` để biết migration nào chưa chạy.

```mermaid
flowchart LR
    A["Sửa entity / cấu hình"] --> B["dotnet ef migrations add X"]
    B --> C["Migrations/..._X.cs: Up + Down"]
    B --> D["ModelSnapshot.cs cập nhật"]
    C --> E{"Deploy thế nào?"}
    E -->|"dev"| F["dotnet ef database update"]
    E -->|"production"| G["migrations script -i → DBA review"]
    E -->|"CI/CD"| H["migrations bundle → efbundle"]
    F --> I[("DB + __EFMigrationsHistory")]
    G --> I
    H --> I
```

### 10.2 Bộ lệnh đầy đủ

| Lệnh | Làm gì |
|---|---|
| `dotnet ef migrations add <Tên>` | Sinh migration + cập nhật snapshot. Chưa đụng DB |
| `dotnet ef migrations add <Tên> -o Data/Migrations` | Đặt thư mục migration |
| `dotnet ef migrations list` | Liệt kê; chưa áp dụng có `(Pending)` |
| `dotnet ef migrations remove` | Xóa migration **cuối** + khôi phục snapshot. Từ chối nếu đã áp dụng |
| `dotnet ef migrations has-pending-model-changes` | Model đổi mà quên tạo migration? (EF 8+, hợp cho CI) |
| `dotnet ef database update` | Áp dụng mọi migration pending |
| `dotnet ef database update <Tên>` | Lên/lùi tới đúng migration đó (rollback = chạy `Down` các migration sau nó) |
| `dotnet ef database update 0` | Rollback hết |
| `dotnet ef database update --connection "<cs>"` | Chạy vào DB khác |
| `dotnet ef database drop -f` | Xóa database |
| `dotnet ef migrations script` | SQL từ đầu tới migration cuối |
| `dotnet ef migrations script <Từ> <Đến>` | SQL cho một khoảng |
| `dotnet ef migrations script -i -o update.sql` | Script **idempotent** (tự kiểm tra history, chạy lại an toàn) |
| `dotnet ef migrations bundle -o efbundle.exe` | File chạy độc lập để áp migration trong pipeline |
| `dotnet ef dbcontext info` | Xem provider, DB, connection đang dùng |
| `dotnet ef dbcontext scaffold ...` | Database-First (10.8) |

### 10.3 File migration

```csharp
public partial class AddUserPhone : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Phone",
            table: "Users",
            type: "TEXT",
            maxLength: 20,
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "Phone", table: "Users");
    }
}
```

Sửa tay được: thêm `migrationBuilder.Sql("UPDATE Users SET Phone = '' WHERE Phone IS NULL");` để chuyển dữ liệu.

### 10.4 Bảng hệ thống

| Bảng | Nội dung |
|---|---|
| `__EFMigrationsHistory` | `MigrationId`, `ProductVersion` — migration nào đã chạy |
| `__EFMigrationsLock` | (EF 9+) khóa để 2 tiến trình không migrate cùng lúc |

| MigrationId | ProductVersion |
|---|---|
| 20261104030341_InitialCreate | 8.0.33 |
| 20261110090000_AddUserPhone | 8.0.33 |

### 10.5 Rollback và xóa migration

```mermaid
stateDiagram-v2
    [*] --> Pending: migrations add
    Pending --> Applied: database update
    Applied --> Pending: database update TênTrước
    Pending --> [*]: migrations remove
    Applied --> Applied: DB dùng chung - tạo migration mới để sửa
```

- Chỉ ở máy mình → `database update <TênTrước>` rồi `migrations remove`.
- Đã lên DB dùng chung/production → **không xóa**, tạo migration mới sửa lại.
- `remove` chỉ khôi phục snapshot, **không** sửa code entity — tự xóa property đã thêm.

### 10.6 Nhiều project (Clean Architecture)

```powershell
# DbContext + Migrations ở App.Infrastructure, Program.cs ở App.Api
dotnet ef migrations add Init --project src/App.Infrastructure --startup-project src/App.Api
dotnet ef database update --project src/App.Infrastructure --startup-project src/App.Api
```

| Tùy chọn | Ý nghĩa |
|---|---|
| `--project` / `-p` | Project chứa `DbContext` và nơi ghi migration |
| `--startup-project` / `-s` | Project được build + chạy để lấy cấu hình (cần package `.Design`) |
| `--context` / `-c` | Chọn `DbContext` khi có nhiều |

`dotnet ef` lấy `DbContext` theo thứ tự: `IDesignTimeDbContextFactory<T>` → service đăng ký trong `Program.cs` (chạy host builder) → constructor không tham số.

```csharp
public class AppDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite("Data Source=design.db")
            .Options;
        return new AppDbContext(options);
    }
}
```

### 10.7 Làm việc nhóm

- Hai branch cùng tạo migration → **`ModelSnapshot.cs` gần như chắc chắn conflict**. Cách xử lý: lấy code của branch kia, xóa migration của mình (`remove` nếu chưa áp dụng), `migrations add` lại.
- Commit migration cùng với thay đổi entity; không sửa migration đã merge.

### 10.8 Database-First (scaffold)

```powershell
dotnet ef dbcontext scaffold "Data Source=app.db" Microsoft.EntityFrameworkCore.Sqlite `
    -o Entities --context-dir Data -c AppDbContext --no-onconfiguring
# Chỉ lấy vài bảng: -t Users -t Posts ; ghi đè: -f
```

---

## 11. Seeding dữ liệu

| Cách | Cơ chế | Dùng khi |
|---|---|---|
| `HasData` (model seed) | Dữ liệu nằm trong migration (`InsertData`) | Dữ liệu tĩnh: danh mục, role, quốc gia |
| `UseSeeding` / `UseAsyncSeeding` (EF 9+) | Chạy sau `Migrate()` / `EnsureCreated()` | Dữ liệu cần logic, phụ thuộc môi trường |
| Code tự viết lúc khởi động | `if (!await db.X.AnyAsync()) ...` | Mọi phiên bản EF |

```csharp
// HasData: phải tự đặt Id; đổi dữ liệu → cần migration mới
modelBuilder.Entity<Tag>().HasData(
    new Tag { Id = 1, Name = "C#" },
    new Tag { Id = 2, Name = "EF Core" });
```

```csharp
// EF 9+
optionsBuilder.UseSqlite(cs).UseAsyncSeeding(async (ctx, _, ct) =>
{
    if (!await ctx.Set<Tag>().AnyAsync(ct))
    {
        ctx.Set<Tag>().Add(new Tag { Name = "C#" });
        await ctx.SaveChangesAsync(ct);
    }
});
```

> `HasData` không dùng được giá trị động (`DateTime.Now`, `Guid.NewGuid()`) — mỗi lần `migrations add` sẽ thấy "thay đổi".

---

## 12. EnsureCreated và Migrate

| | `EnsureCreated()` | `Migrate()` |
|---|---|---|
| DB chưa có | Tạo DB + toàn bộ bảng từ model | Tạo DB + chạy mọi migration |
| DB đã có | **Không làm gì** (kể cả model đã đổi) | Chạy migration còn pending |
| `__EFMigrationsHistory` | Không tạo | Có |
| Dùng khi | Unit/integration test, lab, prototype | Dev, môi trường thật |
| Dùng chung? | **Không** — DB tạo bằng `EnsureCreated` sau đó `Migrate` sẽ lỗi "table already exists" | |

```csharp
// Lab (code mục này): xóa và tạo lại mỗi lần chạy
await db.Database.EnsureDeletedAsync();
await db.Database.EnsureCreatedAsync();

// App thật (dev): áp migration lúc khởi động
using var scope = app.Services.CreateScope();
var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
await db.Database.MigrateAsync();
```

> Production: ưu tiên `migrations script -i` hoặc `bundle` trong pipeline, không cho app tự `Migrate()` — app không cần quyền DDL, nhiều instance không tranh nhau migrate, DBA review được SQL.

---

## 13. CRUD cơ bản

### 13.1 Create

```csharp
var user = new User { Username = "an", Email = "an@example.com" };
db.Users.Add(user);                    // hoặc db.Add(user)
db.Users.AddRange(u1, u2);
await db.SaveChangesAsync();
Console.WriteLine(user.Id);            // đã có Id do DB sinh
```

```sql
INSERT INTO "Users" ("Email", "Username")
VALUES (@p0, @p1)
RETURNING "Id", "CreatedAt";   -- CreatedAt do DB điền (HasDefaultValueSql) nên đọc lại
```

### 13.2 Read

| Method | Không có | Nhiều hơn 1 | Ghi chú |
|---|---|---|---|
| `FindAsync(id)` | `null` | — | Tìm theo PK, xem **Change Tracker trước**, có thì không query |
| `FirstOrDefaultAsync(pred)` | `null` | Lấy dòng đầu | Luôn query; nên kèm `OrderBy` |
| `FirstAsync(pred)` | Exception | Lấy dòng đầu | |
| `SingleOrDefaultAsync(pred)` | `null` | Exception | Kiểm tra tính duy nhất (`LIMIT 2`) |
| `AnyAsync(pred)` | `false` | `true` | `SELECT EXISTS` — đừng dùng `Count() > 0` |
| `CountAsync(pred)` | `0` | số dòng | |
| `ToListAsync()` | List rỗng | List | |

```csharp
var user = await db.Users.FindAsync(1);

var page = await db.Posts
    .Where(p => p.IsPublished && p.Title.Contains("EF"))
    .OrderByDescending(p => p.Id)
    .Skip((pageNumber - 1) * pageSize)
    .Take(pageSize)
    .ToListAsync();

var withPosts = await db.Users.Include(u => u.Posts).FirstOrDefaultAsync(u => u.Id == 1);
```

> LINQ chỉ chạy SQL khi **materialize** (`ToListAsync`, `FirstAsync`, `CountAsync`, `foreach`). Trước đó chỉ là `IQueryable` đang dựng.

### 13.3 Update

```csharp
var post = await db.Posts.FindAsync(10);
if (post is null) return;
post.Title = "Tiêu đề mới";      // Change Tracker phát hiện khi SaveChanges
await db.SaveChangesAsync();      // UPDATE "Posts" SET "Title" = @p0 WHERE "Id" = @p1
```

Các cách cập nhật khác (`Update()`, `ExecuteUpdateAsync`): [mục 07](../07_EFCore_Advanced/CHEATSHEET.md), [mục 09](../09_Orm_WebApi/CHEATSHEET.md).

### 13.4 Delete

```csharp
var post = await db.Posts.FindAsync(10);
if (post is not null)
{
    db.Posts.Remove(post);
    await db.SaveChangesAsync();  // DELETE FROM "Posts" WHERE "Id" = @p0
}

// EF 7+: một lệnh, không cần nạp trước
await db.Posts.Where(p => p.Id == 10).ExecuteDeleteAsync();
```

---

## 14. Bẫy hay gặp

- **`EnsureCreated` trên DB thật** — DB đã có thì không bao giờ cập nhật schema, không có migration history → dùng `Migrate`/script migration ([README 4.A](README.md#a-bẫy-lạm-dụng-databaseensurecreated-trên-môi-trường-production)).
- **Dùng chung DbContext giữa nhiều thread** — `Task.WhenAll` hai query trên một context → `A second operation was started...` → mỗi tác vụ một context (`IDbContextFactory`, scope riêng) ([README 4.B](README.md#b-bẫy-rò-rỉ-hoặc-chia-sẻ-dbcontext-giữa-nhiều-thread-multithreading-violation)).
- **`OnModelCreating` phình to** — hàng trăm dòng cấu hình một chỗ → tách `IEntityTypeConfiguration<T>` + `ApplyConfigurationsFromAssembly` ([README 4.C](README.md#c-cấu-hình-onmodelcreating-phình-to-quá-mức-god-context)).
- **Thiếu package `.Design` ở startup project** — `dotnet ef` báo lỗi → cài `Microsoft.EntityFrameworkCore.Design` vào project chạy (`--startup-project`).
- **Gọi `ToTable` báo không có method** — chỉ cài package lõi → cài provider (kéo theo `.Relational`).
- **Phiên bản package lệch nhau** — `Sqlite 8.0.x` + `Design 9.0.x` → lỗi khó hiểu lúc chạy `dotnet ef` → giữ cùng phiên bản.
- **Xóa file migration bằng tay** — snapshot và DB lệch → dùng `migrations remove`; migration đã lên DB dùng chung thì tạo migration mới.
- **Quên tạo migration** — sửa entity, deploy, DB không có cột → chạy `migrations has-pending-model-changes` trong CI.
- **Chuỗi không giới hạn độ dài** — mọi `string` thành `nvarchar(max)` (SQL Server), không index được → luôn `HasMaxLength`.
- **`decimal` không đặt precision** — SQL Server cắt về `(18,2)` + cảnh báo → `HasPrecision`.
- **`Restrict` nhưng vẫn xóa được?** — `Restrict` chỉ chặn khi DB còn con; xóa cha khi đã xóa hết con là hợp lệ. Ngược lại `ClientSetNull` với con **không** được track → DB báo lỗi FK.
- **Lưu enum dạng số rồi chèn giá trị mới vào giữa enum** — dữ liệu cũ đổi nghĩa → thêm giá trị ở cuối, hoặc lưu dạng chuỗi.
- **`HasData` với giá trị động** — mỗi lần `migrations add` sinh `UpdateData` → dùng giá trị cố định.
- **Gọi `Migrate()` lúc khởi động ở production nhiều instance** — tranh nhau migrate, app cần quyền DDL → migrate ở bước deploy riêng (script/bundle).

---

## 15. Câu hỏi phỏng vấn hay gặp

**Câu 1: ORM là gì? EF Core, Dapper, ADO.NET khác nhau thế nào? Khi nào dùng cái nào?**
- ORM tự ánh xạ class ↔ bảng: viết LINQ, ORM sinh SQL, đọc kết quả thành object, theo dõi thay đổi để sinh `INSERT/UPDATE/DELETE`.
- ADO.NET: tự viết SQL, tự đọc `DataReader`, overhead thấp nhất. Dapper: tự viết SQL, Dapper map object, gần ADO.NET. EF Core: LINQ, change tracking, migration, quan hệ; overhead cao hơn.
- EF Core cho CRUD và nghiệp vụ nhiều bảng; Dapper cho query đọc nặng, báo cáo. Hai cái dùng chung trong một dự án được. → xem [mục 1](#1-orm-và-ef-core)

**Câu 2: Code-First và Database-First khác nhau thế nào?**
- Code-First: nguồn sự thật là entity + cấu hình; schema tạo bằng migration. Hợp dự án mới, team dev tự quản schema.
- Database-First: schema có sẵn (DBA quản), sinh code bằng `dotnet ef dbcontext scaffold`. Hợp database legacy. → xem [mục 1](#1-orm-và-ef-core)

**Câu 3: `DbContext` nên có lifetime gì? Có thread-safe không?**
- Không thread-safe: hai query song song trên cùng instance (`Task.WhenAll`) → `InvalidOperationException: A second operation was started...`
- Nên ngắn hạn: Web API đăng ký Scoped (mỗi request một instance) qua `AddDbContext`.
- Cần context trong Singleton, background job, hoặc nhiều context song song → `IDbContextFactory<T>`. Tải cao muốn giảm chi phí khởi tạo → `AddDbContextPool`. → xem [mục 3](#3-dbcontext-và-dbset)

**Câu 4: `SaveChanges` làm gì? Vì sao nói `DbContext` là Unit of Work?**
- `SaveChanges` gọi `DetectChanges()`, sinh lệnh `INSERT/UPDATE/DELETE` cho mọi entity thay đổi và chạy chúng trong một transaction, xong thì đưa entity về `Unchanged`.
- Unit of Work: gom mọi thay đổi trong một phiên, ghi một lần, thành công hết hoặc không gì cả. Mỗi `DbSet<T>` đóng vai trò Repository.
- Thêm object graph (User kèm Posts) → EF tự `INSERT` User, lấy Id, rồi `INSERT` Post với `UserId` đó. → xem [mục 3](#3-dbcontext-và-dbset)

**Câu 5: Conventions, Data Annotations, Fluent API khác nhau thế nào? Cái nào thắng?**
- Conventions: EF tự suy ra (PK `Id`, FK `UserId`, tên bảng theo `DbSet`).
- Data Annotations: attribute trên entity, nhanh nhưng entity phụ thuộc hạ tầng và không làm được mọi thứ.
- Fluent API (`IEntityTypeConfiguration<T>`): entity sạch, làm được mọi thứ (`HasConversion`, `OwnsOne`, `HasQueryFilter`…).
- Ưu tiên: Fluent API > Data Annotations > Conventions. Ví dụ `[MaxLength(100)]` + `.HasMaxLength(200)` → cột dài 200. → xem [mục 5](#5-data-annotations-và-fluent-api)

**Câu 6: Cấu hình quan hệ 1-N, 1-1, N-N thế nào? N-N có thêm cột thì sao?**
- 1-N: `HasOne(p => p.User).WithMany(u => u.Posts).HasForeignKey(p => p.UserId)`; FK ở bảng con.
- 1-1: phải chỉ rõ bên giữ FK bằng `HasForeignKey<TDependent>`, FK có UNIQUE index.
- N-N: `HasMany().WithMany()`, EF tự tạo bảng nối. Bảng nối có thêm cột (vd `EnrolledAt`) → tạo entity riêng, thành 2 quan hệ 1-N với khóa ghép. → xem [mục 7](#7-quan-hệ-1-n-1-1-n-n)

**Câu 7: Delete behavior mặc định là gì? `Cascade`, `Restrict`, `SetNull` khác nhau thế nào?**
- FK bắt buộc (`int UserId`) → mặc định `Cascade`: xóa cha thì xóa luôn con. FK tùy chọn (`int?`) → mặc định `ClientSetNull`.
- `Restrict`/`NoAction`: còn con thì không xóa được cha. `SetNull`: FK của con thành `NULL`, giữ con lại.
- `ClientSetNull` chỉ gán null cho con đang được track; con không track thì DB báo lỗi FK.
- SQL Server từ chối nhiều đường cascade tới cùng một bảng → đổi một nhánh sang `Restrict`/`NoAction`. → xem [mục 8](#8-delete-behavior)

**Câu 8: Migration hoạt động thế nào?**
- `migrations add` so model hiện tại với `ModelSnapshot.cs` (không đọc database), sinh file có `Up` và `Down`.
- `database update` đọc bảng `__EFMigrationsHistory` để biết migration nào chưa chạy rồi áp dụng.
- Sửa tay được, ví dụ thêm `migrationBuilder.Sql(...)` để chuyển dữ liệu. → xem [mục 10](#10-migrations)

**Câu 9: Migration lỡ áp dụng sai thì rollback thế nào? Hai người cùng tạo migration trên hai branch thì sao?**
- Chỉ ở máy mình: `database update <TênTrước>` rồi `migrations remove`. Đã lên DB dùng chung/production: không xóa, tạo migration mới để sửa.
- Không xóa file migration bằng tay → snapshot và DB lệch.
- Hai branch → `ModelSnapshot.cs` gần như chắc chắn conflict. Lấy code branch kia, `remove` migration của mình (nếu chưa áp dụng), `migrations add` lại. → xem [mục 10](#10-migrations)

**Câu 10: `EnsureCreated()` và `Migrate()` khác nhau thế nào?**
- `EnsureCreated`: DB chưa có thì tạo từ model; DB đã có thì không làm gì (kể cả model đã đổi), không tạo `__EFMigrationsHistory`. Dùng cho test, lab, prototype.
- `Migrate`: chạy các migration còn pending, có history. Dùng cho môi trường thật.
- Không dùng chung: DB tạo bằng `EnsureCreated` rồi `Migrate` → lỗi "table already exists". → xem [mục 12](#12-ensurecreated-và-migrate)

**Câu 11: Deploy migration lên production thế nào? Có nên gọi `Migrate()` lúc app khởi động?**
- Ưu tiên `dotnet ef migrations script -i` (script idempotent, DBA review được) hoặc `migrations bundle` chạy trong pipeline.
- Không cho app tự `Migrate()` ở production: app phải có quyền DDL, nhiều instance tranh nhau migrate (EF 9+ có `__EFMigrationsLock` nhưng vẫn nên tách bước).
- CI: `migrations has-pending-model-changes` để bắt lỗi quên tạo migration. → xem [mục 10](#10-migrations)

**Câu 12: `Find`, `FirstOrDefault`, `SingleOrDefault` khác nhau thế nào?**
- `FindAsync(id)`: tìm theo PK, xem Change Tracker trước, có rồi thì không query DB.
- `FirstOrDefaultAsync(pred)`: luôn query, lấy dòng đầu (nên kèm `OrderBy`), không có → `null`.
- `SingleOrDefaultAsync(pred)`: kiểm tra duy nhất (`LIMIT 2`), nhiều hơn 1 → exception.
- Kiểm tra tồn tại dùng `AnyAsync` (`SELECT EXISTS`), không dùng `Count() > 0`. → xem [mục 13](#13-crud-cơ-bản)

**Câu 13: Lưu enum dạng số hay dạng chuỗi? Value conversion là gì?**
- Value conversion chuyển giá trị khi ghi/đọc: enum ↔ string, value object ↔ cột đơn (`HasConversion(e => e.Value, s => new Email(s))`).
- Enum dạng số (mặc định): nhỏ, nhanh, nhưng chèn giá trị mới vào giữa enum là dữ liệu cũ đổi nghĩa.
- Dạng chuỗi (`HasConversion<string>()`): dễ đọc, bền khi thêm giá trị; đổi tên enum thì hỏng. → xem [mục 9](#9-owned-type-value-conversion-kế-thừa)

**Câu 14: Owned type là gì? Dùng khi nào?**
- Class không có khóa riêng, sống trong entity chủ, hợp cho value object (vd `Address`).
- `OwnsOne` → các cột nằm chung bảng chủ (`Address_City`, `Address_Street`); `OwnsMany` → bảng riêng có FK về chủ; `ToJson()` → lưu một cột JSON.
- EF 8+ có thêm complex type (`ComplexProperty`) cho value object thuần. → xem [mục 9](#9-owned-type-value-conversion-kế-thừa)

**Câu 15: TPH, TPT, TPC khác nhau thế nào?**
- TPH (mặc định): 1 bảng chung + cột `Discriminator`; nhanh nhất, cột của lớp con phải nullable.
- TPT: mỗi class 1 bảng, JOIN theo PK; chuẩn hóa nhưng query chậm.
- TPC (EF 7+): mỗi class cụ thể 1 bảng đủ cột; không JOIN, nhưng Id phải duy nhất giữa các bảng. → xem [mục 9](#9-owned-type-value-conversion-kế-thừa)
