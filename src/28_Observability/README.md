# Mục 28: Microservices — Observability

> Roadmap: [roadmap.sh/aspnet-core](https://roadmap.sh/aspnet-core) → Microservices · Observability · Kế hoạch TECH: buổi #70–71
>
> Cả hai buổi làm trên **TicketHub** (repo [TicketHub](https://github.com/Duon0402/TicketHub)) — Gateway (YARP), TicketHub.Api, Notification. Buổi 70: Serilog + Seq cho cả ba service, **TraceId W3C** (`traceparent`) làm mã truy vết chung, nối chặng RabbitMQ bằng `ActivityListener` cho nguồn `MassTransit` (`Serilog.AspNetCore` 10.0.0, `Serilog.Sinks.Seq` 9.1.0). Buổi 71: **OpenTelemetry** .NET 1.21.0 gửi trace + metrics qua OTLP tới **Aspire Dashboard** 13.6.5 (http://localhost:18888), sampler lọc trace rác, health check `/health/live` và `/health/ready`. Mọi kết quả "đã thử" chạy trên bản sao TicketHub + stack compose riêng (`lab70`, `lab71`), 04/12/2026; buổi 71 kiểm lại trên stack TicketHub 07/12/2026.
>
> Tra nhanh: [CHEATSHEET.md](CHEATSHEET.md)

---

## 1. Mục tiêu bài học (Why & What)

- **Vấn đề giải quyết**:
  - *(Buổi 70)* Gom log của mọi service vào **một chỗ** (Seq), mỗi dòng biết từ service nào (`Application`).
  - *(Buổi 70)* Hiểu **TraceId / `traceparent`** và đường nó đi qua gateway, HTTP, RabbitMQ (kể cả outbox); tìm một request bằng `@TraceId = '…'`.
  - *(Buổi 70)* Biết chỗ chuỗi bị **đứt** (MassTransit không có listener) và cách nối lại.
  - *(Buổi 71)* Hiểu ba "trụ" observability: **log** (#70), **trace**, **metrics** — mỗi cái trả lời câu hỏi gì.
  - *(Buổi 71)* Cấu hình **OpenTelemetry**: resource (tên service), instrumentation (ASP.NET Core, HttpClient, Npgsql, MassTransit, YARP), exporter OTLP; đọc một trace thác nước qua 3 service.
  - *(Buổi 71)* Lọc trace rác của việc nền bằng **sampler**; biết metrics xuất theo chu kỳ.
  - *(Buổi 71)* **Health check**: liveness vs readiness, trả JSON, `Degraded` vs `Unhealthy`.

- **Vị trí trong lộ trình**:
  - Dựa trên mục 16 (#35–36: Serilog, log có cấu trúc, Seq, `X-Correlation-Id`), mục 26 (#64–66: RabbitMQ / MassTransit, gateway YARP), mục 27 (#68: outbox — message gửi muộn vẫn phải cùng TraceId), mục 24 (#58: healthcheck của compose gọi `/health`).
  - Sau mục này: .NET Aspire (#72) dùng lại chính dashboard này khi dev; Kubernetes (#73, #109) dùng `/health/live` và `/health/ready` làm liveness / readiness probe.

---

## 2. Bản chất kỹ thuật & Cơ chế bên dưới (Under the Hood)

### A. Vì sao cần log tập trung (buổi 70)

Một lần thanh toán đi qua: Gateway → TicketHub (DB, cổng thanh toán, outbox) → RabbitMQ → Notification → Mailpit. Mỗi service ghi log ở **container của nó**; khách báo "không nhận email" → phải mở ba nơi, ghép theo giờ, đoán dòng nào thuộc request nào.

Log tập trung = mọi service gửi log có cấu trúc về **một kho** (Seq), mỗi dòng có thuộc tính (`Application`, `TraceId`, `OrderId`…) → lọc như truy vấn.

### B. TraceId và `traceparent` (buổi 70)

```text
traceparent: 00-55f54809849c29292baab2184d0bc377-85073a5853f045df-01
             │  └────────── TraceId (32 hex) ──────┘ └─ SpanId ─┘ └ cờ
```

- **Trace** = toàn bộ hành trình của một request qua mọi service; **span** = một đoạn (một service / một lời gọi). TraceId giữ nguyên, SpanId đổi ở mỗi đoạn.
- .NET: `Activity.Current` mang TraceId; ASP.NET Core đọc `traceparent` của request đến, `HttpClient` gắn `traceparent` vào request đi; YARP chuyển tiếp (#66 bước 4 đã thấy `traceparent` tới service phía sau).
- Serilog (Serilog.AspNetCore 10) tự gắn **`TraceId` / `SpanId`** của `Activity.Current` vào mọi log → trong Seq lọc `@TraceId = '…'`.

| | `X-Correlation-Id` (TicketHub #35–36) | TraceId W3C |
|---|---|---|
| Ai tạo / chuyển tiếp | Tự viết middleware; mỗi service, mỗi kênh (HTTP, message) phải tự chuyển | .NET / YARP / HttpClient / MassTransit tự làm |
| Chuẩn | Tự đặt | W3C Trace Context — công cụ tracing (#71) hiểu |
| Dùng cho | Trả cho client để báo lỗi ("mã yêu cầu …") | Ghép log / trace giữa các service |

### C. Chặng RabbitMQ — MassTransit cần người nghe (buổi 70)

MassTransit tạo `Activity` (và ghi trace context vào message) qua `ActivitySource "MassTransit"` — **chỉ khi nguồn này có listener**. Chưa có OpenTelemetry (#71) → không ai nghe → message **không** mang trace → log của Notification **không có TraceId**: chuỗi đứt.

```csharp
// Đặt đầu Program.cs của TicketHub VÀ Notification (bên gửi và bên nhận)
System.Diagnostics.ActivitySource.AddActivityListener(new System.Diagnostics.ActivityListener
{
    ShouldListenTo = source => source.Name == "MassTransit",
    Sample = (ref System.Diagnostics.ActivityCreationOptions<System.Diagnostics.ActivityContext> _) =>
        System.Diagnostics.ActivitySamplingResult.AllData
});
```

Có listener: khi publish, MassTransit lưu trace context vào header `MT-Activity-Id` (định dạng `traceparent`) — **đi cùng message trong outbox** (`booking.outbox_message.headers`) → gửi muộn bao lâu, consumer vẫn tiếp tục đúng TraceId. #71: OpenTelemetry `AddSource("MassTransit")` làm thay listener này.

```mermaid
sequenceDiagram
    participant C as Client
    participant G as Gateway
    participant A as TicketHub
    participant DB as outbox_message
    participant N as Notification
    C->>G: POST /pay
    G->>A: traceparent: 00-55f5…
    A->>DB: INSERT … headers {MT-Activity-Id: 00-55f5…}
    DB-->>N: (dịch vụ nền gửi, có thể muộn) MT-Activity-Id
    Note over G,N: mọi log mang TraceId 55f5…
```

### D. Cấu hình Serilog cho một service (buổi 70)

```csharp
using Serilog;

builder.Services.AddSerilog((services, logger) => logger
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services));
var app = builder.Build();
app.UseSerilogRequestLogging();   // một dòng log mỗi request
```

```json
"Serilog": {
  "MinimumLevel": { "Default": "Information", "Override": { "Microsoft.AspNetCore": "Warning" } },
  "WriteTo": [
    { "Name": "Console", "Args": { "outputTemplate": "[{Timestamp:HH:mm:ss} {Level:u3}] ({TraceId}) {Message:lj}{NewLine}{Exception}" } },
    { "Name": "Seq", "Args": { "serverUrl": "http://localhost:5341" } }
  ],
  "Enrich": [ "FromLogContext" ],
  "Properties": { "Application": "Notification" }
}
```

Compose ghi đè địa chỉ Seq bằng **chỉ số** của sink trong mảng `WriteTo`: Gateway / Notification `Serilog__WriteTo__1__Args__serverUrl` (Seq là phần tử thứ 2), TicketHub `…__2__…` (có thêm sink File).

### E. Log, trace, metrics (buổi 71)

| | Trả lời | Ví dụ TicketHub |
|---|---|---|
| **Log** (#70) | Chuyện gì đã xảy ra, chi tiết | "Email for order … sent" |
| **Trace** | Một request đi qua **đâu**, mỗi đoạn **mất bao lâu** | Thanh toán 657 ms: gọi cổng thanh toán 174 ms, outbox, Notification nhận sau ~800 ms |
| **Metrics** | Hệ thống **tổng thể** thế nào, theo thời gian | Số request / giây, thời gian xử lý (p95), số lỗi, bộ nhớ GC |

Trace = cây **span** (một đoạn việc: request HTTP, câu SQL, gửi / nhận message) chung **TraceId**; span con biết span cha (`parentSpanId`).

### F. OpenTelemetry (buổi 71)

```mermaid
flowchart LR
    G[Gateway] -->|OTLP| D[Aspire Dashboard<br/>:18889 OTLP · :18888 UI]
    A[TicketHub.Api] -->|OTLP| D
    N[Notification] -->|OTLP| D
```

- **Chuẩn mở** (không phụ thuộc hãng): API + SDK + giao thức **OTLP**; đổi công cụ xem (Aspire Dashboard, Jaeger, Grafana Tempo, Azure Monitor…) chỉ đổi địa chỉ exporter.
- **Resource**: thông tin chung của service (`service.name` = `gateway` / `tickethub-api` / `notification`).
- **Instrumentation**: chỗ sinh span / số đo — ASP.NET Core (request đến), HttpClient (request đi), `AddSource("Npgsql")` (Npgsql 10 tự phát span SQL), `AddSource("MassTransit")` + `AddMeter("MassTransit")`, `AddSource("Yarp.ReverseProxy")`.
- **Exporter**: `AddOtlpExporter()` đọc `OTEL_EXPORTER_OTLP_ENDPOINT` (compose: `http://aspire-dashboard:18889`; không đặt → `localhost:4317`).

```csharp
services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService(serviceName))
    .WithTracing(tracing => tracing
        .SetSampler(new ParentBasedSampler(new DropRootSpansSampler(dropRootSpans ?? [])))
        .AddAspNetCoreInstrumentation(options => options.Filter = http => !http.Request.Path.StartsWithSegments("/health"))
        .AddHttpClientInstrumentation()
        .AddSource(activitySources)
        .AddOtlpExporter())
    .WithMetrics(metrics => metrics
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation()
        .AddRuntimeInstrumentation()
        .AddMeter(meters)
        .AddOtlpExporter());
```

`AddSource("MassTransit")` = có listener cho MassTransit → thay đoạn `ActivityListener` tự viết ở #70.

### G. Một trace thanh toán (đã thử) (buổi 71)

```text
   0.0 ms  657 ms  gateway        POST /api/{**rest}                      (ASP.NET Core)
   0.5 ms  656 ms  gateway        proxy.forwarder                         (YARP)
   0.8 ms  656 ms  gateway        POST                                    (HttpClient → api:8080)
   1.3 ms  656 ms  tickethub-api  POST /api/orders/{id:guid}/pay
  22.8 ms    8 ms  tickethub-api  postgresql                              (Npgsql)
  96.3 ms  174 ms  tickethub-api  POST                                    (HttpClient → cổng thanh toán, Polly)
 433.9 ms  131 ms  tickethub-api  outbox send                             (MassTransit — ghi outbox trong request)
 723.3 ms  104 ms  tickethub-api  outbox process                           (dịch vụ nền của outbox, SAU khi request trả)
 756.2 ms   64 ms  tickethub-api  TicketHub.Contracts:OrderConfirmedEvent send
 824.3 ms  369 ms  notification   order-confirmed receive
 913.5 ms  273 ms  notification   order-confirmed process
 968.5 ms    7 ms  notification   postgresql                              (email_log)
```

Đọc được ngay: request thanh toán 657 ms thì 174 ms là cổng thanh toán; email đi **sau** khi khách đã nhận 200 (outbox).

### H. Trace rác và sampler (buổi 71)

Việc **nền** không thuộc request nào cũng sinh trace **gốc** riêng: Hangfire quét DB mỗi vài giây (`postgresql`, `CONNECT tickethub`), health check chủ động của YARP (`proxy.cluster_health_checks`, 5 giây / lần) — đã thử: 87 trace gốc chỉ là một câu SQL so với vài trace thật.

```csharp
// Bỏ trace GỐC có tên bắt đầu bằng tiền tố trong danh sách; span con (SQL trong request) vẫn giữ nhờ ParentBasedSampler
public class DropRootSpansSampler(string[] namePrefixes) : Sampler
{
    public override SamplingResult ShouldSample(in SamplingParameters samplingParameters)
    {
        foreach (var prefix in namePrefixes)
            if (samplingParameters.Name.StartsWith(prefix, StringComparison.Ordinal))
                return new SamplingResult(SamplingDecision.Drop);
        return new SamplingResult(SamplingDecision.RecordAndSample);
    }
}
```

**Sampling** (lấy mẫu) còn dùng để giảm chi phí ở production: chỉ giữ x% trace (`TraceIdRatioBasedSampler`), `ParentBased` để cả trace cùng giữ / cùng bỏ.

### I. Metrics xuất theo chu kỳ (buổi 71)

Trace gửi ngay khi span kết thúc (theo lô vài giây); **metrics gom và xuất mỗi 60 giây** (mặc định) → service vừa khởi động thì dashboard chưa có metrics (đã thử: phút đầu chỉ Notification có, sau ~60 giây đủ cả ba). Số đo có sẵn: thời gian xử lý request (`http.server.request.duration`), request đi (`http.client.request.duration`), GC / thread pool (runtime), MassTransit (message nhận / lỗi) *(tên theo quy ước OpenTelemetry)*.

### J. Health check: live và ready (buổi 71)

| | `/health/live` | `/health/ready` |
|---|---|---|
| Hỏi | Process còn sống không? | Có sẵn sàng **nhận traffic** không? |
| Kiểm | Không gì bên ngoài (`Predicate = _ => false`) | Mọi check: DB (`AddDbContextCheck`), RabbitMQ (`masstransit-bus`, MassTransit tự thêm) |
| Hỏng thì orchestrator | **Khởi động lại** container | **Ngừng gửi traffic**, không khởi động lại |
| DB tắt (đã thử) | **200** `Healthy` | **503** |

Vì sao tách: DB tắt mà liveness kiểm DB → mọi instance bị khởi động lại liên tục, không giúp gì (DB vẫn tắt) — chỉ nên **ngừng nhận** request.

| Trạng thái | Mã HTTP mặc định | Ví dụ (đã thử) |
|---|---|---|
| `Healthy` | 200 | Bình thường |
| `Degraded` | **200** | RabbitMQ tắt → `masstransit-bus: Degraded Endpoints: order-confirmed` |
| `Unhealthy` | 503 | DB tắt |

Trả JSON (`ResponseWriter`) để người / công cụ biết **check nào** hỏng:

```json
{"status":"Healthy","totalMs":15.4,"checks":{"masstransit-bus":{"status":"Healthy","ms":0.1,"description":"Ready"},
 "events-db":{"status":"Healthy","ms":2.4},"booking-db":{…},"payment-db":{…}}}
```

---

## 3. Code & Kịch Bản Thực Hành (Code & Verify)

### A. Đã tạo sẵn (buổi 70)

- Gateway, Notification: package `Serilog.AspNetCore` 10.0.0, `Serilog.Sinks.Seq` 9.1.0; mục `Serilog` trong `appsettings.json` (`Application` = `Gateway` / `Notification`, console in `{TraceId}`).
- TicketHub: console in thêm `{TraceId}` cạnh `{CorrelationId}`.
- `compose.yaml`: `Serilog__WriteTo__1__Args__serverUrl: http://seq:5341` cho `gateway`, `notification`.
- `TODO (bước N)`: `Program.cs` của Gateway và Notification (2); `Program.cs` của TicketHub và Notification — listener MassTransit (4).

### B. Các bước (buổi 70)

**Bước 1 — Đọc mục 2.A–C.**

> **Đoán 1:** Request `POST /api/orders/{id}/pay` đi qua Gateway → TicketHub → (outbox) → RabbitMQ → Notification. Không viết thêm code chuyển tiếp nào, TraceId có giữ nguyên ở **từng chặng** không? Chặng nào dễ đứt nhất?

<details>
<summary>Đã thử</summary>

- Gateway → TicketHub: **giữ** (YARP chuyển `traceparent`; cùng TraceId `4d67b09c…` ở log Gateway và TicketHub).
- TicketHub → Notification qua RabbitMQ: **đứt** — log `consumed`, `Email … sent` của Notification **không có** TraceId; message trong queue không có header trace nào (`headers: {}`) — mục 2.C.
</details>

- **Bạn đoán:** không giữ nguyên qua từng chặng; chặng dễ đứt nhất là TicketHub → Notification qua RabbitMQ.
- **Nhận xét:** đúng chặng đứt. Nhưng "không giữ nguyên qua từng chặng" là sai một nửa: chặng HTTP (Gateway → TicketHub, TicketHub → cổng thanh toán) **giữ nguyên** mà không cần code — ASP.NET Core đọc `traceparent`, YARP và `HttpClient` tự gửi tiếp. Chỉ chặng message đứt, vì MassTransit chưa có listener nên không tạo Activity / không ghi trace vào message.

**Bước 2 — Serilog cho Gateway và Notification (tự viết).** `Program.cs` của hai project, `TODO (bước 2)`: `using Serilog;`, `builder.Services.AddSerilog(...)` trước `builder.Build()`, `app.UseSerilogRequestLogging();` sau. `docker compose up -d --build` → thanh toán một đơn qua 5280 → Seq http://localhost:8081.

> **Đoán 2:** Trong Seq, lọc `Application = 'Notification'` có thấy log không? Lấy TraceId của dòng `HTTP POST /api/orders/…/pay responded 200` rồi lọc `@TraceId = '…'` — thấy log của những service nào?

<details>
<summary>Đã thử (stack lab70)</summary>

- Có: log của cả `Gateway`, `TicketHub`, `Notification` vào Seq, phân biệt bằng `Application`.
- Lọc theo TraceId của lần thanh toán: **Gateway + TicketHub** (proxy, gọi cổng thanh toán, `Handling OrderConfirmed…`, câu SQL) — **không có Notification** (log của nó có `@TraceId` trống).
</details>

- **Bạn đoán:** có thấy log Notification; lọc theo TraceId thấy Gateway, Notification, TicketHub.
- **Nhận xét:** đúng ý 1. Ý 2 sai — mâu thuẫn với chính Đoán 1 (chặng RabbitMQ đứt): ở bước này **chưa** có listener MassTransit → log của Notification có `@TraceId` **trống** → lọc theo TraceId chỉ ra **Gateway + TicketHub**. Notification vẫn có log trong Seq (ý 1), chỉ là không gắn được vào trace của request.
- **Code:** `using Serilog;`, `AddSerilog(... ReadFrom.Configuration ... ReadFrom.Services ...)` trước `Build()`, `UseSerilogRequestLogging()` sau — đúng ở cả Gateway và Notification; build 0 lỗi.
- **Bạn chạy (Claude truy vấn Seq):** đơn `01a24030-…` → TraceId `2a05590c…` của dòng `pay responded` → lọc ra **TicketHub 16 + Gateway 3**, không có Notification; dòng `OrderConfirmedEvent … consumed` của Notification cùng giây có **TraceId trống** — khớp bản thử.

**Bước 3 — Xem message trong queue.** Tắt Notification (`docker compose stop notification`) → thanh toán một đơn → RabbitMQ http://localhost:15672, queue `order-confirmed` → *Get messages* (Nack requeue) → xem `headers` trong envelope → `docker compose start notification`.

> **Đoán 3:** Message có mang `traceparent` / TraceId không?

<details>
<summary>Đã thử</summary>

Header AMQP chỉ có `x-dotnet-pub-seq-no`; envelope `"headers": {}` — **không** có trace context. MassTransit không tạo Activity vì `ActivitySource "MassTransit"` không có listener.
</details>

- **Bạn đoán:** có.
- **Nhận xét:** sai — **không** có: header AMQP chỉ `x-dotnet-pub-seq-no`, envelope `"headers": {}`. Chính vì message không mang trace nên ở bước 2 log Notification có TraceId trống. Có trace chỉ sau bước 4 (listener) — lúc đó outbox lưu `MT-Activity-Id`.

**Bước 4 — Nối chặng RabbitMQ (tự viết).** Đầu `Program.cs` của **TicketHub** (ngay sau `WebApplication.CreateBuilder`) và **Notification**, `TODO (bước 4)`: đoạn `ActivitySource.AddActivityListener(...)` ở mục 2.C. `docker compose up -d --build api notification` → thanh toán → lọc lại theo TraceId. Rồi thử RabbitMQ tắt: `docker compose stop rabbitmq` → thanh toán → `docker compose exec db psql -U postgres -d tickethub -c "select headers from booking.outbox_message"` → `docker compose start rabbitmq` → đợi email → lọc theo TraceId của lần đó.

> **Đoán 4:** Sau khi thêm listener, lọc theo TraceId thấy những service nào? Message nằm trong outbox có giữ TraceId không — email gửi muộn vài giây thì log Notification còn cùng TraceId không?

<details>
<summary>Đã thử (stack lab70)</summary>

- Một TraceId (`55f54809…`) có đủ: **Gateway** (`Proxying to …`, `responded 200`), **TicketHub** (SQL, gọi cổng thanh toán qua Polly, `Handling PaymentSucceeded`, `Handling OrderConfirmed`, `responded 200`), **Notification** (`Email for order … sent`, `OrderConfirmedEvent … consumed`) — 22 sự kiện; lọc thêm `and Application = 'Notification'` → 2.
- RabbitMQ tắt: `booking.outbox_message.headers` = `{"MT-Activity-Id": "00-3db9bd4f…-85073a58…-00"}`; bật lại → Notification gửi email **9,5 giây** sau, log vẫn TraceId `3db9bd4f…` — trace đi cùng message qua outbox.
</details>

- **Bạn đoán:** có đủ Gateway, TicketHub, Notification.
- **Nhận xét:** đúng ý 1. Chưa trả lời ý 2: outbox **giữ** trace — cột `headers` của `outbox_message` có `MT-Activity-Id` (dạng `traceparent`) ghi lúc `Publish`, nên dù dịch vụ nền gửi muộn bao lâu, consumer vẫn tiếp tục đúng TraceId.
- **Code:** listener `ShouldListenTo = source.Name == "MassTransit"`, `Sample = AllData` ở đầu `Program.cs` của TicketHub (trong `try`) và Notification — đúng; build 0 lỗi.
- **Bạn chạy (Claude truy vấn Seq):** đơn lúc 09:07:19, TraceId `efdd314f…` → **TicketHub 16 + Gateway 3 + Notification 2** (so với 08:34:11 trước khi thêm listener: chỉ TicketHub 16 + Gateway 3). Phần RabbitMQ tắt chưa chạy trên máy bạn — kết quả ở bản thử.

**Kết quả buổi:** log của Gateway, TicketHub, Notification về chung Seq; lọc `@TraceId = '…'` thấy đủ hành trình một lần thanh toán qua cả ba service, kể cả khi message được outbox gửi muộn.

### C. Đã tạo sẵn (buổi 71)

- Ba service: package `OpenTelemetry.Extensions.Hosting`, `.Exporter.OpenTelemetryProtocol`, `.Instrumentation.AspNetCore`, `.Instrumentation.Http`, `.Instrumentation.Runtime` 1.21.0; Notification thêm `Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore`.
- `ObservabilityExtensions.cs` mỗi service (TicketHub: `Observability/`): `DropRootSpansSampler`, JSON writer cho health; **Gateway và Notification đầy đủ**; TicketHub: `TODO (bước 2)` trong `AddTelemetry`, `TODO (bước 4)` trong `MapHealthEndpoints`.
- `compose.yaml`: service `aspire-dashboard` (18888 giao diện, 4317 OTLP cho `dotnet run`), `OTEL_EXPORTER_OTLP_ENDPOINT` cho `api`, `gateway`, `notification`.
- `TODO (bước N)` trong `Program.cs`: gọi `AddTelemetry` (2), xóa listener #70 (3), `MapHealthEndpoints` + check DB của Notification (4), `dropRootSpans` (5).

### D. Các bước (buổi 71)

**Bước 1 — Đọc mục 2.E–G.**

> **Đoán 1:** Trong trace của một lần thanh toán qua Gateway, span nào dài nhất ở TicketHub? Span Notification nhận message nằm **trong** hay **sau** khoảng thời gian của request thanh toán?

<details>
<summary>Đã thử</summary>

Mục 2.G: ngoài span request (656 ms), dài nhất là **gọi cổng thanh toán** (`POST`, 174 ms), rồi `outbox send` (131 ms). `order-confirmed receive` bắt đầu ở **824 ms — sau** khi request (0,8 → 657 ms) đã trả: outbox gửi bằng dịch vụ nền, cùng TraceId nhưng không làm khách chờ.
</details>

- **Bạn đoán:** dài nhất là phần thanh toán; Notification nằm sau khoảng thời gian của request thanh toán.
- **Nhận xét:** đúng cả hai. Nói chính xác: span dài nhất (ngoài span của chính request) là **HttpClient `POST` tới cổng thanh toán** (174 ms, có Polly bên trong), không phải toàn bộ "phần thanh toán". Notification sau vì outbox: request chỉ **ghi** message (`outbox send`), dịch vụ nền gửi sau (`outbox process` → `send`) — cùng TraceId nên vẫn nằm trong một trace.

**Bước 2 — OpenTelemetry (tự viết).** TicketHub `Observability/ObservabilityExtensions.cs`, `TODO (bước 2)`: thân `AddTelemetry` như mục 2.F (chưa cần `SetSampler`). `Program.cs` của ba service, `TODO (bước 2)`: trước `builder.Build()`:

```csharp
builder.Services.AddTelemetry("tickethub-api", ["MassTransit", "Npgsql"], ["MassTransit"]);   // TicketHub
builder.Services.AddTelemetry("notification", ["MassTransit", "Npgsql"], ["MassTransit"]);    // Notification
builder.Services.AddTelemetry("gateway", ["Yarp.ReverseProxy"], []);                          // Gateway
```

`docker compose up -d --build` → thanh toán một đơn qua 5280 → http://localhost:18888 → **Traces** → mở trace có `POST /api/orders/{id:guid}/pay`. Vào **Metrics** ngay, rồi một phút sau.

> **Đoán 2:** Trace thanh toán có mấy service? Ngoài trace thanh toán, danh sách Traces còn có gì? Metrics có ngay không?

<details>
<summary>Đã thử (stack lab71)</summary>

- Trace thanh toán: **gateway + tickethub-api + notification** (đủ các span ở mục 2.G).
- Danh sách còn **rất nhiều trace rác**: 87 trace gốc `postgresql` (Hangfire quét DB) + `proxy.cluster_health_checks` (YARP, 5 giây / lần) — trace thật bị chìm.
- Metrics: phút đầu chỉ `notification` có; sau ~60 giây cả ba có (xuất theo chu kỳ 60 giây).
</details>

- **Bạn đoán:** 3 service (gateway, api, notification); có nhiều trace rác; metrics ban đầu chỉ Notification, sau đó đủ 3.
- **Nhận xét:** đúng cả ba. Bổ sung nguồn trace rác: Hangfire quét DB (`postgresql`, `CONNECT tickethub` — mỗi câu SQL một trace gốc) và health check chủ động của YARP (`proxy.cluster_health_checks`, 5 giây / lần) → bước 5 lọc. Metrics chậm vì xuất theo chu kỳ 60 giây, trace thì gửi ngay.
- **Code:** thân `AddTelemetry` đúng. Lỗi: dán cả ba lời gọi `AddTelemetry("tickethub-api" / "notification" / "gateway")` vào `Program.cs` của **Api** → Gateway và Notification không có OTel, còn Api đăng ký OTel ba lần với ba `service.name`. Đo được: Api bản lỗi hiện trên dashboard dưới tên **`gateway`** (292 span `postgresql` của Hangfire — gateway không có Npgsql) — `ConfigureResource` cộng dồn, `AddService` gọi sau cùng thắng. Sửa: mỗi service tự gọi một dòng trong `Program.cs` của chính nó (mỗi service là một process riêng).
- **Bạn chạy (Claude chạy hộ sau khi sửa):** thanh toán LAB71 qua gateway 5280 → một trace 18 span: `gateway` (request → `proxy.forwarder` → HttpClient) → `tickethub-api` (`POST /api/orders/{id}/pay`, 7 câu SQL, HttpClient tới cổng thanh toán, `outbox send` → `outbox process` → `OrderConfirmedEvent send`) → `notification` (`order-confirmed receive` → `process` → SQL), tổng ~790 ms.

**Bước 3 — Bỏ listener của #70 (tự viết).** Xóa đoạn `ActivitySource.AddActivityListener(...)` ở TicketHub và Notification (`TODO (bước 3)`). Build lại, thanh toán, xem trace và Seq.

> **Đoán 3:** Bỏ listener rồi, log Notification trong Seq còn TraceId không, trace còn nối sang Notification không?

<details>
<summary>Đã thử</summary>

**Còn**: `AddSource("MassTransit")` của OpenTelemetry chính là một listener cho nguồn đó → MassTransit vẫn tạo Activity, ghi `MT-Activity-Id`. Đã thấy: bản sao không còn listener #70 mà trace thanh toán vẫn đủ ba service; log Seq lấy `TraceId` từ cùng `Activity.Current` nên cũng còn *(Seq không kiểm lại trong lab71)*.
</details>

- **Bạn đoán:** còn TraceId, trace vẫn nối sang Notification.
- **Nhận xét:** đúng cả hai. Lý do: listener #70 chỉ để "có ai đó nghe" nguồn `MassTransit`. Giờ `AddSource("MassTransit")` của OTel đã đăng ký một listener cho nguồn đó → listener #70 thừa, xóa được. Seq và trace dùng chung `Activity.Current`, nên cả hai cùng còn.
- **Code:** xóa đúng listener ở cả hai service (không còn `AddActivityListener` nào).
- **Bạn chạy (Claude kiểm lại):** thanh toán LAB71 → trace 18 span đủ `gateway` / `tickethub-api` / `notification`; Seq lọc `@TraceId` của trace đó → 21 log của cả ba service, trong đó có 2 log Notification (`OrderConfirmedEvent consumed`, `Email for order … sent`).

**Bước 4 — Health check (tự viết).** TicketHub `MapHealthEndpoints`, `TODO (bước 4)`: ba endpoint `/health/live` (`Predicate = _ => false`), `/health/ready` (mọi check), `/health` (giữ cho compose), cùng `ResponseWriter = WriteJson`, `AllowAnonymous()` khi `allowAnonymous` (TicketHub có fallback policy #61). `Program.cs` ba service: thay `app.MapHealthChecks("/health")` bằng `app.MapHealthEndpoints(allowAnonymous: …)` (TicketHub `true`, hai service kia `false`); Notification: `AddHealthChecks().AddDbContextCheck<NotificationDbContext>("notification-db")`. Rồi:

```powershell
docker compose exec gateway wget -qO- http://api:8080/health/ready
Invoke-RestMethod http://localhost:5300/health/ready     # Notification
docker compose stop db;       docker compose exec gateway wget -S -qO- http://api:8080/health/live; docker compose exec gateway wget -S -qO- http://api:8080/health/ready; docker compose start db
docker compose stop rabbitmq; Invoke-WebRequest http://localhost:5300/health/ready -UseBasicParsing | Select-Object StatusCode, Content; docker compose start rabbitmq
```

> **Đoán 4:** `/health/ready` của TicketHub có những check nào? DB tắt: `live` và `ready` trả gì? RabbitMQ tắt: `ready` của Notification trả mã gì?

<details>
<summary>Đã thử (stack lab71)</summary>

- TicketHub ready: `masstransit-bus`, `events-db`, `booking-db`, `payment-db`; Notification: `masstransit-bus`, `notification-db`; Gateway: không check nào (chỉ là proxy).
- DB tắt: `live` **200** `{"status":"Healthy","checks":{}}`, `ready` **503**.
- RabbitMQ tắt: Notification `ready` **200** nhưng `"status":"Degraded"`, `masstransit-bus: Degraded Endpoints: order-confirmed` — `Degraded` mặc định vẫn 200 → công cụ chỉ nhìn mã HTTP coi là khỏe.
</details>

- **Bạn đoán:** đủ các check như trên (Gateway không có check); DB tắt → live 200, ready 503; RabbitMQ tắt → Notification ready 200 nhưng status `Degraded`.
- **Nhận xét:** đúng cả ba. `masstransit-bus` do `AddMassTransit` tự đăng ký. Tách live / ready để DB chết thì **ngừng gửi traffic** (ready 503) chứ không **restart** container (live vẫn 200). `Degraded` → 200 là mặc định của `HealthCheckOptions.ResultStatusCodes`; muốn 503 thì đổi map đó.
- **Code:** đủ `live` / `ready` / `AllowAnonymous`, check `notification-db`, thay `MapHealthChecks` ở ba `Program.cs`. Thiếu: TicketHub bỏ mất endpoint **`/health`** — compose healthcheck của `api` gọi `/health` → 404 → `api` unhealthy → `gateway` (`depends_on: service_healthy`) không khởi động. Bạn đã sửa: thêm `legacy = MapHealthChecks("/health")` + `AllowAnonymous`.
- **Bạn chạy (Claude chạy hộ):** ba service healthy; TicketHub ready: `masstransit-bus`, `events-db`, `booking-db`, `payment-db`; Notification ready: `masstransit-bus`, `notification-db`; Gateway `checks: {}`. DB tắt → live **200**, ready **503**. RabbitMQ tắt → Notification ready **200** `Degraded` (`Degraded Endpoints: order-confirmed`). Bật lại → mọi service healthy.

**Bước 5 — Lọc trace rác (tự viết).** Thêm `.SetSampler(new ParentBasedSampler(new DropRootSpansSampler(dropRootSpans ?? [])))` vào `WithTracing` của TicketHub (Gateway / Notification đã có), và tham số `dropRootSpans` ở `Program.cs`: TicketHub `["postgresql", "CONNECT"]`, Gateway `["proxy.cluster_health_checks"]`. Build lại, đợi một phút, xem lại danh sách Traces.

> **Đoán 5:** Chỉ bỏ `"postgresql"` có đủ không? Span SQL **bên trong** request thanh toán có bị bỏ theo không?

<details>
<summary>Đã thử (stack lab71)</summary>

- Chỉ `"postgresql"`: còn 23 trace gốc `CONNECT tickethub` (Npgsql mở kết nối cho Hangfire) + 8 `proxy.cluster_health_checks` → phải thêm `"CONNECT"` và lọc ở Gateway.
- Đủ ba tiền tố: chỉ còn trace của request thật (2 lần chạy luồng = 10 trace, hai trace thanh toán có đủ 3 service).
- SQL trong request **vẫn giữ** (7 span `postgresql` trong trace thanh toán): `ParentBasedSampler` cho span con theo quyết định của cha — sampler chỉ được hỏi cho span **gốc**.
</details>

- **Bạn đoán:** không đủ, phải thêm `"CONNECT"` và lọc ở Gateway (chưa trả lời ý span SQL trong request).
- **Nhận xét:** ý đầu đúng. Ý hai: SQL trong request thanh toán **vẫn giữ** — `ParentBasedSampler` chỉ hỏi `DropRootSpansSampler` khi span **không có cha**; span `postgresql` trong request có cha là span HTTP (đã được giữ) → đi theo cha. Vì vậy lọc theo tên không làm mất SQL của request thật.
- **Code:** đúng — `SetSampler` đặt cuối chuỗi `WithTracing` (sau `AddOtlpExporter`) vẫn được, vì builder chỉ ghi nhận cấu hình, sampler áp dụng khi `TracerProvider` được dựng; tham số `dropRootSpans` đúng ở cả hai `Program.cs`.
- **Bạn chạy (Claude kiểm lại):** instance mới của `tickethub-api` và `gateway` chạy 2 phút → **0 trace** (trước đó ~140 trace / phút ở Api, ~13 ở Gateway). Thanh toán LAB71 → đúng **5 trace** = 5 request của luồng (tạo event, loại vé, publish, đặt đơn, thanh toán), không còn trace rác; SQL trong request vẫn giữ (2 / 3 / 3 / 5 / 8 span `postgresql` mỗi trace).

**Kết quả buổi:** ba service có `/health/live` + `/health/ready` (JSON từng check); một trace thanh toán xuyên Gateway → TicketHub → RabbitMQ → Notification xem được trên Aspire Dashboard, kèm metrics của cả ba.

---

## 4. Bẫy thường gặp & Best Practices (Gotchas)

### A. MassTransit không có listener (buổi 70)
Không OpenTelemetry, không listener → không Activity → message không mang trace → chuỗi đứt ở RabbitMQ, không báo lỗi gì. Đăng ký listener (hoặc OTel `AddSource("MassTransit")`) ở **cả bên gửi lẫn bên nhận**.

### B. Ghi đè sink Seq sai chỉ số (buổi 70)
`Serilog__WriteTo__N__Args__serverUrl` theo **vị trí** trong mảng `WriteTo`: TicketHub (Console, File, Seq) là `2`, Gateway / Notification (Console, Seq) là `1`. Sai chỉ số → ghi đè nhầm sink, Seq trong container vẫn trỏ `localhost:5341` → không có log *(suy luận)*.

### C. Nhầm `X-Correlation-Id` với TraceId (buổi 70)
Hai giá trị khác nhau: `X-Correlation-Id` do middleware TicketHub tự sinh / nhận, chỉ trong TicketHub; TraceId xuyên mọi service. Tìm hành trình nhiều service → dùng TraceId.

### D. Log quá nhiều (buổi 70)
`Information` của EF (mỗi câu SQL), `HttpClient` (bắt đầu / kết thúc request), Polly (`Execution attempt`) làm một lần thanh toán ra hơn 20 dòng. Hạ mức bằng `MinimumLevel.Override` cho namespace ồn.

### E. Không lọc trace của việc nền (buổi 71)
Hangfire, job nền, health check chủ động sinh trace gốc vài giây một lần → trace thật bị chìm, tốn lưu trữ. Sampler bỏ trace gốc theo tên, hoặc lọc ở instrumentation (`Filter`).

### F. Liveness kiểm cả DB (buổi 71)
DB chập chờn → mọi instance bị khởi động lại liên tục mà DB vẫn hỏng. Liveness chỉ kiểm chính process; phụ thuộc bên ngoài để ở readiness.

### G. `Degraded` = 200 (buổi 71)
Mặc định `Degraded` trả 200 → load balancer / orchestrator coi là khỏe. Muốn ngừng traffic khi Degraded: `HealthCheckOptions.ResultStatusCodes[HealthStatus.Degraded] = 503`.

### H. Quên `AllowAnonymous` cho endpoint health mới (buổi 71)
TicketHub có fallback policy (#61) → `/health/live`, `/health/ready` không `AllowAnonymous` sẽ 401, compose / orchestrator đánh dấu unhealthy *(suy luận — #61 đã thấy với `/health`)*.

### I. Tưởng metrics bị hỏng vì chưa thấy (buổi 71)
Metrics xuất mỗi 60 giây — đợi một chu kỳ.

### J. Trace endpoint `/health` (buổi 71)
Healthcheck của compose gọi `/health` 5–10 giây một lần → nếu không `Filter` thì đầy trace `GET /health`. `AddAspNetCoreInstrumentation(o => o.Filter = …)`.

### K. Gọi `AddTelemetry` của nhiều service trong cùng một `Program.cs` (buổi 71)
Mỗi service là một process riêng → tự gọi **một** `AddTelemetry("<tên mình>", …)` trong `Program.cs` của nó. Gọi ba lần ở TicketHub.Api (đã gặp khi làm): Gateway / Notification không có OTel (trace đứt hai đầu), còn Api đăng ký OTel ba lần — `AddService` gọi sau cùng thắng → Api hiện trên dashboard dưới tên **`gateway`** (292 span SQL của Hangfire "thuộc gateway").

### L. Bỏ mất `/health` khi thêm live / ready (buổi 71)
Healthcheck của compose (và `depends_on: service_healthy`) vẫn gọi `/health` → endpoint mất thì 404 → `api` unhealthy → `gateway` không khởi động. Giữ `/health` (kèm `AllowAnonymous` ở TicketHub) hoặc đổi healthcheck trong compose sang `/health/ready`.

---

## 5. Câu hỏi tự vấn kiểm tra (Self-Check Q&A)

**Câu hỏi 1:** Log tập trung giải quyết vấn đề gì trong hệ nhiều service? Mỗi dòng log cần thêm thuộc tính gì để lọc được?

- **Bạn trả lời:** một lần thanh toán qua nhiều service, mỗi service ghi log ra container riêng → khó truy vết, phải mở hết để đoán dòng nào thuộc request nào; cần thêm `Application` để lọc.
- **Nhận xét:** đúng vấn đề; thuộc tính mới nêu một (`Application`) — thiếu cái quan trọng nhất là **`TraceId`** (gom log của **một** request qua mọi service), và các thuộc tính nghiệp vụ.
- **Đáp án đầy đủ:** gom log có cấu trúc của mọi service về một kho (Seq) → truy vấn thay vì mở từng container. Mỗi dòng cần: `Application` (service nào), **`TraceId` / `SpanId`** (request nào, đoạn nào), mức log, thời gian; thêm thuộc tính nghiệp vụ (`OrderId`, `UserId`) để tìm theo đơn / người dùng; log **có cấu trúc** (thuộc tính tách riêng, không nhét vào chuỗi) mới lọc được.

**Câu hỏi 2:** TraceId đi từ Gateway tới Notification qua những chặng nào, cơ chế ở từng chặng là gì? Vì sao chặng RabbitMQ bị đứt và nối lại thế nào?

- **Bạn trả lời:** qua TicketHub → RabbitMQ → Notification thì bị đứt vì RabbitMQ không hỗ trợ TraceId; nối lại bằng cách lắng nghe.
- **Nhận xét:** đúng chỗ đứt và hướng sửa, nhưng nguyên nhân chưa đúng và thiếu các chặng còn lại. Không phải RabbitMQ "không hỗ trợ" — message có header, trace đi được; đứt vì **MassTransit** chỉ tạo Activity và ghi trace vào header khi `ActivitySource "MassTransit"` **có listener**.
- **Đáp án đầy đủ:** Client → Gateway: ASP.NET Core tạo trace (hoặc đọc `traceparent`). Gateway → TicketHub: YARP gửi tiếp `traceparent`. TicketHub → cổng thanh toán: `HttpClient` tự gắn `traceparent`. TicketHub → RabbitMQ → Notification: MassTransit ghi `MT-Activity-Id` vào message (đi cùng message trong outbox), consumer tiếp tục trace — chỉ khi có listener; nối bằng `ActivitySource.AddActivityListener` cho nguồn `"MassTransit"` ở **cả bên gửi lẫn bên nhận** (#71: OpenTelemetry `AddSource("MassTransit")`).

**Câu hỏi 3:** `X-Correlation-Id` và TraceId khác nhau thế nào? Khi nào dùng cái nào?

- **Bạn trả lời:** `X-Correlation-Id` tự viết, chuẩn tự đặt, dùng trả client khi báo lỗi; TraceId do .NET, YARP… tự làm, chuẩn W3C Trace Context, dùng ghép log / trace.
- **Nhận xét:** đúng và đủ ba trục (ai làm, chuẩn, mục đích). Bổ sung: `X-Correlation-Id` hiện chỉ sống **trong TicketHub** (middleware riêng), không tự đi qua RabbitMQ; TraceId xuyên mọi service và công cụ tracing (#71) đọc được. Có thể trả TraceId cho client luôn (header `traceparent` / `X-Trace-Id`) để khách báo lỗi bằng đúng mã dùng tra log.

**Câu hỏi 4:** Log, trace, metrics khác nhau thế nào, mỗi cái trả lời câu hỏi gì? Span, trace, TraceId liên quan ra sao?

- **Bạn trả lời:** log — chuyện gì đã xảy ra, chi tiết; trace — một request đi qua đâu, mất bao lâu; metrics — hệ thống tổng thể thế nào theo thời gian.
- **Nhận xét:** đúng cả ba vai trò; chưa trả lời ý span / trace / TraceId.
- **Đáp án đầy đủ:** **log** = sự kiện rời rạc có ngữ cảnh ("chuyện gì, chi tiết ra sao" — lỗi, giá trị); **trace** = đường đi + thời gian của **một** request qua các service ("chậm / hỏng ở chặng nào"); **metrics** = con số gộp theo thời gian (số request / giây, p95 độ trễ, % lỗi, RAM — "hệ thống có ổn không, xu hướng ra sao"), rẻ, dùng để cảnh báo. Quan hệ: **span** = một đoạn việc (một request HTTP, một câu SQL, một lần gửi message) có thời điểm bắt đầu / kết thúc và `ParentSpanId`; **trace** = cây các span của cùng một request; **TraceId** = mã chung mọi span (và mọi dòng log) trong trace mang theo, truyền giữa service bằng header `traceparent` / header message. Ba thứ nối với nhau qua TraceId: metrics báo chậm → mở trace chậm → lọc log theo TraceId của trace đó.

**Câu hỏi 5:** OpenTelemetry gồm những phần nào (resource, instrumentation, exporter, sampler)? Vì sao dùng OTLP thay vì exporter riêng của một hãng? Vì sao `AddSource("MassTransit")` thay được listener của #70?

- **Bạn trả lời:** chuẩn mở; gồm resource, instrumentation, exporter.
- **Nhận xét:** đúng ba phần nêu ra nhưng chỉ kể tên; thiếu **sampler**, thiếu lý do chọn OTLP và lý do `AddSource` thay được listener.
- **Đáp án đầy đủ:** OpenTelemetry = chuẩn mở + SDK để thu trace / metrics / log, không gắn với hãng nào. **Resource**: span / metric này của ai (`service.name`, instance id) — đặt một lần mỗi process. **Instrumentation**: chỗ sinh dữ liệu — thư viện có sẵn (ASP.NET Core, HttpClient, runtime) hoặc nguồn `ActivitySource` / `Meter` của thư viện khác bật bằng `AddSource` / `AddMeter` (MassTransit, Npgsql, YARP). **Exporter**: gửi đi đâu — OTLP tới Aspire Dashboard. **Sampler**: giữ / bỏ span nào (TicketHub: `ParentBasedSampler(DropRootSpansSampler)` bỏ trace gốc của việc nền). **OTLP**: giao thức chuẩn mà mọi backend hiểu (Aspire, Jaeger, Grafana Tempo, Datadog, …) → đổi backend chỉ đổi `OTEL_EXPORTER_OTLP_ENDPOINT`, không sửa code; có thể đặt OpenTelemetry Collector ở giữa. **`AddSource("MassTransit")`**: `ActivitySource` chỉ tạo Activity khi có listener nghe nó; `AddSource` chính là đăng ký một listener (của OTel) cho nguồn đó → MassTransit tạo Activity, gắn `MT-Activity-Id` vào message như khi có listener #70 → listener tự viết thừa.

**Câu hỏi 6:** Liveness và readiness khác nhau thế nào, kiểm gì, hỏng thì orchestrator làm gì? `Degraded` trả mã gì và khi nào cần đổi?

- **Bạn trả lời:** nhờ Claude trả lời.
- **Đáp án đầy đủ:** **Liveness** (`/health/live`) hỏi "process còn sống, còn tự phục hồi được không" — chỉ kiểm bên trong process (không check nào, hoặc deadlock / hết bộ nhớ), **không** kiểm DB / broker; hỏng → orchestrator **khởi động lại** container. **Readiness** (`/health/ready`) hỏi "lúc này có nhận traffic được không" — kiểm phụ thuộc (DB, RabbitMQ…); hỏng → **ngừng gửi traffic** vào instance (rút khỏi Service / load balancer), không restart; hồi lại thì nhận traffic lại. Vì sao không cho liveness kiểm DB: DB chết thì mọi instance cùng fail liveness → bị restart hàng loạt, restart không làm DB sống lại, chỉ thêm tải lúc khởi động (đã thấy: DB tắt → live 200, ready 503). Ngoài ra K8s có **startup probe** cho app khởi động lâu (chạy migration, nạp cache) để liveness không giết nó sớm. **`Degraded`** mặc định trả **200** (`ResultStatusCodes`: Healthy / Degraded → 200, Unhealthy → 503) → probe chỉ nhìn mã HTTP coi là khỏe. Giữ 200 khi service vẫn phục vụ được phần chính (Notification mất RabbitMQ: API vẫn chạy, message chờ trong broker / outbox); đổi `ResultStatusCodes[HealthStatus.Degraded] = 503` khi trạng thái đó nghĩa là không nên nhận traffic — hoặc đăng ký check với `failureStatus: HealthStatus.Unhealthy` để chính check đó trả Unhealthy.

---

## 6. Các buổi trong mục

- [x] **Buổi 70:** ⭐ Log tập trung (Serilog + Seq) và correlation id xuyên nhiều service *(mục 2.A–D, 3.A–B, 4.A–D)*
- [x] **Buổi 71:** ⭐ OpenTelemetry: distributed tracing, metrics và health check cho từng service *(mục 2.E–J, 3.C–D, 4.E–L)*
