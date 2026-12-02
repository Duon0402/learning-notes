# Nháp buổi 61: Nâng cấp xác thực của TicketHub — AddJwtBearer chi tiết, audience / scope, policy

> Kế hoạch TECH: buổi #61 (⭐ 🔴 Bắt buộc) · Kết quả cần có: **request không token → 401, token thiếu scope → 403, token hợp lệ → 200** — có test tự động chứng minh.
>
> Làm trên **TicketHub** (`D:\MyData\MyProjects\TicketHub`). Buổi #49 đã có `Authority`, `Audience`, policy `tickethub.api` và `organizer`; buổi này siết phần còn hở và **test JwtBearer thật** thay cho `TestAuthHandler`. Mọi kết quả "đã thử" chạy trên bản sao TicketHub, ngày 01/12/2026.

---

## 1. Mục tiêu (→ README mục 1)

- Biết JwtBearer kiểm **những gì** trong token, giá trị mặc định nào nguy hiểm (`ClockSkew` 5 phút, không kiểm `typ`), và đọc được lý do từ chối (`WWW-Authenticate`, log).
- Viết policy kiểm scope đúng cách (scope là **một chuỗi**), dùng **default policy** và **fallback policy** để endpoint quên `RequireAuthorization` vẫn được bảo vệ.
- Test xác thực bằng **token tự ký** đi qua đúng cấu hình JwtBearer của app.

---

## 2. Bản chất (→ README mục 2.A–F)

### A. JwtBearer kiểm token thế nào

```mermaid
flowchart TD
    R[Request] --> H{Có header Authorization: Bearer?}
    H -- không --> N[NoResult: chưa biết là ai]
    H -- có --> P[Tách header.payload.signature]
    P --> T{typ nằm trong ValidTypes?}
    T -- không --> F[Fail: 401 invalid_token]
    T -- có --> S{Chữ ký đúng với khóa có kid trong JWKS?}
    S -- không --> F
    S -- có --> I{iss = issuer của discovery?}
    I -- không --> F
    I -- có --> A{aud chứa Audience?}
    A -- không --> F
    A -- có --> L{now nằm trong nbf..exp, cộng trừ ClockSkew?}
    L -- không --> F
    L -- có --> OK[Success: HttpContext.User có claim]
    N --> Z[Authorization middleware chạy policy]
    OK --> Z
    F --> Z
    Z -- policy cần người dùng mà chưa xác thực --> E401[401 + WWW-Authenticate]
    Z -- đã xác thực nhưng policy không đạt --> E403[403]
    Z -- đạt --> E200[Endpoint chạy]
```

Khóa và issuer lấy từ đâu: lần đầu JwtBearer tải `Authority/.well-known/openid-configuration` rồi `jwks_uri`, **cache** lại (tự tải lại sau 24 giờ hoặc khi gặp `kid` lạ). Mỗi request kiểm **cục bộ**, không gọi Identity.

| Tham số (`TokenValidationParameters`) | Mặc định | Ghi chú |
|---|---|---|
| `ValidateIssuer` / `ValidIssuer` | bật / lấy từ discovery | Token của server khác → `IDX10205` |
| `ValidateAudience` / `ValidAudience` | bật / `options.Audience` | Token cho API khác → `IDX10214` |
| `ValidateLifetime` + **`ClockSkew`** | bật + **5 phút** | Token hết hạn vẫn được nhận **thêm 5 phút** |
| Chữ ký | luôn kiểm | Khóa sai → `IDX10511`; `kid` không có trong JWKS → `IDX10503` |
| **`ValidTypes`** | **rỗng = không kiểm** | Token `typ: JWT` (id token) vẫn được nhận nếu aud khớp |
| `ValidAlgorithms` | rỗng = mọi thuật toán khóa hỗ trợ | Token không ký (`alg: none`) luôn bị từ chối |
| `NameClaimType` | `name` (sau map) | TicketHub đặt `sub` |

`MapInboundClaims = false` (buổi #49): giữ nguyên tên claim `sub`, `scope` thay vì đổi sang URI dài của WS-Federation.

### B. ClockSkew và ValidTypes — hai mặc định nên siết

- **ClockSkew** bù lệch đồng hồ giữa Identity và API. 5 phút là quá rộng với access token 15 phút (thêm 33% đời token). Máy chủ dùng NTP lệch vài giây → **30 giây** là đủ.
- **ValidTypes = `at+jwt`**: Identity ký access token với `typ: at+jwt` (RFC 9068), id token với `typ: JWT` (buổi #60). Kiểm `typ` chặn việc dùng **id token** (hay token khác cùng khóa ký) làm access token. Với Identity hiện tại id token có `aud = client_id` nên đã bị Audience chặn — `ValidTypes` là lớp phòng thủ thứ hai, khi một client có tên trùng audience hay IdP đổi cách đặt `aud`.

### C. Đọc lý do bị từ chối

| Ở đâu | Thấy gì |
|---|---|
| Header `WWW-Authenticate` của response 401 | `Bearer error="invalid_token", error_description="The token expired at '…'"` — mô tả ngắn, có khi chỉ `invalid_token` (typ sai, token rác) |
| Log | JwtBearer tự log "Failed to validate the token" ở mức **Information**, category `Microsoft.AspNetCore.Authentication…` — TicketHub đặt `Microsoft.AspNetCore: Warning` nên **không thấy** |
| `JwtBearerEvents.OnAuthenticationFailed` | `context.Exception.Message` đầy đủ (`IDX10223 … ValidTo … Current time …`) → tự log Warning |

Một số giá trị bị giấu (`[PII … is hidden]`, `The audience '(null)' is invalid`): IdentityModel không ghi dữ liệu cá nhân vào thông báo lỗi. Bật `IdentityModelEventSource.ShowPII = true` **chỉ khi debug trên máy**.

Các event khác của JwtBearer: `OnMessageReceived` (lấy token từ chỗ khác — vd. query `access_token` cho SignalR), `OnTokenValidated` (kiểm thêm / thêm claim sau khi token hợp lệ), `OnChallenge` (tùy biến response 401), `OnForbidden` (403).

### D. Policy kiểm scope

- `scope` trong token Identity là **một chuỗi** cách bằng dấu cách: `"openid profile email tickethub.api"`.
- `RequireClaim("scope", "tickethub.api")` so **nguyên chuỗi** → chỉ đúng khi token có **đúng một** scope. Token người dùng thật (nhiều scope) bị 403.
- Đúng: tách chuỗi rồi kiểm (`RequireAssertion`), gói thành extension `RequireScope(...)` để dùng lại cho nhiều scope / nhiều service (#66 gateway).
- Một số IdP gửi scope dạng **mảng** hoặc claim tên `scp` (Azure AD) → đọc tài liệu IdP, soi token thật.

### E. Default policy và fallback policy

| | Áp dụng cho | Mặc định của ASP.NET Core |
|---|---|---|
| **Policy có tên** | `RequireAuthorization("tên")` | — |
| **Default policy** | `RequireAuthorization()` / `[Authorize]` **không** tên | Chỉ cần đã xác thực |
| **Fallback policy** | Endpoint **không** có metadata authorize **và** request không khớp endpoint nào | `null` = cho qua |
| `AllowAnonymous()` | Bỏ qua mọi policy (kể cả fallback) | — |

- Không fallback: quên `RequireAuthorization` = **endpoint mở toàn bộ** (TicketHub: `POST /api/dev/booking/backfill-inventory`, `/api/dev/payments/charge` — đã thử: gọi không token → 200).
- Có fallback = **mặc định đóng**: chỗ công khai phải ghi rõ `AllowAnonymous()` → quên thì lỗi an toàn (401), không lỗi nguy hiểm (lộ API).
- Fallback áp dụng cả cho **middleware đứng sau `UseAuthorization`** (không phải endpoint): Swagger UI, Hangfire dashboard, file tĩnh → bị 401. Cách sửa: đặt chúng **trước** `UseAuthentication`. Đường dẫn không tồn tại cũng thành 401 thay vì 404 (không lộ route nào có thật).

### F. Test xác thực bằng token tự ký

`TestAuthHandler` (cũ) thay **hẳn** JwtBearer → test không kiểm được audience, hạn token, `typ`, ClockSkew. Cách mới:

```
TestTokens  ──ký bằng khóa RSA sinh lúc chạy test──►  token giống Identity (RS256, at+jwt, iss, aud, scope, sub)
TicketHubApiFactory  ──options.Configuration = { Issuer, SigningKeys = khóa công khai đó }──►  JwtBearer của Program.cs
```

- Có `options.Configuration` → JwtBearer dùng `StaticConfigurationManager`, **không gọi mạng** tới Identity; mọi kiểm tra còn lại (Audience, ClockSkew, ValidTypes, policy) là cấu hình **thật** của app.
- Một tiến trình test chỉ dựng được **một** app TicketHub: Serilog dùng logger tĩnh (`CreateBootstrapLogger`) → app thứ hai báo `The logger is already frozen` (đã gặp khi soạn bài với factory thứ hai) → mọi test dùng chung `TicketHubApiFactory`.

---

## 3. Thực hành (→ README mục 3.A)

### A. Siết JwtBearer, policy và test bằng token tự ký — TicketHub

**Đã tạo sẵn:**
- `tests/TicketHub.Api.Tests/Infrastructure/TestTokens.cs` — tự ký access token (tham số: `sub`, `scope`, `audience`, `issuer`, `expires`, `type`, `key`).
- `TicketHubApiFactory`: bỏ `TestAuthHandler`, JwtBearer dùng issuer + khóa của `TestTokens`; `CreateClientFor(sub)` gửi `Authorization: Bearer <token tự ký>` → **toàn bộ 30 test cũ giờ đi qua JwtBearer thật**.
- `tests/TicketHub.Api.Tests/Auth/JwtAuthenticationTests.cs` — 19 test mô tả kết quả mong muốn của buổi.
- `TicketHub.Api.http` — mục "Xác thực chi tiết (buổi #61)".
- `TODO (bước N)` ở `AuthExtensions.cs` (bước 3–6), `Program.cs`, `EventsEndpoints.cs`, `OpenApiExtensions.cs` (bước 6).

Chạy test ở thư mục `D:\MyData\MyProjects\TicketHub` (Docker đang chạy — test dựng Postgres riêng bằng Testcontainers):

```
dotnet test tests/TicketHub.Api.Tests --filter-class "*JwtAuthenticationTests"
```

**Bước 1 — chạy test trước khi sửa.** Đọc `JwtAuthenticationTests` (tên test là yêu cầu).

> **Đoán 1:** Trong 19 test, những test nào **đỏ** với code hiện tại? (Gợi ý: so từng ca với bảng mặc định ở 2.A và mục 2.E.)

<details>
<summary>Đã thử</summary>

3 đỏ, 16 xanh (cả bộ: 49 test, 46 xanh):

| Test | Mong muốn | Thực tế | Vì sao |
|---|---|---|---|
| `Invalid_token_returns_401("expired 1 minute ago")` | 401 | **200** | `ClockSkew` mặc định 5 phút |
| `Invalid_token_returns_401("id token (typ JWT)")` | 401 | **200** | Không kiểm `typ` |
| `Endpoint_without_explicit_policy_requires_token` | 401 | **200** | `backfill-inventory` không gắn policy, không có fallback |

Các ca còn lại đã đúng nhờ #49: không token 401; sai audience / issuer / khóa / hết hạn 6 phút → 401; thiếu scope → 403; nhiều scope có `tickethub.api` → 200.
</details>

- **Bạn đoán:** 3 đỏ / 16 xanh — expired 1 phút (ClockSkew 5 phút), typ JWT (không kiểm typ), `backfill-inventory` (không policy, không fallback).
- *Nhận xét:* đúng cả ba test và đúng nguyên nhân từng cái.

**Bước 2 — đọc hạ tầng test (Claude viết sẵn).** Mở `TestTokens.cs` và đoạn `services.Configure<JwtBearerOptions>` trong `TicketHubApiFactory.cs`.

> **Đoán 2:** Test không chạy Identity — JwtBearer lấy khóa ở đâu để kiểm chữ ký? Vì sao không dùng tiếp `TestAuthHandler` cho test của buổi này?

<details>
<summary>Đã thử</summary>

- `options.Configuration` = issuer + khóa công khai của `TestTokens` → `StaticConfigurationManager`, không tải discovery. Token tự ký bằng khóa riêng tương ứng → chữ ký hợp lệ.
- `TestAuthHandler` thay hẳn scheme JwtBearer → `ClockSkew`, `ValidTypes`, `Audience` không bao giờ chạy trong test → 3 test đỏ ở bước 1 sẽ **xanh giả** (TestAuthHandler cho qua mọi header).
- Thử tạo factory thứ hai riêng cho JWT: cả bộ test sập `The logger is already frozen` (Serilog tĩnh) → đổi factory chung.
</details>

- **Bạn đoán:** `options.Configuration` = issuer + khóa công khai của `TestTokens` → `StaticConfigurationManager`; `TestAuthHandler` thay hẳn scheme JwtBearer → ClockSkew, ValidTypes, Audience không bao giờ chạy trong test.
- *Nhận xét:* đúng cả hai ý. Bổ sung: token được ký bằng **khóa riêng** cặp với khóa công khai đó nên chữ ký hợp lệ, và không gọi mạng tới Identity; hậu quả của `TestAuthHandler` là test **xanh giả** — cấu hình JwtBearer sai vẫn qua.

**Bước 3 — ClockSkew và ValidTypes (mục 2.B, tự viết).** `Auth/AuthExtensions.cs`, `TODO (bước 3)`: `ClockSkew` 30 giây, `ValidTypes` chỉ `at+jwt`.

> **Đoán 3:** Sau khi sửa, token "expired 1 minute ago" và "id token" nhận header `WWW-Authenticate` giống nhau không?

<details>
<summary>Đã thử</summary>

- Hết hạn: `Bearer error="invalid_token", error_description="The token expired at '12/01/2026 07:35:20'"`.
- `typ: JWT`: chỉ `Bearer error="invalid_token"` — **không có mô tả**. Lý do thật chỉ thấy trong log (bước 4): `IDX10257: Token type validation failed. Type: 'JWT'`.
- Token thật của Identity (client `tickethub-tests`) kiểm với `ValidTypes = at+jwt`, `ClockSkew` 30 giây → **hợp lệ**, `typ = at+jwt` (đã thử bằng JWKS của Identity đang chạy).
</details>

- **Bạn đoán:** giống nhau.
- *Nhận xét:* chưa đúng — cùng `401 invalid_token` nhưng chỉ lỗi hết hạn có `error_description`; JwtBearer chỉ dịch một số lỗi quen thuộc (hết hạn, issuer, audience, chữ ký) thành mô tả, lỗi `typ` (`IDX10257`) thì không → lý do thật phải xem log (bước 4).
- **Code lần đầu:** `options.TokenValidationParameters = new TokenValidationParameters { ClockSkew = TimeSpan.FromMinutes(5), ValidTypes = ["at+jwt"] };` → 2 đỏ (expired 1 phút vẫn 200: 5 phút = đúng mặc định) và một lỗi test không bắt: gán `new` **thay cả đối tượng** → mất `NameClaimType = "sub"` đặt ở dòng trên (`User.Identity.Name` = null). Sửa: gán từng thuộc tính trên đối tượng có sẵn, `ClockSkew` 30 giây → 48/49 xanh (còn test của bước 6).

**Bước 4 — log lý do từ chối (mục 2.C, tự viết).** `TODO (bước 4)`: `options.Events = new JwtBearerEvents { OnAuthenticationFailed = ... }`, lấy logger từ `context.HttpContext.RequestServices`, log Warning `"JWT rejected: {Reason}"` với `context.Exception.Message`.

> **Đoán 4:** Trước khi thêm event, chạy app gửi token hết hạn — log có dòng nào nói vì sao 401 không?

<details>
<summary>Đã thử</summary>

- **Không**: JwtBearer log ở mức Information, `appsettings.json` đặt `Microsoft.AspNetCore: Warning` → bị lọc. Chỉ thấy dòng request log `401`.
- Sau khi thêm event (file log `logs/log-*.clef` của test):

```text
IDX10223: Lifetime validation failed. The token is expired. ValidTo (UTC): '12/1/2026 7:35:20 AM', Current time (UTC): '12/1/2026 7:36:20 AM'.
IDX10257: Token type validation failed. Type: 'JWT'. Did not match: validationParameters.TokenTypes: '[PII … is hidden …]'.
IDX10214: Audience validation failed.
IDX10205: Issuer validation failed. Issuer: 'https://evil.example/'. …
IDX10511: Signature validation failed. Keys tried: '… KeyId: 'tickethub-test-key' …'
IDX10503: Signature validation failed. The token's kid is: 'test-key', but did not match any keys …   ← kid lạ
IDX14102: Unable to decode the header …                                                               ← token rác
```
</details>

- **Bạn đoán:** không có dòng nào.
- *Nhận xét:* đúng ý chính — không có dòng nào nói **lý do**. Chính xác hơn: vẫn có dòng request log `HTTP POST … responded 401`, chỉ thiếu lý do; vì JwtBearer log ở mức Information mà `Microsoft.AspNetCore` bị đặt `Warning`.
- **Code:** `OnAuthenticationFailed` lấy logger từ `RequestServices`, `LogWarning(context.Exception, "JWT rejected: {Reason}", context.Exception.Message)` → 18/19 xanh, log có đủ `IDX10257`, `IDX10205`, `IDX10223`, `IDX10511`, `IDX10214`.
- *Nhận xét:* đúng. Truyền thêm `context.Exception` → mỗi lần từ chối ghi cả stack trace (4–11 dòng); token hết hạn xảy ra thường xuyên (client quên refresh) → log ồn. Lý do đã nằm trong `Message` → đã bỏ tham số exception.

**Bước 5 — `RequireScope` (mục 2.D, tự viết).** `TODO (bước 5)`: viết extension `RequireScope(this AuthorizationPolicyBuilder policy, string scope)` (chuyển logic `RequireAssertion` hiện có vào), policy `tickethub.api` dùng `.RequireScope(AuthPolicies.ApiScope)`.

Thử trước: tạm thay bằng `RequireClaim("scope", AuthPolicies.ApiScope)` rồi chạy test.

> **Đoán 5:** Với `RequireClaim`, ba ca `Token_with_api_scope_returns_200` (`"openid tickethub.api"`, `"tickethub.api"`, `"openid profile email tickethub.api"`) ra gì?

<details>
<summary>Đã thử</summary>

- `"tickethub.api"` → **200**; hai ca nhiều scope → **403**. `RequireClaim` so nguyên giá trị claim = cả chuỗi `"openid tickethub.api"` ≠ `"tickethub.api"`.
- Token của `tickethub-tests` (client_credentials, chỉ xin `tickethub.api`) vẫn chạy → lỗi chỉ lộ khi người dùng thật đăng nhập (Postman / SPA xin `openid profile … tickethub.api`). Đổi lại `RequireScope` → xanh.
</details>

- **Bạn đoán:** `"tickethub.api"` → 200, hai ca nhiều scope → 403 — `RequireClaim` so nguyên giá trị claim; token của `tickethub-tests` vẫn chạy, lỗi chỉ lộ khi người dùng đăng nhập thật.
- *Nhận xét:* đúng hoàn toàn, nêu được cả lý do vì sao lỗi này dễ lọt qua khi chỉ thử bằng client_credentials.
- **Code:** `RequireScope` dùng `FindAll("scope").SelectMany(Split(' '))` — tốt hơn bản cũ (`FindFirst`): IdP gửi scope dạng mảng JSON thì JwtBearer tạo nhiều claim `scope`, vẫn đúng. Lỗi: giữ nguyên policy cũ và `AddPolicy` **lần hai cùng tên** → không báo lỗi, bản sau **ghi đè** bản trước (dictionary theo tên) → policy cũ thành code chết, dễ nhầm. Đã xóa bản cũ, chuyển NOTE vào extension → 48/49 xanh.

**Bước 6 — default + fallback policy (mục 2.E, tự viết).**
1. `AuthExtensions`: dựng policy `tickethub.api` một lần (`new AuthorizationPolicyBuilder()...Build()`), dùng cho `AddPolicy`, `SetDefaultPolicy`, `SetFallbackPolicy`.
2. Chạy test (chưa làm bước 3–4 dưới đây).

> **Đoán 6:** Ngoài `backfill-inventory` thành 401 (đúng ý), test `Public_endpoints_stay_anonymous` nào đỏ?

<details>
<summary>Đã thử</summary>

Đỏ hết **6/6** trước khi gắn `AllowAnonymous`. Gắn `.AllowAnonymous()` cho `/`, `/health`, nhóm `/api/events`, hub `/hubs/events`, `MapOpenApi()` → còn **`/swagger/index.html` và `/realtime.html` 401**: đó là **middleware** (Swagger UI, file tĩnh) đứng sau `UseAuthorization`, không phải endpoint → không gắn được `AllowAnonymous`, fallback áp dụng. `/hangfire` cũng vậy. Đường dẫn không tồn tại (`/khong-ton-tai`) → 401 thay vì 404.
</details>

- **Bạn đoán:** đỏ hết 6/6 trước khi gắn `AllowAnonymous`.
- *Nhận xét:* đúng. Điểm đáng nhớ là 6 ca đỏ vì **hai lý do khác nhau**: 4 endpoint (`/`, `/health`, `/api/events`, `/openapi/v1.json`) sửa bằng `AllowAnonymous()`; 2 middleware (`/swagger/index.html`, `/realtime.html`) gắn `AllowAnonymous` không được — phải dời lên trước `UseAuthentication`.

3. `Program.cs`, `TODO (bước 6)`: chuyển `UseSwaggerUI`, `UseHangfireDashboard`, `UseStaticFiles` (trong `if (IsDevelopment())`) lên **trước** `UseAuthentication`; gắn `AllowAnonymous()` cho các endpoint công khai.
4. `OpenApiExtensions.cs`: điều kiện "cần token" đổi thành **không có** `IAllowAnonymous` → Swagger hiện ổ khóa cho cả `backfill-inventory`, `payments/charge` (đã thử: 12 operation có `security`, 3 không: `/`, `/api/events`, `/api/events/{id}`).

Chạy lại cả bộ: **49/49 xanh** (đã thử).

- **Code:** policy dựng một lần + `AddPolicy` / `SetDefaultPolicy` / `SetFallbackPolicy` — đúng; dời cả khối `if (IsDevelopment())` lên trước `UseAuthentication` — đúng (thứ tự `Map...` không ảnh hưởng). Chạy test: **4 đỏ** (`/`, `/health`, `/openapi/v1.json`, `Health_check_reaches_database`).
- *Nhận xét — đã sửa:*
  - Chưa gắn `.AllowAnonymous()` cho `MapGet("/")`, `MapHealthChecks`, `MapHub`, `MapOpenApi()` → 401. Hub không có test nhưng trang realtime sẽ không kết nối được.
  - `OpenApiExtensions`: thiếu dấu `!` → `requiresAuth` **ngược** (endpoint công khai hiện ổ khóa, endpoint cần token thì không). Test không bắt được — chỉ thấy khi mở Swagger.
  - `ListEvents` gắn thêm `.AllowAnonymous()` trong khi nhóm `/api/events` đã có → thừa, đã bỏ.
  - Sau khi sửa: **49/49 xanh**.

**Bước 7 — thử với Identity thật.** Identity chạy (`https://localhost:7026`), TicketHub chạy profile `http` (5200). `.\scripts\get-test-token.ps1`, dán vào `@token` trong `TicketHub.Api.http`, gửi các request mục "Xác thực chi tiết (buổi #61)":

| Request | Kết quả mong đợi |
|---|---|
| Không token | 401, `WWW-Authenticate: Bearer` |
| Token thật | 200 |
| Token + `x` cuối chữ ký | 401 `The signature is invalid`; log Warning `JWT rejected: IDX10511 …` |
| `backfill-inventory` không token | 401 |
| Mở `/swagger`, `/hangfire`, `/realtime.html` trên trình duyệt | Vẫn mở được |

**Kết quả (TicketHub của bạn, cổng 5200, Identity thật):**

```text
/  /health  /openapi/v1.json  /swagger/index.html  /realtime.html  /hangfire  /api/events  → 200
POST /hubs/events/negotiate                          → 200
POST /api/dev/booking/backfill-inventory (không token) → 401 Bearer
POST /api/dev/organizers/me  (không token)           → 401
POST /api/dev/organizers/me  (token thật)            → 200 {"sub":"tickethub-tests","created":false}
POST /api/dev/organizers/me  (token + "x")           → 401 Bearer error="invalid_token", error_description="The signature is invalid"
log: JWT rejected: IDX10511: Signature validation failed. Keys tried: 'Microsoft.IdentityModel.Tokens.X509SecurityKey, KeyId: '079F4742…
Swagger: ổ khóa ở 12 operation, không khóa: GET /, GET /api/events, GET /api/events/{id}
```

- Lần đầu chỉ Hangfire mở được: `/`, `/health`, `/openapi/v1.json` → 401 (Swagger báo `Failed to load API definition … 401 /openapi/v1.json`). Nguyên nhân: VS chạy lại **DLL cũ** (build trước khi thêm `AllowAnonymous` — trong DLL chỉ có 2 chỗ gọi `AllowAnonymous`, bản đúng có 4). Rebuild Solution → đúng hết. Bài học: sửa file ngoài VS rồi bấm chạy lại, kiểm tra app có thật sự build lại không.
- Khóa ký thật của Identity là `X509SecurityKey` (chứng chỉ) — test dùng `RsaSecurityKey`; JwtBearer xử lý như nhau.

**Kết quả buổi:** 401 không token, 403 thiếu scope, 200 hợp lệ — `JwtAuthenticationTests` chứng minh, chạy trên cấu hình JwtBearer thật.

---

## 4. Bẫy thường gặp (→ README mục 4.A–G)

### A. Tin `ClockSkew` mặc định
5 phút "ân hạn" sau `exp` — token lộ sống thêm 5 phút, test "token hết hạn" viết với hạn vừa qua 1 phút vẫn xanh giả. Đặt 30 giây – 1 phút.

### B. Không kiểm `typ`
Token khác loại cùng khóa ký (id token, logout token) có thể lọt nếu aud trùng. `ValidTypes = ["at+jwt"]` khi IdP phát hành `at+jwt` (soi token thật trước — có IdP vẫn dùng `JWT` cho access token).

### C. `RequireClaim("scope", …)`
So nguyên chuỗi → chỉ đúng với token một scope; test bằng client_credentials (một scope) thì không lộ. Tách chuỗi theo dấu cách.

### D. Quên `RequireAuthorization`, không có fallback
Endpoint mở cho mọi người (đã gặp: hai endpoint dev). Fallback policy → mặc định đóng, chỗ công khai ghi `AllowAnonymous()`.

### E. Fallback chặn cả middleware đứng sau `UseAuthorization`
Swagger UI, Hangfire dashboard, file tĩnh → 401. Đặt chúng trước `UseAuthentication` (file tĩnh vốn nên đứng sớm); hoặc dùng dạng endpoint (`MapHangfireDashboard().AllowAnonymous()`…).

### F. Gán `new TokenValidationParameters` trong `AddJwtBearer`
Thay cả đối tượng → mất mọi thứ đặt trước đó (`NameClaimType`, giá trị mặc định của JwtBearer), test thường không bắt được. Sửa **từng thuộc tính** trên `options.TokenValidationParameters` có sẵn. (Gặp khi làm bước 3.)

### G. Test xác thực bằng handler giả
`TestAuthHandler` tiện cho test nghiệp vụ nhưng bỏ qua toàn bộ JwtBearer → cấu hình sai vẫn xanh. Test xác thực phải đi qua JwtBearer thật (token tự ký + `options.Configuration`).

---

## 5. Câu hỏi tự kiểm tra (→ README mục 5, câu 4–6)

**Câu hỏi 4:** JwtBearer kiểm những gì trong một access token, theo thứ tự nào, lấy khóa ở đâu và có gọi Identity cho mỗi request không? `ClockSkew` mặc định bao nhiêu, vì sao nên giảm?

- **Trả lời**:
  - JwtBearer (xác thực) kiểm: `typ` (nếu đặt `ValidTypes`) → **chữ ký** bằng khóa công khai có `kid` trùng → `iss` = issuer của discovery → `aud` chứa `Audience` → hạn (`nbf` .. `exp` ± `ClockSkew`). Đạt → `HttpContext.User` có claim; không đạt → Fail, 401 `invalid_token`. **Policy / scope không phải việc của JwtBearer** — đó là authorization middleware chạy sau, trả 403.
  - Khóa: lần đầu tải `/.well-known/openid-configuration` → `jwks_uri` → JWKS, **cache** (tải lại sau 24 giờ hoặc gặp `kid` lạ). Mỗi request kiểm **cục bộ**, **không** gọi Identity — vì vậy token bị thu hồi ở Identity vẫn dùng được ở API tới khi hết hạn (#60).
  - `ClockSkew` mặc định **5 phút**: bù lệch đồng hồ giữa Identity và API, nhưng 5 phút = token sống thêm 1/3 so với 15 phút, token lộ dùng được lâu hơn, test "token vừa hết hạn" xanh giả. Máy chủ đồng bộ NTP lệch vài giây → 30 giây.
  - *Nhận xét:* đúng `typ`, `iss`, `aud`, hạn và ý ClockSkew. Thiếu **chữ ký** — bước quan trọng nhất (không có nó ai cũng tự tạo token được). "Policy" thuộc authorization chứ không phải JwtBearer (401 vs 403). "Có gọi Identity mỗi request" — **sai**: chỉ tải discovery + JWKS rồi cache, kiểm cục bộ.

**Câu hỏi 5:** Default policy và fallback policy khác nhau thế nào? Bật fallback policy rồi thì những chỗ nào phải xử lý thêm, và vì sao Swagger UI vẫn 401 dù đã gắn `AllowAnonymous` cho `MapOpenApi`?

- **Trả lời**:
  - **Default policy**: dùng khi endpoint có `RequireAuthorization()` / `[Authorize]` **không tên** (mặc định: chỉ cần đã xác thực). **Fallback policy**: dùng khi endpoint **không có** metadata authorize nào, và cả request **không khớp endpoint** (mặc định `null` = cho qua). `AllowAnonymous()` bỏ qua cả hai.
  - Không fallback → quên `RequireAuthorization` là endpoint mở toàn bộ (TicketHub: `backfill-inventory`, `payments/charge`). Có fallback → **mặc định đóng**, quên thì lỗi an toàn (401).
  - Phải xử lý thêm khi bật fallback: (1) gắn `AllowAnonymous()` cho mọi endpoint công khai — `/`, `/health`, `/api/events`, hub SignalR, `MapOpenApi`; (2) middleware đứng sau `UseAuthorization` (Swagger UI, Hangfire dashboard, file tĩnh) dời lên trước `UseAuthentication`; (3) chỗ suy luận "cần token" theo `IAuthorizeData` (OpenAPI transformer) đổi thành "không có `IAllowAnonymous`"; (4) đường dẫn không tồn tại trả 401 thay vì 404.
  - Swagger UI vẫn 401 vì nó là **middleware** (`UseSwaggerUI`), không phải endpoint → không có chỗ gắn `AllowAnonymous`; request `/swagger/index.html` không khớp endpoint nào → fallback áp dụng. `AllowAnonymous` trên `MapOpenApi` chỉ mở `/openapi/v1.json`. Sửa: đặt `UseSwaggerUI` trước `UseAuthentication`.
  - *Nhận xét:* phần định nghĩa default / fallback và ý "mặc định đóng" đúng, đủ. Thiếu hai ý còn lại của câu hỏi: danh sách chỗ phải xử lý thêm (chỉ nêu `AllowAnonymous`, chưa nêu middleware, OpenAPI) và **vì sao Swagger UI vẫn 401** (middleware không phải endpoint) — chính là lỗi gặp ở bước 6.

**Câu hỏi 6:** Vì sao test xác thực không nên dùng `TestAuthHandler`? Test của TicketHub tự ký token thế nào mà JwtBearer chấp nhận, và cách đó còn kiểm được những gì của cấu hình thật?

- **Trả lời**:
  - `TestAuthHandler` **thay hẳn** scheme JwtBearer: có header là coi như đăng nhập → audience, issuer, chữ ký, hạn token, `ClockSkew`, `ValidTypes` không bao giờ chạy trong test → cấu hình sai vẫn **xanh giả** (bước 1: 3 lỗ hổng có thật mà test cũ không thấy). Vẫn hợp với test nghiệp vụ thuần, nhưng không dùng để test xác thực.
  - Tự ký: `TestTokens` sinh cặp khóa RSA lúc chạy test, ký token bằng **khóa riêng** (RS256, `typ at+jwt`, `iss`, `aud`, `scope`, `sub`, `exp` tùy chọn). `TicketHubApiFactory` đặt `JwtBearerOptions.Configuration` = issuer + **khóa công khai** tương ứng → `StaticConfigurationManager`, không gọi Identity → chữ ký hợp lệ.
  - Kiểm được cấu hình thật vì chỉ **nguồn khóa** bị thay: `Audience`, issuer, chữ ký (khóa khác → 401), `ClockSkew`, `ValidTypes`, `MapInboundClaims` / `NameClaimType`, policy (scope, default, fallback, `AllowAnonymous`), thứ tự middleware — đều là code của `Program.cs` / `AuthExtensions`. Không kiểm được: tải discovery / JWKS thật từ Identity (bước 7 chạy tay).
  - *Nhận xét:* đúng ý 1 (thiếu issuer, chữ ký và hậu quả "xanh giả"). Chưa trả lời ý 2 (tự ký thế nào: khóa riêng ký, khóa công khai đưa vào `options.Configuration`) — đã trả lời ở Đoán 2 — và ý 3 (kiểm được gì: cả policy, `AllowAnonymous`, thứ tự middleware chứ không chỉ JwtBearer; không kiểm được tải JWKS thật).

---

## 6. Checklist (→ README mục 6)

- [x] **Buổi 61:** ⭐ Nâng cấp xác thực của #49: AddJwtBearer chi tiết, kiểm tra audience / scope, policy-based authorization
