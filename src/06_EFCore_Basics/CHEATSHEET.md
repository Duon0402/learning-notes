# EF Core nền tảng — Sổ tay tra cứu (Mục 06)

> **Dùng khi:** cần nhớ lại DbContext, cấu hình model (conventions / Data Annotations / Fluent API), quan hệ, delete behavior, migration, CRUD cơ bản; tra lệnh `dotnet ef`; ôn phỏng vấn.
> **Phiên bản:** EF Core 8.0.33 (`Microsoft.EntityFrameworkCore`, `.Sqlite`, `.Design`) · .NET 10 (`net10.0`) · SQLite. Cú pháp giữ nguyên trên EF Core 10 (mục 09); tính năng mới hơn ghi rõ `(EF 9+)`. SQL minh họa là SQL **SQLite** do EF sinh, có ghi chú SQL Server / PostgreSQL khi khác.
> **Bài học đầy đủ:** [README.md](README.md) · **Code thật:** `Entities/` (`User`, `Post`), `Data/AppDbContext.cs`, `Data/Configurations/PostConfiguration.cs`, `Migrations/` (`InitialCreate`), `Program.cs`.

## Mục lục

- [0. Tra nhanh](#0-tra-nhanh)
- **Khái niệm**
  - [1. ORM và EF Core](#1-orm-và-ef-core)
  - [2. DbContext và DbSet](#2-dbcontext-và-dbset)
  - [3. Conventions — quy ước mặc định](#3-conventions--quy-ước-mặc-định)
  - [4. Data Annotations và Fluent API](#4-data-annotations-và-fluent-api)
  - [5. Khóa, index, giá trị sinh tự động](#5-khóa-index-giá-trị-sinh-tự-động)
  - [6. Quan hệ 1-N, 1-1, N-N](#6-quan-hệ-1-n-1-1-n-n)
  - [7. Delete behavior](#7-delete-behavior)
  - [8. Owned type, value conversion, shadow property, kế thừa](#8-owned-type-value-conversion-shadow-property-kế-thừa)
  - [9. Migrations: cơ chế](#9-migrations-cơ-chế)
  - [10. Seeding dữ liệu](#10-seeding-dữ-liệu)
  - [11. EnsureCreated và Migrate](#11-ensurecreated-và-migrate)
- **Thực hành**
  - [12. Cài đặt: package và dotnet-ef](#12-cài-đặt-package-và-dotnet-ef)
  - [13. Lab mục 06: User – Post](#13-lab-mục-06-user--post)
  - [14. Làm việc với migration](#14-làm-việc-với-migration)
  - [15. CRUD cơ bản](#15-crud-cơ-bản)
- **Tra cứu**
  - [16. Chọn cái nào](#16-chọn-cái-nào)
  - [17. Lệnh dotnet ef](#17-lệnh-dotnet-ef)
  - [18. Bẫy hay gặp](#18-bẫy-hay-gặp)
  - [19. Câu hỏi phỏng vấn](#19-câu-hỏi-phỏng-vấn)
  - [20. Nguồn](#20-nguồn)

---

## 0. Tra nhanh

| Cần làm gì | Lệnh / API / cú pháp | Xem |
|---|---|---|
| Đăng ký DbContext trong Web API | `builder.Services.AddDbContext<AppDbContext>(o => o.UseSqlite(cs))` | [2](#2-dbcontext-và-dbset) |
| DbContext trong Singleton / job song song | `AddDbContextFactory<T>` + `await using var db = await factory.CreateDbContextAsync()` | [2](#2-dbcontext-và-dbset) |
| Tách cấu hình từng entity | `IEntityTypeConfiguration<T>` + `modelBuilder.ApplyConfigurationsFromAssembly(...)` | [4](#4-data-annotations-và-fluent-api) |
| Unique index | `HasIndex(u => u.Email).IsUnique()` | [5](#5-khóa-index-giá-trị-sinh-tự-động) |
| Khóa ghép | `HasKey(x => new { x.OrderId, x.ProductId })` / `[PrimaryKey(...)]` (EF 7+) | [5](#5-khóa-index-giá-trị-sinh-tự-động) |
| Quan hệ 1-N | `HasOne(p => p.User).WithMany(u => u.Posts).HasForeignKey(p => p.UserId)` | [6](#6-quan-hệ-1-n-1-1-n-n) |
| Quan hệ 1-1 | `HasOne(...).WithOne(...).HasForeignKey<TDependent>(...)` | [6](#6-quan-hệ-1-n-1-1-n-n) |
| Xóa cha không xóa con | `.OnDelete(DeleteBehavior.Restrict)` / `SetNull` | [7](#7-delete-behavior) |
| Enum lưu dạng chữ | `Property(p => p.Status).HasConversion<string>()` | [8](#8-owned-type-value-conversion-shadow-property-kế-thừa) |
| Tạo migration | `dotnet ef migrations add <Tên>` | [17](#17-lệnh-dotnet-ef) |
| Áp migration (dev) | `dotnet ef database update` | [17](#17-lệnh-dotnet-ef) |
| Rollback về migration trước | `dotnet ef database update <TênTrước>` rồi `migrations remove` | [14](#14-làm-việc-với-migration) |
| Script cho production / DBA | `dotnet ef migrations script -i -o update.sql` (SQLite không hỗ trợ `-i`) | [14](#14-làm-việc-với-migration) |
| Áp migration trong CI/CD | `dotnet ef migrations bundle -o efbundle.exe` | [14](#14-làm-việc-với-migration) |
| CI bắt lỗi quên tạo migration | `dotnet ef migrations has-pending-model-changes` (EF 8+) | [9](#9-migrations-cơ-chế) |
| Migration ở project khác startup | `--project src/App.Infrastructure --startup-project src/App.Api` | [14](#14-làm-việc-với-migration) |
| Sinh code từ DB có sẵn | `dotnet ef dbcontext scaffold "<cs>" <provider>` | [14](#14-làm-việc-với-migration) |
| Seed dữ liệu tĩnh | `HasData(...)` (phải tự đặt Id) | [10](#10-seeding-dữ-liệu) |
| Kiểm tra tồn tại | `AnyAsync(pred)` (không `Count() > 0`) | [15](#15-crud-cơ-bản) |
| Xóa không cần nạp | `Where(...).ExecuteDeleteAsync()` (EF 7+) | [15](#15-crud-cơ-bản) |

---

## 1. ORM và EF Core

**Là gì** — **ORM (Object-Relational Mapper)** tự ánh xạ class / property C# ↔ bảng / cột. Viết LINQ, EF dịch **expression tree** thành SQL của từng provider, đọc kết quả thành object (materialize) và theo dõi thay đổi để sinh `INSERT / UPDATE / DELETE`. Giải quyết *impedance mismatch*: object có tham chiếu, collection, kế thừa; database chỉ có bảng, cột, khóa.

**Sơ đồ**

```mermaid
flowchart LR
    A["Code C#: LINQ"] --> B["DbContext"]
    B --> C["Provider: Sqlite / SqlServer / Npgsql"]
    C -->|"SQL + parameters"| D[("Database")]
    D -->|"rows"| C
    C -->|"materialize"| E["Entity objects"]
    E --> F["Change Tracker"]
```

**EF Core vs Dapper vs ADO.NET**

| | ADO.NET | Dapper (micro-ORM) | EF Core (full ORM) |
|---|---|---|---|
| Viết SQL | Tự viết, tự đọc `DataReader` | Tự viết, Dapper map object | LINQ → EF sinh SQL |
| Change tracking | Không | Không | Có (`SaveChanges`) |
| Migration, quan hệ | Không | Không | Có |
| Overhead | Thấp nhất | Gần ADO.NET | Cao hơn (dựng query, tracking) |
| Hợp với | Code hạ tầng | Query đọc nặng, báo cáo | CRUD, nghiệp vụ nhiều bảng |

Chi tiết Dapper: [mục 09](../09_Orm_WebApi/CHEATSHEET.md).

**Code-First vs Database-First**

| | Code-First | Database-First |
|---|---|---|
| Nguồn sự thật | Class entity + cấu hình | Schema database có sẵn |
| Tạo schema | `dotnet ef migrations add` + `database update` | DBA / script tạo trước |
| Sinh code | — | `dotnet ef dbcontext scaffold` ([14](#14-làm-việc-với-migration)) |
| Dùng khi | Dự án mới, team dev tự quản schema | Database legacy, DBA quản schema |

**Thuật ngữ**

| Thuật ngữ | Nghĩa |
|---|---|
| **Entity** | Class map thành bảng, có khóa (vd `User`, `Post`) |
| **Navigation property** | Property trỏ tới entity khác: reference (`Post.User`) hoặc collection (`User.Posts`) |
| **Principal / Dependent** | Bên được tham chiếu (có PK, vd `User`) / bên giữ FK (vd `Post`) |
| **Model** | Siêu dữ liệu EF dựng từ entity + conventions + cấu hình, dựng một lần và cache theo loại `DbContext` |
| **Provider** | Package dịch sang SQL của từng database (`UseSqlite`, `UseSqlServer`, `UseNpgsql`) |

→ README [2.A](README.md#a-bản-chất-kiến-trúc-orm--vai-trò-của-dbcontext)

## 2. DbContext và DbSet

**Là gì** — `DbContext` = một phiên làm việc với database: giữ connection, **Change Tracker**, và `SaveChanges` gom mọi thay đổi vào một transaction (**Unit of Work**). Mỗi `DbSet<T>` là điểm truy vấn / thêm / xóa cho một entity (vai trò **Repository**).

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

**Vòng đời và thread-safety**

- `DbContext` **không thread-safe**: không chạy 2 query song song trên cùng instance (`Task.WhenAll`) → `InvalidOperationException: A second operation was started on this context instance before a previous operation completed.`
- Nên **ngắn hạn**: Web API = Scoped (mỗi request một instance, dispose cuối request). Console: `using var db = new AppDbContext();`
- Cần nhiều context song song / trong Singleton, background job → `IDbContextFactory<T>`.
- Connection do EF tự mở trước mỗi lệnh và đóng sau đó (trừ khi đang trong transaction); không cần tự quản.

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
| `AddDbContextFactory<T>` | Factory Singleton, context tự tạo / tự dispose | Singleton, Blazor Server, job chạy song song |
| `AddDbContextPool<T>` | Scoped, instance tái dùng từ pool (mặc định tối đa 1024) | Tải cao, giảm chi phí khởi tạo context; context không được giữ state riêng |

**SaveChanges hoạt động thế nào**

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

**Lưu ý**
- `SaveChanges` lỗi giữa chừng → rollback cả lô; entity vẫn giữ trạng thái cũ trong tracker.
- Chỉ có một lệnh SQL thì EF 7+ không mở transaction tường minh (một lệnh vốn đã atomic).
- Chi tiết Change Tracker và trạng thái entity: [mục 07](../07_EFCore_Advanced/CHEATSHEET.md).

→ README [2.A](README.md#a-bản-chất-kiến-trúc-orm--vai-trò-của-dbcontext), bẫy [4.B](README.md#b-bẫy-rò-rỉ-hoặc-chia-sẻ-dbcontext-giữa-nhiều-thread-multithreading-violation)

## 3. Conventions — quy ước mặc định

**Là gì** — Không cấu hình gì, EF tự suy ra model theo quy ước. Chỉ cấu hình khi muốn khác.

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
| Index FK | Mọi FK tự có index | `IX_Posts_UserId` |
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

**Lưu ý** — `= null!` trên navigation bắt buộc: báo compiler "EF sẽ gán khi nạp" — không có tác dụng gì với database.

## 4. Data Annotations và Fluent API

**Là gì**
- **Data Annotations**: attribute đặt trên entity — nhanh, dễ đọc nhưng làm entity phụ thuộc thư viện hạ tầng và không làm được mọi thứ.
- **Fluent API**: cấu hình trong `OnModelCreating` hoặc class `IEntityTypeConfiguration<T>` — entity sạch (POCO), làm được **mọi thứ**, ưu tiên cao nhất.

**Cú pháp — Data Annotations**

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
| `[Column("name", TypeName = "...")]` | Tên / kiểu cột |
| `[Table("name")]` | Tên bảng |
| `[ForeignKey(nameof(UserId))]` | Chỉ định FK cho navigation |
| `[InverseProperty]` | Ghép cặp navigation khi có nhiều quan hệ giữa 2 entity |
| `[NotMapped]` | Không map |
| `[DatabaseGenerated(...)]` | `None` / `Identity` / `Computed` |
| `[ConcurrencyCheck]`, `[Timestamp]` | Concurrency token (mục 07) |

**Ví dụ — Fluent API** (code thật của mục — `PostConfiguration.cs`)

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

// trong OnModelCreating: quét assembly, nạp mọi IEntityTypeConfiguration<T>
modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
// thay cho gọi tay từng dòng: modelBuilder.ApplyConfiguration(new PostConfiguration());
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
| `HasAlternateKey`, `HasConversion`, `OwnsOne`, `HasQueryFilter`, `HasData`, `HasNoKey` | — chỉ Fluent |
| `Ignore(x => x.Display)` | `[NotMapped]` |

**Sơ đồ — thứ tự ưu tiên**

```mermaid
flowchart LR
    A["Conventions"] -->|"bị ghi đè bởi"| B["Data Annotations"]
    B -->|"bị ghi đè bởi"| C["Fluent API"]
```

Vd: `[MaxLength(100)]` + `.HasMaxLength(200)` → cột dài **200**.

**Lưu ý** — `OnModelCreating` dồn hàng trăm dòng (God Context) → khó bảo trì, dễ conflict khi làm nhóm → mỗi entity một `IEntityTypeConfiguration<T>`. So sánh chi tiết: [16](#16-chọn-cái-nào).

→ README [2.B](README.md#b-cấu-hình-thực-thể-data-annotations-vs-fluent-api), bẫy [4.C](README.md#c-cấu-hình-onmodelcreating-phình-to-quá-mức-god-context)

## 5. Khóa, index, giá trị sinh tự động

**Cú pháp — khóa**

```csharp
modelBuilder.Entity<User>().HasKey(u => u.Id);

// Khóa ghép (bảng nối OrderItem)
modelBuilder.Entity<OrderItem>().HasKey(oi => new { oi.OrderId, oi.ProductId });

// Alternate key = UNIQUE constraint, có thể làm đích của FK
modelBuilder.Entity<User>().HasAlternateKey(u => u.Username);

// Khóa do app tự sinh (Guid), không để database tự tăng
modelBuilder.Entity<Order>().Property(o => o.Id).ValueGeneratedNever();

// Keyless entity: map view / kết quả SQL thô, chỉ đọc, không track
modelBuilder.Entity<PostStat>().HasNoKey().ToView("v_post_stats");
```

| Kiểu PK | Ưu | Nhược |
|---|---|---|
| `int` / `long` tự tăng | Nhỏ, index gọn, dễ đọc | Lộ số lượng, chỉ biết Id sau `INSERT` |
| `Guid` | Sinh ở client, merge nhiều nguồn dễ | 16 byte, Guid ngẫu nhiên làm phân mảnh clustered index (SQL Server) |

**Cú pháp — index**

```csharp
modelBuilder.Entity<User>().HasIndex(u => u.Email).IsUnique();
modelBuilder.Entity<Post>().HasIndex(p => new { p.UserId, p.IsPublished });   // index ghép
modelBuilder.Entity<Post>().HasIndex(p => p.Title).HasDatabaseName("IX_Post_Title");
```

```sql
-- SQL migration sinh ra (SQLite)
CREATE UNIQUE INDEX "IX_Users_Email" ON "Users" ("Email");
```

**Cú pháp — giá trị mặc định, computed**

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

**Lưu ý**
- EF tự tạo index cho mọi cột FK (`IX_Posts_UserId`).
- `HasDefaultValue(true)` trên `bool`: EF không phân biệt "chưa gán" với `false` → gán `false` cũng thành `true`. Dùng `bool?` hoặc sentinel nếu cần.

## 6. Quan hệ 1-N, 1-1, N-N

**1-N** — Một `User` có nhiều `Post`; FK `UserId` nằm ở bảng con. Chỉ cần cấu hình **một phía**.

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

**1-1** — Phải chỉ rõ bên nào giữ FK bằng `HasForeignKey<TDependent>`. FK được đặt UNIQUE index.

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

**N-N** — **Skip navigation** (EF 5+): hai bên chỉ có collection, EF tự tạo bảng nối (ví dụ `Post`–`Tag` ở mục 07).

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

**Ví dụ — thêm dữ liệu có quan hệ** (giống `Program.cs` của lab)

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

## 7. Delete behavior

**Là gì** — Quyết định chuyện gì xảy ra với bản ghi con khi xóa cha (hoặc cắt quan hệ). Cấu hình `.OnDelete(DeleteBehavior.X)`. Một giá trị quyết định **hai thứ**: ràng buộc FK mà migration tạo trong DB, và việc EF làm với con **đang được track**.

| `DeleteBehavior` | FK trong DB (migration tạo) | Con đã track, FK bắt buộc | Con đã track, FK tùy chọn | Con **không** track |
|---|---|---|---|---|
| `Cascade` | `ON DELETE CASCADE` | EF xóa con | EF xóa con | DB xóa con |
| `Restrict` | `ON DELETE RESTRICT` (SQL Server: `NO ACTION`) | `InvalidOperationException` | EF gán FK = null | `DbUpdateException` (lỗi FK) |
| `NoAction` | mặc định DB (`NO ACTION`) | `InvalidOperationException` | EF gán FK = null | `DbUpdateException` |
| `SetNull` | `ON DELETE SET NULL` | Không hợp lệ (cột NOT NULL → lỗi khi tạo DB) | EF gán FK = null | DB gán FK = null |
| `ClientSetNull` | mặc định DB (`NO ACTION`) | `InvalidOperationException` | EF gán FK = null | `DbUpdateException` |
| `ClientCascade` | mặc định DB | EF xóa con | EF xóa con | `DbUpdateException` |
| `ClientNoAction` | mặc định DB | `DbUpdateException` | `DbUpdateException` | `DbUpdateException` |

Mặc định: FK bắt buộc → `Cascade`; FK tùy chọn → `ClientSetNull`.

**Ví dụ** — `Users` và `Posts` trước khi `DELETE FROM Users WHERE Id = 1` (con không được track):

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

Lab mục 06: `Post → User` là `Cascade`, migration sinh `onDelete: ReferentialAction.Cascade`.

**Lưu ý**
- Chỉ `Cascade` và `SetNull` làm DB tự xử lý con; các giá trị khác đều để DB chặn.
- `NO ACTION` và `RESTRICT` trong DB gần như giống nhau (đều chặn), chỉ khác thời điểm kiểm tra.
- SQL Server từ chối nhiều đường cascade tới cùng một bảng (*may cause cycles or multiple cascade paths*) → đổi một nhánh sang `Restrict` / `NoAction` / `ClientCascade`, hoặc đổi FK thành tùy chọn.
- Cắt quan hệ (`blog.Posts.Clear()`, `post.User = null`) với FK bắt buộc → EF xóa con mồ côi (*delete orphans*).
- Soft delete: đừng để `ON DELETE CASCADE` trong DB — dễ xóa thật.

## 8. Owned type, value conversion, shadow property, kế thừa

**Owned type (value object)** — Class không có khóa riêng, sống trong entity chủ. `OwnsOne` → các cột nằm chung bảng chủ, tên `Address_City`.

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

EF 8+ có thêm **complex type** (`ComplexProperty`) cho value object thuần — không có identity, so sánh theo giá trị.

**Value conversion** — Chuyển giá trị khi ghi / đọc: enum ↔ string, value object ↔ cột đơn, `List<string>` ↔ chuỗi.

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

**Shadow property** — Cột có trong DB nhưng không có property trong class. Đọc / ghi qua `EF.Property` / `Entry`.

```csharp
modelBuilder.Entity<Post>().Property<DateTime>("UpdatedAt");

var recent = db.Posts.OrderByDescending(p => EF.Property<DateTime>(p, "UpdatedAt"));
db.Entry(post).Property("UpdatedAt").CurrentValue = DateTime.UtcNow;
```

**Kế thừa: TPH, TPT, TPC**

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

## 9. Migrations: cơ chế

**Là gì** — Migration = file C# mô tả thay đổi schema giữa 2 phiên bản model. `migrations add` so **model hiện tại** với **`ModelSnapshot.cs`** (không đọc database), sinh class kế thừa `Migration` có `Up` (áp dụng) và `Down` (hoàn tác). `database update` đọc bảng `__EFMigrationsHistory` để biết migration nào chưa chạy rồi áp tuần tự.

**Sơ đồ**

```mermaid
flowchart LR
    A["Sửa entity / cấu hình"] --> B["dotnet ef migrations add X"]
    B --> C["Migrations/..._X.cs: Up + Down"]
    B --> D["ModelSnapshot.cs cập nhật"]
    C --> E{"Deploy thế nào?"}
    E -->|"dev"| F["dotnet ef database update"]
    E -->|"production, cần review"| G["migrations script -i → DBA review"]
    E -->|"CI/CD"| H["migrations bundle → efbundle"]
    F --> I[("DB + __EFMigrationsHistory")]
    G --> I
    H --> I
```

**Bảng hệ thống**

| Bảng | Nội dung |
|---|---|
| `__EFMigrationsHistory` | `MigrationId`, `ProductVersion` — migration nào đã chạy |
| `__EFMigrationsLock` | (EF 9+, SQLite) bảng khóa để 2 tiến trình không migrate cùng lúc; provider khác dùng cơ chế khóa riêng của DB |

| MigrationId | ProductVersion |
|---|---|
| 20261104030341_InitialCreate | 8.0.33 (migration thật của lab) |
| 20261110090000_AddUserPhone | 8.0.33 (ví dụ) |

**Transaction và khóa khi áp migration**

| Phiên bản | Transaction | Khóa |
|---|---|---|
| EF 8 (lab này) | Mỗi migration một transaction riêng | Không — nhiều instance cùng `Migrate()` có thể tranh nhau |
| EF 9 | Mọi migration pending trong **một** transaction | Khóa toàn DB khi `Migrate()` / `database update` / bundle |
| EF 10 | Quay lại mỗi migration một transaction | Vẫn khóa |

**Lưu ý**
- EF 9+: model còn thay đổi mà chưa có migration → `Migrate()` / `database update` **ném lỗi** (`PendingModelChangesWarning`). Bắt sớm trong CI bằng `migrations has-pending-model-changes` (EF 8+).
- EF 9+: bọc `Migrate()` trong transaction tự mở → lỗi `MigrationsUserTransactionWarning`; để EF tự quản transaction.
- Script SQL chạy ngoài EF nên không có khóa.

→ README [2.C](README.md#c-cơ-chế-vận-hành-của-database-migrations)

## 10. Seeding dữ liệu

| Cách | Cơ chế | Dùng khi |
|---|---|---|
| `HasData` (model seed) | Dữ liệu nằm trong migration (`InsertData`) | Dữ liệu tĩnh: danh mục, role, quốc gia |
| `UseSeeding` / `UseAsyncSeeding` (EF 9+) | Chạy sau `Migrate()` / `EnsureCreated()` (và trong khóa migration) | Dữ liệu cần logic, phụ thuộc môi trường |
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

**Lưu ý**
- `HasData` không dùng được giá trị động (`DateTime.Now`, `Guid.NewGuid()`) — mỗi lần `migrations add` sẽ thấy "thay đổi"; EF 9+ còn ném lỗi pending model changes khi `Migrate()`.
- Đường đồng bộ (`Migrate()`, tool) gọi `UseSeeding`; đường async gọi `UseAsyncSeeding` → nên khai cả hai.

## 11. EnsureCreated và Migrate

| | `EnsureCreated()` | `Migrate()` |
|---|---|---|
| DB chưa có | Tạo DB + toàn bộ bảng từ model | Tạo DB + chạy mọi migration |
| DB đã có | **Không làm gì** (kể cả model đã đổi) | Chạy migration còn pending |
| `__EFMigrationsHistory` | Không tạo | Có |
| Dùng khi | Unit / integration test, lab, prototype | Dev, môi trường thật |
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

**Lưu ý** — Production: ưu tiên `migrations script` (cần review) hoặc `bundle` (tự động) ở bước deploy riêng, không cho app tự `Migrate()`: app không cần quyền DDL, không phải mọi replica cùng migrate, review được SQL, rollback chủ động. EF 9+ có khóa nên `Migrate()` lúc khởi động an toàn hơn, nhưng vẫn là lựa chọn thứ hai.

→ README [4.A](README.md#a-bẫy-lạm-dụng-databaseensurecreated-trên-môi-trường-production)

---

## 12. Cài đặt: package và dotnet-ef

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
| `dotnet ef migrations bundle` | `Bundle-Migration` |

**Lưu ý**
- Các package EF trong một project phải **cùng phiên bản** (8.0.x đi với 8.0.x).
- Thiếu `.Design` ở startup project → `dotnet ef` báo lỗi. Chỉ cài package lõi → không có `ToTable` (cần provider, kéo theo `.Relational`).

## 13. Lab mục 06: User – Post

**Là gì** — Console app: 2 entity POCO `User` (1) – `Post` (N), `User` cấu hình Fluent API ngay trong `OnModelCreating`, `Post` cấu hình bằng `PostConfiguration` + `ApplyConfigurationsFromAssembly`. `Program.cs` xóa và tạo lại DB (`EnsureDeleted` + `EnsureCreated`), thêm User kèm 2 Post trong một `SaveChangesAsync`, đọc lại bằng `Include`.

**Cú pháp — cấu hình `User` (trích `AppDbContext.cs`)**

```csharp
modelBuilder.Entity<User>(entity =>
{
    entity.ToTable("Users");
    entity.HasKey(u => u.Id);
    entity.Property(u => u.Username).IsRequired().HasMaxLength(50);
    entity.Property(u => u.Email).IsRequired().HasMaxLength(150);
    entity.HasIndex(u => u.Email).IsUnique();
    entity.Property(u => u.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");
});
modelBuilder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());
```

**Ví dụ — migration `InitialCreate` EF sinh ra (trích `Migrations/20261104030341_InitialCreate.cs`)**

```csharp
Id = table.Column<int>(type: "INTEGER", nullable: false)
    .Annotation("Sqlite:Autoincrement", true),
Username = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
Email = table.Column<string>(type: "TEXT", maxLength: 150, nullable: false),
CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
// Posts: FK_Posts_Users_UserId, onDelete: ReferentialAction.Cascade
// Index: IX_Posts_UserId (FK, tự sinh), IX_Users_Email (unique)
```

- SQLite không có kiểu `DateTime` / `bool` riêng: `DateTime` → `TEXT`, `bool` → `INTEGER`.
- `maxLength` chỉ là metadata với SQLite (`TEXT` không giới hạn); SQL Server sẽ thành `nvarchar(50)`.

**Lệnh chạy** (từ thư mục gốc repo)

```powershell
dotnet run --project src\06_EFCore_Basics
dotnet ef migrations add InitialCreate --project src\06_EFCore_Basics --startup-project src\06_EFCore_Basics
```

**Lưu ý** — Lab dùng `EnsureCreated` nên thư mục `Migrations/` chỉ để minh họa lệnh; hai cách không trộn trên cùng một DB ([11](#11-ensurecreated-và-migrate)).

→ README [3.C](README.md#c-triển-khai-dbcontext-với-modelbuilder), [3.D](README.md#d-kịch-bản-kiểm-chứng-thực-thi-crud-và-quan-hệ), [3.E](README.md#e-các-lệnh-kiểm-chứng-thực-tế)

## 14. Làm việc với migration

**File migration** — sửa tay được, vd thêm `migrationBuilder.Sql("UPDATE Users SET Phone = '' WHERE Phone IS NULL");` để chuyển dữ liệu.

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

**Rollback và xóa migration**

```mermaid
stateDiagram-v2
    [*] --> Pending: migrations add
    Pending --> Applied: database update
    Applied --> Pending: database update TênTrước
    Pending --> [*]: migrations remove
    Applied --> Applied: DB dùng chung - tạo migration mới để sửa
```

- Chỉ ở máy mình → `database update <TênTrước>` rồi `migrations remove`.
- Đã lên DB dùng chung / production → **không xóa**, tạo migration mới sửa lại.
- `remove` chỉ khôi phục snapshot, **không** sửa code entity — tự xóa property đã thêm.
- Rollback chạy `Down` của mọi migration sau đích → có thể mất dữ liệu (cột bị drop).

**Deploy lên production**

| Cách | Hợp với | Review SQL | Cần SDK + source lúc chạy | Khóa migration (EF 9+) |
|---|---|---|---|---|
| `migrations script` (`-i` idempotent) | DBA duyệt, cần review | Có | Không | Không |
| `migrations bundle` → `efbundle` | Pipeline tự động | Không | Không | Có |
| `dotnet ef database update` | Máy dev, test | Không | Có | Có |
| `Migrate()` lúc khởi động | App đơn giản, chấp nhận đánh đổi | Không | Không | Có |

- Script idempotent tự kiểm tra `__EFMigrationsHistory`, chạy lại an toàn; **SQLite không hỗ trợ** sinh script idempotent.
- Tài khoản deploy có quyền DDL; tài khoản app chỉ đọc / ghi dữ liệu.

**Nhiều project (Clean Architecture)**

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
| `-- --environment Production` | Tham số sau `--` chuyển cho app / factory |

`dotnet ef` lấy `DbContext` theo thứ tự: có `IDesignTimeDbContextFactory<T>` thì dùng luôn (bỏ qua cách khác) → service đăng ký trong `Program.cs` (chạy host builder) → constructor không tham số.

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

**Làm việc nhóm**
- Hai branch cùng tạo migration → **`ModelSnapshot.cs` gần như chắc chắn conflict**. Cách xử lý: lấy code của branch kia, xóa migration của mình (`remove` nếu chưa áp dụng), `migrations add` lại.
- Commit migration cùng với thay đổi entity; không sửa migration đã merge.

**Database-First (scaffold)**

```powershell
dotnet ef dbcontext scaffold "Data Source=app.db" Microsoft.EntityFrameworkCore.Sqlite `
    -o Entities --context-dir Data -c AppDbContext --no-onconfiguring
# Chỉ lấy vài bảng: -t Users -t Posts ; ghi đè: -f
```

→ README [2.C](README.md#c-cơ-chế-vận-hành-của-database-migrations), [5.B](README.md#b-database-migrations--production)

## 15. CRUD cơ bản

**Create**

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

**Read**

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

**Update**

```csharp
var post = await db.Posts.FindAsync(10);
if (post is null) return;
post.Title = "Tiêu đề mới";      // Change Tracker phát hiện khi SaveChanges
await db.SaveChangesAsync();      // UPDATE "Posts" SET "Title" = @p0 WHERE "Id" = @p1
```

Các cách cập nhật khác (`Update()`, `ExecuteUpdateAsync`): [mục 07](../07_EFCore_Advanced/CHEATSHEET.md), [mục 09](../09_Orm_WebApi/CHEATSHEET.md).

**Delete**

```csharp
var post = await db.Posts.FindAsync(10);
if (post is not null)
{
    db.Posts.Remove(post);
    await db.SaveChangesAsync();  // DELETE FROM "Posts" WHERE "Id" = @p0
}

// EF 7+: một lệnh, không cần nạp trước (bỏ qua Change Tracker)
await db.Posts.Where(p => p.Id == 10).ExecuteDeleteAsync();
```

**Lưu ý**
- LINQ chỉ chạy SQL khi **materialize** (`ToListAsync`, `FirstAsync`, `CountAsync`, `foreach`). Trước đó chỉ là `IQueryable` đang dựng (deferred execution).
- `IQueryable` dịch sang SQL chạy ở DB; gọi `AsEnumerable()` / `ToList()` sớm thì phần sau chạy trong bộ nhớ (kéo cả bảng về).
- Trong Web API luôn dùng bản `Async` để không chặn thread.

---

## 16. Chọn cái nào

| Câu hỏi | Chọn A | Chọn B |
|---|---|---|
| EF Core hay Dapper? | EF Core: CRUD, nghiệp vụ nhiều bảng, cần migration | Dapper: query đọc nặng, báo cáo, SQL tay ([mục 09](../09_Orm_WebApi/CHEATSHEET.md)) |
| Code-First hay Database-First? | Code-First: dự án mới, dev quản schema | Database-First: DB legacy, DBA quản |
| Data Annotations hay Fluent API? | Annotations: app nhỏ, validation dùng chung (`[Required]`) | Fluent API: dự án thật, Clean Architecture, cấu hình nâng cao |
| `AddDbContext` / `Factory` / `Pool`? | `AddDbContext`: mặc định theo request | `Factory`: Singleton, job song song · `Pool`: tải cao |
| `EnsureCreated` hay `Migrate`? | `EnsureCreated`: test, lab, prototype | `Migrate` / script / bundle: mọi DB thật |
| Script hay bundle? | Script: cần review, DBA chạy | Bundle: pipeline tự động |
| PK `int` hay `Guid`? | `int`: gọn, index tốt | `Guid`: sinh ở client, nhiều nguồn |
| Enum số hay chuỗi? | Số: gọn, nhanh | Chuỗi: dễ đọc, bền khi thêm giá trị |
| TPH / TPT / TPC? | TPH: nhanh nhất (mặc định) | TPT: chuẩn hóa, JOIN chậm · TPC: không JOIN, Id duy nhất toàn cây |
| `Cascade` hay `Restrict`? | `Cascade`: con vô nghĩa khi thiếu cha (Order → OrderItem) | `Restrict`: không cho xóa cha khi còn con |

| | Data Annotations | Fluent API |
|---|---|---|
| Đặt ở | Trên entity | `OnModelCreating` / `IEntityTypeConfiguration` |
| Entity sạch | Không (phụ thuộc attribute) | Có |
| Độ phủ | Cơ bản | Toàn bộ |
| Ưu tiên | Giữa | Cao nhất |

## 17. Lệnh dotnet ef

| Lệnh | Làm gì |
|---|---|
| `dotnet ef migrations add <Tên>` | Sinh migration + cập nhật snapshot. Chưa đụng DB |
| `dotnet ef migrations add <Tên> -o Data/Migrations` | Đặt thư mục migration |
| `dotnet ef migrations list` | Liệt kê; chưa áp dụng có `(Pending)` |
| `dotnet ef migrations remove` | Xóa migration **cuối** + khôi phục snapshot. Từ chối nếu đã áp dụng |
| `dotnet ef migrations has-pending-model-changes` | Model đổi mà quên tạo migration? (EF 8+, hợp cho CI) |
| `dotnet ef database update` | Áp dụng mọi migration pending |
| `dotnet ef database update <Tên>` | Lên / lùi tới đúng migration đó (rollback = chạy `Down` các migration sau nó) |
| `dotnet ef database update 0` | Rollback hết |
| `dotnet ef database update --connection "<cs>"` | Chạy vào DB khác |
| `dotnet ef database drop -f` | Xóa database |
| `dotnet ef migrations script` | SQL từ đầu tới migration cuối |
| `dotnet ef migrations script <Từ> <Đến>` | SQL cho một khoảng (`Từ` mới hơn `Đến` → script rollback) |
| `dotnet ef migrations script -i -o update.sql` | Script **idempotent** (tự kiểm tra history, chạy lại an toàn; không có cho SQLite) |
| `dotnet ef migrations bundle -o efbundle.exe` | File chạy độc lập để áp migration trong pipeline (`--self-contained -r linux-x64`) |
| `efbundle --connection "<cs>"` / `efbundle <Tên>` | Chạy bundle vào DB chỉ định / tới migration chỉ định |
| `dotnet ef dbcontext info` | Xem provider, DB, connection đang dùng |
| `dotnet ef dbcontext scaffold ...` | Database-First ([14](#14-làm-việc-với-migration)) |

## 18. Bẫy hay gặp

| Triệu chứng | Nguyên nhân | Cách sửa | README |
|---|---|---|---|
| Sửa entity nhưng DB không có cột mới, không có `__EFMigrationsHistory` | Dùng `EnsureCreated` trên DB thật — DB đã có thì bỏ qua | Dùng migration (`database update` / script / bundle) | [4.A](README.md#a-bẫy-lạm-dụng-databaseensurecreated-trên-môi-trường-production) |
| `Migrate()` lỗi "table already exists" | DB tạo bằng `EnsureCreated` rồi mới `Migrate` | Không trộn hai cách; tạo lại DB bằng migration | [4.A](README.md#a-bẫy-lạm-dụng-databaseensurecreated-trên-môi-trường-production) |
| `A second operation was started on this context instance...` | Hai query song song (`Task.WhenAll`) trên một context | Mỗi tác vụ một context (`IDbContextFactory`, scope riêng) | [4.B](README.md#b-bẫy-rò-rỉ-hoặc-chia-sẻ-dbcontext-giữa-nhiều-thread-multithreading-violation) |
| `OnModelCreating` hàng trăm dòng, conflict liên tục | God Context | `IEntityTypeConfiguration<T>` + `ApplyConfigurationsFromAssembly` | [4.C](README.md#c-cấu-hình-onmodelcreating-phình-to-quá-mức-god-context) |
| `dotnet ef` báo thiếu `Microsoft.EntityFrameworkCore.Design` | Chưa cài `.Design` ở startup project | Cài vào project chạy (`--startup-project`) | — |
| Không có method `ToTable` | Chỉ cài package lõi | Cài provider (kéo theo `.Relational`) | — |
| Lỗi khó hiểu khi chạy `dotnet ef` | Package lệch phiên bản (`Sqlite 8.0.x` + `Design 9.0.x`) | Giữ cùng phiên bản | — |
| Snapshot và DB lệch nhau | Xóa file migration bằng tay | `migrations remove`; đã lên DB dùng chung thì tạo migration mới | — |
| Deploy xong DB thiếu cột; EF 9+ `Migrate()` ném `PendingModelChangesWarning` | Quên tạo migration | `migrations has-pending-model-changes` trong CI | — |
| Mọi chuỗi thành `nvarchar(max)` (SQL Server), không index được | Không đặt độ dài | Luôn `HasMaxLength` | — |
| Cảnh báo `decimal`, giá trị bị cắt | Không đặt precision → `(18,2)` | `HasPrecision` | — |
| Xóa cha FK tùy chọn với `Restrict` mà không lỗi, con có FK = null | Con đang được track → EF gán null trước khi xóa | Muốn chặn thật: kiểm tra trong code, hoặc để con không track / FK bắt buộc | — |
| `DbUpdateException` lỗi FK khi xóa cha (`ClientSetNull`) | Con **không** được track, DB `NO ACTION` | `Include` con trước khi xóa, hoặc `SetNull` / `Cascade` | — |
| SQL Server: *may cause cycles or multiple cascade paths* | Nhiều đường cascade tới một bảng | Một nhánh `Restrict` / `NoAction` / `ClientCascade` | — |
| Dữ liệu cũ đổi nghĩa sau khi sửa enum | Enum lưu số, chèn giá trị vào giữa | Thêm ở cuối, hoặc lưu chuỗi | — |
| Mỗi lần `migrations add` sinh `UpdateData` | `HasData` dùng giá trị động | Giá trị cố định, hoặc `UseSeeding` (EF 9+) | — |
| Nhiều instance tranh nhau migrate, app cần quyền DDL | `Migrate()` lúc khởi động ở production | Migrate ở bước deploy riêng (script / bundle) | [5.B](README.md#b-database-migrations--production) |
| EF 9+: `MigrationsUserTransactionWarning` | Bọc `Migrate()` trong transaction tự mở | Bỏ transaction ngoài, EF tự quản | — |
| `dotnet ef migrations script -i` lỗi trên SQLite | SQLite không hỗ trợ script idempotent | Script thường theo khoảng, hoặc bundle | — |

## 19. Câu hỏi phỏng vấn

1. **ORM là gì? EF Core, Dapper, ADO.NET khác nhau thế nào?** ORM ánh xạ class ↔ bảng, dịch LINQ sang SQL, theo dõi thay đổi. ADO.NET tự viết SQL, đọc `DataReader`; Dapper tự viết SQL, tự map object; EF Core có LINQ, tracking, migration nhưng overhead cao hơn. Hai cái dùng chung được. → [1](#1-orm-và-ef-core)
2. **Code-First và Database-First?** Code-First: entity là nguồn sự thật, schema tạo bằng migration. Database-First: schema có sẵn, sinh code bằng `dbcontext scaffold`. → [1](#1-orm-và-ef-core)
3. **`DbContext` nên có lifetime gì? Có thread-safe không?** Không thread-safe; Scoped theo request qua `AddDbContext`. Singleton / job / song song → `IDbContextFactory`; tải cao → `AddDbContextPool`. → [2](#2-dbcontext-và-dbset)
4. **`SaveChanges` làm gì? Vì sao `DbContext` là Unit of Work?** `DetectChanges`, sinh `INSERT / UPDATE / DELETE` cho mọi entity đổi, chạy trong một transaction, xong đưa về `Unchanged`. Gom thay đổi của một phiên, ghi một lần, được hết hoặc không gì; `DbSet<T>` là Repository. → [2](#2-dbcontext-và-dbset)
5. **Conventions, Data Annotations, Fluent API — cái nào thắng?** Fluent API > Annotations > Conventions; `[MaxLength(100)]` + `.HasMaxLength(200)` → 200. Fluent giữ entity sạch và làm được mọi thứ. → [4](#4-data-annotations-và-fluent-api)
6. **`ApplyConfigurationsFromAssembly` dùng khi nào?** Khi cấu hình tách thành nhiều `IEntityTypeConfiguration<T>`: quét assembly bằng reflection, khỏi gọi `ApplyConfiguration` từng dòng. → [4](#4-data-annotations-và-fluent-api)
7. **Cấu hình quan hệ 1-N, 1-1, N-N? N-N có thêm cột?** 1-N: `HasOne().WithMany().HasForeignKey()`. 1-1: `HasForeignKey<TDependent>`, FK unique. N-N: `HasMany().WithMany()` tự tạo bảng nối; có payload → entity nối riêng, khóa ghép. → [6](#6-quan-hệ-1-n-1-1-n-n)
8. **Delete behavior mặc định? `Cascade` / `Restrict` / `SetNull` khác nhau?** FK bắt buộc → `Cascade`, tùy chọn → `ClientSetNull`. `Restrict` / `NoAction` chặn xóa cha khi DB còn con; `SetNull` gán FK null. `ClientSetNull` chỉ gán null cho con đang track, con không track → lỗi FK. → [7](#7-delete-behavior)
9. **Multiple cascade paths trên SQL Server?** SQL Server không cho nhiều đường cascade tới một bảng → đổi một nhánh sang `Restrict` / `NoAction` / `ClientCascade` hoặc làm FK tùy chọn. → [7](#7-delete-behavior)
10. **Migration hoạt động thế nào?** `migrations add` so model với `ModelSnapshot.cs` (không đọc DB), sinh `Up` / `Down`; `database update` đọc `__EFMigrationsHistory` rồi áp phần còn thiếu. Sửa tay được (`migrationBuilder.Sql`). → [9](#9-migrations-cơ-chế)
11. **Migration áp trong transaction thế nào?** EF 8 và EF 10: mỗi migration một transaction; EF 9: tất cả trong một transaction. EF 9+ khóa DB khi migrate và ném lỗi nếu model còn thay đổi chưa có migration. → [9](#9-migrations-cơ-chế)
12. **Rollback migration? Hai người cùng tạo migration?** Máy mình: `database update <TênTrước>` + `migrations remove`. Đã lên DB dùng chung: tạo migration mới. Hai branch → snapshot conflict: lấy code bên kia, `remove`, `add` lại. → [14](#14-làm-việc-với-migration)
13. **`EnsureCreated()` khác `Migrate()`?** `EnsureCreated` tạo từ model khi DB chưa có, không có history, DB đã có thì không làm gì — cho test / lab. `Migrate` áp migration pending. Không trộn: lỗi "table already exists". → [11](#11-ensurecreated-và-migrate)
14. **Deploy migration lên production? Có nên `Migrate()` lúc khởi động?** Script (`-i`) khi cần DBA review, bundle khi pipeline tự động. Tránh `Migrate()` lúc khởi động: app cần quyền DDL, nhiều replica, không review SQL. → [14](#14-làm-việc-với-migration)
15. **`dotnet ef` tạo DbContext ở design time thế nào? Migration ở project khác?** Ưu tiên `IDesignTimeDbContextFactory`, rồi service trong `Program.cs`, rồi constructor rỗng. `--project` (chứa DbContext) + `--startup-project` (có `.Design`). → [14](#14-làm-việc-với-migration)
16. **`Find`, `FirstOrDefault`, `SingleOrDefault` khác nhau?** `Find` theo PK, xem tracker trước; `FirstOrDefault` luôn query, lấy dòng đầu; `SingleOrDefault` lỗi nếu > 1. Kiểm tra tồn tại dùng `AnyAsync`. → [15](#15-crud-cơ-bản)
17. **Deferred execution, `IQueryable` vs `IEnumerable`?** Query chỉ chạy khi materialize; `IQueryable` dịch sang SQL, `IEnumerable` chạy trong bộ nhớ — `ToList()` sớm là kéo cả bảng. → [15](#15-crud-cơ-bản)
18. **Enum số hay chuỗi? Value conversion?** Conversion chuyển giá trị khi ghi / đọc (`HasConversion`). Số: gọn nhưng chèn giữa là hỏng; chuỗi: dễ đọc, bền khi thêm. → [8](#8-owned-type-value-conversion-shadow-property-kế-thừa)
19. **Owned type, complex type là gì?** Value object không khóa riêng sống trong entity chủ: `OwnsOne` chung bảng (`Address_City`), `OwnsMany` bảng riêng, `ToJson()` một cột JSON. EF 8+ có `ComplexProperty`. → [8](#8-owned-type-value-conversion-shadow-property-kế-thừa)
20. **TPH, TPT, TPC?** TPH một bảng + discriminator (nhanh, cột con nullable); TPT mỗi class một bảng, JOIN; TPC mỗi class cụ thể một bảng đủ cột, Id duy nhất toàn cây. → [8](#8-owned-type-value-conversion-shadow-property-kế-thừa)

## 20. Nguồn

- EF Core — tổng quan: https://learn.microsoft.com/en-us/ef/core/
- DbContext: vòng đời, cấu hình, factory, pooling: https://learn.microsoft.com/en-us/ef/core/dbcontext-configuration/ · https://learn.microsoft.com/en-us/ef/core/performance/advanced-performance-topics
- Mô hình: entity, key, index, quan hệ: https://learn.microsoft.com/en-us/ef/core/modeling/ · https://learn.microsoft.com/en-us/ef/core/modeling/relationships
- Cascade delete (bảng `DeleteBehavior`): https://learn.microsoft.com/en-us/ef/core/saving/cascade-delete
- Owned type, value conversion, kế thừa: https://learn.microsoft.com/en-us/ef/core/modeling/owned-entities · https://learn.microsoft.com/en-us/ef/core/modeling/value-conversions · https://learn.microsoft.com/en-us/ef/core/modeling/inheritance
- Migrations: quản lý, áp dụng, nhiều project: https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/ · https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/applying · https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/projects
- Seeding: https://learn.microsoft.com/en-us/ef/core/modeling/data-seeding
- Công cụ `dotnet ef` và design-time DbContext: https://learn.microsoft.com/en-us/ef/core/cli/dotnet · https://learn.microsoft.com/en-us/ef/core/cli/dbcontext-creation
- Thay đổi phá vỡ EF Core 9 (pending model changes, transaction, khóa migration): https://learn.microsoft.com/en-us/ef/core/what-is-new/ef-core-9.0/breaking-changes
- Mã nguồn EF Core: https://github.com/dotnet/efcore
