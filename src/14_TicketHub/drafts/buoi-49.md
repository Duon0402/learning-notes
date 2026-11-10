# Nháp buổi 49: CRUD sự kiện, xác thực JWT từ Identity, phân quyền

> Kế hoạch TECH: buổi #49 (🔴 Bắt buộc) · Kết quả cần có: **API có đăng nhập, phân quyền và CRUD đầy đủ**.
>
> Code ở repo [TicketHub](https://github.com/Duon0402/TicketHub) (private). Identity chạy local: `D:\MyData\MyProjects\Identity` (`https://localhost:7026`). Phiên bản: .NET 10, `Microsoft.AspNetCore.Authentication.JwtBearer` 10.0.14.

---

## 1. Mục tiêu (→ README mục 1)

- Nối TicketHub với Identity: API tự kiểm JWT (chữ ký, issuer, audience, hạn) mà không gọi về Identity mỗi request.
- Phân biệt rõ **xác thực** (bạn là ai — Identity lo) và **phân quyền** (bạn được làm gì — app lo, bằng dữ liệu của app).
- CRUD sự kiện cho ban tổ chức, danh sách / chi tiết cho khách (US-04, US-06), chống IDOR.

---

## 2. Bản chất (→ README mục 2.K–O)

### K. Identity chỉ xác thực, app tự phân quyền

Đọc `Identity/docs/integration-guide.md` (mục 5–7) thấy hai điều **ngược với giả định ở #45**, đã sửa lại `design.md`:

| Giả định cũ | Thực tế | Sửa |
|---|---|---|
| Token có claim `role = organizer` | Token chỉ có `iss`, `aud`, `exp`, `sub`, `scope`, `client_id` | Bảng `events.organizers` (khóa `sub`) |
| Token có claim `email` | Access token không có email (không mã hóa nên cố ý để ít thông tin) | Booking gọi `/connect/userinfo` bằng access token khi giữ vé |

Vì sao role nằm ở app: mỗi app có role riêng (ban tổ chức chỉ có nghĩa với TicketHub); đổi role trong DB của app có hiệu lực **ngay**, còn role trong token phải chờ token hết hạn (15 phút).

### L. JwtBearer kiểm token thế nào

```
Lần đầu:  TicketHub ──GET /.well-known/openid-configuration──► Identity
                    ──GET /.well-known/jwks (khóa công khai)──► Identity      (cache, tự tải lại khi Identity đổi khóa)
Mỗi request: Authorization: Bearer <JWT>
          TicketHub tự kiểm: chữ ký (bằng khóa công khai) · iss = Authority · aud = tickethub-api · exp chưa qua
          → không gọi Identity
```

| Cấu hình | Giá trị | Sai / thiếu thì |
|---|---|---|
| `Authority` | `https://localhost:7026/` | Không tải được khóa, issuer không khớp → 401 `The issuer '…' is invalid` |
| `Audience` | `tickethub-api` (= `Resource` của API scope trong Identity) | Token cấp cho API khác vẫn lọt vào |
| `MapInboundClaims = false` | | `sub` bị đổi tên thành `http://schemas.xmlsoap.org/ws/2005/05/identity/claims/nameidentifier` → `FindFirst("sub")` trả `null` |

Thêm policy kiểm **scope**: `aud` đúng nhưng client chỉ xin scope khác thì không cho dùng. Lưu ý `scope` là **một chuỗi** cách nhau bằng dấu cách.

→ bước 3

### M. Ba tầng kiểm tra, ba status code

```
Request ──► Có token hợp lệ? ──không──► 401 Unauthorized   (xác thực: không biết bạn là ai)
               │ có
               ▼
            Là ban tổ chức? ──không──► 403 Forbidden      (phân quyền theo role)
               │ có
               ▼
            Sự kiện này của bạn? ──không──► 404 Not Found (phân quyền theo dữ liệu — chống IDOR)
```

- **401 vs 403**: 401 = "chưa biết bạn là ai" (thiếu / sai token); 403 = "biết bạn là ai nhưng không cho".
- **Role không đủ**: là ban tổ chức chỉ cho biết bạn *được tạo sự kiện*, chưa nói sự kiện **này** của ai. Kiểm chủ sở hữu ở service (`GetOwnedAsync`).
- **404 thay vì 403** cho sự kiện của người khác: không lộ "Id này có tồn tại" (như US-07).

→ bước 4, 6

### N. Policy và requirement tự viết

Policy `organizer` = `RequireAuthenticatedUser` + `OrganizerRequirement`. `OrganizerRequirementHandler` tra DB: có `sub` trong `organizers` → `context.Succeed(...)`. Không cần `Fail()`: requirement không được Succeed là không đạt. Handler đăng ký **Scoped** vì dùng `IOrganizerDirectory` (DbContext).

### O. Đọc và ghi tách đường

| | Ghi (command) | Đọc (query) |
|---|---|---|
| Lớp | `OrganizerEventService` → `IEventRepository` → entity `Event` | `IEventQueries` → `EventQueries` |
| Cách | Nạp entity (kèm hạng vé), gọi method có quy tắc, `SaveChanges` | `AsNoTracking` + `Select` thẳng ra DTO |
| Vì sao | Cần quy tắc nghiệp vụ, theo dõi thay đổi | Chỉ hiển thị: SQL lấy đúng cột, không tốn theo dõi |

Đây là CQRS ở mức nhẹ nhất — chưa cần MediatR hay database riêng cho đọc.

→ bước 5

---

## 3. Thực hành (→ README mục 3.B)

**Đã tạo sẵn:**
- **Identity** (repo khác, chưa commit): `appsettings.Development.json` thêm API scope `tickethub.api` (resource `tickethub-api`), client `tickethub-postman` (public, đăng nhập người dùng qua Postman) và `tickethub-tests` (confidential, `client_credentials`); secret của `tickethub-tests` trong user-secrets của Identity.
- **TicketHub**: entity `Organizer` + migration `AddOrganizers`; `Event.UpdateDetails`; Application (`IEventRepository`, `IEventsUnitOfWork`, `IEventQueries`, `IOrganizerDirectory`, `OrganizerEventService`, DTO); Infrastructure (repository, query, đăng ký DI); Api (`Endpoints/EventsEndpoints.cs`, `Endpoints/DevEndpoints.cs`, `Errors/DomainExceptionHandler.cs`, `Auth/*`); `scripts/get-test-token.ps1`; `TicketHub.Api.http`.
- `TODO (bước N)` ở 4 chỗ: `AuthExtensions` (bước 3), `OrganizerRequirementHandler` (bước 4), `EventQueries.GetPublishedAsync` (bước 5), `OrganizerEventService.GetOwnedAsync` (bước 6).

**Bước 1 — chạy Identity local** (terminal riêng, để chạy suốt buổi):

```
cd D:\MyData\MyProjects\Identity
dotnet run --project src/Identity.Server --launch-profile https
```

Mở `https://localhost:7026/.well-known/openid-configuration` → thấy `issuer`, `jwks_uri`.

**Bước 2 — lấy token và soi.** Ở `D:\MyData\MyProjects\TicketHub`:

```
.\scripts\get-test-token.ps1
```

Dán token vào [jwt.io](https://jwt.io) (token dev, không sao) → xem `iss`, `aud`, `scope`, `sub`, `exp`. Có `role` hay `email` không?

**Bước 3 — cấu hình JwtBearer (mục L, tự viết).** `Auth/AuthExtensions.cs`. Trước khi viết: chạy API, gửi request "Có token nhưng chưa là ban tổ chức" trong `.http` → quan sát (câu đoán 1).

**Bước 4 — handler ban tổ chức (mục N, tự viết).** `Auth/OrganizerRequirementHandler.cs`. Rồi trong `.http`: gọi `/api/organizer/events` (403) → `POST /api/dev/organizers/me` → gọi lại (200).

**Bước 5 — danh sách sự kiện (US-06, mục O, tự viết).** `EventQueries.GetPublishedAsync`. Thử: tạo sự kiện → thêm hạng vé → mở bán → `GET /api/events`; thử `pageSize=1000`, `page=0`.

**Bước 6 — IDOR (mục M).** Thêm một sự kiện của "người khác" thẳng vào database:

```
docker exec tickethub-db psql -U postgres -d tickethub -c "insert into events.events(id,title,venue,starts_at,status,organizer_id,created_at) values ('11111111-2222-3333-4444-555555555555','Của người khác','HCM','2027-02-01T00:00:00Z','Draft','someone-else',now())"
```

Gửi `PUT /api/organizer/events/11111111-2222-3333-4444-555555555555` bằng token của bạn → quan sát, rồi **sửa** `GetOwnedAsync` (tự viết) và gửi lại.

**Bước 7 (tùy chọn) — đăng nhập bằng tài khoản thật qua Postman.** Authorization → OAuth 2.0 → Grant type *Authorization Code (With PKCE)*, Auth URL `https://localhost:7026/connect/authorize`, Token URL `https://localhost:7026/connect/token`, Client ID `tickethub-postman`, Scope `openid profile email tickethub.api`, bật *Authorize using browser* (callback `https://oauth.pstmn.io/v1/callback`). Token này có `sub` là Guid người dùng.

**Đoán trước khi chạy:**
1. Bước 3 chưa làm (JwtBearer không có `Authority`, `Audience`): gửi token hợp lệ → status code? lỗi gì?
2. Bước 2: token có claim `role` / `email` không?
3. Quên `MapInboundClaims = false`: `http.User.FindFirst("sub")` trả gì?
4. Bước 4: token hợp lệ, chưa có trong `organizers` → 401 hay 403? Sau `dev/organizers/me`?
5. Bước 6 trước khi sửa: `PUT` sự kiện của người khác → ? Sau khi sửa → ?
6. Thêm hạng vé vào sự kiện **đã lưu** khi `TicketType.Id` là Guid sinh trong code mà cấu hình **không** có `ValueGeneratedNever()` → ?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. **401**, header `WWW-Authenticate: Bearer error="invalid_token", error_description="The issuer 'https://localhost:7026/' is invalid"` — JwtBearer không biết issuer / khóa nào là hợp lệ.
2. **Không**: `iss`, `exp`, `iat`, `aud = tickethub-api`, `scope = tickethub.api`, `jti`, `sub = tickethub-tests`, `name`, `client_id`… — không `role`, không `email` (mục K).
3. `null` — handler mặc định đổi `sub` thành `http://schemas.xmlsoap.org/ws/2005/05/identity/claims/nameidentifier`; `GetSub()` ném `InvalidOperationException` → 500.
4. **403** (đã xác thực, chưa đủ quyền); sau khi tự đăng ký → **200**, `[]`. Chỉ đổi dữ liệu trong DB, không cần token mới.
5. Trước khi sửa: **204** — sửa được sự kiện của người khác (IDOR). Sau khi sửa: **404**.
6. **409** từ `DomainExceptionHandler`: `DbUpdateConcurrencyException: The database operation was expected to affect 1 row(s), but actually affected 0 row(s)` — EF coi khóa Guid là "database sinh", thấy entity con mới đã có khóa → tưởng đã tồn tại → `UPDATE` thay vì `INSERT`. Gặp thật khi soạn bài; đã sửa bằng `ValueGeneratedNever()` cho mọi khóa Guid sinh trong code (bẫy 4.M).

</details>

---

## 4. Bẫy thường gặp (→ README mục 4.K–P)

### K. Tin role / email trong token mà không đọc tài liệu IdP

- **Vấn đề**: thiết kế #45 giả định token có `role`, `email` → viết code đọc claim không tồn tại, mọi người đều 403.
- **Best Practice**: đọc tài liệu tích hợp của IdP, soi token thật trên jwt.io trước khi thiết kế phân quyền.

### L. Quên `Audience`

- **Vấn đề**: không kiểm `aud` → token Identity cấp cho API khác (cùng issuer) cũng gọi được TicketHub.
- **Best Practice**: `Audience` = resource riêng của API + policy kiểm scope.

### M. Khóa Guid sinh trong code thiếu `ValueGeneratedNever()`

- **Vấn đề**: câu đoán 6 — lỗi chỉ lộ khi thêm entity con vào entity đã lưu (tạo mới cả cụm thì không sao), báo lỗi concurrency gây hiểu nhầm.
- **Best Practice**: khóa sinh trong code (`Guid.CreateVersion7()`) → `ValueGeneratedNever()`.

### N. Chỉ kiểm role, quên kiểm chủ sở hữu

- **Vấn đề**: bước 6 — có role là sửa được mọi bản ghi (IDOR, OWASP API #1 "Broken Object Level Authorization").
- **Best Practice**: mọi thao tác trên bản ghi cụ thể kiểm cả quyền theo dữ liệu; trả 404.

### O. Trả 500 cho lỗi nghiệp vụ

- **Vấn đề**: `DomainException` không được bắt → 500, client không biết sai gì.
- **Best Practice**: `IExceptionHandler` đổi `DomainException` → 400, `DbUpdateConcurrencyException` → 409, dạng ProblemDetails (RFC 9457).

### P. Kẹp `page` / `pageSize` xong lại dùng giá trị thô

- **Vấn đề**: gặp khi làm bước 5 — tính `page = Math.Max(...)`, `pageSize = Math.Clamp(...)` nhưng `Skip/Take` vẫn dùng `query.Page` / `query.PageSize` → `pageSize=1000` lấy 1000 dòng, `page=0` → `OFFSET` âm → Postgres lỗi → 500; response ghi `pageSize: 50` mà trả 1000 dòng. Thêm: `OrderBy` chỉ theo `StartsAt` → hai sự kiện cùng giờ có thứ tự tùy ý, các trang có thể trùng / sót dòng.
- **Best Practice**: dùng biến đã kẹp ở mọi chỗ; thứ tự lọc → sắp xếp → phân trang → `Select` DTO; `ORDER BY` kết thúc bằng một cột duy nhất (`ThenBy(Id)`).

---

## 5. Câu hỏi tự kiểm tra (→ README mục 5, câu 7–9)

**Câu hỏi 7: JwtBearer kiểm một access token như thế nào? Có gọi về Identity mỗi request không? `Authority`, `Audience` để làm gì?**

- **Trả lời**: Không chỉ decode (base64 ai cũng đọc được) mà kiểm 4 thứ: **chữ ký** (bằng public key của Identity), `iss`, `aud`, `exp`. Không gọi Identity mỗi request: lần đầu tải `{Authority}/.well-known/openid-configuration` + bộ khóa (JWKS) rồi cache, sau đó kiểm cục bộ — nhanh, nhưng token đã cấp không thu hồi được tới khi hết hạn (nên sống ngắn). `Authority` = **ai phát hành** token (địa chỉ Identity: tìm khóa + so `iss`). `Audience` = token **cấp cho ai dùng** (API nhận token), không phải người gọi (người gọi là `sub` / `client_id`) — không kiểm thì token cấp cho API khác cùng issuer cũng dùng được. Ví von vé máy bay: `iss` hãng phát hành, `aud` chuyến bay, `sub` hành khách, chữ ký là con dấu chống giả.

**Câu hỏi 8: 401, 403, 404 trong TicketHub khác nhau thế nào? Vì sao sửa sự kiện của người khác trả 404 chứ không phải 403?**

- **Trả lời**: **401** — không biết bạn là ai (thiếu token, sai chữ ký, hết hạn). **403** — biết bạn là ai nhưng không đủ quyền (thiếu scope `tickethub.api`, chưa có trong `organizers`). **404** — không tìm thấy. Sự kiện của người khác trả 404 để **không lộ sự tồn tại**: 403 ngầm nói "id này có thật", kẻ tấn công dò id hàng loạt (enumeration) sẽ biết sự kiện nháp của người khác. Vì vậy `GetOwnedAsync` gộp "không tồn tại" và "không phải của bạn" vào **cùng một nhánh** `return null` (GitHub cũng trả 404 cho repo private của người khác).

**Câu hỏi 9: Vì sao role "ban tổ chức" lưu trong database của TicketHub thay vì trong token?**

- **Trả lời**: (1) Role là của từng app — Identity chỉ xác thực "bạn là ai"; nhét role mọi app vào Identity thì Identity bị gắn chặt vào từng app. (2) Cấp / gỡ quyền **có hiệu lực ngay**; role trong token thì gỡ quyền xong người đó vẫn dùng được tới khi token hết hạn. Cái giá: mỗi request một truy vấn DB → giảm bằng cache (buổi Redis), nhớ xóa cache khi đổi quyền.
