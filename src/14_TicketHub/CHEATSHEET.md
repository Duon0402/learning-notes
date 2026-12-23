# Project TicketHub — Sổ tay tra cứu (Mục 14)

> **Dùng khi:** cần nhớ lại thiết kế TicketHub (yêu cầu, ERD, ranh giới module), tra cú pháp EF Core nhiều DbContext / `xmin` / JwtBearer / policy, ôn câu hỏi phỏng vấn "kể về project của bạn".
> **Phiên bản:** .NET 10 · EF Core 10.0.14 · Npgsql.EntityFrameworkCore.PostgreSQL 10.0.3 · EFCore.NamingConventions 10.0.1 · PostgreSQL 18 (`postgres:18-alpine`) · `Microsoft.AspNetCore.Authentication.JwtBearer` 10.0.14 · Identity (OpenIddict) local `https://localhost:7026` · buổi 110: FakeGateway (mục 17).
> **Bài học đầy đủ + số đo thật:** [README.md](README.md) · **Code thật:** repo riêng [Duon0402/TicketHub](https://github.com/Duon0402/TicketHub) (`D:\MyData\MyProjects\TicketHub`) — thiết kế `docs/design.md`, `src/TicketHub.Api` (`Auth/`, `Endpoints/`, `Errors/`, `Messaging/`), `src/Modules/{Events,Booking,Payment,Notification}`, `src/Shared/TicketHub.SharedKernel`, `scripts/get-test-token.ps1`.

## Mục lục

- [0. Tra nhanh](#0-tra-nhanh)
- **Khái niệm**
  - [1. Phân tích yêu cầu](#1-phân-tích-yêu-cầu)
  - [2. ERD và vòng đời đơn](#2-erd-và-vòng-đời-đơn)
  - [3. Ranh giới dữ liệu giữa module](#3-ranh-giới-dữ-liệu-giữa-module)
  - [4. Module giao tiếp: interface và event](#4-module-giao-tiếp-interface-và-event)
  - [5. Bus event trong process và handler idempotent](#5-bus-event-trong-process-và-handler-idempotent)
  - [6. Optimistic concurrency bằng xmin](#6-optimistic-concurrency-bằng-xmin)
  - [7. Thời gian UTC và khóa Guid v7](#7-thời-gian-utc-và-khóa-guid-v7)
  - [8. JWT và JwtBearer](#8-jwt-và-jwtbearer)
  - [9. Phân quyền: policy, requirement, resource-based](#9-phân-quyền-policy-requirement-resource-based)
  - [10. 401, 403, 404 và IDOR](#10-401-403-404-và-idor)
- **Thực hành**
  - [11. Solution theo module và nhiều DbContext](#11-solution-theo-module-và-nhiều-dbcontext)
  - [12. Migration với nhiều DbContext](#12-migration-với-nhiều-dbcontext)
  - [13. Ánh xạ entity giàu bằng Fluent API](#13-ánh-xạ-entity-giàu-bằng-fluent-api)
  - [14. Lỗi nghiệp vụ thành ProblemDetails](#14-lỗi-nghiệp-vụ-thành-problemdetails)
  - [15. CQRS nhẹ và phân trang](#15-cqrs-nhẹ-và-phân-trang)
  - [16. Giữ vé và chống bán quá](#16-giữ-vé-và-chống-bán-quá)
  - [17. Thanh toán: ba kết quả và idempotent](#17-thanh-toán-ba-kết-quả-và-idempotent)
- **Tra cứu**
  - [18. Bảng chọn nhanh](#18-bảng-chọn-nhanh)
  - [19. Cấu hình và lệnh hay dùng](#19-cấu-hình-và-lệnh-hay-dùng)
  - [20. Bẫy hay gặp](#20-bẫy-hay-gặp)
  - [21. Câu hỏi phỏng vấn](#21-câu-hỏi-phỏng-vấn)
  - [22. Nguồn](#22-nguồn)

---

## 0. Tra nhanh

| Cần làm gì | Lệnh / API / cú pháp | Xem |
|---|---|---|
| Viết user story | `Là <vai trò>, tôi muốn <hành động> để <giá trị>` + Given / When / Then | [1](#1-phân-tích-yêu-cầu) |
| Quyết định bảng thuộc module nào | "Ai **thay đổi** dữ liệu này theo nghiệp vụ của mình?" | [3](#3-ranh-giới-dữ-liệu-giữa-module) |
| Tham chiếu sang module khác | Chỉ lưu Id (không FK) + snapshot tên / giá | [3](#3-ranh-giới-dữ-liệu-giữa-module) |
| Module hỏi module khác, cần kết quả ngay | Interface trong `Contracts` (`IEventsModule`) | [4](#4-module-giao-tiếp-interface-và-event) |
| Module báo tin, không chờ | Integration event (`TicketTypeCreated`) + handler idempotent | [5](#5-bus-event-trong-process-và-handler-idempotent) |
| Mỗi module một schema + bảng lịch sử riêng | `HasDefaultSchema(...)` + `MigrationsHistoryTable("__ef_migrations_history", schema)` | [11](#11-solution-theo-module-và-nhiều-dbcontext) |
| Migration khi có nhiều DbContext | `dotnet ef migrations add X --project … --startup-project … --context …` | [12](#12-migration-với-nhiều-dbcontext) |
| Chống ghi đè (optimistic) trên PostgreSQL | `uint Version` + `.IsRowVersion()` → cột hệ thống `xmin` | [6](#6-optimistic-concurrency-bằng-xmin) |
| Khóa Guid sinh trong code | `Guid.CreateVersion7()` + `.ValueGeneratedNever()` | [7](#7-thời-gian-utc-và-khóa-guid-v7) |
| Ghi thời gian vào `timestamptz` | `DateTime.UtcNow` / `TimeProvider.GetUtcNow()` | [7](#7-thời-gian-utc-và-khóa-guid-v7) |
| API kiểm JWT của Identity | `AddJwtBearer(o => { o.Authority = …; o.Audience = …; o.MapInboundClaims = false; })` | [8](#8-jwt-và-jwtbearer) |
| Policy cần tra DB | `IAuthorizationRequirement` + `AuthorizationHandler<T>` đăng ký Scoped | [9](#9-phân-quyền-policy-requirement-resource-based) |
| Kiểm scope trong token | `Split(' ')` rồi `Contains`, **không** `HasClaim("scope", …)` | [9](#9-phân-quyền-policy-requirement-resource-based) |
| Chống IDOR | Kiểm chủ sở hữu ở service, "không có" và "không phải của bạn" → cùng **404** | [10](#10-401-403-404-và-idor) |
| `DomainException` → 400, concurrency → 409 | `IExceptionHandler` + `AddProblemDetails()` | [14](#14-lỗi-nghiệp-vụ-thành-problemdetails) |
| Danh sách đọc nhanh | `AsNoTracking()` + `Select` DTO; kẹp `page` / `pageSize`; `ThenBy(Id)` | [15](#15-cqrs-nhẹ-và-phân-trang) |
| Thanh toán không trừ tiền hai lần | Key theo đơn `order-{orderId}` + `UNIQUE` + header `Idempotency-Key` | [17](#17-thanh-toán-ba-kết-quả-và-idempotent) |
| Timeout / 5xx từ cổng thanh toán | `Unknown` → 503, đơn giữ `Pending`, thử lại **cùng key** | [17](#17-thanh-toán-ba-kết-quả-và-idempotent) |

---

## 1. Phân tích yêu cầu

**Là gì** — Use case = hệ thống **làm được gì, cho ai** (vẽ phạm vi, chia module). User story = **ai cần gì, vì sao** (giao việc, viết test). Vế **"để…"** quan trọng nhất: nó quyết định giải pháp (giữ vé 10 phút vì mục đích là "kịp thanh toán").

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

**Tiêu chí chấp nhận** (acceptance criteria) — biến story thành thứ **kiểm tra được**: mỗi tiêu chí là một tình huống Given / When / Then, có số liệu cụ thể, có cả **đường lỗi**; sau này mỗi tiêu chí thành **một test**.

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

**Phạm vi MVP** — ghi rõ **trong / ngoài phạm vi** ngay từ đầu để chặn phình tính năng (sơ đồ ghế, mã giảm giá, hoàn vé → ngoài MVP). MVP của TicketHub = xem + đặt vé, đủ để luyện cache, job nền, chống tranh chấp, idempotency, Outbox, Saga. Thêm tính năng = sửa tài liệu + ghi lý do.

→ README [2.A](README.md#a-use-case-và-user-story-buổi-45), [2.E](README.md#e-phạm-vi-mvp-và-ngoài-phạm-vi-buổi-45)

## 2. ERD và vòng đời đơn

**Là gì** — ERD vẽ **bảng**, **cột** và **quan hệ**. Ký hiệu chân quạ (crow's foot) trong Mermaid:

| Ký hiệu | Nghĩa |
|---|---|
| `\|\|--\|\|` | một — đúng một |
| `\|\|--o\|` | một — không hoặc một |
| `\|\|--\|{` | một — **một hoặc nhiều** |
| `\|\|--o{` | một — **không hoặc nhiều** |

Đọc trái sang phải: `ORDERS ||--|{ ORDER_ITEMS` = "một đơn gồm một hoặc nhiều dòng; mỗi dòng thuộc đúng một đơn".

**Sơ đồ**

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

**Vòng đời đơn (state machine)** — vẽ trước khi code: thấy mọi lối ra của `Pending` (không quên trả vé), biết chuyển nào **không hợp lệ** → thành quy tắc trong Domain.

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

**Cú pháp** — chuyển trạng thái không hợp lệ ném `DomainException`:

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

**Tồn kho theo vòng đời đơn**

| Sự kiện | `TicketInventory` | Đơn |
|---|---|---|
| Giữ vé | `Reserve(n)`: reserved + n | `Pending` |
| Thanh toán thành công | `ConfirmSale(n)`: reserved − n, sold + n | `Confirmed` |
| Thẻ bị từ chối | `Release(n)`: reserved − n | `PaymentFailed` |
| Hết hạn (job #46) | `Release(n)` | `Expired` (đo thật: 5 giây sau khi quá hạn, chu kỳ job 10 giây) |

**Lưu ý** — Mọi trạng thái kết thúc trừ `Confirmed` đều **nhả vé** về `ticket_inventory`.

→ README [2.B](README.md#b-erd--sơ-đồ-thực-thể-và-quan-hệ-buổi-45), [2.D](README.md#d-vòng-đời-state-machine-buổi-45), [2.Z](README.md#z-tồn-kho-theo-vòng-đời-đơn-buổi-110)

## 3. Ranh giới dữ liệu giữa module

**Là gì** — Nguyên tắc: **module nào thay đổi dữ liệu theo nghiệp vụ của mình thì sở hữu nó** — chia theo nghiệp vụ, không theo bảng.

| Dữ liệu | Ai thay đổi | Thuộc module |
|---|---|---|
| Sự kiện, hạng vé, số **phát hành** | Ban tổ chức | Events |
| Số vé **đang giữ / đã bán** (`ticket_inventory`) | Mỗi lần giữ, nhả, bán vé | **Booking** |
| Đơn, dòng đơn | Khách đặt vé | Booking |
| Thanh toán | Cổng thanh toán | Payment |

Để tồn kho ở Events thì giữ vé phải sửa bảng Events **và** tạo đơn ở Booking → một thao tác chạm hai module, không còn một transaction gọn (tách service thành transaction phân tán).

**Ba kỹ thuật giữ ranh giới**

| Kỹ thuật | Cách làm | Lợi ích |
|---|---|---|
| Tham chiếu bằng **Id** | `order_items.ticket_type_id` không có FOREIGN KEY | Schema tách được sang database khác |
| **Snapshot** lúc đặt | `order_items` lưu `ticket_type_name`, `unit_price` | Events đổi giá không làm sai đơn cũ; xem đơn không cần gọi Events |
| Giao tiếp qua **Contracts / event** | Events phát `TicketTypeCreated` → Booking tạo dòng tồn kho | Không module nào ghi vào bảng của module khác |

**Sơ đồ**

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

**Lưu ý** — Chấp nhận một khái niệm (hạng vé) xuất hiện ở hai module với hai vai trò (danh mục ở Events / tồn kho ở Booking). TicketHub không có bảng `users`: người dùng là việc của Identity, đơn lưu `customer_id = sub`.

→ README [2.C](README.md#c-dữ-liệu-thuộc-module-nào-buổi-45)

## 4. Module giao tiếp: interface và event

**Là gì** — Module chỉ reference **`Contracts`** của module khác; không reference `Domain` / `Infrastructure`, không đọc bảng của nhau.

| Kiểu | Khi nào | TicketHub |
|---|---|---|
| **Interface trong `Contracts`** — gọi, chờ kết quả | Cần câu trả lời ngay | Booking → Events: `IEventsModule.GetTicketTypesForBookingAsync`; Booking → Payment: `IPaymentModule.PayAsync` |
| **Integration event** — báo tin, không chờ | "Vừa xảy ra", không cần biết ai nghe | Events → Booking: `TicketTypeCreated`; Payment → Booking: `PaymentSucceeded` / `PaymentFailed` |

**Sơ đồ**

```mermaid
flowchart LR
    EV["Events"] -- "TicketTypeCreated" --> BK["Booking"]
    BK -- "IEventsModule" --> EV
    BK -- "IPaymentModule" --> PM["Payment"]
    PM -- "PaymentSucceeded / PaymentFailed" --> BK
```

**Cú pháp**

```csharp
// Events.Contracts
public record TicketTypeCreated(Guid TicketTypeId, Guid EventId, int Quantity) : IIntegrationEvent;

public interface IEventsModule
{
    Task<IReadOnlyList<BookableTicketType>> GetTicketTypesForBookingAsync(IReadOnlyCollection<Guid> ticketTypeIds, CancellationToken ct);
}

public record BookableTicketType(Guid TicketTypeId, Guid EventId, string EventTitle, string Name, decimal Price, bool EventIsOnSale, DateTime EventStartsAt);
```

**Lưu ý**
- Không đọc thẳng `events.ticket_types`: schema là chi tiết bên trong của Events; quy tắc như "đang bán" (`Status == Published`) nằm ở module sở hữu; tách service thì mỗi bên một DB.
- Events không biết Booking tồn tại. Khi tách service: interface → HTTP, event → RabbitMQ — code nghiệp vụ không đổi.

→ README [2.P](README.md#p-module-gọi-nhau-thế-nào-buổi-110)

## 5. Bus event trong process và handler idempotent

**Là gì** — Bus tự viết: publisher lấy mọi `IIntegrationEventHandler<TEvent>` trong DI và gọi **lần lượt, cùng request, cùng scope**. Không dùng MediatR (từ v13 đổi license, cùng Lucky Penny với AutoMapper); buổi #64 thay phần cài đặt bằng MassTransit.

**Cú pháp**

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
        {
            await handler.HandleAsync(e, ct);
        }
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
if (await store.InventoryExistsAsync(e.TicketTypeId, ct))
{
    return;
}
store.AddInventory(new TicketInventory(e.TicketTypeId, e.EventId, e.Quantity));
await store.SaveChangesAsync(ct);
```

**Sơ đồ**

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

**Ví dụ** (đo thật)
- Thêm hạng vé 3 vé → dòng tồn kho có **ngay trong cùng request**: `quantity 3 / reserved 0`.
- Backfill dữ liệu cũ = **phát lại** `TicketTypeCreated` cho mọi hạng vé (`POST /api/dev/booking/backfill-inventory`): lần 1 `inventoryBefore 0 → inventoryAfter 7`, lần 2 `7 → 7`.
- Handler ném lỗi → request **500**, hạng vé **đã lưu**, tồn kho **không có** — hai module lệch.

| Giới hạn (đã thử) | Hậu quả | Cách chữa |
|---|---|---|
| Event không được lưu; handler chạy sau khi module phát đã lưu | Handler lỗi → 500, hạng vé **có**, tồn kho **không** | Outbox (#68) |
| Chạy trong request | Handler chậm → API chậm | RabbitMQ (#64–65) |
| Không thử lại | Lỗi một lần là mất | Outbox / broker |

**Lưu ý** — Event có thể tới **nhiều lần** (phát lại, Outbox gửi lại, broker at-least-once) → handler **idempotent**; khóa chính `ticket_inventory.ticket_type_id` là lớp chặn cuối nếu hai bản cùng event chạy đồng thời.

→ README [2.Q](README.md#q-bus-event-trong-process-buổi-110), [2.R](README.md#r-handler-idempotent-buổi-110), [2.S](README.md#s-bổ-sung-dữ-liệu-cũ-backfill-buổi-110)

## 6. Optimistic concurrency bằng xmin

**Là gì** — Hai cách chống ghi đè khi nhiều request sửa cùng dòng:

| | Optimistic | Pessimistic |
|---|---|---|
| Cách | Không khóa khi đọc; khi lưu kiểm "đã ai sửa chưa" | Khóa dòng khi đọc (`SELECT ... FOR UPDATE`) |
| Xung đột | Người sau nhận lỗi, đọc lại, thử lại | Người sau **chờ** |
| Hợp khi | Xung đột hiếm, request ngắn | Xung đột thường xuyên, không muốn thử lại |
| EF Core | Concurrency token / row version | SQL thô |

EF Core: property đánh dấu **concurrency token** được thêm vào `WHERE` của `UPDATE` / `DELETE`; số dòng bị ảnh hưởng = 0 → `DbUpdateConcurrencyException`. **Row version** là token do database tự đổi mỗi lần ghi. Trên PostgreSQL, `xmin` là **cột hệ thống** có trên mọi bảng, đổi giá trị mỗi khi dòng được cập nhật → dùng làm row version mà không thêm cột.

**Cú pháp**

```csharp
// Domain
public uint Version { get; private set; }

// TicketInventoryConfiguration
builder.HasKey(t => t.TicketTypeId);
builder.Property(t => t.TicketTypeId).ValueGeneratedNever();
builder.Ignore(t => t.Available);
builder.Property(t => t.Version).IsRowVersion();    // ánh xạ xmin (hoặc [Timestamp])
```

**Ví dụ** — xem `xmin` đổi sau mỗi `UPDATE`:

```sql
select xmin, * from inv;                 -- xmin = 905, reserved = 0
update inv set reserved = 5 where id = 1;
select xmin, * from inv;                 -- xmin = 906, reserved = 5
```

Migration có dòng `xmin = table.Column<uint>(type: "xid", rowVersion: true, …)` nhưng Npgsql **không tạo cột**: `\d booking.ticket_inventory` chỉ thấy 5 cột `ticket_type_id, event_id, quantity, reserved, sold` (đo thật).

**Sơ đồ** — hai request giữ vé cùng lúc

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

**Xử lý `DbUpdateConcurrencyException`** — không bắt → 500. Đúng: đọc lại và thử lại vài lần; hết lượt thì trả **409**.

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

**Lưu ý**
- Đã thử khi soạn: hai `DbContext` cùng đọc một dòng 5 vé, cả hai `Reserve(5)` → context lưu trước thành công, context sau ném `DbUpdateConcurrencyException`.
- Lựa chọn khác cho tồn kho: một câu `UPDATE` nguyên tử có điều kiện (mục 16).

→ README [2.I](README.md#i-optimistic-concurrency-bằng-xmin-buổi-48)

## 7. Thời gian UTC và khóa Guid v7

**Là gì — `timestamptz` chỉ nhận UTC**

| PostgreSQL | Lưu gì | .NET (Npgsql 6+) |
|---|---|---|
| `timestamp with time zone` (`timestamptz`) | Một **thời điểm** tuyệt đối, lưu UTC | `DateTime` **Kind = Utc** (mặc định EF ánh xạ `DateTime` vào đây); `DateTimeOffset` chỉ offset 0 |
| `timestamp without time zone` | Ngày giờ "trên lịch", không múi giờ | `DateTime` Kind = Unspecified / Local |

**Cú pháp**

```csharp
public class EventQueries(EventsDbContext db, TimeProvider time)
{
    // ...
    var now = time.GetUtcNow().UtcDateTime;
}
services.TryAddSingleton(TimeProvider.System);     // test thay bằng FakeTimeProvider
```

**Ví dụ**

```sql
select now(), now() at time zone 'Asia/Ho_Chi_Minh';
-- 2026-11-12 03:32:26+00 | 2026-11-12 10:32:26
```

`Event.Create(..., DateTime.Now, ...)` rồi `SaveChangesAsync` → `DbUpdateException`, bên trong: `Cannot write DateTime with Kind=Local to PostgreSQL type 'timestamp with time zone', only UTC is supported` — lỗi **lúc lưu**, không phải lúc biên dịch.

**Là gì — khóa Guid sinh trong code**

| Loại khóa | Ưu | Nhược |
|---|---|---|
| `int` identity (DB sinh) | Nhỏ, có thứ tự | Phải `INSERT` mới có Id; dễ đoán (dò Id) |
| `Guid.NewGuid()` (v4) | Sinh ở code, không đoán được | Ngẫu nhiên → chèn rải rác B-tree, index phân mảnh |
| `Guid.CreateVersion7()` (.NET 9+) | Sinh ở code, **tăng theo thời gian** → chèn cuối index | 16 byte; lộ thời điểm tạo |

```csharp
return new Event { Id = Guid.CreateVersion7(), /* ... */ };
builder.Property(e => e.Id).ValueGeneratedNever();   // BẮT BUỘC khi Id sinh trong code
```

**Lưu ý**
- Thiếu `ValueGeneratedNever()`: EF coi khóa Guid là "được sinh khi thêm" → entity con mới thêm vào aggregate **đã lưu** đã có khóa → tưởng đã tồn tại → `UPDATE` 0 dòng → `DbUpdateConcurrencyException: … expected to affect 1 row(s), but actually affected 0 row(s)` → 409 (đo thật). Tạo mới cả cụm thì không lộ lỗi.
- PostgreSQL 18 có hàm `uuidv7()` nếu muốn DB sinh. Npgsql EF Core từ 9.0 cũng sinh Guid v7 mặc định cho khóa Guid để EF tự sinh.
- Giờ Việt Nam là việc của client.

→ README [2.J](README.md#j-postgresql-chỉ-nhận-datetime-utc-buổi-48), [4.M](README.md#m-khóa-guid-sinh-trong-code-thiếu-valuegeneratednever-buổi-49)

## 8. JWT và JwtBearer

**Là gì** — JWT = `header.payload.signature`, mỗi phần base64url. **Không mã hóa** — ai cũng đọc được (jwt.io), chỉ **ký** để chống sửa. Không đặt dữ liệu bí mật vào token.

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

Access token của Identity **không có** `role`, `email` (đo thật) → role lưu DB của app (`events.organizers`, khóa `sub`), email lấy từ `/connect/userinfo`.

**Sơ đồ** — JwtBearer không gọi Identity mỗi request: lần đầu tải discovery + bộ khóa công khai (JWKS) rồi **cache**, sau đó kiểm **cục bộ**.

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

**Cú pháp**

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

public static string GetSub(this ClaimsPrincipal user) =>
    user.FindFirst("sub")?.Value
        ?? throw new InvalidOperationException("Authenticated user has no 'sub' claim");
```

| Cấu hình | Thiếu / sai thì (đo thật) |
|---|---|
| `Authority` | 401, header `WWW-Authenticate: Bearer error="invalid_token", error_description="The issuer '…' is invalid"` |
| `Audience` (= `Resource` của API scope trong Identity) | Token Identity cấp cho API **khác** (cùng issuer) cũng gọi được API này |
| `MapInboundClaims = false` | `sub` bị đổi tên thành `http://schemas.xmlsoap.org/ws/2005/05/identity/claims/nameidentifier` → `FindFirst("sub")` trả `null` → `GetSub()` ném → 500 |

**Lưu ý**
- Hệ quả của kiểm cục bộ: nhanh, Identity sập vẫn kiểm được token đã cấp; nhưng token **không thu hồi được** tới khi hết hạn → access token sống ngắn (15 phút).
- Mặc định `TokenValidationParameters` kiểm issuer, audience, thời hạn (lệch đồng hồ cho phép `ClockSkew` = **5 phút**) và chữ ký. Khóa không khớp `kid` → handler tự tải lại metadata (Identity xoay khóa vẫn chạy).
- Lấy token test: `.\scripts\get-test-token.ps1` (client credentials, client `tickethub-tests`), hoặc Postman Authorization Code + PKCE (client `tickethub-postman`) → `sub` là Guid người dùng.

→ README [2.K](README.md#k-identity-chỉ-xác-thực-app-tự-phân-quyền-buổi-49), [2.L](README.md#l-jwtbearer-kiểm-token-thế-nào-buổi-49), [3.C](README.md#c-jwt-từ-identity-phân-quyền-crud-sự-kiện-buổi-49)

## 9. Phân quyền: policy, requirement, resource-based

**Là gì**

| | Authentication (xác thực) | Authorization (phân quyền) |
|---|---|---|
| Trả lời | **Bạn là ai?** | **Bạn được làm gì?** |
| Ai lo | Identity cấp token, JwtBearer kiểm | App, bằng dữ liệu của app |
| Middleware | `UseAuthentication()` | `UseAuthorization()` |
| Thất bại | **401** | **403** |

Role nằm ở DB của app chứ không ở token: role là của từng app (ban tổ chức chỉ có nghĩa với TicketHub); cấp / gỡ quyền **có hiệu lực ngay**, role trong token phải chờ token hết hạn. Cái giá: mỗi request một truy vấn → cache, nhớ xóa cache khi đổi quyền.

**Các kiểu policy**

| Kiểu | Cú pháp | Khi nào |
|---|---|---|
| Đã đăng nhập | `RequireAuthenticatedUser()` | Mọi endpoint cần token |
| Role | `RequireRole("admin")` | Token có claim role |
| Claim | `RequireClaim("client_id", "tickethub-tests")` | Claim có giá trị cụ thể |
| Assertion | `RequireAssertion(ctx => ...)` | Điều kiện ngắn, không cần DI |
| Requirement + handler | `AddRequirements(new OrganizerRequirement())` | Cần DB / service |
| Resource-based | `IAuthorizationService.AuthorizeAsync(user, resource, requirement)` | Quyết định theo **bản ghi cụ thể** |

**Cú pháp**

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

var organizer = app.MapGroup("/api/organizer/events")
    .RequireAuthorization(AuthPolicies.ApiScope, AuthPolicies.Organizer);   // phải đạt CẢ HAI
app.MapGet("/", () => "TicketHub API").AllowAnonymous();

[Authorize(Policy = "organizer")]          // controller / action
public class OrganizerController : ControllerBase { }
```

`HasClaim("scope", "tickethub.api")` **sai** khi token có `"scope": "openid profile tickethub.api"` — so nguyên chuỗi.

**Default và fallback policy**

| | Áp dụng cho | Mặc định |
|---|---|---|
| `DefaultPolicy` | `[Authorize]` / `RequireAuthorization()` **không** nêu tên policy | `RequireAuthenticatedUser()` |
| `FallbackPolicy` | Endpoint **không có** metadata phân quyền nào | `null` (cho qua) |

"Đóng hết, mở từng chỗ":

```csharp
services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
```

**Requirement + handler tự viết**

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

**Sơ đồ**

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

**Resource-based** — quyền phụ thuộc **bản ghi** (chủ sự kiện): handler có tham số resource, gọi `IAuthorizationService` sau khi nạp bản ghi.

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

**Ví dụ** (đo thật) — token hợp lệ, chưa có trong `organizers` → **403**; `POST /api/dev/organizers/me` → gọi lại **200** `[]`, không cần token mới (chỉ đổi dữ liệu DB).

**Lưu ý**
- Không cần `Fail()`: requirement không được `Succeed` = không đạt (**deny by default**). `Fail()` chỉ dùng khi muốn chặn cứng dù handler khác đã `Succeed`.
- TicketHub làm gọn hơn resource-based: kiểm chủ sở hữu ngay trong service (`GetOwnedAsync`, mục 10).

→ README [2.N](README.md#n-policy-và-requirement-tự-viết-buổi-49)

## 10. 401, 403, 404 và IDOR

**Sơ đồ** — ba tầng kiểm tra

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

**Là gì — IDOR** (Insecure Direct Object Reference, OWASP API1:2023 Broken Object Level Authorization) = có quyền với loại tài nguyên nhưng sửa được **bản ghi của người khác** bằng cách đổi Id trong URL. Role không đủ: "là ban tổ chức" chỉ cho biết bạn được tạo sự kiện, chưa nói sự kiện **này** của ai.

**Cú pháp**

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

// Phía đọc: bản nháp chỉ chủ xem được
db.Events.AsNoTracking()
    .Where(e => e.Id == id && (e.Status != EventStatus.Draft || e.OrganizerId == viewerSub))
```

**Ví dụ** (đo thật) — chèn sự kiện của `someone-else` vào DB, `PUT` bằng token của mình: trước khi sửa `GetOwnedAsync` → **204** (IDOR); sau khi sửa → **404**.

**Lưu ý** — **404 thay vì 403**: 403 ngầm nói "Id này có thật" → kẻ tấn công dò Id hàng loạt (enumeration). GitHub cũng trả 404 cho repo private của người khác.

→ README [2.M](README.md#m-ba-tầng-kiểm-tra-ba-status-code-buổi-49), [4.N](README.md#n-chỉ-kiểm-role-quên-kiểm-chủ-sở-hữu-buổi-49)

---

## 11. Solution theo module và nhiều DbContext

**Cấu trúc** (13 project, cổng API **5200**)

```text
src/
├─ TicketHub.Api                     composition root: AddEventsModule() ... /health
├─ Shared/TicketHub.SharedKernel     DomainException, IIntegrationEvent
└─ Modules/
   ├─ Events/   Domain · Application · Infrastructure · Contracts
   ├─ Booking/  Domain · Application · Infrastructure · Contracts   (Application → Events.Contracts)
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

**Một database, mỗi module một schema**

| | Events | Booking | Payment |
|---|---|---|---|
| DbContext | `EventsDbContext` | `BookingDbContext` | `PaymentDbContext` |
| Schema | `events` | `booking` | `payment` |
| Bảng lịch sử migration | `events.__ef_migrations_history` | `booking.__ef_migrations_history` | `payment.__ef_migrations_history` |
| Project chứa migration | `src/Modules/Events/TicketHub.Events.Infrastructure` | `src/Modules/Booking/TicketHub.Booking.Infrastructure` | `src/Modules/Payment/TicketHub.Payment` |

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

**Health check theo DbContext**

```csharp
builder.Services.AddHealthChecks()
    .AddDbContextCheck<EventsDbContext>("events-db")
    .AddDbContextCheck<BookingDbContext>("booking-db");
app.MapHealthChecks("/health");     // đo thật: docker stop tickethub-db → 503 Unhealthy, start lại → 200 Healthy
```

**Lưu ý**
- Không đổi bảng lịch sử → cả 3 context ghi chung `public.__EFMigrationsHistory`, lịch sử các module trộn lẫn.
- DbContext riêng → Booking không có `DbSet<Event>`, không join chéo được — ranh giới do code giữ. Khóa ngoại **chỉ trong module**.
- DbContext chính là **Unit of Work**: `SaveChangesAsync` lưu mọi thay đổi trong một transaction (một context = một transaction; hai context không chung transaction).
- `UseSnakeCaseNamingConvention()` → query bằng `psql` không phải bọc ngoặc kép.

→ README [2.F](README.md#f-solution-theo-module-buổi-48), [2.G](README.md#g-nhiều-dbcontext-một-database-buổi-48)

## 12. Migration với nhiều DbContext

**Cú pháp** (chạy ở thư mục repo TicketHub, mỗi dòng một lệnh)

```powershell
dotnet ef migrations add InitialBooking --project src/Modules/Booking/TicketHub.Booking.Infrastructure --startup-project src/TicketHub.Api --context BookingDbContext --output-dir Persistence/Migrations
dotnet ef database update --project src/Modules/Booking/TicketHub.Booking.Infrastructure --startup-project src/TicketHub.Api --context BookingDbContext
dotnet ef migrations remove --project src/Modules/Booking/TicketHub.Booking.Infrastructure --startup-project src/TicketHub.Api --context BookingDbContext
dotnet ef migrations script --project src/Modules/Booking/TicketHub.Booking.Infrastructure --startup-project src/TicketHub.Api --context BookingDbContext --idempotent
dotnet ef migrations bundle --project src/Modules/Booking/TicketHub.Booking.Infrastructure --startup-project src/TicketHub.Api --context BookingDbContext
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

**Cách áp migration**

| Cách | Khi nào |
|---|---|
| `dotnet ef database update` | Máy dev |
| `migrations script --idempotent` | Production: DBA xem trước SQL; chạy lại an toàn |
| `migrations bundle` | CI/CD: một file chạy được, không cần SDK / mã nguồn |
| `Database.Migrate()` lúc khởi động app | Dev / demo; production không khuyến nghị (nhiều instance chạy cùng lúc, app cần quyền DDL) |

**Ví dụ** (đo thật) — `TicketInventory` khóa là `TicketTypeId`, chưa cấu hình → `migrations add` lỗi `The entity type 'TicketInventory' requires a primary key to be defined` → `HasKey(t => t.TicketTypeId)`.

→ README [2.G](README.md#g-nhiều-dbcontext-một-database-buổi-48), [3.B](README.md#b-dựng-solution-dbcontext-migration-buổi-48), [4.F](README.md#f-dotnet-ef-không-biết-chọn-context--project-nào-buổi-48)

## 13. Ánh xạ entity giàu bằng Fluent API

**Là gì** — Entity giàu (mục 13) chỉ đổi trạng thái qua method. EF Core **không gọi method** mà dùng reflection → `private` chặn code của mình, không chặn EF.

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
| Bảng con không có `DbSet` | `ToTable("order_items")` (không thì tên class số ít `order_item`, `ticket_type`) |

**Cú pháp**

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

**Kiểu .NET ↔ PostgreSQL (Npgsql)**

| .NET | PostgreSQL |
|---|---|
| `Guid` | `uuid` |
| `string` + `HasMaxLength(200)` | `character varying(200)` |
| `string` không giới hạn | `text` |
| `decimal` + `HasPrecision(12, 2)` | `numeric(12,2)` |
| `DateTime` (UTC) | `timestamp with time zone` |
| `bool` | `boolean` |
| `uint` + `IsRowVersion()` | cột hệ thống `xmin` (kiểu `xid`, không tạo cột mới) |

**Lưu ý** — Configuration viết ở **Infrastructure** (`IEntityTypeConfiguration<T>` + `ApplyConfigurationsFromAssembly`) → Domain không tham chiếu package EF.

→ README [2.H](README.md#h-ánh-xạ-entity-giàu-buổi-48)

## 14. Lỗi nghiệp vụ thành ProblemDetails

**Là gì** — Không bắt `DomainException` → 500, client không biết sai gì. `IExceptionHandler` (.NET 8+) đổi exception thành **ProblemDetails** (RFC 9457, `application/problem+json`).

**Cú pháp**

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

**Lưu ý** — Handler đăng ký nhiều cái chạy theo thứ tự đăng ký; trả `false` để nhường handler sau. Bảng chọn status code ở [mục 18](#18-bảng-chọn-nhanh).

→ README [4.O](README.md#o-trả-500-cho-lỗi-nghiệp-vụ-buổi-49)

## 15. CQRS nhẹ và phân trang

**Là gì** — Tách đường ghi và đường đọc, cùng database, chưa cần MediatR hay database đọc riêng.

| | Ghi (command) | Đọc (query) |
|---|---|---|
| Lớp | `OrganizerEventService` → `IEventRepository` → entity `Event` | `IEventQueries` → `EventQueries` |
| Cách | Nạp aggregate, gọi method Domain, `SaveChanges` một lần | `AsNoTracking()` + `Select` thẳng ra DTO |
| Vì sao | Cần quy tắc nghiệp vụ, change tracking | Chỉ hiển thị: SQL lấy đúng cột, không tốn tracking |

**Sơ đồ**

```mermaid
flowchart LR
    W["POST / PUT"] --> S["OrganizerEventService"]
    S --> RP["IEventRepository"]
    RP --> AG["Aggregate Event - quy tắc"]
    AG --> DB[("PostgreSQL")]
    Q["GET"] --> QS["IEventQueries"]
    QS -- "AsNoTracking + Select DTO" --> DB
```

**Cú pháp — phân trang offset** — thứ tự: **lọc → sắp xếp → phân trang → `Select` DTO**. Không tin input client: kẹp `page`, `pageSize` rồi **dùng biến đã kẹp**. `ORDER BY` kết thúc bằng cột duy nhất.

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

**Ví dụ keyset (cursor)**

```sql
select starts_at, id from events
where (starts_at, id) > ('2027-01-02 00:00:00+00', '01a1cdd2-9019-77cd-8452-0409d77a305f')
order by starts_at, id
limit 20;
```

**Lưu ý**
- `Min(t => (decimal?)t.Price)`: ép nullable để sự kiện chưa có hạng vé trả `null` thay vì lỗi.
- Đã gặp: kẹp xong lại dùng `query.Page` / `query.PageSize` → `pageSize=1000` lấy 1000 dòng, `page=0` → `OFFSET` âm → 500. So sánh offset / keyset ở [mục 18](#18-bảng-chọn-nhanh).

→ README [2.O](README.md#o-đọc-và-ghi-tách-đường-buổi-49), [4.P](README.md#p-kẹp-page--pagesize-xong-lại-dùng-giá-trị-thô-buổi-49)

## 16. Giữ vé và chống bán quá

**Sơ đồ** — use case giữ vé (US-01 / UC-05)

```mermaid
flowchart TD
    R["HoldTicketsRequest"] --> V["ValidationFilter: 1–10 hạng, mỗi hạng 1–4 vé, không lặp"]
    V --> E["IEventsModule: tên, giá, đang bán?, chưa diễn ra?"]
    E --> I["Nạp tồn kho các hạng vé - một truy vấn"]
    I --> O["Order.Place + Reserve + AddItem"]
    O --> S["Một SaveChanges: trừ tồn kho + tạo đơn"]
```

**Cú pháp**

```csharp
var ticketTypes = (await events.GetTicketTypesForBookingAsync(ids, ct)).ToDictionary(t => t.TicketTypeId);
var inventories = await store.GetInventoriesAsync(ids, ct);
var order = Order.Place(customerId, email, now, TimeSpan.FromMinutes(10));   // MỘT đơn cho cả request

foreach (var item in request.Items)
{
    // không tồn tại / !EventIsOnSale / EventStartsAt <= now / thiếu tồn kho → DomainException (400)
    var tt = ticketTypes[item.TicketTypeId];
    inventories[item.TicketTypeId].Reserve(item.Quantity);                     // hết vé → "Only N tickets left"
    order.AddItem(item.TicketTypeId, tt.Name, tt.Price, item.Quantity);        // chép tên / giá lúc giữ
}

store.AddOrder(order);
await store.SaveChangesAsync(ct);   // một transaction: trừ tồn kho + tạo đơn
```

**Ví dụ** (đo thật)

| Tình huống | Kết quả |
|---|---|
| Giữ vé khi sự kiện còn nháp | 400 `"Business rule violated"`, `detail: "Event is not on sale"` |
| Còn 3, giữ 2 | 201 `{ orderId, expiresAt (+10 phút), total: 1000000 }` |
| Còn 1, giữ thêm 2 | 400 `"Only 1 tickets left"` |
| `quantity: 5` + lặp hạng vé | 400, 2 lỗi: `items` → `order.items.duplicate_ticket_type`, `items[0].quantity` → `order.item.quantity_out_of_range` |

Hai khách tranh 2 vé cuối (hạng vé 2 vé, request song song):

| Thời điểm | Người thua |
|---|---|
| Đọc **sau** khi người thắng đã lưu (thường gặp — 3 lượt × 3 request: `201 400 400`) | 400 `Only 0 tickets left` |
| Cả hai **cùng đọc** trước khi ai lưu (phải chèn 1,5 giây chờ giữa đọc và lưu mới thấy) | 409 — `UPDATE ... WHERE xmin = @cũ` không khớp → `DbUpdateConcurrencyException` |

DB luôn `quantity 2 / reserved 2`, **1** dòng `order_items`; transaction của người thua rollback nên đơn của họ không được tạo.

**Lưu ý**
- Đọc Events qua interface (DbContext của Events, **không** chung transaction) — chỉ đọc nên không sao; mọi **ghi** nằm trong schema `booking` → **một** transaction (lý do tồn kho ở Booking).
- Lưu tồn kho và đơn ở hai lần `SaveChanges` → vé bị giữ mà không có đơn. Tạo / lưu đơn trong vòng lặp item → đơn nhiều hạng vé chỉ xử lý hạng đầu.
- So sánh các cách chống bán quá ở [mục 18](#18-bảng-chọn-nhanh).

→ README [2.T](README.md#t-use-case-giữ-vé-buổi-110), [2.U](README.md#u-chống-bán-quá-khi-nhiều-người-giữ-cùng-lúc-buổi-110), [3.D](README.md#d-phần-1--tồn-kho-qua-event-giữ-vé--tickethub-buổi-110)

## 17. Thanh toán: ba kết quả và idempotent

**Sơ đồ**

```mermaid
sequenceDiagram
    participant BK as Booking
    participant PM as Payment
    participant GW as Cổng
    participant H as Handler của Booking
    BK->>BK: của tôi? Pending? chưa hết hạn?
    BK->>PM: IPaymentModule.PayAsync(orderId, total)
    PM->>PM: có payment key order-id? trả kết quả cũ
    PM->>GW: POST /charges, Idempotency-Key order-id
    GW-->>PM: 200 / 402 / 5xx / timeout
    PM->>PM: lưu payment (UNIQUE key)
    PM->>H: PaymentSucceeded / PaymentFailed
    H->>H: Confirm + ConfirmSale, hoặc MarkPaymentFailed + Release
```

Booking → Payment: **interface** (cần kết quả ngay để trả lời khách). Payment → Booking: **event**. Handler chạy cùng request, cùng DbContext của Booking → `PayAsync` đọc `order.Status` là thấy kết quả. Buổi #69 biến luồng này thành Saga.

**Ba kết quả** (đo thật với FakeGateway)

| Cổng trả | Kết quả | Đơn | Tồn kho (quantity/reserved/sold) | Đo thật |
|---|---|---|---|---|
| 200 | `Succeeded` | `Confirmed` | `5/2/0 → 5/0/2` (`ConfirmSale`) | cổng `calls 1, charges 1` |
| **4xx** (402 `card_declined`) | `Failed` | `PaymentFailed`, nhả vé ngay | `5/2/0 → 5/0/0` (`Release`) | thanh toán lại → 400 `Order is PaymentFailed` |
| 5xx sau khi hết retry | `Unknown` → **503** | **vẫn `Pending`** | không đổi | luôn 500 → 503 sau ~2,5 giây (4 lần thử); gọi tiếp → mạch mở → 503 ngay |
| Timeout / mạch mở | `Unknown` → **503** | **vẫn `Pending`** | không đổi | cổng chậm 15 giây → 503 sau ~14 giây (13,9); **cổng vẫn trừ tiền** sau đó |

Không coi 5xx / timeout là thất bại: client bỏ cuộc ≠ cổng dừng. Thanh toán lại cùng key sau `Unknown` → **200 Confirmed**, `charges` **vẫn 1**.

**Idempotent ba lớp**

| Lớp | Cơ chế | Đo thật |
|---|---|---|
| Booking | Đơn `Confirmed` → `AlreadyPaid`, không gọi Payment | Bấm lần 2: 200 `AlreadyPaid` ~0,01 giây, `calls` vẫn 1 |
| Payment | Key `order-{orderId}`; có payment → kết quả cũ; `UNIQUE (idempotency_key)` + bắt unique violation cho request đồng thời | 1 dòng `payment.payments` |
| Cổng | `Idempotency-Key` cùng giá trị → trả lần trừ cũ | `charges` vẫn 1 sau retry Polly / thanh toán lại |

**Lưu ý**
- Key **theo đơn**, không Guid mỗi request (Guid mới = giao dịch mới = trừ thêm).
- `PayAsync` chặn `now >= ExpiresAt` dù job chưa chuyển `Expired` → 400 `Order has expired` (đo thật).
- **Khe hở**: thanh toán 9:59, cổng trả 10:05, job #46 đã `Expired` + nhả vé → tiền trừ, không vé → `LogCritical(... needs refund)` → hoàn tiền / Saga (#69); thu hẹp bằng trạng thái "đang thanh toán" / gia hạn giữ vé khi bắt đầu thanh toán.

→ README [2.V](README.md#v-luồng-thanh-toán-qua-ba-module-buổi-110), [2.W](README.md#w-kết-quả-thanh-toán-có-ba-trạng-thái-buổi-110), [2.X](README.md#x-idempotent-ở-ba-lớp-buổi-110), [2.Y](README.md#y-hết-hạn-và-tranh-chấp-với-job-nhả-vé-buổi-110), [3.E](README.md#e-thanh-toán-đơn--tickethub--fakegateway-buổi-110)

---

## 18. Bảng chọn nhanh

**Chống bán quá**

| Cách | Ưu | Nhược |
|---|---|---|
| Optimistic `xmin` (TicketHub) | Không khóa, quy tắc trong domain (`Reserve`) | Tranh chấp nhiều → nhiều 409 / thử lại |
| `UPDATE ... SET reserved = reserved + n WHERE ... AND quantity - reserved - sold >= n` | Một câu nguyên tử, không cần đọc trước; 0 dòng = hết vé | Quy tắc nằm trong SQL |
| `SELECT ... FOR UPDATE` (pessimistic) | Không lỗi xung đột, người sau đọc số mới | Người sau chờ, nghẽn khi vé hot, deadlock khi khóa nhiều dòng khác thứ tự |
| Redis `DECRBY` | Cực nhanh (flash sale) | Hai nơi giữ số liệu, phải đồng bộ với DB |

**Interface hay event giữa module**

| Cần | Chọn |
|---|---|
| Câu trả lời ngay để làm tiếp | Interface trong `Contracts` |
| Báo "đã xảy ra", bên phát không cần biết ai nghe | Integration event |
| Event không được mất | Outbox (#68) + broker |

**Status code**

| Tình huống | Code |
|---|---|
| Dữ liệu sai định dạng / thiếu field | 400 |
| Vi phạm quy tắc nghiệp vụ (`DomainException`) | 400 (hoặc 409 / 422 tùy quy ước nhóm) |
| Thiếu / sai token | 401 |
| Không đủ quyền | 403 |
| Không tồn tại / không phải của bạn | 404 |
| Xung đột concurrency, trùng dữ liệu | 409 |
| Kết quả thanh toán chưa rõ, thử lại sau | 503 |
| Lỗi không lường trước | 500 (không lộ stack trace) |

**Offset hay keyset**

| | Offset (`Skip/Take`) | Keyset |
|---|---|---|
| SQL | `ORDER BY starts_at, id LIMIT 20 OFFSET 40` | `WHERE (starts_at, id) > (@lastStartsAt, @lastId) ORDER BY starts_at, id LIMIT 20` |
| Nhảy tới trang N | Được | Không (chỉ "trang sau") |
| Trang sâu | Chậm dần (DB vẫn đọc rồi bỏ N dòng) | Ổn định nhờ index |
| Dữ liệu chèn giữa chừng | Có thể trùng / sót dòng | Không |
| Hợp với | Bảng quản trị, có số trang | Feed, cuộn vô hạn, API lớn |

**Khóa chính**

| Cần | Chọn |
|---|---|
| Id có trước khi `INSERT`, không đoán được, index ít phân mảnh | `Guid.CreateVersion7()` + `ValueGeneratedNever()` |
| Nhỏ, đơn giản, không lộ ra ngoài | `int` / `bigint` identity |

## 19. Cấu hình và lệnh hay dùng

**JwtBearer / `TokenValidationParameters`**

| Cấu hình | Mặc định | Ghi chú |
|---|---|---|
| `Authority` | — | Địa chỉ IdP: tải `/.well-known/openid-configuration` + JWKS, so `iss` |
| `Audience` | — | So với `aud`; không đặt → token của API khác lọt |
| `MapInboundClaims` | `true` | Đặt `false` để giữ `sub`, `scope` nguyên tên |
| `RequireHttpsMetadata` | `true` | Chỉ tắt khi IdP dev chạy HTTP |
| `ValidateIssuer` / `ValidateAudience` / `ValidateLifetime` | `true` | |
| `ClockSkew` | 5 phút | Token hết hạn vẫn được chấp nhận thêm ngần này |
| `NameClaimType` | (kiểu claim name) | TicketHub đặt `"sub"` |

**Authorization**

| API | Ý nghĩa |
|---|---|
| `AddAuthorizationBuilder().AddPolicy(name, …)` | Khai báo policy |
| `SetDefaultPolicy(...)` | Cho `[Authorize]` / `RequireAuthorization()` không tên |
| `SetFallbackPolicy(...)` | Cho endpoint không khai báo gì |
| `RequireAuthorization(p1, p2)` | Phải đạt **mọi** policy |
| `AllowAnonymous()` | Bỏ qua phân quyền |

**Lệnh**

```powershell
# PostgreSQL bằng Docker (mật khẩu đặt qua -e POSTGRES_PASSWORD, xem README 3.B)
docker start tickethub-db
docker exec tickethub-db psql -U postgres -d tickethub -c "\dn"
docker exec tickethub-db psql -U postgres -d tickethub -c "\dt booking.*"
# Chạy API (content root đúng → đọc được appsettings.Development.json)
dotnet run --project src/TicketHub.Api            # http://localhost:5200/health
# Identity local (terminal riêng)
dotnet run --project src/Identity.Server --launch-profile https
# Token test
.\scripts\get-test-token.ps1
```

Migration: xem [mục 12](#12-migration-với-nhiều-dbcontext).

## 20. Bẫy hay gặp

| Triệu chứng | Nguyên nhân | Cách sửa | README |
|---|---|---|---|
| Không biết giữ vé bao lâu, bao nhiêu | Story thiếu vế "để…" | Luôn có lý do; quyết định kỹ thuật truy được về đó | [4.A](README.md#a-user-story-không-có-để-buổi-45) |
| Tiêu chí không test được | "Hoạt động đúng", "hiển thị nhanh" | Số liệu cụ thể + đường lỗi | [4.B](README.md#b-tiêu-chí-chấp-nhận-chung-chung-buổi-45) |
| Giữ vé chạm hai module | Chia module theo bảng | Hỏi "ai thay đổi dữ liệu này" | [4.C](README.md#c-chia-module-theo-bảng-thay-vì-theo-nghiệp-vụ-buổi-45) |
| Tách service phải đập lại schema | FK / join / navigation chéo module | Chỉ lưu Id + snapshot | [4.D](README.md#d-khóa-ngoại-và-join-chéo-module-buổi-45), [4.H](README.md#h-khóa-ngoại-chéo-module-do-thói-quen-buổi-48) |
| Project phình mãi không xong | Không có "ngoài phạm vi" | Bảng trong / ngoài MVP | [4.E](README.md#e-phạm-vi-không-có-ngoài-phạm-vi-buổi-45) |
| `More than one DbContext was found` | `dotnet ef` thiếu tham số | Đủ `--project`, `--startup-project`, `--context` | [4.F](README.md#f-dotnet-ef-không-biết-chọn-context--project-nào-buổi-48) |
| Lịch sử migration các module trộn lẫn | Chung `public.__EFMigrationsHistory` | `MigrationsHistoryTable(..., schema)` | [4.G](README.md#g-dùng-chung-bảng-lịch-sử-migration-buổi-48) |
| `requires a primary key to be defined` | Khóa không tên `Id` | `HasKey(t => t.TicketTypeId)` | [3.B](README.md#b-dựng-solution-dbcontext-migration-buổi-48) |
| `Cannot write DateTime with Kind=Local…` lúc lưu | `DateTime.Now` vào `timestamptz` | `DateTime.UtcNow` / `TimeProvider` | [4.I](README.md#i-datetimenow-với-postgresql-buổi-48) |
| `Connection string 'TicketHub' is missing` | Chạy app sai thư mục (content root sai) | `dotnet run --project src/TicketHub.Api` / `ConnectionStrings__TicketHub` | [4.J](README.md#j-chạy-app-sai-thư-mục-buổi-48) |
| Mọi người đều 403 | Tin token có `role` / `email` | Soi token thật, role lưu DB của app | [4.K](README.md#k-tin-role--email-trong-token-mà-không-đọc-tài-liệu-idp-buổi-49) |
| Token của API khác gọi được API này | Quên `Audience` | `Audience` + policy scope | [4.L](README.md#l-quên-audience-buổi-49) |
| `FindFirst("sub")` trả `null` → 500 | Quên `MapInboundClaims = false` | Tắt map claim | [2.L](README.md#l-jwtbearer-kiểm-token-thế-nào-buổi-49) |
| Policy scope luôn 403 | `HasClaim("scope", …)` so nguyên chuỗi | `Split(' ')` rồi `Contains` | [2.L](README.md#l-jwtbearer-kiểm-token-thế-nào-buổi-49) |
| 409 / concurrency khi thêm con vào aggregate đã lưu | Guid sinh trong code thiếu `ValueGeneratedNever()` | `ValueGeneratedNever()` cho mọi khóa sinh trong code | [4.M](README.md#m-khóa-guid-sinh-trong-code-thiếu-valuegeneratednever-buổi-49) |
| Người thứ hai nhận 500 khi tranh vé | Không bắt `DbUpdateConcurrencyException` | Thử lại vài lần, hết lượt 409 | [2.I](README.md#i-optimistic-concurrency-bằng-xmin-buổi-48) |
| Sửa được sự kiện người khác (204) | Chỉ kiểm role, quên chủ sở hữu (IDOR) | Kiểm `OrganizerId` ở service, trả 404 | [4.N](README.md#n-chỉ-kiểm-role-quên-kiểm-chủ-sở-hữu-buổi-49) |
| Lỗi nghiệp vụ ra 500 | Không bắt `DomainException` | `IExceptionHandler` → 400 / 409 ProblemDetails | [4.O](README.md#o-trả-500-cho-lỗi-nghiệp-vụ-buổi-49) |
| `pageSize=1000` lấy 1000 dòng, `page=0` → 500 | Kẹp xong lại dùng giá trị thô | Dùng biến đã kẹp + `ThenBy(Id)` | [4.P](README.md#p-kẹp-page--pagesize-xong-lại-dùng-giá-trị-thô-buổi-49) |
| Events đổi cột là Booking vỡ | Module đọc bảng / reference Domain của nhau | Interface trong `Contracts` / event | [4.Q](README.md#q-module-đọc-bảng--reference-domain-của-module-khác-buổi-110) |
| Event tới lần 2 → trùng / lỗi khóa chính | Handler không idempotent | Kiểm "đã xử lý chưa" + khóa duy nhất | [4.R](README.md#r-handler-không-idempotent-buổi-110) |
| Hạng vé có, tồn kho không | Tưởng event trong process luôn tới | Backfill tạm; Outbox (#68) | [4.S](README.md#s-tưởng-event-trong-process-luôn-tới-buổi-110) |
| Bán quá | Kiểm còn vé rồi trừ, không cơ chế đồng thời | `xmin` / UPDATE có điều kiện / khóa | [4.T](README.md#t-kiểm-tra-còn-vé-rồi-mới-trừ-không-có-cơ-chế-đồng-thời-buổi-110) |
| Vé bị giữ không có đơn | Trừ tồn kho và tạo đơn hai lần lưu | Một `SaveChanges` | [4.U](README.md#u-trừ-tồn-kho-và-tạo-đơn-ở-hai-lần-lưu-buổi-110) |
| Khách trả giá khác lúc giữ | Đọc giá lúc thanh toán | Snapshot tên / giá vào `order_items` | [4.V](README.md#v-đọc-giá-lúc-thanh-toán-thay-vì-lưu-lúc-giữ-buổi-110) |
| Đơn nhiều hạng vé chỉ xử lý hạng đầu | Tạo / lưu đơn trong vòng lặp item | Một đơn, lưu sau vòng lặp | [3.D](README.md#d-phần-1--tồn-kho-qua-event-giữ-vé--tickethub-buổi-110) |
| Trừ tiền hai lần | Coi timeout / 5xx là thất bại | `Unknown`, giữ `Pending`, thử lại cùng key | [4.W](README.md#w-coi-timeout--5xx-là-thanh-toán-thất-bại-buổi-110) |
| Mỗi lần bấm một lần trừ | Key idempotency ngẫu nhiên | Key theo đơn `order-{id}` | [4.X](README.md#x-key-idempotency-ngẫu-nhiên-mỗi-lần-bấm-buổi-110) |
| Hai dòng payment / hai event | Chỉ `if` kiểm payment đã có | `UNIQUE` + bắt unique violation | [4.Y](README.md#y-chỉ-kiểm-tra-đã-có-payment-chưa-bằng-if-buổi-110) |
| Vé đã nhả mà đơn còn `Pending` | Handler thất bại quên `MarkPaymentFailed` | Đổi đơn + nhả vé cùng nhau | [3.E](README.md#e-thanh-toán-đơn--tickethub--fakegateway-buổi-110) |
| Tiền trừ mà không có vé | Khe "đã trả tiền nhưng đơn hết hạn" | Log critical, hoàn tiền / Saga (#69) | [4.Z](README.md#z-quên-khe-đã-trả-tiền-nhưng-đơn-đã-hết-hạn-buổi-110) |

## 21. Câu hỏi phỏng vấn

1. **Giới thiệu ngắn project TicketHub.** Hệ thống bán vé sự kiện: ban tổ chức tạo sự kiện và hạng vé, khách xem danh sách, giữ vé 10 phút rồi thanh toán; sơ đồ ghế, mã giảm giá, hoàn vé ngoài phạm vi. Kỹ thuật: .NET 10, modular monolith (Events, Booking, Payment, Notification), EF Core + PostgreSQL mỗi module một schema, JWT từ Identity server riêng (OpenIddict). → [1](#1-phân-tích-yêu-cầu)
2. **Phân tích yêu cầu thế nào trước khi code?** Use case vẽ phạm vi; user story "Là…, tôi muốn…, để…" — vế "để" quyết định giải pháp; acceptance criteria Given / When / Then có số liệu và đường lỗi, mỗi tiêu chí một test; vẽ ERD và state machine của đơn. → [1](#1-phân-tích-yêu-cầu), [2](#2-erd-và-vòng-đời-đơn)
3. **Vì sao modular monolith mà không microservices?** Một app, một DB → không lỗi mạng, transaction phân tán, nhiều pipeline. Ranh giới vẫn cứng: DbContext + schema riêng, chỉ reference `Contracts`, giao tiếp qua interface / event; tách service thì interface → HTTP, event → broker. → [11](#11-solution-theo-module-và-nhiều-dbcontext)
4. **Quyết định dữ liệu thuộc module nào?** Module nào **thay đổi** dữ liệu thì sở hữu: `ticket_inventory` thuộc Booking vì giữ / nhả / bán đều là nghiệp vụ Booking → giữ vé một module, một transaction. → [3](#3-ranh-giới-dữ-liệu-giữa-module)
5. **Vì sao `order_items` lưu tên và giá, không join sang Events?** Snapshot: Events đổi giá không làm sai đơn cũ, xem đơn không cần gọi Events; không FK chéo nên tách được database. → [3](#3-ranh-giới-dữ-liệu-giữa-module)
6. **Hai module giao tiếp thế nào?** Cần kết quả ngay → interface trong `Contracts` (`IEventsModule`, `IPaymentModule`); báo tin → integration event (`TicketTypeCreated`, `PaymentSucceeded`). Không đọc bảng của nhau. → [4](#4-module-giao-tiếp-interface-và-event)
7. **Bus event trong process có giới hạn gì? Vì sao handler idempotent?** Event không được lưu, chạy cùng request sau khi bên phát đã lưu → handler lỗi thì 500 nhưng dữ liệu hai module lệch; không retry → Outbox. Event có thể tới nhiều lần (phát lại, at-least-once) → handler kiểm "đã xử lý chưa". → [5](#5-bus-event-trong-process-và-handler-idempotent)
8. **Phần khó nhất? Chống bán quá thế nào?** Optimistic concurrency với `xmin` làm row version: request sau `UPDATE ... WHERE xmin = @cũ` 0 dòng → `DbUpdateConcurrencyException` → thử lại / 409. Đo thật: DB luôn `quantity 2 / reserved 2`, 1 dòng `order_items`. → [16](#16-giữ-vé-và-chống-bán-quá)
9. **Vì sao optimistic mà không `FOR UPDATE` hay Redis?** Optimistic không khóa, quy tắc trong domain; `FOR UPDATE` bắt người sau chờ, dễ nghẽn / deadlock; UPDATE có điều kiện đưa quy tắc vào SQL; Redis nhanh nhưng hai nơi giữ số liệu. Xung đột hiếm → optimistic. → [18](#18-bảng-chọn-nhanh)
10. **Concurrency token trong EF Core hoạt động thế nào?** EF giữ giá trị gốc lúc đọc, thêm vào `WHERE` của `UPDATE` / `DELETE`; 0 dòng → `DbUpdateConcurrencyException`. Row version do DB tự đổi (SQL Server `rowversion`, PostgreSQL `xmin` qua `IsRowVersion()`). → [6](#6-optimistic-concurrency-bằng-xmin)
11. **Thanh toán timeout xử lý thế nào? Tránh trừ tiền hai lần?** Ba kết quả: 200 → `Confirmed`; 4xx → `PaymentFailed`, nhả vé; 5xx / timeout → `Unknown`, 503, đơn vẫn `Pending` (cổng có thể đã trừ). Idempotent ba lớp với key `order-{orderId}`. → [17](#17-thanh-toán-ba-kết-quả-và-idempotent)
12. **Thiết kế còn điểm yếu nào?** Event trong process có thể mất (→ Outbox); handler chạy trong request (→ broker); khe "đã trả tiền nhưng đơn hết hạn" chỉ `LogCritical` (→ hoàn tiền / Saga). → [5](#5-bus-event-trong-process-và-handler-idempotent), [17](#17-thanh-toán-ba-kết-quả-và-idempotent)
13. **JwtBearer kiểm token thế nào, có gọi Identity mỗi request không?** Không: lần đầu tải discovery + JWKS rồi cache, sau đó kiểm cục bộ chữ ký, `iss`, `aud`, `exp` (lệch giờ cho phép 5 phút). Hệ quả: token không thu hồi được → sống ngắn. → [8](#8-jwt-và-jwtbearer)
14. **`Authority` và `Audience` khác nhau thế nào?** `Authority` = ai phát hành (tìm khóa, so `iss`); `Audience` = token cấp cho API nào (so `aud`); không kiểm `aud` thì token của API khác cùng issuer cũng dùng được. → [8](#8-jwt-và-jwtbearer)
15. **Vì sao role lưu DB của app, không trong token?** Role là của từng app; đổi trong DB có hiệu lực ngay, trong token phải chờ hết hạn. Cái giá: một truy vấn mỗi request → cache. → [9](#9-phân-quyền-policy-requirement-resource-based)
16. **Policy, requirement, handler là gì? Default và fallback policy?** Policy = tập requirement; handler gọi `Succeed` khi đạt, không `Succeed` = không đạt. Default policy dùng cho `[Authorize]` không tên; fallback policy cho endpoint không khai báo gì (đặt `RequireAuthenticatedUser` để đóng hết, mở bằng `AllowAnonymous`). → [9](#9-phân-quyền-policy-requirement-resource-based)
17. **Resource-based authorization dùng khi nào?** Khi quyền phụ thuộc bản ghi cụ thể (chủ sự kiện): nạp bản ghi rồi `IAuthorizationService.AuthorizeAsync(user, resource, requirement)`. → [9](#9-phân-quyền-policy-requirement-resource-based)
18. **IDOR là gì? Vì sao trả 404 thay vì 403?** Đổi Id trong URL để sửa bản ghi người khác (OWASP API1 BOLA). Kiểm chủ sở hữu ở service; 403 ngầm xác nhận Id tồn tại → dò được, nên "không có" và "không phải của bạn" cùng 404. → [10](#10-401-403-404-và-idor)
19. **Lỗi nghiệp vụ trả về client thế nào?** `IExceptionHandler` đổi `DomainException` → 400, `DbUpdateConcurrencyException` → 409, dạng ProblemDetails (RFC 9457); lỗi khác 500 không lộ stack trace. → [14](#14-lỗi-nghiệp-vụ-thành-problemdetails)
20. **Vì sao `Guid.CreateVersion7()`? Có gặp lỗi gì?** Sinh trong code, không đoán được, tăng theo thời gian → ít phân mảnh B-tree. Phải `ValueGeneratedNever()`, không thì thêm con vào aggregate đã lưu ra `UPDATE` 0 dòng → concurrency exception. → [7](#7-thời-gian-utc-và-khóa-guid-v7)
21. **Áp migration lên production thế nào?** Không gọi `Migrate()` lúc khởi động; dùng `migrations script --idempotent` (xem trước SQL) hoặc `migrations bundle` trong CI/CD. Nhiều DbContext → chỉ rõ `--context`, mỗi module bảng lịch sử riêng. → [12](#12-migration-với-nhiều-dbcontext)
22. **API danh sách được tối ưu thế nào?** CQRS nhẹ: đọc bằng `AsNoTracking` + `Select` DTO; phân trang lọc → sắp xếp (`ThenBy(Id)`) → `Skip/Take`, kẹp input; danh sách lớn dùng keyset. → [15](#15-cqrs-nhẹ-và-phân-trang)

## 22. Nguồn

- EF Core — nhiều DbContext / migration: https://learn.microsoft.com/ef/core/managing-schemas/migrations/ · áp migration production: https://learn.microsoft.com/ef/core/managing-schemas/migrations/applying · CLI `dotnet ef`: https://learn.microsoft.com/ef/core/cli/dotnet
- EF Core — concurrency: https://learn.microsoft.com/ef/core/saving/concurrency · backing field: https://learn.microsoft.com/ef/core/modeling/backing-field · giá trị khóa sinh: https://learn.microsoft.com/ef/core/modeling/generated-properties · phân trang: https://learn.microsoft.com/ef/core/querying/pagination
- Npgsql EF Core — `xmin` concurrency: https://www.npgsql.org/efcore/modeling/concurrency.html · ngày giờ: https://www.npgsql.org/doc/types/datetime.html · release 9.0 (Guid v7): https://www.npgsql.org/efcore/release-notes/9.0.html
- PostgreSQL — cột hệ thống `xmin`: https://www.postgresql.org/docs/current/ddl-system-columns.html · `SELECT ... FOR UPDATE`: https://www.postgresql.org/docs/current/explicit-locking.html · hàm UUID: https://www.postgresql.org/docs/current/functions-uuid.html
- ASP.NET Core — JWT bearer: https://learn.microsoft.com/aspnet/core/security/authentication/configure-jwt-bearer-authentication · policy: https://learn.microsoft.com/aspnet/core/security/authorization/policies · resource-based: https://learn.microsoft.com/aspnet/core/security/authorization/resourcebased · xử lý lỗi / ProblemDetails: https://learn.microsoft.com/aspnet/core/fundamentals/error-handling · health check: https://learn.microsoft.com/aspnet/core/host-and-deploy/health-checks
- `Guid.CreateVersion7`: https://learn.microsoft.com/dotnet/api/system.guid.createversion7
- RFC 7519 (JWT): https://www.rfc-editor.org/rfc/rfc7519 · RFC 9457 (Problem Details): https://www.rfc-editor.org/rfc/rfc9457
- OWASP API Security Top 10 2023 — API1 BOLA: https://owasp.org/API-Security/editions/2023/en/0xa1-broken-object-level-authorization/
