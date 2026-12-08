# Microservices — Nhất quán dữ liệu — Sổ tay tra cứu (Mục 27)

> Ôn nhanh: lý thuyết ngắn, cú pháp, ví dụ, sơ đồ. Bài học chi tiết và kết quả chạy thật: [README.md](README.md). Code thật: `D:\MyData\MyProjects\TicketHub` (outbox — `BookingDbContext`, `Program.cs`, `PaymentResultHandlers.cs`) và [SagaLab](SagaLab/) (saga — `SagaLab.Orders/OrderStateMachine.cs`, `SagaLab.Inventory/Program.cs`).
>
> Phiên bản: .NET 10 · MassTransit / MassTransit.RabbitMQ / MassTransit.EntityFrameworkCore 8.5.12 · RabbitMQ 4.4.1 · PostgreSQL 18.

## Mục lục

- [1. Dual write](#1-dual-write)
- [2. Transactional Outbox](#2-transactional-outbox)
- [3. MassTransit EF Outbox — cấu hình](#3-masstransit-ef-outbox--cấu-hình)
- [4. Thứ tự Publish và SaveChanges](#4-thứ-tự-publish-và-savechanges)
- [5. Saga và bước bù trừ](#5-saga-và-bước-bù-trừ)
- [6. Choreography](#6-choreography)
- [7. Orchestration — state machine](#7-orchestration--state-machine)
- [8. So sánh hai kiểu](#8-so-sánh-hai-kiểu)
- [9. Lưu trạng thái saga](#9-lưu-trạng-thái-saga)
- [10. Chạy SagaLab](#10-chạy-sagalab)
- [11. Bẫy hay gặp](#11-bẫy-hay-gặp)
- [12. Câu hỏi phỏng vấn hay gặp](#12-câu-hỏi-phỏng-vấn-hay-gặp)

---

## 1. Dual write

Một thao tác nghiệp vụ ghi vào **hai hệ thống** (PostgreSQL + RabbitMQ) mà không có transaction chung.

| Thứ tự | Hỏng ở giữa | Hậu quả |
|---|---|---|
| Lưu → gửi | RabbitMQ tắt / process sập sau commit | Đơn `Confirmed`, **event mất** (#64: request treo 198 giây → 499, không email) |
| Gửi → lưu | Lưu lỗi | Event **đã đi** → email cho đơn không tồn tại |
| 2PC | — | RabbitMQ không hỗ trợ; 2PC chậm, khóa lâu, bên điều phối chết là kẹt |

---

## 2. Transactional Outbox

```mermaid
sequenceDiagram
    participant H as Handler
    participant DB as PostgreSQL
    participant D as Dịch vụ nền
    participant R as RabbitMQ
    H->>H: Publish → thêm OutboxMessage vào DbContext
    H->>DB: SaveChanges: UPDATE orders + INSERT outbox_message (một transaction)
    D->>DB: đọc message chưa gửi
    D->>R: gửi
    D->>DB: xóa dòng đã gửi
```

| Bảo đảm | Không bảo đảm |
|---|---|
| Đơn và event cùng còn / cùng mất | Gửi **đúng một lần** — trùng khi sập giữa "gửi" và "xóa" → consumer idempotent |
| Event không mất khi RabbitMQ tắt | Gửi **ngay** — có độ trễ (RabbitMQ sống lại ~12 giây sau mới gửi) |
| Request không chạm RabbitMQ (200 trong ~46 ms dù RabbitMQ tắt) | Thứ tự giữa các outbox khác nhau |

**Inbox** (phía consumer, bảng `inbox_state`): ghi `MessageId` đã xử lý để bỏ bản trùng.

---

## 3. MassTransit EF Outbox — cấu hình

```csharp
// BookingDbContext.OnModelCreating
modelBuilder.AddInboxStateEntity();
modelBuilder.AddOutboxMessageEntity();
modelBuilder.AddOutboxStateEntity();

// Program.cs
builder.Services.AddMassTransit(x =>
{
    x.AddEntityFrameworkOutbox<BookingDbContext>(o =>
    {
        o.UsePostgres();   // khóa dòng FOR UPDATE SKIP LOCKED
        o.UseBusOutbox();  // IPublishEndpoint trong scope → ghi vào DbContext
    });
    x.UsingRabbitMq(...);
});
```

```powershell
dotnet ef migrations add AddMassTransitOutbox -p src/Modules/Booking/TicketHub.Booking.Infrastructure -s src/TicketHub.Api -c BookingDbContext -o Persistence/Migrations
```

| Bảng (schema `booking`, snake_case) | Nội dung |
|---|---|
| `outbox_message` | Message chờ gửi: `message_type`, `destination_address`, `body`, `sent_time` |
| `outbox_state` | Một lô của một `SaveChanges`: `delivered`, `last_sequence_number`, `lock_id` |
| `inbox_state` | Dùng cho Inbox |

Bảng outbox phải ở **cùng database** với dữ liệu nghiệp vụ — khác database là quay lại dual write.

```powershell
docker compose exec db psql -U postgres -d tickethub -c "select message_type, sent_time from booking.outbox_message"
docker compose exec db psql -U postgres -d tickethub -c "select outbox_id, created, delivered from booking.outbox_state"
```

---

## 4. Thứ tự Publish và SaveChanges

```csharp
// ĐÚNG: publish trước, lưu sau, cùng scope / cùng DbContext
order.Confirm(now);
await integrationEvents.PublishAsync(new OrderConfirmed(...), ct);   // → OrderConfirmedBusHandler → IPublishEndpoint.Publish
await store.SaveChangesAsync(ct);                                    // UPDATE orders + INSERT outbox_message
```

| Thứ tự | Kết quả (đã thử) |
|---|---|
| Lưu → publish | Thanh toán 200, `outbox_message` **0**, không email, **không lỗi** — message vào change tracker sau lần `SaveChanges` cuối, bị bỏ khi hết scope |
| Publish → lưu | Một `DbCommand`: `UPDATE booking.orders`, `INSERT outbox_state`, `UPDATE ticket_inventory`, `INSERT outbox_message` |

---

## 5. Saga và bước bù trừ

**Saga** = giao dịch nghiệp vụ qua nhiều service, chia thành chuỗi **transaction cục bộ** nối nhau bằng message; bước sau hỏng thì chạy **bước bù trừ** cho các bước đã xong.

| | Rollback | Bù trừ |
|---|---|---|
| Khi nào | Trước commit | **Sau** commit của bước trước |
| Người khác thấy | Không | **Đã thấy** trạng thái trung gian (vé đang giữ, đơn `Pending`) |
| Bản chất | DB tự xóa | **Nghiệp vụ mới**: trả hàng, hoàn tiền, email xin lỗi |
| Có thể lỗi | — | Có → idempotent + retry |

API của luồng saga trả **`202 Accepted`**, kết quả đến sau — client hỏi lại (`GET /orders/{id}`).

---

## 6. Choreography

```mermaid
sequenceDiagram
    participant O as Orders
    participant I as Inventory
    participant P as Payment
    O->>I: OrderSubmitted
    I->>P: StockReserved (mang Amount, CardNumber)
    P-->>I: PaymentFailed (mang Sku, Quantity)
    I->>I: trả hàng (bù trừ)
    I-->>O: StockReleased
```

```csharp
// Inventory — bù trừ: nghe event thất bại của Payment
public class PaymentFailedConsumer(StockStore store) : IConsumer<PaymentFailed>
{
    public async Task Consume(ConsumeContext<PaymentFailed> context)
    {
        store.Release(context.Message.OrderId);   // idempotent
        await context.Publish(new StockReleased(context.Message.OrderId));
    }
}
```

- Mỗi service **nghe event** của service khác và tự quyết; queue = "ai nghe event của ai" (`saga-lab-order-submitted` → Inventory…).
- Event phải **mang đủ dữ liệu** cho bên sau (event-carried state).
- Không ai có toàn bộ luồng; trạng thái cuối do Orders **suy ra** từ event.

---

## 7. Orchestration — state machine

```mermaid
stateDiagram-v2
    [*] --> Reserving: OrderSubmitted / Send ReserveStock
    Reserving --> Charging: StockReserved / Send ChargePayment
    Reserving --> [*]: StockReservationFailed / Publish OrderCancelled
    Charging --> [*]: PaymentCompleted / Publish OrderConfirmed
    Charging --> Releasing: PaymentFailed / Send ReleaseStock
    Releasing --> [*]: StockReleased / Publish OrderCancelled
```

```csharp
public class OrderState : SagaStateMachineInstance
{
    public Guid CorrelationId { get; set; }
    public string CurrentState { get; set; } = null!;
    public string Sku { get; set; } = "";
    public decimal Amount { get; set; }
}

public class OrderStateMachine : MassTransitStateMachine<OrderState>
{
    public State Reserving { get; private set; } = null!;
    public Event<OrderSubmitted> Submitted { get; private set; } = null!;

    public OrderStateMachine()
    {
        InstanceState(x => x.CurrentState);
        Event(() => Submitted, x => x.CorrelateById(m => m.Message.OrderId));

        Initially(
            When(Submitted)
                .Then(context => context.Saga.Sku = context.Message.Sku)
                .Send(new Uri("queue:saga-lab-reserve-stock"), context => new ReserveStock(context.Saga.CorrelationId, context.Saga.Sku, context.Saga.Quantity))
                .TransitionTo(Reserving));

        During(Charging,
            When(PaymentFailedEvent)
                .Send(new Uri("queue:saga-lab-release-stock"), context => new ReleaseStock(...))   // bù trừ
                .TransitionTo(Releasing));

        SetCompletedWhenFinalized();
    }
}

// đăng ký
x.AddSagaStateMachine<OrderStateMachine, OrderState>().InMemoryRepository();   // lab — thật: EF / Redis
```

| Thành phần | Vai trò |
|---|---|
| `CorrelateById` | Event → đúng saga (`OrderId` = `CorrelationId`) |
| `Initially(When(...))` | Event tạo saga mới |
| `During(State, When(...))` | Xử lý event ở một trạng thái |
| `.Send(uri, ...)` | Lệnh tới **đúng một** queue |
| `.Publish(...)` | Event kết quả (`OrderConfirmed`, `OrderCancelled`) |
| `.Finalize()` + `SetCompletedWhenFinalized()` | Xong → xóa saga |

---

## 8. So sánh hai kiểu

| | Choreography | Orchestration |
|---|---|---|
| Ai biết cả luồng | Không ai | Saga |
| Giao tiếp | Event (`Publish`) | Lệnh (`Send`) + event kết quả |
| Thêm / đổi bước | Sửa nhiều service | Sửa một state machine |
| Theo dõi đơn | Ghép event | Đọc trạng thái saga |
| Điểm yếu | Khó thấy luồng, khó test cả luồng | Thành phần tập trung, phải lưu bền |
| Hợp với | Luồng ngắn, ít nhánh lỗi | Luồng dài, nhiều bù trừ / timeout |

TicketHub: `PaymentFailed` → Booking nhả vé = choreography trong process.

---

## 9. Lưu trạng thái saga

Đã thử với `InMemoryRepository()`: Payment tắt, đặt đơn (saga ở `Charging`, lệnh `ChargePayment` chờ trong queue) → khởi động lại Orders → bật Payment:

- Payment **vẫn trừ tiền** (lệnh còn trong queue)
- `PaymentCompleted` tới nhưng **không còn saga** → bị **bỏ im lặng** (không `_error`, không `_skipped`)
- Đơn **404**, hàng giữ mãi

→ Repository bền: `.EntityFrameworkRepository(...)` **kèm outbox** (trạng thái mới + lệnh tiếp theo chung transaction), Redis, MongoDB.

---

## 10. Chạy SagaLab

```powershell
cd D:\MyData\MyProjects\TicketHub; docker compose up -d rabbitmq
cd D:\MyData\MyProjects\learning-notes\src\27_DataConsistency\SagaLab
foreach ($p in "Orders", "Inventory", "Payment") {
    Start-Process powershell -ArgumentList "-NoExit", "-Command", "dotnet run --project SagaLab.$p" -WorkingDirectory (Get-Location)
}
```

| | |
|---|---|
| Cổng | Orders 5410 · Inventory 5411 · Payment 5412 |
| Đổi kiểu | `Saga:Mode` (`Choreography` / `Orchestration`) trong `appsettings.json` của **cả ba**, chạy lại cả ba |
| Thử | `SagaLab.http`: thẻ thường → `Confirmed`; thẻ `…0000` → bù trừ, `Cancelled card_declined`; VIP 9 → `Cancelled out_of_stock` |
| Queue | Tiền tố `saga-lab-` (không đụng queue TicketHub) |

---

## 11. Bẫy hay gặp

| Bẫy | Hậu quả | Cách tránh |
|---|---|---|
| `SaveChanges` trước `Publish` (bus outbox) | Event mất im lặng | Publish trước, lưu sau, cùng scope |
| Publish qua outbox ở scope / `DbContext` khác | Message không được lưu | Outbox cho đúng `DbContext` được `SaveChanges` |
| Tưởng outbox = exactly-once | Gửi trùng sau sự cố | Consumer idempotent |
| Đổi thứ tự cho outbox làm luồng Hangfire chạy trước commit | Job có, đơn chưa lưu | Biết outbox chỉ bảo vệ đường `IPublishEndpoint` |
| Coi bù trừ là rollback | Quên hậu quả đã lộ ra ngoài | Bù trừ là nghiệp vụ, idempotent, có retry |
| Saga trong bộ nhớ | Restart mất saga, event bị bỏ | Repository bền + outbox |
| Chạy lẫn choreography / orchestration | Bước bị bỏ / chạy hai lần | Một kiểu cho cả hệ |
| Queue cũ sau khi đổi kiểu | Message tích mãi, không consumer | Xóa queue không dùng |
| Event thiếu dữ liệu (choreography) | Phải gọi ngược đồng bộ | Event mang đủ dữ liệu |

## 12. Câu hỏi phỏng vấn hay gặp

**Câu 1: Trong microservices, vì sao không dùng một transaction chung cho nhiều service?**
Mỗi service một database, giao tiếp qua mạng / broker → không có transaction trải qua nhiều hệ. 2PC (distributed transaction) thì RabbitMQ không hỗ trợ, chậm, giữ khóa lâu, bên điều phối chết là kẹt. Thay bằng transaction cục bộ + message + eventual consistency. → xem [mục 1](#1-dual-write)

**Câu 2: Dual write là gì? Vì sao nguy hiểm?**
Một thao tác ghi vào **hai hệ** (DB + broker) không có transaction chung.
- Lưu → gửi: sập sau commit → đơn `Confirmed` mà **event mất**.
- Gửi → lưu: lưu lỗi → event đã đi cho đơn không tồn tại.
TicketHub #64: RabbitMQ tắt → request treo 198 giây, đơn đã lưu, không có email. → xem [mục 1](#1-dual-write)

**Câu 3: Transactional Outbox là gì? Hoạt động thế nào?**
Thay vì gửi thẳng broker, ghi message vào bảng `outbox_message` **cùng transaction** với dữ liệu nghiệp vụ. Dịch vụ nền đọc bảng, gửi lên broker, rồi đánh dấu / xóa. → dữ liệu và event cùng còn hoặc cùng mất. TicketHub: RabbitMQ tắt vẫn trả 200 trong ~46 ms, RabbitMQ sống lại thì event mới được gửi. → xem [mục 2](#2-transactional-outbox)

**Câu 4: Outbox có đảm bảo gửi đúng một lần không?**
Không. Sập giữa "gửi" và "xóa dòng" → lần sau gửi lại → **trùng**. Outbox cho at-least-once, nên consumer vẫn phải **idempotent** (hoặc dùng Inbox). Outbox cũng không gửi ngay — có độ trễ. → xem [mục 2](#2-transactional-outbox)

**Câu 5: Inbox pattern là gì?**
Phía consumer ghi `MessageId` đã xử lý (bảng `inbox_state`) để bỏ bản trùng. Đi cặp với Outbox: Outbox chống mất ở bên gửi, Inbox / idempotent chống trùng ở bên nhận. → xem [mục 2](#2-transactional-outbox)

**Câu 6: Cấu hình outbox với MassTransit + EF Core thế nào? Bảng outbox đặt ở đâu?**
- `AddInboxStateEntity`, `AddOutboxMessageEntity`, `AddOutboxStateEntity` trong `OnModelCreating` + migration.
- `AddEntityFrameworkOutbox<BookingDbContext>(o => { o.UsePostgres(); o.UseBusOutbox(); })`.
- Bảng outbox phải **cùng database** với dữ liệu nghiệp vụ — khác database là quay lại dual write. → xem [mục 3](#3-masstransit-ef-outbox--cấu-hình)

**Câu 7: Dùng bus outbox mà event không bao giờ được gửi, không có lỗi gì. Bạn nghi gì?**
Thứ tự sai: `SaveChanges` trước rồi mới `Publish` → message vào change tracker sau lần lưu cuối, bị bỏ khi hết scope (TicketHub đã thử: 200, `outbox_message` 0 dòng, không email). Đúng: `Publish` trước, `SaveChanges` sau, cùng scope / cùng `DbContext`. Kiểm bằng cách query `booking.outbox_message`. → xem [mục 4](#4-thứ-tự-publish-và-savechanges)

**Câu 8: Saga là gì?**
Giao dịch nghiệp vụ qua nhiều service, chia thành chuỗi **transaction cục bộ** nối nhau bằng message. Bước sau hỏng thì chạy **bước bù trừ** cho các bước đã xong (ví dụ: thanh toán thất bại → trả hàng đã giữ). API thường trả `202 Accepted`, client hỏi lại kết quả sau. → xem [mục 5](#5-saga-và-bước-bù-trừ)

**Câu 9: Bước bù trừ khác rollback thế nào?**
Rollback xảy ra **trước** commit, không ai thấy gì. Bù trừ chạy **sau** khi bước trước đã commit, người khác **đã thấy** trạng thái trung gian → bù trừ là nghiệp vụ mới (hoàn tiền, trả hàng, email xin lỗi), có thể lỗi → phải idempotent và retry được. → xem [mục 5](#5-saga-và-bước-bù-trừ)

**Câu 10: Choreography và orchestration khác nhau thế nào?**
- Choreography: mỗi service nghe event của service khác và tự quyết; không ai giữ cả luồng; event phải mang đủ dữ liệu.
- Orchestration: một saga (state machine) giữ trạng thái, `Send` lệnh tới từng service và nhận event kết quả.
- Trong SagaLab cùng luồng đặt đơn chạy được cả hai kiểu. → xem [mục 6](#6-choreography) và [mục 7](#7-orchestration--state-machine)

**Câu 11: Khi nào chọn choreography, khi nào chọn orchestration?**
- Choreography: luồng ngắn, ít nhánh lỗi; nhưng khó thấy luồng, đổi bước phải sửa nhiều service.
- Orchestration: luồng dài, nhiều bù trừ / timeout; dễ theo dõi trạng thái đơn, đổi bước chỉ sửa một state machine; đổi lại có thành phần tập trung, phải lưu bền.
- Chọn một kiểu cho cả luồng, không chạy lẫn. → xem [mục 8](#8-so-sánh-hai-kiểu)

**Câu 12: State machine của MassTransit gồm những gì?**
`CorrelateById` để gắn event vào đúng saga; `Initially(When(...))` cho event tạo saga; `During(State, When(...))` xử lý theo trạng thái; `.Send` lệnh, `.Publish` event kết quả; `.TransitionTo`, `.Finalize()` + `SetCompletedWhenFinalized()` để xóa saga khi xong. → xem [mục 7](#7-orchestration--state-machine)

**Câu 13: Saga lưu trong bộ nhớ thì có vấn đề gì?**
Restart service điều phối là **mất saga**. SagaLab đã thử: Payment vẫn trừ tiền (lệnh còn trong queue), `PaymentCompleted` tới nhưng không còn saga → bị bỏ im lặng, đơn 404, hàng giữ mãi. Production: repository bền (EF, Redis, MongoDB) kèm outbox. → xem [mục 9](#9-lưu-trạng-thái-saga)

**Câu 14: Người dùng vừa thanh toán xong nhưng trang đơn vẫn `Pending`. Giải thích và xử lý thế nào?**
Đó là **eventual consistency**: event còn trong outbox / queue, chưa xử lý xong. Xử lý ở phía sản phẩm: API trả `202 Accepted`, UI hiển thị "đang xử lý" và hỏi lại (`GET /orders/{id}`) hoặc nhận thông báo realtime. Nếu kẹt lâu: kiểm outbox chưa gửi, queue `_error`, consumer có chạy không. → xem [mục 5](#5-saga-và-bước-bù-trừ) và [mục 11](#11-bẫy-hay-gặp)
