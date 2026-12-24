# Mục 26: Microservices — Giao tiếp giữa các service

> Roadmap: [roadmap.sh/aspnet-core](https://roadmap.sh/aspnet-core) → Microservices · Communication · Kế hoạch TECH: buổi #62–67
>
> Làm trên **TicketHub** (repo [TicketHub](https://github.com/Duon0402/TicketHub)), .NET 10: tách **Notification** thành service riêng (project / database / image riêng) rồi cho TicketHub gọi nó qua ba đường — **REST** qua job Hangfire (#62), **gRPC** (#63), **RabbitMQ** qua MassTransit 8.5.12 (#64–65); thêm **API Gateway** YARP 2.3.0 làm cửa vào duy nhất (#66) và chịu lỗi giữa các service (#67). Hạ tầng chạy bằng `docker compose` (Postgres, Redis, Seq, RabbitMQ 4.4.1, Mailpit 1.34.1). Mọi kết quả "đã thử" chạy trên bản sao TicketHub + stack compose riêng (`lab62`…`lab67`), 02–04/12/2026.
>
> Tra nhanh: [CHEATSHEET.md](CHEATSHEET.md)

---

## 1. Mục tiêu bài học (Why & What)

- **Vấn đề giải quyết**:
  - *(Buổi 62)* Tách một phần của modular monolith thành **service riêng**: project riêng, image riêng, **database riêng**, không reference code của nhau — chỉ nói chuyện qua **HTTP + JSON**.
  - *(Buổi 62)* Hiểu vì sao **không** gọi service khác ngay trong request chính (thanh toán): dùng **job nền có retry** để lỗi của Notification không làm hỏng việc xác nhận đơn.
  - *(Buổi 62)* Retry ⇒ bên nhận phải **idempotent**: gọi lại cùng đơn không gửi email lần hai.
  - *(Buổi 62)* Chạy cả hai service (+ Mailpit) bằng **docker compose**, gọi nhau bằng **tên service**.
  - *(Buổi 63)* Viết hợp đồng **`.proto`** (service, message, field number), sinh code server / client bằng `Grpc.Tools`.
  - *(Buổi 63)* Chạy gRPC trên Kestrel **không TLS**: vì sao cần cổng **chỉ HTTP/2** riêng.
  - *(Buổi 63)* Gọi gRPC từ TicketHub bằng `AddGrpcClient`, xử lý lỗi bằng **status code gRPC**, **deadline**.
  - *(Buổi 63)* So sánh REST và gRPC (kích thước, hợp đồng, công cụ, trình duyệt) → **khi nào chọn gRPC**.
  - *(Buổi 64)* Hiểu **message broker**: producer, exchange, queue, binding, consumer, ack — và vì sao nó tách hai service **theo thời gian**.
  - *(Buổi 64)* Dùng **MassTransit**: `Publish` (event) vs `Send` (command), consumer, topology MassTransit tự tạo trên RabbitMQ.
  - *(Buổi 64)* Thấy tận mắt: Notification tắt → message **chờ trong queue**; RabbitMQ tắt → **request treo, event mất** (→ Outbox #68).
  - *(Buổi 64)* Phân biệt **competing consumers** (nhiều instance chia nhau một queue) và **fan-out** (mỗi bên nhận một bản).
  - *(Buổi 64)* Hợp đồng message: MassTransit khớp theo **namespace + tên lớp** — lệch là mất im lặng.
  - *(Buổi 65)* Phân biệt **lỗi tạm thời** (thử lại sẽ được) và **lỗi vĩnh viễn** (thử lại vô ích) — cấu hình retry cho đúng từng loại.
  - *(Buổi 65)* Hiểu **dead-letter queue**: queue `_error` của MassTransit, header `MT-Fault-*`, so với DLX của RabbitMQ; đưa message từ `_error` về xử lý lại.
  - *(Buổi 65)* Hiểu **at-least-once**: vì sao consumer chắc chắn sẽ nhận trùng, và làm consumer **idempotent** đúng cả khi hai bản tới **cùng lúc**.
  - *(Buổi 66)* Hiểu **API Gateway** làm gì (và **không** làm gì) trong hệ nhiều service.
  - *(Buổi 66)* Cấu hình **YARP**: route (khớp path / method) → cluster → destination; route nào thắng khi nhiều route cùng khớp.
  - *(Buổi 66)* **Xác thực tập trung**: gateway kiểm JWT, policy khác nhau theo route (công khai / cần token); vì sao service phía sau **vẫn** kiểm.
  - *(Buổi 66)* **Rate limit** ở cửa vào; header gateway thêm khi chuyển request (`X-Forwarded-*`).
  - *(Buổi 66)* Đưa gateway vào compose: một cổng ra ngoài, service phía sau ẩn trong network.
  - *(Buổi 67)* Thấy **retry chồng lớp** nhân số lần gọi lên thế nào; chọn retry ở **một** chỗ cho đúng.
  - *(Buổi 67)* Dùng `AddStandardResilienceHandler` (cấu hình chuẩn của Microsoft) và hiểu nó làm gì với `HttpClient.Timeout`, ràng buộc giữa các tham số.
  - *(Buổi 67)* Gateway: không để khách chờ mặc định 100 giây khi service treo; **health check** để trả lỗi ngay khi service chết.
  - *(Buổi 67)* Vẽ được bảng: mỗi cạnh trong hệ chịu lỗi bằng gì, còn hở ở đâu.

- **Vị trí trong lộ trình**:
  - Dựa trên mục 23 (#54–55: monolith vs microservices, bounded context, database per service, thứ tự tách Notification → Payment → Events / Booking), mục 24 (Dockerfile, compose, secrets), mục 25 (JwtBearer, scope, policy — gateway dùng lại), mục 17 (#41: HttpClientFactory + Polly v8, FakeGateway).
  - Sau mục này: Outbox (#68) bịt lỗ "RabbitMQ tắt → event mất" của #64; Saga (#69); log tập trung + correlation id (#70) và OpenTelemetry (#71) theo dõi một request đi qua gateway → TicketHub → RabbitMQ → Notification.

---

## 2. Bản chất kỹ thuật & Cơ chế bên dưới (Under the Hood)

### A. Vì sao tách Notification trước (buổi 62)

`docs/design.md` mục 7 của TicketHub: tách service **ít rủi ro nhất** trước.

| | Notification | Events / Booking |
|---|---|---|
| Ai cần kết quả của nó? | **Không ai** — chỉ nhận "đơn đã xác nhận" rồi gửi email | Booking hỏi Events giá vé **đồng bộ**, cần trả lời ngay |
| Nó chết thì sao? | Email gửi trễ; mua vé vẫn chạy | Không giữ / thanh toán được |
| Dữ liệu | Riêng (`email_log`) | Dính nhau (đơn ↔ hạng vé ↔ tồn kho) |

### B. Service là gì so với module (buổi 62)

| | Module (TicketHub hiện tại) | Service (Notification) |
|---|---|---|
| Code | Project trong cùng solution, reference `Contracts` của nhau | **Project riêng**, không reference project nào của TicketHub |
| Chạy | Cùng process `TicketHub.Api` | Process / container riêng (`http://notification:8080`) |
| Gọi nhau | Gọi hàm / event trong process | **HTTP + JSON** qua mạng |
| Database | Một database, schema theo module | **Database riêng** (`tickethub_notification`) |
| Build / deploy | Một image | Image riêng, build context riêng (`src/Services/Notification`) |
| Hợp đồng | Interface C# trong `Contracts` | **Hình dạng JSON**; mỗi bên một DTO riêng (`OrderConfirmedEmail` ↔ `OrderConfirmedRequest`) |

Không dùng chung project DTO giữa hai service: dùng chung = đổi một bên phải build / deploy lại cả hai (coupling lúc deploy). Cái giá: hai bên phải giữ JSON khớp nhau bằng tay (test / contract test).

### C. Luồng mới (buổi 62)

```mermaid
sequenceDiagram
    participant K as Khách
    participant T as TicketHub
    participant H as Hangfire (DB TicketHub)
    participant N as Notification
    participant M as Mailpit
    K->>T: POST /api/orders/{id}/pay
    T->>T: PaymentSucceeded → đơn Confirmed, lưu DB
    T->>T: phát OrderConfirmed (trong process)
    T->>H: Enqueue NotificationJob(email)
    T-->>K: 200 Confirmed (không chờ email)
    H->>N: POST /api/notifications/order-confirmed
    alt Notification lỗi / tắt
        N--xH: 500 / không kết nối được
        H->>H: Failed → Scheduled (retry sau ~40 giây, tối đa 10 lần)
    else OK
        N->>N: email_log có order chưa? chưa → gửi
        N->>M: SMTP
        N->>N: lưu email_log
        N-->>H: 200 → Succeeded
    end
```

### D. Vì sao không gọi HTTP ngay trong request thanh toán (buổi 62)

| | Gọi thẳng trong request | Job Hangfire |
|---|---|---|
| Notification chậm 10 giây | Khách chờ 10 giây | Khách nhận 200 ngay |
| Notification tắt | Thanh toán lỗi (dù tiền đã trừ) — hoặc nuốt lỗi → **mất email** | Đơn vẫn Confirmed; job thử lại tới khi Notification sống lại |
| Retry | Tự viết, sống trong RAM — app restart là mất | Job lưu trong PostgreSQL, retry có backoff, xem / chạy lại ở `/hangfire` |

Đây là **temporal coupling**: gọi đồng bộ = hai service phải cùng sống **cùng lúc**. Job nền cắt bớt sự phụ thuộc đó.

Hangfire `[AutomaticRetry(Attempts = 10)]`: lỗi → `Failed` → `Scheduled` (đợi lâu dần) → `Enqueued` → chạy lại. Hết lượt → `Failed` hẳn, chạy lại bằng tay ở dashboard.

### E. Retry ⇒ bên nhận phải idempotent (buổi 62)

Retry nghĩa là **cùng một yêu cầu có thể tới nhiều lần** (lần trước gửi được email nhưng response mất trên đường về; Hangfire chạy lại sau khi server tắt giữa chừng...).

- Notification giữ bảng `email_log` khóa theo `order_id`: có rồi → trả `alreadySent = true`, không gửi lại.
- Thứ tự trong endpoint: **gửi email → lưu log**. Sập **giữa** hai bước → lần sau gửi lại → khách nhận 2 email. Đổi thứ tự (lưu log trước) thì ngược lại: sập giữa chừng → **không bao giờ** gửi. Với email, nhận trùng còn hơn mất → chọn gửi trước (**at-least-once**).
- Chống trùng tuyệt đối khi hai request đến **cùng lúc**: cần ràng buộc unique + bắt lỗi trùng khóa — #65 (idempotent consumer).

### F. Gọi nhau trong compose (buổi 62)

- TicketHub gọi `http://notification:8080` — **tên service** + cổng **trong container**; DNS của compose phân giải tên ra IP (mục 24).
- `ports: "5300:8080"` chỉ để **máy host** (`.http`, trình duyệt) gọi thử.
- Container dừng → tên không còn trong DNS → `HttpRequestException: Resource temporarily unavailable (notification:8080)`.
- Máy dev (`dotnet run`): `Notification:BaseUrl = http://localhost:5300`; compose: `Notification__BaseUrl: http://notification:8080` (trong `x-app-env` — cả `migrate` cũng cần vì migration bundle chạy `Program.cs`).

### G. Còn hở gì (→ #64–68) (buổi 62)

| Vấn đề | Buổi giải |
|---|---|
| Đơn đã lưu, **chưa kịp** xếp job thì process sập → mất email (hai lần ghi khác nhau: đơn và job Hangfire) | #68 Outbox |
| TicketHub phải **biết địa chỉ** Notification và gọi trực tiếp; thêm service nhận "đơn xác nhận" = sửa TicketHub | #64 RabbitMQ: phát event, ai cần thì nghe |
| Hai request trùng đến cùng lúc vẫn có thể gửi 2 email | #65 idempotent consumer |
| Notification không kiểm token — chỉ an toàn vì nằm trong mạng nội bộ của compose | #66 gateway + scope |
| Notification chậm → mỗi job giữ một worker Hangfire tới khi timeout (10 giây) | #67 timeout / circuit breaker |

### H. gRPC là gì (buổi 63)

| | REST (#62) | gRPC |
|---|---|---|
| Hợp đồng | Quy ước (URL + JSON), mô tả thêm bằng OpenAPI | **Bắt buộc**: file `.proto` — sinh code client / server |
| Dữ liệu | JSON (chữ) | **Protobuf** (nhị phân, theo số thứ tự trường) |
| Giao thức | HTTP/1.1 hoặc 2 | **HTTP/2** bắt buộc |
| Gọi | `POST /api/notifications/order-confirmed` | Gọi **hàm**: `client.SendOrderConfirmedAsync(message)` |
| Lỗi | HTTP status (400, 500…) | **gRPC status** (`InvalidArgument`, `Unavailable`, `DeadlineExceeded`…) |
| Kiểu gọi | Request / response | Unary + **streaming** (server, client, hai chiều) |
| Trình duyệt | Gọi thẳng | Không gọi thẳng được (cần gRPC-Web / gateway) |

### I. File `.proto` (buổi 63)

```proto
syntax = "proto3";
option csharp_namespace = "TicketHub.Notification.Grpc";
package tickethub.notification.v1;

service Notifications {
  rpc SendOrderConfirmed (OrderConfirmedMessage) returns (SendResult);
}

message OrderConfirmedMessage {
  string order_id = 1;        // Guid dạng chuỗi — protobuf không có Guid
  string customer_email = 2;
  string event_title = 3;
  int64 total = 4;            // VND — protobuf không có decimal
  repeated OrderConfirmedLine items = 5;
}
```

- **Field number** (`= 1`, `= 2`) mới là thứ được ghi lên đường truyền, không phải tên trường. Đổi tên trường không sao; **đổi / dùng lại số** = client cũ đọc sai dữ liệu. Bỏ trường thì `reserved 3;`.
- Thêm trường mới với số mới → client cũ bỏ qua, server cũ không thấy → **tương thích hai chiều** (đổi không tương thích thì package `v2`).
- **Proto3 không gửi giá trị mặc định** (`0`, `false`, `""`, danh sách rỗng): `SendResult { already_sent = false }` = **0 byte**; bên nhận không phân biệt được "không gửi" với "gửi giá trị mặc định" (cần thì dùng `optional` / wrapper).
- Không có `Guid`, `decimal`, `DateTime` → tự chọn cách biểu diễn (chuỗi, `int64` đơn vị nhỏ nhất, `google.protobuf.Timestamp`).
- `option csharp_namespace` → namespace C# của code sinh ra; `Grpc.Tools` sinh lúc **build** (`<Protobuf Include=... GrpcServices="Server|Client" />`).

### J. Ai giữ file `.proto` (buổi 63)

Notification **sở hữu** hợp đồng (`Protos/notification.proto`); TicketHub sinh client từ **chính file đó** (`<Protobuf Include="..\Services\Notification\...\notification.proto" GrpcServices="Client" Link="..." />`).

| Cách | Ưu | Nhược |
|---|---|---|
| Trỏ chung một file (đang dùng — monorepo) | Một nguồn duy nhất, đổi là hai bên cùng thấy | Dính nhau ở mức **file hợp đồng** (vẫn không dính code, không reference project) |
| Chép file sang bên client | Hai repo độc lập | Dễ lệch phiên bản |
| Gói NuGet / repo riêng chứa `.proto` | Có phiên bản rõ ràng | Thêm khâu phát hành |

So với #62 (mỗi bên một DTO, giữ JSON khớp bằng tay): `.proto` là hợp đồng **có máy kiểm** — sai kiểu là lỗi biên dịch.

### K. gRPC không TLS cần cổng chỉ HTTP/2 (buổi 63)

- gRPC bắt buộc HTTP/2. Có TLS: client và server **thương lượng** giao thức (ALPN) → một cổng phục vụ cả HTTP/1.1 lẫn HTTP/2.
- **Không TLS** (mạng nội bộ của compose): không thương lượng được → Kestrel cổng mặc định (`Http1AndHttp2`) chỉ chạy HTTP/1.1 → gRPC hỏng.
- Giải pháp: hai endpoint Kestrel — `Http` (`Protocols: Http1`, REST + health) và `Grpc` (`Protocols: Http2`).

| Gọi | Kết quả (đã thử) |
|---|---|
| gRPC vào cổng mặc định / cổng `Http1` | `grpcurl`: `Failed to dial target host …: context deadline exceeded`; client .NET: `StatusCode.Internal` … `HTTP/2 error code 'HTTP_1_1_REQUIRED'` |
| HTTP/1.1 (`Invoke-WebRequest /health`) vào cổng `Http2` | `400 Bad Request` |
| gRPC vào cổng `Http2` | OK |

Cấu hình `Kestrel:Endpoints` **thắng** `ASPNETCORE_HTTP_PORTS` / `launchSettings` (log: `Overriding address(es) 'http://*:8080'. Binding to endpoints defined via IConfiguration…`).

### L. Lỗi và deadline (buổi 63)

| Tình huống | gRPC status (đã thử) |
|---|---|
| Server tự ném `RpcException(StatusCode.InvalidArgument, …)` | `InvalidArgument` + message của mình |
| Server ném exception thường (SMTP chết) | `Unknown`, `"Exception was thrown by handler."` — **không** lộ chi tiết lỗi ra ngoài |
| Service tắt | `Unavailable`, `Error connecting to subchannel.` |
| Quá deadline | `DeadlineExceeded` — server nhận `context.CancellationToken` bị hủy |

- Client: lỗi = `RpcException` → Hangfire bắt như mọi exception → retry (lý do job: `Retry attempt 1 of 10: Status(StatusCode="Unavailable", …)`).
- **Deadline** = thời điểm tuyệt đối (`DateTime.UtcNow.AddSeconds(10)`) gửi kèm lời gọi; server biết client còn chờ bao lâu. Không đặt = chờ mãi.

### M. Khi nào chọn gRPC (buổi 63)

| Chọn gRPC | Giữ REST |
|---|---|
| Gọi **nội bộ** service ↔ service, nhiều lời gọi, cần nhanh / gọn | API **công khai**, trình duyệt / bên thứ ba gọi |
| Muốn hợp đồng chặt, sinh client cho nhiều ngôn ngữ | Cần dễ thử (curl, Postman, `.http`), dễ đọc log |
| Cần **streaming** (đẩy dữ liệu liên tục) | Cần cache HTTP (CDN, `ETag`) |
| Đội kiểm soát cả hai đầu | Hạ tầng (proxy, gateway) chưa hỗ trợ HTTP/2 tốt |

TicketHub: lời gọi TicketHub → Notification là nội bộ → gRPC hợp lý; API cho khách (`/api/events`, `/api/orders`) giữ REST. Với một lời gọi / đơn hàng, lợi ích tốc độ không đáng kể — giá trị chính ở **hợp đồng chặt**; #64 sẽ thay lời gọi trực tiếp này bằng message (RabbitMQ).

### N. Từ gọi trực tiếp sang message (buổi 64)

| | #62 REST / #63 gRPC (qua job Hangfire) | #64 RabbitMQ |
|---|---|---|
| TicketHub biết gì về Notification | Địa chỉ (`notification:8080` / `:8081`), hàm cần gọi | **Không biết** — chỉ báo "đơn đã xác nhận" |
| Notification tắt | Job lỗi, Hangfire **thử lại** theo lịch (40 giây, 1 phút…) | Message **nằm chờ trong queue**, Notification bật lên là nhận ngay |
| Ai giữ việc chưa làm | Bảng job của Hangfire (PostgreSQL của TicketHub) | **Queue** trong RabbitMQ |
| Thêm bên nhận thứ hai (Analytics…) | Sửa TicketHub, thêm lời gọi | Bên mới tự **subscribe**, TicketHub không đổi |
| Hỏng ở giữa | Notification hỏng | **Broker** hỏng (thêm một thành phần phải vận hành) |

Ý chính: gọi trực tiếp (kể cả qua job) vẫn **dính nhau theo thời gian** — bên gọi phải lo bên kia sống hay chết. Broker nhận message thay, giữ hộ, giao lại sau → bên phát và bên nhận **không cần cùng sống một lúc**.

### O. RabbitMQ: các thành phần (buổi 64)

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

### P. MassTransit (buổi 64)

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

### Q. Consumer, ack và lỗi (buổi 64)

- MassTransit nhận message → tạo **scope DI mới** → khởi tạo consumer (inject `OrderConfirmationSender`, `DbContext`… như controller) → gọi `Consume`.
- `Consume` xong không lỗi → **ack** → RabbitMQ xóa message.
- `Consume` ném exception → mặc định **không thử lại**, message chuyển sang `order-confirmed_error` (đã thử: SMTP chết → `R-FAULT`, 1 message trong `_error`). Retry, redelivery, dead-letter → **#65**.
- RabbitMQ giao **ít nhất một lần** (at-least-once): consumer xử lý xong nhưng chết trước khi ack → message được giao lại → consumer phải **idempotent** (Notification đã có `email_log` theo `orderId` từ #62).

### R. Hợp đồng message (buổi 64)

MassTransit nhận diện message bằng **`urn:message:<namespace>:<TênLớp>`** — không phải hình dạng JSON.

| Cách chia sẻ | Ưu | Nhược |
|---|---|---|
| **Mỗi bên một bản, cùng namespace** (đang dùng) | Notification vẫn build độc lập (build context riêng, không reference TicketHub) | Giữ khớp bằng tay — lệch namespace / tên lớp là mất message |
| Project / gói NuGet `Contracts` dùng chung | Khớp tuyệt đối, sai là lỗi biên dịch | Hai service dính nhau qua một gói, phải phát hành phiên bản |
| `[MessageUrn("order-confirmed")]` trên lớp | Tên cố định, đổi namespace thoải mái | Thêm attribute ở cả hai bên *(không chạy thử)* |

Thêm trường mới vào message → bên cũ bỏ qua trường lạ (JSON) → **tương thích**; đổi tên / bỏ trường → bên nhận được giá trị mặc định, không lỗi.

### S. Competing consumers và fan-out (buổi 64)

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

### T. Còn hở (để dành cho các buổi sau) (buổi 64)

| Tình huống (đã thử) | Hậu quả | Sửa ở |
|---|---|---|
| RabbitMQ tắt lúc thanh toán | `Publish` **chờ kết nối mãi** → request treo (đến khi client tự hủy → 499; thời gian tùy client: đã thử 198 giây và 20 giây); đơn đã `Confirmed`, **event mất hẳn** | **#68 Outbox**: lưu event cùng transaction với đơn, gửi sau |
| Consumer ném exception | Thẳng vào `_error`, không thử lại | **#65** retry + DLQ |
| Publish trước khi Notification từng khởi động (broker mới) | Exchange không có binding → **message bị bỏ** | Khởi động consumer trước / tạo topology khi deploy |

### U. Giao "ít nhất một lần" — trùng là chuyện chắc chắn (buổi 65)

RabbitMQ chỉ xóa message khi consumer **ack**. Mọi chỗ "đứt" giữa *xử lý xong* và *ack* đều dẫn tới **giao lại**:

| Tình huống | Kết quả |
|---|---|
| Consumer gửi email xong, process sập trước khi ack | RabbitMQ giao lại cho instance khác → gửi lần hai |
| Mất kết nối tới RabbitMQ đúng lúc ack | Giao lại |
| Bên phát publish hai lần (retry khi chưa nhận được xác nhận, thao tác tay) | Hai message khác `MessageId`, cùng `orderId` |
| Đưa message từ `_error` về xử lý lại | Message cũ chạy lại |

"Đúng một lần" (exactly-once) giữa hai hệ thống khác nhau (RabbitMQ ↔ SMTP ↔ PostgreSQL) **không có**. Cách làm thực tế: **at-least-once + consumer idempotent** = kết quả như thể xử lý đúng một lần.

### V. Retry: thử lại ngay trong consumer (buổi 65)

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

### W. Dead-letter queue: `_error` của MassTransit (buổi 65)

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

### X. Idempotent consumer — "kiểm tra rồi gửi" chưa đủ (buổi 65)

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

### Y. API Gateway là gì (buổi 66)

```mermaid
flowchart LR
    C[Client<br/>web / mobile / .http] -->|":5280"| G[Gateway<br/>YARP]
    G -->|"/api/**"| A[TicketHub API<br/>api:8080]
    G -.->|"sau này: /api/payments/**"| P[Payment service]
    A -->|RabbitMQ| N[Notification]
    I[Identity<br/>:7026] -.->|"khóa ký JWT (JWKS)"| G
    I -.-> A
```

Một **cửa vào duy nhất** đứng trước các service. Client chỉ biết một địa chỉ; gateway chuyển request tới đúng service.

| Gateway **làm** (việc chung, cắt ngang mọi service) | Gateway **không làm** |
|---|---|
| Định tuyến `/api/**` → service nào | Tính giá, kiểm tồn kho, nghiệp vụ |
| Kiểm JWT, chặn request không token **trước** khi tới service | Thay service quyết định quyền chi tiết ("có phải ban tổ chức của sự kiện này?") |
| Rate limit, CORS, giới hạn kích thước request | Gọi nhiều service rồi ghép kết quả theo nghiệp vụ (đó là BFF / service riêng) |
| Ẩn cấu trúc bên trong (client không biết có mấy service, ở đâu) | Giữ trạng thái |
| Chỉ mở ra ngoài những đường cần mở (`/hangfire`, `/openapi` không có route → 404) | |

**Reverse proxy** (Nginx, YARP) = chuyển request tới server phía sau. **API Gateway** = reverse proxy + các việc chung ở trên. YARP là thư viện reverse proxy chạy **trong** một app ASP.NET Core → thêm việc gì cũng là code / middleware ASP.NET Core quen thuộc.

Đánh đổi: thêm **một hop mạng** và một thành phần phải chạy ổn định — gateway chết là **cả hệ thống** không vào được.

### Z. YARP: route → cluster → destination (buổi 66)

```json
"ReverseProxy": {
  "Routes": {
    "events-public": {
      "ClusterId": "tickethub",
      "AuthorizationPolicy": "anonymous",
      "Match": { "Path": "/api/events/{**rest}", "Methods": [ "GET" ] }
    },
    "api": {
      "ClusterId": "tickethub",
      "AuthorizationPolicy": "tickethub.api",
      "Match": { "Path": "/api/{**rest}" }
    }
  },
  "Clusters": {
    "tickethub": { "Destinations": { "api": { "Address": "http://api:8080/" } } }
  }
}
```

- **Route**: điều kiện khớp (`Path`, `Methods`, header…) + chính sách (`AuthorizationPolicy`, `RateLimiterPolicy`, `CorsPolicy`…) + `ClusterId`.
- **Cluster**: nhóm server cùng chạy một service; nhiều **destination** → YARP chia tải (load balancing), có health check.
- `{**rest}` = phần còn lại của path (có thể rỗng) — được giữ nguyên khi chuyển: `/api/events?page=2` → `http://api:8080/api/events?page=2`.
- Nhiều route cùng khớp → route **cụ thể hơn** thắng (như routing của ASP.NET Core): `GET /api/events` khớp cả `events-public` lẫn `api`, `events-public` có nhiều đoạn chữ cố định hơn → thắng. Muốn ép thứ tự: `"Order"`.
- Cấu hình đọc từ `IConfiguration` → ghi đè được bằng biến môi trường: `ReverseProxy__Clusters__tickethub__Destinations__api__Address`.
- `appsettings.Development.json` đổi destination thành `http://localhost:5200/` (TicketHub chạy bằng VS).

### AA. Xác thực tập trung (buổi 66)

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
    A->>A: kiểm JWT lần nữa (#61) + policy Organizer…
    A-->>G: 201
    G-->>C: 201
```

- Gateway cấu hình `AddJwtBearer` **giống** TicketHub (#61: `Authority`, `Audience`, `ValidTypes = ["at+jwt"]`, `ClockSkew` 30 giây) — tự tải khóa ký (JWKS) từ Identity.
- Policy đặt **theo route** trong cấu hình: `"AuthorizationPolicy": "tickethub.api"` (tên policy đã đăng ký bằng `AddAuthorizationBuilder().AddPolicy(...)`), hai tên có sẵn của YARP: **`anonymous`** (cho qua, kể cả khi có fallback policy) và **`default`** (default policy) *(theo tài liệu YARP; buổi này chỉ chạy thử `anonymous`)*.
- Route **không ghi** `AuthorizationPolicy` → gateway **cho qua** (không có fallback policy) → chỉ còn service phía sau chặn.
- Tên policy gõ sai → gateway **không khởi động** (`Authorization policy 'tickethub-api' not found for route 'api'`) — lỗi lộ ra sớm, tốt.

**Vì sao service vẫn tự kiểm (phòng thủ nhiều lớp):**

| Chỉ gateway kiểm | Cả hai cùng kiểm (đang dùng) |
|---|---|
| Ai vào được network nội bộ (container khác bị chiếm, cấu hình nhầm mở cổng) gọi thẳng service **không cần token** | Gọi thẳng `api:8080` không token → **401** (đã thử) |
| Quên `AuthorizationPolicy` trên một route → mở toang | Quên policy ở gateway → service vẫn 401 (đã thử) |
| Service không biết **ai** gọi (mất `sub`) nếu gateway không chuyển token | Service đọc `sub` từ chính token để kiểm ban tổ chức, gắn đơn cho khách |

Chi phí: kiểm chữ ký hai lần (vài micro-giây, khóa đã cache) — không đáng kể.

**Scope theo từng service** (lý thuyết — Identity hiện chỉ có `tickethub.api`): mỗi service một scope + audience riêng (`tickethub.api`, `payments.api`…); route `/api/payments/**` đòi `payments.api`. Client xin đúng scope cần dùng → token lộ ra chỉ gọi được phần nhỏ. Thêm scope = sửa cấu hình Identity (`ApiScopes`, scope của client).

### AB. Rate limit ở gateway (buổi 66)

```csharp
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("hold-tickets", http => RateLimitPartition.GetFixedWindowLimiter(
        http.User.FindFirst("sub")?.Value ?? http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromSeconds(10) }));
});
```

- **Partition** (chia ngăn) theo `sub` trong token: mỗi người một bộ đếm riêng; chưa đăng nhập thì theo IP.
- Route giữ vé (`POST /api/orders`) gắn `"RateLimiterPolicy": "hold-tickets"`. Quá giới hạn → **429 ngay ở gateway**, TicketHub không tốn công.
- Thứ tự middleware: `UseAuthentication` → `UseAuthorization` → `UseRateLimiter` (cần biết `sub` trước khi chia ngăn).
- Loại limiter: fixed window (đếm theo cửa sổ cố định), sliding window, token bucket, concurrency.
- Mặc định 429 **không** có header `Retry-After` (đã thử) — muốn có thì tự thêm trong `OnRejected`.

### AC. Gateway sửa gì trên request (buổi 66)

Đã thử (gateway chuyển `GET /api/events?page=2` tới một server in header):

```text
Host:              host.docker.internal:5291   ← Host của DESTINATION, không phải Host client gửi
X-Forwarded-For:   172.20.0.9                  ← IP thật của client
X-Forwarded-Host:  lab66-gw-echo:8080          ← Host client gửi
X-Forwarded-Proto: http
traceparent:       00-9ebc…-5a0c…-00           ← mã truy vết (#71 OpenTelemetry)
X-Test: 1, path + query: giữ nguyên
```

- Service phía sau thấy **IP của gateway** (`HttpContext.Connection.RemoteIpAddress`) — muốn IP thật thì `app.UseForwardedHeaders()` + khai báo gateway là proxy tin cậy (`KnownProxies` / `KnownIPNetworks`); không khai báo thì middleware **bỏ qua** header (mặc định chỉ tin loopback) — đó là cố ý: tin header từ bất kỳ ai = ai cũng tự gửi `X-Forwarded-For` giả được (bước 6).
- Client tự gửi `X-Forwarded-*` → YARP **ghi đè** bằng giá trị của nó (đã thử).
- Rate limit theo IP **ở service phía sau** sẽ gộp mọi khách thành một (IP gateway) → đặt rate limit ở gateway, hoặc xử lý forwarded headers trước.

### AD. Compose: một cổng ra ngoài (buổi 66)

| | Trước (#58–65) | Sau (#66) |
|---|---|---|
| Cổng 5280 | Container `api` | Container **`gateway`** |
| `api` từ máy | `http://localhost:5280` | **Không vào được** (không mở cổng) |
| `gateway` → `api` | — | `http://api:8080` (tên service trong network) |
| File `.http`, trình duyệt | 5280 | 5280 — **không phải đổi** |
| `/health` trên 5280 | Health của API | Health của **gateway** (gateway sống ≠ API sống) |

### AE. Ôn nhanh #41 — ba chiến lược (buổi 67)

| Chiến lược | Chống lại | Lưu ý |
|---|---|---|
| **Timeout** | Bên kia treo → mình treo theo, cạn thread / kết nối | Phải có ở **mọi** lời gọi qua mạng |
| **Retry** | Lỗi thoáng qua (mạng chập, 503, 429) | Chỉ khi **idempotent** (gọi lại không gây hậu quả kép); có backoff + jitter |
| **Circuit breaker** | Bên kia chết hẳn → mỗi lời gọi vẫn chờ timeout, lại còn dội thêm tải | Sau nhiều lỗi thì **ngắt**: lỗi ngay, không gọi, một lúc sau thử lại |

### AF. Retry chồng nhiều lớp (buổi 67)

```mermaid
flowchart LR
    H["Hangfire<br/>10 lượt"] --> P["Polly trong HttpClient<br/>1 + 3 lần"] --> N[Notification]
```

Mỗi lớp tự thử lại → số lần gọi **nhân** lên: 10 lượt Hangfire × 4 lần Polly = **40** lời gọi cho **một** email lỗi. Đã thử (Notification trả 500 vì SMTP tắt):

| Cấu hình client gọi Notification | Số POST tới Notification trong **một** lượt Hangfire |
|---|---|
| Không Polly (`HttpClient.Timeout` 10 giây) | **1** |
| `AddStandardResilienceHandler()` mặc định | **4** (cách nhau ~6–8 giây: mỗi lần Notification mất ~5 giây mới báo lỗi + chờ giữa các lần) |
| Retry 2, `AttemptTimeout` 5 giây, `TotalRequestTimeout` 15 giây | **2** — lần thứ ba bị **tổng thời gian** cắt (`The operation didn't complete within the allowed timeout`) |

Chọn retry ở đâu:

| Lớp | Hợp với | Ví dụ TicketHub |
|---|---|---|
| **Ngoài cùng, bền** (Hangfire, queue + MassTransit, redelivery) | Lỗi **kéo dài** (phút, giờ); sống qua khởi động lại | Job Hangfire 10 lượt, retry của consumer (#65) |
| **Trong cùng, ngắn** (Polly trong `HttpClient`) | Lỗi **thoáng qua** (vài trăm ms) | Retry ít lần, tổng thời gian ngắn |

Có cả hai thì lớp trong phải **nhỏ** (ít lần, tổng thời gian ngắn) để không nhân quá nhiều; lớp ngoài lo chờ lâu. Nhiều tầng service (A → B → C, mỗi tầng retry 3) → 3 × 3 × 3 = 27 lần ở C — **retry storm** làm service đang yếu chết hẳn.

### AG. `AddStandardResilienceHandler` (buổi 67)

```csharp
builder.Services.AddHttpClient<INotificationClient, NotificationClient>(client => client.BaseAddress = notificationOptions.BaseUrl)
    .AddStandardResilienceHandler(options =>
    {
        options.Retry.MaxRetryAttempts = 2;
        options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(5);
        options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(15);
    });
```

Pipeline có sẵn, theo thứ tự (ngoài → trong): rate limiter → **tổng thời gian** (30 giây) → **retry** (3 lần, exponential + jitter, chỉ lỗi tạm thời: 5xx, 408, 429, lỗi mạng, timeout) → **circuit breaker** (≥ 10% lỗi trong 30 giây, tối thiểu 100 request) → **thời gian mỗi lần** (10 giây) *(giá trị mặc định theo tài liệu Microsoft; buổi này đo được: 3 lần retry, tổng thời gian cắt, ràng buộc `SamplingDuration`)*.

Hai điều đã thử:

1. **`HttpClient.Timeout` bị đặt thành vô hạn.** Đặt `client.Timeout = 10s` rồi `.AddStandardResilienceHandler()` → `client.Timeout` đọc ra `-00:00:00.0010000` (`Timeout.InfiniteTimeSpan`); 4 lần gọi kéo dài 22 giây không bị cắt. Thời gian tối đa giờ do `TotalRequestTimeout` quyết định → đặt nó, đừng đặt `HttpClient.Timeout`.
2. **Ràng buộc giữa tham số được kiểm lúc khởi động.** `AttemptTimeout` 20 giây với `CircuitBreaker.SamplingDuration` mặc định 30 giây → `OptionsValidationException: The sampling duration of circuit breaker strategy needs to be at least double of an attempt timeout …` → `Hosting failed to start`, container khởi động lại liên tục.

Retry chỉ an toàn khi bên nhận **idempotent**: Notification chống gửi trùng theo `orderId` (#62, #65) → TicketHub gọi lại thoải mái. Cổng thanh toán cũng retry được nhờ `Idempotency-Key` (#41). Circuit breaker mặc định cần **100** request trong 30 giây mới xét → với lưu lượng nhỏ của TicketHub, gần như không bao giờ ngắt (muốn thấy thì hạ `MinimumThroughput`, như #41).

### AH. Gateway → service: timeout và health check (YARP) (buổi 67)

| Cấu hình cluster | Khi `api` treo (`docker pause`) — đã thử |
|---|---|
| Mặc định | Mỗi request chờ **100 giây** rồi 504 |
| `HttpRequest.ActivityTimeout: 00:00:10` | Mỗi request chờ **10 giây** rồi 504 |
| + `HealthCheck.Active` (5 giây / lần, `/health`) | YARP đánh dấu `api` **Unhealthy**… nhưng request vẫn chờ 10 giây rồi 504 |
| + `AvailableDestinationsPolicy: HealthyAndUnknown` | Request đầu 504 (10 giây); từ ~13 giây: **503 trong 4 ms**; `api` sống lại → 200 |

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

- **Active health check**: gateway tự gọi `/health` của từng destination theo chu kỳ; `ConsecutiveFailures` (mặc định 2 lần lỗi liền) → Unhealthy. **Passive**: đánh giá từ chính request thật (lỗi nhiều → loại một lúc) *(không chạy thử)*.
- **`HealthyOrPanic`** (mặc định): không còn destination khỏe → "hoảng", dùng **tất cả** (thà thử còn hơn chắc chắn lỗi) — với **một** destination nghĩa là health check không đổi gì. **`HealthyAndUnknown`**: chỉ dùng destination khỏe / chưa rõ → không còn → **503 ngay**.
- Với nhiều destination (nhiều instance `api`), health check là thứ giúp gateway **bỏ qua** instance chết, chia tải cho instance còn sống — đây là circuit breaker ở mức gateway.
- Gateway **không retry** mặc định — đúng: request `POST /api/orders` đã tới `api` rồi mới timeout có thể **đã giữ vé**; gửi lại = giữ hai lần. Retry ở gateway chỉ cho request idempotent (GET), và tốt nhất để client quyết định.

### AI. Bảng các cạnh trong TicketHub (buổi 67)

| Cạnh | Timeout | Retry | Ngắt sớm | Còn hở |
|---|---|---|---|---|
| Client → gateway | Do client | Do client | Rate limit 429 (#66) | — |
| Gateway → `api` | 10 giây (#67) | Không (đúng) | Health check → 503 (#67) | Một instance `api` = chết là cả hệ chết |
| `api` → cổng thanh toán | 3 giây / lần, 20 giây tổng (#41) | 3 lần + `Idempotency-Key` (#41) | Circuit breaker (#41) | — |
| `api` → Identity (JWKS) | Mặc định | — | Khóa được cache | Identity chết lâu + xoay khóa → 401 *(suy luận)* |
| `api` → RabbitMQ (publish) | **Không** — chờ kết nối mãi (#64) | Kết nối lại tự động | — | **Request treo, event mất** → Outbox **#68** |
| `api` → Notification (HTTP / gRPC) | 15 giây tổng, 5 giây / lần (#67) / deadline 10 giây (#63) | Polly 2 + Hangfire 10 | Circuit breaker mặc định (ít khi ngắt) | — |
| Notification → SMTP | MailKit mặc định | MassTransit 1 / 5 / 15 giây (#65) | — | — |
| Notification nhận message | — | Queue giữ message (#64) | — | — |

---

## 3. Code & Kịch Bản Thực Hành (Code & Verify)

### A. Tách Notification service — TicketHub (buổi 62)

**Đã tạo sẵn:**
- **Xóa** module rỗng `src/Modules/Notification` (khỏi solution, `TicketHub.Api.csproj`, `Dockerfile`).
- **Service mới** `src/Services/Notification/TicketHub.Notification.Api` (minimal API, cổng dev **5300**): `EmailLog`, `NotificationDbContext` (database `tickethub_notification`), migration `InitialNotification`, `SmtpEmailSender` (MailKit 5), `OrderConfirmedRequest`, `Program.cs` (tự migrate lúc khởi động), `Dockerfile` + `.dockerignore` (build context riêng), `TicketHub.Notification.Api.http`.
- **TicketHub**: event `OrderConfirmed` (`Booking.Contracts`), `Api/Notifications/` (`NotificationClient` + DTO, `OrderConfirmedHandler`, `NotificationJob`), đăng ký typed `HttpClient` trong `Program.cs`, `Notification:BaseUrl` trong `appsettings.Development.json`.
- **Test**: `FakeNotificationClient` thay HTTP; test `Pay_succeeds_sends_confirmation_email_in_background` (**đỏ** tới khi xong bước 4).
- `secrets/notification_connection.txt` trên máy bạn (không commit) — như `tickethub_connection.txt`, chỉ khác `Database=tickethub_notification`.
- `TODO (bước N)` ở: `OrderConfirmedEndpoint.cs` (3), `PaymentResultHandlers.cs` + `OrderConfirmedHandler.cs` (4), `NotificationClient.cs` (5).

**Bước 1 — đọc khung.** Mở `src/Services/Notification/` và `Dockerfile` của nó.

> **Đoán 1:** Dockerfile của Notification có cần `COPY` project nào của TicketHub (SharedKernel, Contracts) không? Database `tickethub_notification` được tạo lúc nào — ai tạo?

<details>
<summary>Đã thử</summary>

- **Không**: `TicketHub.Notification.Api.csproj` không có `ProjectReference` nào → build context chỉ là `src/Services/Notification`; image 192MB.
- Database: `Program.cs` gọi `Database.MigrateAsync()` lúc khởi động → Npgsql **tự tạo database** nếu chưa có, rồi tạo bảng `email_log` + `__EFMigrationsHistory`. `\l` trong Postgres: `tickethub` và `tickethub_notification` cùng một server, hai database.
- Tự migrate lúc khởi động hợp với service **một instance**; nhiều instance cùng khởi động → tách bước migrate như TicketHub (bundle, mục 24).
</details>

- **Bạn đoán:** không cần COPY vì đã tách riêng; database tạo lúc chạy service Notification.
- *Nhận xét:* đúng cả hai. Nói rõ hơn: không cần vì csproj **không có `ProjectReference`** nào ("tách riêng" về code chứ không chỉ về thư mục); "ai tạo" là `Database.MigrateAsync()` trong `Program.cs` — Npgsql tạo database nếu chưa có rồi chạy migration.

**Bước 2 — Mailpit (tự viết).** `compose.yaml`: thêm service `mailpit` (image `axllent/mailpit:v1.34.1`, cổng `8025:8025` giao diện web, `1025:1025` SMTP). Chạy `docker compose up -d mailpit`, mở `http://localhost:8025`.

**Bước 3 — endpoint idempotent (tự viết).** `OrderConfirmedEndpoint.cs`, `TODO (bước 3)`. Chạy Notification (profile `http`, cổng 5300; `db` và `mailpit` đang chạy), gửi lần lượt các request trong `TicketHub.Notification.Api.http`.

> **Đoán 2:** Request thứ hai (cùng `orderId`) trả gì? Mailpit có mấy email?

<details>
<summary>Đã thử</summary>

- Lần 1: `{"orderId":"…","alreadySent":false}`, Mailpit 1 email. Lần 2: `{"orderId":"…","alreadySent":true}`, Mailpit **vẫn 1**.
- Log: `Order … : confirmation email already sent, skipping`.
</details>

- **Bạn đoán:** vẫn 200 nhưng Mailpit chỉ có 1 email.
- *Nhận xét:* đúng. Bổ sung: body khác nhau ở `alreadySent` (false lần đầu, true lần hai) — bên gọi phân biệt được "vừa gửi" và "đã gửi từ trước"; cả hai đều là 200 vì với bên gọi, kết quả mong muốn (khách có email) đã đạt.
- **Code bước 3:** logic đúng (kiểm `email_log` bằng `AsNoTracking().FirstOrDefaultAsync`, gửi, lưu log, trả `alreadySent`). Đã sửa: bọc cả endpoint trong `try { … } catch (Exception ex) { logger.LogError(…); throw; }` → mỗi lỗi bị log **hai lần** (của mình + "An unhandled exception…" của ASP.NET Core), và cả khi client hủy request (`OperationCanceledException`) cũng thành Error. Bỏ try/catch, để exception bay ra; thêm log Information khi gửi thành công.
- **Chạy thật (máy bạn):** 3 request OK; Mailpit **1** email (`TicketHub — xác nhận đơn 11111111-… -> khach@test.local`); database `tickethub_notification` tự tạo, `email_log` 1 dòng.

**Bước 4 — phát event + xếp job (tự viết).**
1. `PaymentResultHandlers.cs`, `TODO (bước 4)`: sau `SaveChangesAsync`, phát `OrderConfirmed` qua `integrationEvents`.
2. `OrderConfirmedHandler.cs`, `TODO (bước 4)`: `jobs.Enqueue<NotificationJob>(job => job.SendOrderConfirmedAsync(email, CancellationToken.None))`.

Chạy `dotnet test tests/TicketHub.Api.Tests` → test email chuyển xanh.

> **Đoán 3:** Vì sao `OrderConfirmedHandler` chỉ **xếp job** chứ không gọi `INotificationClient` luôn? Test chờ tối đa 30 giây — thực tế job chạy sau bao lâu?

<details>
<summary>Đã thử</summary>

- Gọi luôn = HTTP chạy **trong request thanh toán** → Notification chậm / tắt thì khách chờ hoặc thanh toán lỗi (mục 2.D).
- Job chạy sau khoảng **0,4 giây** (Hangfire server trong cùng app lấy job gần như ngay).
- Cả bộ: 50/50 Api, 14/14 Booking (unit test `PaymentSucceededHandler` truyền thêm `IIntegrationEventPublisher` giả), 4/4 Architecture.
</details>

- **Bạn đoán:** gọi ngay mà Notification tắt → thanh toán báo lỗi dù tiền đã trừ, hoặc nuốt lỗi thì mất email.
- *Nhận xét:* đúng ý chính — nêu đủ cả hai ngả xấu. Thêm: Notification **chậm** (chưa chết) thì khách phải chờ theo. Chưa trả lời vế thời gian: job chạy sau ~0,4 giây ("nền" không có nghĩa là chậm).
- **Code bước 4:** phát `OrderConfirmed` sau `SaveChangesAsync` — đúng. `Enqueue` truyền `cancellationToken` của request → đã đổi thành `CancellationToken.None` (job chạy sau khi request xong; Hangfire không lưu token mà tự thay bằng token của server — viết token request dễ khiến người đọc tưởng job bị hủy theo request). Test: 50/50 Api, 14/14 Booking, 4/4 Architecture.

**Bước 5 — gọi HTTP thật (tự viết).** `NotificationClient.cs`, `TODO (bước 5)`: `PostAsJsonAsync` + `EnsureSuccessStatusCode`.

Chạy: Identity (7026), FakeGateway (5118), Notification (5300), TicketHub (5200). Trong `TicketHub.Api.http`: tạo sự kiện → hạng vé → mở bán → giữ vé → thanh toán → mở Mailpit.

Rồi **tắt Notification**, giữ + thanh toán đơn mới, mở `/hangfire` → Jobs.

- **Code bước 5:** `PostAsJsonAsync` + `EnsureSuccessStatusCode` — đúng. Đã bỏ khối `if (!response.IsSuccessStatusCode) throw …` phía sau: `EnsureSuccessStatusCode` đã ném khi không 2xx → `if` không bao giờ đúng (code chết).
- **Chạy thật (máy bạn, 02/12):** 2 đơn `Confirmed`, Mailpit thêm 2 email (`tickethub-tests@unknown.tickethub.local`). Lịch sử job:

```text
 5 | Enqueued → Processing → Succeeded               03:52:45   (Notification bật)
 6 | Processing → Failed                              03:54:34
 6 | Scheduled  Retry attempt 1 of 10: No connection could be made because the target machine actively refused it…   (Notification tắt)
 6 | Failed     03:55:02  Can not change the state to 'Enqueued': target method was not found.
 6 | Scheduled  Retry attempt 2 of 10: Could not resolve type 'TicketHub.Api.Notifications.NotificationJob…'
 6 | Enqueued → Processing → Succeeded               03:56:14   (sau khi bật Notification)
```

- **Bất ngờ ở retry 1:** job bị một **server Hangfire khác** lấy: `ServerId 080fac16f7d2:1:…` = container `tickethub-api-1` của compose (image cũ, build từ #61 — chưa có class `NotificationJob`). Hai app (VS 5200 + container 5280) dùng **chung storage Hangfire** (cùng database `tickethub`) → server nào rảnh thì lấy job; server chạy code cũ không tìm thấy kiểu → `Could not resolve type`, đốt một lượt retry. Lượt sau rơi vào app VS → thành công. Bài học: mọi server Hangfire chung một storage phải chạy **cùng phiên bản code** (deploy lệch phiên bản / chạy thử song song với bản cũ → job lỗi ngẫu nhiên). Bước 6 build lại container sẽ hết.

> **Đoán 4:** Thanh toán khi Notification tắt trả gì? Job ở trạng thái nào? Bật lại Notification thì sao?

<details>
<summary>Đã thử (stack lab62)</summary>

- Thanh toán: **200** `{"orderStatus":"Confirmed","payment":"Succeeded"}` — không bị ảnh hưởng.
- Job: `Enqueued → Processing → Failed → Scheduled` với lý do `Retry attempt 1 of 10: …`. Lần thử lại đầu sau **~40 giây**.
- Bật lại → lần thử kế tiếp `Succeeded`, email tới Mailpit, `email_log` có dòng của đơn.
- Kết quả dưới đây chạy trong compose (lý do lỗi là DNS — bước 7); chạy bằng `dotnet run` thì lý do là lỗi kết nối tới `localhost:5300`, các trạng thái giống hệt.

```text
 Enqueued   | 02:58:46 |
 Processing | 02:58:46 |
 Failed     | 02:58:51 | An exception occurred during performance of the job.
 Scheduled  | 02:58:51 | Retry attempt 1 of 10: Resource temporarily unavailable (notification:8080)
 Enqueued   | 02:59:33 | Triggered by DelayedJobScheduler
 Processing | 02:59:33 |
 Succeeded  | 02:59:33 |
```
</details>

- **Bạn đoán:** thanh toán trả 500; job Failed; bật lại thì gửi lại.
- *Nhận xét:* vế 1 **sai** — thanh toán trả **200 Confirmed**: request thanh toán chỉ *xếp* job, không gọi Notification, nên không biết Notification đang tắt (đây chính là lý do dùng job — Đoán 3). Vế 2 gần đúng: `Failed` chỉ thoáng qua rồi chuyển **`Scheduled`** ("Retry attempt 1 of 10") — chỉ thành Failed hẳn khi hết 10 lượt. Vế 3 đúng, nhưng không gửi *ngay* khi bật: phải chờ tới lượt retry kế tiếp (~40 giây ở lần 1, lâu dần ở các lần sau).

**Bước 6 — cả hệ thống bằng compose (tự viết).** `compose.yaml`:
1. Service `notification`: `build.context: src/Services/Notification`, cổng `5300:8080`, `Smtp__Host: mailpit`, `Smtp__Port: "1025"`, secret `notification_connection` → target `ConnectionStrings__Notification`, `depends_on` db (healthy) + mailpit (started), `restart: on-failure`, healthcheck `wget … /health`.
2. `x-app-env`: thêm `Notification__BaseUrl: http://notification:8080`.
3. Mục `secrets:` cuối file: thêm `notification_connection: file: ./secrets/notification_connection.txt`.

`docker compose up -d --build` → `docker compose ps` (6 service) → thanh toán một đơn qua cổng 5280 (container chạy **Production** → không có `/api/dev/...`; dùng tài khoản đã là ban tổ chức từ trước) → mở Mailpit.

- **Compose lần đầu (5 lỗi, đã sửa):** `build.context: …` (dấu chấm không lồng cấp YAML → phải `build:` + `context:`); `ports: "5300:8080"` và `secrets: source/target` không phải danh sách (`config` báo `services.notification.ports must be a array`); thiếu `Smtp__Host: mailpit` (mặc định `localhost` = chính container); thiếu `Notification__BaseUrl` trong `x-app-env` và khai báo `notification_connection` cuối file. Sửa xong `docker compose config -q` hợp lệ.

> **Đoán 4b:** Email gửi được không? (Gợi ý: `SmtpEmailSender` định dạng tiền bằng `CultureInfo.GetCultureInfo("vi-VN")`; image nền là `aspnet:10.0-alpine` — nhớ bẫy múi giờ ở #57.)

<details>
<summary>Đã thử</summary>

- **Không** — log `notification`:

```text
System.TypeInitializationException: The type initializer for 'TicketHub.Notification.Api.SmtpEmailSender' threw an exception.
 ---> System.Globalization.CultureNotFoundException: Only the invariant culture is supported in globalization-invariant mode.
vi-vn is an invalid culture identifier.
```

- Image .NET alpine bật **InvariantGlobalization** (không có ICU) → chỉ có culture invariant. `dotnet run` trên Windows có ICU nên chạy bình thường — lỗi **chỉ lộ trong container**.
- Đơn vẫn Confirmed, job Hangfire retry. Sửa (không cần thêm ICU ~30MB): tự đặt dấu phân cách nghìn

```csharp
private static readonly NumberFormatInfo VndFormat = new() { NumberGroupSeparator = ".", NumberDecimalDigits = 0 };
// ... item.UnitPrice.ToString("N0", VndFormat)
```

- `docker compose up -d --build notification` → lần retry kế tiếp (~40 giây) gửi được: `- VIP: 2 x 500.000 đ`, `Tổng: 1.000.000 đ`.
</details>

- **Bạn đoán:** không gửi được do lệch múi giờ.
- *Nhận xét:* đúng là **không gửi được**, sai nguyên nhân. Không liên quan múi giờ (Notification không gọi `FindSystemTimeZoneById`): thiếu **dữ liệu culture** — image alpine bật InvariantGlobalization, không có ICU → `GetCultureInfo("vi-VN")` ném `CultureNotFoundException`. Cùng **họ** lỗi với tzdata ở #57: image nhỏ bỏ bớt dữ liệu của hệ điều hành mà Windows có sẵn.
- **Chạy thật (máy bạn):** 6 service healthy; log `notification`: `CultureNotFoundException … vi-vn is an invalid culture identifier`; job #7 `Failed` → `Scheduled` (`Retry attempt 1 of 10: Response status code does not indicate success: 500`). Job do app VS (5200) xử lý — nó vẫn chạy, cũng dùng chung Hangfire, gọi `localhost:5300` = cổng của container notification.
- **Sau khi sửa (`VndFormat`):** job #7 thử lại 4 lần vẫn lỗi (container chưa build lại — build lúc 04:25:12, sau lượt 4 lúc 04:23:01; khoảng cách giữa các lượt tăng dần ~40 giây → 1 phút → 1 phút 15 → 3 phút), lượt 5 lúc 04:26:01 **Succeeded**. Mailpit: `- VIP: 2 x 500.000 đ`, `Tổng: 1.000.000 đ`; log `Email for order 01a234fb-… sent to tickethub-tests@unknown.tickethub.local.`

**Bước 7 — thí nghiệm.** `docker compose stop notification` → thanh toán một đơn → xem lý do lỗi của job ở `/hangfire` → `docker compose start notification`.

<details>
<summary>Đã thử</summary>

`HttpRequestException: Resource temporarily unavailable (notification:8080)` — container dừng thì tên `notification` không còn trong DNS của compose. Start lại → retry kế tiếp thành công.
</details>

- **Chạy thật (máy bạn, chỉ còn container — app VS đã tắt):** job #8 (Notification bật) `Succeeded` sau 1 giây; job #9 (đã `stop notification`): 3 lượt `Retry attempt n of 10: Resource temporarily unavailable (notification:8080)` (04:32:39, 04:33:03, 04:33:33), `start notification` → lượt kế tiếp 04:35:13 `Succeeded`.
- **Phát hiện thêm:** Mailpit chỉ còn email của lần này — Mailpit mặc định lưu email **trong RAM**, `docker compose stop` (hạ cả stack) xóa hết email cũ. Muốn giữ: volume + `MP_DATABASE=/data/mailpit.db`. Với SMTP giả cho máy dev, mất khi restart là chấp nhận được.
- Container `api` chạy Production → `/hangfire` không mở (dashboard chỉ map ở Development) → xem trạng thái job bằng truy vấn bảng `hangfire.job` / `hangfire.state`:

```powershell
docker exec tickethub-db-1 psql -U postgres -d tickethub -c "select j.id, s.name, to_char(s.createdat,'HH24:MI:SS') t, left(s.reason,75) reason from hangfire.job j join hangfire.state s on s.jobid = j.id where j.invocationdata::text like '%NotificationJob%' order by j.id, s.id"
```

**Kết quả buổi:** `docker compose ps` có `notification` + `mailpit` healthy; thanh toán qua TicketHub (5280) → email trong Mailpit; tắt Notification không làm hỏng thanh toán.

### B. Thêm gRPC cho Notification và TicketHub (buổi 63)

**Đã tạo sẵn:**
- **Notification**: package `Grpc.AspNetCore` + `Grpc.AspNetCore.Server.Reflection`; `Protos/notification.proto`; `<Protobuf … GrpcServices="Server" />`; tách logic gửi email ra **`OrderConfirmationSender`** (code bước 3 của #62 — endpoint REST giờ chỉ gọi nó); `Program.cs`: `AddGrpc`, `AddGrpcReflection`, `MapGrpcService<NotificationsGrpcService>`, `MapGrpcReflectionService`; khung `Grpc/NotificationsGrpcService.cs`.
- **TicketHub**: package `Grpc.Net.ClientFactory`, `Google.Protobuf`, `Grpc.Tools`; `<Protobuf Include="..\Services\Notification\…\notification.proto" GrpcServices="Client" />`; `NotificationOptions` thêm `GrpcUrl`, `Transport`; `Program.cs`: `Transport == "Grpc"` → `AddGrpcClient` + `GrpcNotificationClient`, ngược lại REST như #62; `appsettings.Development.json`: `GrpcUrl = http://localhost:5301`, `Transport = Grpc`; khung `Notifications/GrpcNotificationClient.cs`.
- `TODO (bước N)`: `NotificationsGrpcService.cs` (2), `GrpcNotificationClient.cs` (4).
- Công cụ gọi gRPC bằng tay: **grpcurl** qua Docker (không cần cài) — `docker run --rm fullstorydev/grpcurl:v1.9.3 …`.

**Bước 1 — đọc `.proto`.** Mở `Protos/notification.proto`. Build Notification, xem code sinh ra (`obj/…/Protos/Notification.cs`, `NotificationGrpc.cs`).

> **Đoán 1:** Số `= 1`, `= 2` trong message dùng để làm gì? Đổi tên `customer_email` thành `email` thì client cũ (chưa build lại) còn đọc đúng không? Còn đổi `= 2` thành `= 6`?

<details>
<summary>Đã thử</summary>

- Số = **field number**, thứ được ghi lên đường truyền (mỗi trường: số + kiểu → nội dung). Tên chỉ có trong code sinh ra.
- Đổi **tên** → client cũ vẫn đúng (số không đổi). Đổi **số** → client cũ gửi trường số 2, server mới chờ số 6 → trường số 2 lạ bị bỏ qua, email rỗng — không lỗi, **sai im lặng** (theo quy tắc protobuf: trường không biết thì bỏ qua; phần này không chạy thử).
- Sinh ra: lớp `OrderConfirmedMessage`, `SendResult` (message) và `Notifications.NotificationsBase` (server) — client sinh `Notifications.NotificationsClient`.
</details>

- **Bạn đoán:** số = field number, thứ được ghi lên đường truyền, tên chỉ có trong code sinh ra; đổi tên thì client cũ vẫn đúng; đổi số thì client cũ gửi trường số 2, server mới chờ số 6 → trường số 2 lạ bị bỏ qua.
- **Nhận xét:** đúng cả ba ý. Bổ sung hệ quả: server nhận `customer_email` rỗng mà **không báo lỗi** — sai im lặng, nguy hiểm hơn lỗi rõ ràng. Quy tắc: field number đã phát hành thì **không đổi, không tái dùng**; bỏ trường thì ghi `reserved 2;` (và `reserved "customer_email";`) để không ai lỡ dùng lại số đó.

**Bước 2 — server gRPC (tự viết).** `Grpc/NotificationsGrpcService.cs`, `TODO (bước 2)`: `Guid.TryParse(request.OrderId)` (sai → `throw new RpcException(new Status(StatusCode.InvalidArgument, …))`), tạo `OrderConfirmedRequest` (`long` → `decimal`, `Items` → `List<OrderConfirmedLine>`), `await sender.SendAsync(order, context.CancellationToken)`, trả `new SendResult { AlreadySent = … }`.

- **Code:** `Guid.TryParse` → `InvalidArgument`; dựng `OrderConfirmedRequest` (`long` → `decimal` ngầm định, `Items.Select(...).ToList()`); `SendAsync(..., context.CancellationToken)`; trả `SendResult`. Build 0 lỗi.
- **Nhận xét:** đúng, gần như trùng bản mẫu. Góp ý nhỏ: message lỗi nên kèm giá trị sai (`$"order_id '{request.OrderId}' is not a Guid"`) để bên gọi đọc `Detail` là biết sai ở đâu (đã sửa theo).

**Bước 3 — chạy và gọi bằng grpcurl.** Container `notification` của compose đang giữ cổng 5300 → tắt trước: `docker compose stop notification`. Chạy Notification (profile `http`, cổng 5300; `db`, `mailpit` trong compose đang chạy). Ở PowerShell:

```powershell
docker run --rm fullstorydev/grpcurl:v1.9.3 -plaintext host.docker.internal:5300 list
```

> **Đoán 2:** Lệnh trên ra gì? (Gợi ý: cổng 5300 không TLS, Kestrel mặc định `Http1AndHttp2`.)

<details>
<summary>Đã thử</summary>

`Failed to dial target host "host.docker.internal:5300": context deadline exceeded` — không TLS thì Kestrel không thương lượng được HTTP/2, cổng chỉ chạy HTTP/1.1 (`/health` vẫn 200). Mục 2.K.
</details>

- **Bạn đoán:** failed.
- **Nhận xét:** đúng là lỗi, nhưng thiếu lý do. Lý do: chọn HTTP/2 trên `Http1AndHttp2` cần **ALPN**, mà ALPN nằm trong bắt tay TLS. Cổng `http://` không có TLS → Kestrel chỉ nói HTTP/1.1. grpcurl `-plaintext` mở thẳng HTTP/2 (h2c), không được trả lời → chờ đến hết hạn → `context deadline exceeded`, không phải lỗi "connection refused" (cổng vẫn mở, `/health` vẫn 200).
- **Bạn chạy:** `Failed to dial target host "host.docker.internal:5300": context deadline exceeded` — khớp bản thử.

Sửa: `appsettings.json` của Notification thêm

```json
"Kestrel": {
  "Endpoints": {
    "Http": { "Url": "http://+:8080", "Protocols": "Http1" },
    "Grpc": { "Url": "http://+:8081", "Protocols": "Http2" }
  }
},
```

`appsettings.Development.json` ghi đè URL cho máy dev: `"Http": { "Url": "http://localhost:5300" }`, `"Grpc": { "Url": "http://localhost:5301" }`. Chạy lại rồi:

```powershell
$g = "fullstorydev/grpcurl:v1.9.3"
docker run --rm $g -plaintext host.docker.internal:5301 list
docker run --rm $g -plaintext host.docker.internal:5301 describe tickethub.notification.v1.Notifications
# PowerShell 5.1: dấu " trong JSON phải viết \" (không thì bị rơi khi truyền cho docker)
docker run --rm $g -plaintext -d '{\"orderId\":\"aaaaaaaa-0000-0000-0000-000000000001\",\"customerEmail\":\"grpc@test.local\",\"eventTitle\":\"gRPC\",\"total\":1000000,\"items\":[{\"ticketTypeName\":\"VIP\",\"quantity\":2,\"unitPrice\":500000}]}' host.docker.internal:5301 tickethub.notification.v1.Notifications/SendOrderConfirmed
```

> **Đoán 3:** Lần gọi đầu và lần gọi thứ hai (cùng `orderId`) in ra gì? Gửi `{\"orderId\":\"abc\"}` thì sao?

<details>
<summary>Đã thử</summary>

```text
list     → grpc.reflection.v1.ServerReflection, grpc.reflection.v1alpha.ServerReflection, tickethub.notification.v1.Notifications
lần 1    → {}                          ← already_sent = false là giá trị mặc định → không gửi lên đường truyền (0 byte)
lần 2    → { "already_sent": true }
"abc"    → ERROR: Code: InvalidArgument  Message: order_id 'abc' is not a Guid
Mailpit  → 1 email
```

- `list` / `describe` chạy được nhờ **reflection** (`AddGrpcReflection`) — không cần file `.proto` ở máy gọi.
- `Invoke-WebRequest http://localhost:5301/health` (HTTP/1.1 vào cổng Http2) → `400 Bad Request`.
- Gõ JSON có `"` thường trong PowerShell 5.1 → `error getting request data: invalid character 'o' looking for beginning of object key string`; đưa qua stdin (`Get-Content … | docker run -i … -d '@'`) → BOM làm lỗi `invalid character 'ï'` → dùng `\"`.
</details>

- **Cấu hình (bạn làm):** `Kestrel:Endpoints` đúng ở cả hai file. Log có `warn: Overriding address(es) '…'. Binding to endpoints defined via IConfiguration …` — bình thường: có `Kestrel:Endpoints` thì `applicationUrl` / `ASPNETCORE_URLS` bị bỏ qua.
- **Bạn đoán:** lần đầu `already_sent: false`, lần 2 `true`; gửi `abc` báo không phải Guid.
- **Nhận xét:** đúng 2/3. Lần 2 và `abc` (`InvalidArgument`, Detail `order_id 'abc' is not a Guid`) đúng. Lần đầu in `{}` chứ không phải `already_sent: false`: proto3 **không ghi giá trị mặc định** (false, 0, "") lên đường truyền → bên nhận không phân biệt được "false" với "không gửi". Cần phân biệt thì dùng `optional bool` hoặc wrapper type (`google.protobuf.BoolValue`).
- **Bạn chạy:** 5300 vẫn `context deadline exceeded` (giờ là `Http1` hẳn); 5301 `list` ra 3 service, `describe` ra `rpc SendOrderConfirmed`; lần gọi đầu `{}`, lần 2 `{ "already_sent": true }`, `abc` → `InvalidArgument` / `order_id 'abc' is not a Guid`; `email_log` 1 dòng, Mailpit 1 email — khớp bản thử.

**Bước 4 — client gRPC (tự viết).** `Notifications/GrpcNotificationClient.cs`, `TODO (bước 4)`: tạo `OrderConfirmedMessage` (Guid → `ToString()`, `decimal` → `(long)`, `message.Items.AddRange(...)`), gọi `await grpc.SendOrderConfirmedAsync(message, deadline: DateTime.UtcNow.AddSeconds(10), cancellationToken: cancellationToken)`.

Chạy Notification (5300 / 5301) + TicketHub (5200, `Transport = Grpc`) + Identity + FakeGateway → giữ vé, thanh toán (`TicketHub.Api.http`) → Mailpit.

> **Đoán 4:** Notification tắt thì lý do lỗi của job trong Hangfire khác gì so với khi dùng REST (#62)?

<details>
<summary>Đã thử (stack lab63)</summary>

- REST: `HttpRequestException: … (notification:8080)`. gRPC: `RpcException` — `Retry attempt 1 of 10: Status(StatusCode="Unavailable", Detail="Error connecting to subchannel.")`. Hangfire retry như cũ; bật lại → `Succeeded`.
- Các lỗi khác (client .NET, bản sao):

```text
gọi nhầm cổng Http1 → StatusCode="Internal" … HTTP/2 error code 'HTTP_1_1_REQUIRED'
SMTP chết           → StatusCode="Unknown", Detail="Exception was thrown by handler."   (sau ~6 giây)
Notification tắt    → StatusCode="Unavailable", Detail="Error connecting to subchannel." … actively refused it
```
</details>

- **Bạn chạy (lần 1):** job báo `Resource temporarily unavailable (notification:8080)` — lỗi **REST**, không phải gRPC. Nguyên nhân: container `api` của compose (code #62, chưa có gRPC, `Transport` mặc định `Http`) vẫn chạy và **dùng chung storage Hangfire** (DB `tickethub`) với TicketHub chạy từ VS → server Hangfire trong container nhặt job, gọi REST tới `notification:8080` (container đã stop → DNS lỗi). Job do server nào nhặt thì chạy theo code và cấu hình của server đó (bẫy giống #62). Sửa: `docker compose stop api` khi thử bằng VS.
- **Bạn chạy (lần 2, chỉ còn server VS):** thanh toán qua gRPC → Mailpit có email; tắt Notification → job báo `Status(StatusCode="Unavailable", Detail="Error connecting to subchannel.")` — khớp bản thử.
- **Code:** bản đầu thiếu `CustomerEmail`, `EventTitle` — proto3 không bắt buộc trường nào, thiếu thì bên kia nhận `""` mà không lỗi (cùng kiểu sai im lặng như Đoán 1). Đã bổ sung; build 0 lỗi, test xanh.
- **Bạn đoán:** REST trả exception, còn gRPC trả số lần đã retry 1 of 10.
- **Nhận xét:** chưa đúng. `Retry attempt 1 of 10` là của **Hangfire** (`[AutomaticRetry(Attempts = 10)]`), giống nhau ở cả hai cách. gRPC cũng ném exception — chỉ khác **loại**: REST `HttpRequestException` (lỗi tầng HTTP, không có mã), gRPC `RpcException` mang **status code** `Unavailable` (+ Detail). Status code là thứ bên gọi dùng để quyết định: `Unavailable` / `DeadlineExceeded` → thử lại; `InvalidArgument` → thử lại vô ích.

**Bước 5 — compose (tự viết).** `compose.yaml`:
1. `notification.ports`: thêm `- "5301:8081"` (gọi thử bằng grpcurl).
2. `x-app-env`: `Notification__GrpcUrl: http://notification:8081`, `Notification__Transport: Grpc`.

`docker compose up -d --build` → giữ vé + thanh toán qua cổng 5280 → Mailpit.

> **Đoán 5:** Image .NET đặt sẵn `ASPNETCORE_HTTP_PORTS=8080`, còn `appsettings.json` khai báo `Kestrel:Endpoints` 8080 (Http1) + 8081 (Http2). Container `notification` nghe ở cổng nào? Healthcheck `wget http://localhost:8080/health` còn chạy không?

- **Bạn đoán:** nghe cổng 8081, healthcheck vẫn hoạt động.
- **Nhận xét:** đúng một nửa. Nghe **cả 8080 và 8081** — `Kestrel:Endpoints` thay hẳn `ASPNETCORE_HTTP_PORTS` (log `Overriding address(es) 'http://*:8080'`), nhưng chính nó cũng khai báo 8080 (Http1). Healthcheck chạy vì 8080 là HTTP/1.1 — `wget` chỉ nói HTTP/1.1; nếu 8080 để `Http2` thì healthcheck hỏng, container báo `unhealthy` dù gRPC vẫn chạy.
- **Code (compose):** `x-app-env` thêm `Notification__GrpcUrl`, `Notification__Transport: Grpc`; `notification.ports` thêm `5301:8081` — đúng.
- **Bạn chạy:** lần đầu `pay` → 500 vì FakeGateway (5118) chưa bật (`Connection refused (host.docker.internal:5118)` — không liên quan gRPC). Bật lại → `Confirmed`; log `notification`: `Overriding address(es) 'http://*:8080'`, nghe 8081 + 8080, `Email for order 01a23605-… sent`; Mailpit có email — khớp bản thử.

<details>
<summary>Đã thử (stack lab63)</summary>

- Log `notification`: `Overriding address(es) 'http://*:8080'. Binding to endpoints defined via IConfiguration…`, `Now listening on: http://[::]:8081`, `http://[::]:8080`.
- Thanh toán `Confirmed`, Mailpit 1 email; bật `Logging__LogLevel__Grpc: Debug` thấy `Grpc.AspNetCore.Server.ServerCallHandler` → lời gọi đi qua gRPC.
- Healthcheck (`wget http://localhost:8080/health`) vẫn chạy — cổng 8080 là HTTP/1.1.
</details>

**Bước 6 — so sánh kích thước.** Cùng một đơn (1 hạng vé, tên sự kiện tiếng Việt):

```text
JSON (REST #62)  213 byte  {"orderId":"01a234e3-…","customerEmail":"client@test.local","eventTitle":"Đêm nhạc gRPC",…}
Protobuf (gRPC)   93 byte  0A24 3031… 1211 636C… 1A11 C490…
SendResult(false)  0 byte · SendResult(true) 2 byte
```

JSON lặp lại tên trường mỗi lần gửi và `System.Text.Json` mặc định escape ký tự tiếng Việt (`Đ`); protobuf chỉ ghi số trường + giá trị, chữ UTF-8 nguyên bản.

**Kết quả buổi:** thanh toán qua TicketHub → **gRPC** → Notification → Mailpit (dev và compose); note khi nào chọn gRPC: mục 2.M.

### C. Đã tạo sẵn (buổi 64)

- **Cả hai project**: package `MassTransit.RabbitMQ` 8.5.12; hợp đồng `OrderConfirmedEvent` (+ `OrderConfirmedEventLine`), **namespace `TicketHub.Contracts`** — TicketHub: `Notifications/OrderConfirmedEvent.cs`, Notification: `Messaging/OrderConfirmedEvent.cs`.
- **TicketHub**: `Program.cs` — `Transport == "Bus"` → `AddMassTransit(... UsingRabbitMq ...)` + `OrderConfirmedBusHandler` thay `OrderConfirmedHandler` (job Hangfire); `NotificationOptions.Transport` ghi chú thêm `Bus`; `appsettings.Development.json`: `ConnectionStrings:RabbitMq = amqp://guest:guest@localhost:5672`, `Transport = Bus`; khung `Notifications/OrderConfirmedBusHandler.cs`.
- **Notification**: `appsettings.Development.json`: `ConnectionStrings:RabbitMq`; khung `Messaging/OrderConfirmedConsumer.cs`.
- **Test**: `TicketHubApiFactory` đặt `Notification:Transport = Http` → test vẫn đi job Hangfire + `FakeNotificationClient`, không cần RabbitMQ.
- `TODO (bước N)`: `OrderConfirmedConsumer.cs` + `Program.cs` của Notification (2), `OrderConfirmedBusHandler.cs` (3), `compose.yaml` (1, 7).

### D. Các bước (buổi 64)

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

Exchange theo **kiểu message** → exchange của **endpoint** → **queue**. TicketHub chưa chạy mà exchange của message đã có — do **bên nhận** tạo (`ConfigureEndpoints`). Mục 2.P.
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
- Get messages: `content_type: application/vnd.masstransit+json`, `delivery_mode: 2` (persistent), payload **1231 byte** — envelope ở mục 2.P (`messageType: urn:message:TicketHub.Contracts:OrderConfirmedEvent`, `total: "1000000.00"`).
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

### E. Đã tạo sẵn (buổi 65)

- `scripts/publish-order-confirmed.ps1`: phát tay `OrderConfirmedEvent` qua HTTP API của RabbitMQ — `-Count 5` (5 bản cùng `orderId`, khác `MessageId`), `-OrderId`, `-Email "khong-phai-email"`.
- `rabbitmq/enabled_plugins` + `compose.yaml` gắn vào `/etc/rabbitmq/enabled_plugins` → bật thêm `rabbitmq_shovel`, `rabbitmq_shovel_management` (mục **Move messages**).
- `TODO (bước N)`: `Program.cs` của Notification (2, 3), `OrderConfirmationSender.cs` (5).

### F. Chạy (buổi 65)

Cả hệ thống bằng compose (như cuối #64): `docker compose up -d --build` — `rabbitmq` có thêm `volumes` (file plugin) nên compose tự tạo lại container; dữ liệu vẫn giữ nhờ volume + `hostname`. Sau mỗi lần sửa Notification: `docker compose up -d --build notification`. Xem log: `docker compose logs -f notification`. Giao diện RabbitMQ: http://localhost:15672.

### G. Các bước (buổi 65)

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

### H. Đã tạo sẵn (buổi 66)

- Project **`src/Gateway/TicketHub.Gateway`** (thêm vào `TicketHub.slnx`): package `Yarp.ReverseProxy` 2.3.0, `Microsoft.AspNetCore.Authentication.JwtBearer` 10.0.14; `launchSettings.json` cổng **5270**; `GatewayPolicies.cs` (tên policy + `RequireScope` tách chuỗi scope như #61); `Dockerfile` riêng (build context `src/Gateway`, như Notification).
- `Program.cs`: `AddJwtBearer` (giống #61, có `MetadataAddress` / `AcceptAnyServerCertificate` cho container), `AddReverseProxy().LoadFromConfig(...)`, `MapHealthChecks("/health")`, `MapReverseProxy()`.
- `appsettings.json`: `Identity:Authority`, `Identity:Audience`.
- `TODO (bước N)`: `appsettings.json` + `appsettings.Development.json` — mục `ReverseProxy` (1, 2, 3); `Program.cs` — policy, middleware, rate limiter (2, 3); `compose.yaml` (5).

### I. Các bước (buổi 66)

**Bước 1 — Route đầu tiên (tự viết).** `appsettings.json` của gateway, `TODO (bước 1)`: mục `ReverseProxy` với cluster `tickethub` (destination `http://api:8080/`) và **một** route `api`: `Path` `/api/{**rest}`, **chưa** có `AuthorizationPolicy`. `appsettings.Development.json`: ghi đè destination thành `http://localhost:5200/`.

Chạy TicketHub (VS, 5200) + gateway (VS / `dotnet run --project src/Gateway/TicketHub.Gateway`, 5270). Gọi qua gateway:

```powershell
Invoke-RestMethod http://localhost:5270/api/events
Invoke-WebRequest http://localhost:5270/health -UseBasicParsing | Select-Object StatusCode, Content
Invoke-WebRequest http://localhost:5270/hangfire -UseBasicParsing   # Hangfire dashboard có ở 5200 (Development)
```

> **Đoán 1:** `/api/events` qua 5270 trả gì? `/health` của 5270 là health của ai? `/hangfire` qua gateway thì sao? Gọi `POST http://localhost:5270/api/orders` **không token** → ai trả 401, gateway hay TicketHub?

<details>
<summary>Đã thử</summary>

- `/api/events` → 200, đúng danh sách như gọi 5200 (YARP giữ nguyên path + query).
- `/health` → `Healthy` của **gateway** (gateway tự có `MapHealthChecks`, không chuyển xuống).
- `/hangfire` → **404**: không route nào khớp → gateway không chuyển. Gateway quyết định đường nào được mở ra ngoài.
- `POST /api/orders` không token → 401 do **TicketHub** trả (log TicketHub có `HTTP POST /api/orders responded 401`): route chưa có policy → gateway cho qua (đã thử: route không có `AuthorizationPolicy` → request tới service, service 401).
</details>

- **Bạn đoán:** `/api/events` 200; `/health` của gateway; `/hangfire` 404; `POST /api/orders` không token → 401.
- **Nhận xét:** đúng ba ý đầu. Ý 4 đúng mã nhưng thiếu phần chính của câu hỏi — **ai** trả: **TicketHub**, không phải gateway. Route `api` chưa có `AuthorizationPolicy` → gateway không kiểm gì, chuyển thẳng xuống; JwtBearer của TicketHub (#61) chặn. Phân biệt bằng log: TicketHub có dòng `HTTP POST /api/orders responded 401`. Bước 2 đổi điều này: 401 trả ngay ở gateway, TicketHub không thấy request.
- **Code:** route `api` (`/api/{**rest}`) + cluster `tickethub`, destination ghi đè ở Development — đúng. Tên destination ban đầu `destination1` (hai file trùng nhau nên chạy đúng) → đổi thành `api` cho khớp bài. Lưu ý: hai file đặt **khác** tên → cấu hình gộp thành **hai** destination → YARP chia tải sang cả `api:8080` lẫn `localhost:5200`.
- **Bạn chạy (Claude gọi kiểm tra):** qua 5270 — `/api/events` 200, `/health` 200 (gateway), `/hangfire` 404, `POST /api/orders` không token → `401 WWW-Authenticate: Bearer`; log TicketHub có `POST /api/orders` → **401** (TicketHub trả, gateway chỉ chuyển) — khớp bản thử.

**Bước 2 — Xác thực ở gateway (tự viết).**

1. `Program.cs`, `TODO (bước 2)`:

```csharp
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(GatewayPolicies.ApiScope, policy => policy
        .RequireAuthenticatedUser()
        .RequireScope(GatewayPolicies.ApiScope));
```

và sau `var app = builder.Build();`: `app.UseAuthentication(); app.UseAuthorization();`.

2. `appsettings.json`: route `api` thêm `"AuthorizationPolicy": "tickethub.api"`; thêm route **`events-public`** (`/api/events/{**rest}`, `Methods: ["GET"]`, `"AuthorizationPolicy": "anonymous"`) và **`events-hub`** (`/hubs/{**rest}`, `anonymous` — SignalR #42).

Lấy token (`.\scripts\get-test-token.ps1`), gọi qua 5270: `GET /api/events` không token, `POST /api/orders` không token, `GET /api/organizer/events` có token.

> **Đoán 2:** `POST /api/orders` không token → ai trả 401, log TicketHub có dòng nào không? Nếu **quên** route `events-public` thì khách vãng lai xem danh sách sự kiện được không? Gõ nhầm `"AuthorizationPolicy": "tickethub-api"` (gạch ngang) thì sao?

<details>
<summary>Đã thử (stack lab66)</summary>

- Không token: `POST /api/orders` → **401 `WWW-Authenticate: Bearer` từ gateway**; log `api` **không có** dòng nào cho request đó (chỉ thấy `GET /api/events`). `GET /api/organizer/events` → 401 tương tự.
- `GET /api/events`, `/api/events/` không token → 200 (route `events-public` cụ thể hơn route `api` → thắng).
- Quên route công khai (đổi `events-public` sang `tickethub.api`) → `GET /api/events` **401** — khách vãng lai không xem được sự kiện, dù TicketHub cho `AllowAnonymous`.
- Gõ sai tên policy → gateway **không khởi động**: `InvalidOperationException: Unable to load or apply the proxy configuration … Authorization policy 'tickethub-api' not found for route 'api'.`
- Có token: tạo sự kiện → giữ vé → thanh toán qua gateway → `Confirmed`, email tới Mailpit.
- SignalR qua gateway: `POST /hubs/events/negotiate` → 200, nâng cấp WebSocket → **101**.
</details>

- **Bạn đoán:** gateway trả 401, log TicketHub không có vì bị chặn ở gateway; quên route công khai → không xem được, trả 404; gõ sai tên policy → 403.
- **Nhận xét:** đúng ý 1. Ý 2 đúng "không xem được" nhưng sai mã: **401**, không phải 404 — `GET /api/events` vẫn **khớp** route `api` (`/api/{**rest}`), route đó đòi token → 401; 404 chỉ khi **không route nào** khớp (như `/hangfire`). Ý 3 sai: không có request nào được trả lời cả — YARP **kiểm cấu hình lúc khởi động**, tên policy không tồn tại → gateway **không chạy được** (`Authorization policy 'tickethub-api' not found for route 'api'`). 403 là khi token hợp lệ nhưng không đủ quyền (ví dụ thiếu scope).
- **Code:** `AddAuthorizationBuilder().AddPolicy(GatewayPolicies.ApiScope, … RequireAuthenticatedUser().RequireScope(…))`, `UseAuthentication` + `UseAuthorization`; route `api` có `tickethub.api`, thêm `events-public` (GET, `anonymous`), `events-hub` (`anonymous`) — đúng.
- **Bạn chạy (TicketHub 5200 đang tắt, chỉ gateway chạy):** `POST /api/orders` không token → **401 `WWW-Authenticate: Bearer`** — TicketHub không chạy mà vẫn 401 → chắc chắn do gateway chặn; `GET /api/events` → **502 Bad Gateway**: route khớp, cho qua, nhưng destination `localhost:5200` không trả lời — gateway sống nhưng service chết (bẫy 4.AK: `/health` của gateway vẫn 200).
- **Bạn chạy (tiếp):** lần chạy trước khi thêm `AddPolicy` → `Authorization policy 'tickethub.api' not found for route 'api'` (tên **đúng** nhưng chưa đăng ký policy — cùng lỗi với gõ sai tên); sửa `appsettings.json` lúc gateway đang chạy → YARP **tự nạp lại** cấu hình (`Loading proxy data from config.`, lỗi thì `Failed to apply the new config`). Bật TicketHub → `GET /api/events` không token 200, `GET /api/organizer/events` có token 200 (log TicketHub cả hai 200) — khớp bản thử.

**Bước 3 — Rate limit route giữ vé (tự viết).** `Program.cs`, `TODO (bước 3)`: `AddRateLimiter` (mục 2.AB) và `app.UseRateLimiter();` **sau** `UseAuthorization`. `appsettings.json`: thêm route **`hold-tickets`** (`Path` `/api/orders`, `Methods: ["POST"]`, `AuthorizationPolicy` `tickethub.api`, `"RateLimiterPolicy": "hold-tickets"`). Gửi 7 `POST /api/orders` (body `{"items":[]}`, có token) liền nhau, rồi đợi 10 giây gửi thêm 1.

> **Đoán 3:** 7 request → mấy cái tới TicketHub, mấy cái bị chặn, mã gì? Response bị chặn có `Retry-After` không? Sau 10 giây?

<details>
<summary>Đã thử (stack lab66)</summary>

- `#1–#5` → **400** (TicketHub trả: `items` rỗng không hợp lệ — vẫn tính vào giới hạn), `#6–#7` → **429** từ gateway. Log `api`: đúng **5** dòng `POST /api/orders`.
- 429 **không** có header `Retry-After`.
- Sau 10 giây: cửa sổ mới → request lại tới TicketHub (400).
- Route `hold-tickets` (`POST /api/orders`, chữ cố định) thắng route `api` (`/api/{**rest}`).
</details>

- **Bạn đoán:** 5 tới, 2 bị chặn với mã 400; có `Retry-After`; sau 10 giây gửi tiếp được.
- **Nhận xét:** đúng 5 / 2 và ý 3. Sai mã: bị chặn là **429 Too Many Requests** (do `RejectionStatusCode`) từ **gateway**; **400** là của 5 request **tới được** TicketHub (body `items` rỗng không hợp lệ) — 400 / 429 cho biết ai trả lời. Sai `Retry-After`: fixed window limiter của ASP.NET Core **không tự thêm** header này; muốn có thì đọc `MetadataName.RetryAfter` từ lease trong `OnRejected` rồi gắn vào response.
- **Code:** `AddRateLimiter` đúng (tách `partitionKey`, ghi rõ `QueueLimit = 0`, `AutoReplenishment`). Hai lỗi, Claude sửa: (1) thiếu `app.UseRateLimiter();` (còn nguyên dòng TODO) → policy không áp dụng; (2) route `hold-tickets` để `"/api/orders/{**rest}"` → khớp cả `POST /api/orders/{id}/pay` → thanh toán bị tính chung giới hạn giữ vé; đổi thành `"/api/orders"`.
- **Bạn chạy (log TicketHub):** trước khi sửa, 7 request → **7** dòng `POST /api/orders` 400 (06:40:32, không giới hạn); sau khi sửa, 7 request → **5** dòng (06:42:25), lô sau 16 giây → lại **5** dòng (06:42:41, cửa sổ mới) — khớp bản thử.

**Bước 4 — Gateway thêm gì vào request (Claude chạy).** Trỏ destination của gateway tới một server Python in ra header nhận được.

> **Đoán 4:** TicketHub thấy request đến từ IP nào — của client hay của gateway? Header `Host` nhận được là gì?

<details>
<summary>Đã thử</summary>

Kết quả ở mục 2.AC: `Host` = địa chỉ **destination**; IP kết nối = **gateway**; IP thật nằm trong `X-Forwarded-For`; thêm `X-Forwarded-Host`, `X-Forwarded-Proto`, `traceparent`; header khác và query giữ nguyên. TicketHub hiện không gọi `UseForwardedHeaders` → mọi request trông như từ gateway.
</details>

- **Bạn đoán:** TicketHub thấy IP của gateway; `Host` không đoán được.
- **Nhận xét:** đúng ý 1. Ý 2: YARP mặc định **thay** `Host` bằng host của **destination** (`api:8080`, `localhost:5200`) — giống như chính gateway là client mới gọi tới; Host client gửi được giữ trong `X-Forwarded-Host`. Muốn giữ nguyên Host gốc: transform `RequestHeaderOriginalHost: true` trên route (*không chạy thử*). Hệ quả: code dựng URL tuyệt đối từ `Request.Host` (link trong email, header `Location`) sẽ ra địa chỉ **nội bộ** — cần `UseForwardedHeaders` để đọc lại từ `X-Forwarded-Host` / `X-Forwarded-Proto`.

**Bước 5 — Compose (tự viết).** `compose.yaml`:

1. Service `api`: **xóa** `ports` (giữ lại một dòng comment giải thích).
2. Thêm service `gateway`: `build.context: src/Gateway`, `ports: "${API_PORT:-5280}:8080"`, `environment`: `Identity__MetadataAddress: https://host.docker.internal:7026/.well-known/openid-configuration`, `Identity__AcceptAnyServerCertificate: "true"`; `depends_on: api: condition: service_healthy`; healthcheck `wget http://localhost:8080/health` như các service khác.

Tắt gateway / TicketHub chạy trên máy → `docker compose up -d --build` → chạy lại luồng trong `TicketHub.Api.http` (vẫn `@host = http://localhost:5280`).

> **Đoán 5:** File `.http` có phải sửa gì không? Từ máy còn gọi thẳng được `api` không? Từ **trong** network, gọi thẳng `http://api:8080/api/organizer/events` không token thì sao?

<details>
<summary>Đã thử (stack lab66)</summary>

- `.http` **không** đổi: 5280 giờ là gateway, path giữ nguyên → luồng tạo sự kiện → giữ vé → thanh toán → email chạy như cũ.
- `docker port <api>` rỗng — từ máy không vào `api` được nữa.
- `docker compose exec gateway wget -S -qO- http://api:8080/api/organizer/events` → **401** do TicketHub tự kiểm; `wget -qO- http://api:8080/health` → `Healthy`.
- `/hangfire`, `/openapi/v1.json`, `/` qua 5280 → **404** (không có route).
</details>

- **Bạn đoán:** có sửa `@host` vì giờ gọi qua gateway; từ máy không gọi thẳng `api` được vì đã đóng cổng; trong network gọi thẳng không token → 401.
- **Nhận xét:** đúng ý 2 và 3. Ý 1 sai: **không** sửa — gateway nhận đúng cổng cũ `"${API_PORT:-5280}:8080"`, path giữ nguyên → với client, 5280 vẫn là "TicketHub", chỉ là bên trong có thêm một hop. Đó là lợi ích của gateway: đổi cấu trúc bên trong (thêm / tách service) mà client không phải biết.
- **Code (compose):** `api` bỏ `ports`, service `gateway` đúng — trừ `build.context: /scr/Gateway` (gõ nhầm `scr` + `/` đầu = đường dẫn tuyệt đối; `docker compose config` không bắt lỗi thư mục không tồn tại) → Claude sửa thành `src/Gateway`.
- **Bạn chạy:** build `gateway` lỗi ở `RUN dotnet publish … --no-restore` (exit 1). Nguyên nhân (thiếu sót của scaffold): `src/Gateway` **không có `.dockerignore`** → `COPY TicketHub.Gateway/` chép cả `bin/` và `obj/` build trên Windows (có `project.assets.json` trỏ đường dẫn NuGet của máy Windows) đè lên kết quả `dotnet restore` trong image → publish `--no-restore` hỏng. Bản sao không gặp vì build bằng `--artifacts-path` (không có `obj/` trong thư mục project). Sửa: chép `.dockerignore` của Notification (`**/bin/`, `**/obj/`, `**/*.user`) → `docker build src/Gateway` OK.
- **Bạn chạy (sau khi sửa):** `api` healthy, **không cổng**; `gateway` healthy, `0.0.0.0:5280->8080`. Luồng `.http` (không đổi `@host`): tạo sự kiện 201, thêm hạng vé 201, mở bán 204, giữ vé 201, thanh toán 200, Mailpit có email đơn `01a23ab9-dfb3-…`. Log `api`: `(client ::ffff:172.19.0.9, host api:8080)` — IP + Host của gateway (đầu vào cho bước 6). `gateway` gọi thẳng `api:8080/api/organizer/events` không token → 401; `/hangfire`, `/openapi/v1.json`, `/` qua 5280 → 404 — khớp bản thử.

**Bước 6 — IP và Host thật sau gateway (thêm sau khi lên kế hoạch).** Đã tạo sẵn: log request của TicketHub ghi thêm `(client {ClientIp}, host {RequestHost})`. Compose đang chạy (sau bước 5) → gọi `GET http://localhost:5280/api/events` → `docker compose logs api --since 1m`.

Rồi tự viết:

1. `compose.yaml` — cố định subnet của network mặc định (cuối file, trước `volumes:`) và báo cho `api` biết:

```yaml
networks:
  default:
    ipam:
      config:
        - subnet: 10.66.0.0/24
```

```yaml
  api:
    environment:
      ForwardedHeaders__KnownNetwork: 10.66.0.0/24
```

2. `Program.cs` của TicketHub, ngay sau `var app = builder.Build();` (trước mọi middleware khác — log, xác thực đều phải thấy IP thật):

```csharp
var forwardedOptions = new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost,
    ForwardLimit = 1
};
var trustedNetwork = builder.Configuration["ForwardedHeaders:KnownNetwork"];
if (!string.IsNullOrEmpty(trustedNetwork))
{
    forwardedOptions.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(trustedNetwork));
}
app.UseForwardedHeaders(forwardedOptions);
```

(`using Microsoft.AspNetCore.HttpOverrides;`; .NET 10 đổi tên `KnownNetworks` → `KnownIPNetworks`.) `docker compose up -d --build` (đổi subnet → compose tạo lại network và mọi container). Gọi lại, thêm một lần gửi header giả: `Invoke-WebRequest http://localhost:5280/api/events -Headers @{ "X-Forwarded-For" = "1.2.3.4" } -UseBasicParsing`.

> **Đoán 6:** Trước khi sửa, log ghi `client` và `host` gì? Nếu **có** `UseForwardedHeaders` nhưng **chưa** khai báo subnet thì sao? Sau khi sửa: `client` là IP nào (máy bạn gọi từ Windows qua cổng của Docker)? Header giả `1.2.3.4` có lọt vào không?

<details>
<summary>Đã thử (stack lab66, subnet 10.67.0.0/24)</summary>

- Trước (và khi có middleware nhưng **chưa** khai báo subnet): `(client ::ffff:10.67.0.9, host api:8080)` — IP của **gateway** (IPv4 viết dưới dạng IPv6), Host nội bộ. Middleware **lặng lẽ bỏ qua** `X-Forwarded-*` vì gateway không nằm trong danh sách tin cậy (mặc định chỉ loopback) — không log lỗi.
- Sau khi khai báo subnet: `(client 10.67.0.1, host localhost:5290)` — Host đúng địa chỉ client gọi; IP là **cổng mạng của Docker** (`.1` của subnet): request từ Windows vào cổng được Docker chuyển tiếp (NAT) nên gateway thấy IP đó; client ngoài Internet thì là IP thật của họ.
- Header giả `X-Forwarded-For: 1.2.3.4`, `X-Forwarded-Host: evil.example` → log vẫn `client 10.67.0.1, host localhost:5290`. Gateway nhận header giả thì **ghi đè** chứ không nối thêm: xuống tới service chỉ còn `X-Forwarded-For: 10.67.0.9`, `X-Forwarded-Host` của gateway — chặn từ cửa vào. `ForwardLimit = 1` (cũng là mặc định) là lớp thứ hai: proxy nối chuỗi thì chỉ lấy giá trị cuối do proxy tin cậy thêm.
- Dev (gateway 5270 → TicketHub 5200 qua `localhost`): loopback được tin sẵn → `UseForwardedHeaders` chạy không cần khai báo subnet *(theo mặc định ASP.NET Core, không chạy thử)*.
</details>

- **Bạn đoán:** quên subnet → `client` và `host` của gateway; khai báo subnet → của client; header giả không lọt.
- **Nhận xét:** đúng cả ba. Ý 2 nói chính xác hơn: `host` = `localhost:5280` (đúng địa chỉ bạn gõ); `client` **không** phải IP Windows trên mạng LAN mà là `10.66.0.1` — cổng (gateway) của network Docker: request từ Windows vào cổng 5280 được Docker chuyển tiếp (NAT), nên gateway nhìn thấy IP đó. Với khách thật trên Internet, chỗ này là IP public của họ. Header giả bị **gateway ghi đè** trước khi tới TicketHub; `ForwardLimit = 1` là lớp chặn thứ hai.
- **Code:** lần đầu bị VS ghi đè bằng bản cũ (không có `UseForwardedHeaders`, compose không có subnet; đồng thời gateway quay lại bản bước 3 thiếu `UseRateLimiter` và path `{**rest}`) → Claude viết lại / sửa lại; build 0 lỗi.
- **Bạn chạy:** `docker compose up -d --build` → `Network tickethub_default Created` (subnet mới) nhưng `migrate` **exit 1**: `Resource temporarily unavailable` khi phân giải `db`. Nguyên nhân: các container **không bị tạo lại** (`db`, `redis`, `mailpit`, `seq` — cấu hình không đổi) được nối sang network mới **mất tên service** (`DNSNames` chỉ còn `tickethub-db-1`, không còn `db`); `rabbitmq` vẫn phân giải được nhờ `hostname: rabbitmq`. Chạy lại `up -d` vẫn lỗi. Sửa: `docker compose up -d --force-recreate` (tạo lại hết, volume giữ nguyên) → `migrate` exit 0, mọi service healthy, `db` → `10.66.0.2`.
- **Bạn chạy (sau khi tạo lại):** hai lần `GET /api/events` qua 5280 (lần hai kèm `X-Forwarded-For: 1.2.3.4`) → log `api`: cả hai `(client 10.66.0.1, host localhost:5280)` — không có `1.2.3.4` — khớp bản thử. Claude gửi 7 `POST /api/orders` qua 5280 (gateway image mới) → `400 ×5, 429 ×2`, log `api` đúng 5 dòng.

**Kết quả buổi:** client chỉ thấy **một** địa chỉ (5280 = gateway); gateway định tuyến `/api/**` tới TicketHub, chặn request không token / thiếu scope **trước** khi tới service, cho qua route công khai, giới hạn 5 lần giữ vé / 10 giây / người; TicketHub vẫn tự kiểm token.

### J. Đã tạo sẵn (buổi 67)

- Không có code mới; `TODO (bước N)`: `Program.cs` của TicketHub — client gọi Notification (2); `appsettings.json` của gateway — cluster `tickethub` (3, 4).
- Dữ liệu retry chồng lớp (bước 1) Claude đo trên bản sao — đổi `Transport` sang `Http` trên stack của bạn tốn công mà không thêm gì.

### K. Các bước (buổi 67)

**Bước 1 — Retry chồng lớp (đọc số liệu).** Mục 2.AF.

> **Đoán 1:** Notification trả 500 (SMTP tắt). Job Hangfire thử 10 lượt; thêm `AddStandardResilienceHandler()` mặc định (retry 3 lần) vào client → **một** email lỗi làm Notification bị gọi tối đa bao nhiêu lần? Trong một lượt Hangfire, giữ nguyên `client.Timeout = 10s` thì được mấy lần gọi?

<details>
<summary>Đã thử</summary>

- Tối đa **40** lần (10 × (1 + 3)).
- Một lượt Hangfire: **4** lần (07:39:08, :14, :22, :30) — `client.Timeout = 10s` **không** cắt: `AddStandardResilienceHandler` đặt `HttpClient.Timeout` thành vô hạn (`-00:00:00.0010000`, kiểm bằng console nhỏ). Lý do lỗi của job: `Response status code does not indicate success: 500`.
</details>

- **Bạn đoán:** tối đa 4 lần; một lượt Hangfire 14 lần.
- **Nhận xét:** hai con số bị đổi chỗ / cộng thay vì nhân. **4** là số lần trong **một lượt** Hangfire (1 + 3 của Polly) — đó mới là đáp án ý 2. Tổng tối đa là **nhân**: mỗi lượt Hangfire chạy lại **cả** pipeline Polly → 10 × 4 = **40**, không phải 10 + 4 = 14. Ý 2 còn một điểm: `client.Timeout = 10s` tưởng sẽ cắt còn 1–2 lần, nhưng handler đặt nó thành vô hạn → vẫn đủ 4.

**Bước 2 — Client gọi Notification (tự viết).** `Program.cs` của TicketHub, `TODO (bước 2)` trong nhánh REST: bỏ `client.Timeout = TimeSpan.FromSeconds(10);`, thêm `.AddStandardResilienceHandler(options => { … })` như mục 2.AG (retry 2, `AttemptTimeout` 5 giây, `TotalRequestTimeout` 15 giây). Build + chạy test.

> **Đoán 2:** Trong một lượt Hangfire, lần thứ ba có kịp chạy không? Nếu lỡ tay đặt `AttemptTimeout` = 20 giây thì sao?

<details>
<summary>Đã thử</summary>

- **2** lần gọi (07:40:38, :45): lần 1 lỗi sau ~5 giây, chờ ~2 giây, lần 2 lỗi sau ~5 giây → đã ~12 giây, chờ thêm thì vượt 15 giây → **tổng thời gian cắt**: `The operation didn't complete within the allowed timeout`. Retry 2 lần nhưng thực tế chỉ 1 lần thử lại.
- `AttemptTimeout` 20 giây → `OptionsValidationException … sampling duration … at least double of an attempt timeout … Sampling Duration: 30s, Attempt Timeout: 20s` → `Hosting failed to start` (container `api` restart 8 lần). Muốn 20 giây thì tăng `CircuitBreaker.SamplingDuration` ≥ 40 giây.
</details>

- **Bạn đoán:** tối đa 15 giây, nhận timeout.
- **Nhận xét:** đúng ý 1 về bản chất — tổng 15 giây cắt, lỗi là timeout của Polly (`TimeoutRejectedException`: `The operation didn't complete within the allowed timeout`), lần ba **không** kịp chạy → chỉ **2** lần gọi (5 + ~2 + 5 ≈ 12 giây, chờ thêm là quá 15). Bỏ sót ý 2: `AttemptTimeout` 20 giây vi phạm ràng buộc `SamplingDuration` (30 giây) ≥ 2 × `AttemptTimeout` → app **không khởi động** (`OptionsValidationException`, `Hosting failed to start`) — lỗi lộ ngay lúc deploy, không đợi tới lúc gọi.
- **Code:** bỏ `client.Timeout`, `.AddStandardResilienceHandler(options => { Retry.MaxRetryAttempts = 2; AttemptTimeout 5 giây; TotalRequestTimeout 15 giây })` — đúng; build 0 lỗi, test 68/68 (test dùng `Transport = Http` nên client này được dựng thật trong test).

**Bước 3 — Timeout ở gateway (tự viết).** Trước khi sửa, đo mặc định:

```powershell
docker compose pause api
Measure-Command { try { Invoke-WebRequest http://localhost:5280/api/events -UseBasicParsing -TimeoutSec 130 } catch { $_.Exception.Response.StatusCode } }
docker compose unpause api
```

Rồi `appsettings.json` của gateway, cluster `tickethub`: thêm `"HttpRequest": { "ActivityTimeout": "00:00:10" }` → `docker compose up -d --build gateway` → đo lại.

> **Đoán 3:** `api` treo (pause — container còn đó nhưng không xử lý gì): khách chờ bao lâu, nhận mã gì? Sau khi đặt `ActivityTimeout`?

<details>
<summary>Đã thử</summary>

- Mặc định: **504 sau 100 giây** (`100.002146s`); log gateway `TaskCanceledException … Unable to read data from the transport connection: Operation canceled`.
- `ActivityTimeout` 10 giây: **504 sau 10 giây**. 502 là khi kết nối bị **từ chối** (service tắt hẳn, #66 bước 2); 504 là khi kết nối được nhưng **không ai trả lời**.
</details>

- **Bạn đoán:** 408 Timeout; với gateway thì 508.
- **Nhận xét:** sai mã, thiếu thời gian chờ. **408 Request Timeout** là **server** báo **client** gửi request quá chậm (client chưa gửi xong) — ngược chiều. **508 Loop Detected** là của WebDAV (vòng lặp), không liên quan. Gateway chờ service phía sau không trả lời → **504 Gateway Timeout**; service phía sau từ chối kết nối / trả rác → **502 Bad Gateway**; gateway biết trước không có destination nào dùng được → **503 Service Unavailable** (bước 4). Thời gian: mặc định **100 giây** (khách treo suốt 100 giây), `ActivityTimeout` 10 giây → 10 giây.
- **Bạn chạy (trước khi sửa):** `docker compose pause api` → `Measure-Command` = **100,1 giây** — khớp bản thử. (`Measure-Command` nuốt output bên trong nên không in mã; mã là 504 như bản thử.)
- **Bạn chạy (sau khi sửa):** `"HttpRequest": { "ActivityTimeout": "00:00:10" }` trong cluster `tickethub` → build lại gateway → pause `api` → dừng sau **~10 giây** — khớp bản thử.

**Bước 4 — Health check (tự viết).** Cluster `tickethub` thêm `"HealthCheck": { "Active": { … } }` như mục 2.AH (**chưa** có `AvailableDestinationsPolicy`) → build gateway → `docker compose pause api` → gọi `/api/events` 6 lần, cách 2 giây → `unpause`. Rồi thêm `"AvailableDestinationsPolicy": "HealthyAndUnknown"` → làm lại.

> **Đoán 4:** Có health check, sau khi gateway đánh dấu `api` Unhealthy thì request trả gì, mất bao lâu? Thêm `HealthyAndUnknown` thì sao? Vì sao YARP mặc định lại không chặn?

<details>
<summary>Đã thử (stack lab67)</summary>

- Chỉ `Active`: log `Probing destination 'api' … failed` → `Active health state of destination 'api' … is set to 'Unhealthy'`, **nhưng** mọi request vẫn chờ 10 giây rồi 504 — chính sách mặc định `HealthyOrPanic`: không còn destination khỏe → dùng tất cả.
- `HealthyAndUnknown`: request đầu 504 (10 giây, chưa kịp phát hiện), từ ~13 giây: **503 trong ~4 ms** (body rỗng); `unpause` → 200 ngay khi lần probe kế tiếp thành công.
- YARP mặc định "thà thử còn hơn chắc chắn lỗi": health check có thể sai (chính nó bị lỗi mạng) → chặn hết thì tự gây sập. Với nhiều destination, mặc định vẫn bỏ qua instance chết, chỉ "hoảng" khi **tất cả** chết.
</details>

- **Bạn đoán:** chỉ active; `HealthyAndUnknown`: request đầu 504; YARP mặc định thà thử còn hơn chắc chắn lỗi — health check có thể sai, chặn hết sẽ tự gây sập.
- **Nhận xét:** ý 3 đúng. Ý 1, 2 mới nêu một nửa: chỉ `Active` → dù đã Unhealthy, request **vẫn** vào `api` và vẫn chờ 10 giây rồi 504 (`HealthyOrPanic`); `HealthyAndUnknown` → request đầu 504 sau 10 giây (gateway chưa kịp phát hiện), các request sau khi bị đánh dấu Unhealthy → **503 ngay** (vài ms) — đó mới là chỗ khác biệt chính.
- **Bạn chạy (`Active` + `HealthyAndUnknown`):** `504 trong 10,2 giây`, rồi 5 lần `503 trong 0,0 giây`; `unpause` → Claude gọi lại → 200 — khớp bản thử. Cấu hình cluster: `ActivityTimeout` 10 giây, `HealthCheck` (`HealthyAndUnknown`, `Active` 5 giây / 2 giây / `ConsecutiveFailures` / `/health`).

**Kết quả buổi:** client gọi Notification có pipeline chuẩn với tổng thời gian 15 giây (retry ngắn bên trong, Hangfire lo chờ lâu); gateway cắt request treo sau 10 giây và trả 503 ngay khi `api` chết; có bảng chịu lỗi cho mọi cạnh, thấy rõ chỗ còn hở là publish RabbitMQ (→ #68).

---

## 4. Bẫy thường gặp & Best Practices (Gotchas)

### A. Gọi service khác đồng bộ trong request chính (buổi 62)
Service phụ (email) chậm / chết kéo theo service chính (thanh toán). Việc không cần kết quả ngay → job nền / message.

### B. Retry mà bên nhận không idempotent (buổi 62)
Retry = cùng yêu cầu tới nhiều lần → gửi trùng email, trừ tiền hai lần. Bên nhận phải nhận ra "đã xử lý" (khóa theo `orderId`).

### C. Dùng chung database / bảng giữa các service (buổi 62)
Notification đọc thẳng `booking.orders` = hai service dính schema, đổi bảng là vỡ service kia. Dữ liệu cần thì gửi kèm yêu cầu (email, tên sự kiện, số vé).

### D. Dùng chung project DTO / Domain giữa các service (buổi 62)
Reference project của nhau = deploy dính nhau. Hợp đồng là JSON; mỗi bên một DTO.

### E. `CultureInfo` trong image alpine (buổi 62)
Image alpine bật InvariantGlobalization → `GetCultureInfo("vi-VN")` ném `CultureNotFoundException` (chỉ trong container). Tự định dạng, hoặc cài ICU + `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false` (image to thêm ~30MB).

### F. MailKit 5 đổi API gửi (buổi 62)
`client.SendAsync(message)` (v4, nhiều bài mẫu) không biên dịch với MailKit 5 → `client.SendAsync(new SendRequest(message), ct)`.

### G. Hai server Hangfire khác phiên bản dùng chung storage (buổi 62)
Container compose (code cũ) và app VS (code mới) cùng trỏ database `tickethub` → container lấy job mới, không có class `NotificationJob` → `Could not resolve type`, mất một lượt retry (gặp thật ở bước 5). Mọi server chung storage phải cùng phiên bản; tắt / build lại bản cũ khi thử bản mới.

### H. Container Production không có endpoint dev (buổi 62)
`/api/dev/...` chỉ map ở Development → gọi trong compose ra 404 → "chưa là ban tổ chức" → 403. Dữ liệu chuẩn bị phải có sẵn trong DB (hoặc chạy dev trên máy).

### I. gRPC không TLS trên cổng mặc định (buổi 63)
Kestrel `Http1AndHttp2` không TLS = chỉ HTTP/1.1 → gRPC treo / `HTTP_1_1_REQUIRED`. Tách endpoint `Protocols: Http2` riêng.

### J. Đổi / dùng lại field number (buổi 63)
Client cũ đọc sai **im lặng**. Số đã dùng thì giữ nguyên; bỏ trường thì `reserved`.

### K. Tin vào giá trị mặc định (buổi 63)
Proto3 không gửi `false` / `0` / `""` → không phân biệt "không có" và "mặc định"; JSON hiển thị `{}`. Cần phân biệt → `optional` / wrapper type.

### L. Tên service trùng namespace (buổi 63)
Service `Notifications` sinh lớp `Notifications.NotificationsClient`; trong namespace `TicketHub.Api.Notifications`, `Notifications.` bị hiểu là namespace → `CS0234`. Đặt bí danh: `using NotificationsGrpc = TicketHub.Notification.Grpc.Notifications;`.

### M. Không đặt deadline (buổi 63)
Server treo → client chờ mãi, giữ worker Hangfire. Luôn truyền `deadline:`.

### N. Ném exception thường ở server (buổi 63)
Client chỉ nhận `Unknown` / `"Exception was thrown by handler."` — lỗi do bên gọi thì ném `RpcException` với status phù hợp (`InvalidArgument`, `NotFound`…).

### O. Lệch namespace / tên lớp của message (buổi 64)
Build vẫn qua, không log lỗi — message vào `_skipped` (còn binding cũ) hoặc **bị bỏ** (broker mới). Hai bản hợp đồng phải cùng `namespace` + tên lớp, hoặc cùng `[MessageUrn]`.

### P. Publish khi chưa có ai subscribe (buổi 64)
Exchange không có binding → message bị bỏ. Consumer phải khởi động (tạo queue + binding) **trước** lần publish đầu tiên trên broker mới.

### Q. RabbitMQ tắt → request treo, event mất (buổi 64)
`Publish` chờ kết nối không giới hạn → request treo; dữ liệu đã lưu trước đó, event mất → Outbox (#68).

### R. Không đặt `hostname` cho container RabbitMQ (buổi 64)
Dữ liệu lưu theo tên node `rabbit@<hostname>`; container tạo lại có hostname mới → queue, message "biến mất" dù volume còn.

### S. Consumer ném exception (buổi 64)
Mặc định không retry → thẳng vào `_error`. Cấu hình retry / redelivery (#65); consumer luôn idempotent.

### T. Health check `Degraded` vẫn là 200 (buổi 64)
MassTransit thêm health check `masstransit-bus`; mất kết nối = `Degraded` → `/health` vẫn 200, healthcheck của compose vẫn `healthy`.

### U. Scale consumer khi cổng máy cố định (buổi 64)
`--scale notification=2` lỗi `port is already allocated`. Bỏ `ports` (consumer không cần cổng ra máy) hoặc chạy instance thứ hai bằng cổng khác.

### V. `docker exec … rabbitmqctl` ngay khi container vừa tạo (buổi 64)
Lệnh chạy bằng **root**, tạo `/var/lib/rabbitmq/.erlang.cookie` trước server → server (user `rabbitmq`) không đọc được → `Error when reading /var/lib/rabbitmq/.erlang.cookie: eacces`, container thoát. Đợi log `Server startup complete` rồi mới gọi (healthcheck của compose chạy sau `interval` nên không gặp).

### W. Hai bên cùng tạo exchange — bên nào cũng được (buổi 64)
Không cần "ai tạo trước": publish tạo exchange của message, consumer tạo cả exchange lẫn queue + binding. Nhưng chỉ **consumer** tạo được **queue** — xem bẫy 4.P.

### X. Mặc định không retry (buổi 65)
Không `UseMessageRetry` → lỗi chập chờn một lần là vào `_error`, phải xử lý tay.

### Y. Retry mọi thứ (buổi 65)
Lỗi do chính message (địa chỉ sai, dữ liệu sai) retry bao nhiêu cũng hỏng, chỉ làm chậm và giữ slot xử lý. `Ignore<T>(điều kiện)` cho lỗi vĩnh viễn.

### Z. Đoán sai exception (buổi 65)
Địa chỉ `khong-phai-email` không làm MimeKit ném `ParseException` — SMTP mới từ chối (`SmtpCommandException`, `RecipientNotAccepted`). Phát thử message lỗi thật, đọc `MT-Fault-ExceptionType` rồi mới viết `Ignore`.

### AA. Thời gian retry ≠ tổng khoảng chờ (buổi 65)
1 + 5 + 15 = 21 giây nhưng thực tế 42 giây: thời gian **mỗi lần thử thất bại** (timeout kết nối) cộng thêm.

### AB. "Kiểm tra rồi ghi" không idempotent khi chạy song song (buổi 65)
Hai bản cùng qua bước kiểm tra. Để **DB chặn** (khóa chính / unique) và ghi **trước** việc có tác dụng phụ, trong transaction.

### AC. Test race vài lần thấy đúng (buổi 65)
Race phụ thuộc thời điểm (đã thử: 5 email lần đầu, 1 email hai lần sau). Phải hiểu vì sao đúng, không chỉ nhìn kết quả.

### AD. Bắt `DbUpdateException` cho trùng khóa (buổi 65)
Chạy đúng nhưng EF ghi log `fail` cho mỗi lần — dùng `ON CONFLICT DO NOTHING`.

### AE. Chuyển `_error` về khi chưa sửa nguyên nhân (buổi 65)
Message quay lại `_error` (có khi chuyển hai lần). Sửa trước, chuyển sau; message hỏng vĩnh viễn thì xử lý riêng.

### AF. Plugin bật bằng `rabbitmq-plugins enable` trong container (buổi 65)
Ghi vào `/etc/rabbitmq/enabled_plugins` **trong container** — tạo lại container là mất. Gắn file từ repo vào (`volumes`).

### AG. Route thiếu `AuthorizationPolicy` = mở (buổi 66)
YARP không có fallback policy → route không ghi policy là cho qua hết. Ghi rõ policy cho **mọi** route (kể cả `anonymous`).

### AH. Quên route công khai (buổi 66)
Route `/api/{**rest}` đòi token nuốt luôn `GET /api/events` → khách vãng lai 401 dù service cho `AllowAnonymous`. Gateway và service phải thống nhất đường nào công khai.

### AI. Gõ sai tên policy (buổi 66)
Gateway không khởi động (`Authorization policy '…' not found for route '…'`). Tên trong cấu hình phải trùng tên `AddPolicy`.

### AJ. Chỉ kiểm ở gateway (buổi 66)
Ai vào được network gọi thẳng service không cần token; service mất thông tin người gọi. Service vẫn kiểm JWT.

### AK. Tin `/health` của gateway (buổi 66)
Gateway khỏe ≠ service phía sau khỏe. Theo dõi health từng service (YARP có active health check cho destination).

### AL. IP client ở service phía sau (buổi 66)
Service thấy IP gateway; rate limit / log theo IP ở service sai. Dùng `UseForwardedHeaders` + proxy tin cậy, hoặc làm việc đó ở gateway.

### AM. `UseRateLimiter` trước `UseAuthentication` (buổi 66)
Chưa biết `sub` → mọi người dùng chung ngăn theo IP (sau gateway là cùng một IP). Đặt sau `UseAuthorization`.

### AN. Project mới thiếu `.dockerignore` (buổi 66)
Build context riêng (`src/Gateway`) không dùng `.dockerignore` ở gốc repo → `COPY` chép `bin/`, `obj/` của máy dev vào image, đè kết quả restore → `dotnet publish --no-restore` lỗi. Mỗi build context cần `.dockerignore` riêng.

### AO. Đổi subnet / network khi stack đang chạy (buổi 66)
Compose tạo lại network, container không đổi cấu hình được nối lại nhưng **mất tên service** → service khác không phân giải được (`Resource temporarily unavailable`). Đổi network thì `docker compose down` rồi `up -d`, hoặc `up -d --force-recreate`.

### AP. Nghiệp vụ trong gateway (buổi 66)
Gateway kiểm "có phải ban tổ chức của sự kiện này", tính giá… → gateway thành monolith mới, đổi nghiệp vụ phải sửa gateway. Chỉ giữ việc chung.

### AQ. Retry ở mọi lớp (buổi 67)
Số lần gọi nhân lên (10 × 4 = 40; nhiều tầng service → retry storm). Lớp bền ở ngoài lo chờ lâu, lớp trong ít lần, tổng thời gian ngắn.

### AR. Tin `HttpClient.Timeout` khi đã có resilience handler (buổi 67)
`AddStandardResilienceHandler` đặt nó thành vô hạn. Giới hạn bằng `TotalRequestTimeout`.

### AS. Đổi một tham số, quên ràng buộc (buổi 67)
`SamplingDuration` ≥ 2 × `AttemptTimeout` — sai thì app không khởi động.

### AT. Retry request không idempotent (buổi 67)
Gọi lại = làm lại. Retry chỉ khi bên nhận chống trùng (`orderId`, `Idempotency-Key`). Gateway không retry `POST`.

### AU. Không timeout ở gateway (buổi 67)
Mặc định 100 giây — khách chờ, kết nối của gateway bị giữ, request dồn lên.

### AV. Bật health check rồi tưởng đã ngắt sớm (buổi 67)
`HealthyOrPanic` mặc định: một destination chết vẫn nhận request. Cần `HealthyAndUnknown` (hoặc nhiều destination).

### AW. Circuit breaker mặc định không bao giờ ngắt ở lưu lượng thấp (buổi 67)
`MinimumThroughput` 100 / 30 giây. Hệ nhỏ thì hạ xuống, hoặc biết là nó không bảo vệ gì.

---

## 5. Câu hỏi tự vấn kiểm tra (Self-Check Q&A)

**Câu hỏi 1:** Vì sao TicketHub không gọi Notification ngay trong request thanh toán? Job Hangfire giải quyết được gì, và còn trường hợp nào email vẫn bị mất?

- **Trả lời**:
  - Gọi thẳng trong request = **temporal coupling**: Notification chậm → khách chờ theo; Notification tắt → hoặc báo thanh toán lỗi dù tiền đã trừ, hoặc nuốt lỗi → mất email.
  - Job Hangfire: request chỉ **xếp job** (lưu trong PostgreSQL) rồi trả 200 ngay; server Hangfire gọi Notification ở nền, lỗi thì **retry có backoff** (10 lượt, ~40 giây → vài phút → …); job sống qua restart app; xem / chạy lại ở dashboard. Thanh toán không bao giờ hỏng vì email (đã thử: tắt Notification vẫn `200 Confirmed`, bật lại thì email tới).
  - Vẫn mất email khi: (1) **process sập giữa** `SaveChangesAsync` (đơn Confirmed) và `Enqueue` — hai lần ghi khác nhau, không cùng transaction → không có job → Outbox #68; (2) hết 10 lượt retry → job `Failed` hẳn — chưa mất hẳn (dashboard requeue được) nhưng không ai tự gửi nữa, cần cảnh báo; (3) Notification nhận và trả 200 nhưng Mailpit / SMTP "nuốt" email (ngoài tầm kiểm soát).
  - *Nhận xét:* đúng ý gọi thẳng (chờ response, đã trừ tiền nhưng không gửi mail) và một trường hợp mất email (hết lượt retry). Thiếu vế "Hangfire giải quyết gì" (lưu job, retry, thanh toán trả ngay) và trường hợp mất email quan trọng nhất: **sập giữa lưu đơn và xếp job** — động lực của Outbox (#68).

**Câu hỏi 2:** Endpoint của Notification idempotent thế nào, vì sao bắt buộc phải idempotent khi bên gọi có retry? Còn trường hợp nào khách nhận 2 email?

- **Trả lời**:
  - Bảng `email_log` khóa chính `order_id`. Endpoint: có dòng của `orderId` → trả `alreadySent = true`, **không gửi**; chưa có → gửi email → lưu dòng → `alreadySent = false` (đã thử: gọi 2 lần → 1 email).
  - Bắt buộc vì retry = **cùng yêu cầu tới nhiều lần**: Notification gửi xong nhưng response bị mất (timeout, mạng) → Hangfire tưởng lỗi, gọi lại; Hangfire chạy lại job sau khi server tắt giữa chừng. Không idempotent → mỗi lần là một email.
  - Vẫn 2 email: (1) sập **giữa** "gửi" và "lưu log" → lần sau không thấy log → gửi lại (chấp nhận — at-least-once, trùng còn hơn mất); (2) hai request cùng `orderId` tới **cùng lúc** → cả hai cùng thấy "chưa có" → cùng gửi; lần lưu sau dính trùng khóa chính → 500 → retry → lần đó trả `alreadySent` (email đã đi 2 lần) → #65.
  - *Nhận xét:* đúng ý chính (kiểm theo `orderId`) nhưng quá ngắn: chưa nói kiểm ở đâu (`email_log`), trả gì, **vì sao** retry bắt buộc idempotent, và chưa trả lời vế "khi nào vẫn 2 email".

**Câu hỏi 3:** "Service riêng" khác "module" ở những điểm nào? Vì sao Notification không đọc thẳng bảng `booking.orders`, và vì sao hai bên không dùng chung một project DTO?

- **Trả lời**:
  - Module: project trong **cùng solution, cùng process** `TicketHub.Api`, gọi nhau bằng hàm / event trong process, chung một database (schema riêng), một image. Service: project **không reference** gì của TicketHub, **process / container riêng**, gọi nhau qua **HTTP + JSON**, **database riêng**, **image và build context riêng** → build, deploy, scale, hỏng độc lập (Notification tắt, TicketHub vẫn bán vé).
  - Không đọc `booking.orders`: về kỹ thuật nó ở database khác; về thiết kế — đọc bảng của service khác = **dính schema**: TicketHub đổi cột là Notification vỡ, hai service không còn deploy riêng được. Dữ liệu cần thì **gửi kèm yêu cầu** (email khách, tên sự kiện, số vé, tổng tiền).
  - Không chung project DTO: chung project = đổi DTO phải build / deploy lại **cả hai** cùng lúc (coupling lúc deploy) và kéo theo phụ thuộc code. Hợp đồng là **hình dạng JSON**; mỗi bên một DTO (`OrderConfirmedEmail` ↔ `OrderConfirmedRequest`). Cái giá: tự giữ JSON khớp (test / contract test).
  - *Nhận xét:* nêu được ba sự kiện (project riêng, DB riêng, DTO riêng) nhưng đều là **"cái gì"**, thiếu **"vì sao"**: module cũng là project riêng — khác ở chỗ process / deploy / database riêng; "không đọc được vì DB riêng" là hệ quả, lý do là tránh dính schema; DTO riêng để không dính nhau lúc deploy.

**Câu hỏi 4:** gRPC khác REST ở những điểm nào (hợp đồng, dữ liệu, giao thức, lỗi)? Với TicketHub, lời gọi nào nên dùng gRPC, lời gọi nào giữ REST, vì sao?

- **Bạn trả lời:** REST — hợp đồng quy ước URL + JSON, mô tả thêm bằng OpenAPI; dữ liệu JSON dạng chữ; HTTP/1.1 hoặc 2, gọi POST endpoint; lỗi bằng HTTP status; request/response, trình duyệt gọi thẳng. gRPC — bắt buộc file `.proto`; dữ liệu Protobuf; bắt buộc HTTP/2; gọi như gọi hàm; lỗi bằng gRPC status; unary + streaming; trình duyệt không gọi thẳng được.
- **Nhận xét:** phần so sánh đúng và đủ bốn trục. Thiếu nửa sau (áp vào TicketHub). Bổ sung: hợp đồng gRPC **sinh code** hai đầu → sai kiểu bị bắt lúc build, REST chỉ lộ lúc chạy.
- **Đáp án đầy đủ:**
  - **gRPC:** service ↔ service trong mạng nội bộ — TicketHub → Notification; sau này các lời gọi nội bộ tần suất cao (kiểm tra tồn vé, giá). Lý do: hợp đồng chặt, payload nhỏ, có deadline, status code rõ để quyết định retry.
  - **REST:** API cho bên ngoài — trình duyệt, app, đối tác (`/api/events`, `/api/orders`), webhook của cổng thanh toán, Swagger. Lý do: trình duyệt không gọi gRPC thuần (cần gRPC-Web), ai cũng gọi được bằng curl / `.http`, dễ cache và debug.
  - Gọi đồng bộ (REST hay gRPC) vẫn bị **temporal coupling** — TicketHub vẫn gọi qua job Hangfire, gRPC chỉ đổi đường truyền, không đổi cách chịu lỗi.

**Câu hỏi 5:** Field number trong `.proto` dùng làm gì? Vì sao đổi tên trường thì an toàn còn đổi số thì không? Vì sao lần gọi đầu grpcurl in ra `{}`?

- **Bạn trả lời:** field number mới là thứ được gửi lên đường truyền, không phải tên trường; đổi tên trường không sao; đổi / dùng lại số thì client đọc sai dữ liệu.
- **Nhận xét:** đúng hai ý đầu, thiếu ý `{}`. Bổ sung: đổi số thì bên nhận **bỏ qua** trường lạ (nhận giá trị rỗng, không lỗi); dùng lại số cho trường khác kiểu / nghĩa thì đọc nhầm dữ liệu → bỏ trường phải ghi `reserved`.
- **Đáp án đầy đủ:**
  - Field number là **khóa nhận diện trường trên đường truyền**: mỗi trường được ghi thành (số trường + kiểu) → giá trị. Tên chỉ tồn tại trong `.proto` và code sinh ra.
  - Đổi tên: byte gửi đi không đổi → client cũ vẫn đọc đúng. Đổi số: client cũ gửi số 2, server mới chờ số 6 → số 2 bị bỏ qua, trường rỗng, **sai im lặng**. Quy tắc: số đã phát hành không đổi, không tái dùng; xóa trường → `reserved 2; reserved "customer_email";`.
  - `{}`: proto3 **không ghi giá trị mặc định** (`false`, `0`, `""`, list rỗng). `SendResult { already_sent = false }` dài 0 byte → bên nhận dựng lại message toàn mặc định → grpcurl in `{}`. Cần phân biệt "false" với "không gửi" thì dùng `optional` hoặc `google.protobuf.BoolValue`.

**Câu hỏi 6:** Vì sao Notification phải mở một cổng riêng chỉ HTTP/2 cho gRPC? Nếu có TLS thì có cần không?

- **Bạn trả lời:** vì gRPC bắt buộc HTTP/2; có TLS thì client và server tự thương lượng giao thức qua ALPN → một cổng phục vụ cả HTTP/1.1 lẫn HTTP/2.
- **Nhận xét:** đúng ý chính. Thiếu mắt xích "không TLS thì sao": cổng `Http1AndHttp2` không TLS không có ALPN → Kestrel chỉ nói HTTP/1.1 → gRPC (h2c) treo tới `deadline exceeded`.
- **Đáp án đầy đủ:**
  - gRPC chạy trên HTTP/2. Endpoint `Http1AndHttp2` chọn giao thức bằng **ALPN**, mà ALPN nằm trong bắt tay TLS.
  - Trong compose / dev không có TLS → phải có cổng **chỉ `Http2`** (h2c, "prior knowledge"): client mở thẳng HTTP/2, không cần thương lượng. Cổng còn lại **chỉ `Http1`** cho REST, healthcheck (`wget`), trình duyệt — vì cổng `Http2` thuần không nhận HTTP/1.1 (`/health` vào 5301 → 400).
  - Có TLS (production, `https://`) → **không cần** tách: một cổng `Http1AndHttp2`, ALPN chọn `h2` cho gRPC, `http/1.1` cho bên còn lại. Thường TLS kết thúc ở gateway / ingress, còn đoạn nội bộ vẫn h2c → vẫn tách cổng.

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

**Câu hỏi 13:** API Gateway giải quyết vấn đề gì trong hệ nhiều service? Kể ba việc nên đặt ở gateway và hai việc **không** nên. Gateway khác reverse proxy thế nào?

- **Bạn trả lời:** nên đặt: định tuyến API; kiểm JWT, chặn request không token trước khi tới service; rate limit, CORS, giới hạn kích thước request; ẩn cấu trúc bên trong. Không nên đặt: Hangfire và OpenAPI. Reverse proxy (Nginx, YARP) = chuyển request tới phía sau; API gateway = reverse proxy + các việc chung ở trên.
- **Nhận xét:** "nên đặt" và phân biệt reverse proxy đúng, đủ. Thiếu vế đầu (giải quyết vấn đề gì). Vế "không nên đặt" hiểu lệch: Hangfire / OpenAPI là **đường không mở ra ngoài** (gateway không có route → 404) — đó là việc gateway **có** làm (chọn đường nào mở). Câu hỏi hỏi **trách nhiệm** không nên dồn vào gateway.
- **Đáp án đầy đủ:**
  - **Vấn đề:** nhiều service thì client phải biết nhiều địa chỉ, mỗi service tự làm lại xác thực / rate limit / CORS, đổi cấu trúc bên trong là client phải đổi theo. Gateway = **một cửa vào**: một địa chỉ, việc chung làm một chỗ, bên trong tách / gộp service tự do (bước 5: `.http` không đổi).
  - **Nên:** định tuyến, kiểm JWT + scope theo route, rate limit, CORS, giới hạn kích thước request, chọn đường nào mở ra ngoài, gắn header truy vết.
  - **Không nên:** nghiệp vụ (tính giá, kiểm tồn kho), phân quyền chi tiết theo dữ liệu ("có phải ban tổ chức của **sự kiện này**" — cần dữ liệu của service), gọi nhiều service rồi ghép kết quả theo nghiệp vụ (để cho BFF / service riêng), giữ trạng thái. Dồn vào gateway → gateway thành monolith mới, đổi nghiệp vụ phải sửa gateway.

**Câu hỏi 14:** Gateway đã kiểm JWT rồi sao TicketHub vẫn phải kiểm? Route không ghi `AuthorizationPolicy` thì chuyện gì xảy ra? Scope riêng cho từng service giúp gì?

- **Bạn trả lời:** phòng thủ hai lớp; quên ở gateway thì vẫn còn service kiểm lại.
- **Nhận xét:** đúng tinh thần nhưng ngắn; thiếu ý 2 nói rõ (route không policy thì sao) và cả ý 3 (scope riêng).
- **Đáp án đầy đủ:**
  - **Vẫn kiểm vì:** (1) ai vào được network nội bộ (container khác bị chiếm, lỡ mở cổng) gọi thẳng service — bước 5: gọi thẳng `api:8080` không token → 401 nhờ TicketHub tự kiểm; (2) service cần **danh tính** trong token (`sub`) để kiểm ban tổ chức, gắn đơn cho khách — gateway không làm thay được; (3) cấu hình gateway có thể sai.
  - **Route không có `AuthorizationPolicy`:** YARP **cho qua** (không có fallback policy) → gateway không chặn gì, chỉ còn service chặn (bước 1: 401 do TicketHub trả). Nên ghi policy cho **mọi** route, kể cả `anonymous`.
  - **Scope riêng từng service** (`tickethub.api`, `payments.api`…): nguyên tắc **quyền tối thiểu** — client chỉ xin scope cần dùng; token lộ ra chỉ gọi được phần nhỏ; mỗi service kiểm `aud` / scope của mình, token của service này không dùng sang service khác được; gateway đòi scope khác nhau theo route.

**Câu hỏi 15:** Sau gateway, TicketHub thấy IP và `Host` của request là gì? Ảnh hưởng gì tới log / rate limit, sửa thế nào? Vì sao rate limit giữ vé đặt ở gateway và chia ngăn theo `sub`?

- **Bạn trả lời:** thấy IP và Host của gateway → sửa bằng forward header.
- **Nhận xét:** đúng cốt lõi, thiếu hệ quả, thiếu điều kiện "proxy tin cậy", thiếu vế rate limit.
- **Đáp án đầy đủ:**
  - **Thấy:** IP của gateway (`::ffff:172.19.0.9`), `Host: api:8080` (bước 6 trước khi sửa).
  - **Ảnh hưởng:** log không biết khách thật là ai; rate limit / chặn theo IP ở service gộp **mọi** khách thành một IP; URL tuyệt đối dựng từ `Request.Host` / `Scheme` (link trong email, header `Location`) ra địa chỉ nội bộ.
  - **Sửa:** `app.UseForwardedHeaders` đọc `X-Forwarded-For` / `-Proto` / `-Host`, **chỉ** tin từ proxy đã khai báo (`KnownIPNetworks` = subnet cố định của compose); không khai báo → middleware bỏ qua (mặc định chỉ tin loopback). `ForwardLimit = 1` + gateway ghi đè header client gửi → header giả không lọt (bước 6).
  - **Rate limit ở gateway:** chặn **trước** khi tốn tài nguyên service (DB, khóa tồn kho); một chỗ cho mọi service. **Theo `sub`:** IP sau gateway / NAT trùng nhau (nhiều khách chung một IP công ty, hoặc tất cả là IP gateway) → theo IP là phạt oan; `sub` phân biệt đúng từng người, kẻ phá không né bằng cách đổi IP. Chưa đăng nhập mới dùng IP.

**Câu hỏi 16:** Retry chồng nhiều lớp gây ra gì? Trong TicketHub, khi gọi Notification bằng HTTP thì retry nên đặt ở đâu, vì sao vẫn giữ một ít retry trong `HttpClient`?

- **Bạn trả lời:** retry nhiều lớp làm thời gian chờ khi lỗi lâu hơn; nên đặt ở lớp ngoài cùng và lớp trong cùng (`HttpClient`).
- **Nhận xét:** đúng hướng về chỗ đặt, nhưng hệ quả chính chưa nêu và thiếu "vì sao giữ retry trong".
- **Đáp án đầy đủ:**
  - **Hệ quả chính là số lần gọi nhân lên**, không chỉ chờ lâu: 10 lượt Hangfire × 4 lần Polly = **40** lời gọi cho một email lỗi; nhiều tầng service (3 × 3 × 3 = 27) → **retry storm**: đúng lúc service đang yếu thì bị dội gấp nhiều lần → chết hẳn, khó hồi lại.
  - **Đặt ở đâu:** lớp **ngoài, bền** (Hangfire 10 lượt, giãn dần tới hàng phút) lo lỗi **kéo dài**, sống qua khởi động lại; lớp **trong** (Polly trong `HttpClient`) chỉ vài lần, tổng thời gian ngắn (15 giây).
  - **Vì sao giữ chút retry bên trong:** lỗi **thoáng qua** (mạng chập vài trăm ms, 503 lúc Notification khởi động lại) được xử lý **ngay trong vài giây**; không có thì phải đợi lượt Hangfire sau (~40 giây+), email trễ vô ích. Giữ nhỏ để tổng số lần nhân lên vẫn chấp nhận được.

**Câu hỏi 17:** `AddStandardResilienceHandler` gồm những gì, theo thứ tự nào? Vì sao đặt `HttpClient.Timeout` không còn tác dụng? Khi nào retry là nguy hiểm?

- **Bạn trả lời:** rate limiter, retry, circuit breaker; `HttpClient.Timeout` bị đặt vô hạn.
- **Nhận xét:** đúng ý 2. Ý 1 thiếu hai lớp timeout và thứ tự. Bỏ sót ý 3.
- **Đáp án đầy đủ:**
  - **Năm lớp, ngoài → trong:** rate limiter → **tổng thời gian** (`TotalRequestTimeout`, 30 giây) → **retry** (3 lần, exponential + jitter, chỉ lỗi tạm thời) → **circuit breaker** → **thời gian mỗi lần** (`AttemptTimeout`, 10 giây). Tổng thời gian bọc cả retry → giới hạn cả chuỗi (bước 2: lần thứ ba bị cắt); timeout mỗi lần ở trong cùng → mỗi lần thử bị cắt riêng rồi retry tiếp.
  - **`HttpClient.Timeout`:** handler đặt thành vô hạn (đã đo: `-00:00:00.0010000`) để không cắt ngang pipeline; giới hạn bằng `TotalRequestTimeout`.
  - **Retry nguy hiểm khi** request **không idempotent** — gọi lại là làm lại: trừ tiền hai lần, giữ vé hai lần. Lần đầu có thể đã **thành công ở bên kia** nhưng phản hồi bị mất / timeout. Chỉ retry khi bên nhận chống trùng (`Idempotency-Key` ở cổng thanh toán #41, `orderId` ở Notification #65). Thêm: retry khi bên kia đang quá tải (không có backoff / jitter, không circuit breaker) làm nó sập hẳn.

**Câu hỏi 18:** Gateway nên làm gì khi service phía sau treo / chết? 502, 503, 504 khác nhau thế nào? Vì sao YARP mặc định vẫn gửi request vào destination Unhealthy, và vì sao gateway không nên tự retry `POST`?

- **Bạn trả lời:** gateway không retry mặc định.
- **Nhận xét:** đúng một chi tiết, chưa trả lời bốn ý của câu.
- **Đáp án đầy đủ:**
  - **Gateway nên:** đặt **timeout** cho cluster (`ActivityTimeout` 10 giây thay vì mặc định 100 — bước 3) để không giữ kết nối / bắt khách chờ; bật **health check** + `HealthyAndUnknown` để trả lỗi **ngay** khi service chết (bước 4); có nhiều instance thì chỉ chia tải cho instance khỏe.
  - **502 Bad Gateway:** service phía sau **từ chối kết nối** / trả phản hồi hỏng (TicketHub tắt hẳn — #66). **504 Gateway Timeout:** kết nối được nhưng **không trả lời kịp** (`api` bị pause — bước 3). **503 Service Unavailable:** gateway **biết trước** không còn destination dùng được → từ chối ngay, không gửi (bước 4).
  - **Vì sao YARP vẫn gửi vào destination Unhealthy:** chính sách mặc định `HealthyOrPanic` — health check có thể sai (lỗi mạng giữa gateway và service) → nếu tin tuyệt đối và chặn hết thì gateway tự làm sập cả hệ; khi **tất cả** destination Unhealthy thì "hoảng" và thử hết. Muốn chặn hẳn → `HealthyAndUnknown`.
  - **Vì sao không retry `POST`:** request có thể **đã tới và đã xử lý** ở service rồi mới timeout (giữ vé xong nhưng phản hồi chậm) → gửi lại = giữ vé hai lần. Gateway không biết endpoint nào idempotent; để client (có `Idempotency-Key`) hoặc service quyết định. Retry ở gateway chỉ hợp với `GET` / request idempotent.

---

## 6. Các buổi trong mục

- [x] **Buổi 62:** ⭐ Tách 1 service nhỏ (Notification) khỏi TicketHub, 2 service gọi nhau qua HTTP *(mục 2.A–G, 3.A, 4.A–H)*
- [x] **Buổi 63:** ⭐ gRPC: định nghĩa .proto, gọi đồng bộ giữa 2 service, so sánh với REST *(mục 2.H–M, 3.B, 4.I–N)*
- [x] **Buổi 64:** ⭐ Giao tiếp bất đồng bộ qua RabbitMQ bằng MassTransit v8: publish event, consume event *(mục 2.N–T, 3.C–D, 4.O–W)*
- [x] **Buổi 65:** ⭐ Messaging tin cậy: retry, dead-letter queue, idempotent consumer, at-least-once delivery *(mục 2.U–X, 3.E–G, 4.X–AF)*
- [x] **Buổi 66:** ⭐ API Gateway bằng YARP + xác thực tập trung bằng Identity Server *(mục 2.Y–AD, 3.H–I, 4.AG–AP)*
- [x] **Buổi 67:** ⭐ Resilience giữa các service: retry, circuit breaker, timeout *(mục 2.AE–AI, 3.J–K, 4.AQ–AW)*
