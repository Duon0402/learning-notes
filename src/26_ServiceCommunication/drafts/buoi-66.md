# Nháp buổi 66: API Gateway bằng YARP + xác thực tập trung

> Kế hoạch TECH: buổi #66 (⭐ 🔴 Bắt buộc, 150′) · Kết quả cần có: **một cửa vào cho client, gateway định tuyến tới service, xác thực JWT tập trung bằng Identity (scope theo route)**.
>
> Làm trên **TicketHub**: thêm project **`src/Gateway/TicketHub.Gateway`** (YARP 2.3.0 — reverse proxy của Microsoft, cấu hình bằng `appsettings.json`). Gateway **giữ cổng 5280** trong compose, container `api` **không mở cổng** ra máy nữa → mọi request từ ngoài đi qua gateway. Gateway kiểm JWT + scope `tickethub.api` theo từng route, rate limit route giữ vé; TicketHub **vẫn tự kiểm** JWT (#61) — phòng thủ nhiều lớp. Identity giữ nguyên (một scope `tickethub.api`). Mọi kết quả "đã thử" chạy trên bản sao TicketHub + stack compose riêng (`lab66`), ngày 03/12/2026.

---

## 1. Mục tiêu (→ README mục 1)

- Hiểu **API Gateway** làm gì (và **không** làm gì) trong hệ nhiều service.
- Cấu hình **YARP**: route (khớp path / method) → cluster → destination; route nào thắng khi nhiều route cùng khớp.
- **Xác thực tập trung**: gateway kiểm JWT, policy khác nhau theo route (công khai / cần token); vì sao service phía sau **vẫn** kiểm.
- **Rate limit** ở cửa vào; header gateway thêm khi chuyển request (`X-Forwarded-*`).
- Đưa gateway vào compose: một cổng ra ngoài, service phía sau ẩn trong network.

---

## 2. Bản chất (→ README mục 2, phần buổi 66)

### A. API Gateway là gì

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

### B. YARP: route → cluster → destination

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

### C. Xác thực tập trung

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

### D. Rate limit ở gateway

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

### E. Gateway sửa gì trên request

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

### F. Compose: một cổng ra ngoài

| | Trước (#58–65) | Sau (#66) |
|---|---|---|
| Cổng 5280 | Container `api` | Container **`gateway`** |
| `api` từ máy | `http://localhost:5280` | **Không vào được** (không mở cổng) |
| `gateway` → `api` | — | `http://api:8080` (tên service trong network) |
| File `.http`, trình duyệt | 5280 | 5280 — **không phải đổi** |
| `/health` trên 5280 | Health của API | Health của **gateway** (gateway sống ≠ API sống) |

---

## 3. Thực hành (→ README mục 3.F)

### A. Đã tạo sẵn

- Project **`src/Gateway/TicketHub.Gateway`** (thêm vào `TicketHub.slnx`): package `Yarp.ReverseProxy` 2.3.0, `Microsoft.AspNetCore.Authentication.JwtBearer` 10.0.14; `launchSettings.json` cổng **5270**; `GatewayPolicies.cs` (tên policy + `RequireScope` tách chuỗi scope như #61); `Dockerfile` riêng (build context `src/Gateway`, như Notification).
- `Program.cs`: `AddJwtBearer` (giống #61, có `MetadataAddress` / `AcceptAnyServerCertificate` cho container), `AddReverseProxy().LoadFromConfig(...)`, `MapHealthChecks("/health")`, `MapReverseProxy()`.
- `appsettings.json`: `Identity:Authority`, `Identity:Audience`.
- `TODO (bước N)`: `appsettings.json` + `appsettings.Development.json` — mục `ReverseProxy` (1, 2, 3); `Program.cs` — policy, middleware, rate limiter (2, 3); `compose.yaml` (5).

### B. Các bước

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
- **Code:** route `api` (`/api/{**rest}`) + cluster `tickethub`, destination ghi đè ở Development — đúng. Tên destination ban đầu `destination1` (hai file trùng nhau nên chạy đúng) → đổi thành `api` cho khớp nháp. Lưu ý: hai file đặt **khác** tên → cấu hình gộp thành **hai** destination → YARP chia tải sang cả `api:8080` lẫn `localhost:5200`.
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
- **Bạn chạy (TicketHub 5200 đang tắt, chỉ gateway chạy):** `POST /api/orders` không token → **401 `WWW-Authenticate: Bearer`** — TicketHub không chạy mà vẫn 401 → chắc chắn do gateway chặn; `GET /api/events` → **502 Bad Gateway**: route khớp, cho qua, nhưng destination `localhost:5200` không trả lời — gateway sống nhưng service chết (bẫy E: `/health` của gateway vẫn 200).
- **Bạn chạy (tiếp):** lần chạy trước khi thêm `AddPolicy` → `Authorization policy 'tickethub.api' not found for route 'api'` (tên **đúng** nhưng chưa đăng ký policy — cùng lỗi với gõ sai tên); sửa `appsettings.json` lúc gateway đang chạy → YARP **tự nạp lại** cấu hình (`Loading proxy data from config.`, lỗi thì `Failed to apply the new config`). Bật TicketHub → `GET /api/events` không token 200, `GET /api/organizer/events` có token 200 (log TicketHub cả hai 200) — khớp bản thử.

**Bước 3 — Rate limit route giữ vé (tự viết).** `Program.cs`, `TODO (bước 3)`: `AddRateLimiter` (mục 2.D) và `app.UseRateLimiter();` **sau** `UseAuthorization`. `appsettings.json`: thêm route **`hold-tickets`** (`Path` `/api/orders`, `Methods: ["POST"]`, `AuthorizationPolicy` `tickethub.api`, `"RateLimiterPolicy": "hold-tickets"`). Gửi 7 `POST /api/orders` (body `{"items":[]}`, có token) liền nhau, rồi đợi 10 giây gửi thêm 1.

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

Kết quả ở mục 2.E: `Host` = địa chỉ **destination**; IP kết nối = **gateway**; IP thật nằm trong `X-Forwarded-For`; thêm `X-Forwarded-Host`, `X-Forwarded-Proto`, `traceparent`; header khác và query giữ nguyên. TicketHub hiện không gọi `UseForwardedHeaders` → mọi request trông như từ gateway.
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

---

## 4. Bẫy thường gặp (→ README mục 4, phần buổi 66)

### A. Route thiếu `AuthorizationPolicy` = mở
YARP không có fallback policy → route không ghi policy là cho qua hết. Ghi rõ policy cho **mọi** route (kể cả `anonymous`).

### B. Quên route công khai
Route `/api/{**rest}` đòi token nuốt luôn `GET /api/events` → khách vãng lai 401 dù service cho `AllowAnonymous`. Gateway và service phải thống nhất đường nào công khai.

### C. Gõ sai tên policy
Gateway không khởi động (`Authorization policy '…' not found for route '…'`). Tên trong cấu hình phải trùng tên `AddPolicy`.

### D. Chỉ kiểm ở gateway
Ai vào được network gọi thẳng service không cần token; service mất thông tin người gọi. Service vẫn kiểm JWT.

### E. Tin `/health` của gateway
Gateway khỏe ≠ service phía sau khỏe. Theo dõi health từng service (YARP có active health check cho destination).

### F. IP client ở service phía sau
Service thấy IP gateway; rate limit / log theo IP ở service sai. Dùng `UseForwardedHeaders` + proxy tin cậy, hoặc làm việc đó ở gateway.

### G. `UseRateLimiter` trước `UseAuthentication`
Chưa biết `sub` → mọi người dùng chung ngăn theo IP (sau gateway là cùng một IP). Đặt sau `UseAuthorization`.

### I. Project mới thiếu `.dockerignore`
Build context riêng (`src/Gateway`) không dùng `.dockerignore` ở gốc repo → `COPY` chép `bin/`, `obj/` của máy dev vào image, đè kết quả restore → `dotnet publish --no-restore` lỗi. Mỗi build context cần `.dockerignore` riêng.

### J. Đổi subnet / network khi stack đang chạy
Compose tạo lại network, container không đổi cấu hình được nối lại nhưng **mất tên service** → service khác không phân giải được (`Resource temporarily unavailable`). Đổi network thì `docker compose down` rồi `up -d`, hoặc `up -d --force-recreate`.

### H. Nghiệp vụ trong gateway
Gateway kiểm "có phải ban tổ chức của sự kiện này", tính giá… → gateway thành monolith mới, đổi nghiệp vụ phải sửa gateway. Chỉ giữ việc chung.

---

## 5. Câu hỏi tự kiểm tra (→ README mục 5, câu 13–15)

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

---

## 6. Checklist (→ README mục 6)

- [x] **Buổi 66:** ⭐ API Gateway bằng YARP + xác thực tập trung bằng Identity Server (JWT, scope cho từng service)
