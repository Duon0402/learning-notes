# Nháp buổi 64: RabbitMQ + MassTransit — TicketHub publish, Notification consume

> Kế hoạch TECH: buổi #64 (⭐ 🔴 Bắt buộc, 150′) · Kết quả cần có: **Service A publish event, service B consume, chạy trong docker-compose**.
>
> Làm trên **TicketHub**: thêm cách thứ ba để báo Notification — `Notification:Transport = Bus`. Đơn xác nhận → TicketHub **publish** `OrderConfirmedEvent` lên RabbitMQ → Notification **consume** → gửi email. Hai cách cũ (`Http`, `Grpc` qua job Hangfire) giữ nguyên để so sánh. Package: `MassTransit.RabbitMQ` 8.5.12 (bản v8 cuối, mã nguồn mở — v9 chuyển sang license thương mại), image `rabbitmq:4.4.1-management-alpine`. Mọi kết quả "đã thử" chạy trên bản sao TicketHub + stack compose riêng (`lab64`), ngày 02/12/2026.

---

## 1. Mục tiêu (→ README mục 1)

- Hiểu **message broker**: producer, exchange, queue, binding, consumer, ack — và vì sao nó tách hai service **theo thời gian**.
- Dùng **MassTransit**: `Publish` (event) vs `Send` (command), consumer, topology MassTransit tự tạo trên RabbitMQ.
- Thấy tận mắt: Notification tắt → message **chờ trong queue**; RabbitMQ tắt → **request treo, event mất** (→ Outbox #68).
- Phân biệt **competing consumers** (nhiều instance chia nhau một queue) và **fan-out** (mỗi bên nhận một bản).
- Hợp đồng message: MassTransit khớp theo **namespace + tên lớp** — lệch là mất im lặng.

---

## 2. Bản chất (→ README mục 2.N–T)

### A. Từ gọi trực tiếp sang message

| | #62 REST / #63 gRPC (qua job Hangfire) | #64 RabbitMQ |
|---|---|---|
| TicketHub biết gì về Notification | Địa chỉ (`notification:8080` / `:8081`), hàm cần gọi | **Không biết** — chỉ báo "đơn đã xác nhận" |
| Notification tắt | Job lỗi, Hangfire **thử lại** theo lịch (40 giây, 1 phút…) | Message **nằm chờ trong queue**, Notification bật lên là nhận ngay |
| Ai giữ việc chưa làm | Bảng job của Hangfire (PostgreSQL của TicketHub) | **Queue** trong RabbitMQ |
| Thêm bên nhận thứ hai (Analytics…) | Sửa TicketHub, thêm lời gọi | Bên mới tự **subscribe**, TicketHub không đổi |
| Hỏng ở giữa | Notification hỏng | **Broker** hỏng (thêm một thành phần phải vận hành) |

Ý chính: gọi trực tiếp (kể cả qua job) vẫn **dính nhau theo thời gian** — bên gọi phải lo bên kia sống hay chết. Broker nhận message thay, giữ hộ, giao lại sau → bên phát và bên nhận **không cần cùng sống một lúc**.

### B. RabbitMQ: các thành phần

```mermaid
flowchart LR
    P[Producer<br/>TicketHub] -- publish --> X{{Exchange}}
    X -- binding --> Q1[(Queue A)]
    X -- binding --> Q2[(Queue B)]
    Q1 -- deliver --> C1[Consumer A]
    Q2 -- deliver --> C2[Consumer B]
    C1 -. ack .-> Q1
```

| Thành phần | Vai trò |
|---|---|
| **Producer** | Gửi message — luôn gửi vào **exchange**, không gửi thẳng vào queue |
| **Exchange** | "Bưu cục": nhận message, **chép** sang các queue đã bind theo luật của loại exchange |
| **Binding** | Dây nối exchange → queue (hoặc exchange → exchange) |
| **Queue** | Nơi message **nằm chờ** đến khi consumer nhận |
| **Consumer** | Lấy message từ queue, xử lý xong thì **ack** → RabbitMQ xóa message |

Loại exchange: **fanout** (chép cho mọi queue đã bind — MassTransit dùng loại này), **direct** (theo routing key khớp đúng), **topic** (routing key theo mẫu `order.*`).

- Exchange **không lưu** message: không có binding nào → message **bị bỏ**, không lỗi.
- **Durable** queue + message **persistent** (`delivery_mode: 2`) → RabbitMQ khởi động lại vẫn còn.
- Cổng: **5672** = AMQP (ứng dụng kết nối), **15672** = giao diện quản lý (image `-management`).

### C. MassTransit

Thư viện bọc RabbitMQ (cũng chạy được trên Azure Service Bus, Amazon SQS…): tự tạo exchange / queue, chuyển object ↔ JSON, tạo scope DI cho mỗi message, xử lý lỗi.

| | `Publish` | `Send` |
|---|---|---|
| Ý nghĩa | **Event** — "đã xảy ra" (`OrderConfirmed`) | **Command** — "hãy làm" (`SendEmail`) |
| Bên nhận | 0, 1 hay nhiều — bên phát **không biết** | Đúng **một** địa chỉ queue, bên gửi phải biết |
| Đích | Exchange theo **kiểu message** | Queue cụ thể (`queue:order-confirmed`) |

TicketHub dùng **Publish**: báo sự kiện, ai quan tâm thì tự nhận.

**Topology MassTransit tự tạo** (đã thử — xem ở tab Exchanges / Queues):

```mermaid
flowchart LR
    T[TicketHub<br/>Publish] --> E1{{"TicketHub.Contracts:OrderConfirmedEvent<br/>(fanout)"}}
    E1 --> E2{{"order-confirmed<br/>(fanout)"}}
    E2 --> Q[("order-confirmed<br/>(queue)")]
    Q --> C[OrderConfirmedConsumer<br/>Notification]
```

- Exchange **theo kiểu message**: tên = `namespace:TênLớp`. Do **bên phát** tạo khi publish lần đầu và do **bên nhận** tạo khi khởi động.
- Mỗi **consumer endpoint** = một exchange + một queue cùng tên (`SetKebabCaseEndpointNameFormatter`: `OrderConfirmedConsumer` → `order-confirmed`).
- `ConfigureEndpoints(context)` tạo queue cho mọi consumer đã `AddConsumer` và bind exchange của message vào.
- Hai queue phụ MassTransit tự tạo khi cần: `order-confirmed_error` (consumer ném exception) và `order-confirmed_skipped` (message tới queue nhưng không consumer nào nhận kiểu đó).

**Envelope** — thứ thật sự nằm trong queue (đã thử, 1231 byte cho một đơn một hạng vé):

```json
{
  "messageId": "01000000-64e3-86ae-ab27-08df5057da85",
  "conversationId": "…",
  "sourceAddress": "rabbitmq://rabbitmq/…_TicketHubApi_bus_…?temporary=true",
  "destinationAddress": "rabbitmq://rabbitmq/TicketHub.Contracts:OrderConfirmedEvent",
  "messageType": ["urn:message:TicketHub.Contracts:OrderConfirmedEvent"],
  "message": { "orderId": "01a2361d-…", "customerEmail": "…", "eventTitle": "LAB64 Concert", "total": "1000000.00", "items": [ … ] },
  "sentTime": "2026-12-02T09:37:16.8469799Z",
  "host": { "machineName": "…", "processName": "TicketHub.Api", "massTransitVersion": "8.5.12.0", … }
}
```

`messageType` là thứ Notification dùng để chọn consumer. `decimal` ghi thành **chuỗi** (`"1000000.00"`) để không mất độ chính xác.

### D. Consumer, ack và lỗi

- MassTransit nhận message → tạo **scope DI mới** → khởi tạo consumer (inject `OrderConfirmationSender`, `DbContext`… như controller) → gọi `Consume`.
- `Consume` xong không lỗi → **ack** → RabbitMQ xóa message.
- `Consume` ném exception → mặc định **không thử lại**, message chuyển sang `order-confirmed_error` (đã thử: SMTP chết → `R-FAULT`, 1 message trong `_error`). Retry, redelivery, dead-letter → **#65**.
- RabbitMQ giao **ít nhất một lần** (at-least-once): consumer xử lý xong nhưng chết trước khi ack → message được giao lại → consumer phải **idempotent** (Notification đã có `email_log` theo `orderId` từ #62).

### E. Hợp đồng message

MassTransit nhận diện message bằng **`urn:message:<namespace>:<TênLớp>`** — không phải hình dạng JSON.

| Cách chia sẻ | Ưu | Nhược |
|---|---|---|
| **Mỗi bên một bản, cùng namespace** (đang dùng) | Notification vẫn build độc lập (build context riêng, không reference TicketHub) | Giữ khớp bằng tay — lệch namespace / tên lớp là mất message |
| Project / gói NuGet `Contracts` dùng chung | Khớp tuyệt đối, sai là lỗi biên dịch | Hai service dính nhau qua một gói, phải phát hành phiên bản |
| `[MessageUrn("order-confirmed")]` trên lớp | Tên cố định, đổi namespace thoải mái | Thêm attribute ở cả hai bên *(không chạy thử)* |

Thêm trường mới vào message → bên cũ bỏ qua trường lạ (JSON) → **tương thích**; đổi tên / bỏ trường → bên nhận được giá trị mặc định, không lỗi.

### F. Competing consumers và fan-out

```mermaid
flowchart LR
    subgraph Competing["Competing consumers — cùng queue"]
        Q1[("order-confirmed")] --> N1[Notification #1]
        Q1 --> N2[Notification #2]
    end
    subgraph Fanout["Fan-out — mỗi queue một bản"]
        X{{"TicketHub.Contracts:OrderConfirmedEvent"}} --> QA[("order-confirmed")]
        X --> QB[("audit")]
    end
```

- **Nhiều instance cùng một service** → cùng tên queue → RabbitMQ **chia lần lượt** (round-robin): mỗi message chỉ một instance nhận. Đây là cách scale consumer (đã thử: 2 instance, 4 đơn → 2 / 2).
- **Service khác nhau** → queue khác tên, cùng bind vào exchange của message → **mỗi queue một bản** (đã thử: thêm queue `audit` bằng tay → 1 bản trong `audit`, Notification vẫn nhận đủ).

### G. Còn hở (để dành cho các buổi sau)

| Tình huống (đã thử) | Hậu quả | Sửa ở |
|---|---|---|
| RabbitMQ tắt lúc thanh toán | `Publish` **chờ kết nối mãi** → request treo (đến khi client bỏ: 499 sau 198 giây); đơn đã `Confirmed`, **event mất hẳn** | **#68 Outbox**: lưu event cùng transaction với đơn, gửi sau |
| Consumer ném exception | Thẳng vào `_error`, không thử lại | **#65** retry + DLQ |
| Publish trước khi Notification từng khởi động (broker mới) | Exchange không có binding → **message bị bỏ** | Khởi động consumer trước / tạo topology khi deploy |

---

## 3. Thực hành (→ README mục 3.D)

### A. Đã tạo sẵn

- **Cả hai project**: package `MassTransit.RabbitMQ` 8.5.12; hợp đồng `OrderConfirmedEvent` (+ `OrderConfirmedEventLine`), **namespace `TicketHub.Contracts`** — TicketHub: `Notifications/OrderConfirmedEvent.cs`, Notification: `Messaging/OrderConfirmedEvent.cs`.
- **TicketHub**: `Program.cs` — `Transport == "Bus"` → `AddMassTransit(... UsingRabbitMq ...)` + `OrderConfirmedBusHandler` thay `OrderConfirmedHandler` (job Hangfire); `NotificationOptions.Transport` ghi chú thêm `Bus`; `appsettings.Development.json`: `ConnectionStrings:RabbitMq = amqp://guest:guest@localhost:5672`, `Transport = Bus`; khung `Notifications/OrderConfirmedBusHandler.cs`.
- **Notification**: `appsettings.Development.json`: `ConnectionStrings:RabbitMq`; khung `Messaging/OrderConfirmedConsumer.cs`.
- **Test**: `TicketHubApiFactory` đặt `Notification:Transport = Http` → test vẫn đi job Hangfire + `FakeNotificationClient`, không cần RabbitMQ.
- `TODO (bước N)`: `OrderConfirmedConsumer.cs` + `Program.cs` của Notification (2), `OrderConfirmedBusHandler.cs` (3), `compose.yaml` (1, 7).

### B. Các bước

**Bước 1 — RabbitMQ trong compose (tự viết).** Thêm service vào `compose.yaml` (trước `notification`) và volume ở cuối file:

```yaml
  rabbitmq:
    image: rabbitmq:4.4.1-management-alpine
    hostname: rabbitmq
    ports:
      - "5672:5672"   # AMQP
      - "15672:15672" # giao diện quản lý
    volumes:
      - rabbitmqdata:/var/lib/rabbitmq
    healthcheck:
      test: ["CMD", "rabbitmq-diagnostics", "-q", "ping"]
      interval: 5s
      timeout: 5s
      retries: 10
      start_period: 10s
```

```yaml
  rabbitmqdata:
    name: tickethub-rabbitmqdata
```

```powershell
docker compose up -d rabbitmq
docker compose ps rabbitmq     # (healthy)
```

Mở http://localhost:15672 (guest / guest — image cho phép `guest` đăng nhập từ ngoài container: `loopback_users.guest = false`; chỉ dùng cho máy dev). Tab **Exchanges**: chỉ có các exchange mặc định `amq.*`. Tab **Queues**: trống.

> **Đoán 1:** Dòng `hostname: rabbitmq` để làm gì? Bỏ nó đi rồi `docker compose up -d --force-recreate rabbitmq` (volume vẫn giữ) thì các queue đã tạo còn không?

<details>
<summary>Đã thử</summary>

- RabbitMQ lưu dữ liệu theo **tên node** `rabbit@<hostname>` (thư mục `/var/lib/rabbitmq/mnesia/rabbit@<hostname>`). Không đặt `hostname` → hostname = **ID container**, đổi mỗi lần tạo lại container.
- Bỏ `hostname`, tạo lại: hostname `8409e233481f`, **không còn queue nào**; trong volume có cả `rabbit@rabbitmq` (cũ) và `rabbit@8409e233481f` (mới). Đặt lại `hostname: rabbitmq`, tạo lại → queue và message chờ **quay lại đủ**.
- Có `hostname`: `docker compose rm -sf rabbitmq` rồi `up` → message đang chờ vẫn còn (`order-confirmed 1`).
</details>

- **Bạn đoán:** RabbitMQ lưu theo tên node; không đặt `hostname` thì hostname đổi mỗi lần tạo container mới; đặt vào thì message cũ vẫn còn.
- **Code (compose):** service `rabbitmq` + volume `tickethub-rabbitmqdata` đúng; container `healthy`, node `rabbit@rabbitmq`, RabbitMQ 4.4.1.
- **Nhận xét:** đúng. Bổ sung: bỏ `hostname` thì dữ liệu **không bị xóa** — vẫn nằm trong volume ở thư mục `rabbit@<hostname cũ>`, chỉ là node mới không nhìn thấy (queue "biến mất"); đặt lại đúng hostname cũ là thấy lại. Không đặt `hostname` ngay từ đầu thì hostname cũ là ID container ngẫu nhiên → coi như mất.

**Bước 2 — Notification: consumer (tự viết).**

1. `Messaging/OrderConfirmedConsumer.cs`, `TODO (bước 2)`: map `context.Message` → `OrderConfirmedRequest`, `await sender.SendAsync(order, context.CancellationToken)`, log `OrderId`, `context.MessageId`, `alreadySent`.
2. `Program.cs`, `TODO (bước 2)`:

```csharp
builder.Services.AddMassTransit(x =>
{
    x.SetKebabCaseEndpointNameFormatter();
    x.AddConsumer<OrderConfirmedConsumer>();

    x.UsingRabbitMq((context, cfg) =>
    {
        cfg.Host(new Uri(builder.Configuration.GetConnectionString("RabbitMq")
            ?? throw new InvalidOperationException("Connection string 'RabbitMq' is missing")));
        cfg.ConfigureEndpoints(context);
    });
});
```

Chạy Notification (VS hoặc `dotnet run`, profile `http`; container `notification` của compose phải **tắt**: `docker compose stop notification`). Log có `Bus started: rabbitmq://localhost/`.

> **Đoán 2:** Sau khi Notification khởi động, tab Exchanges / Queues của RabbitMQ có thêm gì? Chúng nối với nhau thế nào (xem tab **Bindings** trong trang chi tiết exchange)?

<details>
<summary>Đã thử</summary>

```text
Exchanges: TicketHub.Contracts:OrderConfirmedEvent   fanout
           order-confirmed                           fanout
Queues:    order-confirmed   messages 0   consumers 1
Bindings:  TicketHub.Contracts:OrderConfirmedEvent → order-confirmed (exchange)
           order-confirmed → order-confirmed (queue)
```

Exchange theo **kiểu message** → exchange của **endpoint** → **queue**. TicketHub chưa chạy mà exchange của message đã có — do **bên nhận** tạo (`ConfigureEndpoints`). Mục 2.C.
</details>

- **Code:** consumer map `context.Message` → `OrderConfirmedRequest`, `SendAsync(..., context.CancellationToken)`, log `OrderId` / `MessageId` / `alreadySent`; `Program.cs` đăng ký `AddMassTransit` (kebab-case, `AddConsumer`, `UsingRabbitMq` + `ConfigureEndpoints`) — đúng, build 0 lỗi.
- **Bạn đoán:** thêm `order-confirmed` ở cả Exchanges và Queues.
- **Nhận xét:** đúng một phần. Còn exchange thứ hai **`TicketHub.Contracts:OrderConfirmedEvent`** (theo kiểu message) và chuỗi nối: exchange của message → exchange `order-confirmed` → queue `order-confirmed`. Exchange theo kiểu message là chỗ TicketHub publish vào — tên của nó là lý do namespace quan trọng (bước 6).
- **Bạn chạy:** 2 exchange fanout (`TicketHub.Contracts:OrderConfirmedEvent`, `order-confirmed`), queue `order-confirmed` consumers 1, binding exchange → exchange → queue — khớp bản thử. Thêm binding mặc định `"" → order-confirmed` (exchange mặc định của RabbitMQ, mọi queue đều có).

**Bước 3 — TicketHub: publish (tự viết).** `Notifications/OrderConfirmedBusHandler.cs`, `TODO (bước 3)`: tạo `OrderConfirmedEvent` từ `integrationEvent` + `eventTitle`, rồi `await publishEndpoint.Publish(message, cancellationToken)`.

Chạy TicketHub (VS, 5200 — `Transport = Bus` đã đặt sẵn; container `api` của compose phải **tắt**: `docker compose stop api`) + Identity + FakeGateway → giữ vé, thanh toán (`TicketHub.Api.http`) → Mailpit.

> **Đoán 3:** Request thanh toán trả 200 **trước** hay **sau** khi Notification gửi xong email? Log của TicketHub có dòng nào về Hangfire / job không?

<details>
<summary>Đã thử</summary>

- **Trước**: `Publish` xong khi **RabbitMQ xác nhận đã nhận** message (publisher confirm) — không chờ consumer. `POST …/pay responded 200 in 34.6 ms`; email tới Mailpit ngay sau đó.
- Không còn job Hangfire nào: `Transport = Bus` đăng ký `OrderConfirmedBusHandler` **thay** `OrderConfirmedHandler`.
- Log Notification: `OrderConfirmedEvent 01a2361d-… consumed (MessageId 01000000-64e3-…), alreadySent False`.
</details>

- **Code:** tạo `OrderConfirmedEvent` (items → `OrderConfirmedEventLine`) rồi `await publishEndpoint.Publish(message, cancellationToken)` — đúng, build 0 lỗi. `.ToList().AsReadOnly()` thừa: `List<T>` đã là `IReadOnlyList<T>`, `.ToList()` là đủ.
- **Bạn đoán:** thanh toán báo thành công trước khi gửi message.
- **Nhận xét:** đúng hướng, nhưng thứ tự cần chính xác: message **đã gửi** lên RabbitMQ (`Publish` chờ RabbitMQ xác nhận) **rồi** mới trả 200 — cái xảy ra *sau* là Notification **nhận** message và gửi email. Nếu trả 200 trước khi gửi message thì RabbitMQ tắt sẽ không làm request treo (bước 5). Thiếu ý thứ hai: không còn job Hangfire nào.
- **Bạn chạy:** lần đầu `An error occurred while sending the request` — `.http` còn `@host = http://localhost:5280` (container `api` vừa stop) → đổi sang 5200. Sau đó: log `Handling OrderConfirmed with OrderConfirmedBusHandler`, `pay` 200 (802 ms — lần publish đầu mở kênh tới RabbitMQ + gọi FakeGateway), exchange `publish_in 1 / publish_out 1`, Mailpit có email; không có dòng Hangfire nào — khớp bản thử.

**Bước 4 — Notification tắt.** Tắt Notification → thanh toán một đơn mới → xem queue `order-confirmed` (cột **Ready**). Trong trang queue → **Get messages** (Ack mode: *Nack message requeue true*) → **Get Message(s)** để xem nội dung. Rồi bật lại Notification.

> **Đoán 4:** Thanh toán có lỗi không? Message nằm ở đâu, trông thế nào? Bật lại Notification thì sao — so với #62 (job Hangfire thử lại sau 40 giây, 1 phút…)?

<details>
<summary>Đã thử</summary>

- Thanh toán **200** bình thường. Queue `order-confirmed`: Ready **1**, Consumers **0**.
- Get messages: `content_type: application/vnd.masstransit+json`, `delivery_mode: 2` (persistent), payload **1231 byte** — envelope ở mục 2.C (`messageType: urn:message:TicketHub.Contracts:OrderConfirmedEvent`, `total: "1000000.00"`).
- Bật lại → Notification nhận **ngay khi kết nối** (vài giây), không chờ lịch retry. Ready về **0**, email tới Mailpit.
- Khác #62: không ai "thử lại" — message chỉ **nằm chờ**; consumer sống lại thì RabbitMQ giao.
</details>

- **Bạn đoán:** thanh toán không lỗi, message nằm lại ở queue và được gửi sau.
- **Nhận xét:** đúng ý chính. Thiếu hai chi tiết: (1) "gửi sau" là **ngay khi Notification kết nối lại** (vài giây) — không có lịch retry như Hangfire, không ai thử lại; RabbitMQ chủ động **đẩy** message cho consumer vừa đăng ký. (2) Message trông thế nào: không chỉ dữ liệu đơn mà là **envelope** MassTransit (~1,2 KB: `messageId`, `messageType: urn:message:TicketHub.Contracts:OrderConfirmedEvent`, `message`, `host`…), `delivery_mode: 2` (persistent).
- **Bạn chạy:** đơn `01a239b4-…` — Mailpit nhận email sau khi bật lại Notification; thống kê queue `publish 2`, `deliver_get 3`, `redeliver 1`, `ack 2`, Ready 0 — lần **Get messages** (nack + requeue) tính là một lần giao, message quay lại queue nên lần giao sau cho Notification bị đánh dấu **redelivered** — khớp bản thử.

**Bước 5 — RabbitMQ tắt.** Notification và TicketHub đang chạy → `docker compose stop rabbitmq` → thanh toán một đơn mới (chờ tối đa ~30 giây rồi hủy request) → `docker compose start rabbitmq` → đợi Notification kết nối lại.

> **Đoán 5:** Request thanh toán trả gì? Đơn ở trạng thái nào? Bật RabbitMQ lại thì email của đơn đó có tới không?

<details>
<summary>Đã thử</summary>

- Request **treo**: `Publish` chờ kết nối lại, log TicketHub lặp `Connection Failed: rabbitmq://… BrokerUnreachableException: None of the specified endpoints were reachable`. Client bỏ sau 198 giây → `responded 499`.
- Đơn **`Confirmed`** (đã lưu **trước** khi publish — `PaymentSucceededHandler` → `SaveChangesAsync` → phát event).
- Bật RabbitMQ: Notification kết nối lại (khoảng 30–60 giây), nhưng email đơn đó **không bao giờ tới**: queue 0 message, `email_log` không có dòng → **event mất**. Tiền đã trừ, khách không nhận email, không ai biết.
- Health check `masstransit-bus` (MassTransit tự thêm) báo `Degraded` trong lúc mất kết nối — `/health` vẫn 200.
- Sửa: **Outbox** (#68) — ghi event vào bảng trong **cùng transaction** với đơn, tiến trình nền gửi sau.
</details>

- **Bạn đoán:** request treo; đơn ở trạng thái chờ thanh toán; bật RabbitMQ lên thì email có tới.
- **Nhận xét:** đúng 1/3. Request treo — đúng. Đơn **đã `Confirmed`**: `PaymentSucceededHandler` lưu đơn (`SaveChangesAsync`) **trước**, rồi mới phát event → publish treo không làm đơn quay lại `Pending` (tiền đã trừ). Email **không tới**: message chưa từng vào RabbitMQ — nó chỉ nằm trong bộ nhớ của request đang chờ; client hủy → `Publish` bị hủy theo `cancellationToken` → mất. RabbitMQ chỉ giữ hộ message **đã nhận được**. Đây chính là lỗ hổng Outbox (#68) bịt: lưu event vào DB cùng transaction với đơn.
- **Bạn chạy:** đơn `01a239b8-…` → `pay` **499 sau 20 giây** (client hủy); `booking.orders` = **`Confirmed`**; bật RabbitMQ lại, Notification kết nối lại (queue `consumers 1`, `messages 0`) nhưng **không có** email trong Mailpit, **không có** dòng trong `email_log` → event mất — khớp bản thử. (Lần thanh toán thứ hai ở bước 4: 55 ms — kênh tới RabbitMQ đã mở sẵn.)

**Bước 6 — Lệch hợp đồng.** Trong Notification, đổi `namespace TicketHub.Contracts;` của `Messaging/OrderConfirmedEvent.cs` thành `namespace TicketHub.Notification.Api.Messaging;` (sửa `using` trong consumer cho build được) → chạy lại → thanh toán một đơn.

> **Đoán 6:** Build có lỗi không? Email có tới không? Message đi đâu?

<details>
<summary>Đã thử</summary>

- Build OK, thanh toán 200, **không có email, không có log lỗi** (mức Information).
- Notification khởi động tạo thêm exchange `TicketHub.Notification.Api.Messaging:OrderConfirmedEvent` → `order-confirmed`. Binding cũ `TicketHub.Contracts:OrderConfirmedEvent → order-confirmed` **vẫn còn** (durable) → message vẫn tới queue, nhưng consumer chỉ nhận kiểu mới → message sang **`order-confirmed_skipped`** (Ready 1).
- Broker mới (hoặc xóa exchange `TicketHub.Contracts:OrderConfirmedEvent` trong tab Exchanges → **Delete**): TicketHub publish tạo lại exchange **không có binding** → thống kê exchange `publish_in 1`, không có `publish_out` → **message bị bỏ hẳn**.
- Trả lại `namespace TicketHub.Contracts;`, chạy lại (Notification tự bind lại).
</details>

- **Bạn đoán:** build OK, thanh toán 200, không có email, và có lỗi.
- **Nhận xét:** đúng 3/4 — build OK, 200, không email. Sai ở "có lỗi": **không có log lỗi nào** (mức Information) ở cả hai bên — đó mới là chỗ nguy hiểm. Thiếu ý "message đi đâu": binding cũ còn → message vào queue nhưng không consumer nào nhận kiểu `TicketHub.Contracts:OrderConfirmedEvent` → MassTransit chuyển sang **`order-confirmed_skipped`**; broker mới thì exchange không có binding → **bị bỏ**.
- **Claude chạy giúp (bản chép Notification lệch namespace, code của bạn không đổi):** build 0 lỗi; khởi động thêm binding `TicketHub.Notification.Api.Messaging:OrderConfirmedEvent → order-confirmed`, binding cũ `TicketHub.Contracts:… → order-confirmed` vẫn còn; đơn `01a239c0-…` → `Confirmed`, `order-confirmed_skipped` **Ready 1**, Mailpit không có email mới, log Notification **không có dòng warn / fail nào** — khớp bản thử.

**Bước 7 — Compose (tự viết).** `compose.yaml`:

1. `x-app-env`: `Notification__Transport: Bus`, `ConnectionStrings__RabbitMq: amqp://guest:guest@rabbitmq:5672`.
2. `notification.environment`: `ConnectionStrings__RabbitMq: amqp://guest:guest@rabbitmq:5672`.
3. `depends_on` của `notification` và `api`: `rabbitmq: condition: service_healthy`.

Tắt Notification / TicketHub chạy trên máy → `docker compose up -d --build` → thanh toán qua **5280** → Mailpit.

<details>
<summary>Đã thử (stack lab64)</summary>

- `depends_on` đợi `rabbitmq` healthy rồi mới chạy `notification`, `api`. Log `notification`: `Bus started: rabbitmq://rabbitmq/`.
- Thanh toán `Confirmed`, email tới Mailpit; log: `OrderConfirmedEvent … consumed …, alreadySent False`.
</details>

- **Code (compose):** `x-app-env` có `Notification__Transport: Bus` + `ConnectionStrings__RabbitMq`; `notification.environment` có `ConnectionStrings__RabbitMq`; `depends_on` của `notification` và `api` có `rabbitmq: service_healthy` — đúng.
- **Bạn chạy:** `api` và `notification` đều `Bus started: rabbitmq://rabbitmq/`; đơn `01a239ca-…` → `Handling OrderConfirmed with OrderConfirmedBusHandler`, `pay` 200 (332 ms), Notification `consumed …, alreadySent False`, Mailpit có email — khớp bản thử.

**Bước 8 — Competing consumers và fan-out.** Compose đang chạy (container `notification` đã nhận message). Chạy thêm Notification trên máy ở **cổng khác** (5300/5301 container đang giữ):

```powershell
dotnet run --project src/Services/Notification/TicketHub.Notification.Api -- --Kestrel:Endpoints:Http:Url=http://localhost:5310 --Kestrel:Endpoints:Grpc:Url=http://localhost:5311
```

Queue `order-confirmed` → Consumers **2**. Thanh toán **4** đơn qua 5280, đếm dòng `consumed` ở mỗi bên.

Rồi tab **Queues** → *Add a new queue* tên `audit` → mở exchange `TicketHub.Contracts:OrderConfirmedEvent` → *Add binding from this exchange* → *To queue* `audit` → thanh toán thêm 1 đơn.

> **Đoán 7:** 4 đơn chia cho hai Notification thế nào — mỗi bên 4 email hay chia nhau? Đơn thứ 5: queue `audit` có gì, Notification còn nhận không?

<details>
<summary>Đã thử</summary>

- Chia nhau **2 / 2** (round-robin), mỗi đơn **một** email — hai instance cùng queue `order-confirmed` = **competing consumers**.
- Đơn thứ 5: `audit` Ready **1** (không ai đọc), `order-confirmed` vẫn được consume → **fan-out**: mỗi queue bind vào exchange nhận một bản.
- Tham số `--Kestrel:Endpoints:Http:Url=…` sau `--` thắng `appsettings.Development.json` (cấu hình dòng lệnh ưu tiên cao nhất): log `Overriding address(es) 'http://localhost:5300'`, `Now listening on` hai cổng truyền vào, `Bus started` (bản sao thử với cặp cổng khác, cùng cách).
- `docker compose up --scale notification=2` **không chạy**: `Bind for 0.0.0.0:<cổng> failed: port is already allocated` — cổng máy cố định thì chỉ một container giữ được.
- Dọn: xóa queue `audit` (*Delete*), dừng Notification chạy trên máy.
</details>

- **Claude chạy giúp (trên stack compose của bạn):** Notification thứ hai bằng `dotnet run` với `--Kestrel:Endpoints:…` cổng 5290/5291 → `Overriding address(es) 'http://localhost:5300'`, `Bus started`; queue `order-confirmed` **2 consumer**. 4 đơn `LAB64` qua 5280 → container **2**, bản trên máy **2**. Queue `audit` + binding từ `TicketHub.Contracts:OrderConfirmedEvent` → đơn thứ 5: `audit` Ready **1** (cùng envelope 1231 byte, cùng `orderId`), Mailpit 7 → 8 (Notification vẫn nhận). Đã xóa `audit`, tắt bản trên máy — khớp bản thử.

**Bước 9 — So sánh kích thước** (đã đo, cùng một đơn một hạng vé):

```text
Protobuf (gRPC #63)              93 byte
JSON (REST #62)                 213 byte
Envelope MassTransit (#64)     1231 byte   (message + messageId, conversationId, địa chỉ, messageType, host…)
```

Đổi lại: message tự mang đủ thông tin để **truy vết** (ai gửi, lúc nào, thuộc chuỗi nào) và để consumer chọn đúng kiểu.

**Kết quả buổi:** TicketHub **publish** `OrderConfirmedEvent` → RabbitMQ → Notification **consume** → Mailpit, chạy bằng `docker compose`; thấy rõ message chờ trong queue khi Notification tắt, và lỗ hổng khi RabbitMQ tắt (→ #68).

---

## 4. Bẫy thường gặp (→ README mục 4.O–W)

### A. Lệch namespace / tên lớp của message
Build vẫn qua, không log lỗi — message vào `_skipped` (còn binding cũ) hoặc **bị bỏ** (broker mới). Hai bản hợp đồng phải cùng `namespace` + tên lớp, hoặc cùng `[MessageUrn]`.

### B. Publish khi chưa có ai subscribe
Exchange không có binding → message bị bỏ. Consumer phải khởi động (tạo queue + binding) **trước** lần publish đầu tiên trên broker mới.

### C. RabbitMQ tắt → request treo, event mất
`Publish` chờ kết nối không giới hạn → request treo; dữ liệu đã lưu trước đó, event mất → Outbox (#68).

### D. Không đặt `hostname` cho container RabbitMQ
Dữ liệu lưu theo tên node `rabbit@<hostname>`; container tạo lại có hostname mới → queue, message "biến mất" dù volume còn.

### E. Consumer ném exception
Mặc định không retry → thẳng vào `_error`. Cấu hình retry / redelivery (#65); consumer luôn idempotent.

### F. Health check `Degraded` vẫn là 200
MassTransit thêm health check `masstransit-bus`; mất kết nối = `Degraded` → `/health` vẫn 200, healthcheck của compose vẫn `healthy`.

### G. Scale consumer khi cổng máy cố định
`--scale notification=2` lỗi `port is already allocated`. Bỏ `ports` (consumer không cần cổng ra máy) hoặc chạy instance thứ hai bằng cổng khác.

### H. `docker exec … rabbitmqctl` ngay khi container vừa tạo
Lệnh chạy bằng **root**, tạo `/var/lib/rabbitmq/.erlang.cookie` trước server → server (user `rabbitmq`) không đọc được → `Error when reading /var/lib/rabbitmq/.erlang.cookie: eacces`, container thoát. Đợi log `Server startup complete` rồi mới gọi (healthcheck của compose chạy sau `interval` nên không gặp).

### I. Hai bên cùng tạo exchange — bên nào cũng được
Không cần "ai tạo trước": publish tạo exchange của message, consumer tạo cả exchange lẫn queue + binding. Nhưng chỉ **consumer** tạo được **queue** — xem bẫy B.

---

## 5. Câu hỏi tự kiểm tra (→ README mục 5, câu 7–9)

**Câu hỏi 7:** `Publish` khác `Send` thế nào? Vì sao TicketHub dùng `Publish` cho `OrderConfirmedEvent`? So với #62–63, TicketHub còn biết gì về Notification?

- **Bạn trả lời:** (bảng so sánh) TicketHub biết địa chỉ + hàm cần gọi → không biết, chỉ báo đơn đã xác nhận; Notification tắt: Hangfire thử lại theo lịch → message nằm trong queue, bật lại chạy ngay; việc chưa làm nằm ở bảng job Hangfire → queue; thêm bên nhận: sửa TicketHub → bên mới tự subscribe; hỏng ở giữa: Notification → broker.
- **Nhận xét:** phần "TicketHub biết gì / so với #62–63" đúng và đủ. Thiếu hai ý chính của câu: `Publish` khác `Send` thế nào, vì sao dùng `Publish`.
- **Đáp án đầy đủ:**
  - `Publish` = **event** ("đơn đã xác nhận" — chuyện đã xảy ra): gửi vào exchange theo **kiểu message**, 0 / 1 / nhiều bên nhận, bên phát **không biết** ai nhận.
  - `Send` = **command** ("hãy gửi email"): gửi tới **một địa chỉ queue cụ thể** (`queue:order-confirmed`), đúng một bên xử lý, bên gửi **phải biết** bên nhận.
  - TicketHub dùng `Publish` vì `OrderConfirmed` là sự thật của Booking, không phải mệnh lệnh cho Notification: TicketHub không cần biết Notification tồn tại; sau này Analytics / Loyalty muốn nghe thì tự bind queue, TicketHub không sửa dòng nào.
  - So với #62–63: TicketHub **không còn biết** địa chỉ (`notification:8080` / `:8081`), hàm, giao thức của Notification — chỉ biết **địa chỉ RabbitMQ** và **hợp đồng message**.

**Câu hỏi 8:** Notification tắt, và RabbitMQ tắt — mỗi trường hợp chuyện gì xảy ra với request thanh toán và với email? Trường hợp nào cần Outbox, vì sao?

- **Bạn trả lời:** Notification tắt → mail vào hàng đợi, gửi lại sau, thanh toán thành công; RabbitMQ tắt → mail không được gửi nhưng thanh toán vẫn thành công; cần Outbox khi RabbitMQ tắt.
- **Nhận xét:** đúng phần Notification tắt và chọn đúng trường hợp cần Outbox. Chưa chính xác: RabbitMQ tắt thì thanh toán **không** trả thành công — request **treo** (đã chạy: 499 sau 20 giây khi client hủy); đơn **trong DB** đã `Confirmed` nhưng khách không nhận được phản hồi. Thiếu "vì sao".
- **Đáp án đầy đủ:**
  - **Notification tắt:** `Publish` thành công (RabbitMQ đã nhận) → `pay` 200; message nằm trong queue `order-confirmed` (persistent); Notification bật lại → nhận ngay, email tới. Không mất gì.
  - **RabbitMQ tắt:** `Publish` chờ kết nối mãi → request treo tới khi client hủy (499); đơn đã `Confirmed` (lưu **trước** khi publish); message chỉ nằm trong bộ nhớ → hủy là **mất hẳn**, không log lỗi chỉ rõ đơn nào thiếu email. Bật RabbitMQ lại cũng không cứu được.
  - **Cần Outbox ở trường hợp RabbitMQ tắt**, vì "lưu đơn" (DB) và "gửi event" (RabbitMQ) là **hai hệ thống, không chung transaction**: lưu được mà gửi hỏng → lệch. Outbox ghi event vào bảng `outbox` **cùng transaction** với đơn → hoặc cả hai, hoặc không; tiến trình nền đọc bảng và publish, RabbitMQ hỏng thì thử lại sau. Request không còn phụ thuộc RabbitMQ.

**Câu hỏi 9:** Competing consumers và fan-out khác nhau thế nào, trong MassTransit mỗi kiểu có được bằng cách nào? Vì sao namespace của lớp message lại quan trọng?

- **Bạn trả lời:** nhiều instance cùng một service → cùng tên queue → RabbitMQ chia lần lượt, mỗi message một instance nhận; service khác nhau → queue khác tên → mỗi queue một bản.
- **Nhận xét:** đúng và đủ phần khác nhau. Thiếu "trong MassTransit có bằng cách nào" và "vì sao namespace quan trọng".
- **Đáp án đầy đủ:**
  - **Competing consumers:** chạy thêm instance của **cùng** service → cùng consumer → `ConfigureEndpoints` đặt **cùng tên queue** (`order-confirmed`) → nhiều consumer trên một queue. Không cấu hình gì thêm — chỉ cần chạy thêm instance (đã thử: 2 / 2).
  - **Fan-out:** service khác có consumer của chính nó cho **cùng kiểu message** → tên queue khác (`analytics-order-confirmed`…) → `ConfigureEndpoints` bind exchange `TicketHub.Contracts:OrderConfirmedEvent` vào queue đó → mỗi queue một bản (đã thử bằng queue `audit` tạo tay). TicketHub không đổi.
  - **Namespace quan trọng** vì MassTransit nhận diện message bằng `urn:message:<namespace>:<TênLớp>` — vừa là **tên exchange**, vừa là `messageType` trong envelope để consumer chọn đúng kiểu. Lệch namespace: build vẫn qua, không log lỗi, message vào `_skipped` hoặc bị bỏ (bước 6). Giữ khớp bằng cách: hai bản cùng namespace, gói `Contracts` dùng chung, hoặc `[MessageUrn]`.

---

## 6. Checklist (→ README mục 6)

- [x] **Buổi 64:** ⭐ Giao tiếp bất đồng bộ qua RabbitMQ bằng MassTransit v8: publish event, consume event
