# Nháp buổi 63: gRPC giữa TicketHub và Notification — so với REST

> Kế hoạch TECH: buổi #63 (⭐ 🟡 Nên học, 90′) · Kết quả cần có: **1 lời gọi gRPC chạy được giữa 2 service + note khi nào chọn gRPC**.
>
> Làm trên **TicketHub**: Notification mở thêm cổng **gRPC** bên cạnh REST (#62); TicketHub có thêm client gRPC, chọn bằng `Notification:Transport` (`Http` / `Grpc`). Cùng một lời gọi, hai cách → so sánh trực tiếp. Package: `Grpc.AspNetCore` 2.85.0 (server), `Grpc.Net.ClientFactory` 2.85.0 + `Google.Protobuf` 3.36.2 + `Grpc.Tools` 2.85.0 (client). Mọi kết quả "đã thử" chạy trên bản sao TicketHub + stack compose riêng (`lab63`), ngày 02/12/2026.

---

## 1. Mục tiêu (→ README mục 1)

- Viết hợp đồng **`.proto`** (service, message, field number), sinh code server / client bằng `Grpc.Tools`.
- Chạy gRPC trên Kestrel **không TLS**: vì sao cần cổng **chỉ HTTP/2** riêng.
- Gọi gRPC từ TicketHub bằng `AddGrpcClient`, xử lý lỗi bằng **status code gRPC**, **deadline**.
- So sánh REST và gRPC (kích thước, hợp đồng, công cụ, trình duyệt) → **khi nào chọn gRPC**.

---

## 2. Bản chất (→ README mục 2.H–M)

### A. gRPC là gì

| | REST (#62) | gRPC |
|---|---|---|
| Hợp đồng | Quy ước (URL + JSON), mô tả thêm bằng OpenAPI | **Bắt buộc**: file `.proto` — sinh code client / server |
| Dữ liệu | JSON (chữ) | **Protobuf** (nhị phân, theo số thứ tự trường) |
| Giao thức | HTTP/1.1 hoặc 2 | **HTTP/2** bắt buộc |
| Gọi | `POST /api/notifications/order-confirmed` | Gọi **hàm**: `client.SendOrderConfirmedAsync(message)` |
| Lỗi | HTTP status (400, 500…) | **gRPC status** (`InvalidArgument`, `Unavailable`, `DeadlineExceeded`…) |
| Kiểu gọi | Request / response | Unary + **streaming** (server, client, hai chiều) |
| Trình duyệt | Gọi thẳng | Không gọi thẳng được (cần gRPC-Web / gateway) |

### B. File `.proto`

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

### C. Ai giữ file `.proto`

Notification **sở hữu** hợp đồng (`Protos/notification.proto`); TicketHub sinh client từ **chính file đó** (`<Protobuf Include="..\Services\Notification\...\notification.proto" GrpcServices="Client" Link="..." />`).

| Cách | Ưu | Nhược |
|---|---|---|
| Trỏ chung một file (đang dùng — monorepo) | Một nguồn duy nhất, đổi là hai bên cùng thấy | Dính nhau ở mức **file hợp đồng** (vẫn không dính code, không reference project) |
| Chép file sang bên client | Hai repo độc lập | Dễ lệch phiên bản |
| Gói NuGet / repo riêng chứa `.proto` | Có phiên bản rõ ràng | Thêm khâu phát hành |

So với #62 (mỗi bên một DTO, giữ JSON khớp bằng tay): `.proto` là hợp đồng **có máy kiểm** — sai kiểu là lỗi biên dịch.

### D. gRPC không TLS cần cổng chỉ HTTP/2

- gRPC bắt buộc HTTP/2. Có TLS: client và server **thương lượng** giao thức (ALPN) → một cổng phục vụ cả HTTP/1.1 lẫn HTTP/2.
- **Không TLS** (mạng nội bộ của compose): không thương lượng được → Kestrel cổng mặc định (`Http1AndHttp2`) chỉ chạy HTTP/1.1 → gRPC hỏng.
- Giải pháp: hai endpoint Kestrel — `Http` (`Protocols: Http1`, REST + health) và `Grpc` (`Protocols: Http2`).

| Gọi | Kết quả (đã thử) |
|---|---|
| gRPC vào cổng mặc định / cổng `Http1` | `grpcurl`: `Failed to dial target host …: context deadline exceeded`; client .NET: `StatusCode.Internal` … `HTTP/2 error code 'HTTP_1_1_REQUIRED'` |
| HTTP/1.1 (`Invoke-WebRequest /health`) vào cổng `Http2` | `400 Bad Request` |
| gRPC vào cổng `Http2` | OK |

Cấu hình `Kestrel:Endpoints` **thắng** `ASPNETCORE_HTTP_PORTS` / `launchSettings` (log: `Overriding address(es) 'http://*:8080'. Binding to endpoints defined via IConfiguration…`).

### E. Lỗi và deadline

| Tình huống | gRPC status (đã thử) |
|---|---|
| Server tự ném `RpcException(StatusCode.InvalidArgument, …)` | `InvalidArgument` + message của mình |
| Server ném exception thường (SMTP chết) | `Unknown`, `"Exception was thrown by handler."` — **không** lộ chi tiết lỗi ra ngoài |
| Service tắt | `Unavailable`, `Error connecting to subchannel.` |
| Quá deadline | `DeadlineExceeded` — server nhận `context.CancellationToken` bị hủy |

- Client: lỗi = `RpcException` → Hangfire bắt như mọi exception → retry (lý do job: `Retry attempt 1 of 10: Status(StatusCode="Unavailable", …)`).
- **Deadline** = thời điểm tuyệt đối (`DateTime.UtcNow.AddSeconds(10)`) gửi kèm lời gọi; server biết client còn chờ bao lâu. Không đặt = chờ mãi.

### F. Khi nào chọn gRPC

| Chọn gRPC | Giữ REST |
|---|---|
| Gọi **nội bộ** service ↔ service, nhiều lời gọi, cần nhanh / gọn | API **công khai**, trình duyệt / bên thứ ba gọi |
| Muốn hợp đồng chặt, sinh client cho nhiều ngôn ngữ | Cần dễ thử (curl, Postman, `.http`), dễ đọc log |
| Cần **streaming** (đẩy dữ liệu liên tục) | Cần cache HTTP (CDN, `ETag`) |
| Đội kiểm soát cả hai đầu | Hạ tầng (proxy, gateway) chưa hỗ trợ HTTP/2 tốt |

TicketHub: lời gọi TicketHub → Notification là nội bộ → gRPC hợp lý; API cho khách (`/api/events`, `/api/orders`) giữ REST. Với một lời gọi / đơn hàng, lợi ích tốc độ không đáng kể — giá trị chính ở **hợp đồng chặt**; #64 sẽ thay lời gọi trực tiếp này bằng message (RabbitMQ).

---

## 3. Thực hành (→ README mục 3.C)

### A. Thêm gRPC cho Notification và TicketHub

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

`Failed to dial target host "host.docker.internal:5300": context deadline exceeded` — không TLS thì Kestrel không thương lượng được HTTP/2, cổng chỉ chạy HTTP/1.1 (`/health` vẫn 200). Mục 2.D.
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

**Kết quả buổi:** thanh toán qua TicketHub → **gRPC** → Notification → Mailpit (dev và compose); note khi nào chọn gRPC: mục 2.F.

---

## 4. Bẫy thường gặp (→ README mục 4.I–N)

### A. gRPC không TLS trên cổng mặc định
Kestrel `Http1AndHttp2` không TLS = chỉ HTTP/1.1 → gRPC treo / `HTTP_1_1_REQUIRED`. Tách endpoint `Protocols: Http2` riêng.

### B. Đổi / dùng lại field number
Client cũ đọc sai **im lặng**. Số đã dùng thì giữ nguyên; bỏ trường thì `reserved`.

### C. Tin vào giá trị mặc định
Proto3 không gửi `false` / `0` / `""` → không phân biệt "không có" và "mặc định"; JSON hiển thị `{}`. Cần phân biệt → `optional` / wrapper type.

### D. Tên service trùng namespace
Service `Notifications` sinh lớp `Notifications.NotificationsClient`; trong namespace `TicketHub.Api.Notifications`, `Notifications.` bị hiểu là namespace → `CS0234`. Đặt bí danh: `using NotificationsGrpc = TicketHub.Notification.Grpc.Notifications;`.

### E. Không đặt deadline
Server treo → client chờ mãi, giữ worker Hangfire. Luôn truyền `deadline:`.

### F. Ném exception thường ở server
Client chỉ nhận `Unknown` / `"Exception was thrown by handler."` — lỗi do bên gọi thì ném `RpcException` với status phù hợp (`InvalidArgument`, `NotFound`…).

---

## 5. Câu hỏi tự kiểm tra (→ README mục 5, câu 4–6)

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

---

## 6. Checklist (→ README mục 6)

- [x] **Buổi 63:** ⭐ gRPC: định nghĩa .proto, gọi đồng bộ giữa 2 service, so sánh với REST
