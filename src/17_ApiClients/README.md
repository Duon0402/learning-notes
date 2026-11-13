# Mục 17: API Clients — REST best practice, pagination, OpenAPI, HttpClientFactory và resilience

> Roadmap: [roadmap.sh/aspnet-core](https://roadmap.sh/aspnet-core) → API Clients and Communication (REST, GraphQL, gRPC) · Kế hoạch TECH: buổi #38–41
>
> Phiên bản: .NET 10; buổi 38: `Asp.Versioning.Http` 10.2.3 (project [RestLab/](RestLab/), cổng **5117**); buổi 39: PostgreSQL (database nháp `lab39`, [lab39/setup.sql](lab39/setup.sql)); buổi 40: `Microsoft.AspNetCore.OpenApi` 10.0.14, `Swashbuckle.AspNetCore.SwaggerUI` 10.3.1; buổi 41: `Microsoft.Extensions.Http.Resilience` 10.11.0 (Polly v8), cổng thanh toán giả [FakeGateway/](FakeGateway/) (cổng **5118**).
>
> Idempotency, lọc / sắp xếp / phân trang, tài liệu OpenAPI và gọi cổng thanh toán có resilience làm **trên repo [TicketHub](https://github.com/Duon0402/TicketHub)**.
>
> Tra nhanh: [CHEATSHEET.md](CHEATSHEET.md)

---

## 1. Mục tiêu bài học (Why & What)

- **Vấn đề giải quyết**:
  - *(Buổi 38)* Thiết kế URL / method / status code theo đúng ngữ nghĩa HTTP — client đoán được API hành xử thế nào mà không cần đọc code.
  - *(Buổi 38)* Biết **khi nào** cần version API, các cách đánh version và đánh đổi; dùng `Asp.Versioning`.
  - *(Buổi 38)* Hiểu **idempotency**: method nào an toàn khi gửi lại, vì sao `POST` thì không, và làm `Idempotency-Key` đúng (gửi lại y hệt, phát hiện body khác, request song song).
  - *(Buổi 38)* Có **checklist một REST API tốt** dùng khi review / thiết kế / phỏng vấn.
  - *(Buổi 39)* Thiết kế query string cho danh sách: phân trang, lọc, sắp xếp — an toàn với input của client.
  - *(Buổi 39)* Hiểu hai kiểu phân trang **offset** và **keyset (cursor)**: chi phí, trôi trang, khi nào dùng cái nào.
  - *(Buổi 39)* Sắp xếp **ổn định** (cột phụ duy nhất) và chỉ cho sắp xếp theo whitelist.
  - *(Buổi 39)* Biết cái giá của `COUNT(*)`, của filter với cache, và index cho danh sách.
  - *(Buổi 40)* Phân biệt **OpenAPI** (bản mô tả API, file JSON) và **Swagger UI / Scalar** (giao diện đọc bản mô tả đó).
  - *(Buổi 40)* Dùng bộ sinh OpenAPI có sẵn của .NET 10: `AddOpenApi`, `MapOpenApi`, transformer.
  - *(Buổi 40)* Mô tả endpoint đầy đủ: tên, tóm tắt, mô tả, mọi status code có thể trả, request / response có ví dụ.
  - *(Buổi 40)* Khai báo xác thực JWT trong tài liệu để thử API ngay trên Swagger UI.
  - *(Buổi 41)* Dùng `HttpClient` đúng cách qua **IHttpClientFactory**: named / typed client, vì sao không `new HttpClient()` mỗi lần.
  - *(Buổi 41)* Hiểu **lỗi tạm thời** (transient fault) và các chiến lược resilience: retry + backoff + jitter, timeout, circuit breaker.
  - *(Buổi 41)* Dùng `AddStandardResilienceHandler` / `AddResilienceHandler`: mặc định là gì, thứ tự chiến lược quyết định gì.
  - *(Buổi 41)* Biết khi nào **retry là nguy hiểm** (POST trừ tiền) và cách làm an toàn (Idempotency-Key — nối #38).
  - *(Buổi 41)* So sánh REST, GraphQL, gRPC để chọn đúng kiểu giao tiếp.

- **Vị trí trong lộ trình**:
  - Dựa trên mục 14 (TicketHub, Minimal API), mục 15 (PostgreSQL, index), mục 16 (logging — log của Polly, `IExceptionHandler`), mục 12 (cache — `IDistributedCache` cho Idempotency-Key).
  - Sau mục này: tách microservice (gRPC / message broker giữa service), Outbox (#68), API Gateway, OpenTelemetry.

---

## 2. Bản chất kỹ thuật & Cơ chế bên dưới (Under the Hood)

### A. REST cốt lõi: resource, URL, method (buổi 38)

- **Resource** là danh từ, số nhiều: `/api/events`, `/api/events/{id}`, `/api/events/{id}/ticket-types`. Hành động nằm ở **method**, không ở URL (`POST /api/events`, không `POST /api/createEvent`).
- Hành động không phải CRUD → sub-resource dạng động từ được chấp nhận khi không có cách tự nhiên hơn: `POST /api/organizer/events/{id}/publish` (TicketHub).
- Lồng tối đa 1–2 cấp; chữ thường, gạch nối (`ticket-types`); lọc / sắp xếp / phân trang bằng query string (#39).

| Method | Dùng cho | Safe (không đổi dữ liệu) | Idempotent (gọi N lần = gọi 1 lần) |
|---|---|---|---|
| `GET` | Đọc | ✅ | ✅ |
| `HEAD` / `OPTIONS` | Metadata / CORS preflight | ✅ | ✅ |
| `PUT` | Thay **toàn bộ** resource (biết id) | ❌ | ✅ |
| `DELETE` | Xóa | ❌ | ✅ (lần 2 trả 404 nhưng trạng thái server như nhau) |
| `PATCH` | Sửa **một phần** | ❌ | ❌ theo chuẩn (vd. "cộng thêm 1") — thường thiết kế cho idempotent |
| `POST` | Tạo mới / hành động | ❌ | ❌ — gửi 2 lần tạo 2 bản ghi |

Idempotent nói về **trạng thái server**, không phải response giống nhau.

### B. Status code chuẩn (buổi 38)

| Tình huống | Code | Ghi chú |
|---|---|---|
| Đọc thành công | **200** | Body là dữ liệu |
| Tạo thành công | **201** + header `Location` | Body thường là resource / id mới (TicketHub: `Created("/api/events/{id}", new { id })`) |
| Đã nhận, xử lý sau (hàng đợi) | **202** | Trả link để hỏi trạng thái |
| Thành công, không có gì trả | **204** | `PUT` / `DELETE` / publish (TicketHub) |
| Request sai cú pháp / không qua validation | **400** | ProblemDetails + `errors` |
| Chưa xác thực | **401** | Thiếu / sai / hết hạn token |
| Đã xác thực, không đủ quyền | **403** | Thiếu scope / role |
| Không có — hoặc không phải của bạn | **404** | Chống IDOR (#49) |
| Xung đột trạng thái | **409** | Concurrency (`xmin`), trùng, request cùng `Idempotency-Key` đang chạy |
| Điều kiện `If-Match` sai | **412** | Optimistic concurrency qua ETag |
| Sai `Content-Type` | **415** | Gửi XML cho API nhận JSON |
| Đúng cú pháp nhưng sai ngữ nghĩa | **422** | Vd. cùng `Idempotency-Key` mà body khác |
| Quá nhiều request | **429** + `Retry-After` | Rate limiting |
| Lỗi server | **500** | Không lộ stack trace; có `traceId` |
| Server phía sau lỗi / quá tải | **502 / 503 / 504** | Gateway, bảo trì, timeout |

Lỗi luôn trả **ProblemDetails** (RFC 9457: `type`, `title`, `status`, `detail`, `traceId`). Vi phạm quy tắc nghiệp vụ: TicketHub đang dùng **400**; nhiều API dùng **409** (xung đột trạng thái) hoặc **422** — chọn một quy ước rồi giữ thống nhất.

### C. Versioning (buổi 38)

Cần version khi có **breaking change**: đổi tên / xóa field, đổi kiểu, đổi hình dạng response, đổi ngữ nghĩa. Thêm field mới, thêm endpoint mới **không** cần version mới (client phải bỏ qua field lạ).

| Cách | Ví dụ | Ưu | Nhược |
|---|---|---|---|
| URL segment | `/api/v2/events/7` | Rõ ràng, dễ test, cache / log theo URL | URL "đổi" giữa các version |
| Query string | `/api/events/7?api-version=2.0` | URL resource giữ nguyên | Dễ quên, lẫn với filter |
| Header | `X-Api-Version: 2.0` | URL sạch | Khó thử bằng trình duyệt, cache phải `Vary` theo header |
| Media type | `Accept: application/vnd.tickethub.v2+json` | Đúng "lý thuyết REST" | Phức tạp nhất |

Thực tế phổ biến nhất: **URL segment**. `Asp.Versioning.Http`:
- `AddApiVersioning(...)` — version mặc định, đọc từ đâu (`ApiVersionReader.Combine`), `ReportApiVersions` (header `api-supported-versions`, `api-deprecated-versions`).
- `app.NewVersionedApi()` → `MapGroup(...).HasApiVersion(2.0)` / `.HasDeprecatedApiVersion(1.0)`.
- Gửi version không tồn tại qua URL → **404**; gửi hai version mâu thuẫn (query 1.0 + header 2.0) → **400 `AmbiguousApiVersion`** (đã thử).
- `AssumeDefaultVersionWhenUnspecified = true`: không gửi version → coi là mặc định. Analyzer **AV0016** cảnh báo: chỉ nên bật cho API **cũ** chưa từng có version — API mới thì bắt client nói rõ version.

Bỏ version cũ: đánh dấu deprecated (header báo client), thông báo thời hạn, theo dõi còn ai gọi (log), rồi mới tắt.

TicketHub hiện **chưa** version: chưa có client ngoài, chưa có breaking change → YAGNI; thêm `v1` khi có client đầu tiên.

### D. Idempotency và `Idempotency-Key` (buổi 38)

Vấn đề: client gửi `POST` → mạng chập chờn, không nhận được response → **không biết** server đã tạo chưa → gửi lại → 2 bản ghi (2 sự kiện, 2 đơn hàng, trừ tiền 2 lần). Người dùng bấm nút 2 lần cũng vậy.

```mermaid
sequenceDiagram
    participant C as Client
    participant A as API
    participant S as Kho key
    C->>A: POST /events + Idempotency-Key k1
    A->>S: k1 chưa có, ghi processing
    A->>A: tạo sự kiện
    A->>S: lưu response 201 + Location + body
    A-->>C: response bị mất trên đường
    Note over A,C: client không nhận được, gửi lại
    C->>A: POST /events + Idempotency-Key k1
    A->>S: k1 đã có response
    A-->>C: 201 y hệt lần đầu + Idempotent-Replayed true
```

Thiết kế (theo bản nháp chuẩn IETF và cách Stripe làm):

| Quyết định | Làm thế nào |
|---|---|
| Key do ai sinh | **Client** (thường là UUID), gửi lại **cùng key** khi retry |
| Phạm vi key | Theo **người gọi** (+ endpoint): `idempotency:{sub}:{key}` — hai người dùng cùng key không đụng nhau |
| Lần đầu | Ghi trạng thái **processing**, chạy thật, lưu **status + Location + body** |
| Gửi lại khi đã xong | Trả **y hệt** lần đầu (kể cả casing JSON), thêm header `Idempotent-Replayed: true` |
| Gửi lại khi lần đầu **đang chạy** | **409** — client đợi rồi thử lại |
| Cùng key, **body khác** | **422** — so **dấu vân tay** (hash) của request; không có thì client nhận nhầm response của request khác (đã thử) |
| Lần đầu lỗi | Xóa key → client gửi lại được |
| Hết hạn | TTL (vd. 24 giờ) |

Lưu ở đâu:
- **Redis / `IDistributedCache`**: nhanh, tự hết hạn. `IDistributedCache` không có "ghi nếu chưa có" → hai request **đúng cùng lúc** vẫn có khe hở rất hẹp; Redis `SET key value NX` (StackExchange.Redis `When.NotExists`) đóng khe này.
- **Database, cùng transaction với nghiệp vụ** (bảng `idempotency_keys` có `UNIQUE (sub, key)`): chắc chắn nhất — tạo đơn và ghi key cùng thành công hoặc cùng thất bại. Dùng cho đặt vé / thanh toán.

### E. Checklist một REST API tốt — note kết quả của buổi (buổi 38)

**URL và method**
- [ ] Resource là danh từ số nhiều, chữ thường, gạch nối; hành động nằm ở method
- [ ] `GET` không đổi dữ liệu; `PUT` / `DELETE` idempotent; `POST` tạo mới có `Idempotency-Key` khi tạo thứ quan trọng (đơn, thanh toán)
- [ ] Lọc / sắp xếp / phân trang bằng query string, có giới hạn `pageSize`

**Response**
- [ ] Status code đúng ngữ nghĩa: 201 + `Location`, 204, 400 / 401 / 403 / 404 / 409 / 422 / 429
- [ ] Lỗi luôn là ProblemDetails, không lộ stack trace, có `traceId`
- [ ] Tên field nhất quán (camelCase), thời gian ISO 8601 UTC, id không đoán được (Guid)
- [ ] Không trả entity thẳng ra ngoài — dùng DTO

**Tiến hóa**
- [ ] Có chiến lược version trước khi có client ngoài; breaking change → version mới
- [ ] Thêm field không phá client; deprecate có thông báo và thời hạn

**An toàn và vận hành**
- [ ] HTTPS; xác thực (JWT) + phân quyền theo dữ liệu (chống IDOR)
- [ ] Validate input; giới hạn kích thước request; rate limiting (429)
- [ ] Concurrency: optimistic (`xmin` / ETag + `If-Match`) cho chỗ sửa đồng thời
- [ ] Log có cấu trúc, correlation id / TraceId (mục 16)
- [ ] Tài liệu OpenAPI đầy đủ, có ví dụ (#40)

### F. Hình dạng request và response (buổi 39)

```
GET /api/events?page=2&pageSize=20&q=concert&maxPrice=300000&from=2027-01-01&sort=-startsAt
```

| Phần | Quy ước |
|---|---|
| Phân trang | `page` (từ 1) + `pageSize` (mặc định 20, **kẹp** tối đa 50 — không tin client) |
| Lọc | Mỗi điều kiện một tham số rõ nghĩa: `q`, `maxPrice`, `from`, `to`; nhiều tham số = **AND** |
| Sắp xếp | `sort=startsAt` tăng dần, `sort=-startsAt` giảm dần; chỉ field trong **whitelist** |

```json
{
  "items": [ ... ],
  "page": 2, "pageSize": 20,
  "totalCount": 137, "totalPages": 7, "hasNextPage": true
}
```

Metadata trang (`totalPages`, `hasNextPage`) giúp client vẽ nút phân trang mà không tự tính. Một số API đặt link trang trong header `Link: <...?page=3>; rel="next"` — TicketHub dùng body cho đơn giản.

### G. Offset và keyset pagination (buổi 39)

| | Offset (`OFFSET n LIMIT k`) | Keyset / cursor (`WHERE (starts_at, id) > (...) LIMIT k`) |
|---|---|---|
| Client gửi | Số trang | "Con trỏ" = giá trị sắp xếp của dòng cuối trang trước |
| Nhảy tới trang bất kỳ | ✅ | ❌ chỉ tới trang kế / trước |
| Chi phí trang sâu | **Tăng theo n** — DB đọc rồi bỏ n dòng | **Không đổi** — nhảy thẳng vào index |
| Dữ liệu thêm / xóa giữa hai lần đọc | Trôi trang: dòng **lặp** hoặc **bị bỏ sót** | Không trôi |
| Hợp với | Danh sách có số trang, dữ liệu vừa phải (TicketHub) | Feed vô hạn, cuộn mãi, bảng rất lớn, đồng bộ dữ liệu |

Đo trên 200.000 dòng, index `(starts_at, id)`:

| Truy vấn | Thời gian |
|---|---|
| `ORDER BY starts_at, id LIMIT 20 OFFSET 0` | 0,19 ms |
| `... OFFSET 190000` | **37 ms** — `Index Scan ... rows=190020`, đọc rồi bỏ 190.000 dòng |
| `WHERE (starts_at, id) > ('2028-01-31 20:00+00', '01a1...') ... LIMIT 20` | **0,23 ms** — `Index Cond: ROW(starts_at, id) > ROW(...)` |
| `SELECT count(*)` toàn bảng | 17,7 ms — `Seq Scan`, mỗi request trả `totalCount` đều trả giá này |

Trôi trang (đã thử): đọc trang 1 (#1, #2, #3) → có người chèn một sự kiện mới vào đầu → đọc trang 2 bằng `OFFSET 3` được #3, #4, #5 — **#3 lặp lại**. Xóa thì ngược lại: một dòng bị bỏ sót.

Keyset trong EF Core:

```csharp
var page = await db.Events
    .Where(e => e.StartsAt > lastStartsAt || (e.StartsAt == lastStartsAt && e.Id.CompareTo(lastId) > 0))
    .OrderBy(e => e.StartsAt).ThenBy(e => e.Id)
    .Take(pageSize)
    .ToListAsync(ct);
// cursor trả cho client: Base64 của (StartsAt, Id) dòng cuối — client không cần hiểu nội dung
```

### H. Sắp xếp ổn định và whitelist (buổi 39)

- **Ổn định**: nhiều sự kiện trùng `StartsAt` (lab: mỗi giờ 20 sự kiện) → `ORDER BY starts_at` không quy định thứ tự giữa chúng → DB có thể trả khác nhau giữa hai lần gọi → dòng nhảy trang. Luôn thêm **cột phụ duy nhất** (`ThenBy(e => e.Id)`).
- **Whitelist**: không ghép thẳng `sort` của client vào truy vấn (dynamic LINQ / SQL theo tên cột) — client có thể sắp theo cột không có index (chậm), cột nhạy cảm, hoặc gây lỗi. Map từng giá trị cho phép sang biểu thức cố định; giá trị lạ → **400**, không âm thầm dùng mặc định (client tưởng đã sắp theo ý mình).
- Mỗi kiểu sắp xếp hay dùng nên có **index khớp thứ tự** (`(starts_at, id)`); sắp theo giá tính từ bảng con (`MIN(price)`) thì DB phải tính cho mọi dòng rồi mới sắp — chấp nhận được với dữ liệu nhỏ.

### I. Lọc an toàn (buổi 39)

- Giá trị lọc đi qua **tham số** (EF tự tham số hóa) → không SQL injection.
- Nhưng `LIKE` / `ILIKE` có ký tự đặc biệt riêng: `%` (mọi chuỗi), `_` (một ký tự). Client gửi `q=%` → `ILIKE '%%%'` khớp **tất cả**; `q=a_c` khớp cả "abc". Cần **escape** (`\%`, `\_`, `\\`) nếu muốn tìm đúng ký tự đó — gọi là wildcard injection.
- `ILIKE '%từ%'` không dùng B-tree (mục 15) → bảng lớn dùng full-text search / `pg_trgm`.
- Kẹp mọi giới hạn: `pageSize ≤ 50`, độ dài `q`, khoảng ngày hợp lý.

### J. `COUNT` và cache (buổi 39)

- `totalCount` = một câu `COUNT(*)` riêng với cùng điều kiện lọc — bảng lớn tốn kém. Lựa chọn: bỏ `totalCount` (chỉ trả `hasNextPage` bằng cách lấy `pageSize + 1` dòng), đếm ước lượng, hoặc cache số đếm.
- Cache danh sách (#33) chỉ hợp với tổ hợp tham số **ít và hay gặp**. Mỗi `q` / `maxPrice` / `sort` khác nhau là một key → tỉ lệ trúng thấp, Redis đầy key rác → **không cache** các truy vấn có lọc / sắp xếp riêng (TicketHub đã làm vậy với `From` / `To`).

### K. OpenAPI, Swagger, Swashbuckle — tên nào là gì (buổi 40)

| Tên | Là gì |
|---|---|
| **OpenAPI** | Chuẩn mô tả REST API bằng JSON / YAML (đường dẫn, method, tham số, schema, status code, bảo mật). Phiên bản 3.0, 3.1 |
| **Swagger** | Tên cũ của chuẩn (tới 2.0) + bộ công cụ: **Swagger UI** (giao diện thử API), Swagger Editor, Codegen |
| **Swashbuckle** | Thư viện .NET sinh tài liệu + gói Swagger UI. Từ .NET 9 **không còn** trong template |
| **`Microsoft.AspNetCore.OpenApi`** | Bộ sinh tài liệu **có sẵn của Microsoft** từ .NET 9; .NET 10 sinh **OpenAPI 3.1** |
| **Scalar**, Redoc | Giao diện khác đọc cùng file OpenAPI |

```mermaid
flowchart LR
    E["Endpoint + metadata + comment XML"] --> G["AddOpenApi sinh tài liệu"]
    G --> T["Transformer sửa tài liệu"]
    T --> J["/openapi/v1.json"]
    J --> U["Swagger UI / Scalar"]
    J --> C["Sinh client: NSwag, Kiota, openapi-generator"]
```

Một file mô tả dùng cho nhiều việc: giao diện thử API, sinh code client (TypeScript, C#), kiểm thử hợp đồng (contract test), API gateway.

### L. Bộ sinh OpenAPI của .NET 10 (buổi 40)

```csharp
builder.Services.AddOpenApi();          // đăng ký bộ sinh
app.MapOpenApi();                       // GET /openapi/v1.json
app.UseSwaggerUI(o => o.SwaggerEndpoint("/openapi/v1.json", "TicketHub v1"));   // GET /swagger
```

Tài liệu được dựng từ:
- **Route + tham số** (`{id:guid}` → `format: uuid`), kiểu request body.
- **Kiểu trả về**: `TypedResults` / `Results<Ok<EventDto>, NotFound>` → tự có response 200 (kèm schema) và 404. `Results.Ok(...)` (kiểu `IResult` chung) → .NET **không biết** trả gì → phải khai báo bằng `.Produces<T>()`.
- **Metadata**: `.WithName("GetEvent")` (→ `operationId`, dùng khi sinh client), `.WithSummary`, `.WithDescription`, `.WithTags`, `.Produces<T>(201)`, `.ProducesProblem(409)`, `.ProducesValidationProblem()` (400 kèm `errors`).
- **Comment XML** (`/// <summary>`, `<param>`, `<example>`): bật `<GenerateDocumentationFile>true</GenerateDocumentationFile>` — áp dụng cả với DTO ở **project khác**, miễn project đó cũng bật (đã thử).

Chỉ bật ở **Development** (hoặc bảo vệ bằng xác thực): tài liệu công khai là bản đồ cho kẻ tấn công.

### M. Transformer — sửa tài liệu sau khi .NET dựng (buổi 40)

| Loại | Chạy trên | Dùng cho |
|---|---|---|
| `AddDocumentTransformer` | Cả tài liệu | `Info` (tên, mô tả, version), khai báo security scheme, server |
| `AddOperationTransformer` | Từng endpoint | Gắn yêu cầu token cho endpoint có `RequireAuthorization`, thêm response chung (401 / 403) |
| `AddSchemaTransformer` | Từng schema | Sửa schema của một kiểu (vd. ví dụ cho kiểu không sửa được) |

TicketHub: [OpenApiExtensions.cs](https://github.com/Duon0402/TicketHub) — document transformer khai báo scheme `Bearer`; operation transformer tìm `IAuthorizeData` trong metadata endpoint → thêm `security` + 401 / 403.

### N. Mô tả request / response có ví dụ (buổi 40)

```csharp
/// <summary>Dữ liệu tạo sự kiện nháp.</summary>
public record CreateEventRequest
{
    /// <summary>Tên sự kiện.</summary>
    /// <example>Đêm nhạc Trịnh Công Sơn</example>
    public required string Title { get; init; }
}
```

→ schema có `"description"` và `"examples": ["Đêm nhạc Trịnh Công Sơn"]` (OpenAPI 3.1 dùng mảng `examples`) — Swagger UI điền sẵn body mẫu.

- `<example>` gắn trên **property**. Record dạng `(string Title, ...)` chỉ mô tả được bằng `<param name="Title">` (đã thử: thành `description`), không gắn `<example>` được → đổi sang dạng property `{ get; init; }` khi cần ví dụ.
- `[Description("...")]` (`System.ComponentModel`) cũng thành `description`.
- `decimal` hiện thành `"type": ["number", "string"]` kèm `pattern` — vì cấu hình JSON web mặc định cho đọc số từ chuỗi; không phải lỗi.

### O. Tài liệu tốt cần gì (buổi 40)

- [ ] Mỗi endpoint: `summary` ngắn, `description` nói **quy tắc** (ai được gọi, khi nào 404 / 409)
- [ ] **Mọi** status code có thể trả, kể cả lỗi (400 ValidationProblem, 401, 403, 404, 409, 422)
- [ ] Schema request / response có mô tả field và ví dụ thực tế (không "string", "0")
- [ ] `operationId` ổn định (`WithName`) — client sinh tự động dựa vào nó
- [ ] Security scheme khai báo đúng, endpoint cần token được đánh dấu
- [ ] Tài liệu sinh từ code (không viết tay) → luôn khớp code; chỉ mở ở môi trường phù hợp

### P. `HttpClient` và `IHttpClientFactory` (buổi 41)

| Cách dùng | Vấn đề |
|---|---|
| `using var client = new HttpClient()` mỗi request | Mỗi lần mở kết nối TCP mới; socket đóng xong còn nằm ở trạng thái `TIME_WAIT` vài phút → tải cao **cạn socket** (socket exhaustion) |
| Một `static HttpClient` dùng mãi | Kết nối giữ lâu → **không thấy DNS đổi** (server chuyển IP, container scale) |
| **`IHttpClientFactory`** | Tái sử dụng `HttpMessageHandler` theo vòng đời (mặc định 2 phút) → vừa giữ kết nối vừa làm mới DNS; cấu hình tập trung; gắn được pipeline handler (log, resilience) |

```csharp
// Named client
services.AddHttpClient("gw", c => c.BaseAddress = new Uri("http://localhost:5118"));
var client = factory.CreateClient("gw");

// Typed client — HttpClient đã cấu hình được tiêm thẳng vào class
services.AddHttpClient<IPaymentGateway, HttpPaymentGateway>(c => c.BaseAddress = options.BaseUrl);
public class HttpPaymentGateway(HttpClient httpClient) : IPaymentGateway { ... }
```

Mỗi `HttpClient` từ factory đi qua một **chuỗi handler** (`DelegatingHandler`) trước khi ra mạng — resilience là một handler trong chuỗi đó:

```mermaid
flowchart LR
    A["HttpPaymentGateway"] --> B["Handler resilience: timeout, retry, circuit breaker"]
    B --> C["Handler log của HttpClient"]
    C --> D["SocketsHttpHandler: kết nối TCP"]
    D --> E["Cổng thanh toán"]
```

Typed client là **Transient** — đừng tiêm nó vào service Singleton (giữ `HttpClient` mãi, mất làm mới DNS — captive dependency, mục 10).

### Q. Lỗi tạm thời và các chiến lược resilience (buổi 41)

**Lỗi tạm thời**: mất mạng chốc lát, server đang deploy, quá tải — gọi lại sau một lúc có thể thành công. Mã thường gặp: **408, 429, 5xx**, `HttpRequestException`, timeout. **Không** retry 400 / 401 / 403 / 404 — gọi lại vẫn sai.

| Chiến lược | Làm gì | Tham số chính |
|---|---|---|
| **Retry** | Gọi lại khi lỗi tạm thời | Số lần, độ trễ, **exponential backoff** (500 ms → 1 s → 2 s), **jitter** (ngẫu nhiên hóa để hàng nghìn client không retry cùng lúc) |
| **Timeout** | Bỏ cuộc khi quá lâu | **Mỗi lần thử** (attempt) và **tổng** (cả các lần retry) |
| **Circuit breaker** | Lỗi nhiều → **ngắt mạch**, báo lỗi ngay không gọi nữa, cho bên kia hồi phục | Tỉ lệ lỗi, số request tối thiểu để tính, cửa sổ lấy mẫu, thời gian ngắt |
| Rate limiter | Giới hạn số request đồng thời gửi đi | Số permit |
| Hedging | Gửi thêm request song song nếu request đầu chậm | Độ trễ trước khi gửi bản thứ hai |
| Fallback | Lỗi thì trả giá trị thay thế (cache cũ, mặc định) | Hàm thay thế |

Circuit breaker có 3 trạng thái:

```mermaid
stateDiagram-v2
    [*] --> Closed
    Closed --> Open: tỉ lệ lỗi vượt ngưỡng
    Open --> HalfOpen: hết thời gian ngắt
    HalfOpen --> Closed: request thử thành công
    HalfOpen --> Open: request thử lỗi
```

- **Closed**: gọi bình thường, đếm lỗi.
- **Open**: ném `BrokenCircuitException` **ngay lập tức** (0 ms, không gọi mạng — đã thử) → không dồn thêm tải lên bên đang sập, client không phải chờ timeout.
- **Half-Open**: cho một request thử; ổn thì đóng lại.

### R. `Microsoft.Extensions.Http.Resilience` (Polly v8) (buổi 41)

**Pipeline chuẩn** — một dòng, đủ dùng cho đa số trường hợp:

```csharp
services.AddHttpClient<IPaymentGateway, HttpPaymentGateway>(...)
    .AddStandardResilienceHandler();
```

| Thứ tự (ngoài → trong) | Mặc định |
|---|---|
| 1. Rate limiter | 1.000 request đồng thời |
| 2. Timeout tổng | **30 giây** |
| 3. Retry | **3 lần**, exponential, trễ gốc 2 giây, có jitter; tôn trọng header `Retry-After` |
| 4. Circuit breaker | Tỉ lệ lỗi 10%, tối thiểu 100 request trong 30 giây, ngắt 5 giây |
| 5. Timeout mỗi lần thử | **10 giây** |

Đo trên project nháp với pipeline chuẩn:

| Cổng thanh toán | Kết quả |
|---|---|
| 2 lần đầu 503, lần 3 OK | **200** sau ~3 giây; cổng nhận **3** request |
| 429 + `Retry-After: 3` | **200** sau ~3,1 giây — chờ đúng 3 giây |
| Luôn 500 | **4** request (1 + 3 retry), trả **500** (response, không exception) sau ~8,6 giây |
| Chậm 15 giây | `TimeoutRejectedException` sau **30 giây** (3 lần × 10 giây chạm timeout tổng); cổng nhận 3 request |

**Pipeline tự cấu hình** — thứ tự `Add...` chính là thứ tự từ ngoài vào trong:

```csharp
.AddResilienceHandler("payment-gateway", pipeline =>
{
    pipeline.AddTimeout(TimeSpan.FromSeconds(20));                 // tổng — bao trùm mọi lần retry
    pipeline.AddRetry(new HttpRetryStrategyOptions { ... });
    pipeline.AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions { ... });
    pipeline.AddTimeout(TimeSpan.FromSeconds(3));                  // mỗi lần thử — nằm TRONG retry
});
```

```mermaid
flowchart LR
    T["Timeout tổng 20 giây"] --> R["Retry 3 lần"]
    R --> C["Circuit breaker"]
    C --> A["Timeout mỗi lần 3 giây"]
    A --> N["Gọi mạng"]
```

Đặt timeout mỗi lần **ngoài** retry thì nó bao cả các lần retry — ý nghĩa đổi hẳn. Circuit breaker nằm **trong** retry → mỗi lần thử đều được đếm; mạch mở thì retry nhận `BrokenCircuitException`.

### S. Retry an toàn (buổi 41)

- `AddStandardResilienceHandler` **retry cả `POST`** theo mặc định (đã thử: POST lỗi 503 được gửi lại). POST trừ tiền mà không có cơ chế chống trùng → **trừ tiền nhiều lần**.
- Hai lựa chọn:
  1. Chỉ retry method an toàn: `AddStandardResilienceHandler(o => o.Retry.DisableForUnsafeHttpMethods())` (đã thử: POST lỗi trả ngay, không retry).
  2. Giữ retry cho POST nhưng gửi **`Idempotency-Key`** (#38) — **cùng key cho mọi lần retry** → bên kia chỉ thực hiện một lần (đã thử: cổng nhận 3 request, trừ tiền 1 lần).
- **Client bỏ cuộc ≠ server dừng**: cổng chậm 15 giây, client timeout ở giây 10 — nhưng cổng **vẫn trừ tiền** (đã thử). Client không biết kết quả → phải gửi lại **cùng key** để lấy kết quả, hoặc tra cứu trạng thái sau (reconcile).
- Retry nhân tải: 1.000 client × 4 lần thử = 4.000 request dồn vào bên đang yếu → jitter + circuit breaker để không "đạp đổ" thêm.

### T. REST, GraphQL, gRPC — note kết quả của buổi (buổi 41)

| | **REST** | **GraphQL** | **gRPC** |
|---|---|---|---|
| Ý tưởng | Resource + HTTP method | Client gửi **truy vấn** chọn đúng field cần | Gọi **hàm** từ xa theo hợp đồng |
| Giao thức / định dạng | HTTP/1.1, 2 · JSON | Thường HTTP POST một endpoint `/graphql` · JSON | **HTTP/2** · **Protocol Buffers** (nhị phân) |
| Hợp đồng | OpenAPI (tùy chọn) | **Schema** bắt buộc, có kiểu | File **`.proto`** bắt buộc, sinh code client / server |
| Lấy dữ liệu | Có thể thừa (over-fetching) hoặc phải gọi nhiều lần (under-fetching) | Một request lấy đúng thứ cần, kể cả lồng nhau | Như hàm: đúng message đã định nghĩa |
| Streaming | Hạn chế (SSE, WebSocket riêng) | Subscription | **Có sẵn** 4 kiểu (unary, server / client / hai chiều streaming) |
| Cache HTTP | **Dễ** (GET + URL) | Khó (mọi thứ là POST) | Khó |
| Trình duyệt gọi trực tiếp | ✅ | ✅ | ❌ cần gRPC-Web / proxy |
| Hiệu năng | Tốt | Phụ thuộc truy vấn; nguy cơ truy vấn nặng, N+1 ở resolver | **Tốt nhất** — nhị phân nhỏ, HTTP/2 ghép kênh |
| Hợp với | API công khai, CRUD, đa số web / mobile | Frontend nhiều màn hình cần dữ liệu khác nhau, BFF | **Service ↔ service nội bộ**, độ trễ thấp, streaming |
| .NET | ASP.NET Core | Hot Chocolate | `Grpc.AspNetCore`, `Grpc.Net.Client` |

TicketHub: API cho trình duyệt / app → **REST**; nếu tách microservice và Booking cần gọi Payment đồng bộ, nhanh → có thể **gRPC** nội bộ; trang chủ cần ghép nhiều nguồn dữ liệu → cân nhắc GraphQL / BFF. Phần lớn giao tiếp giữa service nên là **message bất đồng bộ** (Outbox, #68) thay vì gọi đồng bộ.

---

## 3. Code & Kịch Bản Thực Hành (Code & Verify)

### A. Versioning — [RestLab/](RestLab/) (Claude viết sẵn) (buổi 38)

```
cd /d D:\MyData\MyProjects\learning-notes
dotnet run --project src/17_ApiClients/RestLab
```

Gửi lần lượt các request trong [RestLab.http](RestLab/RestLab.http) (cổng 5117), xem status, body và các header `api-supported-versions`, `api-deprecated-versions` (câu đoán 1–3).

### B. `Idempotency-Key` cho endpoint tạo sự kiện — TicketHub (buổi 38)

**Đã làm sẵn:** `src/TicketHub.Api/Idempotency/IdempotencyFilter.cs` — endpoint filter generic `IdempotencyFilter<TRequest>` với hằng số, `CacheKey`, `Fingerprint` (SHA-256 của request), `Store` (lưu status + `Location` + body camelCase), `Replay` (trả lại + `Idempotent-Replayed: true`), record `StoredResponse`. Build còn 2 cảnh báo "biến chưa dùng" — hết khi viết xong.

**Bạn viết:** phần thân `InvokeAsync` theo 6 `TODO (buổi #38)` (bảng mục 2.D), và gắn filter vào endpoint tạo sự kiện:

```csharp
organizer.MapPost("/", ...)
    .AddEndpointFilter<IdempotencyFilter<CreateEventRequest>>();
```

Gợi ý:
- `sub` của người gọi: `context.HttpContext.User.GetSub()` (có sẵn trong `TicketHub.Api.Auth`).
- ProblemDetails: `Results.Problem(statusCode: 409, title: "...")`.
- Đọc / ghi chuỗi: `cache.GetStringAsync`, `cache.SetStringAsync(key, value, options)`, `cache.RemoveAsync`; `JsonSerializer.Serialize` / `Deserialize<StoredResponse>`.

**Chạy thử** (thêm vào `TicketHub.Api.http`):
1. Tạo sự kiện **không** có header → 201 như cũ.
2. Tạo với `Idempotency-Key: thu-38` **hai lần** → lần 2 trả gì, có thêm sự kiện mới không (đếm bằng `GET /api/organizer/events`)?
3. Cùng `thu-38` nhưng đổi `title` → ?
4. Key dài hơn 64 ký tự → ?
5. Xem key trong Redis: `docker exec tickethub-redis redis-cli --scan --pattern "tickethub:idempotency:*"` → `HGETALL` một key.

**Đoán trước khi chạy:**
1. RestLab: gọi `/api/v3/events/7` (v3 không tồn tại) → 400 hay 404?
2. RestLab: gửi `?api-version=1.0` **và** header `X-Api-Version: 2.0` cùng lúc → server chọn cái nào?
3. RestLab: không gửi version nào tới `/api/events/7` → lỗi hay chạy? `version` trong body là gì?
4. TicketHub bước 2: lần gửi thứ hai trả status gì? Có tạo sự kiện thứ hai không? `id` trong body có giống lần đầu?
5. TicketHub bước 3: cùng key, đổi `title` → nếu **không** có fingerprint thì client nhận gì? Có fingerprint thì sao?
6. Hai request cùng key gửi **song song**, request thứ hai tới khi request đầu chưa xong → status gì?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. **404** — version trong URL là một phần của route; không có route `v3` thì không khớp endpoint nào.
2. **Không chọn** — **400** `AmbiguousApiVersion`: "At most, only a single API version may be specified".
3. **Chạy**, `version = "1.0"` — `AssumeDefaultVersionWhenUnspecified` + `DefaultApiVersion = 1.0`. Mọi response có `api-supported-versions: 1.0, 2.0` và `api-deprecated-versions: 1.0`.
4. **201**, cùng `Location`, cùng `id`, thêm `Idempotent-Replayed: true`; **không** tạo sự kiện thứ hai.
5. Không fingerprint: nhận **201 của request cũ** (id + title cũ) — client tưởng đã tạo sự kiện mới (đã thử trên project nháp). Có fingerprint: **422**.
6. **409** — key đang ở trạng thái `processing` (đã thử: request song song nhận 409, chỉ 1 bản ghi được tạo).

</details>

### C. Offset vs keyset — [lab39/setup.sql](lab39/setup.sql) (buổi 39)

```
cd /d D:\MyData\MyProjects\learning-notes
docker exec tickethub-db psql -U postgres -c "create database lab39"
docker cp src/17_ApiClients/lab39/setup.sql tickethub-db:/tmp/setup39.sql
docker exec tickethub-db psql -U postgres -d lab39 -f /tmp/setup39.sql
docker exec -it tickethub-db psql -U postgres -d lab39
```

Trong psql (`\timing on`):

```sql
explain analyze select id, title, starts_at from events order by starts_at, id limit 20 offset 0;
explain analyze select id, title, starts_at from events order by starts_at, id limit 20 offset 190000;

-- lấy dòng cuối "trang trước" để làm con trỏ
select starts_at, id from events order by starts_at, id limit 1 offset 189999;
-- dán giá trị vừa lấy vào đây
explain analyze select id, title, starts_at from events
where (starts_at, id) > ('<starts_at>', '<id>') order by starts_at, id limit 20;

-- trôi trang: chạy trong transaction để không làm bẩn dữ liệu
begin;
select title from events order by starts_at, id limit 3 offset 0;
insert into events (title, starts_at) values ('MỚI chen vào đầu', '2026-12-31 00:00+00');
select title from events order by starts_at, id limit 3 offset 3;
rollback;
```

Xong: `\q`, dọn `docker exec tickethub-db psql -U postgres -c "drop database lab39"`.

### D. Lọc, sắp xếp, metadata trang — TicketHub (buổi 39)

**Đã làm sẵn:**
- `EventListQuery` thêm `Q`, `MaxPrice`, `Sort`; lớp `EventListSort` với hằng số và `Allowed` (`Dtos.cs`).
- `TODO (buổi #39)` ở `Dtos.cs` (2 chỗ), `EventQueries.cs` (3 chỗ), `CachedEventQueries.cs`, `EventsEndpoints.cs`.

**Bạn viết:**
1. `EventListSort.IsValid(string? sort)`.
2. `PagedResult<T>`: `TotalPages` (làm tròn lên), `HasNextPage`.
3. `EventQueries.GetPublishedAsync`: lọc `Q` (tiêu đề **hoặc** địa điểm, `EF.Functions.ILike`), lọc `MaxPrice` (`TicketTypes.Any(...)`), `switch` theo `Sort` — luôn `ThenBy(e => e.Id)`.
4. `CachedEventQueries`: có `Q` / `MaxPrice` / `Sort` → gọi thẳng `inner`, không cache.
5. Endpoint: `Sort` không hợp lệ → `Results.ValidationProblem(new Dictionary<string, string[]> { ["sort"] = [...] })`.

**Chạy thử** (thêm vào `TicketHub.Api.http`): tạo vài sự kiện published có giá khác nhau rồi gọi `?q=...`, `?maxPrice=...`, `?sort=-price`, `?sort=abc`, `?q=%`, `?pageSize=1&page=2`.

**Đoán trước khi chạy:**
1. Lab: `OFFSET 190000` chậm hơn `OFFSET 0` cỡ bao nhiêu lần? Keyset ở cùng vị trí thì sao?
2. Lab trôi trang: chèn một sự kiện vào đầu giữa hai lần đọc → trang 2 có gì lạ?
3. Bỏ `ThenBy(e => e.Id)`, chỉ `OrderBy(StartsAt)` trong khi nhiều sự kiện trùng giờ → chuyện gì có thể xảy ra khi lật trang?
4. TicketHub `?sort=abc` → nếu chỉ dùng `switch` với nhánh `default` = theo ngày, client nhận gì? Có lỗi không? Vì sao bài chọn trả 400?
5. TicketHub `?q=%` → bao nhiêu sự kiện khớp?
6. `?pageSize=1000` → `pageSize` trong response là bao nhiêu?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. **~200 lần** (0,19 ms → 37 ms; `rows=190020` — đọc rồi bỏ). Keyset ở cùng vị trí **0,23 ms** — gần bằng trang đầu.
2. **#3 xuất hiện ở cả trang 1 và trang 2** — mọi dòng bị đẩy lùi một vị trí. Xóa thì có dòng bị bỏ sót.
3. Thứ tự giữa các sự kiện trùng giờ không được quy định → mỗi lần gọi DB có thể xếp khác → một sự kiện xuất hiện ở hai trang hoặc không trang nào.
4. Nhận danh sách sắp theo ngày, **200**, không lỗi — client tưởng đã sắp theo ý mình (lỗi âm thầm, khó phát hiện). 400 kèm danh sách giá trị hợp lệ → client sửa ngay.
5. **Tất cả** — `%` là ký tự đại diện của `ILIKE`; tham số hóa chặn SQL injection nhưng không chặn wildcard. Muốn tìm đúng ký tự `%` → escape.
6. **50** — `Normalize` kẹp `pageSize` (#49).

</details>

### E. Tài liệu OpenAPI + Swagger UI cho TicketHub (buổi 40)

**Đã làm sẵn:**
- Package `Microsoft.AspNetCore.OpenApi` 10.0.14, `Swashbuckle.AspNetCore.SwaggerUI` 10.3.1 trong `TicketHub.Api`.
- `<GenerateDocumentationFile>` (+ tắt cảnh báo thiếu comment 1591) trong `TicketHub.Api` và `TicketHub.Events.Application`.
- `src/TicketHub.Api/OpenApi/OpenApiExtensions.cs` — `AddTicketHubOpenApi()` với document transformer (Info + scheme Bearer) và operation transformer (security + 401 / 403 cho endpoint cần token).
- `TODO (buổi #40)` ở `Program.cs` (2 chỗ), `EventsEndpoints.cs`, `Dtos.cs`.

**Bạn viết:**
1. `Program.cs`: `builder.Services.AddTicketHubOpenApi()`; trong khối `IsDevelopment()`: `app.MapOpenApi()` + `app.UseSwaggerUI(o => o.SwaggerEndpoint("/openapi/v1.json", "TicketHub v1"))`.
2. `EventsEndpoints.cs`: mỗi endpoint `.WithName`, `.WithSummary`, `.WithDescription` (nêu quy tắc), mô tả response: `.Produces<PagedResult<EventSummaryDto>>()`, `.Produces<EventDetailDto>()`, `.Produces(StatusCodes.Status201Created)`, `.ProducesProblem(404)`, `.ProducesValidationProblem()`… — đúng với cái endpoint thật sự trả.
3. `Dtos.cs`: comment XML cho 3 request record (đổi sang dạng property để có `<example>`) và các DTO trả về (`<param>` mô tả là đủ).

**Chạy thử:** `dotnet run --project src/TicketHub.Api` → mở http://localhost:5200/swagger:
1. Xem từng endpoint: summary, mô tả, các response, schema có ví dụ.
2. Bấm **Authorize**, dán token (`.\scripts\get-test-token.ps1`) → gọi `GET /api/organizer/events` ngay trên Swagger UI.
3. Mở http://localhost:5200/openapi/v1.json — tìm `operationId`, `security`, `examples`.

**Đoán trước khi chạy:**
1. Endpoint trả `Results.Ok(...)` mà **không** khai báo gì thêm → Swagger UI hiện response 200 có schema không?
2. Endpoint trả `Results<Ok<EventDto>, NotFound>` (TypedResults) → tài liệu có những status code nào, ai khai báo?
3. `CreateEventRequest` dạng `(string Title, ...)` có comment `<param>` → tài liệu có mô tả field không? Có ví dụ không?
4. DTO nằm ở project `Events.Application` **chưa** bật `GenerateDocumentationFile` → comment XML có lên tài liệu không?
5. Chạy app với `ASPNETCORE_ENVIRONMENT=Production` → `/swagger` trả gì?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. **Có 200 nhưng không có schema** — `Results.Ok` trả `IResult` chung, .NET không biết kiểu bên trong → phải `.Produces<T>()` hoặc dùng `TypedResults`.
2. **200 (kèm schema `EventDto`) và 404** — tự suy ra từ kiểu trả về `Results<Ok<EventDto>, NotFound>`, không cần `.Produces`.
3. **Có mô tả** (`<param>` → `description`), **không có ví dụ** — `<example>` chỉ gắn được trên property.
4. **Không** — schema chỉ có tên field và kiểu (đã thử: thêm `GenerateDocumentationFile` vào project chứa DTO rồi build lại → mô tả + `examples` xuất hiện).
5. **404** — `MapOpenApi` / `UseSwaggerUI` chỉ chạy trong khối `IsDevelopment()`.

</details>

### F. Gọi cổng thanh toán với resilience — FakeGateway + TicketHub (buổi 41)

**Đã làm sẵn:**
- [FakeGateway/](FakeGateway/) (cổng **5118**): `POST /charges` (bắt buộc `Idempotency-Key`, cùng key → trả lại đúng lần trừ tiền cũ), `POST /chaos/{mode}` đổi chế độ (`ok`, `fail`, `flaky`, `slow`, `throttle`), `GET /stats` (số request nhận, số lần trừ tiền), file `FakeGateway.http`.
- TicketHub module Payment: package `Microsoft.Extensions.Http.Resilience` 10.11.0; `Gateway/IPaymentGateway.cs` (interface, `ChargeResult`, `PaymentGatewayOptions`); khung `Gateway/HttpPaymentGateway.cs`; khung `AddPaymentGateway(...)` trong `PaymentModule.cs` (đã gọi ở `Program.cs`, `BaseUrl` trong `appsettings.Development.json`).
- Endpoint thử `POST /api/dev/payments/charge` (`DevEndpoints.cs`): nhận `{ amount, reference }`, header `Idempotency-Key` tùy chọn (không có → tự sinh); `BrokenCircuitException` → **503**, `TimeoutRejectedException` → **504**, cổng trả lỗi sau khi hết retry → **502**.

**Bạn viết** (`TODO (buổi #41)`):
1. `HttpPaymentGateway.ChargeAsync`: `HttpRequestMessage` POST `/charges` + header `Idempotency-Key` + `JsonContent.Create(...)`; `SendAsync`; không thành công → `ChargeResult(false, status, null)`; thành công → `ReadFromJsonAsync<ChargeResponse>` → `ChargeResult(true, 200, ChargeId)`.
2. `PaymentModule.AddPaymentGateway`: `AddHttpClient<IPaymentGateway, HttpPaymentGateway>` + `AddResilienceHandler("payment-gateway", ...)` theo đúng thứ tự trong TODO.

**Chạy thử:**

```
cd /d D:\MyData\MyProjects\learning-notes
dotnet run --project src/17_ApiClients/FakeGateway
```

TicketHub chạy như thường (cổng 5200, Identity không cần cho endpoint dev này — nó không yêu cầu token). Với mỗi chế độ: đổi chế độ bằng `FakeGateway.http` → gọi `POST /api/dev/payments/charge` (kèm `Idempotency-Key`) → xem status, thời gian, log Polly trên Console TicketHub, `GET /stats` của cổng.

**Đoán trước khi chạy** (pipeline của TicketHub: retry 3, trễ gốc 500 ms, timeout mỗi lần 3 giây, tổng 20 giây):
1. `flaky` (2 lần đầu 503): TicketHub trả gì? Cổng nhận bao nhiêu request, trừ tiền mấy lần?
2. `fail` (luôn 500): cổng nhận bao nhiêu request? TicketHub trả mã gì, sau khoảng bao lâu?
3. `slow` (cổng chậm 15 giây): TicketHub trả gì, sau khoảng bao lâu? Cổng có trừ tiền không?
4. Vẫn `fail`, gọi liên tiếp 4–5 lần: từ lần nào TicketHub trả **503** ngay lập tức? `calls` của cổng còn tăng không?
5. `throttle` (429 + `Retry-After: 3`): bao lâu thì thành công?
6. `flaky`, gọi endpoint dev **không** gửi `Idempotency-Key`, rồi gọi lại lần nữa cũng không gửi: trừ tiền mấy lần? Vì sao vẫn an toàn **trong** một lần gọi?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

Đo trên TicketHub (cổng 5290, mỗi chế độ chạy với **process mới** để circuit breaker sạch):

| Chế độ | TicketHub | Thời gian | Cổng: request | Cổng: trừ tiền |
|---|---|---|---|---|
| `flaky` | **200** | 1,1–1,3 s | 3 | 1 |
| `fail` | **502** | 2,0–2,5 s | 4 | 0 |
| `throttle` | **200** | 3,16 s | 2 | 1 |
| `slow` | **504** | 14,7 s | 4 | **1** (ghi nhận sau khi TicketHub đã trả 504) |
| `fail` gọi lần 2 | **503** | 0,27 s | +1 (lần thử thứ 5) | 0 |
| `fail` gọi lần 3, 4 | **503** | 0,002 s | +0 | 0 |
| `flaky` không key × 2 | 200, 200 | ~1 s | 3 + 3 | **2** |

1. **200**: cổng nhận **3** request (2 lỗi + 1 thành công), trừ tiền **1** lần (mọi lần retry dùng cùng `Idempotency-Key`).
2. **4** request (1 + 3 retry); TicketHub **502** sau ~2–2,5 giây. Lý thuyết 0,5 + 1 + 2 = 3,5 giây, nhưng jitter làm các khoảng chờ thực tế ngắn hơn.
3. **504** sau ~15 giây (4 lần × 3 giây + các khoảng chờ, chưa chạm 20 giây tổng); cổng **vẫn trừ tiền** (1 lần, cùng key), và việc trừ tiền xảy ra **sau** khi TicketHub đã báo timeout.
4. Circuit breaker đếm **lần thử**, không đếm lần gọi. Lần gọi 1 = 4 lần thử lỗi (< 5, chưa đủ ngưỡng) → 502. Lần gọi 2: lần thử đầu là lần thứ 5 → mạch **mở**, lần retry kế tiếp nhận `BrokenCircuitException` → **503**. Từ lần gọi 3: **503 trong ~0 ms**, `calls` của cổng **đứng yên** tới khi hết 15 giây ngắt.
5. **~3 giây** — retry tôn trọng `Retry-After`, không dùng độ trễ 500 ms của mình.
6. **2 lần** — mỗi lần gọi endpoint sinh key mới. Trong **một** lần gọi, key được sinh **trước** khi vào pipeline → mọi lần retry cùng key → chỉ trừ 1 lần. Chống bấm hai lần thì key phải do **client** sinh và gửi lại.

**Bất ngờ khi chạy liền các chế độ trong cùng một process:** circuit breaker là **trạng thái dùng chung** của cả client `payment-gateway` (không phải theo từng request). Chạy `flaky` (2 lỗi / 3) rồi `throttle` (1 lỗi 429) = 3 lỗi / 5 lần thử = 60% → mạch mở; `throttle` chờ 3 giây rồi retry → 503 thay vì 200, `slow` và `fail` sau đó cũng 503 ngay. Hậu quả thực tế: lỗi của một nhóm request (vd. một merchant lỗi) có thể chặn **mọi** request đi qua cùng client.

</details>

---

## 4. Bẫy thường gặp & Best Practices (Gotchas)

### A. Động từ trong URL, sai method (buổi 38)

- **Vấn đề**: `POST /api/getEvents`, `GET /api/deleteEvent?id=7` — `GET` đổi dữ liệu thì crawler / prefetch / retry tự động có thể xóa dữ liệu.
- **Best Practice**: resource là danh từ, hành động ở method; `GET` luôn safe.

### B. Trả 200 cho mọi thứ (buổi 38)

- **Vấn đề**: `200 { "success": false, "error": "not found" }` → client, proxy, monitoring đều tưởng thành công; không retry đúng chỗ.
- **Best Practice**: status code đúng ngữ nghĩa + ProblemDetails.

### C. Breaking change không version (buổi 38)

- **Vấn đề**: đổi `startsAt` thành `schedule.startsAt` → app di động bản cũ hỏng ngay khi deploy.
- **Best Practice**: thêm field thay vì đổi; bắt buộc đổi → version mới, giữ bản cũ tới hết thời hạn deprecate.

### D. Idempotency chỉ trả lại "một phần" (buổi 38)

- **Vấn đề**: replay thiếu header `Location`, hoặc body đổi casing (`title` → `Title` do serializer khác cấu hình) — client parse lỗi ở lần retry (gặp khi thử).
- **Best Practice**: lưu đủ status + header cần thiết + body, serialize bằng cùng cấu hình với response thật (`JsonSerializerOptions.Web`).

### E. Idempotency-Key không có fingerprint / không theo người gọi (buổi 38)

- **Vấn đề**: cùng key khác body → trả response cũ, client tưởng đã tạo bản mới (đã thử); key không gắn người gọi → người B dùng trùng key nhận response của người A (lộ dữ liệu).
- **Best Practice**: key = `{sub}:{key}`; lưu hash request, khác → 422; tạo thứ liên quan tiền → lưu key trong DB cùng transaction, `UNIQUE`.

### F. Sắp xếp không có cột phụ duy nhất (buổi 39)

- **Vấn đề**: `OrderBy(StartsAt)` với giá trị trùng → thứ tự không ổn định → dòng lặp / mất giữa các trang.
- **Best Practice**: luôn `ThenBy(Id)`; index khớp `(cột sắp xếp, id)`.

### G. Offset cho trang rất sâu / feed lớn (buổi 39)

- **Vấn đề**: `OFFSET` tăng tuyến tính (đo: 37 ms ở 190.000 so với 0,19 ms ở trang đầu); dữ liệu đổi liên tục → trôi trang.
- **Best Practice**: keyset (cursor) cho feed / cuộn vô hạn / export; giới hạn số trang tối đa với offset.

### H. Sắp xếp / lọc động theo tên cột từ client (buổi 39)

- **Vấn đề**: `OrderBy(query.Sort)` bằng dynamic LINQ / ghép SQL → sắp theo cột không index, cột nhạy cảm, lỗi runtime.
- **Best Practice**: whitelist + `switch` sang biểu thức cố định; giá trị lạ → 400.

### I. `ILIKE` không escape (buổi 39)

- **Vấn đề**: `q=%` khớp mọi thứ, `q=_` khớp mọi tiêu đề có ít nhất một ký tự — không phải SQL injection nhưng kết quả sai và có thể quét toàn bảng.
- **Best Practice**: escape `%`, `_`, `\` khi muốn tìm đúng ký tự; giới hạn độ dài `q`; bảng lớn dùng full-text.

### J. Cache mọi tổ hợp tham số (buổi 39)

- **Vấn đề**: mỗi `q` / `sort` / `maxPrice` một key → cache gần như không bao giờ trúng, Redis đầy key rác.
- **Best Practice**: chỉ cache trang mặc định hay gặp; truy vấn có lọc riêng đi thẳng DB.

### K. Lỗi "build qua nhưng chạy sai" khi viết lọc / sắp xếp (buổi 39, gặp khi làm bài)

- **Vấn đề**: `IsValid` viết `&&` thay `||` → mọi request 400; `TotalPages = ...` (field) thay `=> ...` (property) → không có trong JSON; `ILike(e.Title, q)` thiếu `%` → chỉ khớp khi bằng đúng; `OrderBy(e => e.TicketTypes)` (cả collection) → EF không dịch được, 500 lúc chạy.
- **Best Practice**: gọi thử từng tham số (có / không / giá trị lạ) và đọc JSON thật — compiler không bắt được các lỗi này.

### L. Trả `Results.Ok(...)` mà không khai báo response (buổi 40)

- **Vấn đề**: tài liệu có 200 nhưng không schema, không có 404 / 409 → client đoán mò, code sinh tự động trả `object`.
- **Best Practice**: `TypedResults` + kiểu trả về `Results<...>`, hoặc `.Produces<T>()` / `.ProducesProblem(...)` cho từng status.

### M. Comment XML không lên tài liệu (buổi 40)

- **Vấn đề**: viết `/// <summary>` đầy đủ nhưng project chứa DTO chưa bật `GenerateDocumentationFile` → mất hết; bật rồi thì hàng trăm cảnh báo CS1591.
- **Best Practice**: bật ở **mọi** project có kiểu xuất hiện trong API; `<NoWarn>1591</NoWarn>` nếu không muốn bắt buộc comment mọi public member.

### N. Mở tài liệu ở production không bảo vệ (buổi 40)

- **Vấn đề**: `/swagger` + `/openapi/v1.json` công khai → lộ toàn bộ endpoint, kể cả endpoint nội bộ / dev.
- **Best Practice**: chỉ map ở Development, hoặc đặt sau xác thực; endpoint dev (`/api/dev/...`) không bao giờ lên production.

### O. Tài liệu viết tay lệch với code (buổi 40)

- **Vấn đề**: file YAML / wiki viết tay → sửa code quên sửa tài liệu → client làm theo tài liệu sai.
- **Best Practice**: sinh từ code (metadata + comment XML); review tài liệu như review code; có thể sinh file lúc build (`Microsoft.Extensions.ApiDescription.Server`) để so khác biệt trong PR.

### P. Body sai trả 500 thay vì 400 (buổi 40, gặp khi chạy)

- **Vấn đề**: thiếu field `required` / JSON sai → minimal API ném `BadHttpRequestException` (mang sẵn `StatusCode = 400`); có `UseExceptionHandler` mà không handler nào nhận → thành **500** + log `Error` (gặp khi thử TicketHub sau khi đổi request record sang `required`; lỗi có từ trước — #35 gửi JSON sai mã hóa cũng 500).
- **Best Practice**: map `BadHttpRequestException badRequest => (badRequest.StatusCode, "Invalid request")` trong `IExceptionHandler` → 400 ProblemDetails + log `Warning`; tài liệu khai báo 400 cho endpoint có body.

### Q. `new HttpClient()` mỗi lần / `static HttpClient` mãi mãi (buổi 41)

- **Vấn đề**: cạn socket khi tải cao; hoặc không thấy DNS đổi.
- **Best Practice**: `IHttpClientFactory` (named / typed client); không tiêm typed client vào Singleton.

### R. Retry mọi thứ (buổi 41)

- **Vấn đề**: retry 400 / 401 / 404 (gọi lại vẫn sai); retry POST không có Idempotency-Key → trừ tiền nhiều lần (pipeline chuẩn retry cả POST).
- **Best Practice**: chỉ lỗi tạm thời (408, 429, 5xx, mạng, timeout); POST → `DisableForUnsafeHttpMethods()` hoặc Idempotency-Key cùng key mọi lần thử.

### S. Retry không backoff / không jitter, không circuit breaker (buổi 41)

- **Vấn đề**: bên kia đang quá tải, mọi client retry ngay và cùng lúc → càng sập ("retry storm").
- **Best Practice**: exponential backoff + jitter; circuit breaker để dừng hẳn một lúc.

### T. Đặt sai thứ tự timeout (buổi 41)

- **Vấn đề**: timeout 3 giây đặt **ngoài** retry → cả chuỗi retry chỉ có 3 giây, retry gần như vô dụng; không có timeout tổng → một request có thể treo rất lâu (4 × 10 giây + chờ).
- **Best Practice**: timeout tổng ngoài cùng, timeout mỗi lần trong cùng (sau retry, circuit breaker).

### U. Tưởng client timeout là server đã hủy (buổi 41)

- **Vấn đề**: client nhận timeout → coi như chưa trừ tiền → cho người dùng thanh toán lại bằng key mới → trừ hai lần (cổng vẫn hoàn thành lần đầu — đã thử).
- **Best Practice**: timeout = "không biết kết quả"; gửi lại **cùng key** hoặc tra cứu trạng thái / đối soát với cổng.

---

## 5. Câu hỏi tự vấn kiểm tra (Self-Check Q&A)

**Câu hỏi 1 (buổi 38): Safe và idempotent khác nhau thế nào? Xếp `GET`, `PUT`, `PATCH`, `DELETE`, `POST` vào bảng. Vì sao `DELETE` gọi lần 2 trả 404 mà vẫn là idempotent?**

- **Trả lời**:
  - **Safe** = không đổi dữ liệu server: `GET`, `HEAD`, `OPTIONS`. **Idempotent** = gọi N lần, **trạng thái server** như gọi 1 lần: mọi method safe + `PUT`, `DELETE`. **Không** idempotent: `POST` (mỗi lần tạo một bản ghi), `PATCH` theo chuẩn (vd. "cộng thêm 1") — thường thiết kế cho idempotent nhưng không được đảm bảo. Safe ⇒ idempotent, ngược lại không đúng.
  - `DELETE` lần 2 trả 404 vẫn idempotent vì idempotency nói về **trạng thái server** (sau lần 1 hay lần N, bản ghi đều không còn), không đòi response giống nhau.

**Câu hỏi 2 (buổi 38): Khi nào cần version API? So sánh version qua URL, query string, header. TicketHub có nên version ngay không?**

- **Trả lời**:
  - Cần version khi có **breaking change**: đổi tên / xóa field, đổi kiểu, đổi hình dạng response, đổi ngữ nghĩa. Thêm field / endpoint mới thì không cần.
  - URL (`/api/v2/events/7`): rõ, dễ test, cache / log theo URL — URL đổi giữa các version; phổ biến nhất. Query (`?api-version=2.0`): URL resource giữ nguyên — dễ quên, lẫn với filter. Header (`X-Api-Version: 2.0`): URL sạch — khó thử trên trình duyệt, cache phải `Vary` theo header.
  - TicketHub: hai cách đều hợp lý — chưa có client ngoài, chưa breaking change → có thể hoãn (YAGNI); hoặc đặt `v1` ngay từ đầu vì **rẻ lúc chưa ai dùng**, thêm sau thì phải đổi URL của client đang có. Quan trọng là quyết định **trước** khi có client ngoài.

**Câu hỏi 3 (buổi 38): Thiết kế `Idempotency-Key` cho endpoint đặt vé: key do ai sinh, lưu ở đâu, xử lý thế nào khi gửi lại lúc đang chạy / đã xong / body khác? Vì sao đặt vé nên lưu key trong database thay vì Redis?**

- **Trả lời**:
  - Key do **client** sinh (UUID), gửi lại cùng key khi retry; phạm vi theo **người gọi**: `{sub}:{key}` — hai người trùng key không đụng nhau.
  - Lần đầu: ghi `processing` → chạy → lưu status + `Location` + body + **fingerprint** (hash request), TTL (vd. 24 giờ). Gửi lại khi **đang chạy** → 409; **đã xong**, fingerprint khớp → trả y hệt + `Idempotent-Replayed: true`; **body khác** → 422. Lần đầu lỗi → xóa key cho phép gửi lại.
  - Đặt vé lưu key trong **database cùng transaction** với giữ vé / tạo đơn (`UNIQUE (sub, key)`): tạo đơn và ghi key cùng thành công hoặc cùng thất bại; không có khe "ghi Redis xong mà DB lỗi" hay ngược lại; `UNIQUE` chặn tuyệt đối hai request đồng thời (`IDistributedCache` không có `SET NX`); không mất key khi Redis bị xóa / hết RAM (eviction).

**Câu hỏi 4 (buổi 39): Offset và keyset pagination khác nhau thế nào về chi phí và độ đúng khi dữ liệu thay đổi? TicketHub nên dùng cái nào cho danh sách sự kiện, cái nào cho "lịch sử giao dịch" của người dùng?**

- **Trả lời**:
  - **Offset**: client gửi số trang; chi phí **tăng theo độ sâu** (DB đọc rồi bỏ n dòng — lab: 0,32 ms → 58 ms ở 190.000, `Buffers` 4 → 2.715); dữ liệu thêm / xóa giữa hai lần đọc → **trôi trang** (dòng lặp / bỏ sót — lab: #3 ở cả hai trang); nhảy được tới trang bất kỳ, có `totalCount`.
  - **Keyset**: client gửi **con trỏ = giá trị sắp xếp + id** của dòng cuối (`(starts_at, id)`), không chỉ id; chi phí **gần như không đổi** (một lần tra B-tree — lab: 0,32 ms ở cùng vị trí); **không trôi trang** (trang sau = các dòng *sau* con trỏ); chỉ đi trang kế / trước, cần index khớp thứ tự.
  - TicketHub: **danh sách sự kiện → offset** (có số trang, ít trang, có lọc, cần tổng); **lịch sử giao dịch → keyset** (cuộn "xem thêm", dữ liệu thêm liên tục, dài theo thời gian).

**Câu hỏi 5 (buổi 39): Vì sao phải có cột phụ duy nhất khi sắp xếp danh sách phân trang? Vì sao chỉ cho sắp xếp theo whitelist, và giá trị lạ nên trả 400 thay vì dùng mặc định?**

- **Trả lời**:
  - Cột phụ duy nhất: giá trị trùng (nhiều sự kiện cùng giờ) → DB không cam kết thứ tự → mỗi lần gọi có thể xếp khác → một dòng ở **hai trang** hoặc **không trang nào**. `ThenBy(e => e.Id)` cố định thứ tự.
  - Whitelist: chỉ sắp theo cột **có index** (sắp cột không index trên bảng lớn = sắp cả bảng); không lộ cột nhạy cảm qua thứ tự; API rõ ràng, tài liệu liệt kê được. SQL injection chỉ là rủi ro khi ghép `sort` vào SQL / dynamic LINQ.
  - 400 thay vì mặc định: tránh **lỗi âm thầm** — `sort=pirce` mà vẫn 200 theo ngày → client tưởng đã sắp theo giá, hiển thị sai không ai biết; 400 kèm danh sách giá trị hợp lệ → lộ lỗi ngay khi dev.

**Câu hỏi 6 (buổi 39): `totalCount` có cái giá gì? Khi nào nên bỏ nó, và thay bằng gì để client vẫn biết còn trang sau?**

- **Trả lời**:
  - Giá: **một câu `COUNT(*)` riêng** cùng điều kiện lọc ở **mỗi lần** gọi — đếm hết dòng khớp (lab: 17,7 ms cho 200.000 dòng, lâu hơn cả câu lấy trang đầu 0,3 ms).
  - Bỏ khi: cuộn liên tục / "Xem thêm" (không hiện tổng trang), bảng rất lớn, endpoint gọi rất nhiều. Thay bằng `hasNextPage` tính bằng **lấy dư một dòng**: `Take(pageSize + 1)` → có dòng thứ `pageSize + 1` thì còn trang sau, trả về `pageSize` dòng. Muốn hiện tổng mà rẻ: đếm ước lượng ("khoảng 12.000") hoặc cache số đếm.
  - TicketHub giữ `totalCount` vì danh sách nhỏ, giao diện có số trang.

**Câu hỏi 7 (buổi 40): OpenAPI, Swagger, Swashbuckle, `Microsoft.AspNetCore.OpenApi` khác nhau thế nào? Một file OpenAPI dùng được vào những việc gì?**

- **Trả lời**:
  - **OpenAPI**: chuẩn mô tả REST API bằng JSON / YAML (đường dẫn, method, tham số, schema, status, bảo mật), bản 3.0 / 3.1. **Swagger**: tên cũ của chuẩn (tới 2.0) + bộ công cụ (Swagger UI, Editor, Codegen). **Swashbuckle**: thư viện .NET sinh tài liệu + gói Swagger UI, từ .NET 9 không còn trong template. **`Microsoft.AspNetCore.OpenApi`**: bộ sinh có sẵn của Microsoft (.NET 9+, .NET 10 sinh OpenAPI 3.1) — thay vai trò sinh tài liệu; TicketHub chỉ dùng phần giao diện `Swashbuckle.AspNetCore.SwaggerUI`.
  - Một file OpenAPI dùng cho: giao diện thử API (Swagger UI, Scalar), **sinh code client** (TypeScript / C# — NSwag, Kiota, openapi-generator), contract test, import vào API gateway / Postman.

**Câu hỏi 8 (buổi 40): Tài liệu OpenAPI của .NET lấy thông tin từ đâu? Vì sao `TypedResults` cho tài liệu tốt hơn `Results`?**

- **Trả lời**:
  - Từ route + tham số (`{id:guid}` → `format: uuid`), kiểu request body, **kiểu trả về**, metadata (`WithName` → `operationId`, `WithSummary`, `WithDescription`, `WithTags`, `Produces...`), comment XML (`<summary>`, `<param>`, `<example>` — project phải bật `GenerateDocumentationFile`).
  - `TypedResults` + `Results<Ok<EventDto>, NotFound>`: kiểu trả về nằm trong **chữ ký method** → .NET đọc được lúc khởi động, biết đủ mọi status (200 kèm schema, 404). `Results.Ok(...)` trả `IResult` chung → .NET không biết bên trong → chỉ có `200 OK` không schema, phải tự `Produces<T>()` (dễ lệch với code thật).

**Câu hỏi 9 (buổi 40): Transformer dùng để làm gì? Làm sao để Swagger UI có nút "Authorize" và đánh dấu đúng endpoint cần token?**

- **Trả lời**:
  - Transformer sửa tài liệu **sau khi .NET dựng xong** — thêm thứ .NET không tự suy ra: `AddDocumentTransformer` (cả tài liệu), `AddOperationTransformer` (từng endpoint), `AddSchemaTransformer` (từng kiểu).
  - Nút "Authorize": document transformer khai báo security scheme `Bearer` (`Type = Http`, `Scheme = "bearer"`, `BearerFormat = "JWT"`) trong `components.securitySchemes`. Đánh dấu endpoint: operation transformer tìm `IAuthorizeData` (dấu vết `RequireAuthorization`) trong metadata → thêm `security: [{Bearer: []}]` (Swagger UI hiện ổ khóa, tự gửi token) + response 401 / 403.

**Câu hỏi 10 (buổi 41): Vì sao không nên `new HttpClient()` mỗi request, cũng không nên dùng một `static HttpClient` mãi? `IHttpClientFactory` giải quyết thế nào? Named và typed client khác gì?**

- **Trả lời**:
  - `new HttpClient()` mỗi request → mỗi lần mở một kết nối TCP mới; khi đóng, socket còn ở trạng thái `TIME_WAIT` vài phút → tải cao sẽ **cạn socket**.
  - `static HttpClient` dùng mãi → kết nối được giữ lâu, **không thấy DNS đổi** (vd. dịch vụ chuyển IP khi deploy / failover).
  - `IHttpClientFactory` **gom và tái sử dụng `HttpMessageHandler`** (nơi giữ kết nối) theo vòng đời (mặc định 2 phút): trong vòng đời thì dùng lại kết nối, hết vòng đời thì tạo handler mới → **làm mới DNS**. `HttpClient` lấy từ factory thì rẻ, tạo mới thoải mái. Factory còn là chỗ gắn chuỗi handler (resilience, logging, auth).
  - **Named client**: đăng ký theo **tên chuỗi** (`AddHttpClient("payment", c => ...)`), lấy ra bằng `factory.CreateClient("payment")` — dễ gõ sai tên, nơi dùng phải biết tên.
  - **Typed client**: một **class** nhận `HttpClient` qua constructor (`AddHttpClient<IPaymentGateway, HttpPaymentGateway>(...)`), đăng ký transient, tiêm thẳng `IPaymentGateway` vào nơi dùng → kiểu mạnh, gói gọn cách gọi API (URL, header, parse JSON) trong một class. TicketHub dùng typed client.
  - *Nhận xét:* ý 1–3 đúng. Ý named/typed còn mơ hồ: cả hai đều đọc cấu hình lúc đăng ký; khác nhau ở chỗ **lấy ra bằng tên chuỗi** hay **tiêm một class có kiểu**.

**Câu hỏi 11 (buổi 41): Retry, timeout, circuit breaker mỗi cái giải quyết gì? Vì sao cần backoff + jitter? Thứ tự timeout tổng / retry / circuit breaker / timeout mỗi lần trong pipeline quan trọng thế nào?**

- **Trả lời**:
  - **Retry**: thử lại khi gặp **lỗi tạm thời** (5xx, 408, 429, mất kết nối, timeout) — không retry 400/401/404/422 vì thử lại vẫn sai.
  - **Timeout**: bỏ cuộc khi chờ quá lâu → không giữ thread / kết nối / người dùng chờ vô hạn.
  - **Circuit breaker**: lỗi nhiều (tỉ lệ lỗi vượt ngưỡng) → **ngắt mạch** một thời gian, trả lỗi ngay không gọi nữa → cho dịch vụ bên kia thời gian hồi phục và mình fail nhanh. Hết thời gian ngắt → half-open thử 1 request: thành công thì đóng mạch, lỗi thì mở tiếp.
  - **Backoff** (chờ tăng dần 0,5 → 1 → 2 s): dịch vụ đang quá tải thì retry dồn dập chỉ đè nó thêm. **Jitter** (cộng ngẫu nhiên): nhiều client cùng lỗi một lúc sẽ retry **cùng một lúc** (thundering herd) → jitter rải các lần retry ra.
  - **Thứ tự**: chiến lược thêm trước nằm **ngoài**, bọc các chiến lược sau. Timeout tổng ngoài cùng → giới hạn cả lần gọi kể cả retry. Retry bọc circuit breaker → **mỗi lần thử** đều được breaker đếm và bị chặn khi mạch mở. Timeout mỗi lần trong cùng → cắt từng lần thử để retry còn thử tiếp; đặt nó ngoài retry thì nó cắt luôn cả chuỗi retry.
  - *Nhận xét:* ý 3 chiến lược đúng nhưng ngắn (thiếu "chỉ lỗi tạm thời"); chưa trả lời backoff + jitter; thứ tự mới nói "chạy từ trên xuống", chưa nói được vì sao đặt sai lại hỏng.

**Câu hỏi 12 (buổi 41): Retry một request thanh toán (POST) nguy hiểm ở đâu? Làm sao retry an toàn? Client nhận timeout thì đã trừ tiền chưa — xử lý thế nào? So sánh nhanh REST, GraphQL, gRPC và chọn cho TicketHub.**

- **Trả lời**:
  - **Nguy hiểm**: POST không idempotent — lần đầu có thể đã trừ tiền nhưng response bị mất / timeout, retry → **trừ tiền 2 lần**. Pipeline chuẩn retry cả POST mặc định.
  - **Retry an toàn**: sinh `Idempotency-Key` **một lần trước khi vào pipeline**, mọi lần retry gửi cùng key → cổng trả lại kết quả cũ thay vì trừ lần nữa (đo được: `flaky` 3 request, 1 lần trừ). Cổng không hỗ trợ key → tắt retry cho POST (`DisableForUnsafeHttpMethods`). Chống người dùng bấm 2 lần thì key phải do **client** sinh và gửi lại.
  - **Timeout**: **không biết** — trạng thái **chưa xác định**. Client bỏ cuộc không làm server dừng: đo được `slow` → TicketHub trả 504 ở 14,7 s, cổng **vẫn trừ tiền** sau đó. Vì vậy **không** được coi là thất bại rồi hủy / cho thanh toán lại bằng key mới. Xử lý: đánh dấu thanh toán `Pending` / `Unknown`; hỏi lại cổng theo key (hoặc gửi lại **cùng key** — an toàn nhờ idempotency); chờ webhook của cổng; job đối soát (reconciliation) định kỳ chốt trạng thái cuối.
  - **REST**: HTTP + JSON, dễ dùng từ mọi nơi (trình duyệt, mobile, bên thứ ba), cache HTTP tốt — mặc định cho API công khai. **GraphQL**: một endpoint, client tự chọn trường cần lấy → hợp nhiều loại client / màn hình cần dữ liệu lồng nhau, đổi lại khó cache và phải chống truy vấn quá nặng. **gRPC**: HTTP/2 + Protobuf, nhị phân, có hợp đồng `.proto`, streaming, nhanh — hợp gọi **nội bộ** giữa service; trình duyệt không gọi trực tiếp được.
  - **TicketHub**: REST cho API công khai (web / mobile / Swagger). Trong modular monolith các module gọi nhau **trong cùng process** (interface / MediatR), không cần cả REST lẫn gRPC; khi tách microservice thì gọi đồng bộ nội bộ dùng gRPC (hoặc REST), còn thông báo sự kiện dùng message broker. Chưa cần GraphQL.
  - *Nhận xét:* ý 1 đúng. Ý 2 **sai** — đúng là "chưa biết", và chính bài chạy `slow` cho thấy tiền vẫn bị trừ sau khi client đã timeout; hủy rồi cho thanh toán lại bằng key mới là cách dẫn tới trừ 2 lần. Ý 3 đúng hướng (REST công khai, gRPC nội bộ) nhưng thiếu GraphQL và lý do.

---

## 6. Các buổi trong mục

- [x] **Buổi 38:** REST best practice: versioning, status code chuẩn, idempotency *(🟡 · mục 2.A–E, 3.A–B, 4.A–E · RestLab + TicketHub)*
- [x] **Buổi 39:** Pagination, filtering và sorting cho endpoint danh sách *(mục 2.F–J, 3.C–D, 4.F–K · lab39 + TicketHub)*
- [x] **Buổi 40:** Swagger và OpenAPI: viết tài liệu đầy đủ cho project *(mục 2.K–O, 3.E, 4.L–P · làm trên TicketHub)*
- [x] **Buổi 41:** ⭐ HttpClientFactory và resilience (retry, circuit breaker — Polly v8). Đọc hiểu GraphQL và gRPC *(mục 2.P–T, 3.F, 4.Q–U · FakeGateway + TicketHub)*
