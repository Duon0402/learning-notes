# Microservices — Giao tiếp giữa các service — Sổ tay tra cứu (Mục 26)

> Ôn nhanh: lý thuyết ngắn, cú pháp, ví dụ, sơ đồ. Bài học chi tiết và kết quả chạy thật: [README.md](README.md). Code thật: `D:\MyData\MyProjects\TicketHub` — `src/Services/Notification` (service tách ra), `src/Gateway/TicketHub.Gateway` (YARP), `src/TicketHub.Api/Notifications` (bên gọi), `compose.yaml`, `scripts/publish-order-confirmed.ps1`.
>
> Phiên bản: .NET 10 · Grpc.AspNetCore 2.85.0 · MassTransit.RabbitMQ 8.5.12 (v8 — mã nguồn mở) · RabbitMQ 4.4.1 · YARP 2.3.0 · Microsoft.Extensions.Http.Resilience 10.11.0 · Mailpit 1.34.1.

## Mục lục

- [1. Toàn cảnh TicketHub sau mục 26](#1-toàn-cảnh-tickethub-sau-mục-26)
- [2. Service khác module thế nào](#2-service-khác-module-thế-nào)
- [3. Đồng bộ hay bất đồng bộ](#3-đồng-bộ-hay-bất-đồng-bộ)
- [4. REST qua job Hangfire](#4-rest-qua-job-hangfire)
- [5. gRPC](#5-grpc)
- [6. RabbitMQ](#6-rabbitmq)
- [7. MassTransit: publish và consume](#7-masstransit-publish-và-consume)
- [8. Hợp đồng message](#8-hợp-đồng-message)
- [9. Competing consumers và fan-out](#9-competing-consumers-và-fan-out)
- [10. Retry và dead-letter queue](#10-retry-và-dead-letter-queue)
- [11. Idempotent consumer](#11-idempotent-consumer)
- [12. API Gateway bằng YARP](#12-api-gateway-bằng-yarp)
- [13. IP và Host thật sau gateway](#13-ip-và-host-thật-sau-gateway)
- [14. Resilience giữa các service](#14-resilience-giữa-các-service)
- [15. Compose mẫu](#15-compose-mẫu)
- [16. Lệnh hay dùng](#16-lệnh-hay-dùng)
- [17. Bẫy hay gặp](#17-bẫy-hay-gặp)
- [18. Câu hỏi phỏng vấn hay gặp](#18-câu-hỏi-phỏng-vấn-hay-gặp)

---

## 1. Toàn cảnh TicketHub sau mục 26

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

---

## 2. Service khác module thế nào

| | Module (TicketHub #110) | Service (Notification #62) |
|---|---|---|
| Process | Chung | **Riêng** — chết / deploy độc lập |
| Database | Chung, schema riêng | **Riêng** (`tickethub_notification`) |
| Gọi nhau | Gọi hàm / event trong process | **Qua mạng** — có thể chậm, lỗi, trùng |
| Hợp đồng | Interface C# | JSON / `.proto` / message — **mỗi bên một bản** |
| Build | Một solution | Image riêng, build context riêng |

Tách **Notification trước**: chỉ nhận dữ liệu, không ai chờ nó trả lời, lỗi không làm hỏng đơn. Thứ tự (#55): Notification → Payment → Events / Booking.

---

## 3. Đồng bộ hay bất đồng bộ

| | Gọi ngay trong request (đồng bộ) | Job / message (bất đồng bộ) |
|---|---|---|
| Notification chết | Thanh toán lỗi theo — **temporal coupling** (dính nhau theo thời gian) | Thanh toán vẫn 200; job / message chờ |
| Độ trễ request | Cộng thời gian gửi email | Không đổi |
| Ai giữ việc chưa làm | Không ai | Bảng job Hangfire / queue RabbitMQ |
| Kết quả | Biết ngay | **Eventual consistency** — email tới sau |

---

## 4. REST qua job Hangfire

```csharp
// OrderConfirmedHandler: KHÔNG gọi Notification trong request thanh toán — xếp job
jobs.Enqueue<NotificationJob>(job => job.SendOrderConfirmedAsync(email, CancellationToken.None));

public class NotificationJob(INotificationClient notifications)
{
    [AutomaticRetry(Attempts = 10)]   // lỗi → thử lại, giãn dần (~40 giây, 1 phút, …)
    public Task SendOrderConfirmedAsync(OrderConfirmedEmail email, CancellationToken ct)
        => notifications.SendOrderConfirmedAsync(email, ct);
}
```

- Retry ⇒ bên nhận **idempotent**: Notification ghi `email_log` khóa `order_id`; gọi lại cùng đơn → `alreadySent: true`.
- `CancellationToken.None` khi enqueue: job chạy **sau** request; Hangfire tự truyền token của server.
- Hai server Hangfire **khác phiên bản** chung storage → server cũ nhặt job → `Could not resolve type` / gọi theo cấu hình cũ.

---

## 5. gRPC

```proto
syntax = "proto3";
option csharp_namespace = "TicketHub.Notification.Grpc";
package tickethub.notification.v1;

service Notifications {
  rpc SendOrderConfirmed (OrderConfirmedMessage) returns (SendResult);
}
message OrderConfirmedMessage {
  string order_id = 1;   // Guid → chuỗi (protobuf không có Guid)
  string customer_email = 2;
  int64 total = 4;        // decimal → int64 VND
  repeated OrderConfirmedLine items = 5;
}
```

| Việc | Cách |
|---|---|
| Sinh code | `<Protobuf Include="Protos\notification.proto" GrpcServices="Server" />` (client: `GrpcServices="Client"`, trỏ **chính file** của Notification) |
| Server | `AddGrpc()`, `MapGrpcService<NotificationsGrpcService>()`, kế thừa `Notifications.NotificationsBase` |
| Client | `AddGrpcClient<Notifications.NotificationsClient>(o => o.Address = …)` |
| Gọi | `await grpc.SendOrderConfirmedAsync(msg, deadline: DateTime.UtcNow.AddSeconds(10), cancellationToken: ct)` |
| Không TLS | Kestrel endpoint **riêng** `Protocols: Http2` (cổng `Http1AndHttp2` không TLS chỉ chạy HTTP/1.1) |
| Thử tay | `AddGrpcReflection()` + `docker run --rm fullstorydev/grpcurl:v1.9.3 -plaintext host.docker.internal:5301 list` |

- **Field number** mới là thứ lên đường truyền: đổi tên an toàn, đổi số = sai im lặng; bỏ trường → `reserved`.
- Proto3 **không gửi giá trị mặc định** (`false`, `0`, `""`) → `SendResult{already_sent=false}` = 0 byte, grpcurl in `{}`.
- Lỗi: `RpcException` — `InvalidArgument` (mình ném), `Unknown` (exception thường), `Unavailable` (service tắt), `DeadlineExceeded`, `Internal … HTTP_1_1_REQUIRED` (gọi nhầm cổng HTTP/1.1).
- Kích thước một đơn: protobuf 93 byte · JSON 213 byte · envelope MassTransit 1231 byte.
- Chọn gRPC: gọi **nội bộ** service ↔ service, hợp đồng chặt, streaming. Giữ REST: API công khai, trình duyệt, dễ thử.

---

## 6. RabbitMQ

```mermaid
flowchart LR
    P[Producer] -- publish --> X{{Exchange}}
    X -- binding --> Q1[(Queue A)]
    X -- binding --> Q2[(Queue B)]
    Q1 -- deliver --> C1[Consumer]
    C1 -. ack .-> Q1
```

| Thành phần | Vai trò |
|---|---|
| Exchange | Nhận message, **chép** sang queue đã bind; **không lưu** — không binding = mất |
| Queue | Message nằm chờ tới khi consumer nhận và **ack** |
| Binding | Dây nối exchange → queue / exchange |
| Loại exchange | **fanout** (mọi queue — MassTransit dùng), direct (routing key khớp đúng), topic (theo mẫu) |
| Cổng | 5672 AMQP · 15672 giao diện quản lý (`guest` / `guest`, image `-management`) |

Durable queue + message persistent (`delivery_mode: 2`) → sống qua khởi động lại. Compose: đặt **`hostname: rabbitmq`** — dữ liệu lưu theo tên node `rabbit@<hostname>`.

---

## 7. MassTransit: publish và consume

```csharp
// TicketHub — chỉ publish
builder.Services.AddMassTransit(x => x.UsingRabbitMq((context, cfg) =>
    cfg.Host(new Uri(builder.Configuration.GetConnectionString("RabbitMq")!))));   // amqp://guest:guest@rabbitmq:5672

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
| Ý nghĩa | **Event** — đã xảy ra | **Command** — hãy làm |
| Bên nhận | 0 / 1 / nhiều, bên phát **không biết** | Đúng một queue, bên gửi **phải biết** |

Topology tự tạo:

```mermaid
flowchart LR
    T[Publish] --> E1{{"TicketHub.Contracts:OrderConfirmedEvent"}} --> E2{{"order-confirmed"}} --> Q[("order-confirmed")] --> C[Consumer]
```

- `Publish` xong khi **RabbitMQ xác nhận đã nhận** (không chờ consumer) → `pay` 200 trong ~35 ms.
- Notification tắt → message **nằm chờ** trong queue, bật lại là nhận ngay (không có lịch retry).
- RabbitMQ tắt → `Publish` **chờ kết nối mãi** → request treo, đơn đã `Confirmed`, **event mất** → Outbox (#68).
- Health check `masstransit-bus` tự thêm: mất kết nối = `Degraded` (vẫn 200).

---

## 8. Hợp đồng message

MassTransit khớp message theo **`urn:message:<namespace>:<TênLớp>`** (tên exchange + `messageType` trong envelope), không theo hình dạng JSON.

| Cách | Ghi chú |
|---|---|
| Mỗi bên một bản, **cùng namespace** (TicketHub dùng `TicketHub.Contracts`) | Notification build độc lập; giữ khớp bằng tay |
| Gói / project `Contracts` chung | Khớp tuyệt đối, hai service dính một gói |
| `[MessageUrn("…")]` hai bên | Đổi namespace thoải mái |

Lệch namespace: build qua, **không log lỗi**; còn binding cũ → message vào `order-confirmed_skipped`; broker mới → **bị bỏ**. `decimal` trong envelope ghi thành chuỗi (`"1000000.00"`).

---

## 9. Competing consumers và fan-out

| | Competing consumers | Fan-out |
|---|---|---|
| Khi | Nhiều **instance cùng service** | Nhiều **service khác nhau** cùng nghe |
| Queue | **Cùng** tên → RabbitMQ chia lần lượt | **Khác** tên, cùng bind vào exchange của message |
| Mỗi message | **Một** instance nhận (đã thử 4 đơn → 2 / 2) | **Mỗi queue một bản** (queue `audit` nhận thêm bản) |
| Dùng để | Scale | Thêm bên nhận, TicketHub không sửa |

---

## 10. Retry và dead-letter queue

```csharp
x.AddConsumer<OrderConfirmedConsumer>(consumer => consumer.UseMessageRetry(retry =>
{
    retry.Intervals(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15));   // KHÔNG Intervals(1, 5, 15) — đó là ms
    retry.Ignore<SmtpCommandException>(ex => ex.ErrorCode == SmtpErrorCode.RecipientNotAccepted);
}));
```

| | Kết quả (đã thử) |
|---|---|
| Không cấu hình | Lỗi lần đầu → `order-confirmed_error` ngay (`R-FAULT`) |
| SMTP tắt 8 giây | `R-RETRY` → lần sau gửi được |
| SMTP tắt hẳn | `_error` sau **42 giây** (1 + 5 + 15 + thời gian mỗi lần lỗi), `MT-Fault-RetryCount: 3` |
| Địa chỉ bị SMTP từ chối + `Ignore` | `_error` **ngay**, không `RetryCount` |

- Header trong `_error`: `MT-Fault-ExceptionType`, `-Message`, `-StackTrace`, `-ConsumerType`, `-InputAddress`, `-RetryCount`, `MT-Reason: fault`; body giữ nguyên. MassTransit publish thêm `Fault<OrderConfirmedEvent>`.
- `_error` = consumer nhận nhưng lỗi; `_skipped` = không consumer nào nhận kiểu đó. DLX của RabbitMQ = cấu hình queue (`x-dead-letter-exchange`, header `x-death`).
- **Retry trong bộ nhớ** (`UseMessageRetry`) cho lỗi vài giây; lỗi kéo dài → **redelivery** (trả về RabbitMQ, hẹn giờ; cần plugin delayed message exchange).
- Xử lý lại: sửa nguyên nhân → trang queue `_error` → **Move messages** (plugin `rabbitmq_shovel` + `_management`, bật qua file `rabbitmq/enabled_plugins` gắn vào `/etc/rabbitmq/enabled_plugins`). Lỗi vĩnh viễn chuyển về sẽ quay lại `_error`.

---

## 11. Idempotent consumer

RabbitMQ giao **ít nhất một lần** (xử lý và ack không nguyên tử → đứt ở giữa thì giao lại) → consumer phải chịu được trùng. Khóa theo **nghiệp vụ** (`orderId`), không theo `MessageId`.

```mermaid
sequenceDiagram
    participant A as Bản 1
    participant DB as email_log
    participant B as Bản 2
    A->>DB: BEGIN, INSERT X (giữ khóa)
    B->>DB: BEGIN, INSERT X … chờ khóa
    A->>A: gửi email
    A->>DB: COMMIT
    DB-->>B: trùng → 0 dòng → không gửi
```

```csharp
await using var transaction = await db.Database.BeginTransactionAsync(ct);
var rows = await db.Database.ExecuteSqlAsync(
    $"INSERT INTO email_log (order_id, recipient, sent_at) VALUES ({orderId}, {email}, {sentAt}) ON CONFLICT (order_id) DO NOTHING", ct);
if (rows == 0) return true;                        // đã gửi
await emailSender.SendOrderConfirmedAsync(request, ct);   // lỗi → không commit → rollback → lần sau gửi lại
await transaction.CommitAsync(ct);
return false;
```

- "SELECT kiểm tra → gửi → INSERT" vẫn trùng khi chạy song song: đã thử 5 bản cùng lúc → **5 / 1 / 1** email (tùy thời điểm).
- Giữ chỗ trước → luôn **1** email, 0 dòng `fail` (bắt `DbUpdateException` cũng đúng nhưng EF log `fail` mỗi bản trùng).
- Còn trùng khi sập **sau** gửi, **trước** commit — chấp nhận (at-least-once).

---

## 12. API Gateway bằng YARP

```json
"ReverseProxy": {
  "Routes": {
    "events-public": { "ClusterId": "tickethub", "AuthorizationPolicy": "anonymous", "Match": { "Path": "/api/events/{**rest}", "Methods": [ "GET" ] } },
    "events-hub":    { "ClusterId": "tickethub", "AuthorizationPolicy": "anonymous", "Match": { "Path": "/hubs/{**rest}" } },
    "hold-tickets":  { "ClusterId": "tickethub", "AuthorizationPolicy": "tickethub.api", "RateLimiterPolicy": "hold-tickets", "Match": { "Path": "/api/orders", "Methods": [ "POST" ] } },
    "api":           { "ClusterId": "tickethub", "AuthorizationPolicy": "tickethub.api", "Match": { "Path": "/api/{**rest}" } }
  },
  "Clusters": { "tickethub": { "Destinations": { "api": { "Address": "http://api:8080/" } } } }
}
```

```csharp
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(…);   // giống TicketHub #61
builder.Services.AddAuthorizationBuilder().AddPolicy("tickethub.api", p => p.RequireAuthenticatedUser().RequireScope("tickethub.api"));
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("hold-tickets", http => RateLimitPartition.GetFixedWindowLimiter(
        http.User.FindFirst("sub")?.Value ?? http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromSeconds(10) }));
});
builder.Services.AddReverseProxy().LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));
app.UseAuthentication(); app.UseAuthorization(); app.UseRateLimiter();
app.MapReverseProxy();
```

| Gateway làm | Không làm |
|---|---|
| Định tuyến, chọn đường nào mở (không route → 404) | Nghiệp vụ (giá, tồn kho) |
| Kiểm JWT + scope theo route | Phân quyền cần dữ liệu ("ban tổ chức của sự kiện này") |
| Rate limit, CORS, giới hạn kích thước | Ghép nhiều service theo nghiệp vụ |

- Route **cụ thể hơn** thắng (`/api/events/{**rest}` thắng `/api/{**rest}`); route **không** ghi `AuthorizationPolicy` = cho qua.
- Tên policy sai / chưa đăng ký → gateway **không khởi động** (`Authorization policy '…' not found for route '…'`).
- **Phòng thủ nhiều lớp**: TicketHub vẫn tự kiểm JWT — gọi thẳng `api:8080` không token → 401.
- Hai file appsettings phải dùng **cùng tên destination** — khác tên = hai destination, chia tải sang cả hai.

---

## 13. IP và Host thật sau gateway

| | TicketHub thấy (đã thử) |
|---|---|
| Không xử lý | `client ::ffff:10.66.0.9` (IP gateway), `host api:8080` |
| `UseForwardedHeaders` + subnet tin cậy | `client 10.66.0.1` (IP thật nhìn từ gateway — ở máy dev là NAT của Docker), `host localhost:5280` |
| Client gửi `X-Forwarded-For: 1.2.3.4` | Không lọt — YARP **ghi đè** `X-Forwarded-*` |

```csharp
var forwarded = new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost,
    ForwardLimit = 1
};
forwarded.KnownIPNetworks.Add(System.Net.IPNetwork.Parse("10.66.0.0/24"));   // .NET 10: KnownIPNetworks (trước: KnownNetworks)
app.UseForwardedHeaders(forwarded);   // đầu pipeline
```

Không khai báo proxy tin cậy → middleware **lặng lẽ bỏ qua** header (mặc định chỉ tin loopback). Compose cố định subnet: `networks: default: ipam: config: - subnet: 10.66.0.0/24`.

---

## 14. Resilience giữa các service

**Retry chồng lớp nhân số lần gọi**: Hangfire 10 lượt × Polly (1 + 3) = **40** lời gọi cho một email lỗi; nhiều tầng → retry storm. Lớp ngoài, bền (Hangfire, queue) lo lỗi kéo dài; lớp trong (Polly) ít lần, tổng thời gian ngắn.

```csharp
builder.Services.AddHttpClient<INotificationClient, NotificationClient>(c => c.BaseAddress = baseUrl)
    .AddStandardResilienceHandler(o =>
    {
        o.Retry.MaxRetryAttempts = 2;
        o.AttemptTimeout.Timeout = TimeSpan.FromSeconds(5);
        o.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(15);
    });
```

- Năm lớp (ngoài → trong): rate limiter → **tổng thời gian** (30 giây) → retry (3) → circuit breaker → **mỗi lần** (10 giây).
- Handler đặt **`HttpClient.Timeout` = vô hạn** → giới hạn bằng `TotalRequestTimeout`.
- `SamplingDuration` (30 giây) phải ≥ 2 × `AttemptTimeout` — sai → `OptionsValidationException`, app không khởi động.
- Retry chỉ khi bên nhận idempotent (`orderId`, `Idempotency-Key`).

**Gateway** (cluster YARP):

```json
"HttpRequest": { "ActivityTimeout": "00:00:10" },
"HealthCheck": {
  "AvailableDestinationsPolicy": "HealthyAndUnknown",
  "Active": { "Enabled": true, "Interval": "00:00:05", "Timeout": "00:00:02", "Policy": "ConsecutiveFailures", "Path": "/health" }
}
```

| `api` treo (`docker compose pause api`) | Khách nhận |
|---|---|
| Mặc định | 504 sau **100 giây** |
| `ActivityTimeout` 10 giây | 504 sau 10 giây |
| + health check (`HealthyOrPanic` mặc định) | Vẫn 504 / 10 giây — một destination chết vẫn được dùng |
| + `HealthyAndUnknown` | Lần đầu 504, sau đó **503 ngay** (vài ms) |

| Mã | Nghĩa |
|---|---|
| 502 | Service **từ chối kết nối** / phản hồi hỏng |
| 504 | Kết nối được, **không trả lời kịp** |
| 503 | Gateway biết trước **không còn destination** dùng được |

Gateway **không retry `POST`**: request có thể đã xử lý (giữ vé) rồi mới timeout.

---

## 15. Compose mẫu

```yaml
x-app-env: &app-env
  Notification__Transport: Bus
  ConnectionStrings__RabbitMq: amqp://guest:guest@rabbitmq:5672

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
      Identity__AcceptAnyServerCertificate: "true"
    depends_on:
      api: { condition: service_healthy }

networks:
  default:
    ipam:
      config:
        - subnet: 10.66.0.0/24
```

---

## 16. Lệnh hay dùng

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

docker run --rm fullstorydev/grpcurl:v1.9.3 -plaintext host.docker.internal:5301 list
```

Giao diện: RabbitMQ http://localhost:15672 · Mailpit http://localhost:8025 · Seq http://localhost:8081 · Hangfire (chỉ Development) http://localhost:5200/hangfire.

---

## 17. Bẫy hay gặp

| Bẫy | Hậu quả | Cách tránh |
|---|---|---|
| Gọi service khác **trong** request chính | Service phụ chết → request chính lỗi | Job / message |
| Retry khi bên nhận không idempotent | Gửi / trừ tiền hai lần | Khóa nghiệp vụ, `Idempotency-Key` |
| gRPC trên cổng `Http1AndHttp2` không TLS | `deadline exceeded` / `HTTP_1_1_REQUIRED` | Endpoint `Protocols: Http2` riêng |
| Đổi field number `.proto` | Sai im lặng | Không đổi số; `reserved` |
| Lệch namespace message | Message vào `_skipped` / mất, không log lỗi | Cùng namespace / `[MessageUrn]` |
| Publish khi chưa ai subscribe | Message bị bỏ | Consumer khởi động trước |
| RabbitMQ tắt lúc publish | Request treo, event mất | Outbox (#68) |
| Thiếu `hostname` cho RabbitMQ | Tạo lại container → mất queue | `hostname: rabbitmq` |
| `Intervals(1, 5, 15)` | Là **mili-giây** | `TimeSpan.FromSeconds(...)` |
| Đoán exception để `Ignore` | Vẫn retry vô ích | Đọc `MT-Fault-ExceptionType` thật |
| SELECT rồi INSERT để chống trùng | Trùng khi song song | `INSERT … ON CONFLICT DO NOTHING` trong transaction |
| Route YARP thiếu `AuthorizationPolicy` | Gateway cho qua | Ghi policy cho mọi route |
| Build context riêng thiếu `.dockerignore` | `obj/` Windows đè restore → publish lỗi | `.dockerignore` mỗi context |
| Đổi subnet khi stack đang chạy | Container cũ mất tên service → `migrate` không thấy `db` | `down` rồi `up`, hoặc `--force-recreate` |
| `UseForwardedHeaders` không khai báo proxy | Header bị bỏ qua | `KnownIPNetworks` |
| Retry ở mọi lớp | Số lần gọi nhân lên | Lớp ngoài bền, lớp trong ngắn |
| Tin `HttpClient.Timeout` khi có resilience handler | Bị đặt vô hạn | `TotalRequestTimeout` |
| Health check với `HealthyOrPanic` | Destination chết vẫn nhận request | `HealthyAndUnknown` |
| VS ghi đè file đang mở bằng bản cũ | Mất sửa đổi đã làm ngoài VS | Tải lại file trước khi sửa / lưu |

## 18. Câu hỏi phỏng vấn hay gặp

**Câu 1: Service A cần gọi service B. Khi nào gọi đồng bộ, khi nào dùng message?**
- Cần kết quả **ngay** để trả lời người dùng → HTTP / gRPC.
- Việc phụ, chậm, hoặc chỉ báo "đã xảy ra" → message / job. Gọi đồng bộ trong request chính tạo **temporal coupling**: B chết thì A lỗi theo.
- TicketHub: gửi email xác nhận không làm trong request thanh toán — publish `OrderConfirmedEvent`, Notification chết thì thanh toán vẫn 200, email tới sau. → xem [mục 3](#3-đồng-bộ-hay-bất-đồng-bộ)

**Câu 2: REST và gRPC khác nhau thế nào? Khi nào chọn gRPC?**
- gRPC: hợp đồng `.proto`, nhị phân protobuf trên HTTP/2, sinh code client / server, hỗ trợ streaming. Đo trong TicketHub: protobuf 93 byte, JSON 213 byte.
- Chọn gRPC cho gọi **nội bộ** service ↔ service, hợp đồng chặt. Giữ REST cho API công khai, trình duyệt, dễ thử. → xem [mục 5](#5-grpc)

**Câu 3: Sửa file `.proto` thế nào để không làm hỏng client cũ?**
Trên đường truyền chỉ có **field number**: đổi tên field an toàn, đổi số → sai im lặng. Bỏ field thì đánh dấu `reserved`. Lưu ý proto3 không gửi giá trị mặc định (`0`, `false`, `""`). → xem [mục 5](#5-grpc)

**Câu 4: Exchange, queue, binding trong RabbitMQ là gì?**
Producer publish vào **exchange**; exchange **không lưu**, chỉ chép message sang các **queue** đã **bind**. Message nằm trong queue tới khi consumer nhận và **ack**. Loại exchange: fanout (MassTransit dùng), direct, topic. Không có binding → message mất. → xem [mục 6](#6-rabbitmq)

**Câu 5: `Publish` và `Send` trong MassTransit khác nhau thế nào?**
`Publish` gửi **event** — 0, 1 hay nhiều bên nhận, bên phát không biết ai. `Send` gửi **command** tới đúng một queue, bên gửi phải biết địa chỉ. → xem [mục 7](#7-masstransit-publish-và-consume)

**Câu 6: Competing consumers và fan-out khác nhau thế nào?**
- Competing consumers: nhiều instance **cùng service** đọc **cùng** queue → mỗi message một instance nhận → scale (đã thử 4 đơn → 2 / 2).
- Fan-out: nhiều **service khác nhau**, mỗi service một queue riêng bind vào exchange → mỗi service nhận một bản, thêm bên nhận không phải sửa bên phát. → xem [mục 9](#9-competing-consumers-và-fan-out)

**Câu 7: Consumer xử lý lỗi thì sao? Dead-letter queue là gì?**
- Cấu hình `UseMessageRetry` với khoảng chờ tăng dần cho lỗi tạm thời; lỗi chắc chắn không qua được (email bị từ chối) thì `Ignore` để không retry vô ích.
- Hết retry → MassTransit chuyển message vào queue `_error` kèm header `MT-Fault-*`. Sửa nguyên nhân rồi **Move messages** về queue chính để xử lý lại.
- Bẫy: `Intervals(1, 5, 15)` là mili-giây. → xem [mục 10](#10-retry-và-dead-letter-queue)

**Câu 8: Idempotent consumer là gì? Cài đặt thế nào?**
RabbitMQ giao **ít nhất một lần** → có thể nhận trùng → xử lý hai lần phải cho cùng kết quả. Khóa theo **nghiệp vụ** (`orderId`), không theo `MessageId`. TicketHub: trong transaction, `INSERT ... ON CONFLICT (order_id) DO NOTHING` vào `email_log` trước, 0 dòng → đã gửi, bỏ qua; gửi lỗi → rollback để lần sau gửi lại. → xem [mục 11](#11-idempotent-consumer)

**Câu 9: "SELECT kiểm tra đã gửi chưa rồi mới gửi" có chống trùng được không?**
Không, khi hai bản chạy song song cả hai cùng thấy "chưa gửi". Đã thử 5 bản cùng lúc → 5 / 1 / 1 email tùy lần. Phải dựa vào ràng buộc UNIQUE của DB (giữ chỗ bằng INSERT trước). → xem [mục 11](#11-idempotent-consumer)

**Câu 10: Hai service dùng chung class message thế nào? Lệch hợp đồng thì sao?**
MassTransit khớp theo `urn:message:<namespace>:<TênLớp>`, không theo hình dạng JSON. Cách: mỗi bên một bản cùng namespace (TicketHub), gói `Contracts` chung, hoặc `[MessageUrn]`. Lệch namespace: build vẫn qua, không log lỗi, message vào `_skipped` hoặc bị bỏ. → xem [mục 8](#8-hợp-đồng-message)

**Câu 11: API Gateway làm gì? Có còn cần service tự kiểm JWT không?**
- Gateway (TicketHub dùng YARP): một cửa vào, định tuyến, kiểm JWT + scope theo route, rate limit, CORS; không làm nghiệp vụ.
- Vẫn cần — **phòng thủ nhiều lớp**: gọi thẳng `api:8080` không token vẫn 401. Phân quyền cần dữ liệu ("ban tổ chức của sự kiện này") nằm ở service. → xem [mục 12](#12-api-gateway-bằng-yarp)

**Câu 12: Sau gateway, service thấy IP client là IP gateway. Sửa thế nào?**
Gateway gửi `X-Forwarded-For` / `-Proto` / `-Host`; service bật `UseForwardedHeaders` ở đầu pipeline và khai báo proxy tin cậy (`KnownIPNetworks`). Không khai báo thì header bị **lặng lẽ bỏ qua** (mặc định chỉ tin loopback). → xem [mục 13](#13-ip-và-host-thật-sau-gateway)

**Câu 13: Retry, timeout, circuit breaker là gì? Dùng trong .NET thế nào?**
- Retry: thử lại lỗi tạm thời. Timeout: không chờ mãi. Circuit breaker: lỗi nhiều thì "ngắt mạch", trả lỗi ngay một lúc thay vì tiếp tục đập vào service đang chết.
- .NET: `AddStandardResilienceHandler()` (Polly) gồm rate limiter → tổng timeout → retry → circuit breaker → timeout mỗi lần.
- Handler đặt `HttpClient.Timeout` vô hạn → giới hạn bằng `TotalRequestTimeout`. → xem [mục 14](#14-resilience-giữa-các-service)

**Câu 14: Retry ở nhiều lớp có vấn đề gì?**
Số lần gọi **nhân** lên: TicketHub Hangfire 10 lượt × Polly (1 + 3) = 40 lời gọi cho một email lỗi → retry storm đè service đang yếu. Lớp ngoài bền (Hangfire, queue) lo lỗi kéo dài; lớp trong ít lần, tổng thời gian ngắn. Chỉ retry khi bên nhận idempotent; gateway không retry `POST`. → xem [mục 14](#14-resilience-giữa-các-service)

**Câu 15: Khách nhận 502, 503, 504 từ gateway. Phân biệt và xử lý thế nào?**
- 502: service từ chối kết nối / trả phản hồi hỏng. 504: kết nối được nhưng không trả lời kịp. 503: gateway biết trước không còn destination dùng được.
- TicketHub: `api` treo → mặc định 504 sau 100 giây; đặt `ActivityTimeout` 10 giây; thêm health check chủ động + `HealthyAndUnknown` → 503 ngay vài ms. → xem [mục 14](#14-resilience-giữa-các-service)
