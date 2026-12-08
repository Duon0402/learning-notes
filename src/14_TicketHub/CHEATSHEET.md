# Project TicketHub — Sổ tay tra cứu (Mục 14)

> Ôn nhanh: lý thuyết ngắn, cú pháp, ví dụ, sơ đồ. Bài học chi tiết và thực hành: [README.md](README.md). Code thật: repo `D:\MyData\MyProjects\TicketHub`.
>
> Phiên bản: .NET 10, EF Core 10 + `Npgsql.EntityFrameworkCore.PostgreSQL` 10.0.3, `EFCore.NamingConventions` 10.0.1, PostgreSQL 18, `Microsoft.AspNetCore.Authentication.JwtBearer` 10.0.14, Identity (OpenIddict) `https://localhost:7026`; buổi 110: FakeGateway (learning-notes mục 17, cổng 5118).

## Mục lục

- [1. Phân tích yêu cầu](#1-phân-tích-yêu-cầu)
- [2. Ranh giới dữ liệu giữa module](#2-ranh-giới-dữ-liệu-giữa-module)
- [3. Solution theo module và nhiều DbContext](#3-solution-theo-module-và-nhiều-dbcontext)
- [4. Ánh xạ entity giàu bằng Fluent API](#4-ánh-xạ-entity-giàu-bằng-fluent-api)
- [5. Optimistic concurrency bằng xmin](#5-optimistic-concurrency-bằng-xmin)
- [6. Thời gian UTC và khóa Guid v7](#6-thời-gian-utc-và-khóa-guid-v7)
- [7. Xác thực bằng JWT từ Identity](#7-xác-thực-bằng-jwt-từ-identity)
- [8. Phân quyền](#8-phân-quyền)
- [9. 401, 403, 404 và IDOR](#9-401-403-404-và-idor)
- [10. Lỗi nghiệp vụ thành ProblemDetails](#10-lỗi-nghiệp-vụ-thành-problemdetails)
- [11. CQRS nhẹ và phân trang](#11-cqrs-nhẹ-và-phân-trang)
- [12. Module giao tiếp: interface và event](#12-module-giao-tiếp-interface-và-event)
- [13. Bus event trong process và handler idempotent](#13-bus-event-trong-process-và-handler-idempotent)
- [14. Giữ vé và chống bán quá](#14-giữ-vé-và-chống-bán-quá)
- [15. Thanh toán: ba kết quả và idempotent](#15-thanh-toán-ba-kết-quả-và-idempotent)
- [16. Bẫy hay gặp](#16-bẫy-hay-gặp)
- [17. Câu hỏi phỏng vấn hay gặp](#17-câu-hỏi-phỏng-vấn-hay-gặp)

---

## 1. Phân tích yêu cầu

### 1.1 Use case và user story

Use case = hệ thống **làm được gì, cho ai** (vẽ phạm vi, chia module). User story = **ai cần gì, vì sao** (giao việc, viết test). Vế **"để…"** quan trọng nhất: nó quyết định giải pháp (giữ vé 10 phút vì mục đích là "kịp thanh toán").

| | Use case | User story |
|---|---|---|
| Trả lời | Hệ thống làm được gì, cho ai | Ai cần gì và vì sao |
| Dạng | "UC-05 Giữ vé — Khách" | "**Là** khách, **tôi muốn** giữ vé vài phút **để** kịp thanh toán mà không bị mua mất" |
| Dùng để | Vẽ phạm vi, chia module | Giao việc, viết test, nói chuyện với người dùng |
| Mức chi tiết | Tên hành động + tác nhân | Một nhu cầu nhỏ, làm xong trong một sprint |

**Cú pháp**

```text
US-xx  Là <vai trò>, tôi muốn <hành động> để <giá trị nhận được>.
```

### 1.2 Tiêu chí chấp nhận (acceptance criteria)

Biến story thành thứ **kiểm tra được**. Mỗi tiêu chí là một tình huống Given / When / Then, có số liệu cụ thể, có cả **đường lỗi**; sau này mỗi tiêu chí thành **một test**.

**Ví dụ** (US-05 Giữ vé)

```gherkin
Given hạng vé VIP còn 5 vé
When  khách giữ 2 vé
Then  đơn ở trạng thái Pending, hết hạn sau 10 phút, VIP còn 3 vé

Given hạng vé VIP còn 1 vé
When  khách giữ 2 vé
Then  bị từ chối "Only 1 tickets left", số vé không đổi

Given sự kiện đã bị hủy
When  khách giữ vé
Then  bị từ chối
```

| Tiêu chí tồi | Tiêu chí tốt |
|---|---|
| "Giữ vé hoạt động đúng" | "Còn 5, giữ 2 → còn 3" |
| "Hiển thị nhanh" | "Danh sách trả về trong < 300 ms với 10.000 sự kiện" |
| Chỉ đường thành công | Có giữ quá số còn, sự kiện đã hủy, giữ quá 4 vé |

### 1.3 Phạm vi MVP

Ghi rõ **trong / ngoài phạm vi** ngay từ đầu để chặn phình tính năng (sơ đồ ghế, mã giảm giá, hoàn vé → ngoài MVP). Thêm tính năng = sửa tài liệu + ghi lý do.

### 1.4 ERD — ký hiệu chân quạ (Mermaid)

| Ký hiệu | Nghĩa |
|---|---|
| `\|\|--\|\|` | một — đúng một |
| `\|\|--o\|` | một — không hoặc một |
| `\|\|--\|{` | một — **một hoặc nhiều** |
| `\|\|--o{` | một — **không hoặc nhiều** |

Đọc trái sang phải: `ORDERS ||--|{ ORDER_ITEMS` = "một đơn gồm một hoặc nhiều dòng; mỗi dòng thuộc đúng một đơn".

```mermaid
erDiagram
    ORGANIZERS ||--o{ EVENTS : "tạo"
    EVENTS ||--|{ TICKET_TYPES : "có"
    TICKET_INVENTORY ||--o{ ORDER_ITEMS : "được giữ trong"
    ORDERS ||--|{ ORDER_ITEMS : "gồm"
    ORDERS ||--o{ PAYMENTS : "thanh toán bằng"
    EVENTS {
        uuid id PK
        text title
        timestamptz starts_at
        text status
        text organizer_id
    }
    ORDER_ITEMS {
        uuid id PK
        uuid order_id FK
        uuid ticket_type_id "không FK - khác module"
        text ticket_type_name "snapshot"
        numeric unit_price "snapshot"
    }
```

### 1.5 Vòng đời đơn (state machine)

Vẽ vòng đời trước khi code: thấy mọi lối ra của `Pending` (không quên trả vé), biết chuyển nào **không hợp lệ** → thành quy tắc trong Domain (`Order.Confirm()` ném `DomainException` nếu không còn `Pending`).

```mermaid
stateDiagram-v2
    [*] --> Pending: giữ vé
    Pending --> Confirmed: thanh toán thành công
    Pending --> PaymentFailed: thanh toán lỗi
    Pending --> Expired: quá 10 phút
    Pending --> Cancelled: sự kiện bị hủy
    Confirmed --> [*]
    PaymentFailed --> [*]
    Expired --> [*]
    Cancelled --> [*]
```

Mọi trạng thái kết thúc trừ `Confirmed` đều **nhả vé** về `ticket_inventory`.

```csharp
public void Confirm(DateTime now)
{
    EnsurePending();                 // không Pending → DomainException
    if (now >= ExpiresAt)
    {
        throw new DomainException("Order has expired");
    }

    Status = OrderStatus.Confirmed;
}
```

---

## 2. Ranh giới dữ liệu giữa module

### 2.1 Ai sở hữu dữ liệu

Nguyên tắc: **module nào thay đổi dữ liệu theo nghiệp vụ của mình thì sở hữu nó** — chia theo nghiệp vụ, không theo bảng.

| Dữ liệu | Ai thay đổi | Thuộc module |
|---|---|---|
| Sự kiện, hạng vé, số **phát hành** | Ban tổ chức | Events |
| Số vé **đang giữ / đã bán** (`ticket_inventory`) | Mỗi lần giữ, nhả, bán vé | **Booking** |
| Đơn, dòng đơn | Khách đặt vé | Booking |
| Thanh toán | Cổng thanh toán | Payment |

Để tồn kho ở Events thì giữ vé phải sửa bảng Events **và** tạo đơn ở Booking → một thao tác chạm hai module, không còn một transaction gọn (tách service thành transaction phân tán).

### 2.2 Ba kỹ thuật giữ ranh giới

| Kỹ thuật | Cách làm | Lợi ích |
|---|---|---|
| Tham chiếu bằng **Id** | `order_items.ticket_type_id` không có FOREIGN KEY | Schema tách được sang database khác |
| **Snapshot** lúc đặt | `order_items` lưu `ticket_type_name`, `unit_price` | Events đổi giá không làm sai đơn cũ; xem đơn không cần gọi Events |
| Giao tiếp qua **Contracts / event** | Events phát `TicketTypeCreated` → Booking tạo dòng tồn kho | Không module nào ghi vào bảng của module khác |

```mermaid
flowchart LR
    subgraph EV["Module Events - schema events"]
        E1["events"]
        E2["ticket_types"]
    end
    subgraph BK["Module Booking - schema booking"]
        B1["ticket_inventory"]
        B2["orders"]
        B3["order_items"]
    end
    E1 --> E2
    B2 --> B3
    E2 -. "TicketTypeCreated" .-> B1
    B3 -. "ticket_type_id, không FK" .-> E2
```

Nét liền = khóa ngoại **trong** module; nét đứt = chỉ Id / event, không ràng buộc database.

---

## 3. Solution theo module và nhiều DbContext

### 3.1 Cấu trúc solution

```text
src/
├─ TicketHub.Api                     composition root: AddEventsModule() ... /health
├─ Shared/TicketHub.SharedKernel     DomainException
└─ Modules/
   ├─ Events/   Domain · Application · Infrastructure · Contracts
   ├─ Booking/  Domain · Application · Infrastructure · Contracts
   ├─ Payment/  TicketHub.Payment (Domain + Persistence) · Contracts
   └─ Notification/ TicketHub.Notification
```

```mermaid
flowchart LR
    Api["TicketHub.Api"] --> EInf["Events.Infrastructure"]
    Api --> BInf["Booking.Infrastructure"]
    EInf --> EApp["Events.Application"]
    EApp --> EDom["Events.Domain"]
    BInf --> BApp["Booking.Application"]
    BApp --> BDom["Booking.Domain"]
    BApp --> ECon["Events.Contracts"]
    EDom --> SK["SharedKernel"]
    BDom --> SK
```

Mỗi module có **một hàm đăng ký** ở Infrastructure → `Program.cs` không biết bên trong module có DbContext, repository gì.

```csharp
builder.Services
    .AddEventsModule(connectionString)
    .AddBookingModule(connectionString)
    .AddPaymentModule(connectionString);
```

### 3.2 Một database, mỗi module một schema

| | Events | Booking | Payment |
|---|---|---|---|
| DbContext | `EventsDbContext` | `BookingDbContext` | `PaymentDbContext` |
| Schema | `events` | `booking` | `payment` |
| Bảng lịch sử migration | `events.__ef_migrations_history` | `booking.__ef_migrations_history` | `payment.__ef_migrations_history` |
| Project chứa migration | `src/Modules/Events/TicketHub.Events.Infrastructure` | `src/Modules/Booking/TicketHub.Booking.Infrastructure` | `src/Modules/Payment/TicketHub.Payment` |

**Cú pháp**

```csharp
services.AddDbContext<EventsDbContext>(options => options
    .UseNpgsql(connectionString, npgsql =>
        npgsql.MigrationsHistoryTable("__ef_migrations_history", EventsDbContext.Schema))
    .UseSnakeCaseNamingConvention());          // TicketTypeId → ticket_type_id

public class EventsDbContext(DbContextOptions<EventsDbContext> options) : DbContext(options)
{
    public const string Schema = "events";
    public DbSet<Event> Events => Set<Event>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(EventsDbContext).Assembly);
    }
}
```

- Không đổi bảng lịch sử → cả 3 context ghi chung `public.__EFMigrationsHistory`, lịch sử các module trộn lẫn.
- DbContext riêng → Booking không có `DbSet<Event>`, không join chéo được — ranh giới do code giữ.
- DbContext chính là **Unit of Work**: `SaveChangesAsync` lưu mọi thay đổi trong một transaction.

### 3.3 Lệnh migration (nhiều context)

```powershell
dotnet ef migrations add InitialBooking --project src/Modules/Booking/TicketHub.Booking.Infrastructure --startup-project src/TicketHub.Api --context BookingDbContext --output-dir Persistence/Migrations
dotnet ef database update --project src/Modules/Booking/TicketHub.Booking.Infrastructure --startup-project src/TicketHub.Api --context BookingDbContext
dotnet ef migrations remove --project src/Modules/Booking/TicketHub.Booking.Infrastructure --startup-project src/TicketHub.Api --context BookingDbContext
dotnet ef migrations script --project src/Modules/Booking/TicketHub.Booking.Infrastructure --startup-project src/TicketHub.Api --context BookingDbContext --idempotent
```

| Tham số | Ý nghĩa | Thiếu thì |
|---|---|---|
| `--project` | Nơi chứa DbContext / migration | Tìm sai project |
| `--startup-project` | Nơi có connection string + package `Microsoft.EntityFrameworkCore.Design` | Không đọc được cấu hình |
| `--context` | Chọn DbContext | `More than one DbContext was found` |
| `--output-dir` | Thư mục migration | Mặc định `Migrations/` |

Kiểm tra trong database:

```powershell
docker exec tickethub-db psql -U postgres -d tickethub -c "\dt booking.*"
docker exec tickethub-db psql -U postgres -d tickethub -c "\d booking.ticket_inventory"
```

### 3.4 Health check theo DbContext

```csharp
builder.Services.AddHealthChecks()
    .AddDbContextCheck<EventsDbContext>("events-db")
    .AddDbContextCheck<BookingDbContext>("booking-db");
app.MapHealthChecks("/health");     // DB tắt → 503 Unhealthy, bật lại → 200 Healthy
```

---

## 4. Ánh xạ entity giàu bằng Fluent API

### 4.1 EF Core đọc / ghi entity có private setter thế nào

Entity giàu (mục 13) chỉ đổi trạng thái qua method. EF Core **không gọi method** mà dùng reflection → `private` chặn code của mình, không chặn EF.

| Kỹ thuật trong Domain | EF Core xử lý |
|---|---|
| `private Event() { }` | Dùng constructor không tham số (kể cả private) để tạo object khi đọc |
| `public string Title { get; private set; }` | Ghi qua private setter |
| `List<TicketType> _ticketTypes` + `IReadOnlyList<TicketType> TicketTypes => _ticketTypes` | Tự tìm backing field `_ticketTypes` theo quy ước tên |
| `internal TicketType(...)` | Chỉ `Event.AddTicketType` tạo được → quy tắc "chỉ thêm khi Draft" không bị bỏ qua |
| Enum `Status` | `HasConversion<string>()` → lưu `"Published"` thay vì `1` |
| `decimal Price` | `HasPrecision(12, 2)` → `numeric(12,2)` |
| Property tính toán `Available` | `Ignore(t => t.Available)` |
| Khóa không tên `Id` / `<Tên>Id` | Bắt buộc `HasKey(...)` |
| Bảng con không có `DbSet` | `ToTable("order_items")` (không thì tên class số ít `order_item`) |

### 4.2 Configuration mẫu

```csharp
public class EventConfiguration : IEntityTypeConfiguration<Event>
{
    public void Configure(EntityTypeBuilder<Event> builder)
    {
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();          // Guid sinh trong code
        builder.Property(e => e.Title).HasMaxLength(200).IsRequired();
        builder.Property(e => e.Status).HasConversion<string>().HasMaxLength(20);
        builder.HasMany(e => e.TicketTypes)
            .WithOne()
            .HasForeignKey(t => t.EventId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(e => new { e.Status, e.StartsAt });
    }
}
```

```csharp
// OrderItemConfiguration — trỏ sang module khác: chỉ index, KHÔNG FK
builder.ToTable("order_items");
builder.Property(i => i.TicketTypeName).HasMaxLength(100).IsRequired();
builder.Property(i => i.UnitPrice).HasPrecision(12, 2);
builder.HasIndex(i => i.TicketTypeId);
```

Configuration viết ở **Infrastructure** → Domain không tham chiếu package EF.

### 4.3 Kiểu .NET ↔ PostgreSQL (Npgsql)

| .NET | PostgreSQL |
|---|---|
| `Guid` | `uuid` |
| `string` + `HasMaxLength(200)` | `character varying(200)` |
| `string` không giới hạn | `text` |
| `decimal` + `HasPrecision(12, 2)` | `numeric(12,2)` |
| `DateTime` (UTC) | `timestamp with time zone` |
| `bool` | `boolean` |
| `uint` + `IsRowVersion()` | cột hệ thống `xmin` (không tạo cột mới) |

---

## 5. Optimistic concurrency bằng xmin

### 5.1 Optimistic và pessimistic

| | Optimistic | Pessimistic |
|---|---|---|
| Cách | Không khóa khi đọc; khi lưu kiểm "đã ai sửa chưa" | Khóa dòng khi đọc (`SELECT ... FOR UPDATE`) |
| Xung đột | Người sau nhận lỗi, đọc lại, thử lại | Người sau **chờ** |
| Hợp khi | Xung đột hiếm, request ngắn | Xung đột thường xuyên, không muốn thử lại |
| EF Core | Concurrency token / row version | SQL thô |

### 5.2 `xmin` trong PostgreSQL

`xmin` là **cột hệ thống** có trên mọi bảng, đổi giá trị mỗi khi dòng được cập nhật → dùng làm row version mà không cần thêm cột.

**Cú pháp**

```csharp
// Domain
public uint Version { get; private set; }

// TicketInventoryConfiguration
builder.HasKey(t => t.TicketTypeId);
builder.Property(t => t.TicketTypeId).ValueGeneratedNever();
builder.Ignore(t => t.Available);
builder.Property(t => t.Version).IsRowVersion();    // ánh xạ xmin
```

**Ví dụ** — xem `xmin` đổi sau mỗi `UPDATE`:

```sql
select xmin, * from inv;                 -- xmin = 905, reserved = 0
update inv set reserved = 5 where id = 1;
select xmin, * from inv;                 -- xmin = 906, reserved = 5
```

### 5.3 Hai request giữ vé cùng lúc

```mermaid
sequenceDiagram
    participant A as Request A
    participant B as Request B
    participant DB as PostgreSQL
    A->>DB: SELECT inventory - xmin 779, còn 5
    B->>DB: SELECT inventory - xmin 779, còn 5
    A->>DB: UPDATE ... WHERE ticket_type_id = X AND xmin = 779
    DB-->>A: 1 dòng - OK, xmin đổi
    B->>DB: UPDATE ... WHERE ticket_type_id = X AND xmin = 779
    DB-->>B: 0 dòng
    Note over B: DbUpdateConcurrencyException - không bán quá
```

### 5.4 Xử lý `DbUpdateConcurrencyException`

Không bắt → 500. Đúng: đọc lại và thử lại vài lần; hết lượt thì trả **409**.

```csharp
for (var attempt = 1; ; attempt++)
{
    try
    {
        var inventory = await db.Inventory.SingleAsync(i => i.TicketTypeId == ticketTypeId, ct);
        inventory.Reserve(quantity);              // không đủ vé → DomainException → 400
        await db.SaveChangesAsync(ct);
        return;
    }
    catch (DbUpdateConcurrencyException) when (attempt < 3)
    {
        db.ChangeTracker.Clear();                 // bỏ entity cũ, vòng sau đọc lại
    }
}
```

Lựa chọn khác cho tồn kho: một câu `UPDATE` nguyên tử có điều kiện — `UPDATE ... SET reserved = reserved + 2 WHERE ticket_type_id = X AND quantity - reserved - sold >= 2` (0 dòng = hết vé).

---

## 6. Thời gian UTC và khóa Guid v7

### 6.1 `timestamptz` chỉ nhận UTC

| PostgreSQL | Lưu gì | .NET (Npgsql 6+) |
|---|---|---|
| `timestamp with time zone` (`timestamptz`) | Một **thời điểm** tuyệt đối, lưu UTC | `DateTime` **Kind = Utc** (mặc định của EF) |
| `timestamp without time zone` | Ngày giờ "trên lịch", không múi giờ | `DateTime` Kind = Unspecified / Local |

- Ghi `DateTime.Now` (Kind = Local) vào `timestamptz` → lỗi **lúc lưu**: `Cannot write DateTime with Kind=Local to PostgreSQL type 'timestamp with time zone', only UTC is supported`.
- Dùng `DateTime.UtcNow`, tốt hơn là `TimeProvider` (test được); giờ Việt Nam là việc của client.

```csharp
public class EventQueries(EventsDbContext db, TimeProvider time)
{
    // ...
    var now = time.GetUtcNow().UtcDateTime;
}
services.TryAddSingleton(TimeProvider.System);     // test thay bằng FakeTimeProvider
```

```sql
select now(), now() at time zone 'Asia/Ho_Chi_Minh';
-- 2026-11-12 03:32:26+00 | 2026-11-12 10:32:26
```

### 6.2 Khóa Guid sinh trong code

| Loại khóa | Ưu | Nhược |
|---|---|---|
| `int` identity (DB sinh) | Nhỏ, có thứ tự | Phải `INSERT` mới có Id; dễ đoán (dò Id) |
| `Guid.NewGuid()` (v4) | Sinh ở code, không đoán được | Ngẫu nhiên → chèn rải rác B-tree, index phân mảnh |
| `Guid.CreateVersion7()` (.NET 9+) | Sinh ở code, **tăng theo thời gian** → chèn cuối index | 16 byte; lộ thời điểm tạo |

```csharp
return new Event { Id = Guid.CreateVersion7(), /* ... */ };
builder.Property(e => e.Id).ValueGeneratedNever();   // BẮT BUỘC khi Id sinh trong code
```

Thiếu `ValueGeneratedNever()`: EF coi khóa Guid là "database sinh" → entity con mới thêm vào aggregate **đã lưu** đã có khóa → tưởng đã tồn tại → `UPDATE` 0 dòng → `DbUpdateConcurrencyException` (lỗi gây hiểu nhầm). PostgreSQL 18 cũng có hàm `uuidv7()` nếu muốn DB sinh.

---

## 7. Xác thực bằng JWT từ Identity

### 7.1 JWT là gì

JWT = `header.payload.signature`, mỗi phần base64url. **Không mã hóa** — ai cũng đọc được (jwt.io), chỉ **ký** để chống sửa. Không đặt dữ liệu bí mật vào token.

```json
{ "alg": "RS256", "kid": "...", "typ": "at+jwt" }
```

```json
{
  "iss": "https://localhost:7026/",
  "aud": "tickethub-api",
  "sub": "tickethub-tests",
  "scope": "tickethub.api",
  "client_id": "tickethub-tests",
  "exp": 1794200000,
  "iat": 1794199100,
  "jti": "..."
}
```

| Claim | Ý nghĩa | Ví von vé máy bay |
|---|---|---|
| `iss` | Ai phát hành (Identity) | Hãng bay |
| `aud` | Token **dành cho** API nào | Chuyến bay |
| `sub` | Người dùng / client | Hành khách |
| `exp`, `iat` | Hết hạn, thời điểm cấp | Ngày bay |
| `scope` | Quyền client xin (một **chuỗi** cách nhau dấu cách) | Hạng vé |
| chữ ký | Ký bằng private key của Identity | Con dấu chống giả |

Access token của Identity **không có** `role`, `email` → role lưu DB của app, email lấy từ `/connect/userinfo`.

### 7.2 JwtBearer kiểm token thế nào

Không gọi Identity mỗi request: lần đầu tải discovery + bộ khóa công khai (JWKS) rồi **cache**, sau đó kiểm **cục bộ** chữ ký, `iss`, `aud`, `exp`.

```mermaid
sequenceDiagram
    participant C as Client
    participant I as Identity
    participant A as TicketHub API
    C->>I: POST /connect/token
    I-->>C: access token - JWT ký RS256
    C->>A: GET /api/organizer/events + Authorization Bearer
    A->>I: lần đầu - GET /.well-known/openid-configuration
    A->>I: lần đầu - GET jwks_uri - khóa công khai, cache
    Note over A: kiểm chữ ký, iss, aud, exp - không gọi Identity
    A-->>C: 200 / 401 / 403
```

Hệ quả: nhanh, Identity sập vẫn kiểm được token đã cấp; nhưng token **không thu hồi được** tới khi hết hạn → access token sống ngắn (15 phút).

### 7.3 Cấu hình

```csharp
services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.Authority = configuration["Identity:Authority"];   // https://localhost:7026/
        options.Audience = configuration["Identity:Audience"];     // tickethub-api
        options.MapInboundClaims = false;                          // giữ nguyên "sub"
        options.TokenValidationParameters.NameClaimType = "sub";
    });

app.UseAuthentication();
app.UseAuthorization();
```

| Cấu hình | Thiếu / sai thì |
|---|---|
| `Authority` | 401, header `WWW-Authenticate: Bearer error="invalid_token", error_description="The issuer '…' is invalid"` |
| `Audience` | Token Identity cấp cho API **khác** (cùng issuer) cũng gọi được API này |
| `MapInboundClaims = false` | `sub` bị đổi tên thành `http://schemas.xmlsoap.org/ws/2005/05/identity/claims/nameidentifier` → `FindFirst("sub")` trả `null` |

### 7.4 Đọc claim trong endpoint

```csharp
public static string GetSub(this ClaimsPrincipal user) =>
    user.FindFirst("sub")?.Value
        ?? throw new InvalidOperationException("Authenticated user has no 'sub' claim");

organizer.MapGet("/", async (HttpContext http, IEventQueries queries, CancellationToken ct) =>
    Results.Ok(await queries.GetByOrganizerAsync(http.User.GetSub(), ct)));
```

Lấy token test: `.\scripts\get-test-token.ps1` (client credentials) rồi soi trên jwt.io.

---

## 8. Phân quyền

### 8.1 Xác thực và phân quyền

| | Authentication (xác thực) | Authorization (phân quyền) |
|---|---|---|
| Trả lời | **Bạn là ai?** | **Bạn được làm gì?** |
| Ai lo | Identity cấp token, JwtBearer kiểm | App, bằng dữ liệu của app |
| Middleware | `UseAuthentication()` | `UseAuthorization()` |
| Thất bại | **401** | **403** |

Vì sao role nằm ở DB của app chứ không ở token: role là của từng app (ban tổ chức chỉ có nghĩa với TicketHub); cấp / gỡ quyền **có hiệu lực ngay**, role trong token phải chờ token hết hạn. Cái giá: mỗi request một truy vấn → cache, nhớ xóa cache khi đổi quyền.

### 8.2 Các kiểu policy

| Kiểu | Cú pháp | Khi nào |
|---|---|---|
| Đã đăng nhập | `RequireAuthenticatedUser()` | Mọi endpoint cần token |
| Role | `RequireRole("admin")` | Token có claim role |
| Claim | `RequireClaim("client_id", "tickethub-tests")` | Claim có giá trị cụ thể |
| Assertion | `RequireAssertion(ctx => ...)` | Điều kiện ngắn, không cần DI |
| Requirement + handler | `AddRequirements(new OrganizerRequirement())` | Cần DB / service |
| Resource-based | `IAuthorizationService.AuthorizeAsync(user, resource, requirement)` | Quyết định theo **bản ghi cụ thể** |

```csharp
services.AddAuthorizationBuilder()
    .AddPolicy(AuthPolicies.ApiScope, policy => policy
        .RequireAuthenticatedUser()
        .RequireAssertion(context => context.User.FindFirst("scope")?.Value
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Contains(AuthPolicies.ApiScope) == true))
    .AddPolicy(AuthPolicies.Organizer, policy => policy
        .RequireAuthenticatedUser()
        .AddRequirements(new OrganizerRequirement()));
services.AddScoped<IAuthorizationHandler, OrganizerRequirementHandler>();   // Scoped vì dùng DbContext
```

`HasClaim("scope", "tickethub.api")` **sai** khi token có `"scope": "openid profile tickethub.api"` — so nguyên chuỗi.

### 8.3 Gắn policy vào endpoint

```csharp
var organizer = app.MapGroup("/api/organizer/events")
    .RequireAuthorization(AuthPolicies.ApiScope, AuthPolicies.Organizer);   // phải đạt CẢ HAI

app.MapGet("/", () => "TicketHub API").AllowAnonymous();

[Authorize(Policy = "organizer")]          // controller / action
public class OrganizerController : ControllerBase { }
```

Mặc định "đóng hết, mở từng chỗ" bằng fallback policy (endpoint không khai báo gì cũng cần đăng nhập):

```csharp
services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
```

### 8.4 Requirement + handler tự viết

```csharp
public class OrganizerRequirement : IAuthorizationRequirement;

public class OrganizerRequirementHandler(IOrganizerDirectory organizers) : AuthorizationHandler<OrganizerRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, OrganizerRequirement requirement)
    {
        var identitySub = context.User.FindFirst("sub")?.Value;
        if (identitySub is null)
        {
            return;
        }

        if (await organizers.IsOrganizerAsync(identitySub, CancellationToken.None))
        {
            context.Succeed(requirement);
        }
    }
}
```

Không cần `Fail()`: requirement không được `Succeed` = không đạt (**deny by default**). `Fail()` chỉ dùng khi muốn chặn cứng dù handler khác đã `Succeed`.

```mermaid
flowchart LR
    R["Request + JWT"] --> AU["UseAuthentication: kiểm token, tạo User"]
    AU --> AZ["UseAuthorization: chạy policy"]
    AZ --> P1["ApiScope: scope có tickethub.api?"]
    AZ --> P2["Organizer: sub có trong events.organizers?"]
    P1 --> OK{"Đạt hết?"}
    P2 --> OK
    OK -- "có" --> EP["Endpoint"]
    OK -- "không" --> F["403"]
```

### 8.5 Resource-based authorization

Khi quyền phụ thuộc **bản ghi** (chủ sự kiện), dùng handler có tham số resource và gọi `IAuthorizationService` sau khi nạp bản ghi:

```csharp
public class EventOwnerHandler : AuthorizationHandler<EventOwnerRequirement, Event>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, EventOwnerRequirement requirement, Event resource)
    {
        if (context.User.FindFirst("sub")?.Value == resource.OrganizerId)
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}

var result = await authorizationService.AuthorizeAsync(http.User, @event, new EventOwnerRequirement());
return result.Succeeded ? Results.NoContent() : Results.NotFound();
```

TicketHub làm gọn hơn: kiểm chủ sở hữu ngay trong service (`GetOwnedAsync`, mục 9).

---

## 9. 401, 403, 404 và IDOR

### 9.1 Ba tầng kiểm tra

```mermaid
flowchart TD
    A["Request"] --> B{"Token hợp lệ?"}
    B -- "không" --> C["401 Unauthorized - không biết bạn là ai"]
    B -- "có" --> D{"Đủ scope và là ban tổ chức?"}
    D -- "không" --> E["403 Forbidden - biết bạn, không cho"]
    D -- "có" --> F{"Sự kiện này của bạn?"}
    F -- "không hoặc không tồn tại" --> G["404 Not Found"]
    F -- "có" --> H["200 / 204"]
```

| Code | Khi nào |
|---|---|
| **401** | Thiếu token, sai chữ ký, hết hạn, sai issuer / audience |
| **403** | Đã xác thực nhưng thiếu scope, chưa có trong `events.organizers` |
| **404** | Không tồn tại **hoặc** không phải của bạn |

### 9.2 IDOR (Broken Object Level Authorization)

**IDOR** = có quyền với loại tài nguyên nhưng sửa được **bản ghi của người khác** bằng cách đổi Id trong URL (OWASP API Security #1). Role không đủ: "là ban tổ chức" chỉ cho biết bạn được tạo sự kiện, chưa nói sự kiện **này** của ai.

```csharp
private async Task<Event?> GetOwnedAsync(string organizerSub, Guid eventId, CancellationToken cancellationToken)
{
    var @event = await _events.GetAsync(eventId, cancellationToken);
    if (@event is null || @event.OrganizerId != organizerSub)
    {
        return null;            // "không tồn tại" và "không phải của bạn" CÙNG một nhánh
    }

    return @event;
}

organizer.MapPut("/{id:guid}", async (Guid id, UpdateEventRequest request, HttpContext http, OrganizerEventService service, CancellationToken ct) =>
    await service.UpdateAsync(http.User.GetSub(), id, request, ct) ? Results.NoContent() : Results.NotFound());
```

**404 thay vì 403**: 403 ngầm nói "Id này có thật" → kẻ tấn công dò Id hàng loạt (enumeration). GitHub cũng trả 404 cho repo private của người khác. Phía đọc làm tương tự: bản nháp chỉ chủ xem được.

```csharp
db.Events.AsNoTracking()
    .Where(e => e.Id == id && (e.Status != EventStatus.Draft || e.OrganizerId == viewerSub))
```

---

## 10. Lỗi nghiệp vụ thành ProblemDetails

### 10.1 `IExceptionHandler` (.NET 8+)

Không bắt `DomainException` → 500, client không biết sai gì. Đăng ký handler đổi exception thành **ProblemDetails** (RFC 9457, `application/problem+json`).

```csharp
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<DomainExceptionHandler>();
app.UseExceptionHandler();
app.UseStatusCodePages();       // 401/403/404 không body → ProblemDetails
```

```csharp
public class DomainExceptionHandler(IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var (status, title) = exception switch
        {
            DomainException => (StatusCodes.Status400BadRequest, "Business rule violated"),
            DbUpdateConcurrencyException => (StatusCodes.Status409Conflict, "The data was changed by someone else, please retry"),
            _ => (0, string.Empty)
        };
        if (status == 0)
        {
            return false;       // handler sau / mặc định 500
        }

        httpContext.Response.StatusCode = status;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = { Status = status, Title = title, Detail = exception.Message }
        });
    }
}
```

**Ví dụ** — response (`TypedResults.Problem(title: "Not enough tickets", detail: "Only 3 left", statusCode: 409)` cho ra cùng dạng):

```http
HTTP/1.1 409 Conflict
Content-Type: application/problem+json

{"type":"https://tools.ietf.org/html/rfc9110#section-15.5.10","title":"Not enough tickets","status":409,"detail":"Only 3 left","traceId":"00-54bdf228...-82a89c35...-00"}
```

### 10.2 Bảng chọn status code

| Tình huống | Code |
|---|---|
| Dữ liệu sai định dạng / thiếu field | 400 |
| Vi phạm quy tắc nghiệp vụ (`DomainException`) | 400 (hoặc 409 / 422 tùy quy ước nhóm) |
| Thiếu / sai token | 401 |
| Không đủ quyền | 403 |
| Không tồn tại / không phải của bạn | 404 |
| Xung đột concurrency, trùng dữ liệu | 409 |
| Lỗi không lường trước | 500 (không lộ stack trace) |

---

## 11. CQRS nhẹ và phân trang

### 11.1 Tách đường ghi và đường đọc

| | Ghi (command) | Đọc (query) |
|---|---|---|
| Lớp | `OrganizerEventService` → `IEventRepository` → entity `Event` | `IEventQueries` → `EventQueries` |
| Cách | Nạp aggregate, gọi method Domain, `SaveChanges` một lần | `AsNoTracking()` + `Select` thẳng ra DTO |
| Vì sao | Cần quy tắc nghiệp vụ, change tracking | Chỉ hiển thị: SQL lấy đúng cột, không tốn tracking |

CQRS mức nhẹ nhất: cùng database, chưa cần MediatR hay database đọc riêng.

```mermaid
flowchart LR
    W["POST / PUT"] --> S["OrganizerEventService"]
    S --> RP["IEventRepository"]
    RP --> AG["Aggregate Event - quy tắc"]
    AG --> DB[("PostgreSQL")]
    Q["GET"] --> QS["IEventQueries"]
    QS -- "AsNoTracking + Select DTO" --> DB
```

### 11.2 Phân trang offset

Thứ tự: **lọc → sắp xếp → phân trang → `Select` DTO**. Không tin input client: kẹp `page`, `pageSize` rồi **dùng biến đã kẹp**. `ORDER BY` kết thúc bằng cột duy nhất.

```csharp
public static (int Page, int PageSize) Normalize(EventListQuery query)
    => (Math.Max(query.Page, 1), Math.Clamp(query.PageSize, 1, MaxPageSize));

var (page, pageSize) = Normalize(query);
var totalCount = await events.CountAsync(ct);
var items = await events
    .OrderBy(e => e.StartsAt)
    .ThenBy(e => e.Id)                       // cột duy nhất → thứ tự ổn định giữa các trang
    .Skip((page - 1) * pageSize)
    .Take(pageSize)
    .Select(e => new EventSummaryDto(e.Id, e.Title, e.Venue, e.StartsAt, e.Status.ToString(),
        e.TicketTypes.Min(t => (decimal?)t.Price)))
    .ToListAsync(ct);
return new PagedResult<EventSummaryDto>(items, page, pageSize, totalCount);
```

`Min(t => (decimal?)t.Price)`: ép nullable để sự kiện chưa có hạng vé trả `null` thay vì lỗi.

### 11.3 Offset và keyset (cursor)

| | Offset (`Skip/Take`) | Keyset |
|---|---|---|
| SQL | `ORDER BY starts_at, id LIMIT 20 OFFSET 40` | `WHERE (starts_at, id) > (@lastStartsAt, @lastId) ORDER BY starts_at, id LIMIT 20` |
| Nhảy tới trang N | Được | Không (chỉ "trang sau") |
| Trang sâu | Chậm dần (DB vẫn đọc rồi bỏ N dòng) | Ổn định nhờ index |
| Dữ liệu chèn giữa chừng | Có thể trùng / sót dòng | Không |
| Hợp với | Bảng quản trị, có số trang | Feed, cuộn vô hạn, API lớn |

```sql
select starts_at, id from events
where (starts_at, id) > ('2027-01-02 00:00:00+00', '01a1cdd2-9019-77cd-8452-0409d77a305f')
order by starts_at, id
limit 20;
```

---

## 12. Module giao tiếp: interface và event

| Kiểu | Khi nào | TicketHub |
|---|---|---|
| **Interface trong `Contracts`** — gọi, chờ kết quả | Cần câu trả lời ngay | Booking → Events: `IEventsModule.GetTicketTypesForBookingAsync`; Booking → Payment: `IPaymentModule.PayAsync` |
| **Integration event** — báo tin, không chờ | "Vừa xảy ra", không cần biết ai nghe | Events → Booking: `TicketTypeCreated`; Payment → Booking: `PaymentSucceeded` / `PaymentFailed` |

```mermaid
flowchart LR
    EV["Events"] -- "TicketTypeCreated" --> BK["Booking"]
    BK -- "IEventsModule" --> EV
    BK -- "IPaymentModule" --> PM["Payment"]
    PM -- "PaymentSucceeded / PaymentFailed" --> BK
```

Quy tắc: chỉ reference **`Contracts`** của module khác; không đọc bảng của nhau (schema là chuyện nội bộ, quy tắc nghiệp vụ như "đang bán" nằm ở module sở hữu, tách service thì mỗi bên một DB).

```csharp
// Events.Contracts
public record TicketTypeCreated(Guid TicketTypeId, Guid EventId, int Quantity) : IIntegrationEvent;

public interface IEventsModule
{
    Task<IReadOnlyList<BookableTicketType>> GetTicketTypesForBookingAsync(IReadOnlyCollection<Guid> ticketTypeIds, CancellationToken ct);
}

public record BookableTicketType(Guid TicketTypeId, Guid EventId, string EventTitle, string Name, decimal Price, bool EventIsOnSale, DateTime EventStartsAt);
```

---

## 13. Bus event trong process và handler idempotent

```csharp
// SharedKernel
public interface IIntegrationEvent;
public interface IIntegrationEventPublisher
{
    Task PublishAsync<TEvent>(TEvent e, CancellationToken ct) where TEvent : IIntegrationEvent;
}
public interface IIntegrationEventHandler<in TEvent> where TEvent : IIntegrationEvent
{
    Task HandleAsync(TEvent e, CancellationToken ct);
}

// Api — mọi handler trong DI, gọi lần lượt, cùng request
public class InProcessIntegrationEventPublisher(IServiceProvider services) : IIntegrationEventPublisher
{
    public async Task PublishAsync<TEvent>(TEvent e, CancellationToken ct) where TEvent : IIntegrationEvent
    {
        foreach (var handler in services.GetServices<IIntegrationEventHandler<TEvent>>())
            await handler.HandleAsync(e, ct);
    }
}

builder.Services.AddScoped<IIntegrationEventPublisher, InProcessIntegrationEventPublisher>();
services.AddScoped<IIntegrationEventHandler<TicketTypeCreated>, TicketTypeCreatedHandler>();
```

```csharp
// Phát SAU khi lưu
await _unitOfWork.SaveChangesAsync(ct);
await _integrationEvents.PublishAsync(new TicketTypeCreated(ticketType.Id, eventId, ticketType.Quantity), ct);

// Handler idempotent — cùng event tới lần 2 không đổi gì
if (await store.InventoryExistsAsync(e.TicketTypeId, ct)) return;
store.AddInventory(new TicketInventory(e.TicketTypeId, e.EventId, e.Quantity));
await store.SaveChangesAsync(ct);
```

| Giới hạn (đã thử) | Hậu quả | Cách chữa |
|---|---|---|
| Event không được lưu; handler chạy sau khi module phát đã lưu | Handler lỗi → 500, hạng vé **có**, tồn kho **không** | Outbox (#68) |
| Chạy trong request | Handler chậm → API chậm | RabbitMQ (#64–65) |
| Không thử lại | Lỗi một lần là mất | Outbox / broker |

Event có thể tới **nhiều lần** (phát lại, Outbox gửi lại, broker at-least-once) → handler **idempotent**. Bổ sung dữ liệu cũ = phát lại event cho mọi hạng vé (`POST /api/dev/booking/backfill-inventory`: lần 1 `0 → 7`, lần 2 `7 → 7`).

---

## 14. Giữ vé và chống bán quá

```csharp
var ticketTypes = (await events.GetTicketTypesForBookingAsync(ids, ct)).ToDictionary(t => t.TicketTypeId);
var inventories = await store.GetInventoriesAsync(ids, ct);
var order = Order.Place(customerId, email, now, TimeSpan.FromMinutes(10));   // MỘT đơn cho cả request

foreach (var item in request.Items)
{
    // không tồn tại / !EventIsOnSale / EventStartsAt <= now / thiếu tồn kho → DomainException (400)
    inventories[item.TicketTypeId].Reserve(item.Quantity);                     // hết vé → "Only N tickets left"
    order.AddItem(item.TicketTypeId, tt.Name, tt.Price, item.Quantity);        // chép tên / giá lúc giữ
}

store.AddOrder(order);
await store.SaveChangesAsync(ct);   // một transaction: trừ tồn kho + tạo đơn
```

Hai khách tranh 2 vé cuối (đã thử):

| Thời điểm | Người thua |
|---|---|
| Đọc **sau** khi người thắng đã lưu (thường gặp) | 400 `Only 0 tickets left` |
| Cả hai **cùng đọc** trước khi ai lưu | 409 — `UPDATE ... WHERE xmin = @cũ` không khớp → `DbUpdateConcurrencyException` |

DB luôn `quantity 2 / reserved 2`, 1 dòng `order_items`.

| Cách chống bán quá | Ưu | Nhược |
|---|---|---|
| `xmin` (TicketHub) | Không khóa, quy tắc trong domain | Tranh chấp nhiều → nhiều 409 |
| `UPDATE ... WHERE quantity - reserved - sold >= n` | Một câu nguyên tử | Quy tắc nằm trong SQL |
| `SELECT ... FOR UPDATE` | Không lỗi xung đột | Người sau chờ, nghẽn, deadlock |
| Redis `DECRBY` | Cực nhanh (flash sale) | Hai nơi giữ số liệu |

---

## 15. Thanh toán: ba kết quả và idempotent

```mermaid
sequenceDiagram
    participant BK as Booking
    participant PM as Payment
    participant GW as Cổng
    BK->>BK: của tôi? Pending? chưa hết hạn?
    BK->>PM: PayAsync(orderId, total)
    PM->>PM: có payment key order-id? trả kết quả cũ
    PM->>GW: POST /charges, Idempotency-Key order-id
    GW-->>PM: 200 / 402 / 5xx / timeout
    PM-->>BK: PaymentSucceeded / PaymentFailed / Unknown
```

| Cổng trả | Kết quả | Đơn | Tồn kho (quantity/reserved/sold) |
|---|---|---|---|
| 200 | `Succeeded` | `Confirmed` | `5/2/0 → 5/0/2` (`ConfirmSale`) |
| **4xx** (402 thẻ bị từ chối) | `Failed` | `PaymentFailed`, nhả vé ngay | `5/2/0 → 5/0/0` (`Release`) |
| 5xx sau retry, timeout, mạch mở | `Unknown` → **503** | **vẫn `Pending`** | không đổi |

Không coi 5xx / timeout là thất bại: cổng có thể đã trừ tiền (đã thử: chậm 15 giây → 503 lúc 14 giây, cổng vẫn trừ; thanh toán lại cùng key → Confirmed, `charges` vẫn 1).

| Lớp idempotent | Cơ chế |
|---|---|
| Booking | Đơn `Confirmed` → `AlreadyPaid`, không gọi Payment |
| Payment | Key `order-{orderId}`; có payment → kết quả cũ; `UNIQUE (idempotency_key)` + bắt unique violation cho request đồng thời |
| Cổng | `Idempotency-Key` cùng giá trị → trả lần trừ cũ |

Key **theo đơn**, không Guid mỗi request (Guid mới = giao dịch mới = trừ thêm).

**Khe hở**: thanh toán 9:59, cổng trả 10:05, job #46 đã `Expired` + nhả vé → tiền trừ, không vé → `LogCritical(... needs refund)` → hoàn tiền / Saga (#69); thu hẹp bằng trạng thái "đang thanh toán".

---

## 16. Bẫy hay gặp

- **Story thiếu "để…"** — không biết giữ bao lâu, bao nhiêu → luôn có vế lý do ([README 4.A](README.md))
- **Tiêu chí chung chung** — "hoạt động đúng" không test được → số liệu cụ thể + đường lỗi ([README 4.B](README.md))
- **Chia module theo bảng** — giữ vé chạm hai module → hỏi "ai thay đổi dữ liệu này" ([README 4.C](README.md))
- **FK / join chéo module** — tách service phải đập lại → chỉ lưu Id + snapshot ([README 4.D](README.md), [4.H](README.md))
- **Không có "ngoài phạm vi"** — project phình mãi không xong → bảng trong / ngoài MVP ([README 4.E](README.md))
- **`dotnet ef` thiếu tham số** — `More than one DbContext was found` → đủ `--project`, `--startup-project`, `--context` ([README 4.F](README.md))
- **Chung bảng lịch sử migration** — mọi context ghi `public.__EFMigrationsHistory` → `MigrationsHistoryTable(..., schema)` ([README 4.G](README.md))
- **Khóa không tên `Id`** — `The entity type 'TicketInventory' requires a primary key to be defined` → `HasKey(t => t.TicketTypeId)` ([README 3.B](README.md))
- **`DateTime.Now` với PostgreSQL** — lỗi `Kind=Local` lúc lưu → `DateTime.UtcNow` / `TimeProvider` ([README 4.I](README.md))
- **Chạy app sai thư mục** — `Connection string 'TicketHub' is missing` → `dotnet run --project src/TicketHub.Api` hoặc biến môi trường `ConnectionStrings__TicketHub` ([README 4.J](README.md))
- **Tin role / email trong token** — claim không tồn tại, mọi người 403 → soi token thật, role lưu DB của app ([README 4.K](README.md))
- **Quên `Audience`** — token của API khác cũng gọi được → đặt `Audience` + policy scope ([README 4.L](README.md))
- **Quên `MapInboundClaims = false`** — `FindFirst("sub")` trả `null` → 500 ([README 2.L](README.md))
- **`HasClaim("scope", ...)`** — `scope` là một chuỗi cách nhau dấu cách → `Split(' ')` rồi `Contains` ([README 2.L](README.md))
- **Guid sinh trong code thiếu `ValueGeneratedNever()`** — thêm con vào aggregate đã lưu → UPDATE 0 dòng → concurrency exception ([README 4.M](README.md))
- **Không bắt `DbUpdateConcurrencyException`** — người thứ hai nhận 500 → thử lại vài lần, hết lượt trả 409 ([README 5 câu 6](README.md))
- **Chỉ kiểm role, quên chủ sở hữu** — IDOR → kiểm `OrganizerId` ở service, trả 404 ([README 4.N](README.md))
- **500 cho lỗi nghiệp vụ** — client không biết sai gì → `IExceptionHandler`: 400 / 409 ProblemDetails ([README 4.O](README.md))
- **Kẹp `page` / `pageSize` rồi dùng giá trị thô** — `OFFSET` âm → 500, kéo 1000 dòng → dùng biến đã kẹp + `ThenBy(Id)` ([README 4.P](README.md))
- **Module đọc bảng của module khác** — đổi schema là vỡ, không tách được → interface trong `Contracts` / event ([README 4.Q](README.md))
- **Handler không idempotent** — event tới lần 2 → trùng / lỗi khóa chính → kiểm tra "đã xử lý chưa" ([README 4.R](README.md))
- **Tưởng event trong process luôn tới** — handler lỗi → dữ liệu hai module lệch → Outbox (#68) ([README 4.S](README.md))
- **Kiểm tra còn vé rồi trừ, không cơ chế đồng thời** — bán quá → `xmin` / UPDATE có điều kiện / khóa ([README 4.T](README.md))
- **Trừ tồn kho và tạo đơn hai lần lưu** — vé bị giữ không có đơn → một `SaveChanges` ([README 4.U](README.md))
- **Tạo / lưu đơn trong vòng lặp item** — đơn nhiều hạng vé chỉ xử lý hạng đầu → một đơn, lưu sau vòng lặp ([README 3.D](README.md))
- **Coi timeout / 5xx là thanh toán thất bại** — trừ tiền hai lần → `Unknown`, giữ `Pending`, thử lại cùng key ([README 4.W](README.md))
- **Key idempotency ngẫu nhiên mỗi lần bấm** — mỗi lần bấm một lần trừ → key theo đơn ([README 4.X](README.md))
- **Chỉ `if` kiểm tra payment đã có** — hai request đồng thời → `UNIQUE` + bắt unique violation ([README 4.Y](README.md))
- **Handler thất bại quên `MarkPaymentFailed`** — vé đã nhả mà đơn còn `Pending` → job nhả lần 2 ([README 3.E](README.md))
- **Quên khe "đã trả tiền nhưng đơn hết hạn"** — tiền mất, không vé → log critical, hoàn tiền / Saga (#69) ([README 4.Z](README.md))

---

## 17. Câu hỏi phỏng vấn hay gặp

**Câu 1: Giới thiệu ngắn project TicketHub của bạn.**
Hệ thống bán vé sự kiện: ban tổ chức tạo sự kiện và hạng vé, khách xem danh sách, giữ vé 10 phút rồi thanh toán. MVP chỉ gồm xem + đặt vé; sơ đồ ghế, mã giảm giá, hoàn vé ghi rõ là ngoài phạm vi.
Kỹ thuật: .NET 10, modular monolith (Events, Booking, Payment, Notification), EF Core + PostgreSQL mỗi module một schema, xác thực bằng JWT từ Identity server riêng (OpenIddict). → xem [mục 1](#1-phân-tích-yêu-cầu)

**Câu 2: Bạn phân tích yêu cầu thế nào trước khi code?**
Use case để vẽ phạm vi, chia module; user story dạng "Là…, tôi muốn…, để…" — vế "để" quyết định giải pháp (giữ vé 10 phút vì mục đích là kịp thanh toán). Mỗi story có acceptance criteria Given / When / Then với số liệu cụ thể và cả đường lỗi, sau này mỗi tiêu chí thành một test. Vẽ ERD và state machine của đơn trước khi code để không quên lối ra nào của `Pending`. → xem [mục 1](#1-phân-tích-yêu-cầu)

**Câu 3: Vì sao chọn modular monolith mà không làm microservices?**
Một app, một database → không có mạng lỗi, transaction phân tán, nhiều pipeline deploy. Nhưng ranh giới module đã cứng: mỗi module `DbContext` + schema riêng, chỉ reference `Contracts` của nhau, giao tiếp qua interface hoặc integration event. Khi cần tách service: interface → HTTP, event trong process → message broker. → xem [mục 3](#3-solution-theo-module-và-nhiều-dbcontext)

**Câu 4: Bạn chia ranh giới module và quyết định dữ liệu thuộc module nào ra sao?**
Theo nghiệp vụ, không theo bảng: module nào **thay đổi** dữ liệu thì sở hữu nó. Ví dụ tồn kho vé (`ticket_inventory`) thuộc Booking chứ không thuộc Events, vì mỗi lần giữ / nhả / bán vé đều do Booking làm → giữ vé chỉ chạm một module, một transaction.
Giữa module: tham chiếu bằng Id không FK, snapshot tên / giá vào `order_items`, đồng bộ qua event `TicketTypeCreated`. → xem [mục 2](#2-ranh-giới-dữ-liệu-giữa-module)

**Câu 5: Vì sao `order_items` lưu cả tên và giá hạng vé, không join sang bảng của Events?**
Snapshot lúc đặt: Events đổi giá sau đó không làm sai đơn cũ, xem đơn không cần gọi Events. Không có FK sang module khác nên schema tách được sang database khác khi tách service. → xem [mục 2](#2-ranh-giới-dữ-liệu-giữa-module)

**Câu 6: Phần khó nhất của project là gì?**
Chống bán quá khi nhiều người tranh vé cuối. Dùng optimistic concurrency với cột hệ thống `xmin` của PostgreSQL làm row version: hai request cùng đọc, request sau `UPDATE ... WHERE xmin = @cũ` không khớp → `DbUpdateConcurrencyException` → thử lại vài lần, hết lượt trả 409.
Đã thử hai khách tranh 2 vé cuối: DB luôn `quantity 2 / reserved 2`, chỉ một dòng `order_items`. → xem [mục 14](#14-giữ-vé-và-chống-bán-quá)

**Câu 7: Vì sao chọn optimistic (`xmin`) mà không `SELECT ... FOR UPDATE` hay Redis?**
Optimistic: không khóa, quy tắc vẫn nằm trong Domain; nhược điểm là tranh chấp nhiều thì nhiều 409. `FOR UPDATE`: không lỗi xung đột nhưng người sau phải chờ, dễ nghẽn, deadlock. `UPDATE ... WHERE quantity - reserved - sold >= n` một câu nguyên tử nhưng quy tắc nằm trong SQL. Redis `DECRBY` cực nhanh cho flash sale nhưng có hai nơi giữ số liệu. Với tải của TicketHub, xung đột hiếm → optimistic hợp lý. → xem [mục 5](#5-optimistic-concurrency-bằng-xmin)

**Câu 8: Thanh toán timeout thì xử lý thế nào? Làm sao tránh trừ tiền hai lần?**
Có ba kết quả, không phải hai: 200 → `Confirmed`; 4xx (402) → `PaymentFailed`, nhả vé ngay; 5xx / timeout → `Unknown`, trả 503, đơn **vẫn `Pending`**, vì cổng có thể đã trừ tiền (đã thử: cổng chậm 15 giây, API trả 503 nhưng cổng vẫn trừ).
Idempotent ba lớp với key **theo đơn** `order-{orderId}`: Booking thấy `Confirmed` thì không gọi lại; Payment có `UNIQUE (idempotency_key)`; cổng nhận `Idempotency-Key` cùng giá trị thì trả lần trừ cũ. Thanh toán lại → `charges` vẫn 1. → xem [mục 15](#15-thanh-toán-ba-kết-quả-và-idempotent)

**Câu 9: Thiết kế còn điểm yếu nào bạn biết?**
- Event trong process không được lưu: handler lỗi thì hai module lệch (hạng vé có, tồn kho không) → hướng sửa là Outbox.
- Handler chạy trong request: chậm thì API chậm → message broker.
- Khe "đã trả tiền nhưng đơn vừa hết hạn": job đã `Expired` và nhả vé → hiện chỉ `LogCritical(... needs refund)`, hướng sửa là hoàn tiền / Saga.
→ xem [mục 13](#13-bus-event-trong-process-và-handler-idempotent)

**Câu 10: Xác thực và phân quyền trong TicketHub làm thế nào?**
Identity server riêng (OpenIddict) cấp JWT ký RS256; API dùng JwtBearer với `Authority` + `Audience`, tải khóa công khai một lần rồi kiểm chữ ký, `iss`, `aud`, `exp` cục bộ, không gọi Identity mỗi request.
Phân quyền bằng policy: `ApiScope` (scope có `tickethub.api`, phải `Split(' ')` vì scope là một chuỗi) và `Organizer` (requirement + handler tra bảng `events.organizers`). → xem [mục 7](#7-xác-thực-bằng-jwt-từ-identity)

**Câu 11: Vì sao role ban tổ chức lưu trong DB của app mà không đặt trong token?**
Role là của từng app, "ban tổ chức" chỉ có nghĩa với TicketHub. Lưu DB thì cấp / gỡ quyền có hiệu lực ngay; role trong token phải chờ token hết hạn vì JWT không thu hồi được. Cái giá: mỗi request thêm một truy vấn → có thể cache, nhớ xóa khi đổi quyền. → xem [mục 8](#8-phân-quyền)

**Câu 12: IDOR là gì? Project của bạn chống thế nào? Vì sao trả 404 thay vì 403?**
IDOR: có quyền với loại tài nguyên nhưng sửa được bản ghi của người khác bằng cách đổi Id trong URL (OWASP API #1). Role "ban tổ chức" không đủ — service kiểm `OrganizerId` của sự kiện bằng `GetOwnedAsync`.
"Không tồn tại" và "không phải của bạn" đi **cùng một nhánh**, trả 404: trả 403 là ngầm xác nhận Id có thật → kẻ tấn công dò Id được. → xem [mục 9](#9-401-403-404-và-idor)

**Câu 13: Lỗi nghiệp vụ trả về client thế nào?**
Domain ném `DomainException`; `IExceptionHandler` đổi thành ProblemDetails (RFC 9457): `DomainException` → 400, `DbUpdateConcurrencyException` → 409, lỗi khác → 500 không lộ stack trace. 401 / 403 / 404 rỗng thêm body nhờ `UseStatusCodePages`. → xem [mục 10](#10-lỗi-nghiệp-vụ-thành-problemdetails)

**Câu 14: Vì sao dùng `Guid.CreateVersion7()` làm khóa? Có gặp lỗi gì?**
Sinh Id trong code (không cần `INSERT` mới có Id), không đoán được như `int`, và tăng theo thời gian → chèn cuối B-tree, ít phân mảnh index hơn Guid v4. Phải `ValueGeneratedNever()`: thiếu nó, EF tưởng entity con mới thêm vào aggregate đã lưu là đã tồn tại → `UPDATE` 0 dòng → `DbUpdateConcurrencyException` gây hiểu nhầm. → xem [mục 6](#6-thời-gian-utc-và-khóa-guid-v7)

**Câu 15: API đọc danh sách sự kiện được tối ưu thế nào?**
CQRS nhẹ: đường ghi nạp aggregate qua repository và `SaveChanges` một lần; đường đọc `IEventQueries` dùng `AsNoTracking` + `Select` thẳng ra DTO. Phân trang offset: lọc → sắp xếp (`ThenBy(Id)` để thứ tự ổn định) → `Skip/Take` → `Select`; kẹp `page` / `pageSize` và dùng biến đã kẹp. Danh sách lớn / cuộn vô hạn thì nên chuyển sang keyset. → xem [mục 11](#11-cqrs-nhẹ-và-phân-trang)
