# Mục 27: Microservices — Nhất quán dữ liệu

> Roadmap: [roadmap.sh/aspnet-core](https://roadmap.sh/aspnet-core) → Microservices · Data consistency · Kế hoạch TECH: buổi #68–69
>
> Buổi 68 làm trên **TicketHub** (repo [TicketHub](https://github.com/Duon0402/TicketHub)): Transactional Outbox của MassTransit (`MassTransit.EntityFrameworkCore` 8.5.12) trên `BookingDbContext`. Buổi 69 làm trên **lab riêng** [SagaLab](SagaLab/) — Orders / Inventory / Payment (.NET 10, MassTransit 8.5.12, RabbitMQ 4.4.1 của compose TicketHub), cùng một luồng đặt đơn chạy được choreography và orchestration (state machine). Mọi kết quả "đã thử" chạy trên bản sao + stack / RabbitMQ riêng (`lab68`, `lab69-rmq`), 04/12/2026.
>
> Tra nhanh: [CHEATSHEET.md](CHEATSHEET.md)

---

## 1. Mục tiêu bài học (Why & What)

- **Vấn đề giải quyết**:
  - *(Buổi 68)* Hiểu **dual write**: ghi DB và gửi message là hai hệ thống, không có transaction chung → luôn có cách làm chúng lệch nhau.
  - *(Buổi 68)* Dùng **Transactional Outbox**: message thành **dữ liệu** trong cùng transaction với nghiệp vụ, gửi đi sau (at-least-once).
  - *(Buổi 68)* Cấu hình MassTransit EF Outbox (bus outbox) cho `BookingDbContext`, migration, và đúng **thứ tự** publish / `SaveChanges`.
  - *(Buổi 69)* Hiểu **saga**: một giao dịch nghiệp vụ trải qua nhiều service, mỗi bước là một transaction cục bộ, lỗi thì chạy **bước bù trừ** (compensating transaction) thay vì rollback.
  - *(Buổi 69)* Làm cùng một luồng theo **choreography** (mỗi service nghe event và tự quyết) và **orchestration** (một bộ điều phối ra lệnh) — so sánh hai kiểu.
  - *(Buổi 69)* Viết **state machine** của MassTransit: state, event, correlation, `Send` lệnh, `Finalize`; thấy vì sao trạng thái saga phải lưu bền.

- **Vị trí trong lộ trình**:
  - Dựa trên mục 26 (#64–65: RabbitMQ, MassTransit publish / consume, at-least-once, consumer idempotent; #64 để lộ lỗ "RabbitMQ tắt → event mất"), mục 23 (#55: database per service, không transaction chung), mục 7 / 14 (EF Core transaction, migration).
  - Sau mục này: log tập trung + correlation id (#70) và OpenTelemetry (#71) để lần theo một đơn đi qua outbox → RabbitMQ → nhiều service / bước saga.

---

## 2. Bản chất kỹ thuật & Cơ chế bên dưới (Under the Hood)

### A. Dual write — hai lần ghi, không transaction chung (buổi 68)

`PaymentSucceededHandler` làm hai việc: (1) lưu đơn `Confirmed` vào PostgreSQL, (2) gửi `OrderConfirmedEvent` lên RabbitMQ. Không có transaction nào bao cả hai hệ thống:

| Thứ tự | Hỏng ở giữa | Kết quả |
|---|---|---|
| Lưu đơn → gửi event (TicketHub trước #68) | RabbitMQ tắt / process sập sau khi lưu | Đơn `Confirmed`, **event mất** (đã thử ở #64: request treo, 499, không email) |
| Gửi event → lưu đơn | Lưu lỗi (trùng, mất kết nối DB) | Email "đã xác nhận" cho đơn **không tồn tại** |
| Bọc cả hai trong `TransactionScope` | — | Cần transaction phân tán (2PC) — RabbitMQ không hỗ trợ, và nếu có thì chậm, khóa lâu |

### B. Transactional Outbox (buổi 68)

```mermaid
sequenceDiagram
    participant H as PaymentSucceededHandler
    participant DB as PostgreSQL (booking)
    participant D as Bus outbox delivery (nền)
    participant R as RabbitMQ
    H->>H: order.Confirm(), Publish(OrderConfirmedEvent)
    Note over H: Publish chỉ THÊM message vào DbContext
    H->>DB: SaveChanges: UPDATE orders + INSERT outbox_message (MỘT transaction)
    D->>DB: đọc outbox_message chưa gửi
    D->>R: gửi
    R-->>D: đã nhận (publisher confirm)
    D->>DB: xóa message đã gửi
```

- Message trở thành **một dòng dữ liệu** → lưu cùng transaction với đơn: hoặc cả hai, hoặc không gì cả.
- Gửi lên RabbitMQ do **tiến trình nền** làm; RabbitMQ tắt thì dòng nằm đó, lát gửi lại. Request **không còn phụ thuộc** RabbitMQ.
- Giao **ít nhất một lần**: gửi xong mà chưa kịp xóa dòng (process sập) → gửi lại → consumer vẫn phải **idempotent** (#65 đã có `email_log`).
- Ngược chiều có **Inbox** (bảng `inbox_state`, dùng ở phía consumer): ghi nhận `MessageId` đã xử lý để bỏ qua bản trùng — Notification đã idempotent theo `orderId` nên buổi này không bật *(không chạy thử)*.

### C. MassTransit EF Outbox (buổi 68)

```csharp
// BookingDbContext.OnModelCreating — ba bảng của MassTransit nằm trong schema booking
modelBuilder.AddInboxStateEntity();
modelBuilder.AddOutboxMessageEntity();
modelBuilder.AddOutboxStateEntity();

// Program.cs (Transport = Bus)
builder.Services.AddMassTransit(x =>
{
    x.AddEntityFrameworkOutbox<BookingDbContext>(outbox =>
    {
        outbox.UsePostgres();   // câu lệnh khóa dòng của PostgreSQL (log: FOR UPDATE SKIP LOCKED) — nhiều instance không tranh cùng lô
        outbox.UseBusOutbox();  // IPublishEndpoint trong scope → ghi vào DbContext thay vì gửi thẳng
    });
    x.UsingRabbitMq(...);
});
```

| Bảng (đã thử, tên snake_case nhờ `UseSnakeCaseNamingConvention`) | Vai trò |
|---|---|
| `booking.outbox_message` | Message chờ gửi: `message_type`, `destination_address`, `body`, `sent_time`… |
| `booking.outbox_state` | Một "lô" outbox của một lần `SaveChanges`: `delivered`, `last_sequence_number`, `lock_id` |
| `booking.inbox_state` | Dùng cho Inbox (consumer) |

**Thứ tự bắt buộc:** `Publish` **trước**, `SaveChanges` **sau**, trong **cùng scope / cùng `DbContext`**. `Publish` chỉ thêm entity `OutboxMessage` vào change tracker — không ai `SaveChanges` thì message không bao giờ tới bảng.

### D. Đổi gì trong TicketHub (buổi 68)

| | Trước | Sau |
|---|---|---|
| `PaymentSucceededHandler` | `SaveChangesAsync` → `PublishAsync(OrderConfirmed)` | `PublishAsync(OrderConfirmed)` → `SaveChangesAsync` |
| `OrderConfirmedBusHandler` | `Publish` gửi thẳng RabbitMQ | Không đổi code — `IPublishEndpoint` giờ ghi vào outbox |
| RabbitMQ tắt lúc thanh toán | Treo tới khi client bỏ, event mất | 200 ngay, event chờ trong `outbox_message` |

Bus trong process (`IIntegrationEventPublisher`) gọi handler **trong cùng scope** → `OrderConfirmedBusHandler` dùng chung `BookingDbContext` với `PaymentSucceededHandler` → message và đơn chung một `SaveChanges`.

### E. Saga là gì (buổi 69)

Đặt đơn = **giữ hàng** (Inventory) + **trừ tiền** (Payment) + **xác nhận đơn** (Orders) — ba service, ba database. Không có transaction chung (#68: không 2PC) → chia thành chuỗi **transaction cục bộ**, mỗi bước xong thì phát event / nhận lệnh cho bước sau.

| | Transaction ACID (một DB) | Saga (nhiều service) |
|---|---|---|
| Lỗi giữa chừng | **Rollback** — như chưa từng xảy ra | **Bù trừ** — chạy bước ngược nghiệp vụ (trả hàng, hoàn tiền) |
| Trong lúc chạy | Người khác không thấy dữ liệu dở | Người khác **thấy** trạng thái trung gian (hàng đang giữ, đơn `Pending`) |
| Kết quả | Ngay | Đến sau (eventual consistency) — API trả `202 Accepted`, client hỏi lại |

**Bước bù trừ** không phải "undo" kỹ thuật mà là một **nghiệp vụ mới**: trả hàng về kho, hoàn tiền, gửi email xin lỗi. Nó cũng có thể lỗi → phải idempotent và được thử lại.

### F. Luồng của lab (buổi 69)

| Kịch bản | Diễn biến |
|---|---|
| Thành công | Giữ hàng → trừ tiền → đơn `Confirmed` |
| Thẻ kết thúc `0000` | Giữ hàng → trừ tiền **lỗi** → **trả hàng** (bù trừ) → đơn `Cancelled` (`card_declined`) |
| Hết hàng (VIP chỉ có 5) | Giữ hàng lỗi → đơn `Cancelled` (`out_of_stock`) — chưa trừ tiền nên không cần bù |

### G. Choreography — mỗi service tự nhảy theo nhạc (buổi 69)

```mermaid
sequenceDiagram
    participant O as Orders
    participant I as Inventory
    participant P as Payment
    O->>I: OrderSubmitted (event)
    I->>P: StockReserved (event, mang theo số tiền, số thẻ)
    P-->>O: PaymentFailed (event)
    P-->>I: PaymentFailed
    I->>I: trả hàng (bù trừ)
    I-->>O: StockReleased
    Note over O: tự suy ra Cancelled từ PaymentFailed
```

- Không ai điều phối: Inventory **nghe** `OrderSubmitted`, Payment **nghe** `StockReserved`, Inventory **nghe** `PaymentFailed` để trả hàng.
- Event phải **mang đủ dữ liệu** cho bên sau (`StockReserved` có `Amount`, `CardNumber`; `PaymentFailed` có `Sku`, `Quantity`) — *event-carried state*.
- Luồng nằm **rải rác** trong code của ba service; muốn biết "đơn đang ở bước nào" phải ghép event lại (lab: `OrderTimelineConsumer`).

### H. Orchestration — một nhạc trưởng (buổi 69)

```mermaid
stateDiagram-v2
    [*] --> Reserving: OrderSubmitted / Send ReserveStock
    Reserving --> Charging: StockReserved / Send ChargePayment
    Reserving --> [*]: StockReservationFailed / Publish OrderCancelled
    Charging --> [*]: PaymentCompleted / Publish OrderConfirmed
    Charging --> Releasing: PaymentFailed / Send ReleaseStock
    Releasing --> [*]: StockReleased / Publish OrderCancelled
```

- **State machine** trong Orders biết **toàn bộ** luồng: nhận event → quyết bước tiếp → **`Send` lệnh** (`ReserveStock`, `ChargePayment`, `ReleaseStock`) tới đúng queue (`queue:saga-lab-reserve-stock`…).
- Inventory / Payment chỉ **làm theo lệnh** rồi báo kết quả (event); không biết luồng tổng.
- Saga lưu **trạng thái mỗi đơn** (`OrderState`: `CurrentState`, `Sku`, `Amount`…, khóa `CorrelationId` = `OrderId`) → lệnh không cần mang dữ liệu thừa.

```csharp
Event(() => PaymentFailedEvent, x => x.CorrelateById(m => m.Message.OrderId));   // event → đúng saga

During(Charging,
    When(PaymentCompletedEvent)
        .Publish(context => new OrderConfirmed(context.Saga.CorrelationId))
        .Finalize(),
    When(PaymentFailedEvent)
        .Then(context => context.Saga.FailureReason = context.Message.Reason)
        .Send(BusSetup.ReleaseStockQueue, context => new ReleaseStock(context.Saga.CorrelationId, context.Saga.Sku, context.Saga.Quantity))
        .TransitionTo(Releasing));

SetCompletedWhenFinalized();   // Final → xóa saga khỏi kho
```

### I. So sánh (buổi 69)

| | Choreography | Orchestration |
|---|---|---|
| Ai biết cả luồng | **Không ai** — rải trong các service | **Saga** (một chỗ) |
| Giao tiếp | Event (`Publish`) | Lệnh (`Send`) + event kết quả |
| Phụ thuộc | Mỗi service biết event của service **trước** nó | Saga biết mọi service; service không biết nhau |
| Thêm bước / đổi thứ tự | Sửa nhiều service | Sửa **một** state machine |
| Theo dõi đơn đang ở đâu | Ghép event (timeline) | Đọc trạng thái saga |
| Điểm yếu | Khó thấy luồng, dễ vòng lặp event, khó test cả luồng | Saga thành điểm tập trung, phải lưu bền, thêm một thành phần |
| Hợp với | Luồng ngắn, 2–3 bước, ít nhánh lỗi | Luồng dài, nhiều nhánh, cần timeout / bù trừ phức tạp |

TicketHub hiện tại: `PaymentFailed` → Booking nhả vé (`PaymentFailedHandler`) = **choreography trong process**.

### J. Trạng thái saga phải lưu bền (buổi 69)

Lab dùng `InMemoryRepository()`. Đã thử: Payment tắt, đặt đơn (saga ở `Charging`, lệnh `ChargePayment` nằm chờ trong queue) → khởi động lại Orders → bật Payment: Payment **vẫn trừ tiền** (lệnh còn trong queue), `PaymentCompleted` tới Orders nhưng **không còn saga** → event bị bỏ, không `_error`, không log lỗi; đơn **404**, tiền đã trừ, hàng giữ mãi. Thật: `.EntityFrameworkRepository(...)` (kèm outbox #68), Redis, MongoDB.

---

## 3. Code & Kịch Bản Thực Hành (Code & Verify)

### A. Đã tạo sẵn (buổi 68)

- `TicketHub.Booking.Infrastructure`: package `MassTransit.EntityFrameworkCore` 8.5.12.
- `TODO (bước N)`: `BookingDbContext.cs` (2), `Program.cs` của TicketHub — nhánh `Transport == "Bus"` (3), `PaymentResultHandlers.cs` (4).

### B. Các bước (buổi 68)

**Bước 1 — Nhìn lại lỗ hổng.** Đọc mục 2.A.

> **Đoán 1:** Sao không bọc "lưu đơn" và "publish" trong một transaction cho xong? Nếu đổi thứ tự thành publish trước rồi lưu thì hết lỗi chưa?

<details>
<summary>Đáp án</summary>

- PostgreSQL và RabbitMQ là **hai hệ thống**; transaction của EF chỉ bao PostgreSQL. Bao cả hai cần transaction phân tán (2PC) — RabbitMQ không tham gia, và 2PC khóa lâu, chậm, dễ kẹt.
- Publish trước rồi lưu: lưu lỗi thì event **đã đi** → Notification gửi email cho đơn không tồn tại. Chỉ đổi chỗ hỏng, không hết hỏng.
</details>

- **Bạn đoán:** không bọc được vì nằm ở hai service khác nhau; đổi thứ tự cũng không hết.
- **Nhận xét:** đúng kết luận cả hai ý, lý do ý 1 nói chưa trúng và ý 2 thiếu "hỏng thế nào". Không phải vì hai **service** (lưu đơn và publish đều chạy trong TicketHub) mà vì hai **hệ thống lưu trữ**: PostgreSQL và RabbitMQ — transaction của EF chỉ bao PostgreSQL; bao cả hai cần transaction phân tán (2PC) mà RabbitMQ không hỗ trợ. Đổi thứ tự: lưu lỗi sau khi event đã đi → email cho đơn không tồn tại — chỉ dời chỗ hỏng.

**Bước 2 — Bảng outbox (tự viết).** `BookingDbContext.OnModelCreating`, `TODO (bước 2)`: thêm `modelBuilder.AddInboxStateEntity(); modelBuilder.AddOutboxMessageEntity(); modelBuilder.AddOutboxStateEntity();` (`using MassTransit;`). Tạo migration (ở thư mục TicketHub):

```powershell
dotnet ef migrations add AddMassTransitOutbox -p src/Modules/Booking/TicketHub.Booking.Infrastructure -s src/TicketHub.Api -c BookingDbContext -o Persistence/Migrations
```

> **Đoán 2:** Migration tạo mấy bảng, ở schema nào, tên dạng gì?

<details>
<summary>Đã thử</summary>

Ba bảng `booking.inbox_state`, `booking.outbox_state`, `booking.outbox_message` (snake_case vì `BookingDbContext` dùng `UseSnakeCaseNamingConvention`; schema `booking` vì `HasDefaultSchema`). Tên khóa ngoại dài bị cắt theo giới hạn 63 ký tự của PostgreSQL (`fk_outbox_message_inbox_state_inbox_message_id_inbox_consumer_`). Compose chạy migration qua bundle (`migrate`) → `docker compose up -d --build` là có bảng.
</details>

- **Bạn đoán:** 3 bảng, tên dạng `inbox_state`.
- **Nhận xét:** đúng số bảng và kiểu tên (snake_case). Thiếu schema: **`booking`** (vì `HasDefaultSchema("booking")`) — bảng outbox nằm **cùng database, cùng schema** với `orders` thì mới chung transaction được. Ba bảng: `inbox_state`, `outbox_state`, `outbox_message`.
- **Code:** `using MassTransit;` + `AddInboxStateEntity`, `AddOutboxMessageEntity`, `AddOutboxStateEntity` sau `ApplyConfigurationsFromAssembly`; migration `20261204042133_AddMassTransitOutbox` tạo `booking.inbox_state`, `booking.outbox_state`, `booking.outbox_message`, snapshot cập nhật — đúng.

**Bước 3 — Bật bus outbox (tự viết), giữ nguyên thứ tự cũ.** `Program.cs`, trong `AddMassTransit` của nhánh `Bus`, `TODO (bước 3)`: `x.AddEntityFrameworkOutbox<BookingDbContext>(o => { o.UsePostgres(); o.UseBusOutbox(); });` (`using TicketHub.Booking.Infrastructure.Persistence;`). **Chưa** sửa `PaymentResultHandlers.cs`. `docker compose up -d --build` → thanh toán một đơn qua 5280.

> **Đoán 3:** Email có tới không? `booking.outbox_message` có dòng nào không? Log có lỗi gì không?

<details>
<summary>Đã thử (stack lab68)</summary>

- Thanh toán **200**, log `Handling OrderConfirmed with OrderConfirmedBusHandler` — nhưng **không email**, `outbox_message` **0 dòng**, exchange `TicketHub.Contracts:OrderConfirmedEvent` **không nhận message nào**, **không có lỗi**.
- Vì: handler cũ `SaveChangesAsync` **rồi mới** `PublishAsync` → `Publish` thêm `OutboxMessage` vào `BookingDbContext` sau khi đã lưu, không còn `SaveChanges` nào nữa → bị bỏ khi hết scope. **Mất im lặng** — tệ hơn #64 (ít ra #64 còn treo, còn log `BrokerUnreachableException`).
- Log thấy dịch vụ nền vẫn quét: `SELECT *, xmin FROM "booking"."outbox_state" ORDER BY "created" LIMIT 1 FOR UPDATE SKIP LOCKED`.
</details>

- **Bạn đoán:** thanh toán 200 nhưng không email, outbox không có dòng.
- **Nhận xét:** đúng hai ý. Thiếu ý 3 — **không có lỗi nào** trong log; đó mới là chỗ nguy hiểm: event mất im lặng, không có gì để cảnh báo (khác #64: còn treo và log `BrokerUnreachableException`). Vì sao mất: xem mục 2.C — `Publish` chỉ thêm vào change tracker sau khi đã `SaveChanges`.
- **Code:** `x.AddEntityFrameworkOutbox<BookingDbContext>(o => { o.UsePostgres(); o.UseBusOutbox(); })` + `using` — đúng; `migrate` exit 0.
- **Bạn chạy:** lần đầu `pay` 500 — FakeGateway (5118) tắt (`Connection refused` sau retry của Polly), đơn vẫn `Pending`; bật FakeGateway, thanh toán lại cùng đơn `01a23f56-…` → **200**, `Confirmed`, log `Handling OrderConfirmed with OrderConfirmedBusHandler`; `outbox_message` **0**, exchange `TicketHub.Contracts:OrderConfirmedEvent` không có thống kê publish, Mailpit không có email — khớp bản thử.

**Bước 4 — Đổi thứ tự (tự viết).** `PaymentResultHandlers.cs`, `PaymentSucceededHandler`, `TODO (bước 4)`: chuyển `await store.SaveChangesAsync(cancellationToken);` xuống **sau** `await integrationEvents.PublishAsync(...)`; sửa comment. `docker compose up -d --build api` → thanh toán một đơn.

> **Đoán 4:** Email có tới không? Sau khi gửi xong, `outbox_message` còn dòng không? Trong log SQL của lần thanh toán, `UPDATE booking.orders` và `INSERT INTO booking.outbox_message` nằm ở đâu so với nhau?

<details>
<summary>Đã thử (stack lab68)</summary>

- Email tới; `outbox_message` **0 dòng** (gửi xong thì xóa).
- Một lệnh `Executed DbCommand` duy nhất chứa: `UPDATE booking.orders SET status …`, `INSERT INTO booking.outbox_state …`, `UPDATE booking.ticket_inventory …`, `INSERT INTO booking.outbox_message …` → **cùng một `SaveChanges` = cùng transaction**.
- Test 68/68 vẫn xanh (test dùng `Transport = Http`, không đi qua outbox).
</details>

- **Bạn đoán:** có email; `outbox_message` còn 1 dòng; hai câu lệnh ở hai bảng khác nhau.
- **Nhận xét:** đúng ý 1. Ý 2 sai: gửi xong thì dịch vụ nền **xóa** dòng → 0 (dòng chỉ còn khi chưa gửi được — bước 5). Ý 3 trả lời "ở đâu" theo bảng — câu hỏi muốn hỏi **thời điểm / transaction**: hai bảng khác nhau nhưng nằm trong **cùng một lệnh `DbCommand`** của **cùng một `SaveChanges`** → cùng transaction, đó là toàn bộ ý nghĩa của outbox.
- **Code:** `PublishAsync(OrderConfirmed)` rồi mới `SaveChangesAsync` — đúng. Comment cũ "Phát SAU khi lưu …" vẫn còn → nói ngược với code, cần sửa.
- **Bạn chạy:** đơn `01a23f98-…` → `pay` 200 (391 ms), `Confirmed`, Mailpit có email, `outbox_message` **0**; log: `UPDATE booking.orders`, `INSERT INTO booking.outbox_state`, `INSERT INTO booking.outbox_message` trong cùng lệnh — khớp bản thử.

**Bước 5 — RabbitMQ tắt (kết quả của buổi).**

```powershell
docker compose stop rabbitmq
# thanh toán một đơn (TicketHub.Api.http) — ghi lại thời gian response
docker compose exec db psql -U postgres -d tickethub -c "select message_type, destination_address, sent_time from booking.outbox_message"
docker compose exec db psql -U postgres -d tickethub -c "select outbox_id, created, delivered from booking.outbox_state"
docker compose start rabbitmq
# đợi rồi chạy lại hai câu select, xem Mailpit
```

> **Đoán 5:** Thanh toán mất bao lâu, trả gì? Bảng outbox có gì? Bật RabbitMQ lại thì email tới sau bao lâu?

<details>
<summary>Đã thử (stack lab68)</summary>

- Thanh toán **200 trong 53 ms** (so với #64: treo 198 giây rồi 499); đơn `Confirmed`.
- `outbox_message`: 1 dòng `urn:message:TicketHub.Contracts:OrderConfirmedEvent` → `rabbitmq://rabbitmq/TicketHub.Contracts:OrderConfirmedEvent`; `outbox_state`: 1 dòng, `delivered` **trống**.
- `docker start rabbitmq` → ~**12 giây** sau `outbox_message` về 0, Notification `Email for order … sent`, Mailpit có email. **Event không mất.**
</details>

- **Bạn đoán:** thanh toán hết thời gian (timeout); outbox có 1 dòng là mail chưa gửi; bật RabbitMQ một lúc sau thì gửi.
- **Nhận xét:** đúng ý 2, 3. Ý 1 sai — đó là hành vi **trước** outbox (#64: treo rồi 499). Với outbox, request **không chạm RabbitMQ**: `Publish` chỉ ghi vào DbContext, `SaveChanges` vào PostgreSQL → **200 trong vài chục ms**. Việc nói chuyện với RabbitMQ đã chuyển hết sang dịch vụ nền. Chính xác hơn ý 2: dòng là **message `OrderConfirmedEvent`** chưa gửi lên RabbitMQ (chưa phải "mail") — email do Notification gửi sau khi nhận được message.
- **Bạn chạy:** RabbitMQ tắt (log `api` lặp `BrokerUnreachableException` — của **dịch vụ nền**, không phải request) → đơn `01a23f9b-…` `pay` **200 trong 45,8 ms**, `Confirmed` (05:51:06); bật RabbitMQ → Notification `consumed`, email lúc 05:52:20; giờ `outbox_message` 0, `outbox_state` 0 — **event không mất**, khớp bản thử.

**Kết quả buổi:** thanh toán lưu đơn và `OrderConfirmedEvent` trong **một transaction**; RabbitMQ tắt không làm request treo, event chờ trong `booking.outbox_message` và được gửi khi RabbitMQ sống lại.

### C. Đã tạo sẵn (buổi 69)

- [SagaLab](SagaLab/) — 4 project trong solution chung `learning-notes.slnx` (thư mục `src/27_DataConsistency`): `SagaLab.Contracts` (message, `SagaMode`, `BusSetup` — RabbitMQ + tiền tố `saga-lab`), `SagaLab.Orders` (API, `OrderStore`, `OrderTimelineConsumer`, khung `OrderStateMachine`), `SagaLab.Inventory` (kho trong bộ nhớ, VIP = 5), `SagaLab.Payment` (thẻ `…0000` bị từ chối); `SagaLab.http`.
- `TODO (bước N)`: `SagaLab.Inventory/Program.cs` — `PaymentFailedConsumer` (2); `SagaLab.Orders/OrderStateMachine.cs` — thân state machine (4).
- Chạy: compose TicketHub phải có `rabbitmq` (`docker compose up -d rabbitmq`). Mỗi service một terminal (thư mục `src/27_DataConsistency/SagaLab`):

```powershell
dotnet run --project SagaLab.Orders
dotnet run --project SagaLab.Inventory
dotnet run --project SagaLab.Payment
```

(hoặc VS, mở `learning-notes.slnx`: Solution → *Configure Startup Projects* → *Multiple startup projects* → chọn ba project SagaLab.Orders / Inventory / Payment). Đổi kiểu: sửa `Saga:Mode` trong `appsettings.json` của **cả ba**, chạy lại cả ba.

### D. Các bước (buổi 69)

**Bước 1 — Đọc mục 2.E–C.**

> **Đoán 1:** Trong TicketHub, `PaymentFailed` → Booking nhả vé là kiểu choreography hay orchestration? "Bù trừ" khác "rollback" ở đâu — nhả vé có trả lại được **mọi thứ** như chưa từng giữ không?

<details>
<summary>Đáp án</summary>

- **Choreography** (trong process): Payment phát `PaymentFailed`, Booking tự nghe và nhả vé; không ai điều phối.
- Rollback = DB tự xóa mọi thay đổi chưa commit, không ai thấy. Bù trừ = **nghiệp vụ mới** sau khi bước trước đã commit: trong lúc giữ, người khác **đã thấy** vé bị giữ (có thể đã bị từ chối mua); email đã gửi thì không "gửi ngược" được — chỉ gửi thư xin lỗi.
</details>

- **Bạn đoán:** choreography; bù trừ là báo lại và trả lại — đang giữ 6 vé thì cộng lại 6 vé, tiền đã trừ thì hoàn lại.
- **Nhận xét:** đúng ý 1 và đúng **cách** bù trừ (cộng lại vé, hoàn tiền). Thiếu chỗ khác rollback: bù trừ chạy **sau** khi bước trước đã **commit** — trong khoảng đó người khác đã **thấy** 6 vé bị giữ (có người bị báo hết vé, bỏ đi); hoàn tiền là một giao dịch mới (có phí, mất vài ngày, sao kê vẫn có hai dòng); email đã gửi không rút lại được. Rollback thì như chưa từng xảy ra, không ai thấy. Nên câu trả lời cho "trả lại được mọi thứ không" là **không**.

**Bước 2 — Choreography: bước bù trừ (tự viết).** `SagaLab.Inventory/Program.cs`, `PaymentFailedConsumer`, `TODO (bước 2)`: `store.Release(orderId)` → log → `await context.Publish(new StockReleased(orderId))`. Chạy ba service (`Saga:Mode = Choreography`) → gửi ba request trong `SagaLab.http` → xem từng đơn (`GET /orders/{id}`) và `GET /stock`.

> **Đoán 2:** Đơn thẻ `0000`: timeline gồm những bước nào, status / reason? Sau ba đơn, kho VIP còn bao nhiêu?

<details>
<summary>Đã thử</summary>

```text
thành công : Confirmed — OrderSubmitted → StockReserved → PaymentCompleted
thẻ 0000   : Cancelled, card_declined — OrderSubmitted → StockReserved → PaymentFailed → StockReleased
hết hàng   : Cancelled, out_of_stock (VIP: còn 3, cần 9) — OrderSubmitted → StockReservationFailed
kho        : VIP 3 (5 − 2 của đơn thành công; đơn 0000 giữ 2 rồi trả 2), STANDARD 100; 1 lần trừ tiền
```

Mỗi bước cách nhau ~10–300 ms — đơn ở `Pending` trong lúc đó (POST trả **202** ngay).
</details>

- **Code:** `store.Release(orderId)` → log → `Publish(new StockReleased(orderId))` — đúng, build 0 lỗi. Còn sót dòng `TODO (bước 2)`; log dùng `context.Message.OrderId` trong khi đã có biến `orderId` — dùng một cách cho nhất quán.
- **Claude chạy giúp (3 service của bạn, Choreography):** POST trả `202 {status: Pending}`; đơn thường `Confirmed` (`OrderSubmitted → StockReserved → PaymentCompleted`, ~440 ms); thẻ `0000` `Cancelled card_declined` (`… → PaymentFailed → StockReleased`, ~50 ms); hết hàng `Cancelled out_of_stock (VIP: còn 3, cần 9)`; kho VIP **3**, 1 lần trừ tiền (đơn thường) — khớp bản thử.

**Bước 3 — Xem ai biết luồng.** Giao diện RabbitMQ http://localhost:15672 → **Queues**, lọc `saga-lab`.

> **Đoán 3:** Có những queue nào, của service nào? Muốn thêm bước "gửi email khi đơn Confirmed", phải sửa service nào?

<details>
<summary>Đã thử</summary>

`saga-lab-order-submitted` (Inventory), `saga-lab-stock-reserved` (Payment), `saga-lab-payment-failed` (Inventory — bù trừ), `saga-lab-order-timeline` (Orders). Mỗi queue = một service **nghe một event của service khác** — luồng nằm trong việc ai subscribe gì. Thêm email: service mới (hoặc Orders) nghe `PaymentCompleted` — nhưng "đơn Confirmed" ở choreography là **suy ra**, không có event riêng; muốn rõ thì Orders phải phát thêm `OrderConfirmed` → sửa Orders.
</details>

- **Bạn đoán:** submit, timeline, payment failed, stock reserved.
- **Nhận xét:** đúng đủ 4 queue. Thiếu ý "của service nào" (order-submitted, payment-failed → **Inventory**; stock-reserved → **Payment**; order-timeline → **Orders**) — và đó mới là điều cần thấy: tên queue = event **của service khác** mà service này nghe → luồng nằm rải trong các subscription, không ở đâu có toàn bộ. Bỏ sót ý 2 (thêm bước email → sửa Orders để phát `OrderConfirmed` + service nghe nó).

**Bước 4 — Orchestration: state machine (tự viết).** `SagaLab.Orders/OrderStateMachine.cs`, `TODO (bước 4)`: `Initially(...)`, `During(Reserving, ...)`, `During(Charging, ...)`, `During(Releasing, ...)` theo sơ đồ mục 2.H (mẫu `During(Charging)` ở 2.H). Đổi `Saga:Mode` của **cả ba** sang `Orchestration` → chạy lại → ba request.

> **Đoán 4:** Timeline của đơn thẻ `0000` khác choreography chỗ nào? Queue giờ có những gì — các queue của bước 3 còn không, có message không?

<details>
<summary>Đã thử</summary>

```text
thành công : … PaymentCompleted → OrderConfirmed (saga)
thẻ 0000   : … PaymentFailed → StockReleased → OrderCancelled (saga), card_declined
hết hàng   : … StockReservationFailed → OrderCancelled (saga)
```

- Trạng thái cuối do **saga** quyết (`OrderConfirmed` / `OrderCancelled`), không phải Orders suy ra.
- Queue mới: `saga-lab-order-state` (saga), `saga-lab-reserve-stock`, `saga-lab-charge-payment`, `saga-lab-release-stock` (lệnh).
- Queue của choreography (`saga-lab-order-submitted`, `-stock-reserved`, `-payment-failed`) **vẫn còn**, 0 consumer, và **tích message** (binding cũ vẫn bind vào exchange của event) — đã thấy `order-submitted` 4, `stock-reserved` 3. Đổi kiểu thì xóa queue cũ (giao diện → Delete).
</details>

- **Bạn đoán:** "sửa bước submit" — luồng khác ngay từ bước đặt đơn.
- **Nhận xét:** đúng hướng: ở orchestration `OrderSubmitted` do **saga** nhận và saga **ra lệnh** `ReserveStock`, không phải Inventory tự nghe. Chưa trả lời hai ý cụ thể: timeline có thêm `OrderCancelled (saga)` (trạng thái cuối do saga quyết), và queue mới (`order-state`, `reserve-stock`, `charge-payment`, `release-stock`) + queue choreography cũ còn và tích message.
- **Code (Claude viết theo yêu cầu):** khối `Initially` (Claude hiểu nhầm "sửa bước submit" là yêu cầu sửa code), rồi ba khối `During(Reserving / Charging / Releasing)` theo sơ đồ; build 0 lỗi, không còn `TODO`.
- **Claude chạy (code trong learning-notes, RabbitMQ riêng, Orchestration):** thường `Confirmed` (`… → PaymentCompleted → OrderConfirmed (saga)`); thẻ `0000` `Cancelled card_declined` (`… → PaymentFailed → StockReleased → OrderCancelled (saga)`); hết hàng `Cancelled out_of_stock` (`… → StockReservationFailed → OrderCancelled (saga)`); kho VIP 3; queue: `saga-lab-order-state`, `-reserve-stock`, `-charge-payment`, `-release-stock`, `-order-timeline` (broker mới nên không có queue choreography cũ) — khớp bản thử.

**Bước 5 — Saga trong bộ nhớ + Orders khởi động lại.** (Orchestration) Tắt **Payment** → đặt một đơn thẻ thường → xem đơn (dừng ở đâu?) → tắt và chạy lại **Orders** → bật **Payment** → xem lại đơn, `GET /charges`, `GET /stock`.

> **Đoán 5:** Đơn dừng ở trạng thái nào khi Payment tắt? Sau khi Orders khởi động lại rồi bật Payment: tiền có bị trừ không, đơn ra sao, có lỗi gì không?

<details>
<summary>Đã thử</summary>

- Payment tắt: đơn `Pending`, timeline `OrderSubmitted → StockReserved` (saga ở `Charging`, lệnh `ChargePayment` chờ trong `saga-lab-charge-payment`).
- Orders khởi động lại → `GET /orders/{id}` **404** (cả `OrderStore` lẫn saga đều trong bộ nhớ).
- Bật Payment → log `charged 500000 (command)` — **tiền đã trừ**; `PaymentCompleted` tới saga nhưng không có instance → **bỏ qua im lặng** (không `_error`, không `_skipped`, không log lỗi). Hàng giữ mãi, khách mất tiền, không ai biết.
- → Saga phải lưu bền, và nên lưu bằng EF **cùng outbox** (#68) để trạng thái + lệnh gửi đi chung transaction.
</details>

- **Claude chạy (code trong learning-notes):** Payment tắt → đơn `Pending` (`OrderSubmitted → StockReserved`); khởi động lại Orders, bật Payment → `charged 500000 (command)`, `GET /orders/{id}` **404**, kho VIP `reserved: 2` (một suất bị giữ mãi), không `_error` / `_skipped` — khớp bản thử.

**Kết quả buổi:** cùng một luồng đặt đơn qua 3 service, chạy được cả choreography lẫn orchestration, có bước bù trừ (trả hàng khi thanh toán lỗi); bảng so sánh mục 2.I.

---

## 4. Bẫy thường gặp & Best Practices (Gotchas)

### A. `SaveChanges` trước `Publish` (buổi 68)
Message vào change tracker sau khi đã lưu → không bao giờ tới bảng, **không lỗi, không log** (bước 3). Publish trước, lưu sau, cùng scope.

### B. Publish trong scope / `DbContext` khác (buổi 68)
Outbox gắn với **một** `DbContext` (`BookingDbContext`). Code ở module khác (Events, Payment) publish qua `IPublishEndpoint` trong scope mà không `SaveChanges` `BookingDbContext` → message mất; muốn module khác dùng outbox thì cấu hình outbox cho `DbContext` của nó *(suy luận, không chạy thử)*.

### C. Tưởng outbox = exactly-once (buổi 68)
Dịch vụ nền gửi xong, sập trước khi xóa dòng → gửi lại. Consumer vẫn phải idempotent (#65).

### D. Đổi thứ tự làm luồng khác lệch theo chiều ngược (buổi 68)
Bus trong process giờ chạy handler **trước** `SaveChanges`. Với `Transport = Http / Grpc`, `OrderConfirmedHandler` `Enqueue` job Hangfire (kết nối riêng, **không** chung transaction) → nếu `SaveChanges` sau đó lỗi, job vẫn có → email cho đơn chưa lưu *(suy luận)*. Outbox chỉ bảo vệ đường đi qua `IPublishEndpoint`.

### E. Tên ràng buộc bị cắt (buổi 68)
PostgreSQL giới hạn tên 63 ký tự; snake_case + tên MassTransit dài → tên FK / index bị cắt cụt — vô hại nhưng đừng giật mình khi đọc migration.

### F. Coi bù trừ là rollback (buổi 69)
Bước trước đã commit, người khác đã thấy; bù trừ là nghiệp vụ mới, có thể lỗi → idempotent (`StockStore.Release` trả hàng một lần), có retry.

### G. Saga lưu trong bộ nhớ (buổi 69)
Restart là mất saga đang chạy; event sau đó bị bỏ im lặng (bước 5). Dùng repository bền (EF + outbox).

### H. Chạy lẫn hai kiểu (buổi 69)
Một service chạy choreography, service khác orchestration → bước bị bỏ hoặc chạy hai lần. Lab: `Saga:Mode` phải giống nhau ở cả ba.

### I. Queue cũ sau khi đổi kiểu / đổi tên consumer (buổi 69)
Queue durable vẫn bind vào exchange, không consumer → message tích lại mãi (bước 4). Xóa queue không dùng.

### J. Gửi lệnh sai tên queue (buổi 69)
`Send(new Uri("queue:…"))` phải đúng tên endpoint (kể cả tiền tố `saga-lab-`); sai thì RabbitMQ tạo queue mới, không ai đọc *(suy luận, không chạy thử)*.

### K. Event thiếu dữ liệu ở choreography (buổi 69)
Bên sau không có dữ liệu cần (Payment cần số tiền, Inventory cần Sku khi bù trừ) → phải hỏi ngược lại service khác (đồng bộ, dính nhau). Cho event mang đủ dữ liệu.

---

## 5. Câu hỏi tự vấn kiểm tra (Self-Check Q&A)

**Câu hỏi 1:** Dual write là gì? Kể hai cách sắp xếp "lưu DB / gửi message" và mỗi cách hỏng thế nào. Vì sao không dùng transaction phân tán?

- **Bạn trả lời:** dual write là hai lần ghi không có transaction chung: (1) lưu đơn `Confirmed` vào PostgreSQL, (2) gửi `OrderConfirmed` lên RabbitMQ. Lưu đơn → gửi event: RabbitMQ tắt / process sập sau khi lưu. Gửi event → lưu đơn: lưu lỗi. Không dùng transaction phân tán vì RabbitMQ không hỗ trợ.
- **Nhận xét:** định nghĩa và hai thứ tự đúng; mới nêu **chỗ hỏng**, chưa nêu **hậu quả**; lý do 2PC đúng một nửa.
- **Đáp án đầy đủ:**
  - Lưu → gửi, hỏng ở giữa: đơn `Confirmed`, tiền đã trừ, **event mất** → khách không có email, không ai biết (#64: request treo rồi 499, không log chỉ ra đơn nào thiếu).
  - Gửi → lưu, lưu lỗi: event **đã đi** → Notification gửi email "đã xác nhận" cho đơn **không tồn tại / chưa xác nhận**.
  - Không dùng 2PC: RabbitMQ không tham gia transaction phân tán; và dù có (XA trên DB khác) thì 2PC chậm, giữ khóa suốt hai pha, bên điều phối chết là các bên kẹt — đánh đổi tính sẵn sàng lấy nhất quán tức thời.

**Câu hỏi 2:** Transactional Outbox giải quyết thế nào? Còn bảo đảm gì và không bảo đảm gì (trùng, độ trễ)?

- **Bạn trả lời:** message thành một dòng dữ liệu lưu cùng transaction với đơn — cả hai hoặc không gì; gửi lên RabbitMQ do tiến trình nền làm; giao ít nhất một lần (gửi xong chưa kịp xóa thì gửi lại).
- **Nhận xét:** đúng và đủ phần cơ chế + trùng. Thiếu độ trễ và lợi ích "request không còn phụ thuộc RabbitMQ".
- **Đáp án đầy đủ:**
  - **Bảo đảm:** đơn và event cùng còn / cùng mất; event không mất khi RabbitMQ tắt hay process sập sau commit; request thanh toán **không chạm RabbitMQ** → 200 trong 45,8 ms thay vì treo.
  - **Không bảo đảm:** gửi **đúng một lần** — trùng khi sập giữa "gửi" và "xóa dòng" → consumer idempotent (#65); gửi **ngay** — có độ trễ (dịch vụ nền quét bảng; RabbitMQ sống lại ~12 giây sau mới gửi) → eventual consistency; thứ tự giữa các outbox khác nhau.
  - Chi phí: thêm bảng, thêm ghi DB mỗi lần publish, thêm tiến trình nền phải theo dõi (bảng phình nếu gửi mãi không được).

**Câu hỏi 3:** Với MassTransit bus outbox, vì sao phải `Publish` trước `SaveChanges`? Ở bước 3 (thứ tự cũ), chuyện gì xảy ra và vì sao không có lỗi?

- **Bạn trả lời:** `Publish` chỉ thêm entity vào outbox qua change tracker; không có `SaveChanges` thì message không tới bảng.
- **Nhận xét:** đúng ý chính; thiếu mô tả bước 3 và lý do "không có lỗi".
- **Đáp án đầy đủ:**
  - Bus outbox: `IPublishEndpoint` trong scope **không gửi** mà thêm `OutboxMessage` vào change tracker của `BookingDbContext`; chỉ lần `SaveChanges` **sau đó** mới ghi nó xuống cùng transaction với đơn.
  - Bước 3 (lưu → publish): `SaveChanges` đã chạy xong; `Publish` thêm message vào change tracker; hết request, scope dispose, entity chưa lưu bị bỏ → thanh toán 200, `outbox_message` 0, không email.
  - **Không lỗi** vì không có gì "thất bại": thêm entity vào change tracker là hợp lệ; EF không cảnh báo thay đổi chưa lưu khi dispose; dịch vụ nền chỉ thấy bảng rỗng. Mất **im lặng** — nguy hiểm hơn #64 (còn treo, còn log `BrokerUnreachableException`).

**Câu hỏi 4:** Saga là gì, vì sao cần? Bước bù trừ khác rollback thế nào? Cho ví dụ bù trừ trong luồng đặt vé.

- **Đáp án (Claude điền theo yêu cầu, bạn chưa trả lời):**
  - **Saga**: giao dịch nghiệp vụ trải qua nhiều service, chia thành chuỗi **transaction cục bộ** (mỗi service commit DB của mình), nối nhau bằng message; bước sau hỏng thì chạy các **bước bù trừ** cho những bước trước đã xong. Cần vì không có transaction chung giữa các database / broker (#68: không 2PC).
  - **Bù trừ ≠ rollback**: rollback xảy ra trước commit, không ai thấy, như chưa từng có. Bù trừ là **nghiệp vụ mới** sau khi bước trước đã commit — người khác đã thấy trạng thái trung gian (vé đang giữ, đơn `Pending`), có thứ không rút lại được (email đã gửi), bù trừ có thể lỗi nên phải idempotent + retry.
  - **Ví dụ đặt vé**: giữ 2 vé → trừ tiền lỗi → **nhả 2 vé** (lab: `ReleaseStock` / `PaymentFailedConsumer`); trừ tiền xong → xuất vé lỗi → **hoàn tiền**; sự kiện bị hủy sau khi bán → hoàn tiền + email xin lỗi.

**Câu hỏi 5:** Choreography và orchestration khác nhau ở đâu (ai biết luồng, event / lệnh, thêm bước, theo dõi)? Khi nào chọn kiểu nào?

- **Đáp án (Claude điền theo yêu cầu):**
  - **Choreography**: không ai điều phối; mỗi service **nghe event** của service khác và tự quyết bước sau; luồng nằm rải trong các subscription (bước 3); event phải mang đủ dữ liệu; thêm bước → sửa nhiều service; theo dõi đơn → ghép event.
  - **Orchestration**: một **saga** (state machine) biết cả luồng, giữ trạng thái từng đơn, **gửi lệnh** (`Send`) cho từng service và nhận event kết quả; service không biết nhau; thêm / đổi bước → sửa một chỗ; theo dõi → đọc trạng thái saga. Đổi lại: saga là thành phần tập trung phải lưu bền, thêm độ phức tạp.
  - **Chọn**: choreography cho luồng ngắn (2–3 bước), ít nhánh lỗi, các team độc lập; orchestration cho luồng dài, nhiều nhánh / bù trừ / timeout, cần nhìn rõ đơn đang ở đâu.

**Câu hỏi 6:** State machine của MassTransit tìm đúng saga cho một event bằng gì? Vì sao trạng thái saga phải lưu bền, và lưu cùng outbox thì được gì?

- **Đáp án (Claude điền theo yêu cầu):**
  - Tìm saga bằng **correlation**: `Event(() => X, e => e.CorrelateById(m => m.Message.OrderId))` → `OrderId` của message = `CorrelationId` của saga. Event trong `Initially` tạo saga mới nếu chưa có.
  - **Phải lưu bền**: saga giữ trạng thái giữa các message (đang ở bước nào, số tiền, Sku…); lưu trong bộ nhớ thì restart là mất — event tới sau không tìm thấy saga → bị **bỏ im lặng** (bước 5: tiền đã trừ, đơn 404, hàng giữ mãi).
  - **Cùng outbox** (#68): đổi trạng thái saga và gửi lệnh tiếp theo là dual write (DB của saga + RabbitMQ). Lưu bằng EF với outbox → trạng thái mới + lệnh nằm trong **một transaction**: không có cảnh trạng thái đã sang `Charging` mà lệnh `ChargePayment` mất, hay lệnh đã gửi mà trạng thái chưa lưu.

---

## 6. Các buổi trong mục

- [x] **Buổi 68:** ⭐ Outbox pattern: lưu event cùng transaction với dữ liệu rồi mới gửi qua RabbitMQ (MassTransit Outbox) *(mục 2.A–D, 3.A–B, 4.A–E)*
- [x] **Buổi 69:** ⭐ Saga: choreography vs orchestration, compensating transaction (MassTransit state machine) *(mục 2.E–J, 3.C–D, 4.F–K)*
