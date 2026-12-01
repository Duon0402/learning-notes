# Nháp buổi 60: Ôn OAuth2 / OpenID Connect trên project Identity

> Kế hoạch TECH: buổi #60 (⭐ 🔴 Bắt buộc) · Kết quả cần có: **Note sơ đồ từng flow lấy từ chính project Identity, giải thích được từng claim trong access token**.
>
> Ôn trên **chính Identity của bạn** (`D:\MyData\MyProjects\Identity` — OpenIddict 7.7.1, .NET 9, chạy `https://localhost:7026`). Không sửa code Identity: chỉ gọi endpoint bằng PowerShell và đọc token. Token và lỗi "đã thử" lấy từ Identity đang chạy và từ bộ test tích hợp của Identity (SQLite riêng, bản sao), ngày 01/12/2026.
>
> **Buổi này Claude chạy toàn bộ và trả lời thay** (theo yêu cầu): bước 0–2 chạy trực tiếp trên Identity `7026`; bước 3–7 cần đăng nhập trên trình duyệt nên chạy trên **bản sao Identity** (cùng code; test tích hợp tự tạo người dùng, đăng nhập, đồng ý) — mỗi bước có mục **Kết quả**.

---

## 1. Mục tiêu (→ README mục 1)

- Phân biệt **OAuth2** (cấp quyền gọi API) và **OpenID Connect** (đăng nhập — biết người dùng là ai); bốn vai trò và hai loại client.
- Vẽ và tự chạy bằng tay hai flow Identity đang dùng: **Authorization Code + PKCE** (người dùng) và **Client Credentials** (máy với máy); cộng **Refresh Token** xoay vòng.
- Đọc từng phần của JWT và **giải thích từng claim** trong access token / id token thật do Identity cấp.

---

## 2. Bản chất (→ README mục 2.A–H)

### A. OAuth2 và OpenID Connect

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

### B. Client public và confidential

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

### C. Authorization Code + PKCE — người dùng đăng nhập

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

### D. Client Credentials — máy với máy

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

### E. Cấu trúc JWT

`header.payload.signature` — mỗi phần Base64url. Header + payload **chỉ mã hóa base64, không bí mật**: ai cầm token cũng đọc được.

| Phần | Nội dung (token thật của Identity) |
|---|---|
| Header | `{"alg":"RS256","kid":"079F47…162C","x5t":"B59H…Fiw","typ":"at+jwt"}` |
| Payload | Các claim (mục G) |
| Signature | RSA-SHA256 trên `header.payload` bằng **khóa riêng** của Identity |

- `kid` chỉ khóa nào trong **JWKS** (`/.well-known/jwks`) dùng để kiểm chữ ký — API tải JWKS qua discovery, không cần gọi Identity cho từng request.
- `typ`: `at+jwt` = access token (RFC 9068), `JWT` = id token → API có thể từ chối id token gửi nhầm làm access token.
- Identity gọi `DisableAccessTokenEncryption()` → access token là JWT ký nhưng **không mã hóa** (API đọc được). Refresh token và code **mã hóa** (JWE — 5 phần, đã thử: refresh token dài 3325 ký tự, 5 phần) → chỉ Identity đọc.

### F. Ba loại token

| | Access token | ID token | Refresh token |
|---|---|---|---|
| Cho ai | **API** | **Client** | **Identity** (client cất giữ) |
| Định dạng (Identity) | JWT ký (`at+jwt`) | JWT ký (`JWT`) | Mã hóa (JWE) |
| `aud` | API (`tickethub-api`, `demo-api`) | `client_id` | — |
| Sống (Identity) | 15 phút | 15 phút | 14 ngày |
| Khi nào có | Luôn | Có scope `openid` | Có `offline_access` + grant refresh_token |
| Gửi đi đâu | Header `Authorization: Bearer` | Không gửi cho API | Chỉ `/connect/token` |

ID token **không** dùng để gọi API (sai `aud`, sai mục đích). Access token **không** để client đọc thông tin người dùng (dùng id token / userinfo).

### G. Claim trong token (đọc từ token thật)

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

### H. Refresh token xoay vòng và phát hiện dùng lại

- Đổi refresh token → nhận access token **mới** + refresh token **mới** (rolling); token cũ bị đánh dấu đã dùng.
- Dùng lại refresh token **cũ** → `invalid_grant` **và** OpenIddict thu hồi cả chuỗi (cùng `oi_au_id`) → token mới nhất cũng chết. Lý do: hai bên cùng cầm một refresh token = có kẻ đánh cắp, không biết ai là chủ thật → khóa hết, người dùng đăng nhập lại.
- Tương tự với **authorization code**: đổi code lần hai → `already redeemed` và token đã cấp từ code đó bị thu hồi (RFC 6749 §4.1.2 khuyến nghị).
- Identity: khoảng cho phép dùng lại (leeway) mặc định 30 giây (bản test đặt 0); refresh token sống 14 ngày; mỗi lần refresh **dựng lại claim từ DB** → đổi tên người dùng thì token sau có tên mới.
- `spa-demo` (`oidc-client-ts`): `automaticSilentRenew` dùng refresh token ~60 giây trước khi hết hạn; lưu token ở `sessionStorage`; đăng xuất gọi `/connect/revocation` rồi `/connect/endsession`.

---

## 3. Thực hành (→ README mục 3.A)

### A. Chạy hai flow bằng tay trên Identity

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

---

## 4. Bẫy thường gặp (→ README mục 4.A–G)

### A. Gửi ID token cho API
ID token `aud` = client, `typ` = `JWT`; API kiểm `aud` / `typ` → 401. Đúng: access token cho API, id token cho client.

### B. Đọc quyền / thông tin người dùng từ access token
Access token của Identity chỉ có `sub` (không `name`, `email`, `role`). API cần thì tra DB của mình theo `sub` hoặc gọi userinfo; phân quyền theo dữ liệu của app (TicketHub: `organizers`).

### C. Tưởng JWT là bí mật
Header + payload chỉ base64url — ai cầm token cũng đọc. Không nhét dữ liệu nhạy cảm vào claim; token lộ = người khác dùng được tới khi hết hạn.

### D. Kiểm `scope` như một mảng
`scope` là **một chuỗi** cách nhau bằng dấu cách (`"openid profile api.read"`). So `== "tickethub.api"` sai khi có nhiều scope → phải tách chuỗi (TicketHub `AuthPolicies` đã làm vậy).

### E. Quên `offline_access` / quên `openid`
Không `offline_access` → không refresh token (đã thử); không `openid` → không id token, không userinfo. Ngược lại client credentials xin `openid` vẫn nhận id token vô nghĩa.

### F. Thu hồi không có hiệu lực với API kiểm cục bộ
Identity kiểm token trong DB (token entry validation) nên thu hồi có hiệu lực ngay **ở Identity**; API kiểm JWT bằng JWKS không biết token bị thu hồi → access token sống ngắn, nhạy cảm thì dùng introspection / reference token.

### G. Lưu token trong trình duyệt
SPA (`spa-demo`) để token trong `sessionStorage` — XSS đọc được. Giảm thiểu: access token ngắn, refresh token xoay vòng + phát hiện reuse (mục 2.H), CSP chặt; mạnh hơn là mô hình BFF (server giữ token, trình duyệt chỉ có cookie).

---

## 5. Câu hỏi tự kiểm tra (→ README mục 5, câu 1–3)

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

---

## 6. Checklist (→ README mục 6)

- [x] **Buổi 60:** ⭐ Ôn OAuth2 / OpenID Connect trên project Identity
