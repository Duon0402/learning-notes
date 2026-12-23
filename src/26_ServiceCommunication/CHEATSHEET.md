# Giao tiếp giữa các service — Sổ tay tra cứu (Mục 26)

> **Dùng khi:** cần chọn cách hai service nói chuyện (REST / gRPC / message), tra cú pháp `.proto`, MassTransit, YARP, Polly; ôn phỏng vấn microservices.
> **Phiên bản:** .NET 10 · Grpc.AspNetCore 2.85.0 · MassTransit.RabbitMQ 8.5.12 (v8 — mã nguồn mở) · RabbitMQ 4.4.1 · YARP 2.3.0 · Microsoft.Extensions.Http.Resilience 10.11.0 · Mailpit 1.34.1.
> **Bài học đầy đủ + số đo thật:** [README.md](README.md) · **Code thật:** TicketHub — `src/Services/Notification` (service tách ra), `src/Gateway/TicketHub.Gateway` (YARP), `src/TicketHub.Api/Notifications` (bên gọi), `compose.yaml`, `scripts/publish-order-confirmed.ps1`.

## Mục lục

- [0. Tra nhanh](#0-tra-nhanh)
- **Khái niệm**
  - [1. Service khác module thế nào](#1-service-khác-module-thế-nào)
  - [2. Đồng bộ hay bất đồng bộ](#2-đồng-bộ-hay-bất-đồng-bộ)
  - [3. REST qua job Hangfire](#3-rest-qua-job-hangfire)
  - [4. gRPC và file .proto](#4-grpc-và-file-proto)
  - [5. gRPC: HTTP/2, lỗi, deadline](#5-grpc-http2-lỗi-deadline)
  - [6. RabbitMQ: exchange, queue, binding, ack](#6-rabbitmq-exchange-queue-binding-ack)
  - [7. MassTransit: publish và consume](#7-masstransit-publish-và-consume)
  - [8. Hợp đồng message](#8-hợp-đồng-message)
  - [9. Competing consumers và fan-out](#9-competing-consumers-và-fan-out)
  - [10. At-least-once và idempotent consumer](#10-at-least-once-và-idempotent-consumer)
  - [11. Retry, redelivery, dead-letter queue](#11-retry-redelivery-dead-letter-queue)
  - [12. API Gateway](#12-api-gateway)
  - [13. YARP: route, cluster, xác thực, rate limit](#13-yarp-route-cluster-xác-thực-rate-limit)
  - [14. IP và Host thật sau gateway](#14-ip-và-host-thật-sau-gateway)
  - [15. Resilience: timeout, retry, circuit breaker](#15-resilience-timeout-retry-circuit-breaker)
  - [16. Gateway: timeout và health check](#16-gateway-timeout-và-health-check)
- **Thực hành**
  - [17. Toàn cảnh TicketHub sau mục 26](#17-toàn-cảnh-tickethub-sau-mục-26)
  - [18. Compose mẫu](#18-compose-mẫu)
  - [19. Lệnh hay dùng](#19-lệnh-hay-dùng)
- **Tra cứu**
  - [20. REST, gRPC hay message](#20-rest-grpc-hay-message)
  - [21. Bảng cấu hình và mặc định](#21-bảng-cấu-hình-và-mặc-định)
  - [22. Bẫy hay gặp](#22-bẫy-hay-gặp)
  - [23. Câu hỏi phỏng vấn](#23-câu-hỏi-phỏng-vấn)
  - [24. Nguồn](#24-nguồn)

---

## 0. Tra nhanh

| Cần làm gì | Lệnh / API / cú pháp | Xem |
|---|---|---|
| Việc phụ không làm hỏng request chính | Job (`jobs.Enqueue<T>`) hoặc message (`Publish`) thay vì gọi thẳng | [2](#2-đồng-bộ-hay-bất-đồng-bộ) |
| Sinh code gRPC từ `.proto` | `<Protobuf Include="Protos\x.proto" GrpcServices="Server" />` (client: `"Client"`) | [4](#4-grpc-và-file-proto) |
| Bỏ một field `.proto` an toàn | `reserved 3; reserved "event_title";` | [4](#4-grpc-và-file-proto) |
| gRPC không TLS (trong compose) | Endpoint Kestrel riêng `"Protocols": "Http2"` | [5](#5-grpc-http2-lỗi-deadline) |
| Gọi gRPC có hạn chờ | `client.XAsync(msg, deadline: DateTime.UtcNow.AddSeconds(10), cancellationToken: ct)` | [5](#5-grpc-http2-lỗi-deadline) |
| Thử gRPC bằng tay | `AddGrpcReflection()` + `docker run --rm fullstorydev/grpcurl:v1.9.3 -plaintext host:port list` | [5](#5-grpc-http2-lỗi-deadline) |
| Phát event / gửi command | `publishEndpoint.Publish(evt)` / `sendEndpoint.Send(cmd)` | [7](#7-masstransit-publish-và-consume) |
| Tạo queue + binding cho mọi consumer | `x.AddConsumer<T>()` + `cfg.ConfigureEndpoints(context)` | [7](#7-masstransit-publish-và-consume) |
| Hai service khớp kiểu message | Cùng `namespace` + tên lớp, hoặc `[MessageUrn("…")]` | [8](#8-hợp-đồng-message) |
| Scale consumer | Chạy thêm instance cùng service (cùng tên queue) | [9](#9-competing-consumers-và-fan-out) |
| Consumer chịu được trùng | Transaction + `INSERT … ON CONFLICT (key) DO NOTHING` trước tác dụng phụ | [10](#10-at-least-once-và-idempotent-consumer) |
| Retry trong consumer | `consumer.UseMessageRetry(r => r.Intervals(TimeSpan.FromSeconds(1), …))` | [11](#11-retry-redelivery-dead-letter-queue) |
| Không retry lỗi vĩnh viễn | `r.Ignore<SmtpCommandException>(ex => …)` | [11](#11-retry-redelivery-dead-letter-queue) |
| Xử lý lại message trong `_error` | Sửa nguyên nhân → RabbitMQ UI **Move messages** (plugin shovel) | [11](#11-retry-redelivery-dead-letter-queue) |
| Chặn JWT theo route ở gateway | `"AuthorizationPolicy": "tickethub.api"` / `"anonymous"` | [13](#13-yarp-route-cluster-xác-thực-rate-limit) |
| Rate limit theo người dùng | `AddRateLimiter` + `"RateLimiterPolicy"`, partition theo `sub` | [13](#13-yarp-route-cluster-xác-thực-rate-limit) |
| Service thấy IP thật của client | `UseForwardedHeaders` + `KnownIPNetworks` | [14](#14-ip-và-host-thật-sau-gateway) |
| Resilience cho `HttpClient` | `.AddStandardResilienceHandler(o => …)` | [15](#15-resilience-timeout-retry-circuit-breaker) |
| Không retry `POST` trong handler chuẩn | `o.Retry.DisableForUnsafeHttpMethods()` | [15](#15-resilience-timeout-retry-circuit-breaker) |
| Gateway không bắt khách chờ 100 giây | Cluster `"HttpRequest": { "ActivityTimeout": "00:00:10" }` | [16](#16-gateway-timeout-và-health-check) |
| Gateway trả 503 ngay khi service chết | `HealthCheck.Active` + `"AvailableDestinationsPolicy": "HealthyAndUnknown"` | [16](#16-gateway-timeout-và-health-check) |

---

## 1. Service khác module thế nào

**Là gì** — Service là phần hệ thống **chạy, lưu dữ liệu và deploy độc lập**; nói chuyện với phần khác chỉ **qua mạng** bằng một hợp đồng (JSON / `.proto` / message).

| | Module (TicketHub #110) | Service (Notification #62) |
|---|---|---|
| Code | Project trong cùng solution, reference `Contracts` của nhau | Project riêng, **không** reference project nào của TicketHub |
| Process | Chung `TicketHub.Api` | **Riêng** — chết / deploy / scale độc lập |
| Database | Chung, schema riêng | **Riêng** (`tickethub_notification`) — database per service |
| Gọi nhau | Gọi hàm / event trong process | **Qua mạng** — có thể chậm, lỗi, trùng |
| Hợp đồng | Interface C# | JSON / `.proto` / message — **mỗi bên một bản** (`OrderConfirmedEmail` ↔ `OrderConfirmedRequest`) |
| Build | Một image | Image riêng, build context riêng (`src/Services/Notification`) |

**Ví dụ** — vì sao tách **Notification trước** (thứ tự #55: Notification → Payment → Events / Booking):

| | Notification | Events / Booking |
|---|---|---|
| Ai cần kết quả của nó? | **Không ai** — chỉ nhận "đơn đã xác nhận" rồi gửi email | Booking hỏi Events giá vé **đồng bộ** |
| Nó chết thì sao? | Email trễ, mua vé vẫn chạy | Không giữ / thanh toán được |
| Dữ liệu | Riêng (`email_log`) | Dính nhau (đơn ↔ hạng vé ↔ tồn kho) |

**Lưu ý**
- **Không đọc bảng của service khác** (`booking.orders`): dính schema, đổi cột là vỡ service kia. Dữ liệu cần thì **gửi kèm yêu cầu** (email, tên sự kiện, số vé, tổng tiền).
- **Không dùng chung project DTO / Domain**: đổi một bên phải build / deploy lại cả hai (coupling lúc deploy). Cái giá: tự giữ JSON khớp (test / contract test).
- Trong compose gọi nhau bằng **tên service + cổng trong container** (`http://notification:8080`); `ports:` chỉ để máy host gọi thử. Container dừng → tên biến khỏi DNS → `Resource temporarily unavailable (notification:8080)`.

→ README [2.A](README.md#a-vì-sao-tách-notification-trước-buổi-62), [2.B](README.md#b-service-là-gì-so-với-module-buổi-62), [2.F](README.md#f-gọi-nhau-trong-compose-buổi-62)

## 2. Đồng bộ hay bất đồng bộ

**Là gì** — Gọi đồng bộ (HTTP / gRPC trong request) bắt hai service **cùng sống một lúc** — **temporal coupling**. Job / message cắt sự phụ thuộc đó: bên giữ việc (bảng job, queue) giao lại sau.

| | Gọi ngay trong request | Job Hangfire (#62–63) | Message RabbitMQ (#64) |
|---|---|---|---|
| Notification chậm 10 giây | Khách chờ 10 giây | 200 ngay | 200 ngay |
| Notification tắt | Thanh toán lỗi (dù tiền đã trừ) hoặc nuốt lỗi → mất email | Job retry theo lịch (~40 giây, 1 phút…) | Message **nằm chờ** trong queue, bật lại là nhận ngay |
| Ai giữ việc chưa làm | Không ai (RAM) | Bảng job (PostgreSQL của TicketHub) | Queue trong RabbitMQ |
| Bên gọi biết gì về bên nhận | Địa chỉ + API | Địa chỉ + API | **Không biết** — chỉ biết broker + hợp đồng message |
| Thêm bên nhận thứ hai | Sửa bên gọi | Sửa bên gọi | Bên mới tự subscribe |
| Hỏng ở giữa | Bên nhận | Bên nhận | **Broker** (thêm một thứ phải vận hành) |
| Kết quả | Biết ngay | **Eventual consistency** — email tới sau | Eventual consistency |

**Lưu ý** — Cần kết quả **ngay** để trả lời người dùng → đồng bộ (HTTP / gRPC). Việc phụ, chậm, hoặc chỉ báo "đã xảy ra" → job / message. Đổi REST sang gRPC **không** đổi cách chịu lỗi — vẫn là gọi đồng bộ.

→ README [2.D](README.md#d-vì-sao-không-gọi-http-ngay-trong-request-thanh-toán-buổi-62), [2.N](README.md#n-từ-gọi-trực-tiếp-sang-message-buổi-64)

## 3. REST qua job Hangfire

**Cú pháp**

```csharp
// OrderConfirmedHandler: KHÔNG gọi Notification trong request thanh toán — xếp job
jobs.Enqueue<NotificationJob>(job => job.SendOrderConfirmedAsync(email, CancellationToken.None));

public class NotificationJob(INotificationClient notifications)
{
    [AutomaticRetry(Attempts = 10)]   // lỗi → Failed → Scheduled (giãn dần) → Enqueued → chạy lại
    public Task SendOrderConfirmedAsync(OrderConfirmedEmail email, CancellationToken ct)
        => notifications.SendOrderConfirmedAsync(email, ct);
}
```

**Sơ đồ**

```mermaid
sequenceDiagram
    participant K as Khách
    participant T as TicketHub
    participant H as Hangfire (DB TicketHub)
    participant N as Notification
    K->>T: POST /api/orders/{id}/pay
    T->>T: đơn Confirmed, lưu DB
    T->>H: Enqueue NotificationJob
    T-->>K: 200 Confirmed (không chờ email)
    H->>N: POST /api/notifications/order-confirmed
    alt Notification lỗi / tắt
        N--xH: 500 / không kết nối được
        H->>H: Scheduled (retry ~40 giây, tối đa 10 lượt)
    else OK
        N->>N: email_log có order? chưa → gửi → lưu
        N-->>H: 200 → Succeeded
    end
```

**Ví dụ (đo thật)** — gọi 2 lần cùng đơn: lần 1 `alreadySent: false`, Mailpit 1 email; lần 2 `alreadySent: true`, Mailpit **vẫn 1**. Tắt Notification → `pay` vẫn `200 Confirmed`, bật lại thì email tới.

**Lưu ý**
- Retry ⇒ bên nhận **idempotent**: Notification khóa `email_log` theo `order_id`.
- Thứ tự "gửi → lưu log": sập giữa hai bước → gửi lại (at-least-once, trùng còn hơn mất). Đổi thành "lưu → gửi" thì sập giữa chừng → **không bao giờ** gửi.
- `CancellationToken.None` khi enqueue: job chạy **sau** request; Hangfire tự truyền token của server.
- Còn hở: process sập **giữa** lưu đơn và `Enqueue` (hai lần ghi khác nhau) → mất email → Outbox (#68).
- Hai server Hangfire **khác phiên bản** chung storage → server cũ nhặt job mới → `Could not resolve type`.

→ README [2.C](README.md#c-luồng-mới-buổi-62), [2.E](README.md#e-retry--bên-nhận-phải-idempotent-buổi-62), [2.G](README.md#g-còn-hở-gì--6468-buổi-62)

## 4. gRPC và file .proto

**Là gì** — RPC trên **HTTP/2**, dữ liệu **Protobuf** (nhị phân, theo **field number**), hợp đồng **bắt buộc** là file `.proto` → sinh code client / server lúc build (`Grpc.Tools`). Bốn kiểu gọi: unary, server streaming, client streaming, bidirectional streaming.

**Cú pháp**

```proto
syntax = "proto3";
option csharp_namespace = "TicketHub.Notification.Grpc";
package tickethub.notification.v1;

service Notifications {
  rpc SendOrderConfirmed (OrderConfirmedMessage) returns (SendResult);
}
message OrderConfirmedMessage {
  string order_id = 1;        // Guid → chuỗi (protobuf không có Guid)
  string customer_email = 2;
  string event_title = 3;
  int64 total = 4;            // decimal → int64 VND
  repeated OrderConfirmedLine items = 5;
}
message SendResult {
  bool already_sent = 1;
}
```

| Việc | Cách |
|---|---|
| Sinh code server | `<Protobuf Include="Protos\notification.proto" GrpcServices="Server" />` (+ `Grpc.AspNetCore`) |
| Sinh code client | `<Protobuf Include="..\Services\Notification\…\notification.proto" GrpcServices="Client" />` (+ `Grpc.Net.ClientFactory`, `Google.Protobuf`, `Grpc.Tools`) |
| Server | `AddGrpc()`, `MapGrpcService<NotificationsGrpcService>()`, kế thừa `Notifications.NotificationsBase` |
| Client | `AddGrpcClient<Notifications.NotificationsClient>(o => o.Address = new Uri(grpcUrl))` |

| Kiểu .NET | Biểu diễn trong proto |
|---|---|
| `Guid` | `string` |
| `decimal` (tiền) | `int64` đơn vị nhỏ nhất (VND) hoặc tự định nghĩa |
| `DateTime` | `google.protobuf.Timestamp` |
| `bool?` / `int?` | `optional bool` hoặc wrapper `google.protobuf.BoolValue` |

**Ví dụ (đo thật)** — cùng một đơn: **Protobuf 93 byte** · JSON 213 byte · envelope MassTransit 1231 byte.

**Lưu ý**
- **Field number** mới lên đường truyền: đổi tên an toàn, đổi / dùng lại số = **sai im lặng**. Bỏ trường → `reserved`. Thêm trường số mới → tương thích hai chiều; đổi không tương thích → package `v2`.
- Proto3 **không gửi giá trị mặc định** (`false`, `0`, `""`, list rỗng) → `SendResult{already_sent=false}` = 0 byte, grpcurl in `{}`. Cần phân biệt "không có" với "mặc định" → `optional` / wrapper.
- Ai giữ `.proto`: **bên server sở hữu**; TicketHub trỏ chính file đó (monorepo). Cách khác: chép file (dễ lệch), gói NuGet / repo riêng (có phiên bản, thêm khâu phát hành).
- Tên service `Notifications` trùng namespace `TicketHub.Api.Notifications` → `CS0234` → bí danh `using NotificationsGrpc = TicketHub.Notification.Grpc.Notifications;`.

→ README [2.H](README.md#h-grpc-là-gì-buổi-63), [2.I](README.md#i-file-proto-buổi-63), [2.J](README.md#j-ai-giữ-file-proto-buổi-63)

## 5. gRPC: HTTP/2, lỗi, deadline

**Là gì** — gRPC bắt buộc HTTP/2. Có TLS: client / server chọn giao thức bằng **ALPN** trong bắt tay TLS → một cổng `Http1AndHttp2` phục vụ cả hai. **Không TLS** (compose, dev): không có ALPN → cổng `Http1AndHttp2` chỉ nói HTTP/1.1 → cần cổng **chỉ `Http2`** (h2c, "prior knowledge").

**Cú pháp**

```json
"Kestrel": {
  "Endpoints": {
    "Http": { "Url": "http://+:8080", "Protocols": "Http1" },
    "Grpc": { "Url": "http://+:8081", "Protocols": "Http2" }
  }
}
```

```csharp
// Server: lỗi do bên gọi → RpcException với status đúng
if (!Guid.TryParse(request.OrderId, out var orderId))
    throw new RpcException(new Status(StatusCode.InvalidArgument, "order_id không hợp lệ"));

// Client: luôn đặt deadline
var result = await grpc.SendOrderConfirmedAsync(message,
    deadline: DateTime.UtcNow.AddSeconds(10), cancellationToken: ct);
```

**Ví dụ (đo thật)**

| Gọi | Kết quả |
|---|---|
| gRPC vào cổng mặc định / `Http1` | grpcurl: `context deadline exceeded`; client .NET: `StatusCode.Internal … HTTP_1_1_REQUIRED` |
| HTTP/1.1 (`/health`) vào cổng `Http2` | `400 Bad Request` |
| Server ném `RpcException(InvalidArgument)` | `InvalidArgument` + message của mình |
| Server ném exception thường (SMTP chết) | `Unknown`, `"Exception was thrown by handler."` — không lộ chi tiết |
| Service tắt | `Unavailable`, `Error connecting to subchannel.` |
| Quá deadline | `DeadlineExceeded`; server nhận `context.CancellationToken` bị hủy |

**Lưu ý**
- **Deadline** = thời điểm tuyệt đối gửi kèm lời gọi; không đặt = chờ mãi (giữ worker Hangfire).
- `Kestrel:Endpoints` **thắng** `ASPNETCORE_HTTP_PORTS` / `launchSettings` (log `Overriding address(es) …`). Healthcheck `wget` cần cổng HTTP/1.1.
- Trình duyệt không gọi gRPC thuần → gRPC-Web hoặc gateway chuyển đổi.
- Chi tiết exception chỉ trả về client khi bật `EnableDetailedErrors` (chỉ dùng ở dev).
- `RpcException` ở client → Hangfire bắt như mọi exception → retry (`Retry attempt 1 of 10: Status(StatusCode="Unavailable", …)`).

→ README [2.K](README.md#k-grpc-không-tls-cần-cổng-chỉ-http2-buổi-63), [2.L](README.md#l-lỗi-và-deadline-buổi-63), [2.M](README.md#m-khi-nào-chọn-grpc-buổi-63)

## 6. RabbitMQ: exchange, queue, binding, ack

**Là gì** — Message broker kiểu **queue**: producer gửi vào **exchange**, exchange **chép** sang các **queue** đã **bind**, consumer nhận và **ack** thì message bị xóa.

**Sơ đồ**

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
| Producer | Luôn gửi vào **exchange**, không gửi thẳng vào queue |
| Exchange | Nhận message, chép sang queue đã bind theo luật của loại exchange; **không lưu** — không binding = message bị bỏ, không lỗi |
| Binding | Dây nối exchange → queue (hoặc exchange → exchange) |
| Queue | Message nằm chờ tới khi consumer nhận và **ack** |
| Consumer | Xử lý xong → ack → RabbitMQ xóa message |

| Loại exchange | Chuyển cho |
|---|---|
| **fanout** | Mọi queue đã bind (MassTransit mặc định dùng loại này) |
| direct | Queue có binding key **khớp đúng** routing key |
| topic | Routing key theo mẫu (`order.*`, `order.#`) |
| headers | Theo header của message |

**Lưu ý**
- **Durable** queue + message **persistent** (`delivery_mode: 2`) → sống qua khởi động lại.
- Cổng: **5672** AMQP · **15672** giao diện quản lý (image `-management`). Image chính thức cho `guest` đăng nhập từ ngoài container (`loopback_users.guest = false`) — chỉ dùng ở máy dev.
- Compose: đặt **`hostname: rabbitmq`** — dữ liệu lưu theo tên node `rabbit@<hostname>`; thiếu thì tạo lại container là queue "biến mất" dù volume còn.
- RabbitMQ 4.x: mirroring của classic queue đã bị bỏ; cần nhân bản thì dùng **quorum queue**.

→ README [2.O](README.md#o-rabbitmq-các-thành-phần-buổi-64)

## 7. MassTransit: publish và consume

**Là gì** — Thư viện bọc broker (RabbitMQ, Azure Service Bus, Amazon SQS…): tự tạo topology, chuyển object ↔ JSON, tạo **scope DI mới** cho mỗi message, xử lý lỗi / retry.

**Cú pháp**

```csharp
// TicketHub — chỉ publish
builder.Services.AddMassTransit(x => x.UsingRabbitMq((context, cfg) =>
    cfg.Host(new Uri(builder.Configuration.GetConnectionString("RabbitMq")!))));   // amqp://<user>:***@rabbitmq:5672

await publishEndpoint.Publish(new OrderConfirmedEvent(...), cancellationToken);

// Notification — consumer
builder.Services.AddMassTransit(x =>
{
    x.SetKebabCaseEndpointNameFormatter();          // OrderConfirmedConsumer → queue "order-confirmed"
    x.AddConsumer<OrderConfirmedConsumer>();
    x.UsingRabbitMq((context, cfg) =>
    {
        cfg.Host(new Uri(builder.Configuration.GetConnectionString("RabbitMq")!));
        cfg.ConfigureEndpoints(context);            // tạo queue + exchange + binding cho mọi consumer
    });
});

public class OrderConfirmedConsumer(OrderConfirmationSender sender) : IConsumer<OrderConfirmedEvent>
{
    public async Task Consume(ConsumeContext<OrderConfirmedEvent> context) =>
        await sender.SendAsync(Map(context.Message), context.CancellationToken);   // xong không lỗi → ack
}
```

| | `Publish` | `Send` |
|---|---|---|
| Ý nghĩa | **Event** — đã xảy ra (`OrderConfirmed`) | **Command** — hãy làm (`SendEmail`) |
| Bên nhận | 0 / 1 / nhiều, bên phát **không biết** | Đúng **một** queue, bên gửi **phải biết** địa chỉ |
| Đích | Exchange theo **kiểu message** | Queue cụ thể (`queue:order-confirmed`) |

**Sơ đồ** — topology MassTransit tự tạo (đã thử):

```mermaid
flowchart LR
    T[TicketHub<br/>Publish] --> E1{{"TicketHub.Contracts:OrderConfirmedEvent<br/>(fanout)"}}
    E1 --> E2{{"order-confirmed<br/>(fanout)"}}
    E2 --> Q[("order-confirmed<br/>(queue)")]
    Q --> C[OrderConfirmedConsumer]
    Q -. lỗi .-> ERR[("order-confirmed_error")]
    Q -. không ai nhận kiểu này .-> SK[("order-confirmed_skipped")]
```

**Ví dụ (đo thật)**
- `Publish` xong khi **RabbitMQ xác nhận đã nhận** (publisher confirm), không chờ consumer → `pay` 200 trong 34.6 ms.
- Notification tắt → message **nằm chờ** trong queue, bật lại là nhận ngay (không có lịch retry).
- RabbitMQ tắt → `Publish` **chờ kết nối mãi** (`BrokerUnreachableException` lặp lại) → request treo tới khi client bỏ (499; bản thử 198 giây, bạn chạy 20 giây); đơn đã `Confirmed`, **event mất hẳn** → Outbox (#68).
- Envelope trong queue: `content_type: application/vnd.masstransit+json`, `delivery_mode: 2`, 1231 byte, gồm `messageId`, `conversationId`, `sourceAddress`, `destinationAddress`, `messageType: ["urn:message:TicketHub.Contracts:OrderConfirmedEvent"]`, `message`, `sentTime`, `host`. `decimal` ghi thành **chuỗi** (`"1000000.00"`).

**Lưu ý**
- Exchange của message do **bên phát** tạo khi publish lần đầu **và** do bên nhận tạo khi khởi động; nhưng chỉ **consumer** tạo được queue + binding → publish trên broker mới khi chưa consumer nào chạy = message bị bỏ.
- Health check `masstransit-bus` tự thêm: mất kết nối = `Degraded` → `/health` vẫn 200.
- Mặc định consumer xử lý **nhiều message song song** (prefetch theo số CPU) → phải tính tới race (mục 10).

→ README [2.P](README.md#p-masstransit-buổi-64), [2.Q](README.md#q-consumer-ack-và-lỗi-buổi-64), [2.T](README.md#t-còn-hở-để-dành-cho-các-buổi-sau-buổi-64)

## 8. Hợp đồng message

**Là gì** — MassTransit nhận diện message bằng **`urn:message:<namespace>:<TênLớp>`** (vừa là tên exchange, vừa là `messageType` trong envelope), **không** theo hình dạng JSON.

| Cách chia sẻ | Ưu | Nhược |
|---|---|---|
| Mỗi bên một bản, **cùng namespace** (TicketHub: `TicketHub.Contracts`) | Notification build độc lập | Giữ khớp bằng tay |
| Project / gói NuGet `Contracts` chung | Khớp tuyệt đối, sai là lỗi biên dịch | Hai service dính một gói, phải phát hành phiên bản |
| `[MessageUrn("order-confirmed")]` hai bên | Đổi namespace thoải mái | Thêm attribute cả hai bên *(không chạy thử)* |

**Ví dụ (đo thật)** — Notification đổi namespace: build 0 lỗi, `pay` 200, **không log lỗi nào**; binding cũ còn → message vào `order-confirmed_skipped` (Ready 1), không email. Broker mới (không binding cũ) → message **bị bỏ**.

**Lưu ý** — Thêm trường → bên cũ bỏ qua trường lạ → tương thích; đổi tên / bỏ trường → bên nhận được giá trị mặc định, không lỗi (sai im lặng).

→ README [2.R](README.md#r-hợp-đồng-message-buổi-64)

## 9. Competing consumers và fan-out

**Là gì**

| | Competing consumers | Fan-out (publish / subscribe) |
|---|---|---|
| Khi | Nhiều **instance cùng service** | Nhiều **service khác nhau** cùng nghe |
| Queue | **Cùng** tên → RabbitMQ chia lần lượt (round-robin) | **Khác** tên, cùng bind vào exchange của message |
| Mỗi message | **Một** instance nhận | **Mỗi queue một bản** |
| Dùng để | Scale | Thêm bên nhận, bên phát không sửa |
| MassTransit | Chỉ cần chạy thêm instance | Service mới có consumer riêng → `ConfigureEndpoints` tạo queue riêng + binding |

**Sơ đồ**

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

**Ví dụ (đo thật)** — 2 instance Notification, 4 đơn → **2 / 2**. Thêm queue `audit` bind tay → đơn thứ 5: `audit` Ready **1** (cùng envelope 1231 byte), Notification vẫn nhận.

**Lưu ý** — `--scale notification=2` lỗi `port is already allocated` nếu service có `ports` cố định → bỏ `ports` (consumer không cần cổng ra máy).

→ README [2.S](README.md#s-competing-consumers-và-fan-out-buổi-64)

## 10. At-least-once và idempotent consumer

**Là gì** — RabbitMQ chỉ xóa message khi **ack**; xử lý và ack **không nguyên tử** → đứt ở giữa thì **giao lại** → giao **ít nhất một lần**. Exactly-once giữa các hệ khác nhau (RabbitMQ ↔ SMTP ↔ PostgreSQL) không có; cách thực tế: **at-least-once + consumer idempotent**.

| Nguồn trùng | Kết quả |
|---|---|
| Xử lý xong, process sập trước ack | Giao lại cho instance khác |
| Mất kết nối đúng lúc ack | Giao lại |
| Bên phát publish hai lần | Hai message **khác `MessageId`**, cùng `orderId` |
| Move message từ `_error` về | Message cũ chạy lại |

**Sơ đồ** — "SELECT kiểm tra → gửi → INSERT" vỡ khi hai bản tới cùng lúc; "giữ chỗ trước" thì không:

```mermaid
sequenceDiagram
    participant A as Bản 1
    participant DB as email_log
    participant B as Bản 2
    A->>DB: BEGIN, INSERT X ON CONFLICT DO NOTHING (1 dòng, giữ khóa)
    B->>DB: BEGIN, INSERT X … chờ khóa
    A->>A: gửi email
    A->>DB: COMMIT
    DB-->>B: trùng → 0 dòng → không gửi, ROLLBACK
```

**Cú pháp**

```csharp
await using var transaction = await db.Database.BeginTransactionAsync(ct);
var rows = await db.Database.ExecuteSqlAsync(
    $"INSERT INTO email_log (order_id, recipient, sent_at) VALUES ({orderId}, {email}, {sentAt}) ON CONFLICT (order_id) DO NOTHING", ct);
if (rows == 0) return true;                               // đã gửi
await emailSender.SendOrderConfirmedAsync(request, ct);   // lỗi → không commit → rollback → lần sau gửi lại
await transaction.CommitAsync(ct);
return false;
```

**Ví dụ (đo thật)**
- Kiểm tra rồi gửi, 5 bản cùng `orderId`, ba lần chạy → **5 / 1 / 1** email (tùy thời điểm — race lúc đúng lúc sai).
- Giữ chỗ trước → luôn **1** email, 4 dòng `alreadySent True`, **0** dòng `fail`. Bắt `DbUpdateException` cũng đúng nhưng EF log 2 dòng `fail` mỗi bản trùng.

**Lưu ý**
- Khóa idempotent theo **nghiệp vụ** (`orderId`), không theo `MessageId` (5 lần publish = 5 `MessageId`).
- DB constraint (khóa chính / unique) là người gác cổng duy nhất đáng tin; ghi **trước** tác dụng phụ, trong transaction.
- Còn trùng khi sập **sau** gửi, **trước** commit — chấp nhận (trùng hiếm còn hơn mất). Đánh đổi: transaction mở trong lúc gửi SMTP.
- Cách khác hay gặp: bảng Inbox / processed-message lưu id đã xử lý cùng transaction (mục 27).

→ README [2.U](README.md#u-giao-ít-nhất-một-lần--trùng-là-chuyện-chắc-chắn-buổi-65), [2.X](README.md#x-idempotent-consumer--kiểm-tra-rồi-gửi-chưa-đủ-buổi-65)

## 11. Retry, redelivery, dead-letter queue

**Là gì**
- **Retry** (`UseMessageRetry`): thử lại **trong bộ nhớ**, message vẫn bị giữ (chưa ack), mỗi lần một scope DI mới. Hợp lỗi vài giây.
- **Redelivery** (second-level retry): trả message **về broker**, hẹn giờ giao lại sau vài phút → không giữ slot, sống qua restart. RabbitMQ cần plugin `rabbitmq_delayed_message_exchange` (không có sẵn trong image) cho `UseDelayedRedelivery`.
- **Dead-letter**: hết retry → `<queue>_error` kèm header `MT-Fault-*`.
- Không cấu hình gì: **không retry** — lỗi lần đầu là vào `_error` ngay.

**Cú pháp**

```csharp
x.AddConsumer<OrderConfirmedConsumer>(consumer => consumer.UseMessageRetry(retry =>
{
    retry.Intervals(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15));   // KHÔNG Intervals(1, 5, 15) — đó là ms
    retry.Ignore<SmtpCommandException>(ex => ex.ErrorCode == SmtpErrorCode.RecipientNotAccepted);
}));
```

| Kiểu retry | Cú pháp |
|---|---|
| Ngay lập tức | `r.Immediate(5)` |
| Khoảng cố định | `r.Interval(5, TimeSpan.FromSeconds(10))` |
| Danh sách khoảng | `r.Intervals(TimeSpan…, TimeSpan…)` |
| Tăng đều | `r.Incremental(5, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2))` (số lần, đầu, bước) |
| Lũy thừa | `r.Exponential(5, min, max, delta)` |
| Lọc exception | `r.Ignore<T>(điều kiện)` / `r.Handle<T>(điều kiện)` |

| Lỗi | Loại | Nên |
|---|---|---|
| SMTP / DB tắt, timeout, mạng chập chờn | Tạm thời | Retry có khoảng cách |
| Địa chỉ bị SMTP từ chối (`5.1.3`) | Vĩnh viễn — do chính message | `Ignore` → `_error` ngay |
| JSON hỏng, thiếu trường bắt buộc | Vĩnh viễn | Không retry *(không chạy thử)* |

**Ví dụ (đo thật)**

| Tình huống | Kết quả |
|---|---|
| Không cấu hình retry | Lỗi lần đầu → `_error` ngay (`R-FAULT`) |
| SMTP tắt vài giây | `R-RETRY` → lần sau gửi được, tự khỏi |
| SMTP tắt hẳn | `_error` sau **42 giây** (bạn chạy 41), không phải 21: mỗi lần thử mất ~5 giây mới báo lỗi; `MT-Fault-RetryCount: 3` |
| Địa chỉ bị từ chối, chưa `Ignore` | Thử 3 lần vô ích rồi `_error` |
| Địa chỉ bị từ chối + `Ignore` | `_error` **ngay** (~0,4 giây), không có `RetryCount` |
| `Intervals(1, 5, 15)` | 3 lần trong ~21 **ms** → `_error` gần như ngay |

Header trong `_error`:

```text
MT-Fault-ExceptionType   MailKit.Net.Smtp.SmtpCommandException
MT-Fault-Message         5.1.3 The address is not a valid RFC 5321 address
MT-Fault-RetryCount      3            (không có khi lỗi bị Ignore)
MT-Fault-ConsumerType    TicketHub.Notification.Api.Messaging.OrderConfirmedConsumer
MT-Fault-InputAddress    rabbitmq://rabbitmq/order-confirmed
MT-Fault-StackTrace      at ...
MT-Reason                fault
```

| | `_error` của MassTransit | DLX của RabbitMQ |
|---|---|---|
| Ai chuyển | MassTransit (code) | RabbitMQ (queue argument `x-dead-letter-exchange`) |
| Khi nào | Consumer ném exception, hết retry | Reject không requeue, hết TTL, queue đầy |
| Thông tin lỗi | Header `MT-Fault-*` | Header `x-death` |

**Lưu ý**
- MassTransit đồng thời **publish** `Fault<OrderConfirmedEvent>` — ai muốn cảnh báo thì subscribe.
- `_error` = consumer nhận nhưng lỗi; `_skipped` = không consumer nào nhận kiểu message đó.
- Xử lý lại: **sửa nguyên nhân trước** → trang queue `_error` → **Move messages** (plugin `rabbitmq_shovel` + `rabbitmq_shovel_management`, có sẵn trong image nhưng tắt; bật bằng file `enabled_plugins` gắn vào `/etc/rabbitmq/enabled_plugins`). Lỗi vĩnh viễn chuyển về sẽ quay lại `_error` (đã thấy một message bị chuyển **hai lần**).
- Đọc `MT-Fault-ExceptionType` thật rồi mới viết `Ignore` (địa chỉ `khong-phai-email` không làm MimeKit ném `ParseException`, SMTP mới từ chối).
- Hay kết hợp: retry ngắn trong bộ nhớ → hết thì redelivery → hết nữa mới `_error`.

→ README [2.V](README.md#v-retry-thử-lại-ngay-trong-consumer-buổi-65), [2.W](README.md#w-dead-letter-queue-_error-của-masstransit-buổi-65)

## 12. API Gateway

**Là gì** — **Một cửa vào duy nhất** trước các service: client biết một địa chỉ, gateway chuyển request tới đúng service và làm các việc chung. **Reverse proxy** (Nginx, YARP) = chuyển request; **API Gateway** = reverse proxy + việc chung (xác thực, rate limit…). YARP là thư viện reverse proxy chạy **trong** app ASP.NET Core.

**Sơ đồ**

```mermaid
flowchart LR
    C[Client<br/>web / mobile / .http] -->|":5280"| G[Gateway<br/>YARP]
    G -->|"/api/**"| A[TicketHub API<br/>api:8080]
    G -.->|"sau này: /api/payments/**"| P[Payment service]
    A -->|RabbitMQ| N[Notification]
    I[Identity<br/>:7026] -.->|"khóa ký JWT (JWKS)"| G
    I -.-> A
```

| Gateway **làm** | Gateway **không làm** |
|---|---|
| Định tuyến, chọn đường nào mở (không route → 404, ví dụ `/hangfire`) | Nghiệp vụ (giá, tồn kho) |
| Kiểm JWT + scope theo route, chặn **trước** khi tới service | Phân quyền cần dữ liệu ("ban tổ chức của **sự kiện này**") |
| Rate limit, CORS, giới hạn kích thước request | Gọi nhiều service rồi ghép theo nghiệp vụ (để cho BFF / service riêng) |
| Ẩn cấu trúc bên trong, gắn header truy vết | Giữ trạng thái |

**Lưu ý**
- Đánh đổi: thêm **một hop mạng**; gateway chết là **cả hệ** không vào được.
- `/health` của gateway là health **của gateway** — gateway sống ≠ service phía sau sống (đã thấy: gateway 200, `/api/events` 502).
- **BFF** (backend for frontend): một gateway riêng cho mỗi loại client, được phép ghép dữ liệu cho client đó.
- Dồn nghiệp vụ vào gateway → gateway thành monolith mới.

→ README [2.Y](README.md#y-api-gateway-là-gì-buổi-66), [2.AD](README.md#ad-compose-một-cổng-ra-ngoài-buổi-66)

## 13. YARP: route, cluster, xác thực, rate limit

**Là gì** — **Route** (điều kiện khớp `Path` / `Methods` / header + chính sách + `ClusterId`) → **Cluster** (nhóm server cùng chạy một service, load balancing, health check) → **Destination** (địa chỉ cụ thể).

**Cú pháp**

```json
"ReverseProxy": {
  "Routes": {
    "events-public": { "ClusterId": "tickethub", "AuthorizationPolicy": "anonymous", "Match": { "Path": "/api/events/{**rest}", "Methods": [ "GET" ] } },
    "events-hub": { "ClusterId": "tickethub", "AuthorizationPolicy": "anonymous", "Match": { "Path": "/hubs/{**rest}" } },
    "hold-tickets": { "ClusterId": "tickethub", "AuthorizationPolicy": "tickethub.api", "RateLimiterPolicy": "hold-tickets", "Match": { "Path": "/api/orders", "Methods": [ "POST" ] } },
    "api": { "ClusterId": "tickethub", "AuthorizationPolicy": "tickethub.api", "Match": { "Path": "/api/{**rest}" } }
  },
  "Clusters": { "tickethub": { "Destinations": { "api": { "Address": "http://api:8080/" } } } }
}
```

```csharp
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(…);   // giống TicketHub #61: Authority, Audience, ValidTypes at+jwt
builder.Services.AddAuthorizationBuilder()
    .AddPolicy("tickethub.api", p => p.RequireAuthenticatedUser().RequireScope("tickethub.api"));
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("hold-tickets", http => RateLimitPartition.GetFixedWindowLimiter(
        http.User.FindFirst("sub")?.Value ?? http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromSeconds(10) }));
});
builder.Services.AddReverseProxy().LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();   // sau Authorization — cần biết sub để chia ngăn
app.MapReverseProxy();
```

**Sơ đồ**

```mermaid
sequenceDiagram
    participant C as Client
    participant G as Gateway
    participant A as TicketHub API
    C->>G: POST /api/orders (không token)
    G-->>C: 401 WWW-Authenticate: Bearer
    Note over A: không thấy request nào
    C->>G: POST /api/orders (Bearer token)
    G->>G: kiểm chữ ký, iss, aud, hạn, typ, scope
    G->>A: chuyển request + nguyên header Authorization
    A->>A: kiểm JWT lần nữa + policy Organizer
    A-->>G: 201
    G-->>C: 201
```

**Ví dụ (đo thật)**
- Route chưa có policy: `POST /api/orders` không token → 401 do **TicketHub** trả. Có policy: 401 do **gateway**, log `api` không có dòng nào.
- `GET /api/events` khớp cả `events-public` lẫn `api` → `events-public` (cụ thể hơn) thắng → 200 không token. Quên route công khai → **401** (không phải 404).
- Tên policy sai / chưa đăng ký → gateway **không khởi động**: `Authorization policy 'tickethub-api' not found for route 'api'`.
- 7 `POST /api/orders` → `400 ×5` (TicketHub trả, vẫn tính vào giới hạn) + `429 ×2` (gateway); 429 **không** có `Retry-After`.
- SignalR qua gateway: `negotiate` 200, WebSocket **101**.
- Gọi thẳng `api:8080` không token → **401** (TicketHub vẫn tự kiểm).

**Lưu ý**
- Route **không ghi** `AuthorizationPolicy` = cho qua (không có fallback policy) → ghi policy cho **mọi** route, kể cả `anonymous`. Tên có sẵn: `anonymous`, `default`.
- `{**rest}` giữ nguyên phần path còn lại + query. Ép thứ tự route: `"Order"`.
- Cấu hình ghi đè bằng biến môi trường: `ReverseProxy__Clusters__tickethub__Destinations__api__Address`. Sửa `appsettings.json` lúc chạy → YARP **tự nạp lại** (`Loading proxy data from config.`).
- Hai file appsettings phải dùng **cùng tên destination** — khác tên = gộp thành hai destination, chia tải sang cả hai.
- **Phòng thủ nhiều lớp**: service vẫn kiểm JWT (network nội bộ bị lọt, gateway cấu hình sai, service cần `sub`). Chi phí kiểm hai lần không đáng kể (khóa đã cache).
- Scope riêng mỗi service (`tickethub.api`, `payments.api`…) = quyền tối thiểu *(lý thuyết — Identity hiện chỉ có `tickethub.api`)*.
- Loại limiter: fixed window, sliding window, token bucket, concurrency. Muốn `Retry-After` → đọc `MetadataName.RetryAfter` trong `OnRejected`.

→ README [2.Z](README.md#z-yarp-route--cluster--destination-buổi-66), [2.AA](README.md#aa-xác-thực-tập-trung-buổi-66), [2.AB](README.md#ab-rate-limit-ở-gateway-buổi-66)

## 14. IP và Host thật sau gateway

**Là gì** — Gateway mở kết nối **mới** tới service → service thấy IP của gateway, `Host` của destination. YARP thêm `X-Forwarded-For` / `-Proto` / `-Host` (+ `traceparent`); service phải **chủ động tin** header đó.

**Cú pháp**

```csharp
var forwarded = new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost,
    ForwardLimit = 1
};
forwarded.KnownIPNetworks.Add(System.Net.IPNetwork.Parse("10.66.0.0/24"));   // .NET 10: KnownIPNetworks (trước: KnownNetworks)
app.UseForwardedHeaders(forwarded);   // đầu pipeline
```

**Ví dụ (đo thật)**

| | TicketHub thấy |
|---|---|
| Không xử lý | `client ::ffff:10.66.0.9` (IP gateway), `host api:8080` |
| `UseForwardedHeaders` + subnet tin cậy | `client 10.66.0.1` (IP thật nhìn từ gateway — máy dev là NAT của Docker), `host localhost:5280` |
| Client tự gửi `X-Forwarded-For: 1.2.3.4` | Không lọt — YARP **ghi đè** `X-Forwarded-*` |

**Lưu ý**
- Không khai báo proxy tin cậy → middleware **lặng lẽ bỏ qua** header (mặc định chỉ tin loopback) — cố ý, để không ai giả được IP.
- Compose cố định subnet để khai báo được: `networks: default: ipam: config: - subnet: 10.66.0.0/24`. Đổi subnet khi stack đang chạy → container mất tên service → `down` rồi `up`, hoặc `--force-recreate`.
- Rate limit / log theo IP ở service phía sau mà chưa xử lý header → mọi khách chung một IP.

→ README [2.AC](README.md#ac-gateway-sửa-gì-trên-request-buổi-66)

## 15. Resilience: timeout, retry, circuit breaker

**Là gì**

| Chiến lược | Chống lại | Lưu ý |
|---|---|---|
| **Timeout** | Bên kia treo → mình treo theo, cạn thread / kết nối | Mọi lời gọi qua mạng |
| **Retry** | Lỗi thoáng qua (mạng chập, 503, 429) | Chỉ khi **idempotent**; backoff + jitter |
| **Circuit breaker** | Bên kia chết hẳn → mỗi lời gọi vẫn chờ timeout, dội thêm tải | Nhiều lỗi → **ngắt** (lỗi ngay), một lúc sau thử lại (half-open) |
| Bulkhead / rate limiter | Một phụ thuộc chậm ăn hết tài nguyên | Giới hạn số request đồng thời |
| Fallback | Bên kia lỗi | Trả giá trị dự phòng / cache |

**Cú pháp**

```csharp
builder.Services.AddHttpClient<INotificationClient, NotificationClient>(c => c.BaseAddress = baseUrl)
    .AddStandardResilienceHandler(o =>
    {
        o.Retry.MaxRetryAttempts = 2;
        o.AttemptTimeout.Timeout = TimeSpan.FromSeconds(5);
        o.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(15);
        // o.Retry.DisableForUnsafeHttpMethods();   // không retry POST / PUT / PATCH / DELETE
    });
```

**Sơ đồ** — năm lớp của `AddStandardResilienceHandler` (ngoài → trong) và retry chồng lớp:

```mermaid
flowchart LR
    RL["Rate limiter<br/>1000 đồng thời"] --> TT["Total timeout<br/>30 giây"] --> R["Retry<br/>3 lần, exponential + jitter"] --> CB["Circuit breaker<br/>10% lỗi / 30 giây, ≥100 request"] --> AT["Attempt timeout<br/>10 giây"] --> S[Service]
```

```mermaid
flowchart LR
    H["Hangfire<br/>10 lượt"] --> P["Polly trong HttpClient<br/>1 + 3 lần"] --> N[Notification]
```

**Ví dụ (đo thật)** — Notification trả 500 (SMTP tắt):

| Cấu hình client | Số POST trong **một** lượt Hangfire |
|---|---|
| Không Polly (`HttpClient.Timeout` 10 giây) | **1** |
| `AddStandardResilienceHandler()` mặc định | **4** (cách ~6–8 giây) → tối đa 10 × 4 = **40** lời gọi cho một email |
| Retry 2, `AttemptTimeout` 5 giây, `TotalRequestTimeout` 15 giây | **2** — lần ba bị tổng thời gian cắt (`The operation didn't complete within the allowed timeout`) |

- `HttpClient.Timeout = 10s` rồi thêm handler → đọc ra `-00:00:00.0010000` (vô hạn), 4 lần gọi kéo dài 22 giây không bị cắt.
- `AttemptTimeout` 20 giây với `SamplingDuration` mặc định 30 giây → `OptionsValidationException … at least double of an attempt timeout` → `Hosting failed to start`.

**Lưu ý**
- Retry chồng lớp **nhân** số lần gọi (A → B → C mỗi tầng 3 → 27 lần ở C) → **retry storm**. Lớp ngoài, bền (Hangfire, queue) lo lỗi kéo dài; lớp trong (Polly) ít lần, tổng thời gian ngắn — giữ chút retry trong để lỗi vài trăm ms tự khỏi ngay.
- Handler đặt **`HttpClient.Timeout` = vô hạn** → giới hạn bằng `TotalRequestTimeout`.
- `SamplingDuration` ≥ 2 × `AttemptTimeout`, kiểm lúc khởi động.
- Handler chuẩn retry **mọi method** kể cả `POST` → chỉ an toàn khi bên nhận idempotent (`orderId`, `Idempotency-Key` #41); không thì `DisableForUnsafeHttpMethods()`.
- Circuit breaker mặc định cần **100** request / 30 giây mới xét → lưu lượng nhỏ gần như không bao giờ ngắt (hạ `MinimumThroughput`).
- Chỉ thêm **một** resilience handler cho mỗi client, không chồng handler.

→ README [2.AE](README.md#ae-ôn-nhanh-41--ba-chiến-lược-buổi-67), [2.AF](README.md#af-retry-chồng-nhiều-lớp-buổi-67), [2.AG](README.md#ag-addstandardresiliencehandler-buổi-67)

## 16. Gateway: timeout và health check

**Là gì** — YARP mặc định chờ service **100 giây** (`ActivityTimeout`) và **không retry**. **Active health check**: gateway tự gọi `/health` của từng destination theo chu kỳ. **Passive**: đánh giá từ chính request thật. `AvailableDestinationsPolicy` quyết định destination nào được dùng.

**Cú pháp**

```json
"Clusters": {
  "tickethub": {
    "HttpRequest": { "ActivityTimeout": "00:00:10" },
    "HealthCheck": {
      "AvailableDestinationsPolicy": "HealthyAndUnknown",
      "Active": { "Enabled": true, "Interval": "00:00:05", "Timeout": "00:00:02", "Policy": "ConsecutiveFailures", "Path": "/health" }
    },
    "Destinations": { "api": { "Address": "http://api:8080/" } }
  }
}
```

**Ví dụ (đo thật)** — `docker compose pause api`:

| Cấu hình cluster | Khách nhận |
|---|---|
| Mặc định | 504 sau **100 giây** |
| `ActivityTimeout` 10 giây | 504 sau 10 giây |
| + `HealthCheck.Active` (`HealthyOrPanic` mặc định) | Log `Unhealthy` nhưng **vẫn** 504 / 10 giây |
| + `HealthyAndUnknown` | Lần đầu 504 (10 giây), từ ~13 giây: **503 trong ~4 ms**; `unpause` → 200 |

| Mã | Nghĩa |
|---|---|
| 502 Bad Gateway | Service **từ chối kết nối** / phản hồi hỏng (service tắt hẳn) |
| 504 Gateway Timeout | Kết nối được, **không trả lời kịp** |
| 503 Service Unavailable | Gateway biết trước **không còn destination** dùng được |
| 408 Request Timeout | **Client** gửi request quá chậm — ngược chiều, không phải lỗi phía sau |

**Lưu ý**
- **`HealthyOrPanic`** (mặc định): không còn destination khỏe → "hoảng", dùng tất cả (health check có thể sai, chặn hết là tự gây sập). Với **một** destination nghĩa là health check không đổi gì. **`HealthyAndUnknown`**: không còn → 503 ngay.
- Với nhiều destination, health check giúp bỏ qua instance chết — circuit breaker ở mức gateway.
- Gateway **không retry `POST`**: request có thể đã xử lý (giữ vé) rồi mới timeout; retry ở gateway chỉ cho request idempotent.

→ README [2.AH](README.md#ah-gateway--service-timeout-và-health-check-yarp-buổi-67)

---

## 17. Toàn cảnh TicketHub sau mục 26

```mermaid
flowchart LR
    C[Client<br/>.http / trình duyệt] -->|":5280"| G[Gateway YARP<br/>JWT, rate limit, timeout, health check]
    G -->|"http://api:8080"| A[TicketHub API<br/>modular monolith]
    A -->|"publish OrderConfirmedEvent"| R[(RabbitMQ<br/>exchange → queue)]
    R -->|consume| N[Notification<br/>DB riêng, email_log]
    N -->|SMTP| M[Mailpit]
    A -.->|"Transport = Http / Grpc<br/>job Hangfire"| N
    A -->|"Polly + Idempotency-Key"| P[Cổng thanh toán]
    I[Identity :7026] -.->|JWKS| G
    I -.-> A
```

| Buổi | Thêm gì |
|---|---|
| #62 | Notification thành **service**: project / process / database / image riêng; REST qua job Hangfire |
| #63 | Cùng lời gọi bằng **gRPC** (`.proto`, HTTP/2) |
| #64 | **RabbitMQ + MassTransit**: TicketHub publish, Notification consume (`Notification:Transport = Bus`) |
| #65 | Retry, `_error`, Move messages, **idempotent khi nhận trùng cùng lúc** |
| #66 | **API Gateway** YARP: một cửa vào, JWT theo route, rate limit, forwarded headers |
| #67 | Retry chồng lớp, `AddStandardResilienceHandler`, timeout + health check ở gateway |

**Mỗi cạnh chịu lỗi bằng gì**

| Cạnh | Timeout | Retry | Ngắt sớm | Còn hở |
|---|---|---|---|---|
| Client → gateway | Do client | Do client | Rate limit 429 | — |
| Gateway → `api` | 10 giây | Không (đúng) | Health check → 503 | Một instance `api` = chết là cả hệ chết |
| `api` → cổng thanh toán | 3 giây / lần, 20 giây tổng (#41) | 3 lần + `Idempotency-Key` | Circuit breaker | — |
| `api` → Identity (JWKS) | Mặc định | — | Khóa được cache | Identity chết lâu + xoay khóa → 401 *(suy luận)* |
| `api` → RabbitMQ (publish) | **Không** — chờ kết nối mãi | Kết nối lại tự động | — | **Request treo, event mất** → Outbox #68 |
| `api` → Notification (HTTP / gRPC) | 15 giây tổng, 5 giây / lần / deadline 10 giây | Polly 2 + Hangfire 10 | Circuit breaker mặc định (ít khi ngắt) | — |
| Notification → SMTP | MailKit mặc định | MassTransit 1 / 5 / 15 giây | — | — |
| Notification nhận message | — | Queue giữ message | — | — |

→ README [2.AI](README.md#ai-bảng-các-cạnh-trong-tickethub-buổi-67)

## 18. Compose mẫu

```yaml
x-app-env: &app-env
  Notification__Transport: Bus
  ConnectionStrings__RabbitMq: amqp://<user>:***@rabbitmq:5672

services:
  rabbitmq:
    image: rabbitmq:4.4.1-management-alpine
    hostname: rabbitmq                     # dữ liệu theo tên node
    ports: ["5672:5672", "15672:15672"]
    volumes:
      - rabbitmqdata:/var/lib/rabbitmq
      - ./rabbitmq/enabled_plugins:/etc/rabbitmq/enabled_plugins:ro
    healthcheck:
      test: ["CMD", "rabbitmq-diagnostics", "-q", "ping"]

  notification:
    build:
      context: src/Services/Notification   # build context riêng + .dockerignore riêng
    ports: ["5300:8080", "5301:8081"]      # REST (Http1) + gRPC (Http2)
    depends_on:
      rabbitmq: { condition: service_healthy }

  api:
    # không ports — chỉ vào qua gateway
    environment:
      <<: *app-env
      ForwardedHeaders__KnownNetwork: 10.66.0.0/24

  gateway:
    build:
      context: src/Gateway
    ports: ["${API_PORT:-5280}:8080"]
    environment:
      Identity__MetadataAddress: https://host.docker.internal:7026/.well-known/openid-configuration
      Identity__AcceptAnyServerCertificate: "true"   # chỉ máy dev
    depends_on:
      api: { condition: service_healthy }

networks:
  default:
    ipam:
      config:
        - subnet: 10.66.0.0/24
```

- File `rabbitmq/enabled_plugins`: `[rabbitmq_management,rabbitmq_shovel,rabbitmq_shovel_management].` — bật bằng `rabbitmq-plugins enable` trong container sẽ mất khi tạo lại container.
- Image alpine bật InvariantGlobalization → `GetCultureInfo("vi-VN")` ném `CultureNotFoundException` (chỉ trong container).
- Đừng `docker exec … rabbitmqctl` ngay khi container vừa tạo — tạo `.erlang.cookie` bằng root → server không đọc được (`eacces`); đợi `Server startup complete`.

→ README [2.AD](README.md#ad-compose-một-cổng-ra-ngoài-buổi-66)

## 19. Lệnh hay dùng

```powershell
docker compose up -d --build                          # cả hệ thống
docker compose up -d --build notification             # dựng lại một service
docker compose up -d --force-recreate                 # sau khi đổi network / subnet
docker compose logs -f notification
docker compose pause api; docker compose unpause api  # giả lập service treo
docker compose exec gateway wget -S -qO- http://api:8080/api/organizer/events   # gọi thẳng trong network

.\scripts\get-test-token.ps1                          # token thử (client_credentials)
.\scripts\publish-order-confirmed.ps1 -Count 5        # 5 message cùng orderId
.\scripts\publish-order-confirmed.ps1 -Email "khong-phai-email"

# gRPC bằng tay (cần AddGrpcReflection)
docker run --rm fullstorydev/grpcurl:v1.9.3 -plaintext host.docker.internal:5301 list
docker run --rm fullstorydev/grpcurl:v1.9.3 -plaintext host.docker.internal:5301 describe tickethub.notification.v1.Notifications

# Notification thứ hai trên máy, đổi cổng bằng tham số dòng lệnh (thắng appsettings)
dotnet run --project src/Services/Notification/TicketHub.Notification.Api -- --Kestrel:Endpoints:Http:Url=http://localhost:5310 --Kestrel:Endpoints:Grpc:Url=http://localhost:5311

# đo timeout gateway
Measure-Command { try { Invoke-WebRequest http://localhost:5280/api/events -UseBasicParsing -TimeoutSec 130 } catch { $_.Exception.Response.StatusCode } }
```

- PowerShell 5.1: dấu `"` trong JSON truyền cho `docker run` phải viết `\"`.
- Giao diện: RabbitMQ http://localhost:15672 · Mailpit http://localhost:8025 · Seq http://localhost:8081 · Hangfire (chỉ Development) http://localhost:5200/hangfire.

---

## 20. REST, gRPC hay message

| | REST (HTTP + JSON) | gRPC | Message (RabbitMQ + MassTransit) |
|---|---|---|---|
| Kiểu | Đồng bộ, request / response | Đồng bộ, unary + streaming | **Bất đồng bộ**, fire-and-forget |
| Hợp đồng | Quy ước URL + JSON (OpenAPI) | `.proto` bắt buộc, sinh code, sai kiểu = lỗi build | Lớp message, khớp theo `namespace:TênLớp` |
| Dữ liệu (đo, một đơn) | 213 byte | **93 byte** | 1231 byte (envelope) |
| Giao thức | HTTP/1.1 hoặc 2 | **HTTP/2** bắt buộc | AMQP 0-9-1 |
| Lỗi | HTTP status | gRPC status | Exception → retry → `_error` |
| Bên nhận tắt | Lời gọi lỗi | Lời gọi lỗi (`Unavailable`) | Message **chờ** trong queue |
| Coupling | Thời gian + địa chỉ | Thời gian + địa chỉ + file `.proto` | Chỉ broker + hợp đồng message |
| Trình duyệt / bên thứ ba | Gọi thẳng, dễ thử (curl, `.http`), cache HTTP | Cần gRPC-Web | Không |
| Hợp với | API công khai, webhook | Nội bộ service ↔ service, hợp đồng chặt, streaming | Event, việc phụ, nhiều bên nhận |

TicketHub: API cho khách giữ REST; TicketHub → Notification là nội bộ (gRPC hợp lý), cuối cùng thay bằng message vì không ai cần chờ email. → README [2.M](README.md#m-khi-nào-chọn-grpc-buổi-63)

## 21. Bảng cấu hình và mặc định

**`AddStandardResilienceHandler`** (Microsoft.Extensions.Http.Resilience)

| Lớp (ngoài → trong) | Thuộc tính | Mặc định |
|---|---|---|
| Rate limiter | `RateLimiter` | 1000 permit đồng thời, queue 0 |
| Total timeout | `TotalRequestTimeout.Timeout` | 30 giây |
| Retry | `Retry.MaxRetryAttempts` / `BackoffType` / `UseJitter` / `Delay` | 3 / Exponential / true / 2 giây |
| Circuit breaker | `FailureRatio` / `MinimumThroughput` / `SamplingDuration` / `BreakDuration` | 10% / 100 / 30 giây / 5 giây |
| Attempt timeout | `AttemptTimeout.Timeout` | 10 giây |
| Lỗi được xử lý | — | HTTP ≥ 500, 408, 429, `HttpRequestException`, `TimeoutRejectedException` |
| `HttpClient.Timeout` | — | bị đặt vô hạn |

**YARP cluster**

| Khóa | Mặc định | Ghi chú |
|---|---|---|
| `HttpRequest.ActivityTimeout` | 100 giây | Không nhận dữ liệu quá ngần này → 504 |
| `HealthCheck.AvailableDestinationsPolicy` | `HealthyOrPanic` | `HealthyAndUnknown` → 503 khi hết destination |
| `HealthCheck.Active.Enabled` | false | |
| `HealthCheck.Active.Interval` / `Timeout` | 15 giây / 10 giây | |
| `HealthCheck.Active.Policy` | — (bắt buộc) | `ConsecutiveFailures`, ngưỡng metadata `ConsecutiveFailuresHealthPolicy.Threshold` = 2 |
| `HealthCheck.Passive.Policy` | — | `TransportFailureRate` (mặc định 30% lỗi trong cửa sổ 1 phút, ≥ 10 request) |
| `LoadBalancingPolicy` | `PowerOfTwoChoices` | `RoundRobin`, `LeastRequests`, `Random`, `FirstAlphabetical` |
| Route `AuthorizationPolicy` | không có = cho qua | `anonymous`, `default`, tên policy đã đăng ký |
| Retry | không | |

**MassTransit (RabbitMQ)**

| Thứ | Mặc định / cú pháp |
|---|---|
| Retry | Không có — lỗi là vào `_error` |
| Exchange | durable, **fanout**; tên `namespace:TênLớp` |
| Tên queue | Theo endpoint name formatter (`SetKebabCaseEndpointNameFormatter`: `OrderConfirmedConsumer` → `order-confirmed`) |
| Queue phụ | `<queue>_error`, `<queue>_skipped` |
| `PrefetchCount` | Theo số CPU |
| Publish | Chờ publisher confirm của broker |
| Health check | `masstransit-bus`: mất kết nối = `Degraded` |

**`ForwardedHeadersOptions`**

| Thuộc tính | Mặc định |
|---|---|
| `ForwardedHeaders` | `None` — phải chọn |
| `ForwardLimit` | 1 |
| `KnownProxies` / `KnownIPNetworks` | Chỉ loopback |

**Kestrel endpoint `Protocols`**: `Http1` · `Http2` · `Http1AndHttp2` (mặc định; không TLS thì chỉ HTTP/1.1) · `Http1AndHttp2AndHttp3`.

**gRPC status code hay gặp**

| Code | Khi nào |
|---|---|
| `OK` | Thành công |
| `InvalidArgument` | Dữ liệu bên gọi sai (server tự ném) |
| `NotFound` / `AlreadyExists` / `PermissionDenied` / `Unauthenticated` | Như tên |
| `DeadlineExceeded` | Quá deadline |
| `Unavailable` | Không kết nối được — thường đáng retry |
| `Unknown` | Server ném exception thường |
| `Internal` | Lỗi nội bộ / giao thức (`HTTP_1_1_REQUIRED`) |
| `ResourceExhausted` | Hết quota / quá giới hạn |

## 22. Bẫy hay gặp

| Triệu chứng | Nguyên nhân | Cách sửa | README |
|---|---|---|---|
| Notification chết → thanh toán lỗi | Gọi service khác **trong** request chính | Job / message | [4.A](README.md#a-gọi-service-khác-đồng-bộ-trong-request-chính-buổi-62) |
| Gửi email / trừ tiền hai lần | Retry khi bên nhận không idempotent | Khóa nghiệp vụ, `Idempotency-Key` | [4.B](README.md#b-retry-mà-bên-nhận-không-idempotent-buổi-62) |
| Đổi bảng là vỡ service kia | Dùng chung database / bảng | Gửi dữ liệu kèm yêu cầu | [4.C](README.md#c-dùng-chung-database--bảng-giữa-các-service-buổi-62) |
| Đổi DTO phải deploy cả hai | Chung project DTO / Domain | Mỗi bên một DTO, hợp đồng là JSON | [4.D](README.md#d-dùng-chung-project-dto--domain-giữa-các-service-buổi-62) |
| `CultureNotFoundException` chỉ trong container | Alpine InvariantGlobalization | Tự định dạng / cài ICU | [4.E](README.md#e-cultureinfo-trong-image-alpine-buổi-62) |
| `client.SendAsync(message)` không biên dịch | MailKit 5 đổi API | `SendAsync(new SendRequest(message), ct)` | [4.F](README.md#f-mailkit-5-đổi-api-gửi-buổi-62) |
| `Could not resolve type`, mất lượt retry | Hai server Hangfire khác phiên bản chung storage | Cùng phiên bản, tắt bản cũ | [4.G](README.md#g-hai-server-hangfire-khác-phiên-bản-dùng-chung-storage-buổi-62) |
| 404 → 403 khi chạy trong compose | Endpoint `/api/dev` chỉ có ở Development | Chuẩn bị dữ liệu sẵn trong DB | [4.H](README.md#h-container-production-không-có-endpoint-dev-buổi-62) |
| `deadline exceeded` / `HTTP_1_1_REQUIRED` | gRPC trên cổng `Http1AndHttp2` không TLS | Endpoint `Protocols: Http2` riêng | [4.I](README.md#i-grpc-không-tls-trên-cổng-mặc-định-buổi-63) |
| Client cũ đọc sai dữ liệu, không lỗi | Đổi / dùng lại field number | Giữ số, `reserved` | [4.J](README.md#j-đổi--dùng-lại-field-number-buổi-63) |
| grpcurl in `{}`, không phân biệt false / thiếu | Proto3 không gửi giá trị mặc định | `optional` / wrapper | [4.K](README.md#k-tin-vào-giá-trị-mặc-định-buổi-63) |
| `CS0234` với `Notifications.NotificationsClient` | Tên service trùng namespace | Bí danh `using` | [4.L](README.md#l-tên-service-trùng-namespace-buổi-63) |
| Server treo → client chờ mãi | Không đặt deadline | Luôn truyền `deadline:` | [4.M](README.md#m-không-đặt-deadline-buổi-63) |
| Client chỉ nhận `Unknown` | Server ném exception thường | `RpcException` với status đúng | [4.N](README.md#n-ném-exception-thường-ở-server-buổi-63) |
| Message vào `_skipped` / mất, không log | Lệch namespace / tên lớp | Cùng namespace / `[MessageUrn]` | [4.O](README.md#o-lệch-namespace--tên-lớp-của-message-buổi-64) |
| Message đầu tiên mất | Publish khi chưa ai subscribe | Consumer khởi động trước / tạo topology khi deploy | [4.P](README.md#p-publish-khi-chưa-có-ai-subscribe-buổi-64) |
| Request treo, event mất | RabbitMQ tắt lúc publish | Outbox (#68) | [4.Q](README.md#q-rabbitmq-tắt--request-treo-event-mất-buổi-64) |
| Tạo lại container → mất queue | Thiếu `hostname` | `hostname: rabbitmq` | [4.R](README.md#r-không-đặt-hostname-cho-container-rabbitmq-buổi-64) |
| Lỗi một lần là vào `_error` | Consumer ném exception, mặc định không retry | `UseMessageRetry` | [4.S](README.md#s-consumer-ném-exception-buổi-64), [4.X](README.md#x-mặc-định-không-retry-buổi-65) |
| Mất RabbitMQ mà `/health` vẫn 200 | `Degraded` vẫn là 200 | Theo dõi trạng thái chi tiết | [4.T](README.md#t-health-check-degraded-vẫn-là-200-buổi-64) |
| `port is already allocated` khi scale | Consumer có `ports` cố định | Bỏ `ports` | [4.U](README.md#u-scale-consumer-khi-cổng-máy-cố-định-buổi-64) |
| RabbitMQ thoát, `.erlang.cookie: eacces` | `docker exec rabbitmqctl` quá sớm | Đợi `Server startup complete` | [4.V](README.md#v-docker-exec--rabbitmqctl-ngay-khi-container-vừa-tạo-buổi-64) |
| Không rõ ai tạo exchange | Cả hai bên đều tạo được | Chỉ consumer tạo queue — xem 4.P | [4.W](README.md#w-hai-bên-cùng-tạo-exchange--bên-nào-cũng-được-buổi-64) |
| Retry vô ích, giữ slot | Retry lỗi vĩnh viễn | `Ignore<T>(điều kiện)` | [4.Y](README.md#y-retry-mọi-thứ-buổi-65) |
| `Ignore` không có tác dụng | Đoán sai exception | Đọc `MT-Fault-ExceptionType` thật | [4.Z](README.md#z-đoán-sai-exception-buổi-65) |
| Retry 1 + 5 + 15 mà mất 42 giây | Thời gian mỗi lần thử lỗi cộng thêm | Tính cả thời gian thử | [4.AA](README.md#aa-thời-gian-retry--tổng-khoảng-chờ-buổi-65) |
| Chạy song song vẫn gửi trùng | SELECT rồi INSERT | `INSERT … ON CONFLICT DO NOTHING` trong transaction | [4.AB](README.md#ab-kiểm-tra-rồi-ghi-không-idempotent-khi-chạy-song-song-buổi-65) |
| Test race vài lần thấy đúng | Race phụ thuộc thời điểm (5 / 1 / 1) | Hiểu vì sao đúng | [4.AC](README.md#ac-test-race-vài-lần-thấy-đúng-buổi-65) |
| Log đầy `fail` giả | Bắt `DbUpdateException` cho trùng khóa | `ON CONFLICT DO NOTHING` | [4.AD](README.md#ad-bắt-dbupdateexception-cho-trùng-khóa-buổi-65) |
| Message quay lại `_error` | Move khi chưa sửa nguyên nhân | Sửa trước, chuyển sau | [4.AE](README.md#ae-chuyển-_error-về-khi-chưa-sửa-nguyên-nhân-buổi-65) |
| Plugin mất sau khi tạo lại container | `rabbitmq-plugins enable` trong container | Gắn file `enabled_plugins` | [4.AF](README.md#af-plugin-bật-bằng-rabbitmq-plugins-enable-trong-container-buổi-65) |
| Gateway cho qua không cần token | Route thiếu `AuthorizationPolicy` | Ghi policy cho mọi route | [4.AG](README.md#ag-route-thiếu-authorizationpolicy--mở-buổi-66) |
| Khách vãng lai 401 ở `/api/events` | Quên route công khai | Route `anonymous` cụ thể hơn | [4.AH](README.md#ah-quên-route-công-khai-buổi-66) |
| Gateway không khởi động | Gõ sai / chưa đăng ký tên policy | Trùng tên `AddPolicy` | [4.AI](README.md#ai-gõ-sai-tên-policy-buổi-66) |
| Gọi thẳng service không cần token | Chỉ kiểm ở gateway | Service vẫn kiểm JWT | [4.AJ](README.md#aj-chỉ-kiểm-ở-gateway-buổi-66) |
| Gateway 200 mà API chết (502) | Tin `/health` của gateway | Health từng service / active health check | [4.AK](README.md#ak-tin-health-của-gateway-buổi-66) |
| Service thấy IP gateway | Chưa xử lý forwarded headers | `UseForwardedHeaders` + `KnownIPNetworks` | [4.AL](README.md#al-ip-client-ở-service-phía-sau-buổi-66) |
| Mọi người chung một ngăn rate limit | `UseRateLimiter` trước `UseAuthentication` | Đặt sau `UseAuthorization` | [4.AM](README.md#am-useratelimiter-trước-useauthentication-buổi-66) |
| `dotnet publish --no-restore` lỗi | Build context riêng thiếu `.dockerignore` | `.dockerignore` mỗi context | [4.AN](README.md#an-project-mới-thiếu-dockerignore-buổi-66) |
| `migrate` không thấy `db` | Đổi subnet khi stack đang chạy | `down` rồi `up` / `--force-recreate` | [4.AO](README.md#ao-đổi-subnet--network-khi-stack-đang-chạy-buổi-66) |
| Gateway thành monolith mới | Nghiệp vụ trong gateway | Chỉ giữ việc chung | [4.AP](README.md#ap-nghiệp-vụ-trong-gateway-buổi-66) |
| 40 lời gọi cho một email | Retry ở mọi lớp | Lớp ngoài bền, lớp trong ngắn | [4.AQ](README.md#aq-retry-ở-mọi-lớp-buổi-67) |
| `HttpClient.Timeout` không cắt | Handler đặt vô hạn | `TotalRequestTimeout` | [4.AR](README.md#ar-tin-httpclienttimeout-khi-đã-có-resilience-handler-buổi-67) |
| `OptionsValidationException`, app không lên | `SamplingDuration` < 2 × `AttemptTimeout` | Tăng `SamplingDuration` | [4.AS](README.md#as-đổi-một-tham-số-quên-ràng-buộc-buổi-67) |
| Giữ vé hai lần | Retry request không idempotent | Retry chỉ khi chống trùng; gateway không retry `POST` | [4.AT](README.md#at-retry-request-không-idempotent-buổi-67) |
| Khách chờ 100 giây rồi 504 | Không timeout ở gateway | `ActivityTimeout` | [4.AU](README.md#au-không-timeout-ở-gateway-buổi-67) |
| Destination chết vẫn nhận request | `HealthyOrPanic` mặc định | `HealthyAndUnknown` / nhiều destination | [4.AV](README.md#av-bật-health-check-rồi-tưởng-đã-ngắt-sớm-buổi-67) |
| Circuit breaker không bao giờ ngắt | `MinimumThroughput` 100 / 30 giây | Hạ `MinimumThroughput` | [4.AW](README.md#aw-circuit-breaker-mặc-định-không-bao-giờ-ngắt-ở-lưu-lượng-thấp-buổi-67) |
| `Intervals(1, 5, 15)` thử lại ngay | Overload `int` là mili-giây | `TimeSpan.FromSeconds(...)` | [2.V](README.md#v-retry-thử-lại-ngay-trong-consumer-buổi-65) |
| Hai destination khi chỉ muốn một | Hai file appsettings khác tên destination | Cùng tên destination | [2.Z](README.md#z-yarp-route--cluster--destination-buổi-66) |
| VS ghi đè file bằng bản cũ | File đang mở trong VS bị sửa ngoài | Tải lại file trước khi sửa / lưu | — |

## 23. Câu hỏi phỏng vấn

1. **Khi nào gọi đồng bộ, khi nào dùng message?** Cần kết quả ngay để trả lời người dùng → HTTP / gRPC. Việc phụ, chậm, chỉ báo "đã xảy ra" → message / job. Gọi đồng bộ trong request chính tạo temporal coupling: B chết thì A lỗi theo (TicketHub: email không gửi trong request thanh toán). → [2](#2-đồng-bộ-hay-bất-đồng-bộ)
2. **Service khác module thế nào? Vì sao không dùng chung database / DTO?** Service có process, database, image riêng, gọi qua mạng. Đọc bảng service khác = dính schema; chung project DTO = deploy dính nhau. → [1](#1-service-khác-module-thế-nào)
3. **REST và gRPC khác nhau thế nào? Khi nào chọn gRPC?** gRPC: `.proto` sinh code, Protobuf nhị phân (93 vs 213 byte), HTTP/2, streaming, status code riêng, deadline. Chọn cho nội bộ service ↔ service; REST cho API công khai, trình duyệt, dễ thử, cache HTTP. → [4](#4-grpc-và-file-proto), [20](#20-rest-grpc-hay-message)
4. **Sửa `.proto` thế nào để không phá client cũ?** Chỉ field number lên đường truyền: đổi tên an toàn, không đổi / tái dùng số, bỏ trường thì `reserved`, thêm trường số mới. Proto3 không gửi giá trị mặc định. → [4](#4-grpc-và-file-proto)
5. **Vì sao gRPC không TLS cần cổng chỉ HTTP/2?** Chọn HTTP/2 trên cổng dùng chung cần ALPN, mà ALPN nằm trong bắt tay TLS; không TLS thì cổng `Http1AndHttp2` chỉ nói HTTP/1.1 → cần cổng `Http2` (h2c). → [5](#5-grpc-http2-lỗi-deadline)
6. **Deadline trong gRPC là gì?** Thời điểm tuyệt đối gửi kèm lời gọi; quá thì `DeadlineExceeded` và server nhận token bị hủy. Không đặt = chờ mãi. → [5](#5-grpc-http2-lỗi-deadline)
7. **Exchange, queue, binding là gì? Các loại exchange?** Producer gửi vào exchange (không lưu), exchange chép sang queue đã bind, consumer ack thì xóa. fanout / direct / topic / headers. Không binding → message mất. → [6](#6-rabbitmq-exchange-queue-binding-ack)
8. **`Publish` và `Send` khác nhau thế nào?** Publish = event, 0..n bên nhận, bên phát không biết ai. Send = command tới đúng một queue, bên gửi phải biết địa chỉ. → [7](#7-masstransit-publish-và-consume)
9. **RabbitMQ tắt lúc thanh toán thì sao? Vì sao cần Outbox?** `Publish` chờ kết nối mãi → request treo, đơn đã lưu nhưng event mất: DB và broker là hai hệ không chung transaction. Outbox ghi event cùng transaction rồi gửi sau. → [7](#7-masstransit-publish-và-consume)
10. **Competing consumers và fan-out?** Cùng queue, nhiều instance → mỗi message một instance (scale, đo 2 / 2). Mỗi service một queue bind vào exchange → mỗi service một bản. → [9](#9-competing-consumers-và-fan-out)
11. **Vì sao chỉ có at-least-once? Idempotent dựa vào gì?** Xử lý và ack không nguyên tử; broker chọn giao lại thay vì xóa. Khóa theo nghiệp vụ (`orderId`), vì publish lại sinh `MessageId` mới. → [10](#10-at-least-once-và-idempotent-consumer)
12. **"SELECT kiểm tra rồi gửi" có chống trùng được không?** Không — song song cả hai cùng thấy "chưa" (đo 5 / 1 / 1). Giữ chỗ bằng `INSERT … ON CONFLICT DO NOTHING` trong transaction trước khi gửi; DB constraint là người gác cổng. → [10](#10-at-least-once-và-idempotent-consumer)
13. **Lỗi nào nên retry? Retry khác redelivery? Dead-letter queue là gì?** Retry lỗi tạm thời, `Ignore` lỗi do chính message. Retry trong bộ nhớ (giây) vs redelivery trả về broker (phút, sống qua restart). Hết lượt → `_error` + `MT-Fault-*` + `Fault<T>`; sửa nguyên nhân rồi Move messages. → [11](#11-retry-redelivery-dead-letter-queue)
14. **API Gateway làm gì, không làm gì? Khác reverse proxy?** Định tuyến, JWT theo route, rate limit, CORS, ẩn cấu trúc; không nghiệp vụ, không phân quyền theo dữ liệu, không ghép dữ liệu (BFF). Gateway = reverse proxy + việc chung. → [12](#12-api-gateway)
15. **Gateway đã kiểm JWT sao service vẫn kiểm?** Phòng thủ nhiều lớp: network nội bộ có thể bị lọt, gateway cấu hình sai (route thiếu policy = cho qua), service cần `sub` từ token. → [13](#13-yarp-route-cluster-xác-thực-rate-limit)
16. **Sau gateway service thấy IP gì? Sửa thế nào?** IP gateway; bật `UseForwardedHeaders` và khai báo proxy tin cậy (`KnownIPNetworks`), không khai báo thì header bị bỏ qua. Rate limit đặt ở gateway, chia ngăn theo `sub`. → [14](#14-ip-và-host-thật-sau-gateway)
17. **Retry, timeout, circuit breaker — dùng trong .NET thế nào?** `AddStandardResilienceHandler`: rate limiter → total timeout 30 giây → retry 3 → circuit breaker → attempt timeout 10 giây; `HttpClient.Timeout` bị đặt vô hạn. → [15](#15-resilience-timeout-retry-circuit-breaker)
18. **Retry nhiều lớp có vấn đề gì?** Số lần gọi nhân lên (10 × 4 = 40; 3 × 3 × 3 = 27) → retry storm. Lớp ngoài bền lo lỗi lâu, lớp trong ít lần; chỉ retry khi idempotent. → [15](#15-resilience-timeout-retry-circuit-breaker)
19. **502, 503, 504 khác nhau thế nào? Gateway làm gì khi service treo?** 502 từ chối kết nối, 504 không trả lời kịp, 503 biết trước không còn destination. Đặt `ActivityTimeout`, health check + `HealthyAndUnknown`; không retry `POST`. → [16](#16-gateway-timeout-và-health-check)
20. **Vì sao YARP mặc định vẫn gửi vào destination Unhealthy?** `HealthyOrPanic`: hết destination khỏe thì dùng tất cả, vì health check có thể sai và chặn hết là tự gây sập. → [16](#16-gateway-timeout-và-health-check)

## 24. Nguồn

- gRPC trên .NET: https://learn.microsoft.com/aspnet/core/grpc/ · so sánh với HTTP API: https://learn.microsoft.com/aspnet/core/grpc/comparison · deadline và hủy: https://learn.microsoft.com/aspnet/core/grpc/deadlines-cancellation · Kestrel endpoint / HTTP/2: https://learn.microsoft.com/aspnet/core/fundamentals/servers/kestrel/endpoints
- gRPC — status code: https://grpc.io/docs/guides/status-codes/ · Protocol Buffers (proto3, `reserved`, cập nhật message): https://protobuf.dev/programming-guides/proto3/
- RabbitMQ — AMQP concepts: https://www.rabbitmq.com/tutorials/amqp-concepts · dead letter exchange: https://www.rabbitmq.com/docs/dlx · quorum queue: https://www.rabbitmq.com/docs/quorum-queues · shovel: https://www.rabbitmq.com/docs/shovel
- MassTransit — tài liệu: https://masstransit.io/documentation/concepts · exceptions / retry / redelivery: https://masstransit.io/documentation/concepts/exceptions · RabbitMQ transport: https://masstransit.io/documentation/configuration/transports/rabbitmq
- YARP: https://learn.microsoft.com/aspnet/core/fundamentals/servers/yarp/yarp-overview · health check: https://learn.microsoft.com/aspnet/core/fundamentals/servers/yarp/dests-health-checks · authorization: https://learn.microsoft.com/aspnet/core/fundamentals/servers/yarp/authn-authz · timeout: https://learn.microsoft.com/aspnet/core/fundamentals/servers/yarp/timeouts
- Resilience HTTP (`AddStandardResilienceHandler`): https://learn.microsoft.com/dotnet/core/resilience/http-resilience · Polly: https://www.pollydocs.org/
- Forwarded headers sau proxy: https://learn.microsoft.com/aspnet/core/host-and-deploy/proxy-load-balancer · rate limiting: https://learn.microsoft.com/aspnet/core/performance/rate-limit
- Mẫu kiến trúc: API Gateway https://microservices.io/patterns/apigateway.html · Database per service https://microservices.io/patterns/data/database-per-service.html · Idempotent consumer https://microservices.io/patterns/communication-style/idempotent-consumer.html · Circuit breaker https://learn.microsoft.com/azure/architecture/patterns/circuit-breaker
