# Nháp buổi 65: Messaging tin cậy — retry, dead-letter queue, idempotent consumer

> Kế hoạch TECH: buổi #65 (⭐ 🔴 Bắt buộc, 90′) · Kết quả cần có: **Consumer lỗi được retry rồi vào DLQ; nhận trùng message không tạo dữ liệu lặp**.
>
> Làm tiếp trên **TicketHub** (#64): consumer `OrderConfirmedConsumer` của Notification. Thêm **retry** (thử lại ngay trong consumer, bỏ qua lỗi không đáng thử), xem **queue `_error`** (DLQ của MassTransit) và đưa message lỗi về xử lý lại (**shovel**), sửa `OrderConfirmationSender` để **idempotent cả khi nhận trùng cùng lúc**. Công cụ: `scripts/publish-order-confirmed.ps1` phát tay message (trùng / địa chỉ sai) qua HTTP API của RabbitMQ. Mọi kết quả "đã thử" chạy trên bản sao TicketHub + stack compose riêng (`lab65`), ngày 03/12/2026.

---

## 1. Mục tiêu (→ README mục 1)

- Phân biệt **lỗi tạm thời** (thử lại sẽ được) và **lỗi vĩnh viễn** (thử lại vô ích) — cấu hình retry cho đúng từng loại.
- Hiểu **dead-letter queue**: queue `_error` của MassTransit, header `MT-Fault-*`, so với DLX của RabbitMQ; đưa message từ `_error` về xử lý lại.
- Hiểu **at-least-once**: vì sao consumer chắc chắn sẽ nhận trùng, và làm consumer **idempotent** đúng cả khi hai bản tới **cùng lúc**.

---

## 2. Bản chất (→ README mục 2, phần buổi 65)

### A. Giao "ít nhất một lần" — trùng là chuyện chắc chắn

RabbitMQ chỉ xóa message khi consumer **ack**. Mọi chỗ "đứt" giữa *xử lý xong* và *ack* đều dẫn tới **giao lại**:

| Tình huống | Kết quả |
|---|---|
| Consumer gửi email xong, process sập trước khi ack | RabbitMQ giao lại cho instance khác → gửi lần hai |
| Mất kết nối tới RabbitMQ đúng lúc ack | Giao lại |
| Bên phát publish hai lần (retry khi chưa nhận được xác nhận, thao tác tay) | Hai message khác `MessageId`, cùng `orderId` |
| Đưa message từ `_error` về xử lý lại | Message cũ chạy lại |

"Đúng một lần" (exactly-once) giữa hai hệ thống khác nhau (RabbitMQ ↔ SMTP ↔ PostgreSQL) **không có**. Cách làm thực tế: **at-least-once + consumer idempotent** = kết quả như thể xử lý đúng một lần.

### B. Retry: thử lại ngay trong consumer

```csharp
x.AddConsumer<OrderConfirmedConsumer>(consumer => consumer.UseMessageRetry(retry =>
{
    retry.Intervals(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15));
    retry.Ignore<SmtpCommandException>(ex => ex.ErrorCode == SmtpErrorCode.RecipientNotAccepted);
}));
```

- `UseMessageRetry` chạy **trong bộ nhớ**: message vẫn đang được giữ (chưa ack), MassTransit gọi lại consumer sau 1 / 5 / 15 giây (mỗi lần một **scope DI mới** → `DbContext` mới). Hết lượt → message sang `_error`.
- Kiểu khoảng cách: `Immediate(n)`, `Intervals(...)`, `Incremental(n, đầu, bước)`, `Exponential(n, min, max, hệ số)`.
- `Ignore<T>(điều kiện)` / `Handle<T>`: chọn exception nào **không** / **chỉ** thử lại.
- Không cấu hình gì: **không thử lại** — lỗi là vào `_error` ngay (#64).

| Lỗi | Loại | Nên |
|---|---|---|
| SMTP / DB tắt, timeout, mạng chập chờn | Tạm thời | Retry có khoảng cách |
| Địa chỉ email bị máy chủ SMTP từ chối (`5.1.3`) | Vĩnh viễn — do **chính message** | `Ignore` → `_error` ngay |
| JSON hỏng, thiếu trường bắt buộc | Vĩnh viễn | Không retry — vào `_error` *(không chạy thử)* |

**Retry trong bộ nhớ có giới hạn:** message bị giữ suốt thời gian retry (chiếm một "slot" xử lý), process sập là mất các lần thử còn lại (message được giao lại từ đầu). Lỗi kéo dài (SMTP chết 30 phút) cần **redelivery** — trả message về RabbitMQ, hẹn giờ giao lại sau vài phút (`UseDelayedRedelivery`); với RabbitMQ cần plugin `rabbitmq_delayed_message_exchange` **không có sẵn** trong image chính thức *(không chạy thử trong buổi này)*.

### C. Dead-letter queue: `_error` của MassTransit

Hết retry (hoặc lỗi bị `Ignore`) → MassTransit chuyển message sang **`<queue>_error`** kèm header mô tả lỗi (đã thử):

```text
MT-Fault-ExceptionType   MailKit.Net.Smtp.SmtpCommandException
MT-Fault-Message         5.1.3 The address is not a valid RFC 5321 address
MT-Fault-RetryCount      3            (không có khi lỗi bị Ignore)
MT-Fault-ConsumerType    TicketHub.Notification.Api.Messaging.OrderConfirmedConsumer
MT-Fault-InputAddress    rabbitmq://rabbitmq/order-confirmed
MT-Fault-StackTrace      at ...
MT-Reason                fault
```

Đồng thời MassTransit **publish** `Fault<OrderConfirmedEvent>` (exchange `MassTransit:Fault--TicketHub.Contracts:OrderConfirmedEvent--`) — bên nào muốn biết "gửi email thất bại" (cảnh báo, ghi nhận) thì subscribe; không ai subscribe thì bị bỏ.

| | `_error` của MassTransit | DLX (dead-letter exchange) của RabbitMQ |
|---|---|---|
| Ai chuyển | MassTransit (code) | RabbitMQ (cấu hình queue `x-dead-letter-exchange`) |
| Khi nào | Consumer ném exception, hết retry | Message bị reject không requeue, hết TTL, queue đầy |
| Thông tin lỗi | Header `MT-Fault-*` đầy đủ | Header `x-death` (lý do, số lần) |

Hai queue phụ khác nhau: `_error` = consumer **có nhận nhưng lỗi**; `_skipped` = **không consumer nào nhận** kiểu message đó (#64).

**Xử lý lại:** sửa nguyên nhân (SMTP sống lại, sửa dữ liệu) → **chuyển message** từ `_error` về `order-confirmed`. Giao diện RabbitMQ có mục **Move messages** khi bật plugin **shovel** (`rabbitmq_shovel`, `rabbitmq_shovel_management` — có sẵn trong image, mặc định tắt).

### D. Idempotent consumer — "kiểm tra rồi gửi" chưa đủ

Code #62 (`OrderConfirmationSender`):

```text
1. SELECT email_log WHERE order_id = X   → chưa có
2. gửi email
3. INSERT email_log (X)
```

Đúng khi các bản trùng tới **lần lượt**. Hai bản tới **cùng lúc** (MassTransit mặc định xử lý nhiều message song song trên một instance; hoặc hai instance): cả hai cùng qua bước 1 → **cùng gửi** → bản sau lỗi trùng khóa ở bước 3.

```mermaid
sequenceDiagram
    participant A as Bản 1
    participant DB as email_log
    participant B as Bản 2
    A->>DB: SELECT X → chưa có
    B->>DB: SELECT X → chưa có
    A->>A: gửi email
    B->>B: gửi email (TRÙNG)
    A->>DB: INSERT X ✓
    B->>DB: INSERT X ✗ trùng khóa
```

**Sửa: "giữ chỗ" trước khi gửi** — INSERT trong transaction, gửi, rồi commit:

```text
BEGIN
  INSERT email_log (X) ON CONFLICT DO NOTHING   → 1 dòng: mình giữ chỗ / 0 dòng: đã có người gửi
  (bản 2 cùng X: INSERT phải CHỜ khóa của bản 1 đến khi bản 1 commit hoặc rollback)
  gửi email
COMMIT                                          → gửi lỗi: không commit → rollback → dòng biến mất → lần thử sau gửi lại
```

```mermaid
sequenceDiagram
    participant A as Bản 1
    participant DB as email_log
    participant B as Bản 2
    A->>DB: BEGIN, INSERT X (giữ khóa)
    B->>DB: BEGIN, INSERT X … chờ khóa
    A->>A: gửi email
    A->>DB: COMMIT
    DB-->>B: trùng → 0 dòng
    B->>DB: ROLLBACK (đã gửi rồi, bỏ qua)
```

- Khóa chính / unique constraint trong DB là **người gác cổng** duy nhất đáng tin — kiểm tra trong code luôn có khe hở giữa "đọc" và "ghi".
- `ON CONFLICT DO NOTHING` thay vì bắt `DbUpdateException`: kết quả giống nhau, nhưng EF ghi log mức `fail` cho mỗi lần trùng (đã thử: 2 dòng `fail` / bản trùng) → log đầy lỗi giả.
- Đánh đổi: transaction mở trong lúc gửi SMTP (giữ một kết nối DB vài giây). Process sập **sau** khi gửi, **trước** commit → lần sau gửi lại → khách nhận 2 email (vẫn là at-least-once — trùng hiếm còn hơn mất).
- Khóa idempotent theo **nghiệp vụ** (`orderId`), không theo `MessageId`: hai lần publish cùng đơn là hai `MessageId` khác nhau.

---

## 3. Thực hành (→ README mục 3.E)

### A. Đã tạo sẵn

- `scripts/publish-order-confirmed.ps1`: phát tay `OrderConfirmedEvent` qua HTTP API của RabbitMQ — `-Count 5` (5 bản cùng `orderId`, khác `MessageId`), `-OrderId`, `-Email "khong-phai-email"`.
- `rabbitmq/enabled_plugins` + `compose.yaml` gắn vào `/etc/rabbitmq/enabled_plugins` → bật thêm `rabbitmq_shovel`, `rabbitmq_shovel_management` (mục **Move messages**).
- `TODO (bước N)`: `Program.cs` của Notification (2, 3), `OrderConfirmationSender.cs` (5).

### B. Chạy

Cả hệ thống bằng compose (như cuối #64): `docker compose up -d --build` — `rabbitmq` có thêm `volumes` (file plugin) nên compose tự tạo lại container; dữ liệu vẫn giữ nhờ volume + `hostname`. Sau mỗi lần sửa Notification: `docker compose up -d --build notification`. Xem log: `docker compose logs -f notification`. Giao diện RabbitMQ: http://localhost:15672.

### C. Các bước

**Bước 1 — Lỗi khi chưa có retry.** `docker compose stop mailpit` → `.\scripts\publish-order-confirmed.ps1` → xem log `notification` và queue `order-confirmed_error` (Get messages, *Nack message requeue true*, xem phần **headers**). Rồi `docker compose start mailpit`.

> **Đoán 1:** MassTransit thử lại mấy lần trước khi bỏ vào `_error`? Trong message ở `_error`, làm sao biết vì sao nó lỗi?

<details>
<summary>Đã thử</summary>

- **Không thử lại lần nào**: log `R-FAULT rabbitmq://rabbitmq/order-confirmed …` ngay sau lần đầu, message sang `order-confirmed_error`.
- Header: `MT-Fault-ExceptionType: System.Net.Sockets.SocketException`, `MT-Fault-Message: Resource temporarily unavailable` (container `mailpit` tắt → tên `mailpit` không phân giải được), `MT-Fault-ConsumerType`, `MT-Fault-StackTrace`, `MT-Reason: fault`. Payload giữ **nguyên** message gốc → xử lý lại được.
</details>

- **Bạn đoán:** không thử lại lần nào; message trong `_error` không cho biết vì sao lỗi.
- **Nhận xét:** đúng ý 1 (mặc định không retry). Sai ý 2: phần **body** đúng là chỉ có message gốc, nhưng MassTransit gắn lý do vào **header** — `MT-Fault-ExceptionType`, `MT-Fault-Message`, `MT-Fault-StackTrace`, `MT-Fault-ConsumerType`, `MT-Fault-InputAddress`, `MT-Fault-Timestamp`, `MT-Reason: fault`. Nhìn header là biết lỗi gì, ở consumer nào, lúc nào → quyết định sửa rồi chuyển lại hay bỏ.
- **Bạn chạy:** header `MT-Fault-StackTrace` đọc từ dưới lên: `OrderConfirmedConsumer.Consume` → `OrderConfirmationSender.SendAsync` (dòng 24) → `SmtpEmailSender.SendOrderConfirmedAsync` (dòng 50, `ConnectAsync`) → `MailKit … ConnectAsync` → `System.Net.Dns.GetHostEntryOrAddressesCore` — lỗi ở bước **phân giải tên** `mailpit` (container đã stop) — khớp bản thử.

**Bước 2 — Retry (tự viết).** `Program.cs` của Notification, `TODO (bước 2)`: đổi `x.AddConsumer<OrderConfirmedConsumer>();` thành

```csharp
x.AddConsumer<OrderConfirmedConsumer>(consumer => consumer.UseMessageRetry(retry =>
    retry.Intervals(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15))));
```

`docker compose up -d --build notification`. Thử hai lần:
1. `docker compose stop mailpit` → phát 1 message → **đợi ~8 giây** → `docker compose start mailpit`.
2. `docker compose stop mailpit` → phát 1 message → **để tắt luôn**, ghi giờ phát và giờ có `R-FAULT` → `docker compose start mailpit`.

> **Đoán 2:** Lần 1: email có tới không, `email_log` có dòng không? Lần 2: bao lâu sau khi phát thì message vào `_error` — khoảng 21 giây (1 + 5 + 15)?

<details>
<summary>Đã thử</summary>

- Lần 1: log `R-RETRY rabbitmq://rabbitmq/order-confirmed …` rồi `Email for order 44444444-… sent`, `consumed …, alreadySent False` — **tự khỏi**, không ai phải làm gì.
- Lần 2: phát 03:04:18 → `R-FAULT` 03:05:00 = **42 giây**, không phải 21: mỗi lần thử, SMTP mất ~5 giây mới báo lỗi (`Resource temporarily unavailable` — phân giải tên `mailpit` hết hạn), 4 lần × ~5 + 21 giây chờ. Header thêm `MT-Fault-RetryCount: 3`. `email_log` **không có** dòng (code bước 5 rollback — với code cũ cũng không có vì gửi lỗi trước khi INSERT).
</details>

- **Bạn đoán:** lần 1 email không tới nhưng `email_log` có dòng; lần 2 khoảng 21 giây.
- **Nhận xét:** sai cả hai. Lần 1: Mailpit bật lại **trong lúc** còn lượt retry (lần thử sau 5 hoặc 15 giây) → lần đó gửi được → **email tới** và **có dòng**. "Không tới nhưng có dòng" không thể xảy ra với code hiện tại: INSERT `email_log` nằm **sau** lệnh gửi — gửi lỗi thì exception bay ra trước khi tới INSERT. Lần 2: ~**42 giây**, không phải 21 — 21 giây chỉ là tổng thời gian **chờ giữa** các lần; mỗi lần thử còn mất ~5 giây mới báo lỗi (phân giải tên `mailpit` hết hạn), 4 lần × ~5 giây + 21 giây.
- **Code:** lần đầu `retry.Intervals(1, 5, 15)` — overload `params int[]` tính bằng **mili-giây** → 3 lần thử trong ~21 ms, Mailpit chưa kịp sống lại (message `91f23a51-…` vào `_error` với `RetryCount 3` gần như ngay); còn sót dòng `x.AddConsumer<OrderConfirmedConsumer>();` cũ → đăng ký consumer hai lần. Đã sửa: `Intervals(TimeSpan.FromSeconds(1), …(5), …(15))`, xóa dòng cũ.
- **Claude chạy giúp (sau khi sửa):** lần 1 — phát 03:34:53, Mailpit tắt, `R-RETRY` 03:34:58, bật Mailpit 03:35:02 → `sent to` + `consumed` 03:35:02, `email_log` có dòng, Mailpit 1 email. Lần 2 — phát 03:35:12, `R-RETRY` 03:35:17, `R-FAULT` 03:35:53 = **41 giây**, `MT-Fault-RetryCount 3`, `email_log` 0 dòng — khớp bản thử.

**Bước 3 — Lỗi không đáng thử lại.** `.\scripts\publish-order-confirmed.ps1 -Email "khong-phai-email"`.

> **Đoán 3:** Retry có giúp được không? Message vào `_error` sau bao lâu? Thêm `retry.Ignore<…>()` cho exception nào để nó vào `_error` ngay?

<details>
<summary>Đã thử</summary>

- Thử **3 lần vô ích** (~21 giây) rồi mới `R-FAULT`: `MailKit.Net.Smtp.SmtpCommandException: 5.1.3 The address is not a valid RFC 5321 address`, `MT-Fault-RetryCount: 3`.
- **Bẫy**: tưởng là `MimeKit.ParseException` (đọc địa chỉ sai) — nhưng MimeKit **chấp nhận** `khong-phai-email` (địa chỉ không có tên miền); chính máy chủ SMTP (Mailpit) mới từ chối ở lệnh `RCPT TO`. `Ignore<ParseException>()` → vẫn retry 3 lần.
- Sửa (tự viết): `retry.Ignore<SmtpCommandException>(ex => ex.ErrorCode == SmtpErrorCode.RecipientNotAccepted);` (+ `using MailKit.Net.Smtp;`) → phát lại → `R-FAULT` **ngay** (cùng giây), header **không có** `MT-Fault-RetryCount`.
</details>

- **Bạn đoán:** retry không giúp được; sau 3 lần thử, khoảng 21 giây thì vào `_error`.
- **Nhận xét:** đúng 2/3. Lần này đúng là ~21 giây (khác bước 2): Mailpit **đang chạy**, trả lời từ chối ngay → mỗi lần thử gần như tức thì, chỉ còn thời gian chờ 1 + 5 + 15. Thiếu ý 3 — exception nào: không phải `ParseException` (MimeKit chấp nhận `khong-phai-email`) mà `SmtpCommandException` với `ErrorCode == SmtpErrorCode.RecipientNotAccepted` (máy chủ SMTP từ chối ở `RCPT TO`, mã `5.1.3`). Lọc theo `ErrorCode` để vẫn retry các `SmtpCommandException` tạm thời (mã `4xx`, ví dụ hộp thư tạm đầy).
- **Code:** `retry.Intervals(TimeSpan…)` + `retry.Ignore<SmtpCommandException>(ex => ex.ErrorCode == SmtpErrorCode.RecipientNotAccepted)`, `using MailKit.Net.Smtp;` — đúng.
- **Bạn chạy:** trước khi sửa — `SmtpCommandException`, `RetryCount 3`. Sau khi sửa — `R-FAULT … OrderConfirmedConsumer(00:00:00.3981306)` (0,4 giây, không có `R-RETRY`), `SmtpCommandException: 5.1.3 …` ném từ `SmtpClient.SendState.OnRecipientNotAccepted`, header **không có** `MT-Fault-RetryCount` — khớp bản thử.

**Bước 4 — Nhận trùng cùng lúc (code cũ).** Giữ nguyên `OrderConfirmationSender` (kiểm tra rồi gửi) → `.\scripts\publish-order-confirmed.ps1 -Count 5` → đếm email trong Mailpit cho `orderId` đó. Chạy thêm 2 lần (mỗi lần `orderId` mới).

> **Đoán 4:** 5 bản cùng `orderId` gửi liền nhau → bao nhiêu email? Lần nào cũng như nhau không?

<details>
<summary>Đã thử</summary>

- Không retry (#64), **2** bản: **2 email**; bản sau lỗi `23505: duplicate key value violates unique constraint "PK_email_log"` → `_error`.
- Có retry (bước 2), **5** bản, ba lần chạy: **5 email**, **1**, **1**. Lần đầu (Notification vừa khởi động, mở kết nối DB / SMTP chậm) cả 5 bản cùng qua bước "kiểm tra"; các lần sau bản đầu gửi xong trước khi bản khác kiểm tra. Bản trùng khóa → retry → lần sau thấy `email_log` → `alreadySent True`.
- **Race phụ thuộc thời điểm** → test vài lần thấy "đúng" không có nghĩa là đúng.
</details>

- **Bạn đoán:** 5 email khác nhau, lần nào cũng thế.
- **Nhận xét:** đúng khả năng xấu nhất (đã thử: lần đầu 5 email), sai "lần nào cũng thế": kết quả **không cố định** (5 / 1 / 1). Trùng hay không tùy các bản có **cùng lúc** đi qua bước SELECT trước khi bản đầu kịp INSERT: process vừa khởi động (kết nối DB, SMTP chậm) → khe hở rộng → 5 email; process đã "ấm" (gửi tới Mailpit chỉ vài ms) → bản đầu xong trước → 1 email. Bản thua race lỗi trùng khóa → retry (bước 2) → lần sau thấy `email_log` → `alreadySent`. Chính vì lúc đúng lúc sai nên bug kiểu này khó phát hiện.
- **Bạn chạy:** ba lần `-Count 5` → **5 / 1 / 1** email — khớp bản thử.

**Bước 5 — Idempotent đồng thời (tự viết).** `OrderConfirmationSender.cs`, `TODO (bước 5)`: bỏ bước kiểm tra `AsNoTracking`, thay bằng

```csharp
await using var transaction = await db.Database.BeginTransactionAsync(ct);

var sentAt = time.GetUtcNow().UtcDateTime;
var inserted = await db.Database.ExecuteSqlAsync(
    $"INSERT INTO email_log (order_id, recipient, sent_at) VALUES ({request.OrderId}, {request.CustomerEmail}, {sentAt}) ON CONFLICT (order_id) DO NOTHING",
    ct);
if (inserted == 0)
{
    logger.LogInformation("Email for order {OrderId} has already been sent.", request.OrderId);
    return true;
}

await emailSender.SendOrderConfirmedAsync(request, ct);
await transaction.CommitAsync(ct);
```

(`ExecuteSqlAsync` với chuỗi nội suy `$"…"` → EF đổi `{…}` thành **tham số** SQL, không ghép chuỗi → không SQL injection.) Build lại → `-Count 5` vài lần.

> **Đoán 5:** Bao nhiêu email? Trong lúc bản 1 đang gửi email, bản 2 đang làm gì? Nếu SMTP lỗi ở bản 1 thì sao?

<details>
<summary>Đã thử</summary>

- 5 bản → **1 email**, log: 1 dòng `sent to`, 4 dòng `has already been sent`, 5 dòng `consumed` (4 dòng `alreadySent True`); **0** dòng `fail`.
- Bản 2 **chờ** ở câu INSERT (khóa của khóa chính đang bị bản 1 giữ, chưa commit) → bản 1 commit → bản 2 nhận 0 dòng.
- SMTP lỗi ở bản 1 → exception → không commit → `await using` rollback → dòng biến mất → bản 2 (đang chờ) INSERT được → bản 2 gửi; bản 1 retry thì thấy đã có → `alreadySent`. (Bước 2 lần 2: `email_log` không có dòng sau khi hết retry.)
- Bản đầu tiên bắt `DbUpdateException` (23505) thay vì `ON CONFLICT`: cũng 1 email, nhưng mỗi bản trùng sinh 2 dòng `fail: Microsoft.EntityFrameworkCore…` trong log.
</details>

- **Bạn đoán:** mỗi lần 1 email; bản 2 đợi trong lúc bản 1 chạy; bản 1 lỗi thì bản 2 gửi.
- **Nhận xét:** đúng cả ba. Bổ sung cho chính xác: bản 2 **đợi ở câu INSERT** (khóa của khóa chính `order_id` đang bị transaction của bản 1 giữ), không phải đợi "bản 1 chạy xong" nói chung; bản 1 lỗi → `await using` dispose transaction chưa commit → **rollback** → dòng `email_log` biến mất → INSERT của bản 2 thành công (1 dòng) → bản 2 gửi. Bản 1 sau đó retry → INSERT 0 dòng → `alreadySent`.
- **Code (bản đầu, Claude xem trước khi chạy):** đúng ý chính (transaction → `INSERT … ON CONFLICT DO NOTHING` → 0 dòng thì dừng → gửi → commit). Lỗi: (1) thiếu cột `sent_at` — cột `NOT NULL`, không có default → mọi INSERT lỗi `23502` (null value in column "sent_at") → retry 3 lần → `_error`, không email nào gửi được; cảnh báo `CS9113: Parameter 'time' is unread` là dấu hiệu; (2) cuối hàm `return true` — vừa gửi phải là `false` (`alreadySent`); (3) `ExecuteSqlAsync` thiếu `ct`; (4) `using` → nên `await using` (dispose transaction là thao tác bất đồng bộ — rollback qua mạng).
- **Bạn chạy (sau khi sửa):** 3 lần `-Count 5` (`159165f3`, `2f51d1e1`, `3a3d6927`) → mỗi lần **1 email**; log mỗi đơn 1 dòng `sent to`, 4 dòng `has already been sent`, **0** dòng `fail` — khớp bản thử.

**Bước 6 — Xử lý lại message trong `_error`.** Mailpit đang chạy. Trong `_error` lúc này có cả message lỗi do SMTP tắt (bước 1, 2) lẫn message địa chỉ sai (bước 3). Trang queue `order-confirmed_error` → **Move messages** → *Destination queue* `order-confirmed` → **Move messages**.

> **Đoán 6:** Sau khi chuyển: message nào được xử lý, message nào quay lại `_error`? Nếu trong `_error` có message của một đơn **đã gửi email** thì có bị gửi lại không?

<details>
<summary>Đã thử</summary>

- Message lỗi do SMTP tắt (`55555555-…`) → `consumed`, email tới. Message trùng đã từng gửi (`11111111-…`, lỗi trùng khóa khi chưa có retry) → `alreadySent True` — **không** gửi lại nhờ `email_log`.
- Message địa chỉ sai → `R-FAULT` → **quay lại `_error`**. Một message bị chuyển **hai lần** (`R-FAULT` hai lần cùng `MessageId`): shovel chuyển "số message lúc bắt đầu" (*src-delete-after: queue-length*), message hỏng quay lại `_error` nhanh tới mức bị chuyển lần nữa.
- → Chỉ chuyển khi **đã sửa nguyên nhân**; message hỏng vĩnh viễn thì xem header, xử lý tay / xóa (*Purge*), không chuyển vòng vòng.
</details>

- **Bạn chạy:** Move messages 5 message trong `_error` → 3 message lỗi do SMTP tắt (`f1790901` bước 1, `91f23a51` lần chạy `Intervals(1, 5, 15)` mili-giây, `aaaa0002` bước 2) → `sent to`, `alreadySent False`, email tới; 2 message địa chỉ sai (`34d71193` trước khi có `Ignore`, `890dae57` sau) → `R-FAULT` ngay (~0,045 giây, không retry nhờ `Ignore`) → **quay lại `_error`** (còn 2). Lần này mỗi message chỉ chuyển một lần (shovel đã xong trước khi chúng quay lại). Không có message của đơn đã gửi trong `_error` (các bản trùng ở bước 4 đã được retry xử lý thành `alreadySent`) — trường hợp đó chỉ thấy trên bản sao — khớp bản thử.

**Kết quả buổi:** consumer tự thử lại lỗi tạm thời (1 / 5 / 15 giây), bỏ qua thử lại khi lỗi do chính message, hết lượt thì vào `_error` kèm lý do; chuyển `_error` về xử lý lại được; 5 bản trùng cùng lúc → 1 email.

---

## 4. Bẫy thường gặp (→ README mục 4, phần buổi 65)

### A. Mặc định không retry
Không `UseMessageRetry` → lỗi chập chờn một lần là vào `_error`, phải xử lý tay.

### B. Retry mọi thứ
Lỗi do chính message (địa chỉ sai, dữ liệu sai) retry bao nhiêu cũng hỏng, chỉ làm chậm và giữ slot xử lý. `Ignore<T>(điều kiện)` cho lỗi vĩnh viễn.

### C. Đoán sai exception
Địa chỉ `khong-phai-email` không làm MimeKit ném `ParseException` — SMTP mới từ chối (`SmtpCommandException`, `RecipientNotAccepted`). Phát thử message lỗi thật, đọc `MT-Fault-ExceptionType` rồi mới viết `Ignore`.

### D. Thời gian retry ≠ tổng khoảng chờ
1 + 5 + 15 = 21 giây nhưng thực tế 42 giây: thời gian **mỗi lần thử thất bại** (timeout kết nối) cộng thêm.

### E. "Kiểm tra rồi ghi" không idempotent khi chạy song song
Hai bản cùng qua bước kiểm tra. Để **DB chặn** (khóa chính / unique) và ghi **trước** việc có tác dụng phụ, trong transaction.

### F. Test race vài lần thấy đúng
Race phụ thuộc thời điểm (đã thử: 5 email lần đầu, 1 email hai lần sau). Phải hiểu vì sao đúng, không chỉ nhìn kết quả.

### G. Bắt `DbUpdateException` cho trùng khóa
Chạy đúng nhưng EF ghi log `fail` cho mỗi lần — dùng `ON CONFLICT DO NOTHING`.

### H. Chuyển `_error` về khi chưa sửa nguyên nhân
Message quay lại `_error` (có khi chuyển hai lần). Sửa trước, chuyển sau; message hỏng vĩnh viễn thì xử lý riêng.

### I. Plugin bật bằng `rabbitmq-plugins enable` trong container
Ghi vào `/etc/rabbitmq/enabled_plugins` **trong container** — tạo lại container là mất. Gắn file từ repo vào (`volumes`).

---

## 5. Câu hỏi tự kiểm tra (→ README mục 5, câu 10–12)

**Câu hỏi 10:** Vì sao RabbitMQ chỉ đảm bảo "ít nhất một lần"? Kể ba tình huống làm consumer nhận trùng. Idempotent nên dựa vào `MessageId` hay `orderId`, vì sao?

- **Bạn trả lời:** RabbitMQ chỉ đảm bảo ít nhất một lần, không đảm bảo không gửi nhiều lần; ba tình huống: gửi email xong, process sập trước ack — mất kết nối tới RabbitMQ đúng lúc ack — bên phát publish hai lần; dựa vào `orderId`.
- **Nhận xét:** ba tình huống và `orderId` đúng. Câu "vì sao" mới nhắc lại định nghĩa, chưa giải thích; `orderId` thiếu lý do.
- **Đáp án đầy đủ:**
  - RabbitMQ chỉ xóa message khi nhận **ack**. Xử lý (gửi email, ghi DB) và ack là **hai việc riêng**, không thể làm nguyên tử cùng nhau — đứt ở giữa thì RabbitMQ không biết consumer đã làm xong chưa. Nó chọn **giao lại** (có thể trùng) thay vì xóa (có thể mất) → at-least-once. Exactly-once giữa các hệ thống khác nhau (RabbitMQ, SMTP, PostgreSQL) không có; thay bằng at-least-once + consumer idempotent.
  - Tình huống trùng: process sập sau khi xử lý, trước ack; mất kết nối đúng lúc ack; bên phát publish lại (retry khi chưa nhận publisher confirm, thao tác tay); chuyển message từ `_error` về xử lý lại.
  - Dựa vào **`orderId`** (khóa nghiệp vụ): hai lần publish cùng đơn là hai message **khác `MessageId`** (bước 4: 5 bản, 5 `MessageId`) → chặn theo `MessageId` vẫn gửi 5 email. "Một đơn một email xác nhận" là quy tắc nghiệp vụ → khóa theo đơn. `MessageId` chỉ chặn được đúng một message bị giao lại.

**Câu hỏi 11:** Lỗi nào nên retry, lỗi nào không? `UseMessageRetry` khác redelivery thế nào? Hết retry thì message đi đâu, xử lý lại bằng cách nào?

- **Bạn trả lời:** lỗi tạm thời nên retry, lỗi vĩnh viễn thì không; hết retry vào `_error`; xử lý lại bằng Move messages; `UseMessageRetry` chạy trong bộ nhớ.
- **Nhận xét:** đúng cả bốn ý nhưng còn ngắn: thiếu ví dụ từng loại lỗi, thiếu vế "redelivery là gì" để so sánh, thiếu điều kiện trước khi chuyển lại.
- **Đáp án đầy đủ:**
  - **Nên retry — lỗi tạm thời:** SMTP / DB / mạng chập chờn, timeout, `SocketException` (bước 2: Mailpit sống lại → tự khỏi). **Không retry — lỗi do chính message:** địa chỉ bị SMTP từ chối (`5.1.3`, bước 3), dữ liệu sai, JSON hỏng → `Ignore<T>(điều kiện)` → `_error` ngay.
  - **`UseMessageRetry`:** thử lại **trong bộ nhớ**, message vẫn bị giữ (chưa ack), cách nhau vài giây (1 / 5 / 15) → hợp với lỗi ngắn; process sập thì mất các lần thử còn lại. **Redelivery:** trả message **về RabbitMQ** kèm hẹn giờ giao lại sau vài phút / giờ → không giữ slot xử lý, sống qua khởi động lại, hợp với lỗi kéo dài (SMTP chết 30 phút); với RabbitMQ cần plugin delayed message exchange. Hay dùng cả hai: retry ngắn trong bộ nhớ, hết thì redelivery, hết nữa mới `_error`.
  - **Hết retry:** message sang `order-confirmed_error` kèm header `MT-Fault-*` (loại lỗi, lời nhắn, stack trace, `RetryCount`); MassTransit đồng thời publish `Fault<OrderConfirmedEvent>`.
  - **Xử lý lại:** đọc header → **sửa nguyên nhân trước** → Move messages (plugin shovel) về `order-confirmed`. Lỗi vĩnh viễn chuyển về sẽ quay lại `_error` (bước 6) → sửa dữ liệu / xóa (Purge). Consumer idempotent nên chuyển lại message đã xử lý cũng không gửi trùng.

**Câu hỏi 12:** Vì sao "SELECT kiểm tra → gửi → INSERT" vẫn gửi trùng? Cách "giữ chỗ trước" (`INSERT … ON CONFLICT DO NOTHING` trong transaction) chặn được thế nào, và còn trường hợp nào gửi trùng?

- **Bạn trả lời:** "SELECT kiểm tra" vẫn trùng vì hai bản đồng thời cùng SELECT đều không thấy, rồi cùng gửi, khi INSERT thì một bản vào trước; cách kia thì một bản SELECT sẽ khóa lại, đợi xong mới tiếp tục.
- **Nhận xét:** ý 1 đúng. Ý 2 đúng tinh thần ("bản sau phải đợi") nhưng sai chỗ: **không có SELECT** nào khóa — chính câu **INSERT** giữ khóa trên giá trị khóa chính `order_id` (transaction chưa commit), bản sau **chờ ở câu INSERT** của nó. Thiếu ý 3.
- **Đáp án đầy đủ:**
  - **Vì sao trùng:** SELECT chỉ là **đọc**, không giữ gì — giữa "đọc thấy chưa có" và "ghi" có khe hở; hai bản cùng lọt khe → cùng gửi; khóa chính chỉ chặn được câu INSERT, **sau khi** email đã đi (bước 4: 5 / 1 / 1 email).
  - **Giữ chỗ trước:** `BEGIN` → `INSERT … ON CONFLICT DO NOTHING` (bản đầu chèn được, giữ khóa trên `order_id`) → bản sau INSERT cùng `order_id` phải **chờ** → bản đầu gửi xong `COMMIT` → bản sau gặp trùng → **0 dòng** → dừng, không gửi. Bản đầu gửi lỗi → không commit → **rollback** → dòng biến mất → bản sau chèn được → bản sau gửi. DB (khóa chính) là người gác cổng, và chặn **trước** việc có tác dụng phụ (gửi email).
  - **Vẫn có thể trùng:** email đã gửi nhưng transaction **không commit được** — process sập / mất kết nối DB / `CommitAsync` lỗi **sau** khi gửi, **trước** khi commit → rollback → dòng biến mất → message giao lại → gửi lần hai. Không tránh được vì SMTP và PostgreSQL không chung transaction; chấp nhận "trùng hiếm còn hơn mất" (at-least-once). Muốn hết hẳn thì bên nhận (máy chủ email) phải tự chống trùng, ví dụ theo `Message-ID` của email.

---

## 6. Checklist (→ README mục 6)

- [x] **Buổi 65:** ⭐ Messaging tin cậy: retry, dead-letter queue, idempotent consumer, at-least-once delivery
