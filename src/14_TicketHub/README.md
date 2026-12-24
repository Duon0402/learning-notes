# Mục 14: Project TicketHub — thiết kế, dựng solution, JWT và phân quyền

> Kế hoạch TECH: khối project cá nhân (#45 → #48 → #49), học ngay sau Docker (#31) và Clean Architecture (#79); #110 (luồng đặt vé, bổ sung 16/11/2026) học sau #46.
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

  - *(Buổi 110)* Cho hai module nói chuyện đúng quy tắc modular monolith: **interface trong `Contracts`** (gọi đồng bộ) và **integration event** (báo tin, không chờ ai).
  - *(Buổi 110)* Tự viết **bus event trong process** tối giản; hiểu giới hạn của nó (nền cho Outbox #68, RabbitMQ #64–65).
  - *(Buổi 110)* Viết **handler idempotent**; bổ sung dữ liệu cũ bằng cách phát lại event.
  - *(Buổi 110)* Viết use case **giữ vé** (US-01): kiểm tra qua module khác, trừ tồn kho + tạo đơn trong **một transaction**, **không bao giờ bán quá** khi nhiều người giữ cùng lúc.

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

### P. Module gọi nhau thế nào (buổi 110)

Quy tắc (design.md mục 6): module chỉ reference **`Contracts`** của module khác; không reference `Domain` / `Infrastructure`, không đọc bảng của nhau.

| Kiểu | Khi nào | TicketHub |
|---|---|---|
| **Interface trong Contracts** (đồng bộ, có kết quả) | Cần câu trả lời ngay để làm tiếp | Booking hỏi Events: `IEventsModule.GetTicketTypesForBookingAsync` (tên, giá, sự kiện đang bán?) |
| **Integration event** (báo tin, không chờ) | "Chuyện này vừa xảy ra", module phát không cần biết ai nghe | Events phát `TicketTypeCreated` → Booking tạo tồn kho |

```mermaid
flowchart LR
    subgraph Events
        S["OrganizerEventService"] --> C1["Events.Contracts: TicketTypeCreated, IEventsModule"]
        I["EventsModuleApi"]
    end
    subgraph Booking
        H["TicketTypeCreatedHandler"]
        B["BookingService.HoldAsync"]
    end
    C1 -- "event" --> H
    B -- "IEventsModule" --> I
```

Events không biết Booking tồn tại (chỉ phát event); Booking chỉ biết `Events.Contracts`. Khi tách service: interface → HTTP, event → RabbitMQ — code nghiệp vụ không đổi.

### Q. Bus event trong process (buổi 110)

```csharp
// SharedKernel
public interface IIntegrationEvent;
public interface IIntegrationEventPublisher
{
    Task PublishAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken) where TEvent : IIntegrationEvent;
}
public interface IIntegrationEventHandler<in TEvent> where TEvent : IIntegrationEvent
{
    Task HandleAsync(TEvent integrationEvent, CancellationToken cancellationToken);
}

// Api: tìm mọi handler trong DI, gọi lần lượt — cùng request, cùng scope
public class InProcessIntegrationEventPublisher(IServiceProvider services) : IIntegrationEventPublisher
{
    public async Task PublishAsync<TEvent>(TEvent e, CancellationToken ct) where TEvent : IIntegrationEvent
    {
        foreach (var handler in services.GetServices<IIntegrationEventHandler<TEvent>>())
        {
            await handler.HandleAsync(e, ct);
        }
    }
}
```

```mermaid
sequenceDiagram
    participant API as POST ticket-types
    participant EV as OrganizerEventService
    participant EDB as events schema
    participant BUS as Publisher
    participant BK as TicketTypeCreatedHandler
    participant BDB as booking schema
    API->>EV: AddTicketTypeAsync
    EV->>EDB: SaveChanges - hạng vé đã lưu
    EV->>BUS: PublishAsync TicketTypeCreated
    BUS->>BK: HandleAsync
    BK->>BDB: SaveChanges - tồn kho
    BK-->>API: xong, 201
```

**Giới hạn** (đã thử): event không được lưu, handler chạy trong cùng request **sau khi** Events đã lưu → handler lỗi thì request trả **500**, nhưng hạng vé **đã nằm trong DB** còn tồn kho **không có** — hai module lệch nhau. Process sập giữa hai `SaveChanges` cũng vậy. Cách chữa thật: **Outbox** (#68) — ghi event vào bảng cùng transaction với dữ liệu, worker gửi sau, thử lại tới khi thành công. Tạm thời: handler idempotent + phát lại (mục S).

Không dùng MediatR: từ v13 cùng license Lucky Penny với AutoMapper (mục 19); bus tự viết vài dòng, buổi #64 thay phần cài đặt bằng MassTransit.

### R. Handler idempotent (buổi 110)

Cùng một event có thể tới **nhiều lần** (phát lại để bổ sung dữ liệu, RabbitMQ giao lại khi chưa ack, Outbox gửi lại sau lỗi mạng) → handler xử lý lần 2 phải **không đổi gì, không lỗi**:

```csharp
if (await store.InventoryExistsAsync(e.TicketTypeId, ct))
{
    return;                               // đã có → bỏ qua
}
store.AddInventory(new TicketInventory(e.TicketTypeId, e.EventId, e.Quantity));
await store.SaveChangesAsync(ct);
```

Khóa chính `ticket_inventory.ticket_type_id` là lớp chặn cuối nếu hai bản cùng event chạy đồng thời.

### S. Bổ sung dữ liệu cũ (backfill) (buổi 110)

Hạng vé tạo **trước** khi có event chưa có tồn kho. Không viết SQL riêng mà **phát lại** `TicketTypeCreated` cho mọi hạng vé → đi qua đúng handler (cùng quy tắc), idempotent nên chạy bao nhiêu lần cũng được. Đã thử: lần 1 `inventoryBefore 0 → inventoryAfter 7`, lần 2 `7 → 7`. Endpoint dev: `POST /api/dev/booking/backfill-inventory`.

### T. Use case giữ vé (buổi 110)

```mermaid
flowchart TD
    R["HoldTicketsRequest"] --> V["ValidationFilter: 1–10 hạng, mỗi hạng 1–4 vé, không lặp"]
    V --> E["IEventsModule: tên, giá, đang bán?, chưa diễn ra?"]
    E --> I["Nạp tồn kho các hạng vé - một truy vấn"]
    I --> O["Order.Place + Reserve + AddItem"]
    O --> S["Một SaveChanges: trừ tồn kho + tạo đơn"]
```

- Đọc Events qua interface (DbContext của Events, **không** chung transaction) — chỉ đọc nên không sao; mọi **ghi** nằm trong schema `booking` → **một** transaction (lý do design.md đặt tồn kho ở Booking).
- `order_items` lưu **bản sao** tên / giá lúc giữ: Events đổi giá sau đó không làm sai đơn cũ.
- Kiểm tra theo trạng thái → `DomainException` → 400: sự kiện chưa mở bán (`Event is not on sale`), đã diễn ra, hết vé (`Only 1 tickets left` — đã thử); `Order.AddItem` chặn > 4 vé / hạng.

### U. Chống bán quá khi nhiều người giữ cùng lúc (buổi 110)

Hai request cùng đọc tồn kho "còn 2", cùng trừ 2 → nếu cả hai lưu được thì bán 4 vé trên 2. Các cách:

| Cách | Làm gì | Ghi chú |
|---|---|---|
| **Optimistic concurrency** (`xmin`) — TicketHub | `UPDATE ... WHERE ticket_type_id = @id AND xmin = @cũ`; 0 dòng → `DbUpdateConcurrencyException` → **409** | Không khóa; người thua thử lại. Đã có sẵn `TicketInventory.Version` |
| UPDATE nguyên tử có điều kiện | `UPDATE ticket_inventory SET reserved = reserved + 2 WHERE ... AND quantity - reserved - sold >= 2` | Một câu SQL, không cần đọc trước; logic nằm ngoài domain |
| Pessimistic (`SELECT ... FOR UPDATE`) | Khóa dòng tới hết transaction | Người sau **chờ** thay vì lỗi; dễ nghẽn khi bán vé hot |
| Redis `DECRBY` | Đếm vé trong Redis | Rất nhanh; phải đồng bộ với DB |

Đã thử (request song song giữ 2 vé cuối của hạng vé 2 vé): một **201**; người thua nhận **400** `Only 0 tickets left` khi đọc sau lúc người thắng đã lưu (thường gặp), hoặc **409** `"The data was changed by someone else, please retry"` khi hai bên cùng đọc trước khi ai lưu (cửa sổ hẹp — `xmin` chặn). DB luôn `quantity 2 / reserved 2`, **1** dòng `order_items` — không bán quá.

### V. Luồng thanh toán qua ba module (buổi 110)

```mermaid
sequenceDiagram
    participant K as Khách
    participant BK as BookingService
    participant PM as PaymentService
    participant GW as FakeGateway
    participant H as Handler của Booking
    K->>BK: POST /api/orders/id/pay
    BK->>BK: của tôi? Pending? chưa hết hạn?
    BK->>PM: IPaymentModule.PayAsync(orderId, total)
    PM->>PM: đã có payment key order-id? → trả kết quả cũ
    PM->>GW: POST /charges, Idempotency-Key order-id
    GW-->>PM: 200 / 402 / 5xx / timeout
    PM->>PM: lưu payment (UNIQUE key)
    PM->>H: PaymentSucceeded hoặc PaymentFailed
    H->>H: Confirm + ConfirmSale, hoặc MarkPaymentFailed + Release
    BK-->>K: trạng thái đơn
```

- Booking → Payment: **interface** `IPaymentModule` (cần biết kết quả ngay để trả lời khách). Payment → Booking: **event** `PaymentSucceeded` / `PaymentFailed` (design.md mục 6) — buổi #69 biến luồng này thành Saga giữa hai service.
- Handler chạy trong cùng request, cùng DbContext của Booking → sửa **chính** đối tượng đơn mà `PayAsync` đang giữ → `PayAsync` đọc `order.Status` là thấy `Confirmed` / `PaymentFailed`.

### W. Kết quả thanh toán có ba trạng thái (buổi 110)

| Cổng trả | Nghĩa | TicketHub | Đã thử |
|---|---|---|---|
| 200 | Đã trừ tiền | `Succeeded` → `Confirmed`, vé "giữ" → "đã bán" | `5/2/0 → 5/0/2` (quantity / reserved / sold) |
| **4xx** (402 `card_declined`) | Từ chối **rõ ràng**, chắc chắn không trừ | `Failed` → `PaymentFailed`, **nhả vé ngay** | `5/2/0 → 5/0/0` |
| **5xx** sau khi hết retry | Cổng trục trặc — **không biết** | `Unknown` → **503**, đơn giữ `Pending` | luôn 500 → 503 sau 2,5 giây |
| Timeout / mạch mở | **Không biết** (buổi 41: client bỏ cuộc ≠ server dừng) | `Unknown` → **503**, đơn `Pending` | chậm 15 giây → 503 sau ~14 giây (13,9); **cổng vẫn trừ tiền** sau đó |

Coi "không biết" là thất bại → nhả vé + khách thanh toán lại bằng key khác → **trừ tiền hai lần** (lần đầu thực ra đã thành công). Đúng: giữ `Pending`, cho thử lại **cùng key**; đơn còn treo thì hết hạn giữ vé (job #46) + đối soát với cổng.

Lần đầu dựng khung, mình (Claude) coi mọi lỗi của cổng là `Failed`: thử chế độ `fail` cho ra 503 thay vì `PaymentFailed` vì mạch ngắt giữa chừng → nhận ra 5xx không phải "thất bại rõ ràng" → thêm `decline` (402) và tách 4xx / 5xx.

### X. Idempotent ở ba lớp (buổi 110)

| Lớp | Cơ chế | Chặn được |
|---|---|---|
| Booking | Đơn đã `Confirmed` → trả `AlreadyPaid`, không gọi Payment | Bấm lần 2 sau khi xong (đã thử: không gọi cổng) |
| Payment | Key cố định `order-{orderId}`: có payment rồi → trả kết quả cũ; `UNIQUE (idempotency_key)` + bắt lỗi vi phạm | Hai request đồng thời cùng lưu payment |
| Cổng | Header `Idempotency-Key` cùng giá trị → trả lại lần trừ cũ | Retry của Polly; thử lại sau `Unknown` (đã thử: `charges` vẫn 1) |

Key **theo đơn**, không phải ngẫu nhiên mỗi lần bấm: một đơn chỉ được trả tiền một lần, dù khách bấm bao nhiêu lần, từ bao nhiêu tab.

### Y. Hết hạn và tranh chấp với job nhả vé (buổi 110)

- `PayAsync` chặn `now >= ExpiresAt` (job #46 có thể chưa kịp chuyển `Expired`) → 400 `Order has expired` (đã thử). `Order.Confirm` cũng kiểm tra lại.
- Vẫn còn khe: khách bấm thanh toán ở giây 9:59, cổng trả lời ở giây 10:05, job đã chuyển đơn sang `Expired` và nhả vé → **tiền đã trừ, đơn hết hạn**. Handler không tự sửa được → `LogCritical(... needs refund)`. Xử lý thật: **bù trừ** (hoàn tiền tự động) — Saga, buổi #69; hoặc gia hạn giữ vé khi bắt đầu thanh toán.

### Z. Tồn kho theo vòng đời đơn (buổi 110)

| Sự kiện | `TicketInventory` | Đơn |
|---|---|---|
| Giữ vé | `Reserve(n)`: reserved + n | `Pending` |
| Thanh toán thành công | `ConfirmSale(n)`: reserved − n, sold + n | `Confirmed` |
| Thẻ bị từ chối | `Release(n)`: reserved − n | `PaymentFailed` |
| Hết hạn (job #46) | `Release(n)` | `Expired` (đã thử với đơn thật: 5 giây sau khi quá hạn, chu kỳ 10 giây) |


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
4. Access token do Identity cấp có claim `sub` (Id người dùng) nhưng **không có `email`** (đã thử, xem 2.K). Đơn lưu `customer_id = sub`; email lấy qua `/connect/userinfo` lúc giữ vé rồi lưu kèm đơn. Người dùng là việc của Identity.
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

### D. Phần 1 — tồn kho qua event, giữ vé — TicketHub (buổi 110)

**Đã làm sẵn:**
- `SharedKernel/IntegrationEvents.cs`: `IIntegrationEvent`, `IIntegrationEventPublisher`, `IIntegrationEventHandler<T>`.
- `Events.Contracts`: `TicketTypeCreated`, `IEventsModule` + `BookableTicketType`; `Events.Infrastructure/EventsModuleApi` (cài đặt); `OrganizerEventService.AddTicketTypeAsync` phát `TicketTypeCreated` sau khi lưu.
- `Api/Messaging/InProcessIntegrationEventPublisher` (đăng ký Scoped).
- `Booking.Application`: `IBookingStore`, DTO, `HoldTicketsRequestValidator`, khung `TicketTypeCreatedHandler`, khung `BookingService` (`GetMyOrderAsync` xong sẵn); `Booking.Infrastructure/Persistence/BookingStore`; đăng ký trong `BookingModule`.
- `Api/Endpoints/BookingEndpoints.cs`: `POST /api/orders` (giữ vé, `ValidationFilter`), `GET /api/orders/{id}` (đơn của tôi, khác → 404).
- Dev: `POST /api/dev/booking/backfill-inventory`.
- Sửa nhỏ `ValidationFilter` (buổi 44): key lỗi lồng nhau `items[0].quantity` (trước đó `items[0].Quantity`).

**Bạn viết** (`TODO (buổi #110)`):
1. `TicketTypeCreatedHandler.HandleAsync` — idempotent.
2. `BookingService.HoldAsync` — hỏi Events, kiểm tra, nạp tồn kho, `Place` + `Reserve` + `AddItem`, một `SaveChanges`.

Chạy thử (TicketHub 5200 + token): `POST /api/dev/booking/backfill-inventory` (2 lần) → tạo sự kiện + hạng vé 3 vé (xem `booking.ticket_inventory`) → giữ khi còn nháp → mở bán → giữ 2 → giữ thêm 2 → hai request song song cho vé cuối (hạng vé 2 vé, PowerShell `Start-Job` hoặc hai cửa sổ `.http`).

**Đoán trước khi chạy:**
1. Gọi `backfill-inventory` hai lần liên tiếp (DB có 7 hạng vé, chưa có tồn kho). `inventoryBefore / inventoryAfter` mỗi lần là bao nhiêu?
2. Thêm hạng vé 3 vé cho sự kiện nháp. Dòng tồn kho có ngay trong cùng request không? `quantity / reserved` bao nhiêu?
3. Giữ 1 vé khi sự kiện **còn nháp** → mã gì, thông báo gì?
4. Sau khi mở bán: giữ 2 vé (còn 3) → ? Giữ thêm 2 vé → ?
5. Hạng vé chỉ 2 vé, **hai request song song** cùng giữ 2 vé → mỗi request nhận gì? DB `reserved` và số dòng `order_items` bao nhiêu?
6. Nếu `TicketTypeCreatedHandler` ném exception (Booking lỗi) khi ban tổ chức thêm hạng vé: response mã gì? Hạng vé có được lưu không? Tồn kho thì sao? Chữa thế nào?
7. `{"items":[{"ticketTypeId":"<id>","quantity":5},{"ticketTypeId":"<cùng id>","quantity":1}]}` → bao nhiêu lỗi, key lỗi là gì?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. Lần 1: `inventoryBefore 0`, `inventoryAfter 7`; lần 2: `7 → 7` — handler idempotent, phát lại không tạo trùng.
2. **Có**, ngay trong request thêm hạng vé (bus chạy đồng bộ trong process): `quantity 3 / reserved 0`.
3. **400** `"Business rule violated"`, `"detail": "Event is not on sale"`.
4. Giữ 2: **201** `{ orderId, expiresAt (+10 phút), total: 1000000 }`; giữ thêm 2: **400** `"Only 1 tickets left"`.
5. Một **201**; người thua nhận **một trong hai**, tùy thời điểm: **400** `"Only 0 tickets left"` nếu đọc tồn kho **sau** khi người thắng đã lưu (trường hợp thường gặp — đã thử 3 lượt × 3 request song song: `201 400 400`), hoặc **409** `"The data was changed by someone else, please retry"` nếu hai bên **cùng đọc trước** khi ai kịp lưu (`DbUpdateConcurrencyException` nhờ `xmin` — đã thử, cần chèn 1,5 giây chờ giữa đọc và lưu mới thấy). Cả hai trường hợp: DB `quantity 2 / reserved 2`, **1** dòng `order_items` — không bán quá; transaction của người thua rollback nên đơn của họ không hề được tạo.
6. **500**; hạng vé **đã lưu** (Events `SaveChanges` xong trước khi phát event), tồn kho **không có** → hai module lệch nhau, hạng vé không giữ được. Chữa tạm: `backfill-inventory` (idempotent); chữa thật: Outbox (#68) — event lưu cùng transaction, gửi lại tới khi handler thành công.
7. **400** với 2 lỗi: `items` → `order.items.duplicate_ticket_type`, `items[0].quantity` → `order.item.quantity_out_of_range` (key lồng nhau camelCase sau khi sửa `ValidationFilter`).

</details>

### E. Thanh toán đơn — TicketHub + FakeGateway (buổi 110)

**Đã làm sẵn:**
- `Payment.Contracts`: `IPaymentModule`, `PaymentOutcome` (`Succeeded / Failed / Unknown`), event `PaymentSucceeded` / `PaymentFailed`.
- `Payment/PaymentService`: gọi cổng (key `order-{orderId}`), timeout / mạch mở / 5xx → `Unknown`, lưu payment, bắt vi phạm `UNIQUE` khi hai request đồng thời, phát event. Đăng ký `IPaymentModule`.
- `Booking.Application`: khung `BookingService.PayAsync`, khung `PaymentSucceededHandler` / `PaymentFailedHandler`, `PayResult`; đăng ký handler.
- `POST /api/orders/{id}/pay`: `Unknown` → 503 kèm `orderStatus`.
- Bỏ endpoint dev tạo đơn giả của buổi 46 (đã có giữ vé thật). FakeGateway: chế độ `decline`.

**Bạn viết** (`TODO (buổi #110 phần 2)`):
1. `PaymentService`: đã có payment với key → trả kết quả cũ, không gọi cổng.
2. `BookingService.PayAsync`: của tôi? → `Confirmed` thì `AlreadyPaid` → không `Pending` / quá hạn thì `DomainException` → gọi `IPaymentModule` → `PayResult`.
3. `PaymentSucceededHandler` (Confirm + ConfirmSale; đơn không còn Pending mà đã trả tiền → `LogCritical`) và `PaymentFailedHandler` (MarkPaymentFailed + Release).

Chạy thử: FakeGateway (`dotnet run --project src/17_ApiClients/FakeGateway`) + TicketHub + Identity → giữ vé → đổi chế độ cổng bằng `FakeGateway.http` → `POST /api/orders/{id}/pay` → xem đơn, `booking.ticket_inventory`, `payment.payments`, `GET /stats` của cổng.

**Đoán trước khi chạy:**
1. Cổng `ok`, giữ 2 vé rồi thanh toán → đơn ra sao? Tồn kho `quantity / reserved / sold` đổi thế nào? Cổng trừ tiền mấy lần?
2. Bấm thanh toán lần 2 cho chính đơn đó → mã gì? Cổng có nhận request không?
3. Cổng `decline` (402) → đơn ra sao, vé thế nào? Thanh toán lại đơn đó → ?
4. Cổng `fail` (luôn 500) → mã gì, đơn ra sao? Vì sao không phải `PaymentFailed`?
5. Cổng `slow` (15 giây) → mã gì, sau bao lâu? Tiền có bị trừ không? Đổi cổng về `ok`, thanh toán lại → kết quả, cổng trừ thêm không?
6. Đơn đã quá 10 phút (job chưa kịp chạy) → thanh toán → ?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. **200** `{"orderStatus":"Confirmed","payment":"Succeeded"}`; tồn kho `5/2/0 → 5/0/2`; `payment.payments` 1 dòng `Succeeded`; cổng `calls 1, charges 1`.
2. **200** `"payment":"AlreadyPaid"` (~0,01 giây) — Booking thấy `Confirmed`, **không** gọi Payment / cổng (`calls` vẫn 1, 1 dòng payment).
3. **200** `{"orderStatus":"PaymentFailed","payment":"Failed"}`; vé nhả ngay `5/2/0 → 5/0/0`; payment `Failed`. Thanh toán lại → **400** `Order is PaymentFailed`.
4. **503** `"Payment result is unknown, please retry"`, `orderStatus: Pending` (sau ~2,5 giây: 4 lần thử); vé vẫn giữ, không lưu payment. 500 sau khi hết retry = cổng trục trặc, **không biết** đã trừ tiền chưa → không được nhả vé / cho trả lại bằng key khác. (Gọi tiếp vài lần → mạch mở → 503 ngay lập tức.)
5. **503** sau ~**14 giây** (4 lần × timeout 3 giây + chờ retry); đơn `Pending`, không lưu payment — nhưng cổng **vẫn trừ tiền** sau khi TicketHub bỏ cuộc (`charges: 1`). Cổng về `ok` (chờ mạch đóng) → thanh toán lại → **200 Confirmed**, `charges` **vẫn 1** — cùng key `order-{id}` nên cổng trả lại lần trừ cũ.
6. **400** `Order has expired` — `PayAsync` kiểm tra `now >= ExpiresAt` dù job chưa chuyển `Expired`; vài giây sau job #46 chuyển `Expired`, nhả vé.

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

### Q. Module đọc bảng / reference Domain của module khác (buổi 110)

Nhanh lúc đầu nhưng khóa chặt hai module: Events đổi cột là Booking vỡ, không tách service được. Hỏi qua interface trong `Contracts`, nhận tin qua event.

### R. Handler không idempotent (buổi 110)

Event tới hai lần (phát lại, giao lại) → tạo trùng / lỗi khóa chính. Kiểm tra "đã xử lý chưa" trước khi ghi; dữ liệu có khóa duy nhất làm lớp chặn cuối.

### S. Tưởng event trong process "luôn tới" (buổi 110)

Handler lỗi / process sập sau khi module phát đã lưu → mất event, dữ liệu lệch (đã thử: hạng vé có, tồn kho không). Biết giới hạn; cần chắc chắn → Outbox.

### T. Kiểm tra còn vé rồi mới trừ, không có cơ chế đồng thời (buổi 110)

`if (available >= n) reserved += n` ở hai request song song → bán quá. Cần `xmin` / UPDATE có điều kiện / khóa.

### U. Trừ tồn kho và tạo đơn ở hai lần lưu (buổi 110)

Lưu tồn kho xong rồi lỗi khi lưu đơn → vé bị giữ mà không có đơn. Một `SaveChanges` cho cả hai (cùng schema `booking`).

### V. Đọc giá lúc thanh toán thay vì lưu lúc giữ (buổi 110)

Ban tổ chức đổi giá giữa chừng → khách trả giá khác lúc giữ. Chép tên / giá vào `order_items` lúc giữ.

### W. Coi timeout / 5xx là "thanh toán thất bại" (buổi 110)

Nhả vé + khách trả lại bằng key mới trong khi lần đầu thực ra đã trừ tiền → trừ hai lần, hoặc tiền mất mà không có vé. Chỉ 4xx rõ ràng mới là thất bại; còn lại `Unknown`, giữ đơn, thử lại cùng key.

### X. Key idempotency ngẫu nhiên mỗi lần bấm (buổi 110)

`Guid.NewGuid()` mỗi request → mỗi lần bấm là một lần trừ tiền. Key gắn với **đơn** (`order-{id}`).

### Y. Chỉ kiểm tra "đã có payment chưa" bằng `if` (buổi 110)

Hai request song song cùng qua `if` → hai dòng payment / hai event. `UNIQUE (idempotency_key)` trong DB + bắt lỗi vi phạm → request sau lấy kết quả bản đã lưu.

### Z. Quên khe "đã trả tiền nhưng đơn đã hết hạn" (buổi 110)

Job nhả vé và thanh toán chạy độc lập → có thể trừ tiền cho đơn đã `Expired`. Phát hiện (log critical, cảnh báo), hoàn tiền tự động (bù trừ / Saga #69), hoặc gia hạn giữ vé khi bắt đầu thanh toán.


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
  - Không bắt → 500. Đúng: bắt, đọc lại tồn kho, thử lại `Reserve` 2–3 lần; còn đủ → thành công; không đủ → `DomainException` → **400** "chỉ còn X vé" (409 chỉ dành cho lỗi concurrency).

**Câu hỏi 7 (buổi 49): JwtBearer kiểm một access token như thế nào? Có gọi về Identity mỗi request không? `Authority`, `Audience` để làm gì?**

- **Trả lời**: Không chỉ decode (base64 ai cũng đọc được) mà kiểm 4 thứ: **chữ ký** (bằng public key của Identity), `iss`, `aud`, `exp`. Không gọi Identity mỗi request: lần đầu tải `{Authority}/.well-known/openid-configuration` + bộ khóa (JWKS) rồi cache, sau đó kiểm cục bộ — nhanh, nhưng token đã cấp không thu hồi được tới khi hết hạn (nên sống ngắn). `Authority` = **ai phát hành** token (địa chỉ Identity: tìm khóa + so `iss`). `Audience` = token **cấp cho ai dùng** (API nhận token), không phải người gọi (người gọi là `sub` / `client_id`) — không kiểm thì token cấp cho API khác cùng issuer cũng dùng được. Ví von vé máy bay: `iss` hãng phát hành, `aud` chuyến bay, `sub` hành khách, chữ ký là con dấu chống giả.

**Câu hỏi 8 (buổi 49): 401, 403, 404 trong TicketHub khác nhau thế nào? Vì sao sửa sự kiện của người khác trả 404 chứ không phải 403?**

- **Trả lời**: **401** — không biết bạn là ai (thiếu token, sai chữ ký, hết hạn). **403** — biết bạn là ai nhưng không đủ quyền (thiếu scope `tickethub.api`, chưa có trong `organizers`). **404** — không tìm thấy. Sự kiện của người khác trả 404 để **không lộ sự tồn tại**: 403 ngầm nói "id này có thật", kẻ tấn công dò id hàng loạt (enumeration) sẽ biết sự kiện nháp của người khác. Vì vậy `GetOwnedAsync` gộp "không tồn tại" và "không phải của bạn" vào **cùng một nhánh** `return null` (GitHub cũng trả 404 cho repo private của người khác).

**Câu hỏi 9 (buổi 49): Vì sao role "ban tổ chức" lưu trong database của TicketHub thay vì trong token?**

- **Trả lời**: (1) Role là của từng app — Identity chỉ xác thực "bạn là ai"; nhét role mọi app vào Identity thì Identity bị gắn chặt vào từng app. (2) Cấp / gỡ quyền **có hiệu lực ngay**; role trong token thì gỡ quyền xong người đó vẫn dùng được tới khi token hết hạn. Cái giá: mỗi request một truy vấn DB → giảm bằng cache (buổi Redis), nhớ xóa cache khi đổi quyền.

**Câu hỏi 10 (buổi 110): Booking cần dữ liệu của Events và Events cần báo cho Booking — mỗi chiều dùng cách nào, vì sao không cho Booking đọc thẳng bảng `events.ticket_types`?**

- **Trả lời**:
  - **Booking → Events** (cần câu trả lời ngay để giữ vé): gọi **interface trong `Events.Contracts`** — `IEventsModule.GetTicketTypesForBookingAsync` trả `BookableTicketType` (tên, giá, đang bán?, giờ bắt đầu); Events tự cài đặt (`EventsModuleApi`).
  - **Events → Booking** (báo "vừa có hạng vé mới", không cần kết quả): **integration event** `TicketTypeCreated` → `TicketTypeCreatedHandler` của Booking tạo tồn kho. Events không reference / không biết Booking.
  - **Không đọc thẳng `events.ticket_types`**: (1) bảng là chi tiết bên trong của Events — đổi tên cột, tách bảng là Booking vỡ, Events mất quyền tự đổi schema; (2) bỏ qua quy tắc của Events (vd. "đang bán" = `Status == Published` — Booking phải tự biết, dễ sai lệch); (3) không tách được: khi thành microservice, mỗi service một database, không còn bảng của nhau để đọc — interface thì chỉ đổi cài đặt sang HTTP, event sang RabbitMQ, code Booking giữ nguyên.
  - *Nhận xét:* đúng chiều Booking → Events (qua Contracts) và lý do chung (modular monolith, sau tách microservice). Thiếu chiều Events → Booking (**event**, không phải interface) và lý do cụ thể vì sao đọc thẳng bảng là xấu (schema thuộc về Events, quy tắc nghiệp vụ nằm ở Events).

**Câu hỏi 11 (buổi 110): Bus event trong process hoạt động thế nào, giới hạn của nó là gì (đã thấy gì khi handler lỗi)? Vì sao handler phải idempotent?**

- **Trả lời**:
  - **Hoạt động**: module phát gọi `IIntegrationEventPublisher.PublishAsync(event)`; `InProcessIntegrationEventPublisher` lấy mọi `IIntegrationEventHandler<TEvent>` đã đăng ký trong DI (cùng scope request) và gọi **lần lượt, chờ từng cái** — tất cả trong **cùng request**, cùng process, trước khi response trả về (thêm hạng vé xong là tồn kho đã có).
  - **Giới hạn**: event **không được lưu** ở đâu; handler chạy **sau** khi module phát đã `SaveChanges` → handler lỗi thì request 500 nhưng hạng vé đã nằm trong DB, tồn kho không có — hai module lệch nhau (đã thử); process sập / deploy giữa hai lần lưu cũng mất event; handler chậm làm request chậm; không thử lại. → Outbox (#68): ghi event cùng transaction với dữ liệu, worker gửi lại tới khi thành công; RabbitMQ (#64–65) cho chạy bất đồng bộ.
  - **Idempotent vì cùng một event có thể tới nhiều lần**: phát lại để bổ sung dữ liệu (`backfill-inventory` — đã thử 7 → 7), Outbox gửi lại sau lỗi mạng, RabbitMQ giao **ít nhất một lần** (at-least-once — handler xong nhưng chưa kịp ack thì bị giao lại). Handler kiểm tra "đã có tồn kho chưa" → lần 2 không đổi gì; khóa chính `ticket_type_id` chặn cuối.
  - *Nhận xét:* phần giới hạn đúng và đúng với điều đã thấy khi thử. Thiếu: mô tả bus hoạt động thế nào (DI tìm handler, gọi tuần tự trong cùng request) và lý do handler phải idempotent (event có thể tới nhiều lần).

**Câu hỏi 12 (buổi 110): Hai khách cùng giữ những vé cuối — TicketHub đảm bảo không bán quá bằng cách nào, người thua nhận gì? So sánh với UPDATE có điều kiện và `SELECT ... FOR UPDATE`.**

- **Trả lời**:
  - **TicketHub**: optimistic concurrency bằng cột hệ thống **`xmin`** (`TicketInventory.Version`, `IsRowVersion`). EF đọc `xmin` lúc nạp tồn kho, khi lưu sinh `UPDATE booking.ticket_inventory SET reserved = ... WHERE ticket_type_id = @id AND xmin = @đã_đọc`; người khác vừa sửa dòng → `xmin` đổi → 0 dòng → `DbUpdateConcurrencyException` → cả transaction rollback (đơn của người thua không được tạo).
  - **Người thua nhận**: **400** `Only 0 tickets left` nếu đọc sau khi người thắng đã lưu (thường gặp — đã thử `201 400 400`), hoặc **409** "The data was changed by someone else, please retry" nếu hai bên cùng đọc trước khi ai lưu (`xmin` chặn). Cả hai: không bán quá, 1 dòng `order_items`.
  - **So sánh**:
    - `UPDATE ... SET reserved = reserved + n WHERE ... AND quantity - reserved - sold >= n`: một câu SQL nguyên tử, không cần đọc trước, không có "người thua phải thử lại" (0 dòng = hết vé); nhưng quy tắc nằm trong SQL thay vì domain (`Reserve`), khó kết hợp nhiều bước trong entity.
    - `SELECT ... FOR UPDATE` (pessimistic): khóa dòng tới hết transaction → người sau **chờ** rồi đọc số mới (không 409); nhưng vé hot nhiều người tranh → xếp hàng, nghẽn, nguy cơ deadlock khi khóa nhiều dòng theo thứ tự khác nhau.
    - Redis `DECRBY`: cực nhanh, chịu tải lớn (flash sale); nhưng hai nơi giữ số liệu → phải đồng bộ với DB, Redis mất dữ liệu là sai.
    - `xmin` (optimistic): không khóa, rẻ khi ít tranh chấp, quy tắc giữ trong domain; nhiều tranh chấp → nhiều 409 / thử lại.
  - *Nhận xét:* nêu đúng tên 4 cách. Thiếu: cơ chế `xmin` hoạt động ra sao, người thua nhận gì (400 hoặc 409, đơn không được tạo) và so sánh ưu / nhược giữa các cách — câu hỏi yêu cầu so sánh.

**Câu hỏi 13 (buổi 110): Kết quả gọi cổng thanh toán có những trường hợp nào, TicketHub xử lý mỗi trường hợp ra sao? Vì sao timeout / 5xx không được coi là thất bại?**

- **Trả lời**:
  - **Thành công** (200): payment `Succeeded` → event `PaymentSucceeded` → đơn `Confirmed`, `ConfirmSale` (reserved → sold; đã thử `5/2/0 → 5/0/2`) → 200.
  - **Thất bại rõ ràng** (4xx, vd. 402 thẻ bị từ chối — không bị retry): payment `Failed` → `PaymentFailed` → đơn `PaymentFailed`, **nhả vé ngay** (`5/2/0 → 5/0/0`) → 200; thanh toán lại → 400.
  - **Chưa rõ** (timeout mỗi lần thử / tổng, mạch đang mở, **5xx sau khi hết retry**): không lưu payment, không phát event, đơn giữ **`Pending`**, vé vẫn giữ → **503** "Payment result is unknown, please retry".
  - **Vì sao không coi là thất bại**: client bỏ cuộc ≠ cổng dừng — có thể cổng đã trừ tiền rồi mới lỗi / chậm (đã thử: chậm 15 giây, TicketHub 503 lúc 14 giây, cổng vẫn trừ tiền sau đó). Nếu đánh dấu thất bại → nhả vé, khách giữ đơn mới, trả bằng **key mới** → trừ tiền hai lần. Giữ `Pending` + thử lại **cùng key** `order-{id}` → cổng trả lại lần trừ cũ (`charges` vẫn 1). Không ai thử lại → hết 10 phút job #46 nhả vé; nếu cổng thực ra đã trừ tiền → đối soát và hoàn tiền (Saga #69).
  - *Nhận xét:* đúng ý quan trọng nhất (chưa rõ → giữ `Pending`, thử lại cùng key). Thiếu: cách xử lý cụ thể từng trường hợp (thành công / thất bại thay đổi đơn và tồn kho thế nào, chưa rõ trả 503), và ranh giới "thất bại" = **4xx từ chối rõ ràng**, còn 5xx thuộc nhóm chưa rõ.

**Câu hỏi 14 (buổi 110): "Bấm thanh toán 2 lần chỉ trừ tiền một lần" được đảm bảo ở những lớp nào? Vì sao key là `order-{id}` chứ không phải mỗi request một Guid?**

- **Trả lời**:
  - **Booking**: đơn đã `Confirmed` → trả `AlreadyPaid`, không gọi Payment / cổng (đã thử: `calls` của cổng không tăng).
  - **Payment**: key cố định `order-{orderId}`; đã có payment với key → trả kết quả cũ, không gọi cổng, không phát event. Hai request **đồng thời** cùng qua `if` → DB **`UNIQUE (idempotency_key)`** chặn bản lưu sau → bắt `DbUpdateException` (unique violation), đọc lại bản đã lưu.
  - **Cổng**: header `Idempotency-Key` cùng giá trị → trả lại lần trừ cũ — che cả retry của Polly và lần thanh toán lại sau `Unknown` (đã thử: chậm 15 giây → 503, thanh toán lại → Confirmed, `charges` vẫn 1).
  - **Vì sao `order-{id}`**: "một đơn chỉ được trả một lần" → key phải **giống nhau** ở mọi lần thử cho cùng đơn (bấm 2 lần, 2 tab, thử lại sau 503, retry của Polly). Guid mới mỗi request → mỗi lần bấm là một yêu cầu khác với cổng / bảng `payments` → trừ tiền nhiều lần; đặc biệt sau `Unknown` lần đầu đã trừ, lần sau với Guid mới trừ thêm. (Buổi 38: key do client sinh cho request tạo mới; ở đây đơn đã có id ổn định nên dùng luôn.)
  - *Nhận xét:* ba lớp đúng và đủ. Thiếu: `UNIQUE` trong DB cho trường hợp hai request **cùng lúc** (chỉ `if` không đủ) và câu "vì sao key theo đơn" — chưa trả lời.

**Câu hỏi 15 (buổi 110): Booking và Payment nói chuyện theo hai chiều thế nào? Khe "đã trả tiền nhưng đơn hết hạn" xảy ra ra sao và xử lý thế nào?**

- **Trả lời**:
  - **Booking → Payment**: interface **`IPaymentModule.PayAsync`** trong `Payment.Contracts` — đồng bộ, vì Booking cần kết quả ngay để trả lời khách (Succeeded / Failed / Unknown).
  - **Payment → Booking**: **integration event** `PaymentSucceeded` / `PaymentFailed` — Payment không biết Booking, chỉ báo "đã có kết quả"; handler của Booking đổi đơn + tồn kho. Buổi #69 biến luồng này thành Saga giữa hai service.
  - **Khe hở**: khách bấm thanh toán lúc 9:59 (đơn còn hạn, qua kiểm tra), cổng trả lời chậm lúc 10:05; trong lúc đó job #46 đã chuyển đơn `Expired` và nhả vé (có thể đã bán cho người khác) → `PaymentSucceeded` tới, đơn không còn `Pending` → tiền đã trừ, không có vé. Handler không tự sửa được → `LogCritical("... needs refund")`.
  - **Xử lý**: **bù trừ** (compensating transaction) — hoàn tiền tự động qua cổng, Saga (#69); cảnh báo cho người vận hành từ log critical; giảm khe: gia hạn giữ vé / khóa đơn ở trạng thái "đang thanh toán" khi bắt đầu thanh toán để job không nhả.
  - *Nhận xét:* đúng cả hai chiều và mô tả đúng khe hở, đúng hướng xử lý (bù trừ, hoàn tiền). Bổ sung: lý do mỗi chiều chọn cách đó (cần kết quả ngay ↔ chỉ báo tin), handler hiện tại chỉ phát hiện bằng `LogCritical`, và cách thu hẹp khe (trạng thái "đang thanh toán").


---

## 6. Các buổi trong mục

- [x] **Buổi 45:** Chốt ý tưởng TicketHub — use case, user story, ERD, cấu trúc solution *(mục 2.A–E, 3.A, 4.A–E)*
- [x] **Buổi 48:** Dựng solution, DbContext, migration, các entity chính *(mục 2.F–J, 3.B, 4.F–J)*
- [x] **Buổi 49:** CRUD chính, xác thực bằng JWT từ Identity và phân quyền theo role *(mục 2.K–O, 3.C, 4.K–P)*
- [x] **Buổi 110:** PROJECT — luồng đặt vé: tồn kho qua event, giữ vé (UC-05), thanh toán (UC-06) *(mục 2.P–Z, 3.D–E, 4.Q–Z · làm trên TicketHub + FakeGateway)*
