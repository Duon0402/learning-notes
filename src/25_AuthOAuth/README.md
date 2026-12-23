# Mục 25: Auth — OAuth2 / OpenID Connect (ôn project Identity)

> Roadmap: [roadmap.sh/aspnet-core](https://roadmap.sh/aspnet-core) → Microservices · Auth · Kế hoạch TECH: buổi #60–61
>
> Phiên bản: Identity — OpenIddict 7.7.1 trên .NET 9 (`https://localhost:7026`); TicketHub — .NET 10, `Microsoft.AspNetCore.Authentication.JwtBearer` 10.0.14. Buổi 60 ôn **phía cấp token** (chính project Identity, chỉ gọi endpoint, không sửa code); buổi 61 ôn **phía nhận token** (TicketHub — repo [TicketHub](https://github.com/Duon0402/TicketHub)). Hàm hỗ trợ PowerShell: [oauth-helpers.ps1](oauth-helpers.ps1).
>
> Tra nhanh: [CHEATSHEET.md](CHEATSHEET.md)

---

## 1. Mục tiêu bài học (Why & What)

- **Vấn đề giải quyết**:
  - *(Buổi 60)* Phân biệt **OAuth2** (cấp quyền gọi API) và **OpenID Connect** (đăng nhập — biết người dùng là ai); bốn vai trò và hai loại client.
  - *(Buổi 60)* Vẽ và tự chạy bằng tay hai flow Identity đang dùng: **Authorization Code + PKCE** (người dùng) và **Client Credentials** (máy với máy); cộng **Refresh Token** xoay vòng.
  - *(Buổi 60)* Đọc từng phần của JWT và **giải thích từng claim** trong access token / id token thật do Identity cấp.
  - *(Buổi 61)* Biết JwtBearer kiểm **những gì** trong token, giá trị mặc định nào nguy hiểm (`ClockSkew` 5 phút, không kiểm `typ`), và đọc được lý do từ chối (`WWW-Authenticate`, log).
  - *(Buổi 61)* Viết policy kiểm scope đúng cách (scope là **một chuỗi**), dùng **default policy** và **fallback policy** để endpoint quên `RequireAuthorization` vẫn được bảo vệ.
  - *(Buổi 61)* Test xác thực bằng **token tự ký** đi qua đúng cấu hình JwtBearer của app.

- **Vị trí trong lộ trình**:
  - Dựa trên mục 14 / TicketHub buổi 49 (JwtBearer cơ bản: `Authority`, `Audience`, policy scope / organizer, 401 / 403 / 404), mục 22 (integration test bằng `WebApplicationFactory` + Testcontainers), mục 24 (API trong container nối Identity: `Authority` vs `MetadataAddress`).
  - Sau mục này: tách Notification thành service (#62) — service mới nhận token như TicketHub; API Gateway YARP + xác thực tập trung (#66) dùng lại `RequireScope` và scope cho từng service.

---

## 2. Bản chất kỹ thuật & Cơ chế bên dưới (Under the Hood)

### A. OAuth2 và OpenID Connect (buổi 60)

| | OAuth2 | OpenID Connect (OIDC) |
|---|---|---|
| Trả lời câu hỏi | Client **được làm gì** với API (ủy quyền) | Người dùng **là ai** (xác thực) |
| Kết quả chính | **Access token** — gửi cho API | **ID token** — cho client đọc |
| Kích hoạt | Mọi request token | Scope `openid` |
| Thêm gì | — | ID token, `/connect/userinfo`, discovery, `nonce`, logout |

Bốn vai trò — trong hệ thống của bạn:

| Vai trò | Là | Ví dụ |
|---|---|---|
| Resource owner | Người có dữ liệu | Bạn (tài khoản trên Identity) |
| Client | App muốn gọi API thay mặt người dùng / chính nó | `spa-demo`, `tickethub-postman`, `tickethub-tests` |
| Authorization server | Cấp token | **Identity** (`https://localhost:7026`) |
| Resource server | API kiểm token | `demo-api`, **TicketHub** (`aud = tickethub-api`) |

### B. Client public và confidential (buổi 60)

| | Public | Confidential |
|---|---|---|
| Giữ được secret? | **Không** (code chạy trên máy người dùng: SPA, mobile, Postman) | **Có** (chạy trên server) |
| Chứng minh mình là ai | **PKCE** (mỗi lần một bí mật dùng một lần) | `client_secret` (hoặc `private_key_jwt`) |
| Flow | Authorization Code + PKCE, Refresh | Client Credentials (Identity: chỉ cho confidential) |

Client của Identity (khai báo trong `appsettings*.json`, `ClientCatalog` kiểm tra lúc khởi động, `ClientCatalogSynchronizer` đồng bộ vào DB):

| Client | Loại | Grant | Scope |
|---|---|---|---|
| `spa-demo` | public | authorization_code, refresh_token | openid profile email offline_access api.read api.write |
| `tickethub-postman` | public | authorization_code, refresh_token | openid profile email offline_access tickethub.api |
| `tickethub-tests` | confidential | client_credentials | tickethub.api |
| `worker-demo` | confidential | client_credentials | api.read |
| `maintenance` | confidential | client_credentials | admin.prune |

`ClientCatalog` từ chối: client public có secret hoặc client_credentials; redirect URI không phải https (trừ loopback); `offline_access` mà không có grant refresh_token.

### C. Authorization Code + PKCE — người dùng đăng nhập (buổi 60)

Identity bật bằng `AllowAuthorizationCodeFlow()` + `RequireProofKeyForCodeExchange()` (bắt buộc PKCE cho **mọi** client), bỏ phương thức `plain` → chỉ `S256` (`AppOpenIddictServiceCollectionExtensions.cs`).

```mermaid
sequenceDiagram
    participant U as Trình duyệt
    participant C as Client (spa-demo)
    participant I as Identity
    participant A as API
    C->>C: tạo code_verifier, code_challenge = BASE64URL(SHA256(verifier))
    C->>U: chuyển tới /connect/authorize?code_challenge=...&state=...
    U->>I: GET /connect/authorize
    I->>U: chưa đăng nhập: chuyển tới /Account/Login
    U->>I: đăng nhập, đồng ý (Consent)
    I->>U: chuyển tới redirect_uri?code=...&state=...
    U->>C: code
    C->>I: POST /connect/token (code + code_verifier)
    I->>I: SHA256(verifier) == challenge đã lưu?
    I->>C: access_token, id_token, refresh_token
    C->>A: Authorization: Bearer access_token
```

Trong code Identity:

| Bước | Chỗ xử lý |
|---|---|
| `/connect/authorize` | `AuthorizationController.Authorize`: chưa có cookie đăng nhập → lưu yêu cầu, chuyển tới Login; đã đồng ý trước đó → cấp code luôn; chưa → trang `/Consent` |
| Đồng ý | `Accept`: tạo authorization **Permanent** (lần sau không hỏi lại), `SignIn` → OpenIddict cấp code |
| `/connect/token` | `TokenController.Exchange`: OpenIddict đã kiểm PKCE, `redirect_uri`, code dùng một lần; controller kiểm lại người dùng (bị xóa / khóa → `invalid_grant`) rồi **dựng lại claim từ DB** |

- **`state`**: client tự sinh, so lại khi nhận code → chống CSRF (kẻ khác nhét code của họ vào phiên của bạn).
- **PKCE** chống **đánh cắp code**: code lộ (log, app khác bắt redirect) cũng vô dụng nếu không có `code_verifier` — thứ chưa bao giờ rời client.
- Code sống **5 phút**, dùng **một lần**.

### D. Client Credentials — máy với máy (buổi 60)

```mermaid
sequenceDiagram
    participant W as Client (tickethub-tests)
    participant I as Identity
    participant A as API (TicketHub)
    W->>I: POST /connect/token grant_type=client_credentials, client_id, client_secret, scope
    I->>W: access_token (không refresh token)
    W->>A: Authorization: Bearer access_token
```

- Không có người dùng → `sub` = `client_id`; không đăng nhập, không consent, không refresh token (hết hạn thì xin lại bằng secret).
- `TokenController` → `PrincipalFactory.CreateForClientAsync`: `sub` = client_id, `name` = tên hiển thị của client.

### E. Cấu trúc JWT (buổi 60)

`header.payload.signature` — mỗi phần Base64url. Header + payload **chỉ mã hóa base64, không bí mật**: ai cầm token cũng đọc được.

| Phần | Nội dung (token thật của Identity) |
|---|---|
| Header | `{"alg":"RS256","kid":"079F47…162C","x5t":"B59H…Fiw","typ":"at+jwt"}` |
| Payload | Các claim (mục G) |
| Signature | RSA-SHA256 trên `header.payload` bằng **khóa riêng** của Identity |

- `kid` chỉ khóa nào trong **JWKS** (`/.well-known/jwks`) dùng để kiểm chữ ký — API tải JWKS qua discovery, không cần gọi Identity cho từng request.
- `typ`: `at+jwt` = access token (RFC 9068), `JWT` = id token → API có thể từ chối id token gửi nhầm làm access token.
- Identity gọi `DisableAccessTokenEncryption()` → access token là JWT ký nhưng **không mã hóa** (API đọc được). Refresh token và code **mã hóa** (JWE — 5 phần, đã thử: refresh token dài 3325 ký tự, 5 phần) → chỉ Identity đọc.

### F. Ba loại token (buổi 60)

| | Access token | ID token | Refresh token |
|---|---|---|---|
| Cho ai | **API** | **Client** | **Identity** (client cất giữ) |
| Định dạng (Identity) | JWT ký (`at+jwt`) | JWT ký (`JWT`) | Mã hóa (JWE) |
| `aud` | API (`tickethub-api`, `demo-api`) | `client_id` | — |
| Sống (Identity) | 15 phút | 15 phút | 14 ngày |
| Khi nào có | Luôn | Có scope `openid` | Có `offline_access` + grant refresh_token |
| Gửi đi đâu | Header `Authorization: Bearer` | Không gửi cho API | Chỉ `/connect/token` |

ID token **không** dùng để gọi API (sai `aud`, sai mục đích). Access token **không** để client đọc thông tin người dùng (dùng id token / userinfo).

### G. Claim trong token (đọc từ token thật) (buổi 60)

Access token của người dùng (scope `openid profile email offline_access api.read`, client `spa-demo`):

```json
{"iss":"https://localhost:7026/","exp":1796099261,"iat":1796098361,"aud":"demo-api",
 "scope":"openid profile email offline_access api.read","jti":"f784802c-…",
 "sub":"4c4d5587-2c6d-4bad-90d4-419e6cf16018","oi_prst":"spa-demo","oi_au_id":"2e92cfd6-…",
 "client_id":"spa-demo","oi_tkn_id":"fbdf188d-…"}
```

| Claim | Nghĩa | Ai đặt / từ đâu |
|---|---|---|
| `iss` | Ai phát hành | Cấu hình `OpenIddict:Issuer` (cứng `https://localhost:7026/`) |
| `exp`, `iat` | Hết hạn / phát hành lúc (giây Unix) | OpenIddict; `exp - iat` = 900 = 15 phút |
| `aud` | Token dành cho API nào | Scope → resource: `api.read` → `demo-api`, `tickethub.api` → `tickethub-api` (`PrincipalFactory`: `ListResourcesAsync` + `SetResources`) |
| `scope` | Quyền đã được cấp (**một chuỗi**, cách bằng dấu cách) | Scope xin ∩ scope được phép ∩ đã đồng ý |
| `sub` | **Ai** — id người dùng (Guid), hoặc client_id nếu client credentials | `PrincipalFactory`; ổn định, dùng làm khóa trong app (TicketHub: `organizers.sub`) |
| `client_id` | App nào xin token | OpenIddict |
| `jti` | Id duy nhất của token (chống phát lại) | OpenIddict |
| `oi_prst` | "Presenter" — client được phép trình token | OpenIddict (riêng) |
| `oi_au_id` | Id **authorization** (lần đồng ý) trong DB | OpenIddict — các token cấp từ cùng một lần đồng ý có chung id này |
| `oi_tkn_id` | Id bản ghi token trong DB | OpenIddict — để thu hồi, kiểm reuse |

ID token cùng lần đăng nhập (khác biệt):

```json
{"aud":"spa-demo","sub":"4c4d…","name":"…@test.local","email":"…@test.local","email_verified":true,
 "azp":"spa-demo","nonce":"xyz","at_hash":"_pdr9rED-G6xwTP0QYk8Vg", …}
```

| Claim | Nghĩa |
|---|---|
| `aud` = `client_id` | ID token dành cho **client**, không phải API |
| `name`, `email`, `email_verified` | Có khi được cấp scope `profile` / `email`; **chỉ** nằm trong id token (`PrincipalFactory.SetDestinations` — danh sách cho phép) |
| `azp` | Authorized party — client nhận token |
| `nonce` | Client gửi lúc authorize, kiểm lại trong id token → chống phát lại id token |
| `at_hash` | Băm nửa trái của access token → id token và access token đi cùng nhau |

Không có claim `role`: Identity chỉ **xác thực**; mỗi app tự phân quyền theo `sub` (TicketHub: bảng `events.organizers`).

### H. Refresh token xoay vòng và phát hiện dùng lại (buổi 60)

- Đổi refresh token → nhận access token **mới** + refresh token **mới** (rolling); token cũ bị đánh dấu đã dùng.
- Dùng lại refresh token **cũ** → `invalid_grant` **và** OpenIddict thu hồi cả chuỗi (cùng `oi_au_id`) → token mới nhất cũng chết. Lý do: hai bên cùng cầm một refresh token = có kẻ đánh cắp, không biết ai là chủ thật → khóa hết, người dùng đăng nhập lại.
- Tương tự với **authorization code**: đổi code lần hai → `already redeemed` và token đã cấp từ code đó bị thu hồi (RFC 6749 §4.1.2 khuyến nghị).
- Identity: khoảng cho phép dùng lại (leeway) mặc định 30 giây (bản test đặt 0); refresh token sống 14 ngày; mỗi lần refresh **dựng lại claim từ DB** → đổi tên người dùng thì token sau có tên mới.
- `spa-demo` (`oidc-client-ts`): `automaticSilentRenew` dùng refresh token ~60 giây trước khi hết hạn; lưu token ở `sessionStorage`; đăng xuất gọi `/connect/revocation` rồi `/connect/endsession`.

### I. JwtBearer kiểm token thế nào (buổi 61)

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

Khóa và issuer lấy từ đâu: lần đầu JwtBearer tải `Authority/.well-known/openid-configuration` rồi `jwks_uri`, **cache** lại (tự tải lại sau 12 giờ hoặc khi gặp `kid` lạ). Mỗi request kiểm **cục bộ**, không gọi Identity.

| Tham số (`TokenValidationParameters`) | Mặc định | Ghi chú |
|---|---|---|
| `ValidateIssuer` / `ValidIssuer` | bật / lấy từ discovery | Token của server khác → `IDX10205` |
| `ValidateAudience` / `ValidAudience` | bật / `options.Audience` | Token cho API khác → `IDX10214` |
| `ValidateLifetime` + **`ClockSkew`** | bật + **5 phút** | Token hết hạn vẫn được nhận **thêm 5 phút** |
| Chữ ký | luôn kiểm | Khóa sai → `IDX10511`; `kid` không có trong JWKS → `IDX10503` |
| **`ValidTypes`** | **rỗng = không kiểm** | Token `typ: JWT` (id token) vẫn được nhận nếu aud khớp |
| `ValidAlgorithms` | rỗng = mọi thuật toán khóa hỗ trợ | Token không ký (`alg: none`) luôn bị từ chối |
| `NameClaimType` | `ClaimTypes.Name` (URI dài `http://schemas.xmlsoap.org/ws/2005/05/identity/claims/name`) | TicketHub tắt map claim nên đặt `sub` |

`MapInboundClaims = false` (buổi #49): giữ nguyên tên claim `sub`, `scope` thay vì đổi sang URI dài của WS-Federation.

### J. ClockSkew và ValidTypes — hai mặc định nên siết (buổi 61)

- **ClockSkew** bù lệch đồng hồ giữa Identity và API. 5 phút là quá rộng với access token 15 phút (thêm 33% đời token). Máy chủ dùng NTP lệch vài giây → **30 giây** là đủ.
- **ValidTypes = `at+jwt`**: Identity ký access token với `typ: at+jwt` (RFC 9068), id token với `typ: JWT` (buổi #60). Kiểm `typ` chặn việc dùng **id token** (hay token khác cùng khóa ký) làm access token. Với Identity hiện tại id token có `aud = client_id` nên đã bị Audience chặn — `ValidTypes` là lớp phòng thủ thứ hai, khi một client có tên trùng audience hay IdP đổi cách đặt `aud`.

### K. Đọc lý do bị từ chối (buổi 61)

| Ở đâu | Thấy gì |
|---|---|
| Header `WWW-Authenticate` của response 401 | `Bearer error="invalid_token", error_description="The token expired at '…'"` — mô tả ngắn, có khi chỉ `invalid_token` (typ sai, token rác) |
| Log | JwtBearer tự log "Failed to validate the token" ở mức **Information**, category `Microsoft.AspNetCore.Authentication…` — TicketHub đặt `Microsoft.AspNetCore: Warning` nên **không thấy** |
| `JwtBearerEvents.OnAuthenticationFailed` | `context.Exception.Message` đầy đủ (`IDX10223 … ValidTo … Current time …`) → tự log Warning |

Một số giá trị bị giấu (`[PII … is hidden]`, `The audience '(null)' is invalid`): IdentityModel không ghi dữ liệu cá nhân vào thông báo lỗi. Bật `IdentityModelEventSource.ShowPII = true` **chỉ khi debug trên máy**.

Các event khác của JwtBearer: `OnMessageReceived` (lấy token từ chỗ khác — vd. query `access_token` cho SignalR), `OnTokenValidated` (kiểm thêm / thêm claim sau khi token hợp lệ), `OnChallenge` (tùy biến response 401), `OnForbidden` (403).

### L. Policy kiểm scope (buổi 61)

- `scope` trong token Identity là **một chuỗi** cách bằng dấu cách: `"openid profile email tickethub.api"`.
- `RequireClaim("scope", "tickethub.api")` so **nguyên chuỗi** → chỉ đúng khi token có **đúng một** scope. Token người dùng thật (nhiều scope) bị 403.
- Đúng: tách chuỗi rồi kiểm (`RequireAssertion`), gói thành extension `RequireScope(...)` để dùng lại cho nhiều scope / nhiều service (#66 gateway).
- Một số IdP gửi scope dạng **mảng** hoặc claim tên `scp` (Azure AD) → đọc tài liệu IdP, soi token thật.

### M. Default policy và fallback policy (buổi 61)

| | Áp dụng cho | Mặc định của ASP.NET Core |
|---|---|---|
| **Policy có tên** | `RequireAuthorization("tên")` | — |
| **Default policy** | `RequireAuthorization()` / `[Authorize]` **không** tên | Chỉ cần đã xác thực |
| **Fallback policy** | Endpoint **không** có metadata authorize **và** request không khớp endpoint nào | `null` = cho qua |
| `AllowAnonymous()` | Bỏ qua mọi policy (kể cả fallback) | — |

- Không fallback: quên `RequireAuthorization` = **endpoint mở toàn bộ** (TicketHub: `POST /api/dev/booking/backfill-inventory`, `/api/dev/payments/charge` — đã thử: gọi không token → 200).
- Có fallback = **mặc định đóng**: chỗ công khai phải ghi rõ `AllowAnonymous()` → quên thì lỗi an toàn (401), không lỗi nguy hiểm (lộ API).
- Fallback áp dụng cả cho **middleware đứng sau `UseAuthorization`** (không phải endpoint): Swagger UI, Hangfire dashboard, file tĩnh → bị 401. Cách sửa: đặt chúng **trước** `UseAuthentication`. Đường dẫn không tồn tại cũng thành 401 thay vì 404 (không lộ route nào có thật).

### N. Test xác thực bằng token tự ký (buổi 61)

`TestAuthHandler` (cũ) thay **hẳn** JwtBearer → test không kiểm được audience, hạn token, `typ`, ClockSkew. Cách mới:

```
TestTokens  ──ký bằng khóa RSA sinh lúc chạy test──►  token giống Identity (RS256, at+jwt, iss, aud, scope, sub)
TicketHubApiFactory  ──options.Configuration = { Issuer, SigningKeys = khóa công khai đó }──►  JwtBearer của Program.cs
```

- Có `options.Configuration` → JwtBearer dùng `StaticConfigurationManager`, **không gọi mạng** tới Identity; mọi kiểm tra còn lại (Audience, ClockSkew, ValidTypes, policy) là cấu hình **thật** của app.
- Một tiến trình test chỉ dựng được **một** app TicketHub: Serilog dùng logger tĩnh (`CreateBootstrapLogger`) → app thứ hai báo `The logger is already frozen` (đã gặp khi soạn bài với factory thứ hai) → mọi test dùng chung `TicketHubApiFactory`.

---

## 3. Code & Kịch Bản Thực Hành (Code & Verify)

### A. Chạy hai flow bằng tay trên Identity (buổi 60)

**Đã tạo sẵn:** `src/25_AuthOAuth/oauth-helpers.ps1` — `New-Pkce` (tạo cặp PKCE), `Read-Jwt` (giải mã header / payload), `ConvertFrom-UnixTime` (đổi `exp` sang giờ VN). Đã kiểm `New-Pkce` bằng bộ dữ liệu mẫu của RFC 7636.

Chạy trong **PowerShell** (không phải cmd), ở thư mục gốc learning-notes. Identity đang chạy (`https://localhost:7026`).

**Bước 0 — nạp hàm hỗ trợ.**

```powershell
. .\src\25_AuthOAuth\oauth-helpers.ps1
$id = "https://localhost:7026"
```

**Bước 1 — discovery.** Client không cần cấu hình tay từng địa chỉ — đọc một tài liệu:

> **Đoán 1:** Trong `/.well-known/openid-configuration`, `grant_types_supported` và `code_challenge_methods_supported` liệt kê gì? Scope `tickethub.api` có trong `scopes_supported` không?

```powershell
$d = Invoke-RestMethod "$id/.well-known/openid-configuration"
$d | Select-Object issuer, token_endpoint, jwks_uri, grant_types_supported, code_challenge_methods_supported, scopes_supported
Invoke-RestMethod $d.jwks_uri | ConvertTo-Json -Depth 5
```

<details>
<summary>Đã thử</summary>

- `grant_types_supported`: `authorization_code`, `refresh_token`, `client_credentials` — không implicit, không password (đã bỏ trong OAuth 2.1).
- `code_challenge_methods_supported`: **chỉ `S256`** — Identity bỏ `plain`.
- `scopes_supported`: `openid`, `offline_access`, `profile`, `email` — **không** có `tickethub.api` / `api.read`: scope API lưu trong DB, không khai báo ở cấp server, nên discovery không liệt kê (vẫn dùng được).
- JWKS: một khóa `RSA`, `use: sig`, `alg: RS256`, `kid` trùng với `kid` trong header token.
</details>

**Kết quả (chạy trên Identity 7026):** `issuer` = `https://localhost:7026/`, `grant_types_supported` = `authorization_code, refresh_token, client_credentials`, `code_challenge_methods_supported` = `S256`, `scopes_supported` = `openid, offline_access, profile, email`; JWKS một khóa `RSA / sig / RS256`, `kid` = `079F4742…162C`.

- **Đoán 1 (Claude trả lời):** ba grant authorization_code, refresh_token, client_credentials; chỉ S256; `tickethub.api` **không** có trong `scopes_supported` (scope API lưu trong DB) → đúng như kết quả.

**Bước 2 — Client Credentials.** Lấy token cho `tickethub-tests` (secret đọc từ user-secrets của Identity, không in ra):

```powershell
$line = dotnet user-secrets list --project "D:\MyData\MyProjects\Identity\src\Identity.Server" | Where-Object { $_ -like "Clients:tickethub-tests:ClientSecret*" }
$secret = ($line -split " = ", 2)[1]
$cc = Invoke-RestMethod -Method Post "$id/connect/token" -Body @{ grant_type = "client_credentials"; client_id = "tickethub-tests"; client_secret = $secret; scope = "tickethub.api" }
$cc | Get-Member -MemberType NoteProperty | Select-Object Name
Read-Jwt $cc.access_token 0
Read-Jwt $cc.access_token
```

> **Đoán 2:** Response có những token nào? `sub` và `aud` trong access token là gì?

<details>
<summary>Đã thử</summary>

- Chỉ `access_token`, `token_type`, `expires_in` — **không** refresh token, **không** id token.
- Payload: `"aud":"tickethub-api"` (từ scope `tickethub.api`), `"sub":"tickethub-tests"` (= client_id — không có người dùng), `"name":"TicketHub tests"` (tên hiển thị của client), `scope`, `client_id`, `oi_prst`, `oi_tkn_id`, `iss`, `exp`, `iat`, `jti`. Không có `oi_au_id` (không có lần đồng ý nào).
- Thêm (bản test): client credentials xin thêm scope `openid` → Identity trả **cả id_token** (`aud` = client, `sub` = client) — id token cho một cái máy, không ý nghĩa; client credentials không nên xin `openid`.
</details>

**Kết quả (chạy trên Identity 7026):**

```text
access_token, expires_in, token_type          ← expires_in: 899
header : {"alg":"RS256","kid":"079F4742…162C","x5t":"B59H…Fiw","typ":"at+jwt"}
payload: {"iss":"https://localhost:7026/","exp":1796110689,"iat":1796109789,"aud":"tickethub-api",
          "scope":"tickethub.api","jti":"3b2e0566-…","sub":"tickethub-tests","name":"TicketHub tests",
          "oi_prst":"tickethub-tests","client_id":"tickethub-tests","oi_tkn_id":"c00ac55a-…"}
exp - iat = 900 (15 phút), exp = 01/12/2026 14:38:09 +07:00
```

Thử thêm ba lỗi:

| Gửi | Kết quả |
|---|---|
| Secret sai | `401 invalid_client: The specified client credentials are invalid.` |
| Scope `api.read` (client không được phép) | `400 invalid_request: This client application is not allowed to use the specified scope.` |
| `spa-demo` (public, không secret) xin client_credentials | `400 invalid_request: The 'client_secret' or 'client_assertion' parameter must be specified when using the client credentials grant.` |

- **Đoán 2 (Claude trả lời):** chỉ access token (không có người dùng → không id token; không refresh token vì có secret thì xin lại lúc nào cũng được); `sub` = `tickethub-tests` (client_id), `aud` = `tickethub-api` (resource gắn với scope `tickethub.api`) → đúng.

**Bước 3 — Authorization Code + PKCE bằng tay.** Dùng client `spa-demo` (public). `redirect_uri` là `http://localhost:5173/callback` — spa-demo không cần chạy: trình duyệt báo không kết nối được, nhưng **thanh địa chỉ** có sẵn `code` (code không rời máy bạn).

```powershell
$pkce = New-Pkce
$state = [guid]::NewGuid().ToString("N")
$redirect = "http://localhost:5173/callback"
$scope = "openid profile email offline_access api.read"
$url = "$id/connect/authorize?client_id=spa-demo&response_type=code&redirect_uri=$([uri]::EscapeDataString($redirect))&scope=$([uri]::EscapeDataString($scope))&state=$state&nonce=n-$state&code_challenge=$($pkce.Challenge)&code_challenge_method=S256"
Start-Process $url
```

Đăng nhập bằng tài khoản Identity của bạn, đồng ý nếu được hỏi. Copy giá trị `code=` trên thanh địa chỉ (tới trước dấu `&`), kiểm `state` trùng `$state`:

```powershell
$code = "<dán code ở đây>"
$t = Invoke-RestMethod -Method Post "$id/connect/token" -Body @{ grant_type = "authorization_code"; client_id = "spa-demo"; code = $code; redirect_uri = $redirect; code_verifier = $pkce.Verifier }
$t | Get-Member -MemberType NoteProperty | Select-Object Name
```

> **Đoán 3:** Response có những token nào? Vì sao client public không gửi `client_secret` mà Identity vẫn tin?

<details>
<summary>Đã thử (bộ test tích hợp, client spa-demo)</summary>

- `access_token`, `token_type` (`Bearer`), `expires_in` (`900`), `scope`, `id_token` (vì `openid`), `refresh_token` (vì `offline_access`). Bỏ `offline_access` khỏi scope → không có `refresh_token`.
- Thay cho secret là **`code_verifier`**: Identity lưu `code_challenge` lúc authorize, giờ tính `SHA256(code_verifier)` so lại. Gửi verifier sai → `400 invalid_grant: The specified 'code_verifier' is invalid.` Authorize không có `code_challenge` → `400 invalid_request: The mandatory 'code_challenge' parameter is missing.`
- Code sống 5 phút — để lâu quá thì `invalid_grant`, làm lại từ `Start-Process $url`.
</details>

**Kết quả (bản sao Identity, client `spa-demo`, scope `openid profile email offline_access api.read`):**

```text
token keys: access_token, token_type, expires_in, scope, id_token, refresh_token   (expires_in=899)
verifier sai              → 400 invalid_grant: The specified 'code_verifier' is invalid.
authorize thiếu challenge → 400 invalid_request: The mandatory 'code_challenge' parameter is missing.
```

- **Đoán 3 (Claude trả lời):** đủ ba token — access (luôn có), id (vì `openid`), refresh (vì `offline_access`). Client public không giữ được secret nên chứng minh bằng **PKCE**: lúc authorize gửi `code_challenge = SHA256(verifier)`, lúc đổi code gửi `code_verifier`; Identity băm lại và so. Chỉ bên **tạo ra** yêu cầu authorize mới có verifier → code lộ cũng vô dụng. Đúng như kết quả.

**Bước 4 — đọc token.**

```powershell
Read-Jwt $t.access_token 0
Read-Jwt $t.access_token
Read-Jwt $t.id_token
ConvertFrom-UnixTime (Read-Jwt $t.access_token).exp
$t.refresh_token.Split('.').Count
```

> **Đoán 4:** `name` / `email` nằm trong access token, id token hay cả hai? `aud` của hai token là gì? Refresh token có đọc được bằng `Read-Jwt` không?

<details>
<summary>Đã thử</summary>

- `name`, `email`, `email_verified`: **chỉ id token**. Access token chỉ có `sub` để nói "ai" — API cần thông tin người dùng thì tự tra theo `sub` (hoặc gọi userinfo).
- Access token `aud` = `demo-api` (từ `api.read`); id token `aud` = `spa-demo` (client).
- Id token có thêm `azp`, `nonce` (đúng giá trị `n-$state` bạn gửi), `at_hash`.
- Refresh token có **5 phần** (JWE — mã hóa), `Read-Jwt` ra rác: chỉ Identity đọc được.
- Thêm (bản test): xin scope `openid profile` (không có API) → access token **không có `aud`**.
</details>

**Kết quả (bản sao Identity):**

```text
access header : {"alg":"RS256","kid":"079F4742…162C","x5t":"B59H…Fiw","typ":"at+jwt"}
access payload: {"iss":"https://localhost:7026/","exp":1796110725,"iat":1796109825,"aud":"demo-api",
                 "scope":"openid profile email offline_access api.read","jti":"0de04e04-…",
                 "sub":"f7e02cb1-5f11-40f6-afcc-4bfa95ad1f33","oi_prst":"spa-demo",
                 "oi_au_id":"6563344b-…","client_id":"spa-demo","oi_tkn_id":"fc9273a2-…"}
id header     : {... "typ":"JWT"}
id payload    : {"iss":"https://localhost:7026/","exp":1796110725,"iat":1796109825,"aud":"spa-demo",
                 "sub":"f7e02cb1-…","name":"74ba…@test.local","email":"74ba…@test.local","email_verified":true,
                 "oi_au_id":"6563344b-…","azp":"spa-demo","nonce":"xyz","at_hash":"-lvHN14GX7Bjgo5YKYEfkA",
                 "oi_tkn_id":"4deed9e2-…"}
refresh token : 5 phần (JWE)
scope "openid profile" → access payload không có "aud", response không có refresh_token
```

- **Đoán 4 (Claude trả lời):** `name` / `email` **chỉ** trong id token; access `aud` = `demo-api`, id `aud` = `spa-demo`; refresh token 5 phần, mã hóa → `Read-Jwt` không đọc được. Đúng như kết quả. Để ý: `sub` và `oi_au_id` giống nhau ở hai token, `oi_tkn_id` khác (hai bản ghi token khác nhau).

**Bước 5 — userinfo.**

```powershell
Invoke-RestMethod "$id/connect/userinfo" -Headers @{ Authorization = "Bearer $($t.access_token)" }
```

→ `sub`, `name`, `email`, `email_verified` — lọc theo scope đã cấp (`UserInfoController`).

**Kết quả (bản sao Identity):** `200 {"sub":"f7e02cb1-…","name":"74ba…@test.local","email":"74ba…@test.local","email_verified":true}`.

**Bước 6 — refresh token xoay vòng.**

```powershell
$t2 = Invoke-RestMethod -Method Post "$id/connect/token" -Body @{ grant_type = "refresh_token"; client_id = "spa-demo"; refresh_token = $t.refresh_token }
$t2.refresh_token -ne $t.refresh_token
(Read-Jwt $t.access_token).oi_au_id; (Read-Jwt $t2.access_token).oi_au_id
```

Đợi **hơn 30 giây** (khoảng cho phép dùng lại của Identity), rồi dùng lại refresh token **cũ**:

```powershell
Invoke-RestMethod -Method Post "$id/connect/token" -Body @{ grant_type = "refresh_token"; client_id = "spa-demo"; refresh_token = $t.refresh_token }
Invoke-RestMethod -Method Post "$id/connect/token" -Body @{ grant_type = "refresh_token"; client_id = "spa-demo"; refresh_token = $t2.refresh_token }
```

> **Đoán 5:** Refresh token mới có khác cũ không? `oi_au_id` hai access token? Dùng lại refresh token cũ rồi dùng refresh token **mới** — mỗi lần ra gì?

<details>
<summary>Đã thử (bộ test, leeway 0)</summary>

- Refresh token **mới khác** cũ (rolling); `oi_au_id` **giống nhau** — cùng một lần đồng ý.
- Dùng lại cũ: `400 invalid_grant: The specified refresh token has already been redeemed.`
- Dùng **mới** ngay sau đó: `400 invalid_grant: The specified refresh token is no longer valid.` — reuse làm Identity thu hồi **cả chuỗi**.
- Trong 30 giây đầu (leeway) dùng lại cũ có thể vẫn được — để hai tab cùng refresh một lúc không bị đăng xuất oan.
</details>

**Kết quả (bản sao Identity, leeway 0):**

```text
refresh           → 200, keys: access_token, token_type, expires_in, scope, id_token, refresh_token
refresh mới ≠ cũ  → True
oi_au_id cũ / mới → 6563344b-… / 6563344b-…   (giống)   ·   oi_tkn_id khác, jti khác
dùng lại cũ       → 400 invalid_grant: The specified refresh token has already been redeemed.
dùng mới sau đó   → 400 invalid_grant: The specified refresh token is no longer valid.
```

- **Đoán 5 (Claude trả lời):** refresh token mới khác cũ; `oi_au_id` giống (cùng một lần đồng ý — "chuỗi"); dùng lại cũ → `already redeemed`, dùng mới → `no longer valid` vì cả chuỗi đã bị thu hồi. Đúng như kết quả.

**Bước 7 — đổi code hai lần.** Làm lại bước 3 lấy code mới → đổi lấy `$t3`, gọi userinfo bằng `$t3.access_token` (200). Rồi đổi **cùng code đó** lần nữa và gọi userinfo lại:

> **Đoán 6:** Lần đổi thứ hai ra gì? Access token `$t3` vừa nhận còn gọi userinfo được không?

<details>
<summary>Đã thử (bộ test)</summary>

- `400 invalid_grant: The specified authorization code has already been redeemed.`
- Userinfo bằng `$t3.access_token` → **401**; refresh `$t3.refresh_token` → `no longer valid`. Code bị dùng lại = dấu hiệu bị đánh cắp → thu hồi mọi token cấp từ code đó. Access token vẫn còn hạn trên giấy nhưng Identity bật "token entry validation" nên kiểm trong DB và từ chối.
- API khác (TicketHub, `demo-api`) kiểm JWT **cục bộ** bằng JWKS thì **vẫn chấp nhận** access token đó tới khi hết hạn — đó là lý do access token sống ngắn (15 phút).
</details>

**Kết quả (bản sao Identity):**

```text
userinfo bằng $t3 trước khi đổi lại → 200
đổi cùng code lần hai              → 400 invalid_grant: The specified authorization code has already been redeemed.
userinfo bằng $t3 sau đó           → 401
refresh bằng $t3.refresh_token     → 400 invalid_grant: The specified refresh token is no longer valid.
```

- **Đoán 6 (Claude trả lời):** lần hai `already redeemed`; access token `$t3` **không** gọi userinfo được nữa (401) vì Identity thu hồi mọi token cấp từ code đó và kiểm token trong DB. Đúng như kết quả — nhưng nhớ: TicketHub kiểm JWT cục bộ thì vẫn nhận token này tới khi hết 15 phút.

**Kết quả buổi:** sơ đồ hai flow (mục 2.C, 2.D — đối chiếu với các bước bạn vừa chạy) và bảng giải thích claim của **chính token bạn nhận** — viết vào câu hỏi 1 bên dưới.

### B. Siết JwtBearer, policy và test bằng token tự ký — TicketHub (buổi 61)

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

> **Đoán 1:** Trong 19 test, những test nào **đỏ** với code hiện tại? (Gợi ý: so từng ca với bảng mặc định ở 2.I và mục 2.M.)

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

**Bước 3 — ClockSkew và ValidTypes (mục 2.J, tự viết).** `Auth/AuthExtensions.cs`, `TODO (bước 3)`: `ClockSkew` 30 giây, `ValidTypes` chỉ `at+jwt`.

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

**Bước 4 — log lý do từ chối (mục 2.K, tự viết).** `TODO (bước 4)`: `options.Events = new JwtBearerEvents { OnAuthenticationFailed = ... }`, lấy logger từ `context.HttpContext.RequestServices`, log Warning `"JWT rejected: {Reason}"` với `context.Exception.Message`.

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

**Bước 5 — `RequireScope` (mục 2.L, tự viết).** `TODO (bước 5)`: viết extension `RequireScope(this AuthorizationPolicyBuilder policy, string scope)` (chuyển logic `RequireAssertion` hiện có vào), policy `tickethub.api` dùng `.RequireScope(AuthPolicies.ApiScope)`.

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

**Bước 6 — default + fallback policy (mục 2.M, tự viết).**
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

## 4. Bẫy thường gặp & Best Practices (Gotchas)

### A. Gửi ID token cho API (buổi 60)
ID token `aud` = client, `typ` = `JWT`; API kiểm `aud` / `typ` → 401. Đúng: access token cho API, id token cho client.

### B. Đọc quyền / thông tin người dùng từ access token (buổi 60)
Access token của Identity chỉ có `sub` (không `name`, `email`, `role`). API cần thì tra DB của mình theo `sub` hoặc gọi userinfo; phân quyền theo dữ liệu của app (TicketHub: `organizers`).

### C. Tưởng JWT là bí mật (buổi 60)
Header + payload chỉ base64url — ai cầm token cũng đọc. Không nhét dữ liệu nhạy cảm vào claim; token lộ = người khác dùng được tới khi hết hạn.

### D. Kiểm `scope` như một mảng (buổi 60)
`scope` là **một chuỗi** cách nhau bằng dấu cách (`"openid profile api.read"`). So `== "tickethub.api"` sai khi có nhiều scope → phải tách chuỗi (TicketHub `AuthPolicies` đã làm vậy).

### E. Quên `offline_access` / quên `openid` (buổi 60)
Không `offline_access` → không refresh token (đã thử); không `openid` → không id token, không userinfo. Ngược lại client credentials xin `openid` vẫn nhận id token vô nghĩa.

### F. Thu hồi không có hiệu lực với API kiểm cục bộ (buổi 60)
Identity kiểm token trong DB (token entry validation) nên thu hồi có hiệu lực ngay **ở Identity**; API kiểm JWT bằng JWKS không biết token bị thu hồi → access token sống ngắn, nhạy cảm thì dùng introspection / reference token.

### G. Lưu token trong trình duyệt (buổi 60)
SPA (`spa-demo`) để token trong `sessionStorage` — XSS đọc được. Giảm thiểu: access token ngắn, refresh token xoay vòng + phát hiện reuse (mục 2.H), CSP chặt; mạnh hơn là mô hình BFF (server giữ token, trình duyệt chỉ có cookie).

### H. Tin `ClockSkew` mặc định (buổi 61)
5 phút "ân hạn" sau `exp` — token lộ sống thêm 5 phút, test "token hết hạn" viết với hạn vừa qua 1 phút vẫn xanh giả. Đặt 30 giây – 1 phút.

### I. Không kiểm `typ` (buổi 61)
Token khác loại cùng khóa ký (id token, logout token) có thể lọt nếu aud trùng. `ValidTypes = ["at+jwt"]` khi IdP phát hành `at+jwt` (soi token thật trước — có IdP vẫn dùng `JWT` cho access token).

### J. `RequireClaim("scope", …)` (buổi 61)
So nguyên chuỗi → chỉ đúng với token một scope; test bằng client_credentials (một scope) thì không lộ. Tách chuỗi theo dấu cách.

### K. Quên `RequireAuthorization`, không có fallback (buổi 61)
Endpoint mở cho mọi người (đã gặp: hai endpoint dev). Fallback policy → mặc định đóng, chỗ công khai ghi `AllowAnonymous()`.

### L. Fallback chặn cả middleware đứng sau `UseAuthorization` (buổi 61)
Swagger UI, Hangfire dashboard, file tĩnh → 401. Đặt chúng trước `UseAuthentication` (file tĩnh vốn nên đứng sớm); hoặc dùng dạng endpoint (`MapHangfireDashboard().AllowAnonymous()`…).

### M. Gán `new TokenValidationParameters` trong `AddJwtBearer` (buổi 61)
Thay cả đối tượng → mất mọi thứ đặt trước đó (`NameClaimType`, giá trị mặc định của JwtBearer), test thường không bắt được. Sửa **từng thuộc tính** trên `options.TokenValidationParameters` có sẵn. (Gặp khi làm bước 3.)

### N. Test xác thực bằng handler giả (buổi 61)
`TestAuthHandler` tiện cho test nghiệp vụ nhưng bỏ qua toàn bộ JwtBearer → cấu hình sai vẫn xanh. Test xác thực phải đi qua JwtBearer thật (token tự ký + `options.Configuration`).

---

## 5. Câu hỏi tự vấn kiểm tra (Self-Check Q&A)

**Câu hỏi 1:** Dán payload access token **bạn nhận ở bước 4** (bỏ các giá trị id dài cũng được) và giải thích từng claim: ai đặt nó, dùng để làm gì. `aud` từ đâu mà ra?

- **Trả lời** (Claude trả lời, token ở bước 4):

  ```json
  {"iss":"https://localhost:7026/","exp":1796110725,"iat":1796109825,"aud":"demo-api",
   "scope":"openid profile email offline_access api.read","jti":"0de04e04-…","sub":"f7e02cb1-…",
   "oi_prst":"spa-demo","oi_au_id":"6563344b-…","client_id":"spa-demo","oi_tkn_id":"fc9273a2-…"}
  ```

  - `iss`: Identity tự ghi địa chỉ của mình (cấu hình `OpenIddict:Issuer`). API so với `Authority` đã cấu hình → token của server khác bị từ chối.
  - `iat` / `exp`: thời điểm phát hành / hết hạn (giây Unix), OpenIddict đặt theo lifetime access token 15 phút (`exp - iat = 900`). API từ chối token quá `exp` (cộng clock skew).
  - `aud`: token dành cho **API nào**. Client chỉ xin scope; `PrincipalFactory` tra các scope trong DB lấy **resource** gắn với scope (`api.read` → `demo-api`, `tickethub.api` → `tickethub-api`) rồi `SetResources` → thành `aud`. API kiểm `aud` khớp tên của mình → token xin cho `demo-api` không dùng được ở TicketHub. Không xin scope API nào → không có `aud` (đã thấy ở bước 4).
  - `scope`: quyền đã được cấp — **một chuỗi** cách bằng dấu cách. API dùng để phân quyền thô (policy "có scope `tickethub.api`" — buổi 61).
  - `sub`: **ai** — id người dùng trong Identity (Guid), ổn định, `PrincipalFactory` lấy từ DB. App dùng làm khóa liên kết (TicketHub `organizers.sub`). Client credentials thì `sub` = client_id.
  - `client_id`: app nào xin token (`spa-demo`) — để log, giới hạn theo client.
  - `jti`: id riêng của token — chống phát lại, ghi log.
  - `oi_prst`, `oi_au_id`, `oi_tkn_id`: claim riêng của OpenIddict — client được trình token; id lần đồng ý (authorization — các token cùng chuỗi refresh có chung id này); id bản ghi token trong DB (để thu hồi / kiểm reuse). API thường bỏ qua.
  - Không có `name`, `email`, `role`: chỉ nằm trong id token / userinfo; phân quyền là việc của từng app.
  - *Nhận xét:* Claude trả lời thay theo yêu cầu. Khi ôn, che phần này và tự nói lại được nguồn gốc của `aud` (scope → resource) và vì sao access token không có `name` — hai ý hay bị hỏi.

**Câu hỏi 2:** Vì sao client public (SPA) phải dùng PKCE? Code bị lộ thì kẻ gian làm được gì, không làm được gì? `state` và `nonce` chống cái gì?

- **Trả lời** (Claude trả lời):
  - Client public chạy trên máy người dùng (SPA, mobile, Postman) — mọi "secret" nhét vào đều đọc được, nên không có gì chứng minh "bên đổi code chính là bên đã xin code". PKCE tạo bí mật **dùng một lần cho mỗi lần đăng nhập**: client giữ `code_verifier`, chỉ gửi bản băm `code_challenge` (S256) lúc authorize; lúc đổi code mới gửi verifier, Identity băm lại so khớp (bước 3: verifier sai → `invalid_grant`). Identity bắt buộc PKCE cho mọi client, chỉ S256 (`plain` thì challenge = verifier, lộ URL là lộ luôn).
  - Code lộ (log proxy, lịch sử trình duyệt, app khác chiếm redirect trên mobile): kẻ gian **không** đổi được ra token vì thiếu verifier — verifier không bao giờ đi qua trình duyệt / URL. Nếu họ thử đổi sau khi chủ thật đã đổi, Identity coi là replay và **thu hồi** token đã cấp (bước 7). Code cũng chỉ sống 5 phút, dùng một lần.
  - `state`: client sinh ngẫu nhiên, lưu lại, so khi nhận redirect → chống **CSRF / login injection**: kẻ gian dụ trình duyệt bạn mở `callback?code=<code của họ>` để bạn vô tình đăng nhập bằng tài khoản họ.
  - `nonce`: client gửi lúc authorize, Identity chép vào **id token** (bước 4: `"nonce":"xyz"`), client so lại → chống **phát lại id token** (id token cũ / ăn cắp bị nhét vào phiên khác).
  - *Nhận xét:* Claude trả lời thay. Ý dễ nhầm: PKCE **không** thay `state` — PKCE bảo vệ code khỏi bị đổi trộm, `state` bảo vệ client khỏi nhận code không phải do mình xin.

**Câu hỏi 3:** Refresh token xoay vòng là gì? Vì sao dùng lại refresh token cũ thì Identity khóa luôn cả token mới nhất? Vì sao access token chỉ sống 15 phút còn refresh token 14 ngày?

- **Trả lời** (Claude trả lời):
  - Xoay vòng (rolling): mỗi lần đổi refresh token → nhận access token mới **và refresh token mới**, token cũ bị đánh dấu đã dùng; mỗi refresh token chỉ dùng được một lần (bước 6: mới ≠ cũ, cùng `oi_au_id`).
  - Refresh token cũ xuất hiện lần nữa nghĩa là có **hai bên** cùng cầm nó — chủ thật và kẻ đánh cắp. Identity không phân biệt được ai là ai (bên dùng lại có thể chính là chủ thật, kẻ gian đã đổi trước), nên an toàn nhất là **thu hồi cả chuỗi** (mọi token cùng `oi_au_id`): kẻ gian mất quyền, chủ thật chỉ phải đăng nhập lại (bước 6: dùng cũ → `already redeemed`, dùng mới → `no longer valid`). Leeway 30 giây để hai tab refresh cùng lúc không bị coi là tấn công.
  - Access token được API kiểm **cục bộ** (chữ ký + `exp`), Identity thu hồi thì API không biết → token lộ dùng được tới khi hết hạn → để ngắn (15 phút) cho thiệt hại nhỏ. Refresh token chỉ gửi cho Identity, mỗi lần dùng Identity kiểm DB (thu hồi có hiệu lực ngay, phát hiện reuse, kiểm người dùng bị khóa, dựng lại claim) → để dài (14 ngày) cho người dùng khỏi đăng nhập lại liên tục. Ngắn = an toàn, dài = tiện; tách hai token để có cả hai.
  - *Nhận xét:* Claude trả lời thay. Ý quan trọng nhất khi phỏng vấn: "access token không thu hồi được ở API kiểm cục bộ" — đó là lý do có cặp access ngắn / refresh dài.

**Câu hỏi 4:** JwtBearer kiểm những gì trong một access token, theo thứ tự nào, lấy khóa ở đâu và có gọi Identity cho mỗi request không? `ClockSkew` mặc định bao nhiêu, vì sao nên giảm?

- **Trả lời**:
  - JwtBearer (xác thực) kiểm: `typ` (nếu đặt `ValidTypes`) → **chữ ký** bằng khóa công khai có `kid` trùng → `iss` = issuer của discovery → `aud` chứa `Audience` → hạn (`nbf` .. `exp` ± `ClockSkew`). Đạt → `HttpContext.User` có claim; không đạt → Fail, 401 `invalid_token`. **Policy / scope không phải việc của JwtBearer** — đó là authorization middleware chạy sau, trả 403.
  - Khóa: lần đầu tải `/.well-known/openid-configuration` → `jwks_uri` → JWKS, **cache** (tải lại sau 12 giờ hoặc gặp `kid` lạ). Mỗi request kiểm **cục bộ**, **không** gọi Identity — vì vậy token bị thu hồi ở Identity vẫn dùng được ở API tới khi hết hạn (#60).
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

## 6. Các buổi trong mục

- [x] **Buổi 60:** ⭐ Ôn OAuth2 / OpenID Connect trên project Identity: Authorization Code + PKCE, Client Credentials, cấu trúc JWT, access / refresh token *(mục 2.A–H, 3.A, 4.A–G)*
- [x] **Buổi 61:** ⭐ Nâng cấp xác thực của #49: AddJwtBearer chi tiết, kiểm tra audience / scope, policy-based authorization *(mục 2.I–N, 3.B, 4.H–N · test 49/49 qua JwtBearer thật)*
