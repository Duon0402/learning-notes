# Auth — OAuth2 / OpenID Connect — Sổ tay tra cứu (Mục 25)

> **Dùng khi:** cần nhớ lại flow OAuth2 / OIDC, đọc claim trong token, cấu hình JwtBearer / policy trong ASP.NET Core, debug 401 / 403, ôn phỏng vấn.
> **Phiên bản:** Identity — OpenIddict 7.7.1 trên .NET 9 (`https://localhost:7026`) · TicketHub — .NET 10, `Microsoft.AspNetCore.Authentication.JwtBearer` 10.0.14.
> **Bài học đầy đủ + số đo thật:** [README.md](README.md) · **Code thật:** `D:\MyData\MyProjects\Identity` (cấp token — `AppOpenIddictServiceCollectionExtensions.cs`, `AuthorizationController`, `TokenController`, `PrincipalFactory`) · TicketHub (nhận token — `src/TicketHub.Api/Auth/AuthExtensions.cs`, `tests/TicketHub.Api.Tests/Auth/JwtAuthenticationTests.cs`, `tests/TicketHub.Api.Tests/Infrastructure/TestTokens.cs`) · hàm PowerShell [oauth-helpers.ps1](oauth-helpers.ps1) (`New-Pkce`, `Read-Jwt`, `ConvertFrom-UnixTime`).

## Mục lục

- [0. Tra nhanh](#0-tra-nhanh)
- **Khái niệm**
  - [1. OAuth2 và OpenID Connect](#1-oauth2-và-openid-connect)
  - [2. Client public và confidential](#2-client-public-và-confidential)
  - [3. Chọn grant nào](#3-chọn-grant-nào)
  - [4. Authorization Code + PKCE](#4-authorization-code--pkce)
  - [5. Client Credentials](#5-client-credentials)
  - [6. Cấu trúc JWT, chữ ký và JWKS](#6-cấu-trúc-jwt-chữ-ký-và-jwks)
  - [7. Ba loại token](#7-ba-loại-token)
  - [8. Claim trong token](#8-claim-trong-token)
  - [9. Refresh token xoay vòng và thu hồi](#9-refresh-token-xoay-vòng-và-thu-hồi)
  - [10. JwtBearer kiểm token thế nào](#10-jwtbearer-kiểm-token-thế-nào)
  - [11. ClockSkew và ValidTypes](#11-clockskew-và-validtypes)
  - [12. Đọc lý do 401](#12-đọc-lý-do-401)
  - [13. Policy: scope, default, fallback](#13-policy-scope-default-fallback)
- **Thực hành**
  - [14. Gọi tay bằng PowerShell](#14-gọi-tay-bằng-powershell)
  - [15. Cấu hình mẫu (TicketHub)](#15-cấu-hình-mẫu-tickethub)
  - [16. Test bằng token tự ký](#16-test-bằng-token-tự-ký)
- **Tra cứu**
  - [17. Endpoint và discovery](#17-endpoint-và-discovery)
  - [18. Bảng tham số JwtBearer và TokenValidationParameters](#18-bảng-tham-số-jwtbearer-và-tokenvalidationparameters)
  - [19. Mã lỗi: OAuth, Bearer, IDX](#19-mã-lỗi-oauth-bearer-idx)
  - [20. Lưu token ở client](#20-lưu-token-ở-client)
  - [21. Bẫy hay gặp](#21-bẫy-hay-gặp)
  - [22. Câu hỏi phỏng vấn](#22-câu-hỏi-phỏng-vấn)
  - [23. Nguồn](#23-nguồn)

---

## 0. Tra nhanh

| Cần làm gì | Lệnh / API / cú pháp | Xem |
|---|---|---|
| Đăng nhập người dùng từ SPA / mobile / Postman | Authorization Code + PKCE (`S256`) | [4](#4-authorization-code--pkce) |
| Service gọi service, job nền | `grant_type=client_credentials` + secret | [5](#5-client-credentials) |
| Có refresh token | Xin scope `offline_access` (client có grant `refresh_token`) | [7](#7-ba-loại-token) |
| Có id token / userinfo | Xin scope `openid` | [1](#1-oauth2-và-openid-connect) |
| Xem cấu hình server | `GET /.well-known/openid-configuration` | [17](#17-endpoint-và-discovery) |
| Đọc header / payload JWT | `Read-Jwt $token 0` (header), `Read-Jwt $token` (payload) | [14](#14-gọi-tay-bằng-powershell) |
| API nhận token Identity | `AddJwtBearer(o => { o.Authority = …; o.Audience = …; })` | [15](#15-cấu-hình-mẫu-tickethub) |
| Không nhận token hết hạn quá lâu | `TokenValidationParameters.ClockSkew = TimeSpan.FromSeconds(30)` | [11](#11-clockskew-và-validtypes) |
| Chặn id token dùng làm access token | `TokenValidationParameters.ValidTypes = ["at+jwt"]` | [11](#11-clockskew-và-validtypes) |
| Giữ tên claim `sub`, `scope` | `options.MapInboundClaims = false` + `NameClaimType = "sub"` | [15](#15-cấu-hình-mẫu-tickethub) |
| Biết vì sao 401 | Header `WWW-Authenticate` + log trong `OnAuthenticationFailed` | [12](#12-đọc-lý-do-401) |
| Kiểm scope trong policy | `RequireScope("tickethub.api")` (tách chuỗi), không `RequireClaim` | [13](#13-policy-scope-default-fallback) |
| Mặc định đóng mọi endpoint | `SetFallbackPolicy(...)` + `AllowAnonymous()` cho chỗ công khai | [13](#13-policy-scope-default-fallback) |
| Test auth qua JwtBearer thật | Token tự ký + `JwtBearerOptions.Configuration` | [16](#16-test-bằng-token-tự-ký) |

---

## 1. OAuth2 và OpenID Connect

**Là gì** — OAuth2 (RFC 6749) là giao thức **ủy quyền**: client được làm gì với API. OpenID Connect là lớp **xác thực** đặt trên OAuth2: người dùng là ai.

| | OAuth2 | OpenID Connect (OIDC) |
|---|---|---|
| Trả lời | Client **được làm gì** với API | Người dùng **là ai** |
| Kết quả chính | **Access token** → gửi API | **ID token** → client đọc |
| Kích hoạt | Mọi request token | Scope `openid` |
| Thêm gì | — | ID token, `/connect/userinfo`, discovery, `nonce`, logout |

**Bốn vai trò** (trong hệ thống của bạn)

| Vai trò | Là | Ví dụ |
|---|---|---|
| Resource owner | Người có dữ liệu | Tài khoản trên Identity |
| Client | App gọi API thay người dùng / chính nó | `spa-demo`, `tickethub-postman`, `tickethub-tests` |
| Authorization server | Cấp token | **Identity** (`https://localhost:7026`) |
| Resource server | API kiểm token | `demo-api`, **TicketHub** (`aud = tickethub-api`) |

**Lưu ý** — Authentication (bạn là ai, lỗi → **401**) khác authorization (bạn được làm gì, lỗi → **403**). Trong ASP.NET Core: JwtBearer lo xác thực, policy chạy sau lo phân quyền.

→ README [2.A](README.md#a-oauth2-và-openid-connect-buổi-60)

## 2. Client public và confidential

**Là gì** — Phân theo việc client **có giữ được secret** không.

| | Public | Confidential |
|---|---|---|
| Giữ được secret? | **Không** (code chạy trên máy người dùng: SPA, mobile, Postman) | **Có** (chạy trên server) |
| Chứng minh mình là ai | **PKCE** (bí mật dùng một lần mỗi lần đăng nhập) | `client_secret` (hoặc `private_key_jwt`) |
| Flow | Authorization Code + PKCE, Refresh | Client Credentials (Identity: chỉ cho confidential) |

**Ví dụ** — client của Identity (khai trong `appsettings*.json`, `ClientCatalog` kiểm lúc khởi động, `ClientCatalogSynchronizer` đồng bộ vào DB):

| Client | Loại | Grant | Scope |
|---|---|---|---|
| `spa-demo` | public | authorization_code, refresh_token | openid profile email offline_access api.read api.write |
| `tickethub-postman` | public | authorization_code, refresh_token | openid profile email offline_access tickethub.api |
| `tickethub-tests` | confidential | client_credentials | tickethub.api |
| `worker-demo` | confidential | client_credentials | api.read |
| `maintenance` | confidential | client_credentials | admin.prune |

**Lưu ý** — `ClientCatalog` từ chối lúc khởi động: client public có secret hoặc có client_credentials; redirect URI không phải https (trừ loopback); `offline_access` mà không có grant refresh_token. RFC 9700 yêu cầu authorization server so `redirect_uri` **khớp chính xác** (trừ cổng của `localhost` cho native app).

→ README [2.B](README.md#b-client-public-và-confidential-buổi-60)

## 3. Chọn grant nào

| Grant | Dùng cho | Trạng thái |
|---|---|---|
| Authorization Code + PKCE | Người dùng đăng nhập: web app, SPA, mobile, desktop | **Chuẩn hiện nay**; RFC 9700: public client **bắt buộc** PKCE, confidential nên dùng |
| Client Credentials | Máy với máy, không có người dùng | Chỉ confidential client |
| Refresh Token | Lấy token mới không cần đăng nhập lại | Public client: phải **xoay vòng** hoặc **sender-constrained** (RFC 9700) |
| Device Authorization (RFC 8628) | TV, CLI không có trình duyệt tiện | Identity không bật |
| Implicit (`response_type=token`) | SPA kiểu cũ — token trả thẳng qua URL | RFC 9700: **SHOULD NOT**; OAuth 2.1 (draft) bỏ |
| Resource Owner Password | App gửi username / password của người dùng | RFC 9700: **MUST NOT** |

Identity bật đúng ba: `authorization_code`, `refresh_token`, `client_credentials` (đọc từ discovery, [17](#17-endpoint-và-discovery)).

## 4. Authorization Code + PKCE

**Là gì** — Trình duyệt chỉ mang **code** (ngắn hạn, một lần); client đổi code lấy token qua kênh sau (`POST /connect/token`). PKCE (RFC 7636) chứng minh bên đổi code chính là bên đã xin code.

**Sơ đồ**

```mermaid
sequenceDiagram
    participant U as Trình duyệt
    participant C as Client (spa-demo)
    participant I as Identity
    participant A as API
    C->>C: code_verifier ngẫu nhiên, code_challenge = BASE64URL(SHA256(verifier))
    C->>U: chuyển tới /connect/authorize?code_challenge=...&state=...&nonce=...
    U->>I: GET /connect/authorize
    I->>U: chưa đăng nhập → /Account/Login
    U->>I: đăng nhập, đồng ý (Consent)
    I->>U: chuyển tới redirect_uri?code=...&state=...
    U->>C: code (client so state)
    C->>I: POST /connect/token (code + code_verifier + redirect_uri)
    I->>I: SHA256(verifier) == challenge đã lưu?
    I->>C: access_token, id_token, refresh_token
    C->>A: Authorization: Bearer access_token
```

| Tham số | Chống |
|---|---|
| `code_challenge` / `code_verifier` (S256) | **Đánh cắp code**: code lộ (log, app khác chiếm redirect) vẫn vô dụng vì thiếu verifier — verifier không bao giờ đi qua URL |
| `state` | **CSRF / login injection**: nhận code không phải do mình xin (kẻ gian nhét code của họ vào phiên của bạn) |
| `nonce` | **Phát lại id token**: Identity chép vào id token, client so lại |

**Trong code Identity**

| Bước | Chỗ xử lý |
|---|---|
| `/connect/authorize` | `AuthorizationController.Authorize`: chưa có cookie → lưu yêu cầu, chuyển Login; đã đồng ý trước → cấp code luôn; chưa → trang `/Consent` |
| Đồng ý | `Accept`: tạo authorization **Permanent** (lần sau không hỏi), `SignIn` → OpenIddict cấp code |
| `/connect/token` | `TokenController.Exchange`: OpenIddict đã kiểm PKCE, `redirect_uri`, code một lần; controller kiểm lại người dùng (xóa / khóa → `invalid_grant`) rồi **dựng lại claim từ DB** |

**Ví dụ (đo thật, `spa-demo`, scope `openid profile email offline_access api.read`)**

```text
token keys: access_token, token_type, expires_in, scope, id_token, refresh_token   (expires_in=899)
verifier sai              → 400 invalid_grant: The specified 'code_verifier' is invalid.
authorize thiếu challenge → 400 invalid_request: The mandatory 'code_challenge' parameter is missing.
```

**Lưu ý**
- Identity: `RequireProofKeyForCodeExchange()` → PKCE **bắt buộc mọi client**, chỉ `S256` (`plain` bị bỏ: challenge = verifier, lộ URL là lộ luôn).
- `code_verifier`: chuỗi ngẫu nhiên 43–128 ký tự (RFC 7636 §4.1).
- Code sống **5 phút**, dùng **một lần**; để lâu → `invalid_grant`.
- PKCE **không** thay `state`: PKCE bảo vệ code khỏi bị đổi trộm, `state` bảo vệ client khỏi nhận code không phải do mình xin.

→ README [2.C](README.md#c-authorization-code--pkce--người-dùng-đăng-nhập-buổi-60), bước [3.A](README.md#a-chạy-hai-flow-bằng-tay-trên-identity-buổi-60) 3

## 5. Client Credentials

**Là gì** — Client confidential tự xin token bằng secret của mình; không có người dùng, không trình duyệt.

**Sơ đồ**

```mermaid
sequenceDiagram
    participant W as Client (tickethub-tests)
    participant I as Identity
    participant A as API (TicketHub)
    W->>I: POST /connect/token grant_type=client_credentials, client_id, client_secret, scope=tickethub.api
    I->>W: access_token, token_type, expires_in (không refresh, không id token)
    W->>A: Authorization: Bearer access_token
    Note over W,I: hết hạn → xin lại bằng secret
```

**Ví dụ (đo thật)**

```text
access_token, expires_in, token_type          ← expires_in: 899
header : {"alg":"RS256","kid":"079F4742…162C","x5t":"B59H…Fiw","typ":"at+jwt"}
payload: {"iss":"https://localhost:7026/","aud":"tickethub-api","scope":"tickethub.api",
          "sub":"tickethub-tests","name":"TicketHub tests","client_id":"tickethub-tests", …}
exp - iat = 900 (15 phút)
```

| Gửi | Kết quả (đo thật) |
|---|---|
| Secret sai | `401 invalid_client: The specified client credentials are invalid.` |
| Scope client không được phép (`api.read`) | `400 invalid_request: This client application is not allowed to use the specified scope.` |
| Client public (`spa-demo`) xin client_credentials | `400 invalid_request: The 'client_secret' or 'client_assertion' parameter must be specified when using the client credentials grant.` |

**Lưu ý**
- `sub` = `client_id`, `name` = tên hiển thị client (`PrincipalFactory.CreateForClientAsync`), không có `oi_au_id` (không có lần đồng ý).
- Đừng xin `openid`: Identity vẫn trả id token (`aud` = `sub` = client) — vô nghĩa cho một cái máy.

→ README [2.D](README.md#d-client-credentials--máy-với-máy-buổi-60)

## 6. Cấu trúc JWT, chữ ký và JWKS

**Là gì** — `header.payload.signature`, mỗi phần Base64url. Header + payload **chỉ mã hóa base64, không bí mật**: ai cầm token cũng đọc được. Chữ ký chống **sửa**, không chống **đọc**.

| Phần | Nội dung (token thật của Identity) |
|---|---|
| Header | `{"alg":"RS256","kid":"079F47…162C","x5t":"B59H…Fiw","typ":"at+jwt"}` |
| Payload | Các claim ([8](#8-claim-trong-token)) |
| Signature | RSA-SHA256 trên `header.payload` bằng **khóa riêng** của Identity |

| Khái niệm | Ý nghĩa |
|---|---|
| JWS (3 phần) | JWT **ký** — đọc được, không sửa được. Access token / id token của Identity |
| JWE (5 phần) | JWT **mã hóa** — chỉ bên có khóa đọc được. Refresh token, code của Identity (đo thật: refresh token 3325 ký tự, 5 phần) |
| `kid` | Chỉ khóa nào trong **JWKS** (`/.well-known/jwks`) dùng để kiểm chữ ký |
| `typ` | `at+jwt` = access token (RFC 9068), `JWT` = id token |
| RS256 vs HS256 | RS256: ký khóa riêng, kiểm khóa công khai → API không cần bí mật. HS256: một khóa chung cho ký và kiểm → ai kiểm được cũng ký được |

**Lưu ý**
- Identity gọi `DisableAccessTokenEncryption()` → access token ký nhưng **không mã hóa** để API đọc được.
- Token không ký (`alg: none`) luôn bị JwtBearer từ chối (`RequireSignedTokens` mặc định `true`).
- Không nhét dữ liệu nhạy cảm vào claim; token lộ = người khác dùng được tới khi hết hạn.

→ README [2.E](README.md#e-cấu-trúc-jwt-buổi-60)

## 7. Ba loại token

| | Access token | ID token | Refresh token |
|---|---|---|---|
| Cho ai | **API** | **Client** | **Identity** (client cất giữ) |
| Định dạng (Identity) | JWT ký, `typ at+jwt` | JWT ký, `typ JWT` | JWE mã hóa (**5 phần**) |
| `aud` | API (`tickethub-api`, `demo-api`) | `client_id` | — |
| Sống (Identity) | 15 phút | 15 phút | 14 ngày |
| Khi nào có | Luôn | Scope `openid` | `offline_access` + grant refresh_token |
| Gửi đi đâu | Header `Authorization: Bearer` | Không gửi API | Chỉ `/connect/token` |

**Lưu ý**
- ID token **không** dùng gọi API (sai `aud`, sai mục đích). Access token **không** để client đọc thông tin người dùng (dùng id token / userinfo).
- Bỏ `offline_access` → không có refresh token (đo thật). Không scope API nào → access token **không có `aud`** (đo thật với `openid profile`).

→ README [2.F](README.md#f-ba-loại-token-buổi-60)

## 8. Claim trong token

**Ví dụ** — access token người dùng (đo thật, `spa-demo`):

```json
{"iss":"https://localhost:7026/","exp":1796110725,"iat":1796109825,"aud":"demo-api",
 "scope":"openid profile email offline_access api.read","jti":"0de04e04-…",
 "sub":"f7e02cb1-…","oi_prst":"spa-demo","oi_au_id":"6563344b-…",
 "client_id":"spa-demo","oi_tkn_id":"fc9273a2-…"}
```

| Claim | Nghĩa | Ai đặt / từ đâu |
|---|---|---|
| `iss` | Ai phát hành | Cấu hình `OpenIddict:Issuer` (`https://localhost:7026/`) |
| `exp`, `iat` | Hết hạn / phát hành (giây Unix) | OpenIddict; `exp - iat = 900` |
| `nbf` | Không hợp lệ trước lúc | (chuẩn JWT, RFC 7519) |
| `aud` | Token cho API nào | Scope → resource: `api.read` → `demo-api`, `tickethub.api` → `tickethub-api` (`PrincipalFactory`: `ListResourcesAsync` + `SetResources`) |
| `scope` | Quyền đã cấp — **một chuỗi** cách dấu cách | Xin ∩ được phép ∩ đã đồng ý |
| `sub` | **Ai** — Guid người dùng, hoặc client_id nếu client credentials | Ổn định, dùng làm khóa trong app (TicketHub `organizers.sub`) |
| `client_id` | App nào xin token | OpenIddict |
| `jti` | Id riêng của token (chống phát lại, log) | OpenIddict |
| `oi_prst` | Presenter — client được trình token | OpenIddict (riêng) |
| `oi_au_id` | Id **authorization** (lần đồng ý) — cả chuỗi refresh dùng chung | OpenIddict |
| `oi_tkn_id` | Id bản ghi token trong DB (thu hồi, kiểm reuse) | OpenIddict |

**Chỉ trong id token**

| Claim | Nghĩa |
|---|---|
| `aud` = `client_id` | ID token dành cho **client** |
| `name`, `email`, `email_verified` | Có khi được cấp scope `profile` / `email`; **chỉ** id token (`PrincipalFactory.SetDestinations`) |
| `azp` | Authorized party — client nhận token |
| `nonce` | Giá trị client gửi lúc authorize (đo thật: đúng giá trị đã gửi) |
| `at_hash` | Băm nửa trái access token → hai token đi cùng nhau |

**Lưu ý**
- Không có claim `role`: Identity chỉ **xác thực**; mỗi app tự phân quyền theo `sub` (TicketHub: bảng `events.organizers`). API cần tên / email thì tra theo `sub` hoặc gọi userinfo.
- Hai token cùng lần đăng nhập: `sub`, `oi_au_id` giống; `oi_tkn_id` khác (hai bản ghi token).
- Claim bắt buộc theo chuẩn — ID token (OIDC Core): `iss`, `sub`, `aud`, `exp`, `iat` (+ `nonce` nếu đã gửi). JWT access token (RFC 9068): `iss`, `exp`, `aud`, `sub`, `client_id`, `iat`, `jti`.

→ README [2.G](README.md#g-claim-trong-token-đọc-từ-token-thật-buổi-60)

## 9. Refresh token xoay vòng và thu hồi

**Là gì** — Mỗi lần đổi refresh token → access token **mới** + refresh token **mới** (rolling), cái cũ bị đánh dấu đã dùng. Dùng lại cái cũ = có hai bên cùng cầm → thu hồi **cả chuỗi** (cùng `oi_au_id`).

**Sơ đồ (đo thật, leeway 0)**

```mermaid
sequenceDiagram
    participant C as Client
    participant X as Kẻ gian (cầm R1)
    participant I as Identity
    C->>I: refresh_token=R1
    I->>C: 200 access A2 + refresh R2 (oi_au_id giữ nguyên)
    X->>I: refresh_token=R1 (dùng lại)
    I->>X: 400 invalid_grant: ... has already been redeemed.
    I->>I: thu hồi mọi token cùng oi_au_id
    C->>I: refresh_token=R2
    I->>C: 400 invalid_grant: ... is no longer valid.
```

**Ví dụ — đổi code hai lần (đo thật)**

```text
userinfo bằng $t3 trước khi đổi lại → 200
đổi cùng code lần hai              → 400 invalid_grant: The specified authorization code has already been redeemed.
userinfo bằng $t3 sau đó           → 401
refresh bằng $t3.refresh_token     → 400 invalid_grant: The specified refresh token is no longer valid.
```

RFC 6749 §4.1.2: code dùng lần hai → server **phải** từ chối và **nên** thu hồi mọi token đã cấp từ code đó.

**Lưu ý**
- Leeway (khoảng cho dùng lại) Identity: **30 giây** (bản test đặt 0) — hai tab refresh cùng lúc không bị coi là tấn công.
- Mỗi lần refresh Identity **dựng lại claim từ DB** → đổi tên người dùng thì token sau có tên mới.
- Identity bật token entry validation (kiểm token trong DB) → thu hồi có hiệu lực **ngay ở Identity** (userinfo 401). API kiểm JWT **cục bộ** bằng JWKS → **vẫn nhận** access token đã thu hồi tới khi hết hạn → access ngắn (15 phút), refresh dài (14 ngày).
- Cần thu hồi tức thì ở API: introspection (RFC 7662) / reference token — đổi lại mỗi request gọi Identity.
- Thu hồi chủ động: `POST /connect/revocation` (RFC 7009). `spa-demo` (`oidc-client-ts`): `automaticSilentRenew` ~60 giây trước hạn, lưu `sessionStorage`, đăng xuất gọi revocation rồi `/connect/endsession`.

→ README [2.H](README.md#h-refresh-token-xoay-vòng-và-phát-hiện-dùng-lại-buổi-60), bước 6–7

## 10. JwtBearer kiểm token thế nào

**Là gì** — Handler xác thực của ASP.NET Core: đọc `Authorization: Bearer`, kiểm JWT, dựng `HttpContext.User`. Không phân quyền.

**Sơ đồ**

```mermaid
flowchart TD
    R[Request] --> H{Có Authorization: Bearer?}
    H -- không --> N[NoResult: chưa biết là ai]
    H -- có --> T{typ nằm trong ValidTypes?}
    T -- không --> F[Fail: invalid_token]
    T -- có --> S{Chữ ký đúng với khóa có kid trong JWKS?}
    S -- không --> F
    S -- có --> I{iss = issuer của discovery?}
    I -- không --> F
    I -- có --> A{aud chứa Audience?}
    A -- không --> F
    A -- có --> L{now trong nbf..exp ± ClockSkew?}
    L -- không --> F
    L -- có --> OK[Success: User có claim]
    N --> Z[Authorization middleware chạy policy]
    OK --> Z
    F --> Z
    Z -- cần người dùng mà chưa xác thực --> E401[401 + WWW-Authenticate]
    Z -- đã xác thực, policy không đạt --> E403[403]
    Z -- đạt --> E200[Endpoint chạy]
```

**Khóa và issuer lấy từ đâu** — lần đầu tải `Authority/.well-known/openid-configuration` → `jwks_uri`, **cache**; tự tải lại sau `AutomaticRefreshInterval` (mặc định **12 giờ**) hoặc khi gặp `kid` lạ (cách nhau tối thiểu `RefreshInterval` = 5 phút). Mỗi request kiểm **cục bộ**, không gọi Identity.

**Lưu ý**
- JwtBearer = **xác thực** (401). Policy / scope = **authorization** chạy sau (403).
- `MapInboundClaims = false` (TicketHub #49): giữ nguyên `sub`, `scope` thay vì đổi sang URI dài kiểu WS-Federation.
- .NET 8 trở đi JwtBearer dùng `JsonWebTokenHandler` (không còn `JwtSecurityTokenHandler`) mặc định.
- Bảng tham số + mặc định: [18](#18-bảng-tham-số-jwtbearer-và-tokenvalidationparameters).

→ README [2.I](README.md#i-jwtbearer-kiểm-token-thế-nào-buổi-61)

## 11. ClockSkew và ValidTypes

**Là gì** — hai mặc định của `TokenValidationParameters` nên siết.

| Tham số | Mặc định | Hậu quả | Nên |
|---|---|---|---|
| `ClockSkew` | **5 phút** | Token hết hạn vẫn được nhận thêm 5 phút (thêm 33% đời token 15 phút) | **30 giây** (máy chủ có NTP lệch vài giây) |
| `ValidTypes` | **rỗng = không kiểm `typ`** | Id token (`typ: JWT`) lọt nếu `aud` khớp | `["at+jwt"]` khi IdP phát hành `at+jwt` |

**Ví dụ (đo thật, 19 test `JwtAuthenticationTests` trước khi sửa: 3 đỏ)**

| Test | Mong muốn | Thực tế | Vì sao |
|---|---|---|---|
| `expired 1 minute ago` | 401 | **200** | `ClockSkew` 5 phút |
| `id token (typ JWT)` | 401 | **200** | Không kiểm `typ` |
| `Endpoint_without_explicit_policy_requires_token` | 401 | **200** | Không policy, không fallback ([13](#13-policy-scope-default-fallback)) |

**Lưu ý**
- Với Identity hiện tại id token có `aud = client_id` nên đã bị Audience chặn — `ValidTypes` là lớp phòng thủ thứ hai (client trùng tên audience, IdP đổi cách đặt `aud`, logout token cùng khóa ký).
- Soi token thật trước khi bật `ValidTypes`: có IdP vẫn dùng `typ: JWT` cho access token.
- Sửa **từng thuộc tính** trên `options.TokenValidationParameters`; gán `new TokenValidationParameters { … }` thay cả đối tượng → mất `NameClaimType = "sub"` (đã gặp: `User.Identity.Name` = null).

→ README [2.J](README.md#j-clockskew-và-validtypes--hai-mặc-định-nên-siết-buổi-61)

## 12. Đọc lý do 401

| Ở đâu | Thấy gì |
|---|---|
| Header `WWW-Authenticate` | `Bearer error="invalid_token", error_description="The token expired at '…'"` — chỉ lỗi quen (hết hạn, issuer, audience, chữ ký) có mô tả; `typ` sai / token rác chỉ có `invalid_token` |
| Log mặc định JwtBearer | Mức **Information** (category `Microsoft.AspNetCore.Authentication…`) → bị lọc khi `Microsoft.AspNetCore: Warning` (TicketHub) |
| `JwtBearerEvents.OnAuthenticationFailed` | `context.Exception.Message` đầy đủ (mã IDX) → tự log Warning |

**Ví dụ (log thật sau khi thêm event)**

```text
IDX10223: Lifetime validation failed. The token is expired. ValidTo (UTC): '…', Current time (UTC): '…'.
IDX10257: Token type validation failed. Type: 'JWT'. Did not match: validationParameters.TokenTypes: '[PII … is hidden …]'.
IDX10214: Audience validation failed.
IDX10205: Issuer validation failed. Issuer: 'https://evil.example/'. …
IDX10511: Signature validation failed. Keys tried: '… KeyId: 'tickethub-test-key' …'
IDX10503: Signature validation failed. The token's kid is: 'test-key', but did not match any keys …
IDX14102: Unable to decode the header …
```

**Các event JwtBearer**

| Event | Dùng cho |
|---|---|
| `OnMessageReceived` | Lấy token từ chỗ khác (vd. query `access_token` cho SignalR) |
| `OnTokenValidated` | Kiểm thêm / thêm claim sau khi token hợp lệ |
| `OnAuthenticationFailed` | Log lý do từ chối |
| `OnChallenge` | Tùy biến response 401 |
| `OnForbidden` | Tùy biến response 403 |

**Lưu ý**
- `[PII … is hidden]`, `The audience '(null)' is invalid`: IdentityModel giấu dữ liệu cá nhân; `IdentityModelEventSource.ShowPII = true` **chỉ khi debug trên máy**.
- Log `context.Exception.Message`, không truyền cả exception: token hết hạn xảy ra thường xuyên → stack trace 4–11 dòng mỗi lần, log ồn.

→ README [2.K](README.md#k-đọc-lý-do-bị-từ-chối-buổi-61), bước 4 ở [3.B](README.md#b-siết-jwtbearer-policy-và-test-bằng-token-tự-ký--tickethub-buổi-61)

## 13. Policy: scope, default, fallback

**Scope** — trong token Identity là **một chuỗi** cách dấu cách (`"openid profile email tickethub.api"`).

```csharp
// SAI: so nguyên chuỗi → token "openid tickethub.api" bị 403
policy.RequireClaim("scope", "tickethub.api");

// ĐÚNG: tách chuỗi (FindAll: IdP gửi scope dạng mảng → nhiều claim "scope")
public static AuthorizationPolicyBuilder RequireScope(this AuthorizationPolicyBuilder policy, string scope) =>
    policy.RequireAssertion(context => context.User.FindAll("scope")
        .SelectMany(claim => claim.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        .Contains(scope));
```

**Ví dụ (đo thật với `RequireClaim`)** — `"tickethub.api"` → 200; `"openid tickethub.api"`, `"openid profile email tickethub.api"` → **403**. Token `tickethub-tests` (một scope) vẫn chạy → lỗi chỉ lộ khi người dùng thật đăng nhập.

**Default và fallback**

| Policy | Áp dụng cho | Mặc định ASP.NET Core |
|---|---|---|
| Có tên | `RequireAuthorization("tên")` / `[Authorize(Policy = "tên")]` | — |
| **Default** | `RequireAuthorization()` / `[Authorize]` **không** tên | Chỉ cần đã xác thực |
| **Fallback** | Endpoint **không** có metadata authorize + request **không khớp endpoint** (nếu authorization middleware chạy) | `null` = cho qua |
| `AllowAnonymous()` | Không ép lỗi authorization (kể cả fallback) | — |

**Sơ đồ — chọn policy**

```mermaid
flowchart TD
    R[Request tới UseAuthorization] --> A{Endpoint có AllowAnonymous?}
    A -- có --> OK[Cho qua]
    A -- không --> M{Có metadata authorize?}
    M -- có tên --> NP[Policy có tên]
    M -- không tên --> DP[Default policy]
    M -- không có / không khớp endpoint --> FB{FallbackPolicy đặt chưa?}
    FB -- null --> OK
    FB -- có --> FP[Fallback policy]
```

**Bật fallback = mặc định đóng.** Phải xử lý thêm (đo thật: 6/6 test công khai đỏ trước khi sửa):
1. `.AllowAnonymous()` cho endpoint công khai: `/`, `/health`, nhóm `/api/events`, hub SignalR, `MapOpenApi()`.
2. **Middleware** (không phải endpoint) đứng sau `UseAuthorization` — Swagger UI, Hangfire dashboard, `UseStaticFiles` — bị 401 → dời lên **trước** `UseAuthentication` (hoặc dạng endpoint: `MapHangfireDashboard().AllowAnonymous()`).
3. Code suy "cần token" từ `IAuthorizeData` (OpenAPI transformer) → đổi thành "không có `IAllowAnonymous`" (đo thật: 12 operation có `security`, 3 không).
4. Đường dẫn không tồn tại → 401 thay vì 404.

**Lưu ý**
- Không fallback: quên `RequireAuthorization` = endpoint mở (đã thử: `POST /api/dev/booking/backfill-inventory`, `/api/dev/payments/charge` không token → 200).
- `AddPolicy` hai lần cùng tên không báo lỗi, bản sau **ghi đè** bản trước.
- Một số IdP gửi scope dạng **mảng** hoặc claim tên `scp` (Microsoft Entra ID) → soi token thật.

→ README [2.L](README.md#l-policy-kiểm-scope-buổi-61), [2.M](README.md#m-default-policy-và-fallback-policy-buổi-61)

---

## 14. Gọi tay bằng PowerShell

Chạy ở thư mục gốc learning-notes, Identity đang chạy.

```powershell
. .\src\25_AuthOAuth\oauth-helpers.ps1
$id = "https://localhost:7026"

# Discovery + JWKS
$d = Invoke-RestMethod "$id/.well-known/openid-configuration"
$d | Select-Object issuer, token_endpoint, jwks_uri, grant_types_supported, code_challenge_methods_supported, scopes_supported
Invoke-RestMethod $d.jwks_uri | ConvertTo-Json -Depth 5

# Client credentials (secret đọc từ user-secrets, không in ra)
$line = dotnet user-secrets list --project "D:\MyData\MyProjects\Identity\src\Identity.Server" | Where-Object { $_ -like "Clients:tickethub-tests:ClientSecret*" }
$secret = ($line -split " = ", 2)[1]
$cc = Invoke-RestMethod -Method Post "$id/connect/token" -Body @{ grant_type = "client_credentials"; client_id = "tickethub-tests"; client_secret = $secret; scope = "tickethub.api" }
Read-Jwt $cc.access_token 0     # header
Read-Jwt $cc.access_token       # payload

# Authorization code + PKCE (spa-demo không cần chạy: code nằm trên thanh địa chỉ)
$pkce = New-Pkce
$state = [guid]::NewGuid().ToString("N")
$redirect = "http://localhost:5173/callback"
$scope = "openid profile email offline_access api.read"
Start-Process "$id/connect/authorize?client_id=spa-demo&response_type=code&redirect_uri=$([uri]::EscapeDataString($redirect))&scope=$([uri]::EscapeDataString($scope))&state=$state&nonce=n-$state&code_challenge=$($pkce.Challenge)&code_challenge_method=S256"
$code = "<dán code ở đây>"      # kiểm state trùng $state
$t = Invoke-RestMethod -Method Post "$id/connect/token" -Body @{ grant_type = "authorization_code"; client_id = "spa-demo"; code = $code; redirect_uri = $redirect; code_verifier = $pkce.Verifier }

# Đọc token
Read-Jwt $t.id_token
ConvertFrom-UnixTime (Read-Jwt $t.access_token).exp
$t.refresh_token.Split('.').Count   # 5 → JWE

# Userinfo
Invoke-RestMethod "$id/connect/userinfo" -Headers @{ Authorization = "Bearer $($t.access_token)" }

# Refresh (xoay vòng)
$t2 = Invoke-RestMethod -Method Post "$id/connect/token" -Body @{ grant_type = "refresh_token"; client_id = "spa-demo"; refresh_token = $t.refresh_token }
$t2.refresh_token -ne $t.refresh_token   # True
```

**Kết quả đo thật**

| Bước | Kết quả |
|---|---|
| Discovery | `issuer` = `https://localhost:7026/`; grant `authorization_code, refresh_token, client_credentials`; PKCE chỉ `S256`; `scopes_supported` = `openid, offline_access, profile, email`; JWKS một khóa `RSA / sig / RS256` |
| Client credentials | Chỉ `access_token`, `token_type`, `expires_in` (899) |
| Code + PKCE | Đủ ba token; `name` / `email` chỉ trong id token; access `aud = demo-api`, id `aud = spa-demo` |
| Userinfo | `200 {"sub":…,"name":…,"email":…,"email_verified":true}` (lọc theo scope, `UserInfoController`) |
| Refresh | Refresh token mới ≠ cũ; `oi_au_id` giống; `oi_tkn_id`, `jti` khác |

→ README [3.A](README.md#a-chạy-hai-flow-bằng-tay-trên-identity-buổi-60)

## 15. Cấu hình mẫu (TicketHub)

```csharp
services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.Authority = configuration["Identity:Authority"];      // https://localhost:7026/
        options.Audience = configuration["Identity:Audience"];        // tickethub-api
        options.MapInboundClaims = false;                              // giữ "sub", "scope"
        // sửa TỪNG thuộc tính — không gán new TokenValidationParameters
        options.TokenValidationParameters.NameClaimType = "sub";
        options.TokenValidationParameters.ClockSkew = TimeSpan.FromSeconds(30);
        options.TokenValidationParameters.ValidTypes = ["at+jwt"];
        options.Events = new JwtBearerEvents
        {
            OnAuthenticationFailed = context =>
            {
                context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>()
                    .CreateLogger("AuthExtensions")
                    .LogWarning("JWT rejected: {Reason}", context.Exception.Message);
                return Task.CompletedTask;
            }
        };
    });

// dựng policy một lần, dùng cho có tên + default + fallback
var apiScope = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().RequireScope("tickethub.api").Build();
services.AddAuthorizationBuilder()
    .AddPolicy("tickethub.api", apiScope)
    .SetDefaultPolicy(apiScope)
    .SetFallbackPolicy(apiScope);
```

```csharp
// Program.cs — middleware dev TRƯỚC auth, endpoint công khai AllowAnonymous
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
    app.UseSwaggerUI(...);
    app.UseHangfireDashboard("/hangfire");
    app.UseStaticFiles();
}
app.UseAuthentication();
app.UseAuthorization();
app.MapGet("/", () => "TicketHub API").AllowAnonymous();
app.MapHealthChecks("/health").AllowAnonymous();
app.MapHub<EventsHub>("/hubs/events").AllowAnonymous();
```

**Ví dụ — chạy với Identity thật (cổng 5200, đo thật)**

```text
/  /health  /openapi/v1.json  /swagger/index.html  /realtime.html  /hangfire  /api/events  → 200
POST /hubs/events/negotiate                            → 200
POST /api/dev/booking/backfill-inventory (không token) → 401 Bearer
POST /api/dev/organizers/me  (token thật)              → 200 {"sub":"tickethub-tests","created":false}
POST /api/dev/organizers/me  (token + "x")             → 401 Bearer error="invalid_token", error_description="The signature is invalid"
log: JWT rejected: IDX10511: Signature validation failed. Keys tried: 'Microsoft.IdentityModel.Tokens.X509SecurityKey, …
```

**Lưu ý**
- API trong container gọi Identity trên host: `Authority` (issuer) khác địa chỉ tải metadata → dùng `MetadataAddress` (mục 24).
- Khóa ký thật của Identity là `X509SecurityKey` (chứng chỉ); test dùng `RsaSecurityKey` — JwtBearer xử lý như nhau.
- Lấy token test: `.\scripts\get-test-token.ps1` → dán vào `@token` trong `TicketHub.Api.http` (reset placeholder trước khi commit).

→ README [3.B](README.md#b-siết-jwtbearer-policy-và-test-bằng-token-tự-ký--tickethub-buổi-61) bước 3–7

## 16. Test bằng token tự ký

**Là gì** — `TestAuthHandler` thay hẳn JwtBearer → audience, chữ ký, hạn, `ClockSkew`, `ValidTypes` không chạy → **xanh giả**. Cách đúng: tự ký token giống Identity, chỉ thay **nguồn khóa** của JwtBearer.

```text
TestTokens  ──ký bằng khóa RSA sinh lúc chạy test──►  token giống Identity (RS256, at+jwt, iss, aud, scope, sub)
TicketHubApiFactory  ──options.Configuration = { Issuer, SigningKeys = khóa công khai đó }──►  JwtBearer của Program.cs
```

```csharp
// TestTokens: khóa RSA sinh lúc chạy test, ký giống Identity
public static readonly RsaSecurityKey SigningKey = new(RSA.Create(2048)) { KeyId = "tickethub-test-key" };
var descriptor = new SecurityTokenDescriptor
{
    Issuer = "https://localhost:7026/",
    Audience = "tickethub-api",
    IssuedAt = exp.AddMinutes(-15),
    NotBefore = exp.AddMinutes(-15),
    Expires = exp,
    TokenType = "at+jwt",
    Claims = new Dictionary<string, object> { ["sub"] = sub, ["scope"] = scope },
    SigningCredentials = new SigningCredentials(SigningKey, SecurityAlgorithms.RsaSha256)
};
new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false }.CreateToken(descriptor);

// TicketHubApiFactory.ConfigureTestServices: chỉ thay NGUỒN KHÓA
services.Configure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
{
    var configuration = new OpenIdConnectConfiguration { Issuer = TestTokens.Issuer };
    configuration.SigningKeys.Add(TestTokens.SigningKey);
    options.Configuration = configuration;      // → StaticConfigurationManager, không gọi Identity
});

client.DefaultRequestHeaders.Authorization = new("Bearer", TestTokens.Create(sub));
```

**Ví dụ — các ca của `JwtAuthenticationTests` (sau khi sửa: 49/49 xanh cả bộ)**

| Ca | Kết quả |
|---|---|
| Không token | 401 |
| Scope có `tickethub.api` (một hay nhiều scope) | 200 |
| Thiếu scope | 403 |
| Sai aud / iss / khóa, hết hạn 1 hay 6 phút, `typ JWT` | 401 `invalid_token` |
| Endpoint quên policy, không token | 401 (fallback) |
| `/`, `/health`, `/api/events`, OpenAPI, Swagger UI, `/realtime.html` | 200 |

**Lưu ý**
- Kiểm được **cấu hình thật**: Audience, issuer, chữ ký, ClockSkew, ValidTypes, `NameClaimType`, policy, `AllowAnonymous`, thứ tự middleware. Không kiểm: tải discovery / JWKS thật (thử tay với Identity).
- `SetDefaultTimesOnTokenCreation = false` → tạo được token đã hết hạn.
- Một tiến trình test chỉ dựng **một** app TicketHub (Serilog `CreateBootstrapLogger` tĩnh → `The logger is already frozen`) → mọi test dùng chung `TicketHubApiFactory`.
- `TestAuthHandler` vẫn hợp với test nghiệp vụ thuần, không dùng để test xác thực.

→ README [2.N](README.md#n-test-xác-thực-bằng-token-tự-ký-buổi-61)

---

## 17. Endpoint và discovery

| Endpoint (Identity) | Dùng cho | Chuẩn |
|---|---|---|
| `/.well-known/openid-configuration` | Discovery: issuer, các endpoint, `jwks_uri`, grant / scope / PKCE hỗ trợ | OIDC Discovery, RFC 8414 |
| `/.well-known/jwks` | Khóa **công khai** kiểm chữ ký (`kid`) | RFC 7517 |
| `/connect/authorize` | Bắt đầu đăng nhập (trình duyệt) | RFC 6749 §3.1 |
| `/connect/token` | Đổi code / refresh token / client credentials lấy token | RFC 6749 §3.2 |
| `/connect/userinfo` | Thông tin người dùng theo access token (lọc theo scope) | OIDC Core §5.3 |
| `/connect/revocation` | Thu hồi token | RFC 7009 |
| `/connect/endsession` | Đăng xuất | OIDC RP-Initiated Logout |

| Trường discovery | Identity (đo thật) |
|---|---|
| `issuer` | `https://localhost:7026/` |
| `grant_types_supported` | `authorization_code, refresh_token, client_credentials` |
| `code_challenge_methods_supported` | `S256` |
| `scopes_supported` | `openid, offline_access, profile, email` — scope API (`tickethub.api`, `api.read`) lưu trong DB nên **không** liệt kê (vẫn dùng được) |

## 18. Bảng tham số JwtBearer và TokenValidationParameters

**`JwtBearerOptions`**

| Tham số | Mặc định | Ghi chú |
|---|---|---|
| `Authority` | — | Base URL IdP; tải `{Authority}/.well-known/openid-configuration` |
| `MetadataAddress` | `{Authority}/.well-known/openid-configuration` | Đặt riêng khi địa chỉ tải metadata khác issuer (container) |
| `Audience` | — | Dùng làm `ValidAudience` nếu chưa đặt |
| `RequireHttpsMetadata` | `true` | Chỉ tắt khi dev |
| `MapInboundClaims` | `true` | `false` để giữ `sub`, `scope` |
| `SaveToken` | `true` | Lưu token vào `AuthenticationProperties` |
| `IncludeErrorDetails` | `true` | `error_description` trong `WWW-Authenticate` |
| `RefreshOnIssuerKeyNotFound` | `true` | Gặp `kid` lạ → tải lại metadata |
| `AutomaticRefreshInterval` | 12 giờ | Chu kỳ tải lại metadata / JWKS |
| `RefreshInterval` | 5 phút | Khoảng tối thiểu giữa hai lần tải lại |
| `Configuration` | `null` | Đặt sẵn → `StaticConfigurationManager`, không gọi mạng (test) |

**`TokenValidationParameters`**

| Tham số | Mặc định | Lỗi khi sai | Ghi chú |
|---|---|---|---|
| `ValidateIssuer` / `ValidIssuer` | `true` / từ discovery | `IDX10205` | |
| `ValidateAudience` / `ValidAudience` | `true` / `options.Audience` | `IDX10214` | Luôn đặt `Audience` |
| `ValidateLifetime` | `true` | `IDX10223` | |
| `ClockSkew` | **5 phút** | — | TicketHub 30 giây |
| `RequireExpirationTime` | `true` | | Token không có `exp` bị từ chối |
| `RequireSignedTokens` | `true` | | `alg: none` bị từ chối |
| `ValidateIssuerSigningKey` | `false` | | Chỉ kiểm bản thân khóa (vd. hạn chứng chỉ); chữ ký **vẫn luôn kiểm** |
| `IssuerSigningKeys` | từ JWKS | `IDX10511`, `IDX10503` | |
| `ValidTypes` | rỗng = **không kiểm** | `IDX10257` | TicketHub `["at+jwt"]` |
| `ValidAlgorithms` | rỗng = mọi thuật toán khóa hỗ trợ | | |
| `NameClaimType` | `ClaimTypes.Name` (URI dài; claim `name` được map vào khi `MapInboundClaims = true`) | | TicketHub `sub` |
| `RoleClaimType` | `ClaimTypes.Role` | | |

## 19. Mã lỗi: OAuth, Bearer, IDX

**Token endpoint (RFC 6749 §5.2)**

| `error` | Khi nào | Ví dụ đo thật |
|---|---|---|
| `invalid_request` | Thiếu / sai tham số | Thiếu `code_challenge`; client public xin client_credentials; Identity (OpenIddict) cũng dùng cho scope không được phép |
| `invalid_client` | Xác thực client thất bại (401) | Secret sai |
| `invalid_grant` | Code / refresh token / verifier sai, hết hạn, đã dùng | `code_verifier` sai, `already redeemed`, `no longer valid` |
| `unauthorized_client` | Client không được dùng grant này | |
| `unsupported_grant_type` | Server không hỗ trợ grant | |
| `invalid_scope` | Scope sai / vượt quyền (theo RFC) | |

**Resource server — `WWW-Authenticate: Bearer` (RFC 6750 §3.1)**

| `error` | HTTP | Nghĩa |
|---|---|---|
| (không có `error`) | 401 | Không gửi token |
| `invalid_request` | 400 | Request sai dạng |
| `invalid_token` | 401 | Token hết hạn / sai chữ ký / sai aud… |
| `insufficient_scope` | 403 | Thiếu scope (ASP.NET Core trả 403 không kèm mã này) |

**IdentityModel (`IDXxxxxx`)**

| Mã | Lỗi |
|---|---|
| `IDX10223` | Hết hạn (`ValidTo`, `Current time`) |
| `IDX10257` | `typ` không nằm trong `ValidTypes` |
| `IDX10214` | Sai audience |
| `IDX10205` | Sai issuer |
| `IDX10511` | Chữ ký sai (khóa sai / token bị sửa) |
| `IDX10503` | `kid` không có trong JWKS |
| `IDX14102` | Không giải mã được header (token rác) |
| `IDX10204` | Không có issuer để so — thường do **không tải được metadata** ([mục 24](../24_Containerization/CHEATSHEET.md)) |

## 20. Lưu token ở client

| Cách | Rủi ro | Ghi chú |
|---|---|---|
| `localStorage` | XSS đọc được, sống qua phiên | Tránh |
| `sessionStorage` (`spa-demo`) | XSS đọc được | Giảm thiểu: access ngắn, refresh xoay vòng + phát hiện reuse, CSP chặt |
| Bộ nhớ JS | Mất khi tải lại trang | Kết hợp silent renew |
| **BFF** (server giữ token, trình duyệt chỉ có cookie `HttpOnly` `Secure` `SameSite`) | CSRF → cần `SameSite` / anti-forgery | An toàn nhất cho SPA |

→ README [4.G](README.md#g-lưu-token-trong-trình-duyệt-buổi-60)

## 21. Bẫy hay gặp

| Triệu chứng | Nguyên nhân | Cách sửa | README |
|---|---|---|---|
| API trả 401 với token vừa đăng nhập | Gửi **id token** (`aud` = client, `typ JWT`) | Access token cho API, id token cho client | [4.A](README.md#a-gửi-id-token-cho-api-buổi-60) |
| Không thấy `name` / `email` / `role` trong access token | Access token chỉ có `sub` | Tra theo `sub` / userinfo; phân quyền ở app | [4.B](README.md#b-đọc-quyền--thông-tin-người-dùng-từ-access-token-buổi-60) |
| Dữ liệu nhạy cảm lộ qua token | Tưởng JWT là bí mật (chỉ base64url) | Không nhét dữ liệu nhạy cảm vào claim | [4.C](README.md#c-tưởng-jwt-là-bí-mật-buổi-60) |
| Token nhiều scope bị 403 | So `scope` như một giá trị / `RequireClaim` | Tách chuỗi (`RequireScope`) | [4.D](README.md#d-kiểm-scope-như-một-mảng-buổi-60), [4.J](README.md#j-requireclaimscope--buổi-61) |
| Không có refresh token / id token | Quên `offline_access` / `openid` | Xin đúng scope | [4.E](README.md#e-quên-offline_access--quên-openid-buổi-60) |
| Token đã thu hồi vẫn gọi được API | API kiểm JWT cục bộ | Access token ngắn; nhạy cảm thì introspection | [4.F](README.md#f-thu-hồi-không-có-hiệu-lực-với-api-kiểm-cục-bộ-buổi-60) |
| Token bị XSS lấy | Token trong `sessionStorage` | Token ngắn, refresh xoay vòng, CSP, BFF | [4.G](README.md#g-lưu-token-trong-trình-duyệt-buổi-60) |
| Token hết hạn 1 phút vẫn 200 | `ClockSkew` mặc định 5 phút | 30 giây | [4.H](README.md#h-tin-clockskew-mặc-định-buổi-61) |
| Id token / token khác loại lọt | Không kiểm `typ` | `ValidTypes = ["at+jwt"]` | [4.I](README.md#i-không-kiểm-typ-buổi-61) |
| Endpoint dev gọi không token → 200 | Quên `RequireAuthorization`, không fallback | Fallback policy + `AllowAnonymous` | [4.K](README.md#k-quên-requireauthorization-không-có-fallback-buổi-61) |
| Swagger UI / Hangfire / file tĩnh 401 | Middleware sau `UseAuthorization` bị fallback chặn | Đặt trước `UseAuthentication` | [4.L](README.md#l-fallback-chặn-cả-middleware-đứng-sau-useauthorization-buổi-61) |
| `User.Identity.Name` = null sau khi siết | `TokenValidationParameters = new …` thay cả đối tượng | Sửa từng thuộc tính | [4.M](README.md#m-gán-new-tokenvalidationparameters-trong-addjwtbearer-buổi-61) |
| Test auth xanh mà cấu hình sai | `TestAuthHandler` bỏ qua JwtBearer | Token tự ký + `options.Configuration` | [4.N](README.md#n-test-xác-thực-bằng-handler-giả-buổi-61) |
| 401 không có `error_description` | Lỗi `typ` / token rác không được dịch | Log `OnAuthenticationFailed` | [2.K](README.md#k-đọc-lý-do-bị-từ-chối-buổi-61) |
| Log không có lý do 401 | JwtBearer log Information, bị lọc | `OnAuthenticationFailed` → Warning | [2.K](README.md#k-đọc-lý-do-bị-từ-chối-buổi-61) |
| Swagger ổ khóa ngược | Thiếu `!` khi đổi điều kiện sang `IAllowAnonymous` | Kiểm bằng mắt trên Swagger | [3.B](README.md#b-siết-jwtbearer-policy-và-test-bằng-token-tự-ký--tickethub-buổi-61) |
| Policy cũ "không có tác dụng" | `AddPolicy` hai lần cùng tên → bản sau ghi đè | Một tên, một chỗ khai | [3.B](README.md#b-siết-jwtbearer-policy-và-test-bằng-token-tự-ký--tickethub-buổi-61) |
| `The logger is already frozen` | Factory thứ hai trong cùng tiến trình test (Serilog tĩnh) | Dùng chung một factory | [2.N](README.md#n-test-xác-thực-bằng-token-tự-ký-buổi-61) |
| Sửa code ngoài VS, chạy lại vẫn lỗi cũ | VS chạy **DLL cũ** | Rebuild, kiểm lại endpoint | [3.B](README.md#b-siết-jwtbearer-policy-và-test-bằng-token-tự-ký--tickethub-buổi-61) |
| `IDX10204` trong container | Không tải được metadata | `MetadataAddress` (mục 24) | — |

## 22. Câu hỏi phỏng vấn

1. **Authentication và authorization khác nhau? 401 và 403?** Authentication = bạn là ai; authorization = được làm gì. 401: chưa xác thực / token không hợp lệ; 403: đã xác thực nhưng thiếu quyền (thiếu scope). JwtBearer lo xác thực, policy lo phân quyền. → [10](#10-jwtbearer-kiểm-token-thế-nào)
2. **OAuth2 và OpenID Connect khác nhau?** OAuth2 = ủy quyền, ra access token cho API. OIDC = lớp xác thực trên OAuth2, bật bằng scope `openid`, thêm id token, userinfo, discovery. → [1](#1-oauth2-và-openid-connect)
3. **Bốn vai trò trong OAuth2?** Resource owner, client, authorization server, resource server — ở đây: người dùng, `spa-demo`, Identity, TicketHub. → [1](#1-oauth2-và-openid-connect)
4. **Client public và confidential?** Public không giữ được secret (SPA, mobile) → PKCE; confidential chạy trên server → `client_secret` / `private_key_jwt`. → [2](#2-client-public-và-confidential)
5. **Chọn flow nào cho SPA / mobile, cho service gọi service?** Người dùng → Authorization Code + PKCE; máy với máy → Client Credentials (`sub` = client_id, không refresh token). Implicit không nên dùng, Password bị cấm (RFC 9700). → [3](#3-chọn-grant-nào)
6. **PKCE là gì, chống gì?** Client tạo `code_verifier`, gửi `code_challenge = BASE64URL(SHA256(verifier))` lúc authorize, gửi verifier lúc đổi code → code lộ vẫn vô dụng. → [4](#4-authorization-code--pkce)
7. **`state` và `nonce` để làm gì? PKCE có thay `state` không?** `state` chống CSRF / login injection; `nonce` chống phát lại id token. PKCE không thay `state`. → [4](#4-authorization-code--pkce)
8. **Access token, ID token, refresh token khác nhau?** Access cho API (`aud` = API, ngắn); id cho client (`aud` = client_id, không gửi API); refresh chỉ gửi Identity để lấy token mới (dài). → [7](#7-ba-loại-token)
9. **JWT gồm những phần nào? Có bí mật không?** `header.payload.signature`, Base64url — ai cũng đọc được; chữ ký chỉ chống sửa. Cần bí mật thì JWE. → [6](#6-cấu-trúc-jwt-chữ-ký-và-jwks)
10. **RS256 khác HS256?** RS256 ký khóa riêng, API kiểm bằng khóa công khai từ JWKS; HS256 dùng chung một khóa → ai kiểm được cũng ký được, không hợp cho nhiều API. → [6](#6-cấu-trúc-jwt-chữ-ký-và-jwks)
11. **Các claim quan trọng trong access token? `aud` từ đâu?** `iss`, `aud`, `exp` / `iat`, `sub`, `scope`, `client_id`, `jti`. `aud` từ scope → resource (`tickethub.api` → `tickethub-api`). Không có `name` / `role` → API tra theo `sub`. → [8](#8-claim-trong-token)
12. **API kiểm JWT thế nào? Có gọi Identity mỗi request không?** Không. Tải discovery + JWKS rồi cache (tự tải lại 12 giờ hoặc gặp `kid` lạ); mỗi request kiểm cục bộ: `typ` (nếu đặt), chữ ký, `iss`, `aud`, hạn ± ClockSkew. → [10](#10-jwtbearer-kiểm-token-thế-nào)
13. **Token hết hạn mà API vẫn nhận thêm vài phút?** `ClockSkew` mặc định 5 phút. Đặt 30 giây, sửa từng thuộc tính chứ không gán `new`. → [11](#11-clockskew-và-validtypes)
14. **Refresh token xoay vòng là gì? Dùng lại token cũ thì sao?** Mỗi lần refresh nhận refresh token mới; dùng lại cái cũ → coi là bị đánh cắp, thu hồi cả chuỗi (token mới nhất cũng chết). → [9](#9-refresh-token-xoay-vòng-và-thu-hồi)
15. **Vì sao access token ngắn, refresh token dài? Thu hồi có hiệu lực ngay ở API không?** API kiểm cục bộ nên token thu hồi vẫn dùng được tới khi hết hạn → access ngắn (15 phút); refresh chỉ gửi Identity, kiểm DB mỗi lần → dài (14 ngày). Cần thu hồi tức thì: introspection / reference token. → [9](#9-refresh-token-xoay-vòng-và-thu-hồi)
16. **API trả 401 không rõ lý do — debug thế nào?** Đọc `WWW-Authenticate`; bật log ở `OnAuthenticationFailed`; đọc mã IDX (`IDX10223` hết hạn, `IDX10214` audience, `IDX10205` issuer, `IDX10511` chữ ký, `IDX10204` không tải được metadata). Hay gặp: gửi nhầm id token. → [12](#12-đọc-lý-do-401), [19](#19-mã-lỗi-oauth-bearer-idx)
17. **Kiểm scope trong policy thế nào?** `scope` là một chuỗi cách dấu cách; `RequireClaim` so nguyên chuỗi → token nhiều scope bị 403. Tách chuỗi bằng `RequireAssertion` (`RequireScope`). → [13](#13-policy-scope-default-fallback)
18. **Default policy và fallback policy khác nhau?** Default cho `[Authorize]` / `RequireAuthorization()` không tên; fallback cho endpoint không khai authorize (mặc định `null`). Bật fallback = mặc định đóng; chỗ công khai `AllowAnonymous()`, middleware như Swagger UI dời trước `UseAuthentication`. → [13](#13-policy-scope-default-fallback)
19. **Lưu token ở đâu trên trình duyệt?** `localStorage` / `sessionStorage` bị XSS đọc; giảm thiểu bằng token ngắn, refresh xoay vòng, CSP; an toàn nhất là BFF với cookie `HttpOnly`. → [20](#20-lưu-token-ở-client)
20. **Integration test API có JWT mà vẫn kiểm cấu hình auth thật?** Không dùng `TestAuthHandler`; tự ký token bằng khóa RSA sinh lúc test, đưa khóa công khai vào `JwtBearerOptions.Configuration` → kiểm được aud, hạn, typ, policy, fallback. → [16](#16-test-bằng-token-tự-ký)

## 23. Nguồn

- RFC 6749 — OAuth 2.0: https://www.rfc-editor.org/rfc/rfc6749
- RFC 6750 — Bearer Token Usage: https://www.rfc-editor.org/rfc/rfc6750
- RFC 7636 — PKCE: https://www.rfc-editor.org/rfc/rfc7636
- RFC 9700 — OAuth 2.0 Security Best Current Practice: https://www.rfc-editor.org/rfc/rfc9700
- RFC 7519 — JWT: https://www.rfc-editor.org/rfc/rfc7519 · RFC 9068 — JWT access token (`at+jwt`): https://www.rfc-editor.org/rfc/rfc9068
- RFC 7009 — Token Revocation: https://www.rfc-editor.org/rfc/rfc7009 · RFC 7662 — Introspection: https://www.rfc-editor.org/rfc/rfc7662 · RFC 8414 — AS Metadata: https://www.rfc-editor.org/rfc/rfc8414
- OpenID Connect Core 1.0: https://openid.net/specs/openid-connect-core-1_0.html · Discovery: https://openid.net/specs/openid-connect-discovery-1_0.html
- OpenIddict: https://documentation.openiddict.com/
- ASP.NET Core — JWT bearer authentication: https://learn.microsoft.com/aspnet/core/security/authentication/configure-jwt-bearer-authentication
- ASP.NET Core — Policy-based authorization (default / fallback): https://learn.microsoft.com/aspnet/core/security/authorization/policies
- `TokenValidationParameters`: https://learn.microsoft.com/dotnet/api/microsoft.identitymodel.tokens.tokenvalidationparameters · `ConfigurationManager<T>` (12 giờ / 5 phút): https://learn.microsoft.com/dotnet/api/microsoft.identitymodel.protocols.configurationmanager-1
