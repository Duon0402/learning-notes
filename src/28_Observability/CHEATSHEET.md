# Observability — Sổ tay tra cứu (Mục 28)

> **Dùng khi:** cần nhớ lại log / trace / metrics, tra cấu hình Serilog + OpenTelemetry + health check cho một service .NET, đọc một trace, ôn phỏng vấn.
> **Phiên bản:** .NET 10 · Serilog.AspNetCore 10.0.0 · Serilog.Sinks.Seq 9.1.0 · OpenTelemetry .NET 1.21.0 · Aspire Dashboard 13.6.5 · MassTransit 8.5.12.
> **Bài học đầy đủ + số đo thật:** [README.md](README.md) · **Code thật:** TicketHub — `ObservabilityExtensions.cs` của mỗi service (Gateway, `src/TicketHub.Api/Observability/`, Notification), `Program.cs`, `appsettings.json` (mục `Serilog`), `compose.yaml` (service `seq`, `aspire-dashboard`).

## Mục lục

- [0. Tra nhanh](#0-tra-nhanh)
- **Khái niệm**
  - [1. Observability và ba trụ: log, trace, metrics](#1-observability-và-ba-trụ-log-trace-metrics)
  - [2. Trace, span, TraceId, `traceparent`](#2-trace-span-traceid-traceparent)
  - [3. TraceId đi qua từng chặng](#3-traceid-đi-qua-từng-chặng)
  - [4. Log tập trung và structured logging](#4-log-tập-trung-và-structured-logging)
  - [5. OpenTelemetry: các thành phần, OTLP, Collector](#5-opentelemetry-các-thành-phần-otlp-collector)
  - [6. Sampling](#6-sampling)
  - [7. Metrics](#7-metrics)
  - [8. Health check: live, ready, startup](#8-health-check-live-ready-startup)
- **Thực hành**
  - [9. Serilog + Seq cho một service](#9-serilog--seq-cho-một-service)
  - [10. OpenTelemetry cho một service](#10-opentelemetry-cho-một-service)
  - [11. Span và metric tự viết](#11-span-và-metric-tự-viết)
  - [12. DropRootSpansSampler: lọc trace rác](#12-droprootspanssampler-lọc-trace-rác)
  - [13. Health endpoints của TicketHub](#13-health-endpoints-của-tickethub)
  - [14. Đọc một trace thanh toán](#14-đọc-một-trace-thanh-toán)
  - [15. Compose: Seq và Aspire Dashboard](#15-compose-seq-và-aspire-dashboard)
- **Tra cứu**
  - [16. Bảng cấu hình và mặc định](#16-bảng-cấu-hình-và-mặc-định)
  - [17. Lệnh hay dùng](#17-lệnh-hay-dùng)
  - [18. Bảng so sánh](#18-bảng-so-sánh)
  - [19. Bẫy hay gặp](#19-bẫy-hay-gặp)
  - [20. Câu hỏi phỏng vấn](#20-câu-hỏi-phỏng-vấn)
  - [21. Nguồn](#21-nguồn)

---

## 0. Tra nhanh

| Cần làm gì | Lệnh / API / cú pháp | Xem |
|---|---|---|
| Gom log mọi service về Seq | `AddSerilog(... ReadFrom.Configuration ...)` + sink `Seq` | [9](#9-serilog--seq-cho-một-service) |
| Một dòng log mỗi request | `app.UseSerilogRequestLogging()` | [9](#9-serilog--seq-cho-một-service) |
| Tìm mọi log của một request trong Seq | `@TraceId = '55f54809…'` | [4](#4-log-tập-trung-và-structured-logging) |
| Lọc log một service | `Application = 'Notification'` | [4](#4-log-tập-trung-và-structured-logging) |
| Đổi địa chỉ Seq trong compose | `Serilog__WriteTo__<chỉ số sink>__Args__serverUrl: http://seq:5341` | [9](#9-serilog--seq-cho-một-service) |
| Bật trace + metrics, gửi OTLP | `AddOpenTelemetry().ConfigureResource(...).WithTracing(...).WithMetrics(...)` | [10](#10-opentelemetry-cho-một-service) |
| Bật span của thư viện (MassTransit, Npgsql, YARP) | `.AddSource("MassTransit", "Npgsql", "Yarp.ReverseProxy")` | [10](#10-opentelemetry-cho-một-service) |
| Nối trace qua RabbitMQ | Có listener cho nguồn `MassTransit` (OTel `AddSource("MassTransit")`) ở **cả hai** bên | [3](#3-traceid-đi-qua-từng-chặng) |
| Đổi backend trace | Đổi `OTEL_EXPORTER_OTLP_ENDPOINT`, không sửa code | [5](#5-opentelemetry-các-thành-phần-otlp-collector) |
| Không trace `/health` | `AddAspNetCoreInstrumentation(o => o.Filter = ...)` | [6](#6-sampling) |
| Bỏ trace gốc của việc nền | `ParentBasedSampler(new DropRootSpansSampler([...]))` | [12](#12-droprootspanssampler-lọc-trace-rác) |
| Giữ 10% trace ở production | `ParentBasedSampler(new TraceIdRatioBasedSampler(0.1))` | [6](#6-sampling) |
| Tự tạo span / metric | `ActivitySource.StartActivity(...)` · `IMeterFactory` + `CreateCounter<long>` | [11](#11-span-và-metric-tự-viết) |
| Tách liveness / readiness | `/health/live` với `Predicate = _ => false`, `/health/ready` mọi check | [13](#13-health-endpoints-của-tickethub) |
| `Degraded` trả 503 | `ResultStatusCodes[HealthStatus.Degraded] = 503` | [8](#8-health-check-live-ready-startup) |
| Xem trace / metrics / log | Aspire Dashboard http://localhost:18888 · Seq http://localhost:8081 | [15](#15-compose-seq-và-aspire-dashboard) |

---

## 1. Observability và ba trụ: log, trace, metrics

**Là gì** — **Monitoring**: theo dõi chỉ số đã biết trước (CPU, % lỗi) và cảnh báo. **Observability**: từ dữ liệu hệ thống phát ra trả lời được cả câu hỏi **chưa lường trước** ("vì sao request này chậm"). Microservices cần vì một request đi qua nhiều service, log nằm rải ở nhiều container.

| | Trả lời câu hỏi | Ví dụ TicketHub | Xem ở |
|---|---|---|---|
| **Log** | Chuyện gì đã xảy ra, chi tiết | `Email for order … sent` | Seq (:8081) |
| **Trace** | Một request đi qua **đâu**, mỗi đoạn **mất bao lâu** | Thanh toán 657 ms, trong đó cổng thanh toán 174 ms; Notification nhận sau ~800 ms | Aspire Dashboard (:18888) |
| **Metrics** | Hệ thống **tổng thể** thế nào theo thời gian | Request / giây, p95 độ trễ, % lỗi, GC | Aspire Dashboard |

**Quy trình dùng cùng nhau** — metrics báo chậm / lỗi → mở **trace** chậm xem chặng nào → lọc **log** theo TraceId của trace đó.

**Nên đo gì (bộ chỉ số kinh điển)**

| Bộ | Gồm | Dùng cho |
|---|---|---|
| Golden signals (Google SRE) | Latency, Traffic, Errors, Saturation | Mọi service hướng người dùng |
| RED | Rate, Errors, Duration | Service xử lý request (API, consumer) |
| USE | Utilization, Saturation, Errors | Tài nguyên (CPU, RAM, pool kết nối) |

**Lưu ý** — Log đắt nhất khi lưu nhiều, metrics rẻ nhất (con số gộp) nên dùng để cảnh báo; trace nằm giữa và thường được lấy mẫu.

→ README [2.A](README.md#a-vì-sao-cần-log-tập-trung-buổi-70), [2.E](README.md#e-log-trace-metrics-buổi-71)

## 2. Trace, span, TraceId, `traceparent`

**Là gì**
- **Span**: một đoạn việc (request HTTP, câu SQL, gửi / nhận message) — có bắt đầu, kết thúc, `SpanId`, `ParentSpanId`, thuộc tính (tag), trạng thái.
- **Trace**: cây các span của **một** request, chung **TraceId**. Span không có cha = span **gốc** (root).
- **W3C Trace Context**: chuẩn header để truyền TraceId giữa các service.

**Cú pháp**

```text
traceparent: 00-55f54809849c29292baab2184d0bc377-85073a5853f045df-01
             │  └────────── TraceId (32 hex) ──────┘ └─ SpanId ─┘ └ cờ (01 = sampled)
             version                                  (16 hex)
```

- `tracestate`: header phụ, thông tin riêng của từng hãng tracing.
- `baggage`: header W3C riêng để mang cặp key-value nghiệp vụ theo request (ví dụ `tenant=a`); đi cùng request nhưng **không** tự gắn vào span.

**Trong .NET**

| Khái niệm OpenTelemetry | Kiểu .NET |
|---|---|
| Tracer | `ActivitySource` |
| Span | `Activity` |
| Span đang chạy | `Activity.Current` |
| Meter / Instrument | `System.Diagnostics.Metrics.Meter`, `Counter<T>`, `Histogram<T>`… |

Serilog.AspNetCore 10 tự gắn `TraceId` / `SpanId` của `Activity.Current` vào mọi log → log và trace nối với nhau bằng TraceId.

**Lưu ý** — TraceId giữ nguyên suốt trace, SpanId đổi ở mỗi đoạn. Có thể trả TraceId cho client (header `traceparent` / `X-Trace-Id`) để khách báo lỗi bằng đúng mã dùng tra log.

→ README [2.B](README.md#b-traceid-và-traceparent-buổi-70)

## 3. TraceId đi qua từng chặng

**Là gì** — Chặng HTTP tự truyền; chặng message chỉ truyền khi MassTransit tạo `Activity`, mà `ActivitySource` chỉ tạo `Activity` khi **có listener** nghe nguồn đó.

| Chặng | Cơ chế | Tự động? |
|---|---|---|
| Client → Gateway | ASP.NET Core đọc `traceparent` (không có → tạo trace mới) | Có |
| Gateway → TicketHub | YARP / HttpClient gắn `traceparent` vào request đi | Có |
| TicketHub → cổng thanh toán | `HttpClient` gắn `traceparent` | Có |
| TicketHub → outbox → RabbitMQ | MassTransit ghi header `MT-Activity-Id` (dạng `traceparent`) vào message — **cả trong `booking.outbox_message.headers`** | **Chỉ khi nguồn `MassTransit` có listener** |
| RabbitMQ → Notification | MassTransit đọc `MT-Activity-Id`, tạo span con | Như trên, ở bên nhận |

**Sơ đồ**

```mermaid
sequenceDiagram
    participant C as Client
    participant G as Gateway
    participant A as TicketHub
    participant O as outbox_message
    participant N as Notification
    C->>G: POST /pay
    G->>A: traceparent: 00-55f5…
    A->>O: INSERT … headers {MT-Activity-Id: 00-55f5…}
    O-->>N: dịch vụ nền gửi (có thể muộn) — vẫn MT-Activity-Id
    Note over G,N: mọi span / log mang TraceId 55f5…
```

**Cú pháp** — #70 nối chặng RabbitMQ bằng listener tự viết, đặt đầu `Program.cs` của **cả** bên gửi (TicketHub) và bên nhận (Notification):

```csharp
ActivitySource.AddActivityListener(new ActivityListener
{
    ShouldListenTo = source => source.Name == "MassTransit",
    Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData
});
```

#71: `AddSource("MassTransit")` của OpenTelemetry **chính là** một listener cho nguồn đó → bỏ đoạn trên, trace vẫn đủ ba service.

**Ví dụ (đo thật)**

| Lúc | Kết quả |
|---|---|
| Chưa có listener | Message trong queue: header AMQP chỉ `x-dotnet-pub-seq-no`, envelope `"headers": {}`; log Notification có `@TraceId` **trống**; lọc TraceId ra TicketHub 16 + Gateway 3 |
| Có listener | Cùng TraceId: TicketHub 16 + Gateway 3 + **Notification 2** (một lần khác: 22 sự kiện) |
| RabbitMQ tắt, outbox giữ message | `outbox_message.headers` = `{"MT-Activity-Id": "00-3db9bd4f…-85073a58…-00"}`; bật lại → email gửi **9,5 giây** sau, log vẫn TraceId `3db9bd4f…` |
| Bỏ listener #70, dùng OTel | Trace 18 span đủ 3 service; Seq lọc TraceId → 21 log của cả ba service |

**Lưu ý** — Không phải RabbitMQ "không hỗ trợ trace": message có header, chỉ là không ai ghi vào. Thiếu listener thì chuỗi đứt **lặng lẽ**, không báo lỗi.

→ README [2.C](README.md#c-chặng-rabbitmq--masstransit-cần-người-nghe-buổi-70), [3.B](README.md#b-các-bước-buổi-70)

## 4. Log tập trung và structured logging

**Là gì**
- **Log tập trung**: mọi service gửi log về **một kho** (TicketHub: Seq) thay vì mỗi container một nơi; container bị xóa thì log vẫn còn.
- **Structured logging**: log là sự kiện có **thuộc tính có tên** (`Application`, `TraceId`, `OrderId`), không chỉ là chuỗi → lọc như truy vấn.

**Cú pháp**

```csharp
logger.LogInformation("Email for order {OrderId} sent", orderId);   // OrderId thành thuộc tính
// Sai: logger.LogInformation($"Email for order {orderId} sent");   // chỉ còn chuỗi, mất thuộc tính
using (LogContext.PushProperty("UserId", userId)) { ... }           // Serilog: gắn thuộc tính cho mọi log trong khối (cần Enrich.FromLogContext)
```

**Ví dụ** — truy vấn Seq:

| Việc | Truy vấn |
|---|---|
| Một request qua mọi service | `@TraceId = '55f54809…'` |
| Một service | `Application = 'Notification'` |
| Kết hợp | `@TraceId = '…' and Application = 'Notification'` |

**Mỗi dòng log cần** — `Application` (service nào), `TraceId` / `SpanId` (request nào, đoạn nào), mức log, thời gian, thuộc tính nghiệp vụ (`OrderId`, `UserId`).

**Lưu ý**
- Một lần thanh toán ra hơn 20 dòng vì EF (mỗi câu SQL), `HttpClient`, Polly (`Execution attempt`) ở mức `Information` → `MinimumLevel.Override` cho namespace ồn.
- Không log mật khẩu, token, số thẻ; log là dữ liệu sẽ được nhiều người đọc.

→ README [2.A](README.md#a-vì-sao-cần-log-tập-trung-buổi-70), [2.D](README.md#d-cấu-hình-serilog-cho-một-service-buổi-70)

## 5. OpenTelemetry: các thành phần, OTLP, Collector

**Là gì** — Chuẩn mở (CNCF) gồm API + SDK + giao thức **OTLP** để sinh và gửi trace / metrics / log, không phụ thuộc hãng. Đổi công cụ xem (Aspire Dashboard, Jaeger, Grafana Tempo, Azure Monitor, Datadog…) chỉ đổi địa chỉ exporter.

**Sơ đồ**

```mermaid
flowchart LR
    subgraph S[Mỗi service]
        I[Instrumentation<br/>ASP.NET Core · HttpClient · runtime<br/>AddSource / AddMeter] --> SA[Sampler<br/>giữ / bỏ span]
        SA --> P[Processor<br/>gom lô]
        P --> E[Exporter OTLP]
        R[Resource<br/>service.name] -.gắn vào mọi span / số đo.-> E
    end
    E -->|OTLP :4317 / :18889| D[Aspire Dashboard<br/>UI :18888]
    E -.đổi endpoint.-> COL[OpenTelemetry Collector] -.-> J[Jaeger / Tempo / Prometheus / Datadog…]
```

| Phần | Vai trò | TicketHub |
|---|---|---|
| **Resource** | Dữ liệu của ai (`service.name`, instance) — một lần mỗi process | `AddService("gateway" / "tickethub-api" / "notification")` |
| **Instrumentation** | Chỗ sinh span / số đo | ASP.NET Core, HttpClient, runtime; `AddSource("MassTransit", "Npgsql", "Yarp.ReverseProxy")`, `AddMeter("MassTransit")` |
| **Sampler** | Giữ / bỏ span nào | `ParentBasedSampler(DropRootSpansSampler)` |
| **Processor** | Gom lô trước khi gửi (mặc định batch) | mặc định |
| **Exporter** | Gửi đi đâu | `AddOtlpExporter()` đọc `OTEL_EXPORTER_OTLP_ENDPOINT` |

**OTLP** — gRPC cổng **4317** (mặc định của .NET exporter), HTTP/protobuf cổng **4318**. Không đặt endpoint → `localhost:4317`.

**Collector** — process riêng đứng giữa service và backend: `receivers` (nhận OTLP) → `processors` (batch, lọc, tail sampling, xóa dữ liệu nhạy cảm) → `exporters` (một hoặc nhiều backend). Service chỉ biết địa chỉ Collector. TicketHub chưa dùng (gửi thẳng Aspire Dashboard).

**Lưu ý**
- Npgsql 10 tự phát span SQL qua nguồn `Npgsql` → chỉ cần `AddSource("Npgsql")` (hoặc package `Npgsql.OpenTelemetry`).
- Log cũng đi được qua OTLP (`builder.Logging.AddOpenTelemetry(...)`); TicketHub giữ log ở Serilog → Seq, trace + metrics ở OTel.

→ README [2.F](README.md#f-opentelemetry-buổi-71)

## 6. Sampling

**Là gì** — Quyết định giữ / bỏ trace nào, để giảm chi phí lưu trữ và để trace thật không chìm trong rác.

| Kiểu | Quyết định lúc | Ở đâu | Ưu / nhược |
|---|---|---|---|
| **Head sampling** | Khi tạo span gốc | SDK (`Sampler`) | Rẻ, đơn giản; không biết trước trace có lỗi / chậm không |
| **Tail sampling** | Khi trace đã xong | Collector (`tail_sampling` processor) | Giữ được mọi trace lỗi / chậm; tốn bộ nhớ, phải gom đủ span |

| Sampler (.NET) | Hành vi |
|---|---|
| `AlwaysOnSampler` | Giữ hết |
| `AlwaysOffSampler` | Bỏ hết |
| `TraceIdRatioBasedSampler(0.1)` | Giữ ~10% theo TraceId (mọi service cùng quyết định cho cùng TraceId) |
| `ParentBasedSampler(root)` | Có cha → theo quyết định của cha (cờ `sampled`); không cha → hỏi `root` |
| Mặc định của SDK | `ParentBasedSampler(AlwaysOnSampler)` |

**Cách lọc rác**

| Cách | Dùng khi |
|---|---|
| `AddAspNetCoreInstrumentation(o => o.Filter = …)` | Bỏ request đến theo đường dẫn (`/health`) |
| Sampler theo tên span gốc | Bỏ việc nền (job, health check chủ động) |
| `ParentBased` + `TraceIdRatioBasedSampler(0.1)` | Production: giữ 10% trace, cả trace cùng giữ / cùng bỏ |

**Ví dụ (đo thật)** — Hangfire quét DB và YARP health check (5 giây / lần) sinh trace gốc riêng: **87** trace gốc `postgresql`, ~**140** trace / phút ở Api, ~**13** ở Gateway. Lọc đủ tiền tố → **0** trace nền; chi tiết ở [12](#12-droprootspanssampler-lọc-trace-rác).

→ README [2.H](README.md#h-trace-rác-và-sampler-buổi-71)

## 7. Metrics

**Là gì** — Con số gộp theo thời gian, có thuộc tính (dimension) như `http.route`, `http.response.status_code`. Rẻ để lưu, dùng để vẽ biểu đồ và cảnh báo.

| Instrument (.NET) | Dùng cho | Ví dụ |
|---|---|---|
| `Counter<T>` | Chỉ tăng | Số đơn đã thanh toán |
| `UpDownCounter<T>` | Tăng / giảm | Số kết nối đang mở |
| `Histogram<T>` | Phân bố giá trị → p50 / p95 / p99 | Thời gian xử lý request |
| `ObservableGauge<T>` / `Gauge<T>` | Giá trị tại một thời điểm | Độ dài hàng đợi |

**Số đo có sẵn** — `http.server.request.duration` (ASP.NET Core), `http.client.request.duration` (HttpClient), GC / thread pool (runtime), MassTransit (message nhận / lỗi).

**Xuất theo chu kỳ** — trace gửi gần như ngay (gom lô vài giây); **metrics gom và xuất mỗi 60 giây** (mặc định). Đo thật: phút đầu chỉ `notification` có metrics, sau ~60 giây đủ cả ba service.

**Lưu ý**
- Xem p95 / p99 thay vì trung bình: trung bình che mất số ít request rất chậm.
- Không gắn thuộc tính nhiều giá trị (orderId, userId) vào metric → bùng số chuỗi (high cardinality). Thứ đó để ở trace / log.

→ README [2.I](README.md#i-metrics-xuất-theo-chu-kỳ-buổi-71)

## 8. Health check: live, ready, startup

**Là gì**

| | Liveness (`/health/live`) | Readiness (`/health/ready`) | Startup (K8s) |
|---|---|---|---|
| Hỏi | Process còn sống không? | Nhận traffic được không? | Đã khởi động xong chưa? |
| Kiểm | Không gì bên ngoài (`Predicate = _ => false`) | DB (`AddDbContextCheck`), RabbitMQ (`masstransit-bus`, MassTransit tự thêm) | Như liveness, cho app khởi động lâu |
| Hỏng → orchestrator | **Khởi động lại** container | **Ngừng gửi traffic**, không restart | Chưa xong thì liveness / readiness chưa chạy |
| DB tắt (đo thật) | **200** `Healthy` | **503** | — |

**Sơ đồ**

```mermaid
flowchart LR
    O[Orchestrator / LB] -->|liveness| L["/health/live"]
    O -->|readiness| R["/health/ready"]
    L -- fail --> RS[Restart container]
    R -- fail --> NT[Rút khỏi load balancer]
    R --> DB[(DB)]
    R --> MQ[(RabbitMQ)]
```

**Trạng thái và mã HTTP mặc định** (`HealthCheckOptions.ResultStatusCodes`)

| Trạng thái | Mã mặc định | Ví dụ (đo thật) |
|---|---|---|
| `Healthy` | 200 | Bình thường |
| `Degraded` | **200** | RabbitMQ tắt → Notification `masstransit-bus: Degraded Endpoints: order-confirmed` |
| `Unhealthy` | 503 | DB tắt |

**Cú pháp** — muốn `Degraded` → 503:

```csharp
new HealthCheckOptions
{
    ResultStatusCodes =
    {
        [HealthStatus.Healthy] = StatusCodes.Status200OK,
        [HealthStatus.Degraded] = StatusCodes.Status503ServiceUnavailable,
        [HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable
    }
};
// hoặc đăng ký check với failureStatus: HealthStatus.Unhealthy
```

**Lưu ý**
- Không kiểm DB ở liveness: DB chập chờn → **mọi** instance fail cùng lúc → restart hàng loạt, DB vẫn hỏng, còn thêm tải lúc khởi động.
- Giữ `Degraded` = 200 khi service vẫn phục vụ phần chính (Notification mất RabbitMQ: message chờ trong broker / outbox); đổi sang 503 khi Degraded nghĩa là không nên nhận traffic.
- Chọn check bằng tag: `AddCheck<T>("x", tags: ["ready"])` + `Predicate = r => r.Tags.Contains("ready")`.

→ README [2.J](README.md#j-health-check-live-và-ready-buổi-71)

---

## 9. Serilog + Seq cho một service

```csharp
using Serilog;

builder.Services.AddSerilog((services, logger) => logger
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services));
var app = builder.Build();
app.UseSerilogRequestLogging();   // một dòng mỗi request: HTTP POST /api/... responded 200 in X ms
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

| Service | `WriteTo` | Biến compose đổi địa chỉ Seq |
|---|---|---|
| Gateway, Notification | Console, Seq | `Serilog__WriteTo__1__Args__serverUrl: http://seq:5341` |
| TicketHub.Api | Console, File, Seq | `Serilog__WriteTo__2__Args__serverUrl: http://seq:5341` |

- Chỉ số = **vị trí** sink trong mảng `WriteTo`. Sai chỉ số → ghi đè nhầm sink, Seq vẫn trỏ `localhost:5341` trong container.
- Package: `Serilog.AspNetCore`, `Serilog.Sinks.Seq`.

→ README [2.D](README.md#d-cấu-hình-serilog-cho-một-service-buổi-70)

## 10. OpenTelemetry cho một service

Package: `OpenTelemetry.Extensions.Hosting`, `OpenTelemetry.Exporter.OpenTelemetryProtocol`, `OpenTelemetry.Instrumentation.AspNetCore`, `.Http`, `.Runtime` (1.21.0).

```csharp
public static IServiceCollection AddTelemetry(this IServiceCollection services, string serviceName,
    string[] activitySources, string[] meters, string[]? dropRootSpans = null)
{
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
    return services;
}
```

Mỗi service gọi **một lần**, trong `Program.cs` **của chính nó**:

```csharp
builder.Services.AddTelemetry("tickethub-api", ["MassTransit", "Npgsql"], ["MassTransit"], ["postgresql", "CONNECT"]);   // TicketHub.Api
builder.Services.AddTelemetry("notification", ["MassTransit", "Npgsql"], ["MassTransit"]);                              // Notification
builder.Services.AddTelemetry("gateway", ["Yarp.ReverseProxy"], [], ["proxy.cluster_health_checks"]);                  // Gateway
```

**Log qua OTLP** (TicketHub không dùng, để tham khảo):

```csharp
builder.Logging.AddOpenTelemetry(logging =>
{
    logging.IncludeFormattedMessage = true;
    logging.IncludeScopes = true;
    logging.AddOtlpExporter();
});
```

**Lưu ý**
- Thứ tự các lệnh trong `WithTracing` không quan trọng — builder chỉ ghi nhận, áp dụng khi dựng `TracerProvider` (`SetSampler` đặt sau `AddOtlpExporter` vẫn chạy).
- Gọi `AddTelemetry` của nhiều service trong một `Program.cs`: `ConfigureResource` cộng dồn, `AddService` gọi sau cùng thắng → đo thật: Api hiện dưới tên **`gateway`** (292 span `postgresql` của Hangfire "thuộc gateway"), còn Gateway / Notification không có OTel.
- `UseOtlpExporter()` (trên `AddOpenTelemetry()`) bật OTLP cho cả log, metrics, trace một lần; **không** trộn với `AddOtlpExporter()` theo từng signal (ném `NotSupportedException`).

→ README [2.F](README.md#f-opentelemetry-buổi-71), [3.D](README.md#d-các-bước-buổi-71)

## 11. Span và metric tự viết

Mẫu tham khảo, chưa có trong TicketHub. Tên nguồn phải được đăng ký bằng `AddSource` / `AddMeter`, không thì không có listener → không sinh dữ liệu.

```csharp
// Span: ActivitySource là static, sống suốt app
private static readonly ActivitySource Source = new("TicketHub.Orders");

using var activity = Source.StartActivity("ReserveSeats");   // null nếu không ai nghe / bị sampler bỏ
activity?.SetTag("order.id", orderId);
try
{
    await ReserveAsync(orderId, ct);
}
catch (Exception ex)
{
    activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
    activity?.AddException(ex);   // .NET 9+
    throw;
}
```

```csharp
// Metric: tạo Meter qua IMeterFactory (DI), đăng ký class là singleton
public class OrderMetrics
{
    private readonly Counter<long> _paid;

    public OrderMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create("TicketHub.Orders");
        _paid = meter.CreateCounter<long>("tickethub.orders.paid", unit: "{order}");
    }

    public void Paid(string eventType) => _paid.Add(1, new KeyValuePair<string, object?>("event.type", eventType));
}
// Đăng ký: .AddSource("TicketHub.Orders") trong WithTracing, .AddMeter("TicketHub.Orders") trong WithMetrics
```

**Lưu ý** — Luôn dùng `activity?.` vì `StartActivity` trả `null` khi không ai nghe. Thuộc tính metric chỉ dùng giá trị ít (loại vé, trạng thái), không dùng id.

## 12. DropRootSpansSampler: lọc trace rác

**Sơ đồ**

```mermaid
flowchart TD
    S[Span mới] --> P{Có span cha?}
    P -- Có --> F[Theo quyết định của cha<br/>SQL trong request → giữ]
    P -- Không, span GỐC --> D{Tên bắt đầu bằng tiền tố<br/>trong dropRootSpans?}
    D -- Có --> X[Drop]
    D -- Không --> K[RecordAndSample]
```

```csharp
// Bỏ trace GỐC có tên bắt đầu bằng tiền tố; span con đi theo cha nhờ ParentBasedSampler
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

**Ví dụ (đo thật)**

| Cấu hình | Kết quả |
|---|---|
| Chưa lọc | 87 trace gốc `postgresql` (Hangfire) + `proxy.cluster_health_checks` (YARP); ~140 trace / phút ở Api, ~13 ở Gateway |
| Chỉ `"postgresql"` | Còn 23 trace gốc `CONNECT tickethub` (Npgsql mở kết nối) + 8 `proxy.cluster_health_checks` |
| Api `["postgresql", "CONNECT"]` + Gateway `["proxy.cluster_health_checks"]` | 2 phút chạy → **0** trace nền; luồng 5 request → đúng **5 trace** |
| SQL trong request | **Vẫn giữ**: 2 / 3 / 3 / 5 / 8 span `postgresql` mỗi trace (thanh toán 7) |

→ README [2.H](README.md#h-trace-rác-và-sampler-buổi-71), [3.D](README.md#d-các-bước-buổi-71)

## 13. Health endpoints của TicketHub

```csharp
builder.Services.AddHealthChecks()
    .AddDbContextCheck<NotificationDbContext>("notification-db");   // masstransit-bus do AddMassTransit tự đăng ký

var live = app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false, ResponseWriter = WriteJson });
var ready = app.MapHealthChecks("/health/ready", new HealthCheckOptions { ResponseWriter = WriteJson });
var legacy = app.MapHealthChecks("/health");   // compose healthcheck vẫn gọi
if (allowAnonymous)   // TicketHub có fallback policy (#61)
{
    live.AllowAnonymous();
    ready.AllowAnonymous();
    legacy.AllowAnonymous();
}
```

- `AddDbContextCheck` cần package `Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore`.
- `ResponseWriter` trả JSON để biết **check nào** hỏng:

```json
{"status":"Healthy","totalMs":15.4,"checks":{"masstransit-bus":{"status":"Healthy","ms":0.1,"description":"Ready"},
 "events-db":{"status":"Healthy","ms":2.4},"booking-db":{…},"payment-db":{…}}}
```

| Service | Check ở `/health/ready` (đo thật) |
|---|---|
| TicketHub.Api | `masstransit-bus`, `events-db`, `booking-db`, `payment-db` |
| Notification | `masstransit-bus`, `notification-db` |
| Gateway | `checks: {}` (chỉ là proxy) |

→ README [2.J](README.md#j-health-check-live-và-ready-buổi-71), [3.D](README.md#d-các-bước-buổi-71)

## 14. Đọc một trace thanh toán

Thanh toán qua gateway (đo thật, 18 span, 3 service, tổng ~790 ms):

```text
 bắt đầu  dài     service        span
   0.0 ms  657 ms  gateway        POST /api/{**rest}                      (ASP.NET Core)
   0.5 ms  656 ms  gateway        proxy.forwarder                         (YARP)
   0.8 ms  656 ms  gateway        POST                                    (HttpClient → api:8080)
   1.3 ms  656 ms  tickethub-api  POST /api/orders/{id:guid}/pay
  22.8 ms    8 ms  tickethub-api  postgresql                              (Npgsql, ×7 trong request)
  96.3 ms  174 ms  tickethub-api  POST                                    (HttpClient → cổng thanh toán, Polly)
 433.9 ms  131 ms  tickethub-api  outbox send                             (ghi outbox TRONG request)
 723.3 ms  104 ms  tickethub-api  outbox process                          (dịch vụ nền, SAU khi trả 200)
 756.2 ms   64 ms  tickethub-api  TicketHub.Contracts:OrderConfirmedEvent send
 824.3 ms  369 ms  notification   order-confirmed receive
 913.5 ms  273 ms  notification   order-confirmed process
 968.5 ms    7 ms  notification   postgresql                              (email_log)
```

**Cách đọc**
- Span dài nhất (ngoài span request) = chỗ cần tối ưu: HttpClient tới cổng thanh toán 174 ms.
- Notification bắt đầu ở 824 ms, **sau** khi request (0,8 → 657 ms) đã trả: outbox gửi bằng dịch vụ nền, cùng TraceId nhưng khách không phải chờ.
- Nhiều span SQL giống nhau nối tiếp trong một request → nghi N+1.

→ README [2.G](README.md#g-một-trace-thanh-toán-đã-thử-buổi-71)

## 15. Compose: Seq và Aspire Dashboard

```yaml
seq:
  image: datalust/seq:latest
  ports:
    - "8081:80"       # giao diện
    - "5341:5341"     # nhận log
  environment:
    ACCEPT_EULA: "Y"
    SEQ_FIRSTRUN_NOAUTHENTICATION: "true"   # chỉ máy dev

aspire-dashboard:
  image: mcr.microsoft.com/dotnet/aspire-dashboard:13.6.5
  ports:
    - "18888:18888"   # giao diện
    - "4317:18889"    # OTLP gRPC cho service chạy bằng dotnet run trên máy
  environment:
    DOTNET_DASHBOARD_UNSECURED_ALLOW_ANONYMOUS: "true"   # chỉ máy dev

api:
  environment:
    Serilog__WriteTo__2__Args__serverUrl: http://seq:5341
    OTEL_EXPORTER_OTLP_ENDPOINT: http://aspire-dashboard:18889
```

**Lưu ý**
- Aspire Dashboard trong container: UI `18888`, OTLP gRPC `18889`, OTLP HTTP `18890` (docs map ra host `4317` / `4318`).
- Không cho anonymous thì dashboard đòi token đăng nhập, in trong log container (tìm `login?t=`). Docs hiện tại dùng tiền tố `ASPIRE_DASHBOARD_` (`ASPIRE_DASHBOARD_UNSECURED_ALLOW_ANONYMOUS`); lab với image 13.6.5 dùng `DOTNET_DASHBOARD_…`.
- Dashboard giữ telemetry **trong bộ nhớ**, tắt là mất; có giới hạn số log / trace (mặc định 100 000 mỗi loại). Chỉ để dev, production dùng backend có lưu trữ.

→ README [3.C](README.md#c-đã-tạo-sẵn-buổi-71)

---

## 16. Bảng cấu hình và mặc định

**OpenTelemetry .NET (biến môi trường)**

| Biến | Mặc định | Ghi chú |
|---|---|---|
| `OTEL_EXPORTER_OTLP_ENDPOINT` | `http://localhost:4317` (gRPC) · `:4318` (HTTP) | TicketHub compose: `http://aspire-dashboard:18889` |
| `OTEL_EXPORTER_OTLP_PROTOCOL` | `grpc` | hoặc `http/protobuf` |
| `OTEL_EXPORTER_OTLP_HEADERS` | — | API key của backend (`key=value`) |
| `OTEL_SERVICE_NAME` | — | Thay cho `AddService(...)` |
| `OTEL_RESOURCE_ATTRIBUTES` | — | `deployment.environment=dev,...` |
| `OTEL_METRIC_EXPORT_INTERVAL` | 60000 ms | Chu kỳ xuất metrics |
| `OTEL_BSP_SCHEDULE_DELAY` | 5000 ms | Chu kỳ gửi lô span |
| `OTEL_BSP_MAX_QUEUE_SIZE` / `OTEL_BSP_MAX_EXPORT_BATCH_SIZE` | 2048 / 512 | Hàng đợi đầy → span bị bỏ |

**Cổng**

| Thành phần | Cổng | Dùng |
|---|---|---|
| Aspire Dashboard | 18888 · 18889 · 18890 | UI · OTLP gRPC · OTLP HTTP |
| OTLP chuẩn | 4317 · 4318 | gRPC · HTTP |
| Seq (TicketHub) | 8081 → 80 · 5341 | UI · nhận log |

**Health check**

| Cấu hình | Mặc định | Ghi chú |
|---|---|---|
| `HealthCheckOptions.Predicate` | mọi check | `_ => false` = không check nào (liveness) |
| `ResultStatusCodes` | Healthy 200 · Degraded 200 · Unhealthy 503 | |
| `AddCheck(..., failureStatus:)` | `Unhealthy` | Check hỏng trả trạng thái này |
| `ResponseWriter` | text `Healthy` / `Unhealthy` | Tự viết JSON hoặc `UIResponseWriter` (AspNetCore.HealthChecks.UI.Client) |

**Mức log**

| Microsoft.Extensions.Logging | Serilog |
|---|---|
| Trace | Verbose |
| Debug | Debug |
| Information | Information |
| Warning | Warning |
| Error | Error |
| Critical | Fatal |

## 17. Lệnh hay dùng

```powershell
docker compose up -d --build                                     # build lại sau khi sửa code
docker compose exec gateway wget -qO- http://api:8080/health/ready
Invoke-RestMethod http://localhost:5300/health/ready             # Notification
# DB tắt: live 200, ready 503
docker compose stop db; docker compose exec gateway wget -S -qO- http://api:8080/health/live; docker compose exec gateway wget -S -qO- http://api:8080/health/ready; docker compose start db
# RabbitMQ tắt: Notification ready 200 nhưng Degraded
docker compose stop rabbitmq; Invoke-WebRequest http://localhost:5300/health/ready -UseBasicParsing | Select-Object StatusCode, Content; docker compose start rabbitmq
# Xem trace context nằm trong outbox
docker compose exec db psql -U postgres -d tickethub -c "select headers from booking.outbox_message"
# Dashboard: http://localhost:18888 (Traces, Metrics, Structured) · Seq: http://localhost:8081 · RabbitMQ: http://localhost:15672
```

## 18. Bảng so sánh

**`X-Correlation-Id` hay TraceId**

| | `X-Correlation-Id` (#35–36) | TraceId W3C |
|---|---|---|
| Tạo / chuyển tiếp | Middleware tự viết, mỗi kênh tự chuyển | .NET, YARP, HttpClient, MassTransit tự làm |
| Phạm vi | Chỉ trong TicketHub | Xuyên mọi service, kể cả qua RabbitMQ |
| Chuẩn | Tự đặt | W3C Trace Context — công cụ tracing hiểu |
| Dùng cho | Trả client làm "mã yêu cầu" | Ghép log / trace giữa các service |

**Công cụ xem**

| Công cụ | Loại dữ liệu | Ghi chú |
|---|---|---|
| Seq | Log có cấu trúc | TicketHub dùng cho log |
| Aspire Dashboard | Trace, metrics, log (OTLP) | Dev, lưu trong bộ nhớ |
| Jaeger / Grafana Tempo / Zipkin | Trace | Mã nguồn mở |
| Prometheus + Grafana | Metrics | Prometheus kéo (scrape) số đo |
| Elasticsearch / Loki | Log | ELK / Grafana stack |
| Azure Monitor / Datadog / New Relic | Cả ba | Dịch vụ trả phí, nhận OTLP |

## 19. Bẫy hay gặp

| Triệu chứng | Nguyên nhân | Cách sửa | README |
|---|---|---|---|
| Log Notification `@TraceId` trống, trace dừng ở TicketHub | Nguồn `MassTransit` không có listener → không Activity, message không mang trace | Listener hoặc `AddSource("MassTransit")` ở cả bên gửi và bên nhận | [4.A](README.md#a-masstransit-không-có-listener-buổi-70) |
| Seq trống với service chạy trong container | Ghi đè sink Seq sai chỉ số → vẫn trỏ `localhost:5341` | Đếm đúng vị trí sink trong `WriteTo` | [4.B](README.md#b-ghi-đè-sink-seq-sai-chỉ-số-buổi-70) |
| Tìm theo mã thì không thấy log service khác | Nhầm `X-Correlation-Id` với TraceId | Tìm xuyên service bằng TraceId | [4.C](README.md#c-nhầm-x-correlation-id-với-traceid-buổi-70) |
| Một request ra hơn 20 dòng log | EF, HttpClient, Polly ở mức `Information` | `MinimumLevel.Override` cho namespace ồn | [4.D](README.md#d-log-quá-nhiều-buổi-70) |
| Trace thật chìm trong hàng trăm trace SQL / health | Việc nền sinh trace gốc | Sampler theo tên span gốc, `Filter` của ASP.NET Core | [4.E](README.md#e-không-lọc-trace-của-việc-nền-buổi-71) |
| Mọi instance restart liên tục khi DB chập chờn | Liveness kiểm DB | Phụ thuộc bên ngoài để ở readiness | [4.F](README.md#f-liveness-kiểm-cả-db-buổi-71) |
| Load balancer vẫn gửi traffic khi RabbitMQ chết | `Degraded` mặc định trả 200 | Đổi `ResultStatusCodes` nếu Degraded nghĩa là không nhận traffic | [4.G](README.md#g-degraded--200-buổi-71) |
| Health 401 → unhealthy | Fallback policy, quên `AllowAnonymous` | `.AllowAnonymous()` cho endpoint health | [4.H](README.md#h-quên-allowanonymous-cho-endpoint-health-mới-buổi-71) |
| Dashboard chưa có metrics | Metrics xuất mỗi 60 giây | Đợi một chu kỳ | [4.I](README.md#i-tưởng-metrics-bị-hỏng-vì-chưa-thấy-buổi-71) |
| Đầy trace `GET /health` | Healthcheck compose gọi 5–10 giây / lần | `AddAspNetCoreInstrumentation(o => o.Filter = …)` | [4.J](README.md#j-trace-endpoint-health-buổi-71) |
| Api hiện tên `gateway`, Gateway / Notification không có trace | Gọi `AddTelemetry` của ba service trong một `Program.cs` | Mỗi service một lời gọi, trong `Program.cs` của nó | [4.K](README.md#k-gọi-addtelemetry-của-nhiều-service-trong-cùng-một-programcs-buổi-71) |
| `api` unhealthy, `gateway` không lên | Bỏ mất `/health` mà compose healthcheck vẫn gọi → 404 | Giữ `/health` hoặc đổi healthcheck sang `/health/ready` | [4.L](README.md#l-bỏ-mất-health-khi-thêm-live--ready-buổi-71) |
| Span tự viết không xuất hiện | Tên `ActivitySource` / `Meter` chưa `AddSource` / `AddMeter` | Đăng ký đúng tên | — |
| Backend metrics phình, chậm | Gắn id (orderId, userId) làm thuộc tính metric | Chỉ dùng thuộc tính ít giá trị | — |
| `NotSupportedException` khi khởi động | Trộn `UseOtlpExporter()` với `AddOtlpExporter()` | Chọn một cách | — |

## 20. Câu hỏi phỏng vấn

1. **Observability là gì, khác monitoring thế nào?** Monitoring theo dõi chỉ số biết trước và cảnh báo; observability dùng log / trace / metrics trả lời cả câu hỏi chưa lường trước. Microservices thiếu nó là không debug được. → [1](#1-observability-và-ba-trụ-log-trace-metrics)
2. **Ba trụ khác nhau và dùng cùng nhau thế nào?** Log: chuyện gì, chi tiết. Trace: đi qua đâu, mỗi đoạn bao lâu. Metrics: tổng thể theo thời gian. Metrics báo → trace khoanh chặng → log theo TraceId. → [1](#1-observability-và-ba-trụ-log-trace-metrics)
3. **Trace, span, TraceId? `traceparent` gồm gì?** Span = một đoạn việc có SpanId / ParentSpanId; trace = cây span chung TraceId. `traceparent` = `version-TraceId(32 hex)-SpanId(16 hex)-flags` (`01` = sampled). .NET: `Activity` = span. → [2](#2-trace-span-traceid-traceparent)
4. **Correlation ID khác TraceId?** Correlation ID tự đặt, middleware tự chuyển, hợp làm mã trả client; TraceId chuẩn W3C, framework tự truyền, công cụ tracing hiểu. → [18](#18-bảng-so-sánh)
5. **TraceId truyền qua message broker thế nào?** MassTransit ghi `MT-Activity-Id` vào header message (cả trong outbox), bên nhận tạo span con; chỉ khi nguồn `MassTransit` có listener — thiếu thì đứt lặng lẽ. → [3](#3-traceid-đi-qua-từng-chặng)
6. **Message nằm trong outbox lâu thì còn cùng trace không?** Còn: trace context lưu trong `outbox_message.headers`; đo thật email gửi 9,5 giây sau vẫn cùng TraceId. → [3](#3-traceid-đi-qua-từng-chặng)
7. **Vì sao cần log tập trung? Structured logging là gì?** Nhiều service / instance, container bị xóa → gom về một kho và truy vấn. Structured = thuộc tính có tên (`{OrderId}`), không nội suy chuỗi. → [4](#4-log-tập-trung-và-structured-logging)
8. **OpenTelemetry gồm những phần nào?** Resource, instrumentation, sampler, processor, exporter; OTLP là giao thức chuẩn → đổi backend chỉ đổi endpoint. → [5](#5-opentelemetry-các-thành-phần-otlp-collector)
9. **OpenTelemetry Collector để làm gì?** Process trung gian nhận OTLP, xử lý (batch, lọc, tail sampling, che dữ liệu nhạy cảm), gửi tới một hay nhiều backend; service không gắn với backend. → [5](#5-opentelemetry-các-thành-phần-otlp-collector)
10. **Cấu hình OpenTelemetry cho ASP.NET Core?** `AddOpenTelemetry().ConfigureResource(AddService)`, `WithTracing` (AspNetCore, HttpClient, `AddSource`, `AddOtlpExporter`), `WithMetrics` (+ runtime, `AddMeter`); mỗi process gọi một lần với tên của nó. → [10](#10-opentelemetry-cho-một-service)
11. **Vì sao `AddSource("MassTransit")` thay được listener tự viết?** `ActivitySource` chỉ tạo Activity khi có listener; `AddSource` chính là đăng ký listener của OTel cho nguồn đó. → [3](#3-traceid-đi-qua-từng-chặng)
12. **Tự tạo span / metric thế nào?** `ActivitySource.StartActivity` + `SetTag` / `SetStatus`; metric qua `IMeterFactory` → `Counter` / `Histogram`; nhớ `AddSource` / `AddMeter`. → [11](#11-span-và-metric-tự-viết)
13. **Sampling là gì? Head khác tail?** Giữ một phần trace để giảm chi phí và nhiễu. Head quyết định ở span gốc trong SDK (`ParentBased` + `TraceIdRatioBased`); tail quyết định khi trace xong ở Collector, giữ được trace lỗi / chậm. → [6](#6-sampling)
14. **Lọc trace của job nền mà không mất SQL trong request?** `ParentBasedSampler(DropRootSpansSampler)`: chỉ hỏi sampler cho span gốc, span con theo cha. Đo thật: ~140 trace / phút → 0. → [12](#12-droprootspanssampler-lọc-trace-rác)
15. **Trace có rồi mà metrics chưa thấy?** Metrics xuất theo chu kỳ 60 giây, trace gửi theo lô vài giây. → [7](#7-metrics)
16. **Counter, Histogram, Gauge khác nhau? Vì sao xem p95?** Counter chỉ tăng, Histogram phân bố giá trị (cho percentile), Gauge giá trị tức thời. Trung bình che request chậm hiếm. Tránh thuộc tính high cardinality. → [7](#7-metrics)
17. **API chậm trên production, tìm thế nào?** Metrics: endpoint nào p95 tăng từ lúc nào; trace: span dài nhất (TicketHub: cổng thanh toán 174 / 657 ms), SQL lặp (N+1); log theo TraceId tìm lỗi / retry / timeout. → [14](#14-đọc-một-trace-thanh-toán)
18. **Liveness, readiness, startup khác nhau?** Live: process sống → hỏng thì restart, không kiểm phụ thuộc. Ready: nhận traffic được → hỏng thì rút khỏi LB. Startup: cho app khởi động lâu. Đo thật DB tắt: live 200, ready 503. → [8](#8-health-check-live-ready-startup)
19. **Vì sao không kiểm DB trong liveness?** DB chập chờn → mọi instance restart cùng lúc, không chữa được DB mà thêm tải. → [8](#8-health-check-live-ready-startup)
20. **`Degraded` trả mã gì?** Mặc định 200 (Unhealthy 503) → LB coi là khỏe; đổi `ResultStatusCodes[Degraded] = 503` hoặc `failureStatus: Unhealthy` khi cần. Có fallback policy thì nhớ `AllowAnonymous()`. → [8](#8-health-check-live-ready-startup)

## 21. Nguồn

- OpenTelemetry — khái niệm (signals, traces, metrics, sampling, Collector): https://opentelemetry.io/docs/concepts/ · https://opentelemetry.io/docs/concepts/sampling/ · https://opentelemetry.io/docs/collector/
- OpenTelemetry .NET: https://opentelemetry.io/docs/languages/dotnet/ · OTLP exporter (biến môi trường, `UseOtlpExporter`): https://github.com/open-telemetry/opentelemetry-dotnet/blob/main/src/OpenTelemetry.Exporter.OpenTelemetryProtocol/README.md
- Biến môi trường SDK OpenTelemetry: https://opentelemetry.io/docs/specs/otel/configuration/sdk-environment-variables/
- W3C Trace Context: https://www.w3.org/TR/trace-context/ · W3C Baggage: https://www.w3.org/TR/baggage/
- .NET observability với OpenTelemetry: https://learn.microsoft.com/dotnet/core/diagnostics/observability-with-otel · distributed tracing: https://learn.microsoft.com/dotnet/core/diagnostics/distributed-tracing · metrics: https://learn.microsoft.com/dotnet/core/diagnostics/metrics-instrumentation
- Health checks trong ASP.NET Core: https://learn.microsoft.com/aspnet/core/host-and-deploy/health-checks
- Aspire Dashboard standalone và cấu hình: https://aspire.dev/dashboard/standalone/ · https://aspire.dev/dashboard/configuration/
- Kubernetes probes: https://kubernetes.io/docs/tasks/configure-pod-container/configure-liveness-readiness-startup-probes/
- MassTransit — OpenTelemetry: https://masstransit.io/documentation/configuration/observability
- Serilog: https://github.com/serilog/serilog-aspnetcore · Seq: https://docs.datalust.co/docs
- Google SRE — Monitoring distributed systems (golden signals): https://sre.google/sre-book/monitoring-distributed-systems/
