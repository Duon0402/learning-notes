# Nháp buổi 36: Log level, sink, enricher và correlation id cho từng request

> Kế hoạch TECH: buổi #36 (⭐ · 🟡 Nên học) · Kết quả cần có: **mỗi request có id riêng xuyên suốt log**.
>
> Làm tiếp trên TicketHub sau buổi #35. Mọi kết quả trong bài đã chạy thử trước trên project nháp cùng phiên bản package. Thêm: `Serilog.Sinks.Seq` 9.1.0, `Serilog.Enrichers.Environment` 3.0.1, Seq 2026.1 (`datalust/seq`, image ~900 MB, RAM ~80 MB).

---

## 1. Mục tiêu (→ README mục 1)

- Chọn **level** đúng cho từng loại log; giảm ồn bằng một dòng tóm tắt cho mỗi request.
- Hiểu **enricher**: gắn thêm property cho log mà không phải viết vào từng câu `LogInformation`.
- Gắn **correlation id** cho mỗi request: mọi log trong request mang cùng một id, client nhận lại id đó để báo lỗi.
- Phân biệt correlation id tự làm với **TraceId** (W3C Trace Context) .NET có sẵn — nền cho tracing nhiều service (OpenTelemetry, microservices).
- Thêm một **sink** thứ ba: **Seq** — giao diện web tìm / lọc structured log.

---

## 2. Bản chất (→ README mục 2.G–L)

### G. Chọn level

| Level | Khi nào | Ví dụ TicketHub |
|---|---|---|
| `Verbose` / `Trace` | Chi tiết từng bước, chỉ bật khi dò lỗi | giá trị từng biến trong vòng lặp |
| `Debug` | Thông tin cho dev, tắt ở production | câu SQL của EF (`Database.Command`) |
| `Information` | **Sự kiện nghiệp vụ** đáng ghi lại, luồng bình thường | sự kiện được publish / hủy, đơn được tạo |
| `Warning` | Bất thường nhưng hệ thống tự xử lý được | xóa cache lỗi (đã lưu DB), retry lần 2, sắp hết vé |
| `Error` | Một thao tác **thất bại**, cần người xem | request 500, gọi cổng thanh toán lỗi |
| `Fatal` | Cả app không chạy được | thiếu connection string lúc khởi động |

Quy tắc: production thường để `Information` cho code của mình, `Warning` cho framework (`Microsoft.*`). Lỗi do người dùng (400, 404) **không** phải `Error` — không có gì cần sửa.

### H. Request logging — một dòng cho mỗi request

ASP.NET Core mặc định ghi nhiều dòng `Information` cho mỗi request (bắt đầu, chọn endpoint, kết thúc…) → đã tắt bằng `Override: Microsoft.AspNetCore = Warning` ở #35, nhưng mất luôn thông tin "request nào, mất bao lâu".

`app.UseSerilogRequestLogging()` ghi **một dòng** khi request kết thúc:

```
HTTP GET /events/5 responded 200 in 22.2483 ms
```

với property `RequestMethod`, `RequestPath`, `StatusCode`, `Elapsed`. Level tự chọn theo kết quả: 5xx hoặc exception → `Error`, còn lại `Information`.

Thêm property cho riêng dòng này bằng `EnrichDiagnosticContext`:

```csharp
app.UseSerilogRequestLogging(options =>
{
    options.EnrichDiagnosticContext = (diagnostic, http) =>
    {
        diagnostic.Set("UserAgent", http.Request.Headers.UserAgent.ToString());
    };
});
```

Callback chạy **lúc request kết thúc** → đọc được cả thông tin do middleware phía sau tạo ra (vd. `http.User` sau khi xác thực), dù `UseSerilogRequestLogging` đứng trước `UseAuthentication`.

Property set qua `EnrichDiagnosticContext` **chỉ nằm trên dòng tóm tắt** (đã thử trên Seq: dòng `HTTP POST ... responded 204` có `UserId`, dòng `Event ... published` và các câu SQL cùng request thì không). Muốn mọi dòng có `UserId` → mở scope riêng sau `UseAuthentication`, như cách làm với `CorrelationId`.

### I. Enricher — gắn property tự động

**Enricher** thêm property vào **mọi** log đi qua nó:

| Cách | Gắn gì | Phạm vi |
|---|---|---|
| `"Properties": { "Application": "TicketHub" }` | Giá trị cố định | Mọi log của app — phân biệt app khi nhiều service ghi chung một Seq |
| `"Enrich": ["WithMachineName"]` (package `Serilog.Enrichers.Environment`) | Tên máy | Mọi log — biết log từ instance nào |
| `"Enrich": ["FromLogContext"]` + `logger.BeginScope(...)` | Giá trị theo **ngữ cảnh** | Chỉ các log ghi **bên trong** scope |

`BeginScope` là API của `ILogger` (không phải Serilog) → middleware không phụ thuộc Serilog:

```csharp
using (logger.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = id }))
{
    await next(context);   // mọi log trong phần còn lại của request mang CorrelationId
}
```

Scope chảy theo `async` (`AsyncLocal`), kết thúc khi ra khỏi `using`.

### J. Correlation id và TraceId

**Vấn đề:** nhiều request chạy song song → log xen kẽ nhau; lọc "mọi log của request bị lỗi" cần một id chung.

**TraceId có sẵn** — ASP.NET Core tạo cho mỗi request một `Activity` theo chuẩn **W3C Trace Context**; Serilog ghi ra `@tr` (đã thấy ở #35). Nếu request đến kèm header `traceparent: 00-<trace-id>-<span-id>-01`, .NET **dùng lại trace-id** đó (đã thử: `@tr` = trace-id của header) → một chuỗi gọi qua nhiều service chung một trace-id; `HttpClient` tự gửi `traceparent` cho service tiếp theo.

**Correlation id tự làm** (`X-Correlation-Id`) — vẫn hay gặp vì:
- Dễ cho **client / bộ phận hỗ trợ**: trả về trong response header, người dùng báo "lỗi với mã abc-123".
- Hệ thống cũ, cổng thanh toán, message queue chưa hiểu `traceparent`.

| | TraceId (`@tr`) | `X-Correlation-Id` |
|---|---|---|
| Ai tạo | .NET tự động | Middleware mình viết |
| Có ở log ngoài middleware | **Có** — kể cả log của exception handler | Chỉ trong scope |
| Qua service khác | `HttpClient` tự truyền `traceparent` | Phải tự thêm header |
| Hướng hiện đại | OpenTelemetry, distributed tracing | Thêm cho client / hệ thống cũ |

Buổi này làm cả hai: viết middleware correlation id, và thấy TraceId có sẵn.

### K. Thứ tự middleware quyết định log nào có id

Pipeline chạy từ ngoài vào trong, rồi quay ra. Scope `CorrelationId` chỉ phủ những gì chạy **bên trong** middleware đó.

```
CorrelationIdMiddleware      ← mở scope
  UseSerilogRequestLogging   ← dòng tóm tắt ghi lúc quay ra, VẪN trong scope → có CorrelationId
    UseExceptionHandler      ← log exception VẪN trong scope
      ... endpoint
```

Đặt `CorrelationIdMiddleware` **sau** `UseSerilogRequestLogging` → dòng tóm tắt ghi khi scope đã đóng → **không có** `CorrelationId` (đã thử). Log của middleware nằm ngoài (vd. trang lỗi Development tự đặt ở ngoài cùng) cũng không có — nhưng vẫn có `@tr`.

### L. Sink Seq — xem log như một database

**Seq** là server nhận structured log qua HTTP, có giao diện web để lọc theo property:

```
CorrelationId = 'abc-123'
TicketEventId = '01a1c8f5-...' and @Level = 'Warning'
StatusCode >= 500
```

Miễn phí cho một người dùng khi dev. Chạy bằng Docker:

```
docker run -d --name tickethub-seq -e ACCEPT_EULA=Y -e SEQ_FIRSTRUN_NOAUTHENTICATION=true -p 8081:80 -p 5341:5341 datalust/seq:latest
```

`8081` = giao diện web, `5341` = cổng nhận log. Sink Seq gửi theo **lô**, chạy nền: Seq tắt thì app vẫn trả lời bình thường, log Seq **mất âm thầm** (đã thử: request vẫn 200, không báo lỗi).

Seq, Elasticsearch + Kibana (mục 15), Grafana Loki cùng một vai trò: kho gom log tập trung. Production thường ghi Console → hạ tầng gom về kho, thay vì app ghi file.

---

## 3. Thực hành (→ README mục 3.B)

### B. Correlation id, request logging, enricher và Seq — TicketHub

**Đã làm sẵn:**
- Package `Serilog.Sinks.Seq` 9.1.0, `Serilog.Enrichers.Environment` 3.0.1 trong `TicketHub.Api`.
- Khung `src/TicketHub.Api/Logging/CorrelationIdMiddleware.cs` (hằng `HeaderName`, constructor, `TODO`). Build còn cảnh báo `logger` chưa dùng — hết khi viết xong.
- `TODO (buổi #36)` trong `Program.cs` ngay trên `UseExceptionHandler`.

**Bạn viết:** bước 2–4.

**Bước 1 — chạy Seq.** Lệnh `docker run` ở mục 2.L. Mở http://localhost:8081.

**Bước 2 — `appsettings.json`** (section `Serilog`):
- `"Enrich": ["FromLogContext", "WithMachineName"]`
- `"Properties": { "Application": "TicketHub" }`
- Thêm sink thứ ba vào `WriteTo`: `{ "Name": "Seq", "Args": { "serverUrl": "http://localhost:5341" } }`
- Sink Console: thêm `"Args": { "outputTemplate": "[{Timestamp:HH:mm:ss} {Level:u3}] ({CorrelationId}) {Message:lj}{NewLine}{Exception}" }` để thấy id ngay trên Console.

**Bước 3 — `CorrelationIdMiddleware`.** Làm 3 TODO: đọc header (không có → `Guid.NewGuid().ToString("N")`), ghi vào response header, `BeginScope` bao quanh `await next(context)`.

**Bước 4 — `Program.cs`.** Đăng ký `app.UseMiddleware<CorrelationIdMiddleware>()` và `app.UseSerilogRequestLogging(...)` theo thứ tự ở mục 2.K; trong `EnrichDiagnosticContext` set `UserId` = claim `sub` của `http.User` (khách chưa đăng nhập → không set).

**Bước 5 — chạy và xem.**
1. Gọi `GET /api/events` **hai lần**: một lần không header, một lần kèm `X-Correlation-Id: thu-36`. Xem response header và Console.
2. Publish một sự kiện (token như #35). Trên Seq lọc `CorrelationId = '<id của request publish>'` → thấy những dòng nào?
3. Gọi một request lỗi 404 (`GET /api/events/<guid bất kỳ>`) → dòng tóm tắt level gì?

**Bước 6 — đổi thứ tự.** Tạm đặt `UseMiddleware<CorrelationIdMiddleware>()` **sau** `UseSerilogRequestLogging`, gọi lại 5.1 (câu đoán 3). Đổi lại.

**Bước 7 — tắt Seq.** `docker stop tickethub-seq`, gọi `GET /api/events` (câu đoán 5). `docker start tickethub-seq`.

**Đoán trước khi chạy:**
1. Gọi `GET /api/events` không gửi `X-Correlation-Id` — response có header này không?
2. Request publish: dòng "Event ... published" ghi trong `OrganizerEventService` (tầng Application, không biết gì về middleware) có `CorrelationId` không?
3. Bước 6: sau khi đổi thứ tự, dòng `HTTP GET ... responded 200` còn `CorrelationId` không? Còn dòng log trong endpoint?
4. Bước 5.3: request trả 404 — dòng tóm tắt ghi level `Information`, `Warning` hay `Error`?
5. Bước 7: Seq tắt — request trả lỗi, chậm hẳn, hay bình thường?
6. Gửi kèm header `traceparent: 00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01` — `@tr` của các log trong request là gì?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. **Có** — middleware sinh id mới (32 ký tự hex) và trả về; mỗi request một id khác nhau.
2. **Có** — scope chảy theo `async` xuống mọi tầng; Application chỉ gọi `ILogger`, `FromLogContext` gắn `CorrelationId` vào. Đây là lý do không phải truyền id qua tham số từng hàm.
3. Dòng tóm tắt **mất** `CorrelationId` (ghi lúc quay ra, scope đã đóng); log trong endpoint **vẫn có** (nằm trong scope). `@tr` thì cả hai đều có.
4. **`Information`** — mặc định chỉ 5xx / exception mới `Error`; 404 là kết quả bình thường của request sai, không phải lỗi hệ thống.
5. **Bình thường** — request 200, Console vẫn có log; log gửi Seq mất âm thầm (sink chạy nền, không ném lỗi ra app).
6. `@tr` = **`0af7651916cd43dd8448eb211c80319c`** — .NET dùng lại trace-id của bên gọi thay vì tạo mới.

</details>

---

## 4. Bẫy thường gặp (→ README mục 4.J–N)

### J. Middleware correlation id đặt sai chỗ

- **Vấn đề**: đặt sau `UseSerilogRequestLogging` / `UseExceptionHandler` → dòng tóm tắt và log exception (đúng những dòng cần nhất khi điều tra lỗi) không có id.
- **Best Practice**: đặt **đầu tiên** trong pipeline; kiểm bằng cách lọc theo id và đếm đủ các dòng của request.

### K. Log quá nhiều hoặc sai level

- **Vấn đề**: để `Microsoft.AspNetCore` ở `Information` → mỗi request 5–10 dòng; ghi 404 / validation là `Error` → báo động giả, che mất lỗi thật.
- **Best Practice**: framework `Warning` + một dòng `UseSerilogRequestLogging`; `Error` chỉ cho thứ cần người sửa.

### L. Tin header correlation id của client không kiểm tra

- **Vấn đề**: chép nguyên `X-Correlation-Id` vào log → client gửi chuỗi rất dài hoặc có ký tự xuống dòng → làm phình / giả mạo dòng log (log injection).
- **Best Practice**: giới hạn độ dài và ký tự cho phép (vd. tối đa 64 ký tự chữ, số, `-`); không hợp lệ thì sinh id mới.

### M. Sink mạng (Seq, Elasticsearch) sập mà không ai biết

- **Vấn đề**: sink gửi theo lô, lỗi được nuốt để không làm sập app → kho log mất dữ liệu âm thầm (đã thử).
- **Best Practice**: giữ thêm Console / File làm bản dự phòng; bật `Serilog.Debugging.SelfLog.Enable(Console.Error)` khi dò lỗi cấu hình sink; giám sát chính kho log.

### N. Ghi dữ liệu nhạy cảm vào log / property

- **Vấn đề**: enrich cả header `Authorization`, body request, email, số điện thoại → kho log thành nơi rò rỉ dữ liệu.
- **Best Practice**: chỉ enrich id (`UserId` = `sub`), không token, không mật khẩu; cân nhắc che dữ liệu cá nhân.

---

## 5. Câu hỏi tự kiểm tra (→ README mục 5, câu 4–6)

**Câu hỏi 4 (buổi 36): Correlation id giải quyết vấn đề gì? Vì sao một log trong tầng Application (không biết gì về HTTP) vẫn mang `CorrelationId`?**

- **Trả lời**: Server chạy nhiều request **song song** → log xen kẽ trong cùng file / Seq; khi một request lỗi cần lấy đúng các dòng của nó (SQL nào, service ghi gì, kết thúc status nào). Correlation id gắn chung vào mọi dòng của request → một lần lọc `CorrelationId = 'thu-publish'` ra đủ 5 dòng; trả về client để người dùng / hỗ trợ báo lỗi kèm mã. Log ở Application vẫn có id vì: `BeginScope` lưu trong `AsyncLocal` → **chảy theo luồng `async`** xuống mọi code chạy bên trong `await next(context)`; và **logger** gắn id (enricher `FromLogContext` đọc scope hiện tại), không phải code — service chỉ gọi `LogInformation`, không nhận id qua tham số.

**Câu hỏi 5 (buổi 36): TraceId (`@tr`) và `X-Correlation-Id` khác nhau thế nào? Khi gọi sang service khác thì id đi theo bằng cách nào?**

- **Trả lời**: TraceId do .NET tự tạo theo **W3C Trace Context**, có trên **mọi** log của request (kể cả middleware ngoài cùng), dành cho hệ tracing (OpenTelemetry, Jaeger). `X-Correlation-Id` do middleware mình viết, chỉ có trong scope (đặt sai chỗ là mất — bước 6), trả về client cho người đọc. Sang service khác: `HttpClient` **tự gửi** `traceparent: 00-<trace-id>-<span-id>-01`, bên nhận dùng lại trace-id (bước 5: gửi `0af76519...` → log có đúng `TraceId = 0af76519...`) → cả chuỗi gọi chung một trace-id không cần code. `X-Correlation-Id` **không** tự đi — phải tự thêm header (thường bằng `DelegatingHandler` trên `HttpClient`), qua message queue thì tự đặt vào message. Microservices: TraceId là xương sống, correlation id là lớp thêm cho con người.

**Câu hỏi 6 (buổi 36): Chọn level cho các tình huống: (a) sự kiện được publish; (b) request trả 404; (c) xóa cache lỗi sau khi DB đã lưu; (d) cổng thanh toán timeout, đơn không thanh toán được; (e) câu SQL EF chạy. Vì sao?**

- **Trả lời**:
  - **(a) `Information`** — sự kiện nghiệp vụ, luồng bình thường.
  - **(b) `Information`**, không phải `Error` — lỗi do client (id sai / không phải của họ), hệ thống không hỏng, không có gì để sửa; ghi `Error` thì báo động giả che lỗi thật (bẫy 4.K). Serilog cũng chọn `INF` (bước 5). 404 tăng đột biến là việc của giám sát, không phải level từng dòng.
  - **(c) `Warning`** — bất thường nhưng hệ thống vẫn đúng: DB đã lưu, TTL tự sửa cache.
  - **(d) `Error`** — thao tác thất bại thật, khách không trả được tiền, cần người xem. Ranh giới `Warning` / `Error` = hệ thống **có tự xử lý được không**: retry lần 1 timeout → `Warning`, hết retry vẫn lỗi → `Error`.
  - **(e) bản chất `Debug`** — thông tin cho dev. EF tự ghi ở `Information` → kiểm soát bằng `Override`: Development `Information` để xem SQL, Production `Warning` (mỗi request vài câu SQL làm phình kho log, có thể lộ dữ liệu).
