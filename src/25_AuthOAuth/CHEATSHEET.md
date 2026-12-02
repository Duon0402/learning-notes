# Auth — OAuth2 / OpenID Connect — Sổ tay tra cứu (Mục 25)

> Ôn nhanh: lý thuyết ngắn, cú pháp, ví dụ, sơ đồ. Bài học chi tiết và kết quả chạy thật: [README.md](README.md). Code thật: `D:\MyData\MyProjects\Identity` (cấp token — OpenIddict 7.7.1) và `D:\MyData\MyProjects\TicketHub` (nhận token — `Auth/AuthExtensions.cs`, `tests/TicketHub.Api.Tests/Auth/`).
>
> Hàm hỗ trợ PowerShell: [oauth-helpers.ps1](oauth-helpers.ps1) (`New-Pkce`, `Read-Jwt`, `ConvertFrom-UnixTime`).

## Mục lục

- [1. OAuth2 và OpenID Connect](#1-oauth2-và-openid-connect)
- [2. Client public và confidential](#2-client-public-và-confidential)
- [3. Authorization Code + PKCE](#3-authorization-code--pkce)
- [4. Client Credentials](#4-client-credentials)
- [5. Endpoint và discovery](#5-endpoint-và-discovery)
- [6. JWT và ba loại token](#6-jwt-và-ba-loại-token)
- [7. Claim trong token](#7-claim-trong-token)
- [8. Refresh token xoay vòng và thu hồi](#8-refresh-token-xoay-vòng-và-thu-hồi)
- [9. Gọi tay bằng PowerShell](#9-gọi-tay-bằng-powershell)
- [10. JwtBearer kiểm token thế nào](#10-jwtbearer-kiểm-token-thế-nào)
- [11. Đọc lý do 401](#11-đọc-lý-do-401)
- [12. Policy: scope, default, fallback](#12-policy-scope-default-fallback)
- [13. Cấu hình mẫu (TicketHub)](#13-cấu-hình-mẫu-tickethub)
- [14. Test bằng token tự ký](#14-test-bằng-token-tự-ký)
- [15. Bẫy hay gặp](#15-bẫy-hay-gặp)

---

## 1. OAuth2 và OpenID Connect

| | OAuth2 | OpenID Connect |
|---|---|---|
| Trả lời | Client **được làm gì** với API (ủy quyền) | Người dùng **là ai** (xác thực) |
| Kết quả | **Access token** → gửi API | **ID token** → client đọc |
| Bật bằng | Mọi request token | Scope `openid` |
| Thêm | — | ID token, `/connect/userinfo`, discovery, `nonce`, logout |

| Vai trò | Trong hệ thống |
|---|---|
| Resource owner | Người dùng (tài khoản Identity) |
| Client | `spa-demo`, `tickethub-postman`, `tickethub-tests` |
| Authorization server | Identity `https://localhost:7026` |
| Resource server | API kiểm token: TicketHub (`aud = tickethub-api`), `demo-api` |

## 2. Client public và confidential

| | Public | Confidential |
|---|---|---|
| Giữ được secret? | **Không** (SPA, mobile, Postman) | **Có** (chạy trên server) |
| Chứng minh mình | **PKCE** | `client_secret` |
| Flow | Authorization Code + PKCE, Refresh | Client Credentials |

Identity từ chối lúc khởi động: client public có secret / client_credentials; redirect không https (trừ loopback); `offline_access` không có grant refresh_token.

## 3. Authorization Code + PKCE

```mermaid
sequenceDiagram
    participant C as Client
    participant B as Trình duyệt
    participant I as Identity
    C->>C: verifier ngẫu nhiên, challenge = BASE64URL(SHA256(verifier))
    C->>B: /connect/authorize?code_challenge=...&state=...&nonce=...
    B->>I: đăng nhập, đồng ý
    I->>B: redirect_uri?code=...&state=...
    B->>C: code (kiểm state)
    C->>I: POST /connect/token code + code_verifier
    I->>I: SHA256(verifier) == challenge?
    I->>C: access_token, id_token, refresh_token
```

| Tham số | Chống |
|---|---|
| `code_challenge` / `code_verifier` (S256) | **Đánh cắp code**: code lộ vẫn vô dụng vì thiếu verifier (verifier không đi qua URL) |
| `state` | **CSRF / login injection**: nhận code không phải do mình xin |
| `nonce` | **Phát lại id token**: Identity chép vào id token, client so lại |

- Identity: PKCE **bắt buộc** mọi client, chỉ `S256` (`plain` bị bỏ). Code sống **5 phút**, dùng **một lần**.
- Verifier sai → `400 invalid_grant: The specified 'code_verifier' is invalid.` Thiếu challenge → `400 invalid_request: The mandatory 'code_challenge' parameter is missing.`

## 4. Client Credentials

```
POST /connect/token  grant_type=client_credentials  client_id  client_secret  scope=tickethub.api
→ access_token, token_type, expires_in        (không refresh token, không id token)
```

- Không có người dùng → `sub` = `client_id`, `name` = tên hiển thị client, không có `oi_au_id`.
- Hết hạn → xin lại bằng secret. Đừng xin `openid` (Identity vẫn trả id token vô nghĩa cho cái máy).

| Lỗi | Kết quả |
|---|---|
| Secret sai | `401 invalid_client` |
| Scope client không được phép | `400 invalid_request: This client application is not allowed to use the specified scope.` |
| Client public xin client_credentials | `400 invalid_request: The 'client_secret' or 'client_assertion' parameter must be specified …` |

## 5. Endpoint và discovery

| Endpoint | Dùng cho |
|---|---|
| `/.well-known/openid-configuration` | Discovery: issuer, các endpoint, `jwks_uri`, grant / scope / PKCE hỗ trợ |
| `/.well-known/jwks` | Khóa **công khai** kiểm chữ ký (`kid`) |
| `/connect/authorize` | Bắt đầu đăng nhập (trình duyệt) |
| `/connect/token` | Đổi code / refresh token / client credentials lấy token |
| `/connect/userinfo` | Thông tin người dùng theo access token (lọc theo scope) |
| `/connect/revocation` | Thu hồi token |
| `/connect/endsession` | Đăng xuất |

Identity: `grant_types_supported` = `authorization_code, refresh_token, client_credentials`; `code_challenge_methods_supported` = `S256`; `scopes_supported` chỉ `openid offline_access profile email` — scope API (`tickethub.api`) nằm trong DB nên discovery không liệt kê.

## 6. JWT và ba loại token

`header.payload.signature` — Base64url, **không bí mật**: ai cầm token cũng đọc được header + payload.

```json
{"alg":"RS256","kid":"079F4742…162C","x5t":"B59H…Fiw","typ":"at+jwt"}
```

| | Access token | ID token | Refresh token |
|---|---|---|---|
| Cho ai | **API** | **Client** | **Identity** |
| Định dạng (Identity) | JWT ký, `typ at+jwt` | JWT ký, `typ JWT` | JWE mã hóa (**5 phần**) |
| `aud` | API (`tickethub-api`) | `client_id` | — |
| Sống | 15 phút | 15 phút | 14 ngày |
| Có khi | Luôn | Scope `openid` | `offline_access` + grant refresh_token |
| Gửi đi | `Authorization: Bearer` | Không gửi API | Chỉ `/connect/token` |

## 7. Claim trong token

| Claim | Nghĩa | Từ đâu |
|---|---|---|
| `iss` | Ai phát hành | `OpenIddict:Issuer` (`https://localhost:7026/`) |
| `iat`, `exp` | Phát hành / hết hạn (giây Unix) | `exp - iat = 900` |
| `aud` | Token cho API nào | Scope → resource (`api.read` → `demo-api`, `tickethub.api` → `tickethub-api`); không scope API → không có `aud` |
| `scope` | Quyền đã cấp — **một chuỗi** cách dấu cách | Xin ∩ được phép ∩ đã đồng ý |
| `sub` | **Ai** — Guid người dùng / client_id | Khóa liên kết trong app (TicketHub `organizers.sub`) |
| `client_id` | App nào xin | |
| `jti` | Id riêng của token | |
| `oi_au_id` | Id lần đồng ý — cả chuỗi refresh dùng chung | OpenIddict |
| `oi_tkn_id` | Id bản ghi token trong DB (thu hồi, reuse) | OpenIddict |

Chỉ id token: `name`, `email`, `email_verified`, `azp`, `nonce`, `at_hash`. Access token **không** có `name` / `email` / `role` — API cần thì tra theo `sub` hoặc gọi userinfo; phân quyền ở từng app.

## 8. Refresh token xoay vòng và thu hồi

```
refresh R1 → access A2 + refresh R2 (R1 đã dùng)       oi_au_id giữ nguyên
dùng lại R1 → 400 already redeemed  + thu hồi CẢ CHUỖI
dùng R2     → 400 no longer valid
đổi cùng code lần 2 → already redeemed + thu hồi token cấp từ code đó (userinfo → 401)
```

- Leeway 30 giây: hai tab refresh cùng lúc không bị coi là tấn công.
- Identity kiểm token trong DB → thu hồi có hiệu lực **ngay ở Identity**. API kiểm JWT **cục bộ** bằng JWKS → vẫn nhận access token đã thu hồi tới khi hết hạn → access ngắn (15 phút), refresh dài (14 ngày).

## 9. Gọi tay bằng PowerShell

```powershell
. .\src\25_AuthOAuth\oauth-helpers.ps1
$id = "https://localhost:7026"
Invoke-RestMethod "$id/.well-known/openid-configuration"

# Client credentials (secret đọc từ user-secrets, không in ra)
$line = dotnet user-secrets list --project "D:\MyData\MyProjects\Identity\src\Identity.Server" | Where-Object { $_ -like "Clients:tickethub-tests:ClientSecret*" }
$cc = Invoke-RestMethod -Method Post "$id/connect/token" -Body @{ grant_type = "client_credentials"; client_id = "tickethub-tests"; client_secret = ($line -split " = ", 2)[1]; scope = "tickethub.api" }
Read-Jwt $cc.access_token 0     # header
Read-Jwt $cc.access_token       # payload

# Authorization code + PKCE (spa-demo không cần chạy: code nằm trên thanh địa chỉ)
$pkce = New-Pkce
Start-Process "$id/connect/authorize?client_id=spa-demo&response_type=code&redirect_uri=$([uri]::EscapeDataString('http://localhost:5173/callback'))&scope=openid%20profile%20email%20offline_access%20api.read&state=s1&nonce=n1&code_challenge=$($pkce.Challenge)&code_challenge_method=S256"
$t = Invoke-RestMethod -Method Post "$id/connect/token" -Body @{ grant_type = "authorization_code"; client_id = "spa-demo"; code = "<code>"; redirect_uri = "http://localhost:5173/callback"; code_verifier = $pkce.Verifier }

# Refresh
Invoke-RestMethod -Method Post "$id/connect/token" -Body @{ grant_type = "refresh_token"; client_id = "spa-demo"; refresh_token = $t.refresh_token }
```

## 10. JwtBearer kiểm token thế nào

```mermaid
flowchart TD
    R[Request] --> H{Có Bearer token?}
    H -- không --> N[Chưa xác thực]
    H -- có --> V{typ, chữ ký, iss, aud, hạn đều đúng?}
    V -- không --> F[Fail: invalid_token]
    V -- có --> OK[User có claim]
    N --> P[Authorization: chạy policy]
    F --> P
    OK --> P
    P -- cần đăng nhập mà chưa --> E1[401 + WWW-Authenticate]
    P -- đã đăng nhập, không đạt --> E2[403]
    P -- đạt --> E3[Endpoint]
```

- Khóa + issuer: tải discovery → `jwks_uri` **một lần**, cache (tải lại sau 24 giờ hoặc gặp `kid` lạ). Mỗi request kiểm **cục bộ**, không gọi Identity.
- JwtBearer = **xác thực** (401). Policy / scope = **authorization** chạy sau (403).

| `TokenValidationParameters` | Mặc định | Nên |
|---|---|---|
| Issuer, Audience | Kiểm (từ discovery / `options.Audience`) | Luôn đặt `Audience` |
| Chữ ký | Luôn kiểm; không ký → từ chối | |
| `ClockSkew` | **5 phút** (nhận token hết hạn thêm 5 phút) | **30 giây** |
| `ValidTypes` | **Không kiểm** (id token lọt nếu aud khớp) | `["at+jwt"]` |
| `NameClaimType` | `name` | `sub` (+ `MapInboundClaims = false`) |

## 11. Đọc lý do 401

| Ở đâu | Thấy gì |
|---|---|
| `WWW-Authenticate` | `Bearer error="invalid_token", error_description="The token expired at '…'"` — `typ` sai / token rác chỉ có `invalid_token` |
| Log mặc định JwtBearer | Mức **Information** → bị lọc nếu `Microsoft.AspNetCore: Warning` |
| `OnAuthenticationFailed` | `context.Exception.Message` đầy đủ → tự log Warning |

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

`[PII … is hidden]`, `The audience '(null)'`: IdentityModel giấu dữ liệu; `IdentityModelEventSource.ShowPII = true` chỉ khi debug trên máy.

## 12. Policy: scope, default, fallback

```csharp
// SAI: so nguyên chuỗi → token "openid tickethub.api" bị 403
policy.RequireClaim("scope", "tickethub.api");

// ĐÚNG: tách chuỗi (FindAll: scope dạng mảng → nhiều claim)
public static AuthorizationPolicyBuilder RequireScope(this AuthorizationPolicyBuilder policy, string scope) =>
    policy.RequireAssertion(context => context.User.FindAll("scope")
        .SelectMany(claim => claim.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        .Contains(scope));
```

| Policy | Áp dụng cho | Mặc định ASP.NET Core |
|---|---|---|
| Có tên | `RequireAuthorization("ten")` | — |
| **Default** | `RequireAuthorization()` / `[Authorize]` không tên | Chỉ cần đã đăng nhập |
| **Fallback** | Endpoint **không** có metadata authorize + request **không khớp endpoint** | `null` = cho qua |
| `AllowAnonymous()` | Bỏ qua mọi policy | — |

Bật fallback = **mặc định đóng**. Phải xử lý thêm:
1. `.AllowAnonymous()` cho mọi chỗ công khai: `/`, `/health`, nhóm `/api/events`, hub SignalR, `MapOpenApi()`.
2. Middleware (không phải endpoint) đứng sau `UseAuthorization` — Swagger UI, Hangfire dashboard, `UseStaticFiles` — bị 401 → dời lên **trước** `UseAuthentication`.
3. Code suy "cần token" từ `IAuthorizeData` (OpenAPI transformer) → đổi thành "không có `IAllowAnonymous`".
4. Đường dẫn không tồn tại → 401 thay vì 404.

## 13. Cấu hình mẫu (TicketHub)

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

## 14. Test bằng token tự ký

`TestAuthHandler` thay hẳn JwtBearer → audience, chữ ký, hạn, `ClockSkew`, `ValidTypes` không chạy → **xanh giả**. Thay bằng:

```csharp
// TestTokens: khóa RSA sinh lúc chạy test, ký giống Identity
public static readonly RsaSecurityKey SigningKey = new(RSA.Create(2048)) { KeyId = "tickethub-test-key" };
var descriptor = new SecurityTokenDescriptor
{
    Issuer = "https://localhost:7026/", Audience = "tickethub-api",
    IssuedAt = exp.AddMinutes(-15), NotBefore = exp.AddMinutes(-15), Expires = exp,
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

- Kiểm được **cấu hình thật**: Audience, issuer, chữ ký, ClockSkew, ValidTypes, policy, `AllowAnonymous`, thứ tự middleware. Không kiểm: tải discovery / JWKS thật (thử tay với Identity).
- `SetDefaultTimesOnTokenCreation = false` → tạo được token đã hết hạn.
- Một tiến trình test chỉ dựng **một** app (Serilog bootstrap logger tĩnh → `The logger is already frozen`) → mọi test dùng chung factory.

| Ca | Kết quả |
|---|---|
| Không token | 401 |
| Scope có `tickethub.api` (một hay nhiều scope) | 200 |
| Thiếu scope | 403 |
| Sai aud / iss / khóa, hết hạn 1 hay 6 phút, `typ JWT` | 401 `invalid_token` |
| Endpoint quên policy, không token | 401 (fallback) |
| `/`, `/health`, `/api/events`, OpenAPI, Swagger UI, `/realtime.html` | 200 |

## 15. Bẫy hay gặp

| Bẫy | Hậu quả | Đúng |
|---|---|---|
| Gửi **id token** cho API | 401 (aud = client, typ JWT) | Access token cho API, id token cho client |
| Đọc `name` / `email` / `role` trong access token | Không có | Tra theo `sub` / userinfo; phân quyền ở app |
| Tưởng JWT là bí mật | Ai cầm cũng đọc | Không nhét dữ liệu nhạy cảm |
| `scope` như mảng / `RequireClaim` | Token nhiều scope bị 403 | Tách chuỗi (`RequireScope`) |
| Quên `offline_access` / `openid` | Không refresh token / không id token | Xin đúng scope |
| Thu hồi tưởng có hiệu lực ở API | API kiểm cục bộ vẫn nhận tới khi hết hạn | Access token ngắn; nhạy cảm thì introspection |
| Token trong `sessionStorage` | XSS đọc được | Token ngắn, refresh xoay vòng, CSP, BFF |
| `ClockSkew` mặc định | Token hết hạn sống thêm 5 phút | 30 giây |
| Không `ValidTypes` | Token khác loại lọt | `["at+jwt"]` |
| Quên `RequireAuthorization`, không fallback | Endpoint mở cho mọi người | Fallback policy + `AllowAnonymous` |
| Fallback + middleware sau `UseAuthorization` | Swagger / Hangfire / file tĩnh 401 | Đặt trước `UseAuthentication` |
| `options.TokenValidationParameters = new …` | Mất `NameClaimType` và mặc định | Sửa từng thuộc tính |
| Test bằng `TestAuthHandler` | Xanh giả | Token tự ký + `options.Configuration` |
| Sửa code ngoài VS rồi chạy lại | VS chạy **DLL cũ** | Rebuild, kiểm tra lại endpoint |
