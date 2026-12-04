# Nháp buổi 67: Resilience giữa các service — retry chồng lớp, timeout và health check ở gateway

> Kế hoạch TECH: buổi #67 (⭐ 🟡 Nên học, 60′) · Kết quả cần có: **mỗi cạnh gọi nhau trong hệ đều có cách chịu lỗi rõ ràng (timeout, retry ở đúng chỗ, ngắt sớm khi service chết)**.
>
> Retry / circuit breaker / timeout cơ bản đã học kỹ ở **#41** (Polly v8, `Microsoft.Extensions.Http.Resilience`) và đang chạy ở cổng thanh toán của TicketHub. Buổi này **không lặp lại**, chỉ làm phần **giữa các service**: (1) retry **chồng nhiều lớp** — Polly trong `HttpClient` × job Hangfire; (2) `AddStandardResilienceHandler` cho client gọi Notification và hai cái bẫy của nó; (3) gateway → `api`: **timeout** và **active health check** của YARP; (4) bảng tổng kết mọi cạnh trong TicketHub. Mọi kết quả "đã thử" chạy trên bản sao TicketHub + stack compose riêng (`lab67`, Notification gọi bằng `Transport = Http`), ngày 03/12/2026.

---

## 1. Mục tiêu (→ README mục 1)

- Thấy **retry chồng lớp** nhân số lần gọi lên thế nào; chọn retry ở **một** chỗ cho đúng.
- Dùng `AddStandardResilienceHandler` (cấu hình chuẩn của Microsoft) và hiểu nó làm gì với `HttpClient.Timeout`, ràng buộc giữa các tham số.
- Gateway: không để khách chờ mặc định 100 giây khi service treo; **health check** để trả lỗi ngay khi service chết.
- Vẽ được bảng: mỗi cạnh trong hệ chịu lỗi bằng gì, còn hở ở đâu.

---

## 2. Bản chất (→ README mục 2, phần buổi 67)

### A. Ôn nhanh #41 — ba chiến lược

| Chiến lược | Chống lại | Lưu ý |
|---|---|---|
| **Timeout** | Bên kia treo → mình treo theo, cạn thread / kết nối | Phải có ở **mọi** lời gọi qua mạng |
| **Retry** | Lỗi thoáng qua (mạng chập, 503, 429) | Chỉ khi **idempotent** (gọi lại không gây hậu quả kép); có backoff + jitter |
| **Circuit breaker** | Bên kia chết hẳn → mỗi lời gọi vẫn chờ timeout, lại còn dội thêm tải | Sau nhiều lỗi thì **ngắt**: lỗi ngay, không gọi, một lúc sau thử lại |

### B. Retry chồng nhiều lớp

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

### C. `AddStandardResilienceHandler`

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

### D. Gateway → service: timeout và health check (YARP)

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

### E. Bảng các cạnh trong TicketHub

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

## 3. Thực hành (→ README mục 3.G)

### A. Đã tạo sẵn

- Không có code mới; `TODO (bước N)`: `Program.cs` của TicketHub — client gọi Notification (2); `appsettings.json` của gateway — cluster `tickethub` (3, 4).
- Dữ liệu retry chồng lớp (bước 1) Claude đo trên bản sao — đổi `Transport` sang `Http` trên stack của bạn tốn công mà không thêm gì.

### B. Các bước

**Bước 1 — Retry chồng lớp (đọc số liệu).** Mục 2.B.

> **Đoán 1:** Notification trả 500 (SMTP tắt). Job Hangfire thử 10 lượt; thêm `AddStandardResilienceHandler()` mặc định (retry 3 lần) vào client → **một** email lỗi làm Notification bị gọi tối đa bao nhiêu lần? Trong một lượt Hangfire, giữ nguyên `client.Timeout = 10s` thì được mấy lần gọi?

<details>
<summary>Đã thử</summary>

- Tối đa **40** lần (10 × (1 + 3)).
- Một lượt Hangfire: **4** lần (07:39:08, :14, :22, :30) — `client.Timeout = 10s` **không** cắt: `AddStandardResilienceHandler` đặt `HttpClient.Timeout` thành vô hạn (`-00:00:00.0010000`, kiểm bằng console nhỏ). Lý do lỗi của job: `Response status code does not indicate success: 500`.
</details>

- **Bạn đoán:** tối đa 4 lần; một lượt Hangfire 14 lần.
- **Nhận xét:** hai con số bị đổi chỗ / cộng thay vì nhân. **4** là số lần trong **một lượt** Hangfire (1 + 3 của Polly) — đó mới là đáp án ý 2. Tổng tối đa là **nhân**: mỗi lượt Hangfire chạy lại **cả** pipeline Polly → 10 × 4 = **40**, không phải 10 + 4 = 14. Ý 2 còn một điểm: `client.Timeout = 10s` tưởng sẽ cắt còn 1–2 lần, nhưng handler đặt nó thành vô hạn → vẫn đủ 4.

**Bước 2 — Client gọi Notification (tự viết).** `Program.cs` của TicketHub, `TODO (bước 2)` trong nhánh REST: bỏ `client.Timeout = TimeSpan.FromSeconds(10);`, thêm `.AddStandardResilienceHandler(options => { … })` như mục 2.C (retry 2, `AttemptTimeout` 5 giây, `TotalRequestTimeout` 15 giây). Build + chạy test.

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

**Bước 4 — Health check (tự viết).** Cluster `tickethub` thêm `"HealthCheck": { "Active": { … } }` như mục 2.D (**chưa** có `AvailableDestinationsPolicy`) → build gateway → `docker compose pause api` → gọi `/api/events` 6 lần, cách 2 giây → `unpause`. Rồi thêm `"AvailableDestinationsPolicy": "HealthyAndUnknown"` → làm lại.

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

## 4. Bẫy thường gặp (→ README mục 4, phần buổi 67)

### A. Retry ở mọi lớp
Số lần gọi nhân lên (10 × 4 = 40; nhiều tầng service → retry storm). Lớp bền ở ngoài lo chờ lâu, lớp trong ít lần, tổng thời gian ngắn.

### B. Tin `HttpClient.Timeout` khi đã có resilience handler
`AddStandardResilienceHandler` đặt nó thành vô hạn. Giới hạn bằng `TotalRequestTimeout`.

### C. Đổi một tham số, quên ràng buộc
`SamplingDuration` ≥ 2 × `AttemptTimeout` — sai thì app không khởi động.

### D. Retry request không idempotent
Gọi lại = làm lại. Retry chỉ khi bên nhận chống trùng (`orderId`, `Idempotency-Key`). Gateway không retry `POST`.

### E. Không timeout ở gateway
Mặc định 100 giây — khách chờ, kết nối của gateway bị giữ, request dồn lên.

### F. Bật health check rồi tưởng đã ngắt sớm
`HealthyOrPanic` mặc định: một destination chết vẫn nhận request. Cần `HealthyAndUnknown` (hoặc nhiều destination).

### G. Circuit breaker mặc định không bao giờ ngắt ở lưu lượng thấp
`MinimumThroughput` 100 / 30 giây. Hệ nhỏ thì hạ xuống, hoặc biết là nó không bảo vệ gì.

---

## 5. Câu hỏi tự kiểm tra (→ README mục 5, câu 16–18)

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

## 6. Checklist (→ README mục 6)

- [x] **Buổi 67:** ⭐ Resilience giữa các service: retry, circuit breaker, timeout
