# Nháp buổi 48: Dựng solution TicketHub — DbContext, migration, các entity chính

> Kế hoạch TECH: buổi #48 (🔴 Bắt buộc) · Kết quả cần có: **solution chạy được, database đã tạo xong**.
>
> Code ở repo `D:\MyData\MyProjects\TicketHub` (dựng theo [design.md](../../../../TicketHub/docs/design.md) mục 5–6). Phiên bản: .NET 10, EF Core 10.0.14, Npgsql.EntityFrameworkCore.PostgreSQL 10.0.3, EFCore.NamingConventions 10.0.1, PostgreSQL 18 (`postgres:18-alpine`).

---

## 1. Mục tiêu (→ README mục 1)

- Biến sơ đồ ở #45 và kiến trúc ở #79 thành solution thật: 13 project, reference đúng chiều.
- Nhiều `DbContext` trong một database: mỗi module một schema, một bảng lịch sử migration.
- Ánh xạ entity "giàu" (private setter, backing field) bằng Fluent API; chống bán quá bằng `xmin`.
- Dùng PostgreSQL chạy bằng Docker (#31) cho project thật.

---

## 2. Bản chất (→ README mục 2.F–J)

### F. Solution theo module

```
src/
├─ TicketHub.Api                         Program.cs: AddEventsModule() / AddBookingModule() / AddPaymentModule(), /health
├─ Shared/TicketHub.SharedKernel         DomainException
└─ Modules/
   ├─ Events/  Domain · Application · Infrastructure · Contracts
   ├─ Booking/ Domain · Application · Infrastructure · Contracts   (Application → Events.Contracts)
   ├─ Payment/ TicketHub.Payment (Domain + Persistence) · Contracts
   └─ Notification/ TicketHub.Notification
```

- Mỗi module có **một hàm đăng ký** (`AddEventsModule(connectionString)`) nằm ở Infrastructure → `Program.cs` không biết module có DbContext gì, repository gì.
- `Application` / `Contracts` hiện còn rỗng — use case viết từ #49.

### G. Nhiều DbContext, một database

| Thành phần | Events | Booking | Payment |
|---|---|---|---|
| DbContext | `EventsDbContext` | `BookingDbContext` | `PaymentDbContext` |
| Schema (`HasDefaultSchema`) | `events` | `booking` | `payment` |
| Bảng lịch sử migration | `events.__ef_migrations_history` | `booking.__ef_migrations_history` | `payment.__ef_migrations_history` |

- Không đổi bảng lịch sử → cả 3 context ghi chung `public.__EFMigrationsHistory`, migration các module lẫn vào nhau. `MigrationsHistoryTable(..., schema)` tách riêng.
- Lệnh `dotnet ef` phải chỉ rõ `--context` (có nhiều context), `--project` (nơi chứa migration) và `--startup-project` (`TicketHub.Api` — nơi có connection string và package `Microsoft.EntityFrameworkCore.Design`).
- `UseSnakeCaseNamingConvention()`: `TicketTypeId` → cột `ticket_type_id` — kiểu đặt tên quen của PostgreSQL, query bằng `psql` không phải bọc ngoặc kép.
- Khóa ngoại **chỉ trong module** (`ticket_types → events`, `order_items → orders`); không có khóa ngoại chéo schema (#45).

→ bước 2, 5

### H. Ánh xạ entity giàu

Entity ở #79 dùng `private set` và method; EF Core vẫn đọc / ghi được:

| Kỹ thuật trong Domain | EF Core xử lý thế nào |
|---|---|
| `private Event() { }` | EF dùng constructor không tham số (kể cả private) để tạo object khi đọc |
| `public string Title { get; private set; }` | EF ghi được qua private setter |
| `private readonly List<TicketType> _ticketTypes` + `IReadOnlyList<TicketType> TicketTypes => _ticketTypes` | EF tự tìm field `_ticketTypes` theo quy ước tên để nạp navigation |
| `internal TicketType(...)` | Chỉ `Event.AddTicketType` tạo được hạng vé → quy tắc "chỉ thêm khi Draft" không bị bỏ qua |
| Enum `Status` | `HasConversion<string>()` → lưu `"Published"` thay vì `1` |
| `decimal Price` | `HasPrecision(12, 2)` → `numeric(12,2)` |

Ánh xạ viết ở Infrastructure (`IEntityTypeConfiguration<T>` + `ApplyConfigurationsFromAssembly`) → Domain không có package EF (bẫy 4.C mục 13).

→ bước 4

### I. Optimistic concurrency bằng `xmin`

PostgreSQL có cột hệ thống `xmin` trên **mọi** bảng: đổi giá trị mỗi lần dòng bị cập nhật. Khai báo `uint Version` + `.IsRowVersion()`:

```
Request A đọc inventory (xmin = 779) ─┐
Request B đọc inventory (xmin = 779) ─┤  cả hai Reserve(5) trên 5 vé còn
A: UPDATE ... WHERE ticket_type_id = … AND xmin = 779  → 1 dòng → OK, xmin đổi
B: UPDATE ... WHERE ticket_type_id = … AND xmin = 779  → 0 dòng → DbUpdateConcurrencyException
```

- Không tạo cột mới (migration có `xmin` nhưng Npgsql bỏ qua khi tạo bảng — đã kiểm tra bằng `\d`).
- Đây là đáp án cho race condition ở câu B buổi 79: người đến sau nhận lỗi, đọc lại rồi thử lại — không bao giờ bán quá.

→ bước 4

### J. PostgreSQL chỉ nhận `DateTime` UTC

Cột `DateTime` ánh xạ thành `timestamp with time zone`. Npgsql (từ 6.0) **từ chối** `DateTime` có `Kind = Local`: `Cannot write DateTime with Kind=Local to PostgreSQL type 'timestamp with time zone', only UTC is supported`. Luôn dùng `DateTime.UtcNow` (sau này thay bằng `TimeProvider` để test được).

---

## 3. Thực hành (→ README mục 3.A)

**Đã tạo sẵn** (repo TicketHub):
- `TicketHub.slnx` + 13 project, reference đúng chiều; package EF Core, Npgsql, NamingConventions, HealthChecks.
- Domain: `Event`, `TicketType`, `TicketInventory`, `Order`, `OrderItem`, `Payment`, `DomainException`.
- `EventsDbContext` + 2 configuration (làm mẫu), `BookingDbContext`, `PaymentDbContext`, 3 hàm `Add…Module`.
- `Program.cs` ghép module + `/health`; `appsettings.Development.json` có connection string; cổng **5200**.
- `TODO (bước 4)`: `TicketInventoryConfiguration`, `OrderConfiguration`.
- Chưa có migration, chưa có database — bạn tạo ở bước 2, 5.

Chạy các lệnh ở thư mục `D:\MyData\MyProjects\TicketHub`, **một dòng một lệnh** (bẫy 4.H mục 12).

**Bước 1 — đọc cấu trúc (mục F).** Mở `TicketHub.slnx` trong Visual Studio; xem reference của `TicketHub.Booking.Application` (vì sao có `Events.Contracts`?).

**Bước 2 — PostgreSQL bằng Docker (mục G).**

```
docker run -d --name tickethub-db -e POSTGRES_PASSWORD=postgres -e POSTGRES_DB=tickethub -p 5432:5432 -v tickethub-pgdata:/var/lib/postgresql postgres:18-alpine
```

**Bước 3 — thử migration Booking khi chưa có cấu hình.**

```
dotnet ef migrations add InitialBooking --project src/Modules/Booking/TicketHub.Booking.Infrastructure --startup-project src/TicketHub.Api --context BookingDbContext --output-dir Persistence/Migrations
```

Đọc lỗi (câu đoán 1).

**Bước 4 — viết cấu hình Booking (mục H, I, tự viết).** `TicketInventoryConfiguration`, `OrderConfiguration` theo TODO, mẫu là 2 file cấu hình của Events.

**Bước 5 — tạo migration và database (mục G).** Với từng module (thay `<Module>` / `<Project>` / `<Context>`):

```
dotnet ef migrations add Initial<Module> --project <Project> --startup-project src/TicketHub.Api --context <Context> --output-dir Persistence/Migrations
dotnet ef database update --project <Project> --startup-project src/TicketHub.Api --context <Context>
```

| Module | `<Project>` | `<Context>` |
|---|---|---|
| Events | `src/Modules/Events/TicketHub.Events.Infrastructure` | `EventsDbContext` |
| Booking | `src/Modules/Booking/TicketHub.Booking.Infrastructure` | `BookingDbContext` |
| Payment | `src/Modules/Payment/TicketHub.Payment` | `PaymentDbContext` |

Kiểm tra: `docker exec tickethub-db psql -U postgres -d tickethub -c "\dt booking.*"` và `\d booking.ticket_inventory`.

**Bước 6 — chạy API (kết quả buổi).** `dotnet run --project src/TicketHub.Api` → `http://localhost:5200/health` trả `Healthy`. Thử `docker stop tickethub-db` rồi gọi lại `/health`, xong `docker start tickethub-db`.

**Đoán trước khi chạy:**
1. Bước 3: `TicketInventory` không có property tên `Id` và chưa cấu hình khóa → `migrations add` ra sao?
2. Bước 5: migration Booking có dòng `xmin = table.Column<uint>(type: "xid", rowVersion: true, …)`. Sau `database update`, bảng `ticket_inventory` có cột `xmin` không?
3. Bỏ `MigrationsHistoryTable(..., schema)` ở cả 3 module → bảng lịch sử migration nằm đâu, có vấn đề gì?
4. Bảng `ticket_types` (không có `DbSet` riêng) nếu không `ToTable("ticket_types")` thì tên gì?
5. Bước 6: tắt container rồi gọi `/health` → status code?
6. Gọi `Event.Create(..., DateTime.Now.AddDays(10), ..., DateTime.Now)` rồi `SaveChangesAsync` → ?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. Lỗi `Unable to create a 'DbContext' of type 'BookingDbContext'. The exception 'The entity type 'TicketInventory' requires a primary key to be defined…'` — EF chỉ tự nhận khóa tên `Id` / `<Tên>Id` (`TicketInventoryId`); khóa ở đây là `TicketTypeId` nên phải `HasKey`.
2. **Không** — `xmin` là cột hệ thống có sẵn; Npgsql không tạo, `\d booking.ticket_inventory` chỉ thấy 5 cột `ticket_type_id, event_id, quantity, reserved, sold`.
3. Cả 3 ghi vào `public.__EFMigrationsHistory` — lịch sử các module trộn chung một bảng, khó biết module nào đã cập nhật tới đâu, xóa / tách một module rối. Tách theo schema thì mỗi module tự quản.
4. `ticket_type` (số ít, theo tên class) — bảng có `DbSet` lấy tên `DbSet` (`events`, `orders`), bảng con lấy tên class → không đồng nhất. Tương tự `order_item`.
5. **503** `Unhealthy` (bật lại → 200 `Healthy`).
6. `DbUpdateException`, bên trong: `Cannot write DateTime with Kind=Local to PostgreSQL type 'timestamp with time zone', only UTC is supported`. Dùng `DateTime.UtcNow`.

</details>

Thêm (đã kiểm khi soạn): hai `DbContext` cùng đọc một dòng `ticket_inventory` 5 vé, cả hai `Reserve(5)` → context lưu trước thành công, context sau ném `DbUpdateConcurrencyException`. Test tự động cho việc này làm ở #50–53.

---

## 4. Bẫy thường gặp (→ README mục 4.F–J)

### F. `dotnet ef` không biết chọn context / project nào

- **Vấn đề**: nhiều DbContext, migration nằm ở project khác `Api` → thiếu `--context` báo `More than one DbContext was found`; thiếu `--startup-project` không đọc được connection string.
- **Best Practice**: lệnh đủ 3 tham số `--project`, `--startup-project`, `--context`; ghi sẵn vào README của repo.

### G. Dùng chung bảng lịch sử migration

- **Vấn đề**: mặc định mọi context ghi `public.__EFMigrationsHistory` (câu 3).
- **Best Practice**: `MigrationsHistoryTable("__ef_migrations_history", schema)` cho từng module.

### H. Khóa ngoại chéo module do thói quen

- **Vấn đề**: thêm navigation `OrderItem.TicketType` cho tiện → Booking reference Events.Domain, migration sinh khóa ngoại chéo schema.
- **Best Practice**: chỉ lưu Id + bản sao dữ liệu; khóa ngoại chỉ trong module.

### I. `DateTime.Now` với PostgreSQL

- **Vấn đề**: câu 6 — lỗi lúc lưu, không phải lúc biên dịch.
- **Best Practice**: `DateTime.UtcNow` / `TimeProvider`; hiển thị giờ Việt Nam là việc của client.

### J. Chạy app sai thư mục

- **Vấn đề**: chạy file `.exe` / `dotnet <dll>` từ thư mục khác → content root sai, không đọc được `appsettings.Development.json` → `Connection string 'TicketHub' is missing` (gặp khi soạn bài).
- **Best Practice**: `dotnet run --project src/TicketHub.Api` (content root = thư mục project) hoặc truyền connection string qua biến môi trường `ConnectionStrings__TicketHub`.

---

## 5. Câu hỏi tự kiểm tra (→ README mục 5, câu 4–6)

**Câu hỏi 4: Vì sao mỗi module có DbContext và schema riêng thay vì một `AppDbContext` chung? `MigrationsHistoryTable` dùng để làm gì?**

- **Trả lời**:
  - Nghiệp vụ và bảng của module gói gọn trong module → tách service dễ. `AppDbContext` chung chứa mọi `DbSet` → Booking gõ được `db.Events…`, join bảng module khác; DbContext riêng thì không có `DbSet` của module khác → ranh giới do code giữ.
  - `MigrationsHistoryTable(..., schema)`: bảng lịch sử migration nằm trong schema của module thay vì chung `public.__EFMigrationsHistory` → dữ liệu và lịch sử đi cùng nhau (xóa schema tạo lại không bị EF tưởng đã chạy; tách service mang theo lịch sử).

**Câu hỏi 5: Entity dùng `private set`, constructor private, `IReadOnlyList` — EF Core vẫn đọc / ghi được bằng cách nào?**

- **Trả lời**:
  - Code nghiệp vụ chỉ đổi trạng thái qua method public; EF **không** gọi method mà dùng reflection: constructor private không tham số để tạo object, private setter để gán cột, field `_ticketTypes` (tìm theo quy ước tên) để nạp danh sách con.
  - `private` chặn code của mình, không chặn EF.

**Câu hỏi 6: `xmin` + `IsRowVersion()` chống bán quá thế nào? Người dùng thứ hai nhận gì và nên xử lý ra sao?**

- **Trả lời**:
  - EF nhớ `xmin` lúc đọc, lưu bằng `UPDATE … WHERE … AND xmin = <lúc đọc>`. Đã có người sửa → 0 dòng → `DbUpdateConcurrencyException`; người sau không ghi đè → không bán quá (optimistic: không khóa khi đọc, kiểm khi lưu).
  - Không bắt → 500. Đúng: bắt, đọc lại tồn kho, thử lại `Reserve` 2–3 lần; còn đủ → thành công; không đủ → `DomainException` → 409 "chỉ còn X vé".
