# Mục 14: Project TicketHub — thiết kế, dựng solution, JWT và phân quyền

> Kế hoạch TECH: khối project cá nhân (#45 → #48 → #49), học ngay sau Docker (#31) và Clean Architecture (#79); #110 (luồng đặt vé, bổ sung 16/11/2026) học sau #46.
>
> **Trạng thái:** buổi 110 đang học — nháp [drafts/buoi-110.md](drafts/buoi-110.md) (phần 1: tồn kho qua event, giữ vé; phần 2: thanh toán).
>
> Code và tài liệu thiết kế nằm ở **repo riêng** [Duon0402/TicketHub](https://github.com/Duon0402/TicketHub) (`D:\MyData\MyProjects\TicketHub`, thiết kế: [docs/design.md](https://github.com/Duon0402/TicketHub/blob/main/docs/design.md)). Mục này giữ ghi chép từng buổi học; các buổi ôn sau đó làm trên TicketHub ghi ở mục của chủ đề (vd. Redis #32–33 ở mục 11).
>
> Phiên bản: .NET 10, EF Core 10.0.14, Npgsql.EntityFrameworkCore.PostgreSQL 10.0.3, EFCore.NamingConventions 10.0.1, PostgreSQL 18 (`postgres:18-alpine`), `Microsoft.AspNetCore.Authentication.JwtBearer` 10.0.14; Identity (OpenIddict) chạy local `https://localhost:7026`.
>
> Tra nhanh: [CHEATSHEET.md](CHEATSHEET.md)

---

## 1. Mục tiêu bài học (Why & What)

- **Vấn đề giải quyết**:
  - *(Buổi 45)* Biết viết **use case**, **user story** kèm **tiêu chí chấp nhận** — thứ đi phỏng vấn hay được hỏi "bạn phân tích yêu cầu thế nào".
  - *(Buổi 45)* Đọc / vẽ **ERD** và quyết định **dữ liệu thuộc module nào** — câu hỏi khó nhất khi chia module / service.
  - *(Buổi 45)* Có tài liệu thiết kế TicketHub làm "hợp đồng" cho #48 trở đi.
  - *(Buổi 48)* Biến sơ đồ ở #45 và kiến trúc ở #79 thành solution thật: 13 project, reference đúng chiều.
  - *(Buổi 48)* Nhiều `DbContext` trong một database: mỗi module một schema, một bảng lịch sử migration.
  - *(Buổi 48)* Ánh xạ entity "giàu" (private setter, backing field) bằng Fluent API; chống bán quá bằng `xmin`.
  - *(Buổi 48)* Dùng PostgreSQL chạy bằng Docker (#31) cho project thật.
  - *(Buổi 49)* Nối TicketHub với Identity: API tự kiểm JWT (chữ ký, issuer, audience, hạn) mà không gọi về Identity mỗi request.
  - *(Buổi 49)* Phân biệt rõ **xác thực** (bạn là ai — Identity lo) và **phân quyền** (bạn được làm gì — app lo, bằng dữ liệu của app).
  - *(Buổi 49)* CRUD sự kiện cho ban tổ chức, danh sách / chi tiết cho khách (US-04, US-06), chống IDOR.

- **Vị trí trong lộ trình**:
  - Dựa trên Docker (mục 12) để chạy PostgreSQL và Clean Architecture (mục 13) để chia tầng / module.
  - Sau mục này mọi buổi ôn (Redis, logging, API, validation, job nền, test) làm trên TicketHub; phần Microservices (#54+) tách chính project này thành nhiều service.

---

## 2. Bản chất kỹ thuật & Cơ chế bên dưới (Under the Hood)

### A. Use case và user story (buổi 45)

| | Use case | User story |
|---|---|---|
| Trả lời | Hệ thống **làm được gì**, cho **ai** | **Ai** cần gì và **vì sao** |
| Dạng | Tên hành động + tác nhân: "UC-05 Giữ vé — Khách" | "**Là** khách, **tôi muốn** giữ vé vài phút **để** kịp thanh toán mà không bị mua mất" |
| Dùng để | Vẽ phạm vi, chia module | Giao việc, viết test, nói chuyện với người dùng |

Vế **"để…"** quan trọng nhất: nó cho biết giá trị thật, giúp chọn giải pháp (giữ vé **10 phút** vì mục đích là "kịp thanh toán", không phải giữ mãi).

**Tiêu chí chấp nhận** (acceptance criteria) biến story thành thứ **kiểm tra được**: mỗi tiêu chí là một tình huống cụ thể "cho … khi … thì …" (Given / When / Then). Tiêu chí tốt:
- Có số liệu, trạng thái cụ thể ("còn 5 vé, giữ 2 → còn 3"), không chung chung ("hệ thống hoạt động đúng").
- Có cả **đường lỗi** (giữ quá số còn, sự kiện đã hủy), không chỉ đường thành công.
- Mỗi tiêu chí sau này thành **một test** (#50–53).

→ bước 1, 3

### B. ERD — sơ đồ thực thể và quan hệ (buổi 45)

ERD vẽ **bảng** (thực thể), **cột** và **quan hệ** giữa chúng. Ký hiệu chân quạ (crow's foot) trong Mermaid:

| Ký hiệu | Nghĩa | Ví dụ TicketHub |
|---|---|---|
| `\|\|--\|{` | một — **một hoặc nhiều** | Sự kiện có ít nhất một hạng vé |
| `\|\|--o{` | một — **không hoặc nhiều** | Đơn có thể chưa có lần thanh toán nào |
| `\|\|--\|\|` | một — một | (không dùng trong MVP) |

Đọc từ trái sang phải: `ORDERS ||--|{ ORDER_ITEMS` = "một đơn gồm **một hoặc nhiều** dòng vé; mỗi dòng thuộc **đúng một** đơn".

Mermaid vẽ được ngay trên GitHub / VS Code (khối ` ```mermaid `), không cần công cụ ngoài.

→ bước 2

### C. Dữ liệu thuộc module nào (buổi 45)

Trong modular monolith (mục 13, 2.F), câu hỏi khó nhất không phải "có bảng gì" mà là **bảng nào thuộc module nào**. Nguyên tắc: **ai thay đổi dữ liệu theo nghiệp vụ của mình thì sở hữu nó.**

Ví dụ TicketHub — **số vé còn**:
- Số lượng **phát hành** (100 vé hạng VIP) do ban tổ chức quyết định → Events.
- Số vé **đang giữ / đã bán** thay đổi mỗi lần đặt vé → nghiệp vụ Booking.
- Nếu để số còn ở Events: giữ vé phải **sửa bảng của Events** và **tạo đơn ở Booking** → một thao tác chạm hai module, hai schema → không còn một transaction gọn, và khi tách service thành transaction phân tán.
- Chọn: Booking giữ `ticket_inventory`; Events phát event `TicketTypeCreated` để Booking tạo dòng. Giữ vé = kiểm tra + trừ + tạo đơn **trong một schema, một transaction**.

Hai kỹ thuật đi kèm:
- **Tham chiếu bằng Id, không khóa ngoại chéo module**: `order_items.ticket_type_id` trỏ sang Events nhưng không có FOREIGN KEY → schema tách được ra database khác.
- **Bản sao lúc đặt** (snapshot): `order_items` lưu tên và giá hạng vé tại thời điểm đặt → Events đổi giá sau đó không làm sai đơn cũ; Booking hiển thị đơn không cần gọi Events.

→ bước 4

### D. Vòng đời (state machine) (buổi 45)

Đơn hàng không chỉ là bảng mà là **một vòng đời**: `Pending` → `Confirmed` / `PaymentFailed` / `Expired` / `Cancelled`. Vẽ trước giúp:
- Thấy mọi lối ra của `Pending` → không quên trả vé ở lối nào (mọi trạng thái kết thúc trừ `Confirmed` đều nhả vé).
- Biết chuyển trạng thái nào **không hợp lệ** (đơn `Expired` không được thanh toán) → thành quy tắc trong Domain (`Order.Confirm()` ném `DomainException` nếu không `Pending`), đúng kiểu domain giàu ở mục 13.

### E. Phạm vi MVP và "ngoài phạm vi" (buổi 45)

Ghi rõ **những gì không làm** quan trọng ngang những gì làm: chặn việc phình tính năng giữa chừng (sơ đồ ghế, mã giảm giá, hoàn vé đều hấp dẫn nhưng mỗi thứ đủ cho vài buổi). MVP chọn đủ để luyện các kỹ thuật trong kế hoạch: cache, job nền, chống tranh chấp, idempotency, Outbox, Saga.

### F. Solution theo module (buổi 48)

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

### G. Nhiều DbContext, một database (buổi 48)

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

### H. Ánh xạ entity giàu (buổi 48)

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

### I. Optimistic concurrency bằng `xmin` (buổi 48)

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

### J. PostgreSQL chỉ nhận `DateTime` UTC (buổi 48)

Cột `DateTime` ánh xạ thành `timestamp with time zone`. Npgsql (từ 6.0) **từ chối** `DateTime` có `Kind = Local`: `Cannot write DateTime with Kind=Local to PostgreSQL type 'timestamp with time zone', only UTC is supported`. Luôn dùng `DateTime.UtcNow` (sau này thay bằng `TimeProvider` để test được).

### K. Identity chỉ xác thực, app tự phân quyền (buổi 49)

Đọc `Identity/docs/integration-guide.md` (mục 5–7) thấy hai điều **ngược với giả định ở #45**, đã sửa lại `design.md`:

| Giả định cũ | Thực tế | Sửa |
|---|---|---|
| Token có claim `role = organizer` | Token chỉ có `iss`, `aud`, `exp`, `sub`, `scope`, `client_id` | Bảng `events.organizers` (khóa `sub`) |
| Token có claim `email` | Access token không có email (không mã hóa nên cố ý để ít thông tin) | Booking gọi `/connect/userinfo` bằng access token khi giữ vé |

Vì sao role nằm ở app: mỗi app có role riêng (ban tổ chức chỉ có nghĩa với TicketHub); đổi role trong DB của app có hiệu lực **ngay**, còn role trong token phải chờ token hết hạn (15 phút).

### L. JwtBearer kiểm token thế nào (buổi 49)

```
Lần đầu:  TicketHub ──GET /.well-known/openid-configuration──► Identity
                    ──GET /.well-known/jwks (khóa công khai)──► Identity      (cache, tự tải lại khi Identity đổi khóa)
Mỗi request: Authorization: Bearer <JWT>
          TicketHub tự kiểm: chữ ký (bằng khóa công khai) · iss = Authority · aud = tickethub-api · exp chưa qua
          → không gọi Identity
```

| Cấu hình | Giá trị | Sai / thiếu thì |
|---|---|---|
| `Authority` | `https://localhost:7026/` | Không tải được khóa, issuer không khớp → 401 `The issuer '…' is invalid` |
| `Audience` | `tickethub-api` (= `Resource` của API scope trong Identity) | Token cấp cho API khác vẫn lọt vào |
| `MapInboundClaims = false` | | `sub` bị đổi tên thành `http://schemas.xmlsoap.org/ws/2005/05/identity/claims/nameidentifier` → `FindFirst("sub")` trả `null` |

Thêm policy kiểm **scope**: `aud` đúng nhưng client chỉ xin scope khác thì không cho dùng. Lưu ý `scope` là **một chuỗi** cách nhau bằng dấu cách.

→ bước 3

### M. Ba tầng kiểm tra, ba status code (buổi 49)

```
Request ──► Có token hợp lệ? ──không──► 401 Unauthorized   (xác thực: không biết bạn là ai)
               │ có
               ▼
            Là ban tổ chức? ──không──► 403 Forbidden      (phân quyền theo role)
               │ có
               ▼
            Sự kiện này của bạn? ──không──► 404 Not Found (phân quyền theo dữ liệu — chống IDOR)
```

- **401 vs 403**: 401 = "chưa biết bạn là ai" (thiếu / sai token); 403 = "biết bạn là ai nhưng không cho".
- **Role không đủ**: là ban tổ chức chỉ cho biết bạn *được tạo sự kiện*, chưa nói sự kiện **này** của ai. Kiểm chủ sở hữu ở service (`GetOwnedAsync`).
- **404 thay vì 403** cho sự kiện của người khác: không lộ "Id này có tồn tại" (như US-07).

→ bước 4, 6

### N. Policy và requirement tự viết (buổi 49)

Policy `organizer` = `RequireAuthenticatedUser` + `OrganizerRequirement`. `OrganizerRequirementHandler` tra DB: có `sub` trong `organizers` → `context.Succeed(...)`. Không cần `Fail()`: requirement không được Succeed là không đạt. Handler đăng ký **Scoped** vì dùng `IOrganizerDirectory` (DbContext).

### O. Đọc và ghi tách đường (buổi 49)

| | Ghi (command) | Đọc (query) |
|---|---|---|
| Lớp | `OrganizerEventService` → `IEventRepository` → entity `Event` | `IEventQueries` → `EventQueries` |
| Cách | Nạp entity (kèm hạng vé), gọi method có quy tắc, `SaveChanges` | `AsNoTracking` + `Select` thẳng ra DTO |
| Vì sao | Cần quy tắc nghiệp vụ, theo dõi thay đổi | Chỉ hiển thị: SQL lấy đúng cột, không tốn theo dõi |

Đây là CQRS ở mức nhẹ nhất — chưa cần MediatR hay database riêng cho đọc.

→ bước 5

---

## 3. Code & Kịch Bản Thực Hành (Code & Verify)

### A. Viết tài liệu thiết kế — `docs/design.md` (buổi 45)

**Đã tạo sẵn:**
- Repo `D:\MyData\MyProjects\TicketHub` (`git init`, nhánh `main`): `README.md`, [docs/design.md](https://github.com/Duon0402/TicketHub/blob/main/docs/design.md) — 8 mục: phạm vi, tác nhân, use case, user story, ERD, vòng đời đơn, kiến trúc, lộ trình tách service.
- Hai `TODO (bước 3)` trong mục 4 của `design.md`.

Mở `design.md` trong VS Code, bấm `Ctrl+Shift+V` (Markdown Preview) để xem sơ đồ Mermaid. Không hiện sơ đồ thì cài extension **Markdown Preview Mermaid Support**, hoặc xem trên GitHub sau khi push.

**Bước 1 — đọc phạm vi và use case** (mục 1–3 của `design.md`, mục 2.A, 2.E ở đây). Có use case nào bạn thấy thiếu cho một trang bán vé không? Ghi lại — thuộc MVP hay để sau?

**Bước 2 — đọc ERD** (mục 5 của `design.md`, mục 2.B). Tự đọc thành lời 4 quan hệ trong sơ đồ.

**Bước 3 — tự viết 2 user story (tự viết).** US-06 (xem danh sách sự kiện), US-07 (xem đơn của tôi) trong `design.md`, theo mẫu US-01…US-05.

**Bước 4 — soi các quyết định dữ liệu** (mục 2.C, 2.D). Trả lời các câu đoán dưới đây **trước** khi đọc đáp án.

**Đoán trước khi đọc đáp án:**
1. Nếu `ticket_inventory` (số vé còn) nằm ở module Events thì thao tác giữ vé gặp vấn đề gì?
2. Vì sao `order_items` lưu lại `ticket_type_name` và `unit_price` thay vì join sang bảng `ticket_types` khi cần?
3. Vì sao `order_items.ticket_type_id` **không** có khóa ngoại tới `ticket_types`?
4. TicketHub không có bảng `users`. Vậy làm sao biết đơn nào của ai, email gửi tới đâu?
5. `payments.idempotency_key` có ràng buộc duy nhất (UK) để làm gì?
6. Vì sao tách **Notification** thành service đầu tiên mà không phải Booking?

<details>
<summary>Đáp án (mở sau khi tự trả lời)</summary>

1. Giữ vé phải vừa trừ số còn (bảng Events) vừa tạo đơn (bảng Booking) → một thao tác sửa hai module / hai schema; module Booking phải ghi vào dữ liệu của Events (phá ranh giới), và khi tách service thì thành transaction phân tán, dễ lệch (trừ vé xong nhưng tạo đơn lỗi).
2. **Snapshot**: giá và tên có thể đổi sau khi đặt; đơn phải giữ đúng giá lúc mua. Ngoài ra Booking không được đọc bảng Events — có bản sao thì xem đơn không cần gọi sang module khác.
3. Khóa ngoại chéo schema trói hai module vào cùng một database; muốn tách Events / Booking thành service với database riêng thì phải gỡ. Tính đúng đắn giữ bằng nghiệp vụ (Booking chỉ tạo inventory khi nhận `TicketTypeCreated`).
4. JWT do Identity cấp có claim `sub` (Id người dùng), `email`, `name`. Đơn lưu `customer_id = sub`; email lấy từ claim lúc đặt (hoặc lưu kèm đơn). Người dùng là việc của Identity.
5. Chống **trừ tiền hai lần** khi client gửi lại cùng yêu cầu (bấm hai lần, timeout rồi thử lại): lần sau trùng key → database từ chối / trả kết quả lần trước thay vì tạo thanh toán mới.
6. Notification chỉ **nhận event**, không module nào gọi đồng bộ vào nó, không tham gia giữ vé / thanh toán → tách ra nếu lỗi thì chỉ chậm email, không hỏng đặt vé. Booking nằm giữa mọi luồng, nhiều gọi đồng bộ → tách cuối.

</details>

### B. Dựng solution, DbContext, migration (buổi 48)

**Đã tạo sẵn** (repo TicketHub):
- `TicketHub.slnx` + 13 project, reference đúng chiều; package EF Core, Npgsql, NamingConventions, HealthChecks.
- Domain: `Event`, `TicketType`, `TicketInventory`, `Order`, `OrderItem`, `Payment`, `DomainException`.
- `EventsDbContext` + 2 configuration (làm mẫu), `BookingDbContext`, `PaymentDbContext`, 3 hàm `Add…Module`.
- `Program.cs` ghép module + `/health`; `appsettings.Development.json` có connection string; cổng **5200**.
- `TODO (bước 4)`: `TicketInventoryConfiguration`, `OrderConfiguration`.
- Chưa có migration, chưa có database — bạn tạo ở bước 2, 5.

Chạy các lệnh ở thư mục `D:\MyData\MyProjects\TicketHub`, **một dòng một lệnh** (bẫy 4.H mục 12).

**Bước 1 — đọc cấu trúc (mục 2.F).** Mở `TicketHub.slnx` trong Visual Studio; xem reference của `TicketHub.Booking.Application` (vì sao có `Events.Contracts`?).

**Bước 2 — PostgreSQL bằng Docker (mục 2.G).**

```
docker run -d --name tickethub-db -e POSTGRES_PASSWORD=postgres -e POSTGRES_DB=tickethub -p 5432:5432 -v tickethub-pgdata:/var/lib/postgresql postgres:18-alpine
```

**Bước 3 — thử migration Booking khi chưa có cấu hình.**

```
dotnet ef migrations add InitialBooking --project src/Modules/Booking/TicketHub.Booking.Infrastructure --startup-project src/TicketHub.Api --context BookingDbContext --output-dir Persistence/Migrations
```

Đọc lỗi (câu đoán 1).

**Bước 4 — viết cấu hình Booking (mục 2.H, 2.I, tự viết).** `TicketInventoryConfiguration`, `OrderConfiguration` theo TODO, mẫu là 2 file cấu hình của Events.

**Bước 5 — tạo migration và database (mục 2.G).** Với từng module (thay `<Module>` / `<Project>` / `<Context>`):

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

### C. JWT từ Identity, phân quyền, CRUD sự kiện (buổi 49)

**Đã tạo sẵn:**
- **Identity** (repo khác): `appsettings.Development.json` thêm API scope `tickethub.api` (resource `tickethub-api`), client `tickethub-postman` (public, đăng nhập người dùng qua Postman) và `tickethub-tests` (confidential, `client_credentials`); secret của `tickethub-tests` trong user-secrets của Identity.
- **TicketHub**: entity `Organizer` + migration `AddOrganizers`; `Event.UpdateDetails`; Application (`IEventRepository`, `IEventsUnitOfWork`, `IEventQueries`, `IOrganizerDirectory`, `OrganizerEventService`, DTO); Infrastructure (repository, query, đăng ký DI); Api (`Endpoints/EventsEndpoints.cs`, `Endpoints/DevEndpoints.cs`, `Errors/DomainExceptionHandler.cs`, `Auth/*`); `scripts/get-test-token.ps1`; `TicketHub.Api.http`.
- `TODO (bước N)` ở 4 chỗ: `AuthExtensions` (bước 3), `OrganizerRequirementHandler` (bước 4), `EventQueries.GetPublishedAsync` (bước 5), `OrganizerEventService.GetOwnedAsync` (bước 6).

**Bước 1 — chạy Identity local** (terminal riêng, để chạy suốt buổi):

```
cd D:\MyData\MyProjects\Identity
dotnet run --project src/Identity.Server --launch-profile https
```

Mở `https://localhost:7026/.well-known/openid-configuration` → thấy `issuer`, `jwks_uri`.

**Bước 2 — lấy token và soi.** Ở `D:\MyData\MyProjects\TicketHub`:

```
.\scripts\get-test-token.ps1
```

Dán token vào [jwt.io](https://jwt.io) (token dev, không sao) → xem `iss`, `aud`, `scope`, `sub`, `exp`. Có `role` hay `email` không?

**Bước 3 — cấu hình JwtBearer (mục 2.L, tự viết).** `Auth/AuthExtensions.cs`. Trước khi viết: chạy API, gửi request "Có token nhưng chưa là ban tổ chức" trong `.http` → quan sát (câu đoán 1).

**Bước 4 — handler ban tổ chức (mục 2.N, tự viết).** `Auth/OrganizerRequirementHandler.cs`. Rồi trong `.http`: gọi `/api/organizer/events` (403) → `POST /api/dev/organizers/me` → gọi lại (200).

**Bước 5 — danh sách sự kiện (US-06, mục 2.O, tự viết).** `EventQueries.GetPublishedAsync`. Thử: tạo sự kiện → thêm hạng vé → mở bán → `GET /api/events`; thử `pageSize=1000`, `page=0`.

**Bước 6 — IDOR (mục 2.M).** Thêm một sự kiện của "người khác" thẳng vào database:

```
docker exec tickethub-db psql -U postgres -d tickethub -c "insert into events.events(id,title,venue,starts_at,status,organizer_id,created_at) values ('11111111-2222-3333-4444-555555555555','Của người khác','HCM','2027-02-01T00:00:00Z','Draft','someone-else',now())"
```

Gửi `PUT /api/organizer/events/11111111-2222-3333-4444-555555555555` bằng token của bạn → quan sát, rồi **sửa** `GetOwnedAsync` (tự viết) và gửi lại.

**Bước 7 (tùy chọn) — đăng nhập bằng tài khoản thật qua Postman.** Authorization → OAuth 2.0 → Grant type *Authorization Code (With PKCE)*, Auth URL `https://localhost:7026/connect/authorize`, Token URL `https://localhost:7026/connect/token`, Client ID `tickethub-postman`, Scope `openid profile email tickethub.api`, bật *Authorize using browser* (callback `https://oauth.pstmn.io/v1/callback`). Token này có `sub` là Guid người dùng.

**Đoán trước khi chạy:**
1. Bước 3 chưa làm (JwtBearer không có `Authority`, `Audience`): gửi token hợp lệ → status code? lỗi gì?
2. Bước 2: token có claim `role` / `email` không?
3. Quên `MapInboundClaims = false`: `http.User.FindFirst("sub")` trả gì?
4. Bước 4: token hợp lệ, chưa có trong `organizers` → 401 hay 403? Sau `dev/organizers/me`?
5. Bước 6 trước khi sửa: `PUT` sự kiện của người khác → ? Sau khi sửa → ?
6. Thêm hạng vé vào sự kiện **đã lưu** khi `TicketType.Id` là Guid sinh trong code mà cấu hình **không** có `ValueGeneratedNever()` → ?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. **401**, header `WWW-Authenticate: Bearer error="invalid_token", error_description="The issuer 'https://localhost:7026/' is invalid"` — JwtBearer không biết issuer / khóa nào là hợp lệ.
2. **Không**: `iss`, `exp`, `iat`, `aud = tickethub-api`, `scope = tickethub.api`, `jti`, `sub = tickethub-tests`, `name`, `client_id`… — không `role`, không `email` (mục 2.K).
3. `null` — handler mặc định đổi `sub` thành `http://schemas.xmlsoap.org/ws/2005/05/identity/claims/nameidentifier`; `GetSub()` ném `InvalidOperationException` → 500.
4. **403** (đã xác thực, chưa đủ quyền); sau khi tự đăng ký → **200**, `[]`. Chỉ đổi dữ liệu trong DB, không cần token mới.
5. Trước khi sửa: **204** — sửa được sự kiện của người khác (IDOR). Sau khi sửa: **404**.
6. **409** từ `DomainExceptionHandler`: `DbUpdateConcurrencyException: The database operation was expected to affect 1 row(s), but actually affected 0 row(s)` — EF coi khóa Guid là "database sinh", thấy entity con mới đã có khóa → tưởng đã tồn tại → `UPDATE` thay vì `INSERT`. Gặp thật khi soạn bài; đã sửa bằng `ValueGeneratedNever()` cho mọi khóa Guid sinh trong code (bẫy 4.M).

</details>

---

## 4. Bẫy thường gặp & Best Practices (Gotchas)

### A. User story không có "để…" (buổi 45)

- **Vấn đề**: "Là khách, tôi muốn giữ vé" — thiếu lý do → không biết giữ bao lâu, giữ bao nhiêu, có cần nhả không.
- **Best Practice**: luôn có vế "để…"; quyết định kỹ thuật (10 phút, tối đa 4 vé) truy được về lý do đó.

### B. Tiêu chí chấp nhận chung chung (buổi 45)

- **Vấn đề**: "Giữ vé hoạt động đúng", "hiển thị nhanh" → không test được, mỗi người hiểu một kiểu.
- **Best Practice**: số liệu và trạng thái cụ thể, có đường lỗi; mỗi tiêu chí viết được thành một test.

### C. Chia module theo bảng thay vì theo nghiệp vụ (buổi 45)

- **Vấn đề**: "bảng `ticket_types` thuộc Events nên mọi thứ liên quan vé để Events" → giữ vé chạm hai module.
- **Best Practice**: hỏi "ai thay đổi dữ liệu này theo nghiệp vụ của mình"; chấp nhận một khái niệm (hạng vé) xuất hiện ở hai module với hai vai trò (danh mục / tồn kho).

### D. Khóa ngoại và join chéo module (buổi 45)

- **Vấn đề**: tiện tay thêm FOREIGN KEY / join giữa schema `booking` và `events` → monolith "dính", tách service phải đập lại.
- **Best Practice**: tham chiếu bằng Id, dữ liệu cần thì lấy qua `Contracts` hoặc lưu bản sao.

### E. Phạm vi không có "ngoài phạm vi" (buổi 45)

- **Vấn đề**: thêm dần sơ đồ ghế, mã giảm giá… → project kéo dài, không xong bản nào để đưa vào CV.
- **Best Practice**: bảng "Trong / Ngoài MVP" ngay từ đầu; thêm tính năng = sửa tài liệu + ghi lý do (mục 8 `design.md`).

### F. `dotnet ef` không biết chọn context / project nào (buổi 48)

- **Vấn đề**: nhiều DbContext, migration nằm ở project khác `Api` → thiếu `--context` báo `More than one DbContext was found`; thiếu `--startup-project` không đọc được connection string.
- **Best Practice**: lệnh đủ 3 tham số `--project`, `--startup-project`, `--context`; ghi sẵn vào README của repo.

### G. Dùng chung bảng lịch sử migration (buổi 48)

- **Vấn đề**: mặc định mọi context ghi `public.__EFMigrationsHistory` (câu 3).
- **Best Practice**: `MigrationsHistoryTable("__ef_migrations_history", schema)` cho từng module.

### H. Khóa ngoại chéo module do thói quen (buổi 48)

- **Vấn đề**: thêm navigation `OrderItem.TicketType` cho tiện → Booking reference Events.Domain, migration sinh khóa ngoại chéo schema.
- **Best Practice**: chỉ lưu Id + bản sao dữ liệu; khóa ngoại chỉ trong module.

### I. `DateTime.Now` với PostgreSQL (buổi 48)

- **Vấn đề**: câu 6 — lỗi lúc lưu, không phải lúc biên dịch.
- **Best Practice**: `DateTime.UtcNow` / `TimeProvider`; hiển thị giờ Việt Nam là việc của client.

### J. Chạy app sai thư mục (buổi 48)

- **Vấn đề**: chạy file `.exe` / `dotnet <dll>` từ thư mục khác → content root sai, không đọc được `appsettings.Development.json` → `Connection string 'TicketHub' is missing` (gặp khi soạn bài).
- **Best Practice**: `dotnet run --project src/TicketHub.Api` (content root = thư mục project) hoặc truyền connection string qua biến môi trường `ConnectionStrings__TicketHub`.

### K. Tin role / email trong token mà không đọc tài liệu IdP (buổi 49)

- **Vấn đề**: thiết kế #45 giả định token có `role`, `email` → viết code đọc claim không tồn tại, mọi người đều 403.
- **Best Practice**: đọc tài liệu tích hợp của IdP, soi token thật trên jwt.io trước khi thiết kế phân quyền.

### L. Quên `Audience` (buổi 49)

- **Vấn đề**: không kiểm `aud` → token Identity cấp cho API khác (cùng issuer) cũng gọi được TicketHub.
- **Best Practice**: `Audience` = resource riêng của API + policy kiểm scope.

### M. Khóa Guid sinh trong code thiếu `ValueGeneratedNever()` (buổi 49)

- **Vấn đề**: câu đoán 6 — lỗi chỉ lộ khi thêm entity con vào entity đã lưu (tạo mới cả cụm thì không sao), báo lỗi concurrency gây hiểu nhầm.
- **Best Practice**: khóa sinh trong code (`Guid.CreateVersion7()`) → `ValueGeneratedNever()`.

### N. Chỉ kiểm role, quên kiểm chủ sở hữu (buổi 49)

- **Vấn đề**: bước 6 — có role là sửa được mọi bản ghi (IDOR, OWASP API #1 "Broken Object Level Authorization").
- **Best Practice**: mọi thao tác trên bản ghi cụ thể kiểm cả quyền theo dữ liệu; trả 404.

### O. Trả 500 cho lỗi nghiệp vụ (buổi 49)

- **Vấn đề**: `DomainException` không được bắt → 500, client không biết sai gì.
- **Best Practice**: `IExceptionHandler` đổi `DomainException` → 400, `DbUpdateConcurrencyException` → 409, dạng ProblemDetails (RFC 9457).

### P. Kẹp `page` / `pageSize` xong lại dùng giá trị thô (buổi 49)

- **Vấn đề**: gặp khi làm bước 5 — tính `page = Math.Max(...)`, `pageSize = Math.Clamp(...)` nhưng `Skip/Take` vẫn dùng `query.Page` / `query.PageSize` → `pageSize=1000` lấy 1000 dòng, `page=0` → `OFFSET` âm → Postgres lỗi → 500; response ghi `pageSize: 50` mà trả 1000 dòng. Thêm: `OrderBy` chỉ theo `StartsAt` → hai sự kiện cùng giờ có thứ tự tùy ý, các trang có thể trùng / sót dòng.
- **Best Practice**: dùng biến đã kẹp ở mọi chỗ; thứ tự lọc → sắp xếp → phân trang → `Select` DTO; `ORDER BY` kết thúc bằng một cột duy nhất (`ThenBy(Id)`).

---

## 5. Câu hỏi tự vấn kiểm tra (Self-Check Q&A)

**Câu hỏi 1 (buổi 45): Use case và user story khác nhau thế nào? Tiêu chí chấp nhận tốt cần gì?**

- **Trả lời**:
  - Use case: hệ thống **làm được gì, cho ai** — danh sách chức năng nhìn từ ngoài, chưa liên quan code ("UC-05 Giữ vé — Khách"); dùng vẽ phạm vi, chia module.
  - User story: **nhu cầu và lý do** của người dùng — "Là … tôi muốn … để …"; nói muốn gì và vì sao, không nói bấm nút nào.
  - Tiêu chí chấp nhận: điều kiện cụ thể để story coi là xong. Tốt khi: có số liệu / trạng thái cụ thể; có đường lỗi và trường hợp đặc biệt; mỗi tiêu chí viết được thành một test.

**Câu hỏi 2 (buổi 45): Vì sao số vé còn (`ticket_inventory`) thuộc Booking chứ không thuộc Events, dù hạng vé do Events tạo?**

- **Trả lời**:
  - Ai thay đổi dữ liệu theo nghiệp vụ của mình thì sở hữu: Events quyết định số **phát hành**; số **đang giữ / đã bán** đổi theo đặt vé, nhả vé, thanh toán — nghiệp vụ Booking.
  - Giữ vé = kiểm tra + trừ + tạo đơn phải trọn vẹn → nằm trong một schema, một transaction. Để ở Events thì một thao tác chạm hai module: dễ "mất vé" khi bước sau lỗi, tách service phải dùng Saga.
  - Hai module nối bằng event `TicketTypeCreated` (Events phát, Booking tạo dòng tồn kho).

**Câu hỏi 3 (buổi 45): Kể 2 kỹ thuật giữ ranh giới dữ liệu giữa các module trong TicketHub và lợi ích khi tách service sau này.**

- **Trả lời**:
  - Tham chiếu bằng Id, không khóa ngoại chéo module → database không trói hai module; tách service mang schema đi không phải gỡ ràng buộc.
  - Mỗi module chỉ đọc / ghi bảng của mình, không join chéo → tách service không phải viết lại truy vấn.
  - Cần dữ liệu module khác: gọi qua `Contracts` (sau đổi thành HTTP client) hoặc lưu bản sao (`order_items` giữ tên / giá, `orders` giữ email) → không cần gọi sang, service kia chết vẫn chạy.
  - Ranh giới cứng từ khi còn monolith → tách (#62) chủ yếu đổi cách giao tiếp, không đập lại dữ liệu.

**Câu hỏi 4 (buổi 48): Vì sao mỗi module có DbContext và schema riêng thay vì một `AppDbContext` chung? `MigrationsHistoryTable` dùng để làm gì?**

- **Trả lời**:
  - Nghiệp vụ và bảng của module gói gọn trong module → tách service dễ. `AppDbContext` chung chứa mọi `DbSet` → Booking gõ được `db.Events…`, join bảng module khác; DbContext riêng thì không có `DbSet` của module khác → ranh giới do code giữ.
  - `MigrationsHistoryTable(..., schema)`: bảng lịch sử migration nằm trong schema của module thay vì chung `public.__EFMigrationsHistory` → dữ liệu và lịch sử đi cùng nhau (xóa schema tạo lại không bị EF tưởng đã chạy; tách service mang theo lịch sử).

**Câu hỏi 5 (buổi 48): Entity dùng `private set`, constructor private, `IReadOnlyList` — EF Core vẫn đọc / ghi được bằng cách nào?**

- **Trả lời**:
  - Code nghiệp vụ chỉ đổi trạng thái qua method public; EF **không** gọi method mà dùng reflection: constructor private không tham số để tạo object, private setter để gán cột, field `_ticketTypes` (tìm theo quy ước tên) để nạp danh sách con.
  - `private` chặn code của mình, không chặn EF.

**Câu hỏi 6 (buổi 48): `xmin` + `IsRowVersion()` chống bán quá thế nào? Người dùng thứ hai nhận gì và nên xử lý ra sao?**

- **Trả lời**:
  - EF nhớ `xmin` lúc đọc, lưu bằng `UPDATE … WHERE … AND xmin = <lúc đọc>`. Đã có người sửa → 0 dòng → `DbUpdateConcurrencyException`; người sau không ghi đè → không bán quá (optimistic: không khóa khi đọc, kiểm khi lưu).
  - Không bắt → 500. Đúng: bắt, đọc lại tồn kho, thử lại `Reserve` 2–3 lần; còn đủ → thành công; không đủ → `DomainException` → 409 "chỉ còn X vé".

**Câu hỏi 7 (buổi 49): JwtBearer kiểm một access token như thế nào? Có gọi về Identity mỗi request không? `Authority`, `Audience` để làm gì?**

- **Trả lời**: Không chỉ decode (base64 ai cũng đọc được) mà kiểm 4 thứ: **chữ ký** (bằng public key của Identity), `iss`, `aud`, `exp`. Không gọi Identity mỗi request: lần đầu tải `{Authority}/.well-known/openid-configuration` + bộ khóa (JWKS) rồi cache, sau đó kiểm cục bộ — nhanh, nhưng token đã cấp không thu hồi được tới khi hết hạn (nên sống ngắn). `Authority` = **ai phát hành** token (địa chỉ Identity: tìm khóa + so `iss`). `Audience` = token **cấp cho ai dùng** (API nhận token), không phải người gọi (người gọi là `sub` / `client_id`) — không kiểm thì token cấp cho API khác cùng issuer cũng dùng được. Ví von vé máy bay: `iss` hãng phát hành, `aud` chuyến bay, `sub` hành khách, chữ ký là con dấu chống giả.

**Câu hỏi 8 (buổi 49): 401, 403, 404 trong TicketHub khác nhau thế nào? Vì sao sửa sự kiện của người khác trả 404 chứ không phải 403?**

- **Trả lời**: **401** — không biết bạn là ai (thiếu token, sai chữ ký, hết hạn). **403** — biết bạn là ai nhưng không đủ quyền (thiếu scope `tickethub.api`, chưa có trong `organizers`). **404** — không tìm thấy. Sự kiện của người khác trả 404 để **không lộ sự tồn tại**: 403 ngầm nói "id này có thật", kẻ tấn công dò id hàng loạt (enumeration) sẽ biết sự kiện nháp của người khác. Vì vậy `GetOwnedAsync` gộp "không tồn tại" và "không phải của bạn" vào **cùng một nhánh** `return null` (GitHub cũng trả 404 cho repo private của người khác).

**Câu hỏi 9 (buổi 49): Vì sao role "ban tổ chức" lưu trong database của TicketHub thay vì trong token?**

- **Trả lời**: (1) Role là của từng app — Identity chỉ xác thực "bạn là ai"; nhét role mọi app vào Identity thì Identity bị gắn chặt vào từng app. (2) Cấp / gỡ quyền **có hiệu lực ngay**; role trong token thì gỡ quyền xong người đó vẫn dùng được tới khi token hết hạn. Cái giá: mỗi request một truy vấn DB → giảm bằng cache (buổi Redis), nhớ xóa cache khi đổi quyền.

---

## 6. Các buổi trong mục

- [x] **Buổi 45:** Chốt ý tưởng TicketHub — use case, user story, ERD, cấu trúc solution *(mục 2.A–E, 3.A, 4.A–E)*
- [x] **Buổi 48:** Dựng solution, DbContext, migration, các entity chính *(mục 2.F–J, 3.B, 4.F–J)*
- [x] **Buổi 49:** CRUD chính, xác thực bằng JWT từ Identity và phân quyền theo role *(mục 2.K–O, 3.C, 4.K–P)*
- [ ] **Buổi 110:** PROJECT — luồng đặt vé: tồn kho qua event, giữ vé (UC-05), thanh toán (UC-06) *(đang học — nháp: [drafts/buoi-110.md](drafts/buoi-110.md))*
