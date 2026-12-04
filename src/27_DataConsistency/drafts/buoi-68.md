# Nháp buổi 68: Outbox — lưu event cùng transaction với dữ liệu

> Kế hoạch TECH: buổi #68 (⭐ 🔴 Bắt buộc, 90′) · Kết quả cần có: **Tắt RabbitMQ khi đang tạo dữ liệu, bật lại thì event vẫn được gửi, không mất**.
>
> Làm trên **TicketHub** (`Notification:Transport = Bus`, #64): bịt lỗ hổng đã thấy ở #64 — RabbitMQ tắt lúc thanh toán thì request treo, đơn `Confirmed` mà event `OrderConfirmedEvent` mất hẳn. Dùng **Transactional Outbox của MassTransit** (`MassTransit.EntityFrameworkCore` 8.5.12) trên `BookingDbContext`: `Publish` ghi message vào bảng `booking.outbox_message` **cùng `SaveChanges`** với đơn; dịch vụ nền của MassTransit đọc bảng rồi mới gửi lên RabbitMQ. Mọi kết quả "đã thử" chạy trên bản sao TicketHub + stack compose riêng (`lab68`), ngày 04/12/2026.

---

## 1. Mục tiêu (→ README mục 1)

- Hiểu **dual write**: ghi DB và gửi message là hai hệ thống, không có transaction chung → luôn có cách làm chúng lệch nhau.
- Dùng **Transactional Outbox**: message thành **dữ liệu** trong cùng transaction với nghiệp vụ, gửi đi sau (at-least-once).
- Cấu hình MassTransit EF Outbox (bus outbox) cho `BookingDbContext`, migration, và đúng **thứ tự** publish / `SaveChanges`.

---

## 2. Bản chất (→ README mục 2)

### A. Dual write — hai lần ghi, không transaction chung

`PaymentSucceededHandler` làm hai việc: (1) lưu đơn `Confirmed` vào PostgreSQL, (2) gửi `OrderConfirmedEvent` lên RabbitMQ. Không có transaction nào bao cả hai hệ thống:

| Thứ tự | Hỏng ở giữa | Kết quả |
|---|---|---|
| Lưu đơn → gửi event (TicketHub trước #68) | RabbitMQ tắt / process sập sau khi lưu | Đơn `Confirmed`, **event mất** (đã thử ở #64: request treo, 499, không email) |
| Gửi event → lưu đơn | Lưu lỗi (trùng, mất kết nối DB) | Email "đã xác nhận" cho đơn **không tồn tại** |
| Bọc cả hai trong `TransactionScope` | — | Cần transaction phân tán (2PC) — RabbitMQ không hỗ trợ, và nếu có thì chậm, khóa lâu |

### B. Transactional Outbox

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

### C. MassTransit EF Outbox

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

### D. Đổi gì trong TicketHub

| | Trước | Sau |
|---|---|---|
| `PaymentSucceededHandler` | `SaveChangesAsync` → `PublishAsync(OrderConfirmed)` | `PublishAsync(OrderConfirmed)` → `SaveChangesAsync` |
| `OrderConfirmedBusHandler` | `Publish` gửi thẳng RabbitMQ | Không đổi code — `IPublishEndpoint` giờ ghi vào outbox |
| RabbitMQ tắt lúc thanh toán | Treo tới khi client bỏ, event mất | 200 ngay, event chờ trong `outbox_message` |

Bus trong process (`IIntegrationEventPublisher`) gọi handler **trong cùng scope** → `OrderConfirmedBusHandler` dùng chung `BookingDbContext` với `PaymentSucceededHandler` → message và đơn chung một `SaveChanges`.

---

## 3. Thực hành (→ README mục 3.A)

### A. Đã tạo sẵn

- `TicketHub.Booking.Infrastructure`: package `MassTransit.EntityFrameworkCore` 8.5.12.
- `TODO (bước N)`: `BookingDbContext.cs` (2), `Program.cs` của TicketHub — nhánh `Transport == "Bus"` (3), `PaymentResultHandlers.cs` (4).

### B. Các bước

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

---

## 4. Bẫy thường gặp (→ README mục 4)

### A. `SaveChanges` trước `Publish`
Message vào change tracker sau khi đã lưu → không bao giờ tới bảng, **không lỗi, không log** (bước 3). Publish trước, lưu sau, cùng scope.

### B. Publish trong scope / `DbContext` khác
Outbox gắn với **một** `DbContext` (`BookingDbContext`). Code ở module khác (Events, Payment) publish qua `IPublishEndpoint` trong scope mà không `SaveChanges` `BookingDbContext` → message mất; muốn module khác dùng outbox thì cấu hình outbox cho `DbContext` của nó *(suy luận, không chạy thử)*.

### C. Tưởng outbox = exactly-once
Dịch vụ nền gửi xong, sập trước khi xóa dòng → gửi lại. Consumer vẫn phải idempotent (#65).

### D. Đổi thứ tự làm luồng khác lệch theo chiều ngược
Bus trong process giờ chạy handler **trước** `SaveChanges`. Với `Transport = Http / Grpc`, `OrderConfirmedHandler` `Enqueue` job Hangfire (kết nối riêng, **không** chung transaction) → nếu `SaveChanges` sau đó lỗi, job vẫn có → email cho đơn chưa lưu *(suy luận)*. Outbox chỉ bảo vệ đường đi qua `IPublishEndpoint`.

### E. Tên ràng buộc bị cắt
PostgreSQL giới hạn tên 63 ký tự; snake_case + tên MassTransit dài → tên FK / index bị cắt cụt — vô hại nhưng đừng giật mình khi đọc migration.

---

## 5. Câu hỏi tự kiểm tra (→ README mục 5, câu 1–3)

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
  - **Bảo đảm:** đơn và event cùng còn / cùng mất; event không mất khi RabbitMQ tắt hay process sập sau commit; request thanh toán **không chạm RabbitMQ** → 200 trong 46 ms thay vì treo.
  - **Không bảo đảm:** gửi **đúng một lần** — trùng khi sập giữa "gửi" và "xóa dòng" → consumer idempotent (#65); gửi **ngay** — có độ trễ (dịch vụ nền quét bảng; RabbitMQ sống lại ~12 giây sau mới gửi) → eventual consistency; thứ tự giữa các outbox khác nhau.
  - Chi phí: thêm bảng, thêm ghi DB mỗi lần publish, thêm tiến trình nền phải theo dõi (bảng phình nếu gửi mãi không được).

**Câu hỏi 3:** Với MassTransit bus outbox, vì sao phải `Publish` trước `SaveChanges`? Ở bước 3 (thứ tự cũ), chuyện gì xảy ra và vì sao không có lỗi?

- **Bạn trả lời:** `Publish` chỉ thêm entity vào outbox qua change tracker; không có `SaveChanges` thì message không tới bảng.
- **Nhận xét:** đúng ý chính; thiếu mô tả bước 3 và lý do "không có lỗi".
- **Đáp án đầy đủ:**
  - Bus outbox: `IPublishEndpoint` trong scope **không gửi** mà thêm `OutboxMessage` vào change tracker của `BookingDbContext`; chỉ lần `SaveChanges` **sau đó** mới ghi nó xuống cùng transaction với đơn.
  - Bước 3 (lưu → publish): `SaveChanges` đã chạy xong; `Publish` thêm message vào change tracker; hết request, scope dispose, entity chưa lưu bị bỏ → thanh toán 200, `outbox_message` 0, không email.
  - **Không lỗi** vì không có gì "thất bại": thêm entity vào change tracker là hợp lệ; EF không cảnh báo thay đổi chưa lưu khi dispose; dịch vụ nền chỉ thấy bảng rỗng. Mất **im lặng** — nguy hiểm hơn #64 (còn treo, còn log `BrokerUnreachableException`).

---

## 6. Checklist (→ README mục 6)

- [x] **Buổi 68:** ⭐ Outbox pattern: lưu event cùng transaction với dữ liệu rồi mới gửi qua RabbitMQ (MassTransit Outbox)
