# Nhất quán dữ liệu trong microservices — Sổ tay tra cứu (Mục 27)

> **Dùng khi:** cần nhớ lại dual write, Transactional Outbox / Inbox, saga (choreography, orchestration, bù trừ), tra cấu hình MassTransit EF Outbox / state machine, ôn phỏng vấn.
> **Phiên bản:** .NET 10 · MassTransit / MassTransit.RabbitMQ / MassTransit.EntityFrameworkCore 8.5.12 · RabbitMQ 4.4.1 (compose TicketHub) · PostgreSQL 18.
> **Bài học đầy đủ + số đo thật:** [README.md](README.md) · **Code thật:** TicketHub — `BookingDbContext` (`OnModelCreating`), `src/TicketHub.Api/Program.cs` (nhánh `Transport == "Bus"`), `PaymentResultHandlers.cs`, migration `AddMassTransitOutbox`; [SagaLab](SagaLab/) — `SagaLab.Orders/OrderStateMachine.cs`, `SagaLab.Inventory/Program.cs`, `SagaLab.Contracts/BusSetup.cs`, `SagaLab.http`.

## Mục lục

- [0. Tra nhanh](#0-tra-nhanh)
- **Khái niệm**
  - [1. Dual write và vì sao không 2PC](#1-dual-write-và-vì-sao-không-2pc)
  - [2. Eventual consistency](#2-eventual-consistency)
  - [3. Transactional Outbox](#3-transactional-outbox)
  - [4. Inbox và consumer idempotent](#4-inbox-và-consumer-idempotent)
  - [5. Saga và bước bù trừ](#5-saga-và-bước-bù-trừ)
  - [6. Choreography](#6-choreography)
  - [7. Orchestration](#7-orchestration)
  - [8. Trạng thái saga phải lưu bền](#8-trạng-thái-saga-phải-lưu-bền)
- **Thực hành**
  - [9. MassTransit EF Outbox — cấu hình](#9-masstransit-ef-outbox--cấu-hình)
  - [10. Thứ tự Publish và SaveChanges](#10-thứ-tự-publish-và-savechanges)
  - [11. TicketHub: trước và sau outbox](#11-tickethub-trước-và-sau-outbox)
  - [12. MassTransit state machine — cú pháp](#12-masstransit-state-machine--cú-pháp)
  - [13. Chạy SagaLab](#13-chạy-sagalab)
- **Tra cứu**
  - [14. Tùy chọn outbox và saga repository](#14-tùy-chọn-outbox-và-saga-repository)
  - [15. Bảng so sánh](#15-bảng-so-sánh)
  - [16. Lệnh kiểm tra](#16-lệnh-kiểm-tra)
  - [17. Bẫy hay gặp](#17-bẫy-hay-gặp)
  - [18. Câu hỏi phỏng vấn](#18-câu-hỏi-phỏng-vấn)
  - [19. Nguồn](#19-nguồn)

---

## 0. Tra nhanh

| Cần làm gì | Lệnh / API / cú pháp | Xem |
|---|---|---|
| Lưu DB và gửi event không mất, không lệch | Transactional Outbox: message ghi cùng transaction, dịch vụ nền gửi sau | [3](#3-transactional-outbox) |
| Tạo bảng outbox cho một `DbContext` | `AddInboxStateEntity()` / `AddOutboxMessageEntity()` / `AddOutboxStateEntity()` + migration | [9](#9-masstransit-ef-outbox--cấu-hình) |
| Bật bus outbox (publish trong request / handler) | `x.AddEntityFrameworkOutbox<TDbContext>(o => { o.UsePostgres(); o.UseBusOutbox(); })` | [9](#9-masstransit-ef-outbox--cấu-hình) |
| Thứ tự gọi khi dùng bus outbox | `Publish` **trước**, `SaveChanges` **sau**, cùng scope / cùng `DbContext` | [10](#10-thứ-tự-publish-và-savechanges) |
| Chống xử lý trùng ở consumer | Consumer idempotent theo id nghiệp vụ, hoặc Inbox (`UseEntityFrameworkOutbox` trên endpoint) | [4](#4-inbox-và-consumer-idempotent) |
| Xem message đang chờ gửi | `select … from booking.outbox_message` | [16](#16-lệnh-kiểm-tra) |
| Giao dịch qua nhiều service | Saga: chuỗi transaction cục bộ + bước bù trừ | [5](#5-saga-và-bước-bù-trừ) |
| Gắn event vào đúng saga | `Event(() => X, e => e.CorrelateById(m => m.Message.OrderId))` | [12](#12-masstransit-state-machine--cú-pháp) |
| Ra lệnh cho đúng một service | `.Send(new Uri("queue:saga-lab-reserve-stock"), ctx => …)` | [12](#12-masstransit-state-machine--cú-pháp) |
| Saga xong thì xóa khỏi kho | `.Finalize()` + `SetCompletedWhenFinalized()` | [12](#12-masstransit-state-machine--cú-pháp) |
| Lưu saga bền | `.EntityFrameworkRepository(...)` (kèm outbox), Redis, MongoDB | [8](#8-trạng-thái-saga-phải-lưu-bền) |
| API của luồng bất đồng bộ | Trả `202 Accepted`, client hỏi lại `GET /orders/{id}` | [2](#2-eventual-consistency) |

---

## 1. Dual write và vì sao không 2PC

**Là gì** — Một thao tác nghiệp vụ ghi vào **hai hệ thống** (PostgreSQL + RabbitMQ) mà không có transaction chung. Transaction của EF chỉ bao PostgreSQL. Vấn đề là hai **hệ lưu trữ**, không phải hai service: cả "lưu đơn" lẫn "publish" đều chạy trong TicketHub.

| Thứ tự | Hỏng ở giữa | Hậu quả |
|---|---|---|
| Lưu → gửi (TicketHub trước #68) | RabbitMQ tắt / process sập sau commit | Đơn `Confirmed`, tiền đã trừ, **event mất** (#64: request treo 198 giây → 499, không email, không log chỉ ra đơn nào thiếu) |
| Gửi → lưu | Lưu lỗi (trùng, mất kết nối DB) | Event **đã đi** → email "đã xác nhận" cho đơn không tồn tại. Chỉ dời chỗ hỏng |
| Bọc cả hai trong `TransactionScope` (2PC) | — | RabbitMQ không tham gia transaction phân tán |

**2PC (two-phase commit)** — bên điều phối hỏi mọi bên "prepare" rồi mới "commit". Nhược: giữ khóa suốt hai pha, chậm, bên điều phối chết thì các bên **kẹt** ở trạng thái đã prepare; đánh đổi tính sẵn sàng lấy nhất quán tức thời. Nhiều hệ (broker, NoSQL, API ngoài) không hỗ trợ.

**Lưu ý** — Cách thay thế: transaction **cục bộ** + message + eventual consistency (outbox cho một service, saga cho nhiều service).

→ README [2.A](README.md#a-dual-write--hai-lần-ghi-không-transaction-chung-buổi-68), câu hỏi 1

## 2. Eventual consistency

**Là gì** — Các bản dữ liệu ở nhiều service **lệch nhau một lúc** rồi khớp lại khi message được xử lý xong. Là cái giá của "mỗi service một database, không 2PC" (theo CAP: khi mạng phân mảnh phải chọn sẵn sàng hoặc nhất quán — microservices thường chọn sẵn sàng).

**Ví dụ (đo thật)**
- Outbox: RabbitMQ tắt → thanh toán 200 ngay, email tới **sau khi** RabbitMQ sống lại (~12 giây).
- SagaLab: POST đơn trả **`202 {status: Pending}`**; các bước cách nhau ~10–300 ms; đơn thường thành `Confirmed` sau ~440 ms, đơn thẻ `0000` thành `Cancelled` sau ~50 ms.

**Xử lý phía sản phẩm** — API trả `202 Accepted` + đường dẫn để hỏi lại (`GET /orders/{id}`); UI hiển thị "đang xử lý", polling hoặc nhận thông báo realtime. Kẹt lâu thì kiểm: outbox chưa gửi, queue `_error`, consumer có chạy không.

→ README [2.E](README.md#e-saga-là-gì-buổi-69)

## 3. Transactional Outbox

**Là gì** — Thay vì gửi thẳng broker, ghi message thành **một dòng dữ liệu** (bảng outbox) trong **cùng transaction** với dữ liệu nghiệp vụ. Một tiến trình nền (relay / delivery service) đọc bảng, gửi lên broker, rồi xóa / đánh dấu dòng.

**Sơ đồ**

```mermaid
sequenceDiagram
    participant H as PaymentSucceededHandler
    participant DB as PostgreSQL (booking)
    participant D as Bus outbox delivery (nền)
    participant R as RabbitMQ
    H->>H: order.Confirm(), Publish(OrderConfirmedEvent)
    Note over H: Publish chỉ THÊM message vào DbContext
    H->>DB: SaveChanges: UPDATE orders + INSERT outbox_message (MỘT transaction)
    D->>DB: đọc outbox_message chưa gửi (FOR UPDATE SKIP LOCKED)
    D->>R: gửi
    R-->>D: đã nhận (publisher confirm)
    D->>DB: xóa message đã gửi
```

| Bảo đảm | Không bảo đảm |
|---|---|
| Đơn và event cùng còn / cùng mất | Gửi **đúng một lần** — sập giữa "gửi" và "xóa dòng" → gửi lại → **trùng** (at-least-once) → consumer idempotent |
| Event không mất khi RabbitMQ tắt / process sập sau commit | Gửi **ngay** — có độ trễ (RabbitMQ sống lại ~12 giây sau mới gửi) |
| Request không chạm RabbitMQ (200 trong ~46–53 ms dù RabbitMQ tắt) | Thứ tự giữa các outbox khác nhau (trong một outbox MassTransit giữ thứ tự) |

**Hai cách relay**

| Cách | Cơ chế | Ví dụ |
|---|---|---|
| Polling publisher | Dịch vụ nền quét bảng định kỳ | MassTransit delivery service (TicketHub) |
| Transaction log tailing (CDC) | Đọc log giao dịch của DB (WAL, binlog) | Debezium outbox event router |

**Lưu ý**
- Bảng outbox phải ở **cùng database** (TicketHub: cùng schema `booking`) với dữ liệu nghiệp vụ — khác database là quay lại dual write.
- Chi phí: thêm bảng, thêm một lần ghi DB mỗi lần publish, thêm tiến trình nền phải theo dõi (bảng phình nếu gửi mãi không được).

→ README [2.B](README.md#b-transactional-outbox-buổi-68), câu hỏi 2

## 4. Inbox và consumer idempotent

**Là gì** — Outbox chống **mất** ở bên gửi; bên nhận phải chống **trùng** vì at-least-once.
- **Consumer idempotent**: xử lý hai lần cùng message ra kết quả như một lần — kiểm theo id nghiệp vụ (TicketHub Notification: bảng `email_log` theo `orderId`, #65), upsert thay vì cộng dồn.
- **Inbox**: ghi `MessageId` đã xử lý (bảng `inbox_state`) cùng transaction với kết quả, bỏ bản trùng.

**Cú pháp (MassTransit consumer outbox = inbox + outbox cho message consumer phát ra)** *(không chạy thử trong bài)*

```csharp
x.AddEntityFrameworkOutbox<NotificationDbContext>(o => o.UsePostgres());
x.AddConfigureEndpointsCallback((context, name, cfg) =>
{
    cfg.UseEntityFrameworkOutbox<NotificationDbContext>(context);
});
```

**Lưu ý**
- Inbox chỉ chống trùng trong `DuplicateDetectionWindow` (mặc định 30 phút, mục 14); dịch vụ dọn inbox chạy mặc định.
- TicketHub có `inbox_state` nhưng **không bật** Inbox: Notification đã idempotent theo `orderId`.

→ README [2.B](README.md#b-transactional-outbox-buổi-68)

## 5. Saga và bước bù trừ

**Là gì** — Giao dịch nghiệp vụ qua nhiều service, chia thành chuỗi **transaction cục bộ** (mỗi service commit DB của mình) nối nhau bằng message; bước sau hỏng thì chạy **bước bù trừ** (compensating transaction) cho các bước đã xong.

| | Transaction ACID (một DB) | Saga (nhiều service) |
|---|---|---|
| Lỗi giữa chừng | **Rollback** — như chưa từng xảy ra | **Bù trừ** — bước ngược nghiệp vụ |
| Khi nào | Trước commit | **Sau** commit của bước trước |
| Trong lúc chạy | Người khác không thấy dữ liệu dở | Người khác **đã thấy** trạng thái trung gian (vé đang giữ, đơn `Pending`) |
| Bản chất | DB tự xóa | **Nghiệp vụ mới**: trả hàng, hoàn tiền, email xin lỗi |
| Có thể lỗi | — | Có → idempotent + retry |
| Kết quả | Ngay | Đến sau — API trả `202 Accepted` |

**Ví dụ (đặt vé)** — giữ 2 vé → trừ tiền lỗi → **nhả 2 vé**; trừ tiền xong → xuất vé lỗi → **hoàn tiền**; sự kiện bị hủy sau khi bán → hoàn tiền + email xin lỗi. Bù trừ không trả lại được **mọi thứ**: người khác đã bị báo hết vé, sao kê vẫn có hai dòng, email đã gửi không rút lại.

**Luồng lab (SagaLab)**

| Kịch bản | Diễn biến |
|---|---|
| Thành công | Giữ hàng → trừ tiền → `Confirmed` |
| Thẻ kết thúc `0000` | Giữ hàng → trừ tiền **lỗi** → **trả hàng** (bù trừ) → `Cancelled` (`card_declined`) |
| Hết hàng (VIP chỉ có 5) | Giữ hàng lỗi → `Cancelled` (`out_of_stock`) — chưa trừ tiền nên không cần bù |

**Phân loại bước** (microservices.io)
- **Compensatable**: có thể bù (giữ hàng → trả hàng).
- **Pivot**: điểm không quay lại — qua bước này saga chắc chắn đi tới cùng (thường là trừ tiền).
- **Retriable**: sau pivot, chắc chắn thành công nếu thử lại đủ lần (gửi email, xuất vé).
→ Đặt bước khó bù (trừ tiền) càng muộn càng tốt.

**Thiếu isolation** — saga không có chữ "I" của ACID; chống dirty read / lost update bằng: semantic lock (cờ `Pending`), commutative update, reread value, pessimistic view (đổi thứ tự bước).

→ README [2.E](README.md#e-saga-là-gì-buổi-69), [2.F](README.md#f-luồng-của-lab-buổi-69), câu hỏi 4

## 6. Choreography

**Là gì** — Không ai điều phối: mỗi service **nghe event** của service khác và tự quyết bước sau. Luồng nằm rải trong việc "ai subscribe gì".

**Sơ đồ** (nhánh thẻ `0000`)

```mermaid
sequenceDiagram
    participant O as Orders
    participant I as Inventory
    participant P as Payment
    O->>I: OrderSubmitted (event)
    I->>P: StockReserved (event, mang Amount, CardNumber)
    P-->>O: PaymentFailed (event)
    P-->>I: PaymentFailed (mang Sku, Quantity)
    I->>I: trả hàng (bù trừ)
    I-->>O: StockReleased
    Note over O: tự suy ra Cancelled từ PaymentFailed
```

**Cú pháp — bước bù trừ ở Inventory**

```csharp
public class PaymentFailedConsumer(StockStore store) : IConsumer<PaymentFailed>
{
    public async Task Consume(ConsumeContext<PaymentFailed> context)
    {
        var orderId = context.Message.OrderId;
        store.Release(orderId);   // idempotent: trả hàng một lần
        await context.Publish(new StockReleased(orderId));
    }
}
```

**Ví dụ (đo thật, `Saga:Mode = Choreography`)**

```text
thành công : Confirmed — OrderSubmitted → StockReserved → PaymentCompleted
thẻ 0000   : Cancelled, card_declined — OrderSubmitted → StockReserved → PaymentFailed → StockReleased
hết hàng   : Cancelled, out_of_stock (VIP: còn 3, cần 9) — OrderSubmitted → StockReservationFailed
kho        : VIP 3 (5 − 2 của đơn thành công; đơn 0000 giữ 2 rồi trả 2), STANDARD 100; 1 lần trừ tiền
```

| Queue | Service nghe |
|---|---|
| `saga-lab-order-submitted` | Inventory |
| `saga-lab-stock-reserved` | Payment |
| `saga-lab-payment-failed` | Inventory (bù trừ) |
| `saga-lab-order-timeline` | Orders (ghép timeline) |

**Lưu ý**
- Event phải **mang đủ dữ liệu** cho bên sau (event-carried state) — không thì phải gọi ngược đồng bộ.
- Không ai có toàn bộ luồng; trạng thái cuối do Orders **suy ra**. Thêm bước "email khi Confirmed" → Orders phải phát thêm `OrderConfirmed` → sửa Orders.
- TicketHub: `PaymentFailed` → Booking nhả vé (`PaymentFailedHandler`) = choreography trong process.

→ README [2.G](README.md#g-choreography--mỗi-service-tự-nhảy-theo-nhạc-buổi-69)

## 7. Orchestration

**Là gì** — Một **bộ điều phối** (saga / state machine trong Orders) biết toàn bộ luồng, giữ trạng thái từng đơn, **`Send` lệnh** tới đúng queue và nhận event kết quả. Inventory / Payment chỉ làm theo lệnh, không biết nhau.

**Sơ đồ**

```mermaid
stateDiagram-v2
    [*] --> Reserving: OrderSubmitted / Send ReserveStock
    Reserving --> Charging: StockReserved / Send ChargePayment
    Reserving --> [*]: StockReservationFailed / Publish OrderCancelled
    Charging --> [*]: PaymentCompleted / Publish OrderConfirmed
    Charging --> Releasing: PaymentFailed / Send ReleaseStock
    Releasing --> [*]: StockReleased / Publish OrderCancelled
```

**Ví dụ (đo thật, `Saga:Mode = Orchestration`)**

```text
thành công : … PaymentCompleted → OrderConfirmed (saga)
thẻ 0000   : … PaymentFailed → StockReleased → OrderCancelled (saga), card_declined
hết hàng   : … StockReservationFailed → OrderCancelled (saga)
```

- Trạng thái cuối do **saga** quyết (`OrderConfirmed` / `OrderCancelled`).
- Queue mới: `saga-lab-order-state` (saga), `saga-lab-reserve-stock`, `saga-lab-charge-payment`, `saga-lab-release-stock` (lệnh).
- Saga lưu `Sku`, `Amount`… → lệnh sau không phải mang dữ liệu thừa.

**Lưu ý** — Code cú pháp ở [mục 12](#12-masstransit-state-machine--cú-pháp); so sánh với choreography ở [mục 15](#15-bảng-so-sánh).

→ README [2.H](README.md#h-orchestration--một-nhạc-trưởng-buổi-69), [2.I](README.md#i-so-sánh-buổi-69)

## 8. Trạng thái saga phải lưu bền

**Là gì** — Saga giữ trạng thái **giữa các message** (đang ở bước nào, số tiền, Sku). Lưu trong bộ nhớ thì restart là mất.

**Ví dụ (đo thật, `InMemoryRepository()`)** — Payment tắt, đặt đơn thẻ thường (saga ở `Charging`, lệnh `ChargePayment` chờ trong `saga-lab-charge-payment`) → khởi động lại Orders → bật Payment:
- Payment **vẫn trừ tiền** (`charged 500000 (command)`) — lệnh còn trong queue.
- `PaymentCompleted` tới nhưng **không còn saga** → bị **bỏ im lặng** (không `_error`, không `_skipped`, không log lỗi).
- Đơn **404**, kho VIP `reserved: 2` giữ mãi, khách mất tiền, không ai biết.

**Cú pháp — repository bền** *(không chạy thử trong bài)*

```csharp
x.AddSagaStateMachine<OrderStateMachine, OrderState>()
    .EntityFrameworkRepository(r =>
    {
        r.ConcurrencyMode = ConcurrencyMode.Optimistic;   // mặc định Pessimistic; Optimistic cần cột version
        r.ExistingDbContext<OrdersDbContext>();
        r.UsePostgres();
    });
x.AddEntityFrameworkOutbox<OrdersDbContext>(o =>
{
    o.UsePostgres();
    o.UseBusOutbox();
});
```

**Lưu ý**
- Lưu **cùng outbox**: đổi trạng thái saga + gửi lệnh tiếp theo cũng là dual write → EF repository + outbox đưa hai việc vào một transaction.
- Event không tìm thấy saga (không thuộc `Initially`): cấu hình hành vi bằng `OnMissingInstance(m => m.Discard() / m.Fault() / m.Redeliver(...))` để không mất im lặng.
- Nhiều event cùng saga tới song song → cần concurrency (khóa dòng Pessimistic hoặc version Optimistic + retry).

→ README [2.J](README.md#j-trạng-thái-saga-phải-lưu-bền-buổi-69), câu hỏi 6

---

## 9. MassTransit EF Outbox — cấu hình

**Cú pháp**

```csharp
// BookingDbContext.OnModelCreating (using MassTransit;) — sau ApplyConfigurationsFromAssembly
modelBuilder.AddInboxStateEntity();
modelBuilder.AddOutboxMessageEntity();
modelBuilder.AddOutboxStateEntity();

// Program.cs (Transport = Bus)
builder.Services.AddMassTransit(x =>
{
    x.AddEntityFrameworkOutbox<BookingDbContext>(o =>
    {
        o.UsePostgres();   // câu khóa dòng PostgreSQL: FOR UPDATE SKIP LOCKED — nhiều instance không tranh cùng lô
        o.UseBusOutbox();  // IPublishEndpoint / ISendEndpointProvider trong scope → ghi vào DbContext
    });
    x.UsingRabbitMq(...);
});
```

```powershell
dotnet ef migrations add AddMassTransitOutbox -p src/Modules/Booking/TicketHub.Booking.Infrastructure -s src/TicketHub.Api -c BookingDbContext -o Persistence/Migrations
```

| Bảng (schema `booking`, snake_case nhờ `UseSnakeCaseNamingConvention`) | Nội dung |
|---|---|
| `outbox_message` | Message chờ gửi: `message_type`, `destination_address`, `body`, `sent_time` |
| `outbox_state` | Một lô của một `SaveChanges`: `delivered`, `last_sequence_number`, `lock_id` |
| `inbox_state` | Dùng cho Inbox (consumer) |

**Ví dụ (đo thật)** — migration `20261204042133_AddMassTransitOutbox` tạo đủ 3 bảng; compose chạy migration qua bundle (`migrate`). Tên FK dài bị cắt ở 63 ký tự (`fk_outbox_message_inbox_state_inbox_message_id_inbox_consumer_`). Log dịch vụ nền: `SELECT *, xmin FROM "booking"."outbox_state" ORDER BY "created" LIMIT 1 FOR UPDATE SKIP LOCKED`.

**Bus outbox hay consumer outbox**

| | Bus outbox (`UseBusOutbox`) | Consumer outbox (`UseEntityFrameworkOutbox` trên endpoint) |
|---|---|---|
| Bắt message từ | Scope ngoài consumer (request ASP.NET Core, handler trong process) | Message mà **consumer** publish / send |
| Inbox chống trùng | Không | Có (`inbox_state` theo `MessageId`) |
| TicketHub | Dùng (buổi 68) | Chưa dùng |

**Lưu ý**
- Không gọi `UsePostgres()` thì lock provider mặc định là SQL Server.
- Outbox gắn với **một** `DbContext`; module khác muốn dùng thì cấu hình outbox cho `DbContext` của nó.

→ README [2.C](README.md#c-masstransit-ef-outbox-buổi-68), bước 2–3

## 10. Thứ tự Publish và SaveChanges

**Là gì** — Với bus outbox, `Publish` **không gửi**, chỉ thêm `OutboxMessage` vào change tracker. Chỉ lần `SaveChanges` **sau đó** mới ghi nó xuống cùng transaction với đơn.

**Cú pháp**

```csharp
// ĐÚNG: publish trước, lưu sau, cùng scope / cùng DbContext
order.Confirm(now);
await integrationEvents.PublishAsync(new OrderConfirmed(...), ct);   // → OrderConfirmedBusHandler → IPublishEndpoint.Publish
await store.SaveChangesAsync(ct);                                    // UPDATE orders + INSERT outbox_message
```

**Ví dụ (đo thật)**

| Thứ tự | Kết quả |
|---|---|
| Lưu → publish (bước 3) | Thanh toán 200, log `Handling OrderConfirmed with OrderConfirmedBusHandler`, `outbox_message` **0**, exchange không nhận message, không email, **không lỗi** — message vào change tracker sau lần `SaveChanges` cuối, bị bỏ khi hết scope |
| Publish → lưu (bước 4) | Một `Executed DbCommand`: `UPDATE booking.orders`, `INSERT outbox_state`, `UPDATE ticket_inventory`, `INSERT outbox_message` → cùng transaction; email tới; `outbox_message` về 0 sau khi gửi; `pay` 200 (391 ms); test 68/68 vẫn xanh |

**Lưu ý** — Sai thứ tự là mất **im lặng**: thêm entity vào change tracker là hợp lệ, EF không cảnh báo thay đổi chưa lưu khi dispose, dịch vụ nền chỉ thấy bảng rỗng. Tệ hơn #64 (ít ra còn treo và log `BrokerUnreachableException`).

→ README [2.C](README.md#c-masstransit-ef-outbox-buổi-68), bước 3–4, câu hỏi 3

## 11. TicketHub: trước và sau outbox

| | Trước #68 | Sau #68 |
|---|---|---|
| `PaymentSucceededHandler` | `SaveChangesAsync` → `PublishAsync(OrderConfirmed)` | `PublishAsync(OrderConfirmed)` → `SaveChangesAsync` |
| `OrderConfirmedBusHandler` | `Publish` gửi thẳng RabbitMQ | Không đổi code — `IPublishEndpoint` giờ ghi vào outbox |
| RabbitMQ tắt lúc thanh toán | Treo 198 giây → 499, event mất | **200 trong 53 ms** (bản thử) / **45,8 ms** (bạn chạy), event chờ trong `outbox_message` |

**Ví dụ (đo thật, bước 5)** — RabbitMQ tắt: `outbox_message` 1 dòng `urn:message:TicketHub.Contracts:OrderConfirmedEvent` → `rabbitmq://rabbitmq/TicketHub.Contracts:OrderConfirmedEvent`; `outbox_state` 1 dòng, `delivered` trống; log `api` lặp `BrokerUnreachableException` (của **dịch vụ nền**, không phải request). Bật RabbitMQ → ~12 giây sau `outbox_message` về 0, Notification gửi email. **Event không mất.**

**Lưu ý** — Bus trong process (`IIntegrationEventPublisher`) gọi handler **trong cùng scope** → `OrderConfirmedBusHandler` dùng chung `BookingDbContext` → message và đơn chung một `SaveChanges`. Đổi thứ tự làm handler chạy **trước** `SaveChanges`: với `Transport = Http / Grpc`, job Hangfire được `Enqueue` trên kết nối riêng → `SaveChanges` lỗi thì job vẫn có *(suy luận)*.

→ README [2.D](README.md#d-đổi-gì-trong-tickethub-buổi-68), bước 5

## 12. MassTransit state machine — cú pháp

```csharp
public class OrderState : SagaStateMachineInstance
{
    public Guid CorrelationId { get; set; }
    public string CurrentState { get; set; } = null!;
    public string Sku { get; set; } = "";
    public int Quantity { get; set; }
    public decimal Amount { get; set; }
    public string CardNumber { get; set; } = "";
    public string? FailureReason { get; set; }
}

public class OrderStateMachine : MassTransitStateMachine<OrderState>
{
    public State Reserving { get; private set; } = null!;
    public State Charging { get; private set; } = null!;
    public State Releasing { get; private set; } = null!;
    public Event<OrderSubmitted> Submitted { get; private set; } = null!;
    public Event<PaymentFailed> PaymentFailedEvent { get; private set; } = null!;
    // ... StockReservedEvent, StockReservationFailedEvent, PaymentCompletedEvent, StockReleasedEvent

    public OrderStateMachine()
    {
        InstanceState(x => x.CurrentState);
        Event(() => Submitted, x => x.CorrelateById(m => m.Message.OrderId));
        Event(() => PaymentFailedEvent, x => x.CorrelateById(m => m.Message.OrderId));

        Initially(
            When(Submitted)
                .Then(context =>
                {
                    context.Saga.Sku = context.Message.Sku;
                    context.Saga.Quantity = context.Message.Quantity;
                    context.Saga.Amount = context.Message.Amount;
                    context.Saga.CardNumber = context.Message.CardNumber;
                })
                .Send(BusSetup.ReserveStockQueue, context => new ReserveStock(context.Saga.CorrelationId, context.Saga.Sku, context.Saga.Quantity))
                .TransitionTo(Reserving));

        During(Charging,
            When(PaymentCompletedEvent)
                .Publish(context => new OrderConfirmed(context.Saga.CorrelationId))
                .Finalize(),
            When(PaymentFailedEvent)
                .Then(context => context.Saga.FailureReason = context.Message.Reason)
                .Send(BusSetup.ReleaseStockQueue, context => new ReleaseStock(context.Saga.CorrelationId, context.Saga.Sku, context.Saga.Quantity))   // bù trừ
                .TransitionTo(Releasing));

        During(Releasing,
            When(StockReleasedEvent)
                .Publish(context => new OrderCancelled(context.Saga.CorrelationId, context.Saga.FailureReason ?? "payment_failed"))
                .Finalize());

        SetCompletedWhenFinalized();   // Final → xóa saga khỏi kho
    }
}

// đăng ký
x.AddSagaStateMachine<OrderStateMachine, OrderState>().InMemoryRepository();   // lab — thật: EF / Redis / MongoDB
```

| Thành phần | Vai trò |
|---|---|
| `SagaStateMachineInstance` + `CorrelationId` | Một instance = một đơn (`CorrelationId` = `OrderId`) |
| `InstanceState(x => x.CurrentState)` | Cột lưu trạng thái (string / int) |
| `CorrelateById` | Event → đúng saga |
| `Initially(When(...))` | Event tạo saga mới |
| `During(State, When(...))` | Xử lý event ở một trạng thái |
| `DuringAny(...)` / `Ignore(...)` | Xử lý ở mọi trạng thái / bỏ qua event ở một trạng thái |
| `.Then(...)` | Cập nhật dữ liệu saga |
| `.Send(uri, ...)` | **Lệnh** tới đúng một queue |
| `.Publish(...)` | **Event** kết quả (`OrderConfirmed`, `OrderCancelled`) |
| `.TransitionTo(State)` | Đổi trạng thái |
| `.Finalize()` + `SetCompletedWhenFinalized()` | Xong → xóa saga |
| `Schedule(...)` | Timeout (cần message scheduler) — vd hủy đơn nếu thanh toán không về sau N phút |

**Lưu ý** — Endpoint saga có tên `saga-lab-order-state` nhờ `KebabCaseEndpointNameFormatter("saga-lab", false)`. Tên queue trong `Send` phải khớp tên endpoint (kể cả tiền tố).

→ README [2.H](README.md#h-orchestration--một-nhạc-trưởng-buổi-69), bước 4

## 13. Chạy SagaLab

```powershell
cd D:\MyData\MyProjects\TicketHub; docker compose up -d rabbitmq
cd D:\MyData\MyProjects\learning-notes\src\27_DataConsistency\SagaLab
foreach ($p in "Orders", "Inventory", "Payment") {
    Start-Process powershell -ArgumentList "-NoExit", "-Command", "dotnet run --project SagaLab.$p" -WorkingDirectory (Get-Location)
}
```

| | |
|---|---|
| Project | `SagaLab.Contracts` (message, `SagaMode`, `BusSetup`), `SagaLab.Orders` (API, `OrderStore`, `OrderTimelineConsumer`, `OrderStateMachine`), `SagaLab.Inventory` (kho trong bộ nhớ, VIP = 5), `SagaLab.Payment` (thẻ `…0000` bị từ chối) |
| Cổng | Orders 5410 · Inventory 5411 · Payment 5412 |
| Đổi kiểu | `Saga:Mode` (`Choreography` / `Orchestration`) trong `appsettings.json` của **cả ba**, chạy lại cả ba |
| Thử | `SagaLab.http`: thẻ thường → `Confirmed`; thẻ `…0000` → bù trừ, `Cancelled card_declined`; VIP 9 → `Cancelled out_of_stock`; `GET /orders/{id}`, `GET /stock`, `GET /charges` |
| Queue | Tiền tố `saga-lab-` (không đụng queue TicketHub); xem ở http://localhost:15672 → Queues |
| VS | Mở `learning-notes.slnx` → Configure Startup Projects → Multiple startup projects |

→ README [3.C](README.md#c-đã-tạo-sẵn-buổi-69)

---

## 14. Tùy chọn outbox và saga repository

Giá trị mặc định đọc từ MassTransit.EntityFrameworkCore **8.5.12** (khởi tạo configurator, 23/12/2026).

**`AddEntityFrameworkOutbox<T>(o => …)`**

| Tùy chọn | Mặc định | Ghi chú |
|---|---|---|
| `QueryDelay` | 10 giây | Nghỉ giữa các lần quét khi bảng hết message |
| `QueryMessageLimit` | 100 | Số message tối đa mỗi lần quét |
| `QueryTimeout` | 30 giây | Timeout câu truy vấn |
| `DuplicateDetectionWindow` | 30 phút | Inbox giữ `MessageId` bao lâu để bỏ trùng |
| `IsolationLevel` | `RepeatableRead` | |
| `UsePostgres()` / `UseSqlServer()` / `UseMySql()` | SQL Server | Chọn câu khóa dòng |
| `DisableInboxCleanupService()` | dọn inbox **bật** | |
| `UseBusOutbox(b => …)` | — | Bật bus outbox |

**`UseBusOutbox(b => …)`**

| Tùy chọn | Mặc định | Ghi chú |
|---|---|---|
| `MessageDeliveryLimit` | 100 | Số message gửi mỗi lượt |
| `MessageDeliveryTimeout` | 10 giây | |
| `DisableDeliveryService()` | delivery service **bật** | Tắt ở instance chỉ ghi, để instance khác gửi |

**`EntityFrameworkRepository(r => …)` (saga)**

| Tùy chọn | Mặc định |
|---|---|
| `ConcurrencyMode` | `Pessimistic` (khóa dòng); `Optimistic` cần cột version |
| `IsolationLevel` | `Serializable` |
| Lock provider | SQL Server → gọi `UsePostgres()` khi dùng PostgreSQL |

## 15. Bảng so sánh

**Choreography và orchestration**

| | Choreography | Orchestration |
|---|---|---|
| Ai biết cả luồng | **Không ai** — rải trong các service | **Saga** (một chỗ) |
| Giao tiếp | Event (`Publish`) | Lệnh (`Send`) + event kết quả |
| Phụ thuộc | Mỗi service biết event của service **trước** nó | Saga biết mọi service; service không biết nhau |
| Thêm / đổi bước | Sửa nhiều service | Sửa **một** state machine |
| Theo dõi đơn | Ghép event (timeline) | Đọc trạng thái saga |
| Điểm yếu | Khó thấy luồng, dễ vòng lặp event, khó test cả luồng | Thành phần tập trung, phải lưu bền |
| Hợp với | Luồng ngắn 2–3 bước, ít nhánh lỗi, team độc lập | Luồng dài, nhiều nhánh / bù trừ / timeout |

**2PC và saga**

| | 2PC | Saga |
|---|---|---|
| Nhất quán | Tức thời (ACID) | Eventual |
| Khóa | Giữ suốt hai pha | Chỉ trong từng transaction cục bộ |
| Lỗi | Rollback | Bù trừ |
| Bên điều phối chết | Các bên kẹt | Message chờ trong queue, chạy tiếp |
| Cần hỗ trợ | Mọi bên phải hỗ trợ XA / 2PC | Chỉ cần broker + DB cục bộ |

**Cách gửi event khi lưu dữ liệu**

| Cách | Mất event | Event "ma" | Request phụ thuộc broker |
|---|---|---|---|
| Lưu → gửi | Có | Không | Có |
| Gửi → lưu | Không | Có | Có |
| Outbox | Không | Không | **Không** (đổi lại: trùng + trễ) |

## 16. Lệnh kiểm tra

```powershell
# outbox (TicketHub)
docker compose exec db psql -U postgres -d tickethub -c "select message_type, destination_address, sent_time from booking.outbox_message"
docker compose exec db psql -U postgres -d tickethub -c "select outbox_id, created, delivered from booking.outbox_state"
# giả lập broker sập
docker compose stop rabbitmq
docker compose start rabbitmq
```

- Message kẹt: dòng còn trong `outbox_message` + `delivered` trống ở `outbox_state` → kiểm kết nối broker, log `BrokerUnreachableException`.
- RabbitMQ UI http://localhost:15672 → Queues: lọc `saga-lab`, xem consumer, message tồn, queue `_error` / `_skipped`.

## 17. Bẫy hay gặp

| Triệu chứng | Nguyên nhân | Cách sửa | README |
|---|---|---|---|
| Thanh toán 200 nhưng không email, `outbox_message` 0 dòng, không lỗi | `SaveChanges` trước `Publish` (bus outbox) | Publish trước, lưu sau, cùng scope | [4.A](README.md#a-savechanges-trước-publish-buổi-68) |
| Message từ module khác không bao giờ được gửi | Publish qua outbox ở scope / `DbContext` khác không được `SaveChanges` | Cấu hình outbox cho đúng `DbContext` được lưu | [4.B](README.md#b-publish-trong-scope--dbcontext-khác-buổi-68) |
| Consumer nhận trùng sau sự cố | Tưởng outbox = exactly-once | Consumer idempotent / Inbox | [4.C](README.md#c-tưởng-outbox--exactly-once-buổi-68) |
| Job Hangfire chạy cho đơn chưa lưu | Đổi thứ tự cho outbox làm handler khác chạy trước commit | Biết outbox chỉ bảo vệ đường `IPublishEndpoint` | [4.D](README.md#d-đổi-thứ-tự-làm-luồng-khác-lệch-theo-chiều-ngược-buổi-68) |
| Tên FK / index trong migration bị cụt | PostgreSQL giới hạn 63 ký tự | Vô hại, không cần sửa | [4.E](README.md#e-tên-ràng-buộc-bị-cắt-buổi-68) |
| Quên hậu quả đã lộ ra ngoài, bù trừ chạy hai lần | Coi bù trừ là rollback | Bù trừ là nghiệp vụ, idempotent, có retry | [4.F](README.md#f-coi-bù-trừ-là-rollback-buổi-69) |
| Tiền đã trừ, đơn 404, hàng giữ mãi, không lỗi | Saga trong bộ nhớ + restart | Repository bền + outbox | [4.G](README.md#g-saga-lưu-trong-bộ-nhớ-buổi-69) |
| Bước bị bỏ hoặc chạy hai lần | Chạy lẫn choreography / orchestration | Một kiểu cho cả luồng (`Saga:Mode` giống nhau) | [4.H](README.md#h-chạy-lẫn-hai-kiểu-buổi-69) |
| Queue 0 consumer, message tích mãi (`order-submitted` 4, `stock-reserved` 3) | Queue cũ vẫn bind exchange sau khi đổi kiểu | Xóa queue không dùng | [4.I](README.md#i-queue-cũ-sau-khi-đổi-kiểu--đổi-tên-consumer-buổi-69) |
| Lệnh gửi đi mà không ai xử lý | `Send` sai tên queue (thiếu tiền tố) → RabbitMQ tạo queue mới | Dùng hằng số URI chung (`BusSetup`) | [4.J](README.md#j-gửi-lệnh-sai-tên-queue-buổi-69) |
| Service phải gọi ngược đồng bộ để lấy dữ liệu | Event thiếu dữ liệu (choreography) | Event mang đủ dữ liệu | [4.K](README.md#k-event-thiếu-dữ-liệu-ở-choreography-buổi-69) |
| Bảng outbox phình | Broker sập lâu / message không gửi được | Cảnh báo theo số dòng chưa gửi | — |

## 18. Câu hỏi phỏng vấn

1. **Vì sao không dùng một transaction chung cho nhiều service?** Mỗi service một database, giao tiếp qua mạng / broker → không có transaction bao nhiều hệ. 2PC: broker không hỗ trợ, chậm, giữ khóa lâu, bên điều phối chết là kẹt. Thay bằng transaction cục bộ + message + eventual consistency. → [1](#1-dual-write-và-vì-sao-không-2pc)
2. **Dual write là gì, vì sao nguy hiểm?** Ghi hai hệ không có transaction chung. Lưu → gửi: sập sau commit thì event mất (#64: treo 198 giây, không email). Gửi → lưu: lưu lỗi thì event đã đi cho đơn không tồn tại. → [1](#1-dual-write-và-vì-sao-không-2pc)
3. **Transactional Outbox hoạt động thế nào?** Ghi message vào bảng outbox cùng transaction với dữ liệu; dịch vụ nền đọc, gửi, rồi xóa / đánh dấu. Dữ liệu và event cùng còn / cùng mất; TicketHub: RabbitMQ tắt vẫn 200 trong vài chục ms. → [3](#3-transactional-outbox)
4. **Outbox có exactly-once không?** Không: sập giữa gửi và xóa → gửi lại → trùng; còn có độ trễ. Consumer phải idempotent. → [3](#3-transactional-outbox)
5. **Inbox pattern là gì?** Consumer ghi `MessageId` đã xử lý cùng transaction với kết quả để bỏ bản trùng. Outbox chống mất bên gửi, Inbox chống trùng bên nhận. → [4](#4-inbox-và-consumer-idempotent)
6. **Relay outbox có những cách nào?** Polling publisher (quét bảng, như MassTransit) hoặc transaction log tailing / CDC (Debezium đọc WAL). → [3](#3-transactional-outbox)
7. **Cấu hình outbox với MassTransit + EF Core?** Ba entity trong `OnModelCreating` + migration; `AddEntityFrameworkOutbox<T>(o => { o.UsePostgres(); o.UseBusOutbox(); })`; bảng cùng database với dữ liệu. → [9](#9-masstransit-ef-outbox--cấu-hình)
8. **Bus outbox mà event không bao giờ đi, không lỗi — nghi gì?** `SaveChanges` trước `Publish`: message vào change tracker sau lần lưu cuối, bị bỏ khi hết scope. Publish trước, lưu sau, cùng `DbContext`; kiểm bằng query `outbox_message`. → [10](#10-thứ-tự-publish-và-savechanges)
9. **Bus outbox khác consumer outbox?** Bus outbox bắt message publish trong scope ngoài consumer (request); consumer outbox gắn vào receive endpoint, có thêm inbox chống trùng. → [9](#9-masstransit-ef-outbox--cấu-hình)
10. **Saga là gì?** Giao dịch nghiệp vụ qua nhiều service, chuỗi transaction cục bộ nối bằng message; bước sau hỏng thì chạy bù trừ cho bước đã xong. API thường trả `202 Accepted`. → [5](#5-saga-và-bước-bù-trừ)
11. **Bù trừ khác rollback?** Rollback trước commit, không ai thấy. Bù trừ sau commit, người khác đã thấy trạng thái trung gian; là nghiệp vụ mới, có thể lỗi → idempotent + retry; không trả lại được mọi thứ. → [5](#5-saga-và-bước-bù-trừ)
12. **Pivot transaction là gì, đặt bước khó bù ở đâu?** Bước không quay lại; sau nó chỉ còn bước retriable. Đặt bước khó bù (trừ tiền) càng muộn càng tốt. → [5](#5-saga-và-bước-bù-trừ)
13. **Saga thiếu isolation thì sao?** Người khác thấy dữ liệu dở → dùng semantic lock (trạng thái `Pending`), commutative update, reread value. → [5](#5-saga-và-bước-bù-trừ)
14. **Choreography khác orchestration?** Choreography: service nghe event và tự quyết, không ai giữ cả luồng. Orchestration: state machine giữ trạng thái, `Send` lệnh, nhận event kết quả. → [6](#6-choreography), [7](#7-orchestration)
15. **Khi nào chọn kiểu nào?** Choreography cho luồng ngắn, ít nhánh lỗi; orchestration cho luồng dài, nhiều bù trừ / timeout, cần biết đơn đang ở đâu. Không chạy lẫn. → [15](#15-bảng-so-sánh)
16. **State machine MassTransit gồm gì?** `CorrelateById`, `Initially(When)`, `During(State, When)`, `.Send` lệnh, `.Publish` event, `.TransitionTo`, `.Finalize()` + `SetCompletedWhenFinalized()`, `Schedule` cho timeout. → [12](#12-masstransit-state-machine--cú-pháp)
17. **Saga lưu trong bộ nhớ có vấn đề gì?** Restart mất saga; SagaLab: tiền vẫn trừ, `PaymentCompleted` bị bỏ im lặng, đơn 404, hàng giữ mãi. Dùng repository bền kèm outbox. → [8](#8-trạng-thái-saga-phải-lưu-bền)
18. **Vì sao lưu saga cùng outbox?** Đổi trạng thái + gửi lệnh tiếp cũng là dual write; EF repository + outbox đưa cả hai vào một transaction. → [8](#8-trạng-thái-saga-phải-lưu-bền)
19. **Vừa thanh toán mà trang đơn vẫn `Pending`?** Eventual consistency: event còn trong outbox / queue. `202` + UI "đang xử lý" + polling / realtime; kẹt lâu thì kiểm outbox, `_error`, consumer. → [2](#2-eventual-consistency)

## 19. Nguồn

- microservices.io — Transactional outbox: https://microservices.io/patterns/data/transactional-outbox.html · Saga: https://microservices.io/patterns/data/saga.html · Polling publisher: https://microservices.io/patterns/data/polling-publisher.html · Transaction log tailing: https://microservices.io/patterns/data/transaction-log-tailing.html · Idempotent consumer: https://microservices.io/patterns/communication-style/idempotent-consumer.html
- MassTransit — Transactional Outbox: https://masstransit.io/documentation/patterns/transactional-outbox · Outbox configuration: https://masstransit.io/documentation/configuration/middleware/outbox · Saga state machine: https://masstransit.io/documentation/patterns/saga/state-machine
- Microsoft — Saga distributed transactions pattern: https://learn.microsoft.com/azure/architecture/patterns/saga · Compensating Transaction pattern: https://learn.microsoft.com/azure/architecture/patterns/compensating-transaction · Data considerations for microservices: https://learn.microsoft.com/azure/architecture/microservices/design/data-considerations
- Debezium — Outbox event router: https://debezium.io/documentation/reference/stable/transformations/outbox-event-router.html
