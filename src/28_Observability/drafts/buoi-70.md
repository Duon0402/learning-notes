# Nháp buổi 70: Log tập trung và một mã truy vết xuyên mọi service

> Kế hoạch TECH: buổi #70 (⭐ 🟡 Nên học, 60′) · Kết quả cần có: **Tìm theo 1 correlation id thấy đủ log của 1 request qua mọi service**.
>
> Làm trên **TicketHub**: hiện chỉ TicketHub.Api ghi log ra Seq (Serilog, #35–36, có `X-Correlation-Id`); Gateway và Notification dùng logging mặc định (chỉ in ra console của container). Buổi này: Serilog + Seq cho **cả ba**, và dùng **TraceId W3C** (header `traceparent`) làm mã truy vết chung — .NET, YARP, HttpClient, MassTransit tự chuyển tiếp nó, không phải tự viết. Package: `Serilog.AspNetCore` 10.0.0, `Serilog.Sinks.Seq` 9.1.0. Mọi kết quả "đã thử" chạy trên bản sao TicketHub + stack compose riêng (`lab70`), ngày 04/12/2026.

---

## 1. Mục tiêu (→ README mục 1)

- Gom log của mọi service vào **một chỗ** (Seq), mỗi dòng biết từ service nào (`Application`).
- Hiểu **TraceId / `traceparent`** và đường nó đi qua gateway, HTTP, RabbitMQ (kể cả outbox); tìm một request bằng `@TraceId = '…'`.
- Biết chỗ chuỗi bị **đứt** (MassTransit không có listener) và cách nối lại.

---

## 2. Bản chất (→ README mục 2)

### A. Vì sao cần log tập trung

Một lần thanh toán đi qua: Gateway → TicketHub (DB, cổng thanh toán, outbox) → RabbitMQ → Notification → Mailpit. Mỗi service ghi log ở **container của nó**; khách báo "không nhận email" → phải mở ba nơi, ghép theo giờ, đoán dòng nào thuộc request nào.

Log tập trung = mọi service gửi log có cấu trúc về **một kho** (Seq), mỗi dòng có thuộc tính (`Application`, `TraceId`, `OrderId`…) → lọc như truy vấn.

### B. TraceId và `traceparent`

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

### C. Chặng RabbitMQ — MassTransit cần người nghe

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

### D. Cấu hình Serilog cho một service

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

---

## 3. Thực hành (→ README mục 3.A)

### A. Đã tạo sẵn

- Gateway, Notification: package `Serilog.AspNetCore` 10.0.0, `Serilog.Sinks.Seq` 9.1.0; mục `Serilog` trong `appsettings.json` (`Application` = `Gateway` / `Notification`, console in `{TraceId}`).
- TicketHub: console in thêm `{TraceId}` cạnh `{CorrelationId}`.
- `compose.yaml`: `Serilog__WriteTo__1__Args__serverUrl: http://seq:5341` cho `gateway`, `notification`.
- `TODO (bước N)`: `Program.cs` của Gateway và Notification (2); `Program.cs` của TicketHub và Notification — listener MassTransit (4).

### B. Các bước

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

---

## 4. Bẫy thường gặp (→ README mục 4)

### A. MassTransit không có listener
Không OpenTelemetry, không listener → không Activity → message không mang trace → chuỗi đứt ở RabbitMQ, không báo lỗi gì. Đăng ký listener (hoặc OTel `AddSource("MassTransit")`) ở **cả bên gửi lẫn bên nhận**.

### B. Ghi đè sink Seq sai chỉ số
`Serilog__WriteTo__N__Args__serverUrl` theo **vị trí** trong mảng `WriteTo`: TicketHub (Console, File, Seq) là `2`, Gateway / Notification (Console, Seq) là `1`. Sai chỉ số → ghi đè nhầm sink, Seq trong container vẫn trỏ `localhost:5341` → không có log *(suy luận)*.

### C. Nhầm `X-Correlation-Id` với TraceId
Hai giá trị khác nhau: `X-Correlation-Id` do middleware TicketHub tự sinh / nhận, chỉ trong TicketHub; TraceId xuyên mọi service. Tìm hành trình nhiều service → dùng TraceId.

### D. Log quá nhiều
`Information` của EF (mỗi câu SQL), `HttpClient` (bắt đầu / kết thúc request), Polly (`Execution attempt`) làm một lần thanh toán ra hơn 20 dòng. Hạ mức bằng `MinimumLevel.Override` cho namespace ồn.

---

## 5. Câu hỏi tự kiểm tra (→ README mục 5, câu 1–3)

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

---

## 6. Checklist (→ README mục 6)

- [x] **Buổi 70:** ⭐ Log tập trung (Serilog + Seq) và correlation id xuyên nhiều service
