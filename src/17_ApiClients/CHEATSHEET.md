# API Clients — Sổ tay tra cứu (Mục 17)

> **Dùng khi:** thiết kế / review REST API (URL, status code, versioning, idempotency, phân trang), viết tài liệu OpenAPI, gọi API ngoài bằng `HttpClient` có resilience, ôn phỏng vấn.
> **Phiên bản:** .NET 10 · `Asp.Versioning.Http` 10.2.3 · PostgreSQL (lab39) · `Microsoft.AspNetCore.OpenApi` 10.0.14 (OpenAPI 3.1) · `Swashbuckle.AspNetCore.SwaggerUI` 10.3.1 · `Microsoft.Extensions.Http.Resilience` 10.11.0 (Polly v8).
> **Bài học đầy đủ + số đo thật:** [README.md](README.md) · **Code thật:** [RestLab/](RestLab/) (cổng 5117), [lab39/setup.sql](lab39/setup.sql), [FakeGateway/](FakeGateway/) (cổng 5118); TicketHub — `src/TicketHub.Api/Idempotency/IdempotencyFilter.cs`, `src/TicketHub.Api/OpenApi/OpenApiExtensions.cs`, module Payment `Gateway/HttpPaymentGateway.cs`, `PaymentModule.cs`.

## Mục lục

- [0. Tra nhanh](#0-tra-nhanh)
- **Khái niệm**
  - [1. REST: resource, URL, method](#1-rest-resource-url-method)
  - [2. Status code và ProblemDetails](#2-status-code-và-problemdetails)
  - [3. Versioning](#3-versioning)
  - [4. Idempotency-Key](#4-idempotency-key)
  - [5. Danh sách: phân trang, lọc, sắp xếp](#5-danh-sách-phân-trang-lọc-sắp-xếp)
  - [6. Offset và keyset pagination](#6-offset-và-keyset-pagination)
  - [7. OpenAPI, Swagger, Swashbuckle](#7-openapi-swagger-swashbuckle)
  - [8. HttpClient và IHttpClientFactory](#8-httpclient-và-ihttpclientfactory)
  - [9. Lỗi tạm thời và chiến lược resilience](#9-lỗi-tạm-thời-và-chiến-lược-resilience)
  - [10. Circuit breaker](#10-circuit-breaker)
  - [11. Retry an toàn và timeout không rõ kết quả](#11-retry-an-toàn-và-timeout-không-rõ-kết-quả)
  - [12. REST, GraphQL, gRPC](#12-rest-graphql-grpc)
- **Thực hành**
  - [13. Asp.Versioning (RestLab)](#13-aspversioning-restlab)
  - [14. TicketHub: IdempotencyFilter](#14-tickethub-idempotencyfilter)
  - [15. TicketHub: lọc, sắp xếp, keyset trong EF Core](#15-tickethub-lọc-sắp-xếp-keyset-trong-ef-core)
  - [16. OpenAPI trong .NET 10](#16-openapi-trong-net-10)
  - [17. Typed client gọi cổng thanh toán](#17-typed-client-gọi-cổng-thanh-toán)
  - [18. Pipeline resilience Polly v8](#18-pipeline-resilience-polly-v8)
- **Tra cứu**
  - [19. Bảng mặc định và cấu hình](#19-bảng-mặc-định-và-cấu-hình)
  - [20. Chọn cái nào](#20-chọn-cái-nào)
  - [21. Checklist một REST API tốt](#21-checklist-một-rest-api-tốt)
  - [22. Bẫy hay gặp](#22-bẫy-hay-gặp)
  - [23. Câu hỏi phỏng vấn](#23-câu-hỏi-phỏng-vấn)
  - [24. Nguồn](#24-nguồn)

---

## 0. Tra nhanh

| Cần làm gì | Lệnh / API / cú pháp | Xem |
|---|---|---|
| Tạo resource | `POST /api/events` → **201** + `Location` | [1](#1-rest-resource-url-method), [2](#2-status-code-và-problemdetails) |
| Trả lỗi chuẩn | `TypedResults.Problem(...)` / `ValidationProblem(...)` (RFC 9457) | [2](#2-status-code-và-problemdetails) |
| Version API theo URL | `app.NewVersionedApi()` + `MapGroup("/api/v{version:apiVersion}/...").HasApiVersion(2.0)` | [13](#13-aspversioning-restlab) |
| Chống tạo trùng khi client gửi lại POST | Header `Idempotency-Key` + endpoint filter | [4](#4-idempotency-key), [14](#14-tickethub-idempotencyfilter) |
| Phân trang danh sách | `?page=2&pageSize=20` (kẹp `pageSize ≤ 50`) | [5](#5-danh-sách-phân-trang-lọc-sắp-xếp) |
| Feed / bảng rất lớn | Keyset: `WHERE (starts_at, id) > (...) ORDER BY starts_at, id LIMIT k` | [6](#6-offset-và-keyset-pagination) |
| Sắp xếp ổn định | `.OrderBy(...).ThenBy(e => e.Id)` + whitelist, giá trị lạ → 400 | [15](#15-tickethub-lọc-sắp-xếp-keyset-trong-ef-core) |
| Biết còn trang sau mà khỏi `COUNT(*)` | `Take(pageSize + 1)` | [5](#5-danh-sách-phân-trang-lọc-sắp-xếp) |
| Sinh tài liệu OpenAPI | `AddOpenApi()` + `MapOpenApi()` → `/openapi/v1.json` | [16](#16-openapi-trong-net-10) |
| Giao diện thử API | `app.UseSwaggerUI(o => o.SwaggerEndpoint("/openapi/v1.json", "v1"))` | [16](#16-openapi-trong-net-10) |
| Nút Authorize trên Swagger UI | Document transformer khai scheme `Bearer` + operation transformer | [16](#16-openapi-trong-net-10) |
| Gọi API ngoài | `services.AddHttpClient<IApi, HttpApi>(...)` (typed client) | [8](#8-httpclient-và-ihttpclientfactory) |
| Resilience một dòng | `.AddStandardResilienceHandler()` | [18](#18-pipeline-resilience-polly-v8) |
| Không retry POST | `.AddStandardResilienceHandler(o => o.Retry.DisableForUnsafeHttpMethods())` | [11](#11-retry-an-toàn-và-timeout-không-rõ-kết-quả) |
| Pipeline tự cấu hình | `.AddResilienceHandler("name", p => { p.AddTimeout(...); p.AddRetry(...); ... })` | [18](#18-pipeline-resilience-polly-v8) |
| Mạch mở / hết giờ | `BrokenCircuitException` → 503, `TimeoutRejectedException` → 504 | [18](#18-pipeline-resilience-polly-v8) |

---

## 1. REST: resource, URL, method

**Là gì** — Resource là **danh từ số nhiều**, hành động nằm ở **HTTP method**, không nằm ở URL. Lồng tối đa 1–2 cấp; chữ thường, gạch nối; lọc / sắp xếp / phân trang bằng query string.

| Sai | Đúng |
|---|---|
| `POST /api/createEvent` | `POST /api/events` |
| `GET /api/getEventById?id=7` | `GET /api/events/7` |
| `POST /api/events/7/delete` | `DELETE /api/events/7` |
| `GET /api/Events/7/TicketTypes` | `GET /api/events/7/ticket-types` |

Hành động không phải CRUD → sub-resource dạng động từ được chấp nhận: `POST /api/organizer/events/{id}/publish` (TicketHub).

**Safe và idempotent**
- **Safe**: không đổi dữ liệu server.
- **Idempotent**: gọi N lần, **trạng thái server** như gọi 1 lần (không đòi response giống nhau).

| Method | Dùng cho | Safe | Idempotent |
|---|---|---|---|
| `GET` | Đọc | có | có |
| `HEAD` / `OPTIONS` | Metadata / CORS preflight | có | có |
| `PUT` | Thay **toàn bộ** resource (biết id) | không | có |
| `DELETE` | Xóa | không | có — lần 2 trả 404 nhưng trạng thái server như nhau |
| `PATCH` | Sửa **một phần** | không | không theo chuẩn ("cộng thêm 1") — thường thiết kế cho idempotent |
| `POST` | Tạo mới / hành động | không | không — gửi 2 lần tạo 2 bản ghi |

**Lưu ý**
- Safe ⇒ idempotent; ngược lại không đúng.
- `GET` đổi dữ liệu thì crawler / prefetch / retry tự động có thể sửa / xóa dữ liệu.
- Mức "REST đầy đủ" (Richardson level 3, HATEOAS — response kèm link hành động kế tiếp) ít API thực tế làm; đa số dừng ở level 2 (resource + method + status code).

→ README [2.A](README.md#a-rest-cốt-lõi-resource-url-method-buổi-38)

## 2. Status code và ProblemDetails

**Bảng tra**

| Tình huống | Code | Ghi chú |
|---|---|---|
| Đọc thành công | **200** | Body là dữ liệu |
| Tạo thành công | **201** + `Location` | TicketHub: `Created("/api/events/{id}", new { id })` |
| Đã nhận, xử lý sau (hàng đợi) | **202** | Trả link để hỏi trạng thái |
| Thành công, không có body | **204** | `PUT` / `DELETE` / publish |
| GET có điều kiện, chưa đổi | **304** | `If-None-Match` khớp `ETag` → client dùng bản cache |
| Sai cú pháp / không qua validation | **400** | ProblemDetails + `errors` |
| Chưa xác thực | **401** | Thiếu / sai / hết hạn token |
| Đã xác thực, không đủ quyền | **403** | Thiếu scope / role |
| Không có — hoặc không phải của bạn | **404** | Chống IDOR |
| Xung đột trạng thái | **409** | Concurrency (`xmin`), trùng, cùng `Idempotency-Key` đang chạy |
| `If-Match` sai | **412** | Optimistic concurrency qua ETag |
| Sai `Content-Type` | **415** | Gửi XML cho API nhận JSON |
| Đúng cú pháp, sai ngữ nghĩa | **422** | Vd. cùng `Idempotency-Key` mà body khác |
| Quá nhiều request | **429** + `Retry-After` | Rate limiting |
| Lỗi server | **500** | Không lộ stack trace; có `traceId` |
| Server phía sau lỗi / không sẵn sàng / quá lâu | **502 / 503 / 504** | Gateway, bảo trì, timeout |

**Sơ đồ** — thứ tự kiểm tra thường gặp

```mermaid
flowchart TD
    A["Request vào"] --> B{"Có token hợp lệ?"}
    B -- "Không" --> E401["401"]
    B -- "Có" --> C{"Đủ quyền?"}
    C -- "Không" --> E403["403"]
    C -- "Có" --> D{"Body / tham số hợp lệ?"}
    D -- "Không" --> E400["400 ValidationProblem"]
    D -- "Có" --> F{"Resource có và thuộc về bạn?"}
    F -- "Không" --> E404["404"]
    F -- "Có" --> G{"Xung đột trạng thái?"}
    G -- "Có" --> E409["409"]
    G -- "Không" --> OK["200 / 201 / 204"]
```

**ProblemDetails (RFC 9457)** — `type`, `title`, `status`, `detail`, `instance` + mở rộng (`errors`, `traceId`).

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "One or more validation errors occurred.",
  "status": 400,
  "errors": { "sort": ["Allowed values: startsAt, -startsAt, price, -price, title"] },
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01"
}
```

**Cú pháp**

```csharp
return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["sort"] = ["..."] });   // 400 + errors
return TypedResults.Problem(statusCode: 409, title: "Event already published");
```

**Lưu ý**
- Vi phạm quy tắc nghiệp vụ: TicketHub dùng **400**; nhiều API dùng **409** hoặc **422** — chọn một quy ước rồi giữ thống nhất.
- Body JSON sai / thiếu field `required` → minimal API ném `BadHttpRequestException` (mang `StatusCode = 400`). Có `UseExceptionHandler` mà không handler nào nhận → thành **500**. Map trong `IExceptionHandler`:

```csharp
BadHttpRequestException badRequest => (badRequest.StatusCode, "Invalid request"),
```

→ README [2.B](README.md#b-status-code-chuẩn-buổi-38), [4.P](README.md#p-body-sai-trả-500-thay-vì-400-buổi-40-gặp-khi-chạy)

## 3. Versioning

**Là gì** — Cần version khi có **breaking change**: đổi tên / xóa field, đổi kiểu, đổi hình dạng response, đổi ngữ nghĩa. Thêm field / endpoint mới **không** cần version mới (client phải bỏ qua field lạ).

| Cách | Ví dụ | Ưu | Nhược |
|---|---|---|---|
| URL segment | `/api/v2/events/7` | Rõ, dễ test, cache / log theo URL | URL đổi giữa các version |
| Query string | `/api/events/7?api-version=2.0` | URL resource giữ nguyên | Dễ quên, lẫn với filter |
| Header | `X-Api-Version: 2.0` | URL sạch | Khó thử trên trình duyệt, cache phải `Vary` theo header |
| Media type | `Accept: application/vnd.tickethub.v2+json` | Đúng lý thuyết REST | Phức tạp nhất |

Phổ biến nhất: **URL segment**.

**Ví dụ** (RestLab, đã thử)

| Gửi | Kết quả |
|---|---|
| `/api/v1/events/7` | 200, body v1, header `api-deprecated-versions: 1.0` |
| `/api/v3/events/7` (không tồn tại) | **404** — version trong URL là một phần của route |
| `?api-version=1.0` + `X-Api-Version: 2.0` | **400** `AmbiguousApiVersion` |
| Không gửi version (có `AssumeDefaultVersionWhenUnspecified`) | Chạy với `1.0`; mọi response có `api-supported-versions: 1.0, 2.0` |

**Lưu ý**
- `AssumeDefaultVersionWhenUnspecified = true` → analyzer **AV0016** cảnh báo: chỉ dành cho API **cũ** chưa từng có version; API mới bắt client nói rõ version.
- Bỏ version cũ: đánh dấu deprecated (header) → thông báo thời hạn → log xem ai còn gọi → tắt.
- TicketHub chưa version (chưa có client ngoài, chưa breaking change — YAGNI); quan trọng là quyết định **trước** khi có client ngoài.

→ README [2.C](README.md#c-versioning-buổi-38), code ở [13](#13-aspversioning-restlab)

## 4. Idempotency-Key

**Là gì** — `POST` → response bị mất → client **không biết** server đã tạo chưa → gửi lại → 2 đơn / trừ tiền 2 lần. Client gửi kèm `Idempotency-Key` (UUID), gửi lại **cùng key** khi retry; server nhớ kết quả theo key và trả lại thay vì chạy lần nữa (theo bản nháp IETF và cách Stripe làm).

**Sơ đồ**

```mermaid
sequenceDiagram
    participant C as Client
    participant A as API
    participant S as Kho key
    C->>A: POST + Idempotency-Key k1
    A->>S: k1 chưa có, ghi processing
    A->>A: chạy nghiệp vụ
    A->>S: lưu status + Location + body + fingerprint
    A-->>C: response bị mất
    C->>A: POST + Idempotency-Key k1
    A->>S: k1 đã xong, fingerprint khớp
    A-->>C: 201 y hệt + Idempotent-Replayed true
```

**Quy tắc**

| Tình huống | Trả |
|---|---|
| Lần đầu | Ghi `processing` → chạy → lưu status + `Location` + body (TTL ~24 giờ) |
| Gửi lại, đã xong, body giống | Response **y hệt** (kể cả casing JSON) + `Idempotent-Replayed: true` |
| Gửi lại khi lần đầu **đang chạy** | **409** — client đợi rồi thử lại |
| Cùng key, **body khác** (fingerprint = SHA-256 của request) | **422** |
| Lần đầu lỗi | Xóa key → cho gửi lại |

- Key do **client** sinh; phạm vi theo **người gọi**: `idempotency:{sub}:{key}` — hai người trùng key không đụng nhau.

**Lưu ở đâu**

| Kho | Ưu | Nhược | Dùng cho |
|---|---|---|---|
| Redis / `IDistributedCache` | Nhanh, tự hết hạn | `IDistributedCache` không có "ghi nếu chưa có" → khe hở khi 2 request đúng cùng lúc (Redis `SET NX` / `When.NotExists` đóng được); mất key khi eviction | Tạo sự kiện (TicketHub) |
| **Database cùng transaction** + `UNIQUE (sub, key)` | Ghi đơn và ghi key cùng thành / cùng bại; `UNIQUE` chặn tuyệt đối request đồng thời | Chậm hơn, tự dọn key hết hạn | Đặt vé, thanh toán |

**Ví dụ** (TicketHub, đã thử)
- Gửi `thu-38` hai lần → lần 2 **201**, cùng `Location`, cùng `id`, `Idempotent-Replayed: true`; **không** tạo sự kiện thứ hai.
- Cùng key, đổi `title`: không fingerprint → nhận **201 của request cũ** (client tưởng đã tạo mới); có fingerprint → **422**.
- Hai request cùng key song song → request sau **409**, chỉ 1 bản ghi.

→ README [2.D](README.md#d-idempotency-và-idempotency-key-buổi-38), code ở [14](#14-tickethub-idempotencyfilter)

## 5. Danh sách: phân trang, lọc, sắp xếp

**Cú pháp**

```
GET /api/events?page=2&pageSize=20&q=concert&maxPrice=300000&from=2027-01-01&sort=-startsAt
```

| Phần | Quy ước |
|---|---|
| Phân trang | `page` (từ 1) + `pageSize` (mặc định 20, **kẹp** tối đa 50 — không tin client) |
| Lọc | Mỗi điều kiện một tham số rõ nghĩa: `q`, `maxPrice`, `from`, `to`; nhiều tham số = **AND** |
| Sắp xếp | `sort=startsAt` tăng, `sort=-startsAt` giảm; chỉ field trong **whitelist**; giá trị lạ → **400** |

```json
{ "items": [ ... ], "page": 2, "pageSize": 20, "totalCount": 137, "totalPages": 7, "hasNextPage": true }
```

**Sắp xếp ổn định** — nhiều dòng trùng giá trị sort (lab: mỗi giờ 20 sự kiện) → DB không cam kết thứ tự → dòng xuất hiện ở hai trang hoặc không trang nào. Luôn thêm **cột phụ duy nhất** (`ThenBy(e => e.Id)`) và index khớp `(starts_at, id)`.

**Whitelist** — không ghép thẳng `sort` của client vào truy vấn (dynamic LINQ / SQL): sắp theo cột không index (chậm), cột nhạy cảm, lỗi runtime. Giá trị lạ → **400**, không âm thầm dùng mặc định (`?sort=abc` với `default` → 200 theo ngày, client tưởng đã sắp theo ý mình).

**Lọc an toàn** — giá trị đi qua tham số (EF tự tham số hóa) → không SQL injection, nhưng vẫn có **wildcard injection** với `LIKE` / `ILIKE`:

| `q` client gửi | Không escape | Có escape (`\%`, `\_`, `\\`) |
|---|---|---|
| `%` | `ILIKE '%%%'` → khớp **tất cả** (đã thử) | Chỉ tiêu đề chứa ký tự `%` |
| `a_c` | Khớp cả "abc" | Chỉ "a_c" |

**`COUNT` và cache**
- `totalCount` = thêm một câu `COUNT(*)` cùng điều kiện lọc ở **mỗi** request (lab: 17,7 ms trên 200.000 dòng, `Seq Scan`). Thay thế: bỏ tổng, lấy `Take(pageSize + 1)` để tính `hasNextPage`; đếm ước lượng; cache số đếm.
- Cache danh sách chỉ hợp với tổ hợp tham số **ít, hay gặp**; có `q` / `maxPrice` / `sort` → đi thẳng DB (mỗi tổ hợp một key rác).

**Lưu ý**
- `ILIKE '%x%'` không dùng B-tree → bảng lớn dùng `pg_trgm` / full-text. `LIKE 'x%'` trên DB collation không phải `C` cần index `text_pattern_ops`.
- Kẹp mọi giới hạn: `pageSize ≤ 50` (đã thử `?pageSize=1000` → 50), độ dài `q`, khoảng ngày.
- Link trang có thể đặt ở header `Link: <...?page=3>; rel="next"`; TicketHub để trong body cho đơn giản.

→ README [2.F](README.md#f-hình-dạng-request-và-response-buổi-39), [2.H](README.md#h-sắp-xếp-ổn-định-và-whitelist-buổi-39), [2.I](README.md#i-lọc-an-toàn-buổi-39), [2.J](README.md#j-count-và-cache-buổi-39)

## 6. Offset và keyset pagination

**Là gì**
- **Offset**: `OFFSET n LIMIT k` — client gửi số trang; DB đọc rồi **bỏ** n dòng.
- **Keyset / cursor**: `WHERE (starts_at, id) > (<dòng cuối trang trước>) LIMIT k` — con trỏ = giá trị sắp xếp **+ id** của dòng cuối, nhảy thẳng vào index.

```sql
-- Offset
SELECT * FROM events ORDER BY starts_at, id LIMIT 20 OFFSET 190000;
-- Keyset
SELECT * FROM events
WHERE (starts_at, id) > ('2028-01-31 20:00+00', '01a1...')
ORDER BY starts_at, id LIMIT 20;
```

**Ví dụ** (đo thật, 200.000 dòng, index `(starts_at, id)`)

| Truy vấn | Thời gian |
|---|---|
| `OFFSET 0` | 0,19 ms |
| `OFFSET 190000` | **37 ms** — `Index Scan ... rows=190020` (lần đo khác trong README: 0,32 → 58 ms) |
| Keyset ở cùng vị trí | **0,23 ms** — `Index Cond: ROW(starts_at, id) > ROW(...)` |
| `count(*)` toàn bảng | 17,7 ms — `Seq Scan` |

**Trôi trang** (đã thử) — đọc trang 1 (A, B, C) → có người chèn Z lên đầu → trang 2 bằng `OFFSET 3` ra **C**, D, E: C lặp lại. Xóa thì ngược lại: một dòng bị bỏ sót. Keyset (`> C`) bắt đầu đúng từ D.

| | Offset | Keyset |
|---|---|---|
| Nhảy tới trang bất kỳ | có | không — chỉ trang kế / trước |
| Trang sâu | Chậm dần theo n | Gần như không đổi |
| Dữ liệu thay đổi giữa hai lần đọc | **Trôi trang** (lặp / sót) | Không trôi |
| `totalCount` | Thường có | Thường bỏ |
| Hợp với | Danh sách có số trang, dữ liệu vừa (TicketHub) | Feed cuộn mãi, lịch sử giao dịch, export, đồng bộ |

**Lưu ý** — Con trỏ trả cho client nên là chuỗi mờ (Base64 của `(StartsAt, Id)`), client không cần hiểu nội dung. Keyset cần index khớp đúng thứ tự sắp xếp.

→ README [2.G](README.md#g-offset-và-keyset-pagination-buổi-39), [3.C](README.md#c-offset-vs-keyset--lab39setupsql-buổi-39)

## 7. OpenAPI, Swagger, Swashbuckle

**Là gì**

| Tên | Là gì |
|---|---|
| **OpenAPI** | Chuẩn mô tả REST API bằng JSON / YAML (path, method, tham số, schema, status, bảo mật) — 3.0, 3.1 |
| **Swagger** | Tên cũ của chuẩn (tới 2.0) + bộ công cụ: Swagger UI, Editor, Codegen |
| **Swashbuckle** | Thư viện .NET sinh tài liệu + gói Swagger UI; từ .NET 9 **không còn** trong template — TicketHub chỉ dùng gói `Swashbuckle.AspNetCore.SwaggerUI` |
| **`Microsoft.AspNetCore.OpenApi`** | Bộ sinh có sẵn của Microsoft từ .NET 9; .NET 10 sinh **OpenAPI 3.1** |
| **Scalar**, Redoc | Giao diện khác đọc cùng file OpenAPI |

**Sơ đồ**

```mermaid
flowchart LR
    E["Endpoint + metadata + comment XML"] --> G["AddOpenApi sinh tài liệu"]
    G --> T["Transformer sửa tài liệu"]
    T --> J["/openapi/v1.json"]
    J --> U["Swagger UI / Scalar"]
    J --> C["Sinh client: NSwag, Kiota, openapi-generator"]
```

**Tài liệu lấy thông tin từ đâu**
- Route + tham số (`{id:guid}` → `format: uuid`), kiểu request body.
- **Kiểu trả về**: `Results<Ok<EventDto>, NotFound>` → tự có 200 (kèm schema) + 404; `Results.Ok(...)` (`IResult` chung) → .NET không biết bên trong → phải `.Produces<T>()`.
- Metadata: `WithName` (→ `operationId`), `WithSummary`, `WithDescription`, `WithTags`, `Produces<T>`, `ProducesProblem`, `ProducesValidationProblem`.
- Comment XML (`<summary>`, `<param>`, `<example>`) — project phải bật `GenerateDocumentationFile`.

**Tài liệu tốt cần gì**
- Mỗi endpoint: `summary` ngắn, `description` nói **quy tắc** (ai gọi được, khi nào 404 / 409).
- **Mọi** status có thể trả, kể cả lỗi (400 ValidationProblem, 401, 403, 404, 409, 422).
- Schema có mô tả field và ví dụ thật (không "string", "0").
- `operationId` ổn định — client sinh tự động dựa vào nó.
- Security scheme đúng, endpoint cần token được đánh dấu.
- Sinh từ code, không viết tay; chỉ mở ở môi trường phù hợp.

**Lưu ý** — Một file OpenAPI dùng cho: giao diện thử API, sinh client (TypeScript / C#), contract test, import vào API gateway / Postman. Tài liệu công khai ở production là bản đồ cho kẻ tấn công.

→ README [2.K](README.md#k-openapi-swagger-swashbuckle--tên-nào-là-gì-buổi-40), [2.L](README.md#l-bộ-sinh-openapi-của-net-10-buổi-40), [2.O](README.md#o-tài-liệu-tốt-cần-gì-buổi-40), code ở [16](#16-openapi-trong-net-10)

## 8. HttpClient và IHttpClientFactory

**Là gì** — `HttpClient` giữ một **connection pool** gắn với `HttpMessageHandler` (`SocketsHttpHandler`). Tạo / hủy client mỗi request thì mất pool; giữ một client mãi thì không thấy DNS đổi.

| Cách dùng | Vấn đề / ưu |
|---|---|
| `using var client = new HttpClient()` mỗi request | Mỗi lần mở TCP mới; socket đóng còn `TIME_WAIT` vài phút → tải cao **cạn socket** |
| `static HttpClient` dùng mãi (không cấu hình) | Kết nối giữ lâu → **không thấy DNS đổi** (deploy, failover, pod đổi IP) |
| `static` / singleton `HttpClient` + `PooledConnectionLifetime` | Microsoft khuyến nghị khi không cần factory: giải quyết cả hai vấn đề |
| **`IHttpClientFactory`** | Gom và tái dùng `HttpMessageHandler` theo vòng đời (mặc định **2 phút**) → giữ kết nối + làm mới DNS; cấu hình tập trung; gắn chuỗi handler (log, resilience, auth) |

```csharp
static readonly HttpClient Client = new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(2) });
```

**Named và typed client**

```csharp
// Named — lấy bằng tên chuỗi
services.AddHttpClient("gw", c => c.BaseAddress = new Uri("http://localhost:5118"));
var client = factory.CreateClient("gw");

// Typed — class nhận HttpClient, tiêm interface vào nơi dùng
services.AddHttpClient<IPaymentGateway, HttpPaymentGateway>(c => c.BaseAddress = options.BaseUrl);
public class HttpPaymentGateway(HttpClient httpClient) : IPaymentGateway { ... }
```

| | Named | Typed |
|---|---|---|
| Lấy ra | `factory.CreateClient("gw")` | Tiêm `IPaymentGateway` |
| Kiểu | Chuỗi — gõ sai không lỗi biên dịch | Kiểu mạnh, gói URL / header / JSON trong 1 class |
| Lifetime | Client tạo ra là ngắn hạn | **Transient** — đừng tiêm vào Singleton (captive dependency) |

**Sơ đồ** — chuỗi `DelegatingHandler` trước khi ra mạng

```mermaid
flowchart LR
    A["HttpPaymentGateway"] --> B["Handler resilience: timeout, retry, circuit breaker"]
    B --> C["Handler log của HttpClient"]
    C --> D["SocketsHttpHandler: kết nối TCP"]
    D --> E["Cổng thanh toán"]
```

**Lưu ý**
- Handler tự viết (gắn token, correlation id): kế thừa `DelegatingHandler`, đăng ký `AddTransient<T>()` rồi `.AddHttpMessageHandler<T>()`.
- `HttpClient.Timeout` mặc định **100 giây**, nằm ngoài mọi handler — đặt timeout của pipeline resilience nhỏ hơn.
- Ứng dụng cần cookie: handler được dùng chung trong pool → `CookieContainer` bị chia sẻ, và mất khi handler hết vòng đời; Microsoft khuyên tránh factory cho trường hợp này.

→ README [2.P](README.md#p-httpclient-và-ihttpclientfactory-buổi-41)

## 9. Lỗi tạm thời và chiến lược resilience

**Là gì** — **Lỗi tạm thời** (transient fault): mất mạng chốc lát, server đang deploy, quá tải — gọi lại sau một lúc có thể thành công. Mã thường gặp: **408, 429, 5xx**, `HttpRequestException`, timeout. **Không** retry 400 / 401 / 403 / 404 / 422 — gọi lại vẫn sai.

| Chiến lược | Giải quyết | Tham số chính |
|---|---|---|
| **Retry** | Lỗi chốc lát | Số lần, trễ gốc, **exponential backoff** (0,5 → 1 → 2 s), **jitter** |
| **Timeout** | Chờ vô hạn giữ thread / kết nối / người dùng | **Mỗi lần thử** + **tổng** |
| **Circuit breaker** | Bên kia đang sập: fail nhanh, không đè thêm | Tỉ lệ lỗi, throughput tối thiểu, cửa sổ lấy mẫu, thời gian ngắt |
| Rate limiter | Giới hạn request đồng thời gửi đi | Số permit, hàng đợi |
| Hedging | Request đầu chậm → gửi thêm bản song song, lấy cái về trước | Độ trễ trước khi gửi bản kế |
| Fallback | Lỗi → giá trị thay thế (cache cũ, mặc định) | Hàm thay thế |

**Lưu ý**
- **Backoff**: bên kia lỗi thường vì quá tải → retry dồn dập chỉ đè thêm.
- **Jitter**: 1.000 client cùng lỗi ở giây 0 → không jitter thì cùng retry ở giây 0,5, 1,5... (**thundering herd**). Đo thật: `fail` lý thuyết chờ 0,5 + 1 + 2 = 3,5 s, thực tế 2,0–2,5 s vì jitter.
- Retry nhân tải: 1.000 client × 4 lần thử = 4.000 request vào bên đang yếu ("retry storm") → jitter + circuit breaker.

→ README [2.Q](README.md#q-lỗi-tạm-thời-và-các-chiến-lược-resilience-buổi-41)

## 10. Circuit breaker

**Là gì** — Lỗi nhiều (tỉ lệ lỗi vượt ngưỡng trong cửa sổ, đủ số request tối thiểu) → **ngắt mạch** một thời gian, trả lỗi ngay không gọi mạng → bên kia có thời gian hồi phục, mình fail nhanh.

**Sơ đồ**

```mermaid
stateDiagram-v2
    [*] --> Closed
    Closed --> Open: tỉ lệ lỗi vượt ngưỡng
    Open --> HalfOpen: hết thời gian ngắt
    HalfOpen --> Closed: request thử thành công
    HalfOpen --> Open: request thử lỗi
```

- **Closed**: gọi bình thường, đếm lỗi.
- **Open**: ném `BrokenCircuitException` **ngay** (không gọi mạng; đo thật ~0,002 s).
- **Half-Open**: cho request thử; ổn thì đóng lại.

**Ví dụ** (TicketHub, breaker `MinimumThroughput = 5`, `FailureRatio = 0.5`, ngắt 15 s; cổng `fail`)
- Lần gọi 1 = 4 lần thử lỗi (< 5) → **502**.
- Lần gọi 2: lần thử thứ 5 → mạch **mở**, retry kế tiếp nhận `BrokenCircuitException` → **503** (0,27 s).
- Lần gọi 3, 4 → **503** trong 0,002 s, cổng không nhận thêm request.

**Lưu ý**
- Breaker đếm **lần thử** (nằm trong retry), không đếm lần gọi.
- Trạng thái mạch **dùng chung cho cả client** (cả pipeline `payment-gateway`), không theo request: đo thật — chạy `flaky` rồi `throttle` trong cùng process = 3 lỗi / 5 lần thử = 60% → mạch mở, `throttle` trả 503 thay vì 200. Lỗi của một nhóm request (một merchant) chặn được **mọi** request qua cùng client. Cần tách theo host: `SelectPipelineByAuthority()`.

→ README [2.Q](README.md#q-lỗi-tạm-thời-và-các-chiến-lược-resilience-buổi-41), [3.F](README.md#f-gọi-cổng-thanh-toán-với-resilience--fakegateway--tickethub-buổi-41)

## 11. Retry an toàn và timeout không rõ kết quả

**Là gì** — `AddStandardResilienceHandler` **retry mọi HTTP method, kể cả `POST`** (đã thử: POST lỗi 503 được gửi lại). POST trừ tiền không có chống trùng → **trừ tiền nhiều lần**.

| Cách | Làm | Đo thật |
|---|---|---|
| Tắt retry cho method không safe | `o.Retry.DisableForUnsafeHttpMethods()` (tắt cho POST, PATCH, PUT, DELETE, CONNECT) hoặc `o.Retry.DisableFor(HttpMethod.Post)` | POST lỗi trả ngay, không retry |
| Giữ retry, gửi `Idempotency-Key` | Sinh key **một lần trước pipeline** → mọi lần retry cùng key | `flaky`: cổng nhận 3 request, trừ tiền 1 lần |

**Sơ đồ**

```mermaid
sequenceDiagram
    participant U as Người dùng
    participant T as TicketHub
    participant G as Cổng thanh toán
    U->>T: Thanh toán, key k1
    T->>G: POST charges, key k1
    G-->>T: 503
    T->>G: retry, key k1
    G->>G: trừ tiền 1 lần cho k1
    G-->>T: 200
    T->>G: nếu retry nữa, key k1
    G-->>T: trả lại kết quả cũ, không trừ thêm
    T-->>U: 200
```

**Client timeout ≠ server dừng** — đo thật: cổng `slow` (15 s), TicketHub trả **504** ở 14,7 s, cổng **vẫn trừ tiền** sau đó. Kết quả là **chưa biết**:

| Sai | Đúng |
|---|---|
| Coi là thất bại, hủy, cho thanh toán lại bằng key mới → trừ 2 lần | Đánh dấu `Pending` / `Unknown`; gửi lại **cùng key** hoặc hỏi trạng thái theo key; chờ webhook; job đối soát (reconciliation) chốt kết quả |

**Lưu ý** — Key sinh ở server mỗi lần gọi endpoint → an toàn **trong** một lần gọi, nhưng người dùng bấm 2 lần = 2 key = trừ 2 lần (đo thật: `flaky` không key × 2 → trừ **2** lần). Chống bấm 2 lần thì **client** sinh key và gửi lại.

→ README [2.S](README.md#s-retry-an-toàn-buổi-41)

## 12. REST, GraphQL, gRPC

| | REST | GraphQL | gRPC |
|---|---|---|---|
| Ý tưởng | Resource + HTTP method | Client gửi **truy vấn** chọn đúng field cần | Gọi **hàm** từ xa theo hợp đồng |
| Giao thức / định dạng | HTTP/1.1, 2 · JSON | Thường HTTP POST một endpoint `/graphql` · JSON | **HTTP/2** · **Protocol Buffers** (nhị phân) |
| Hợp đồng | OpenAPI (tùy chọn) | **Schema** bắt buộc, có kiểu | `.proto` bắt buộc, sinh code client / server |
| Lấy dữ liệu | Có thể thừa (over-fetching) / phải gọi nhiều lần (under-fetching) | Một request đúng field, kể cả lồng nhau | Đúng message định nghĩa |
| Streaming | Hạn chế (SSE, WebSocket riêng) | Subscription | Có sẵn: unary, server / client / hai chiều streaming |
| Cache HTTP | **Dễ** (GET + URL) | Khó (mọi thứ là POST) | Khó |
| Trình duyệt gọi trực tiếp | có | có | không — cần gRPC-Web / proxy |
| Hiệu năng | Tốt | Phụ thuộc truy vấn; nguy cơ truy vấn nặng, N+1 ở resolver | Tốt nhất — nhị phân nhỏ, HTTP/2 ghép kênh |
| Hợp với | API công khai, CRUD, web / mobile | Nhiều màn hình / client cần dữ liệu khác nhau, BFF | Service ↔ service nội bộ, độ trễ thấp, streaming |
| .NET | ASP.NET Core | Hot Chocolate | `Grpc.AspNetCore`, `Grpc.Net.Client` |

**Ví dụ** — "Lấy tên sự kiện 7 và giá các hạng vé":

```http
GET /api/events/7
GET /api/events/7/ticket-types
```

```graphql
query {
  event(id: 7) {
    title
    ticketTypes { name price }
  }
}
```

```protobuf
service EventService {
  rpc GetEvent (GetEventRequest) returns (EventReply);
}
message GetEventRequest { string id = 1; }
message EventReply {
  string title = 1;
  repeated TicketType ticket_types = 2;
}
message TicketType { string name = 1; double price = 2; }
```

**Sơ đồ** — chọn cho TicketHub

```mermaid
flowchart TD
    A["Ai gọi?"] --> B{"Trình duyệt / app / bên thứ ba?"}
    B -- "Có" --> R["REST"]
    B -- "Không, service nội bộ" --> C{"Cần kết quả ngay?"}
    C -- "Có" --> G["gRPC"]
    C -- "Không" --> M["Message broker + Outbox"]
    R --> D{"Nhiều màn hình cần dữ liệu khác nhau?"}
    D -- "Có" --> Q["Cân nhắc GraphQL / BFF"]
```

**Lưu ý** — Bây giờ (modular monolith): REST ra ngoài, module gọi nhau **trong process** (interface / MediatR). Khi tách microservice: gọi đồng bộ nội bộ → gRPC; phát sự kiện → message broker (Outbox, #68). Chưa cần GraphQL.

→ README [2.T](README.md#t-rest-graphql-grpc--note-kết-quả-của-buổi-buổi-41)

---

## 13. Asp.Versioning (RestLab)

```csharp
builder.Services.AddApiVersioning(o =>
{
    o.DefaultApiVersion = new ApiVersion(1, 0);
    o.AssumeDefaultVersionWhenUnspecified = true;   // AV0016: chỉ cho API cũ chưa từng có version
    o.ReportApiVersions = true;                     // header api-supported-versions / api-deprecated-versions
    o.ApiVersionReader = ApiVersionReader.Combine(
        new UrlSegmentApiVersionReader(),
        new QueryStringApiVersionReader("api-version"),
        new HeaderApiVersionReader("X-Api-Version"));
});

var events = app.NewVersionedApi("Events");
var v1 = events.MapGroup("/api/v{version:apiVersion}/events").HasDeprecatedApiVersion(1.0);
var v2 = events.MapGroup("/api/v{version:apiVersion}/events").HasApiVersion(2.0);
v1.MapGet("/{id:int}", (int id) => new { id, name = "Concert" });
v2.MapGet("/{id:int}", (int id) => new { id, title = "Concert", venue = "Hà Nội" });
```

```
dotnet run --project src/17_ApiClients/RestLab     # cổng 5117, request mẫu trong RestLab.http
```

Kết quả đo: xem bảng ở [3](#3-versioning).

→ README [3.A](README.md#a-versioning--restlab-claude-viết-sẵn-buổi-38)

## 14. TicketHub: IdempotencyFilter

```csharp
public class IdempotencyFilter<TRequest>(IDistributedCache cache) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        var key = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
        if (key is null) return await next(context);                  // không gửi key → chạy bình thường

        var cacheKey = $"idempotency:{http.User.GetSub()}:{key}";
        var fingerprint = Fingerprint(context.Arguments.OfType<TRequest>().Single());   // SHA-256

        var stored = await cache.GetStringAsync(cacheKey);
        if (stored is not null) return Replay(stored, fingerprint);     // 409 / 422 / trả lại y hệt

        await cache.SetStringAsync(cacheKey, Processing(fingerprint), Ttl);
        var result = await next(context);
        await Store(cacheKey, fingerprint, result);                     // status + Location + body (JsonSerializerOptions.Web)
        return result;
    }
}

organizer.MapPost("/", CreateEvent).AddEndpointFilter<IdempotencyFilter<CreateEventRequest>>();
```

- Lần đầu lỗi → `cache.RemoveAsync(cacheKey)` để client gửi lại được.
- Xem key trong Redis: `docker exec tickethub-redis redis-cli --scan --pattern "tickethub:idempotency:*"` → `HGETALL <key>`.

→ README [3.B](README.md#b-idempotency-key-cho-endpoint-tạo-sự-kiện--tickethub-buổi-38)

## 15. TicketHub: lọc, sắp xếp, keyset trong EF Core

**Metadata trang**

```csharp
public record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => (TotalCount + PageSize - 1) / PageSize;    // property → được serialize
    public bool HasNextPage => Page < TotalPages;
}
```

**Sắp xếp: whitelist + ổn định**

```csharp
public static class EventListSort
{
    public static readonly string[] Allowed = ["startsAt", "-startsAt", "price", "-price", "title"];
    public static bool IsValid(string? sort) => sort is null || Allowed.Contains(sort);
}

var sorted = sort switch
{
    "-startsAt" => query.OrderByDescending(e => e.StartsAt),
    "price" => query.OrderBy(e => e.TicketTypes.Min(t => t.Price)),
    "-price" => query.OrderByDescending(e => e.TicketTypes.Min(t => t.Price)),
    "title" => query.OrderBy(e => e.Title),
    _ => query.OrderBy(e => e.StartsAt),
};
var page = await sorted.ThenBy(e => e.Id)          // cột phụ duy nhất → thứ tự ổn định
    .Skip((p - 1) * pageSize).Take(pageSize)
    .ToListAsync(ct);

// Endpoint: sort lạ → 400
if (!EventListSort.IsValid(query.Sort))
    return Results.ValidationProblem(new Dictionary<string, string[]> { ["sort"] = [$"Allowed values: {string.Join(", ", EventListSort.Allowed)}"] });
```

**Lọc (có escape)**

```csharp
if (!string.IsNullOrWhiteSpace(q))
    query = query.Where(e => EF.Functions.ILike(e.Title, $"%{Escape(q)}%", "\\"));
if (maxPrice is not null)
    query = query.Where(e => e.TicketTypes.Any(t => t.Price <= maxPrice));

static string Escape(string s) => s.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
```

**Keyset**

```csharp
var page = await db.Events
    .Where(e => e.StartsAt > lastStartsAt || (e.StartsAt == lastStartsAt && e.Id.CompareTo(lastId) > 0))
    .OrderBy(e => e.StartsAt).ThenBy(e => e.Id)
    .Take(pageSize + 1)                           // lấy dư 1 dòng → biết còn trang sau, khỏi COUNT
    .ToListAsync(ct);
var hasNext = page.Count > pageSize;
// cursor = Base64(StartsAt, Id) của dòng cuối — client không cần hiểu
```

**Lab offset / keyset**

```
docker exec tickethub-db psql -U postgres -c "create database lab39"
docker cp src/17_ApiClients/lab39/setup.sql tickethub-db:/tmp/setup39.sql
docker exec tickethub-db psql -U postgres -d lab39 -f /tmp/setup39.sql
docker exec -it tickethub-db psql -U postgres -d lab39      # \timing on, explain analyze ...
docker exec tickethub-db psql -U postgres -c "drop database lab39"   # dọn
```

**Lưu ý** — Lỗi "build qua nhưng chạy sai" gặp khi làm bài: `IsValid` dùng `&&` thay `||` → mọi request 400; `TotalPages = ...` (field) thay `=> ...` → không có trong JSON; `ILike(e.Title, q)` thiếu `%` → chỉ khớp khi bằng đúng; `OrderBy(e => e.TicketTypes)` → EF không dịch được, 500.

→ README [3.C](README.md#c-offset-vs-keyset--lab39setupsql-buổi-39), [3.D](README.md#d-lọc-sắp-xếp-metadata-trang--tickethub-buổi-39)

## 16. OpenAPI trong .NET 10

**Đăng ký**

```csharp
builder.Services.AddOpenApi(o =>
{
    o.AddDocumentTransformer((doc, ctx, ct) => { doc.Info.Title = "TicketHub API"; return Task.CompletedTask; });
    o.AddOperationTransformer<AuthResponsesTransformer>();
});

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();                                                               // /openapi/v1.json
    app.UseSwaggerUI(o => o.SwaggerEndpoint("/openapi/v1.json", "TicketHub v1"));   // /swagger
}
```

```xml
<GenerateDocumentationFile>true</GenerateDocumentationFile>  <!-- MỌI project chứa DTO / endpoint -->
<NoWarn>$(NoWarn);1591</NoWarn>                              <!-- không bắt comment mọi public member -->
```

**Metadata endpoint**

```csharp
group.MapGet("/{id:guid}", GetEvent)
    .WithName("GetEvent")                     // operationId — client sinh tự động dùng
    .WithSummary("Chi tiết sự kiện")
    .WithDescription("Chỉ trả sự kiện đã publish; không có → 404.")
    .Produces<EventDto>()
    .ProducesProblem(StatusCodes.Status404NotFound);

static async Task<Results<Ok<EventDto>, NotFound>> GetEvent(Guid id, IEventQueries q, CancellationToken ct)
    => await q.GetAsync(id, ct) is { } dto ? TypedResults.Ok(dto) : TypedResults.NotFound();
```

| Trả về | Tài liệu |
|---|---|
| `TypedResults.Ok(dto)` / `Results<Ok<T>, NotFound>` | Tự có 200 kèm schema + 404 |
| `Results.Ok(dto)` (`IResult`) | **200 trơn, không schema** → phải `.Produces<T>()` |

**Ví dụ trong schema**

```csharp
/// <summary>Dữ liệu tạo sự kiện nháp.</summary>
public record CreateEventRequest
{
    /// <summary>Tên sự kiện.</summary>
    /// <example>Đêm nhạc Trịnh Công Sơn</example>
    public required string Title { get; init; }
}
```

→ schema có `"description"` và `"examples": ["Đêm nhạc Trịnh Công Sơn"]` (OpenAPI 3.1 dùng mảng `examples`).

**Transformer**

| Loại | Chạy trên | Dùng cho |
|---|---|---|
| `AddDocumentTransformer` | Cả tài liệu | `Info`, security scheme `Bearer` (`Type = Http`, `Scheme = "bearer"`, `BearerFormat = "JWT"`), server |
| `AddOperationTransformer` | Từng endpoint | Có `IAuthorizeData` trong metadata → thêm `security: [{Bearer: []}]` + 401 / 403 |
| `AddSchemaTransformer` | Từng kiểu | Sửa schema / ví dụ cho kiểu không sửa được |

**Ví dụ** (TicketHub, đã thử)

| Thử | Kết quả |
|---|---|
| `Results.Ok(...)` không khai báo | 200 **không schema** |
| `Results<Ok<EventDto>, NotFound>` | 200 (schema `EventDto`) + 404, tự suy ra |
| Record `(string Title, ...)` + `<param>` | Có `description`, **không** có ví dụ — `<example>` chỉ gắn trên property |
| DTO ở project chưa bật `GenerateDocumentationFile` | Comment không lên; bật rồi build lại → có mô tả + `examples` |
| `ASPNETCORE_ENVIRONMENT=Production` | `/swagger` → **404** |

**Lưu ý**
- `[Description("...")]` (`System.ComponentModel`) cũng thành `description`.
- `decimal` hiện `"type": ["number", "string"]` + `pattern`: do JSON web cho đọc số từ chuỗi, không phải lỗi.
- Muốn so khác biệt tài liệu trong PR: sinh file lúc build bằng `Microsoft.Extensions.ApiDescription.Server`.

→ README [2.L](README.md#l-bộ-sinh-openapi-của-net-10-buổi-40), [2.M](README.md#m-transformer--sửa-tài-liệu-sau-khi-net-dựng-buổi-40), [2.N](README.md#n-mô-tả-request--response-có-ví-dụ-buổi-40), [3.E](README.md#e-tài-liệu-openapi--swagger-ui-cho-tickethub-buổi-40)

## 17. Typed client gọi cổng thanh toán

```csharp
public class HttpPaymentGateway(HttpClient httpClient) : IPaymentGateway
{
    public async Task<ChargeResult> ChargeAsync(decimal amount, string reference, string idempotencyKey, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/charges")
        {
            Content = JsonContent.Create(new ChargeRequest(amount, reference))
        };
        request.Headers.Add("Idempotency-Key", idempotencyKey);       // gắn 1 lần → mọi lần retry cùng key

        using var response = await httpClient.SendAsync(request, ct);  // retry / timeout chạy BÊN DƯỚI
        if (!response.IsSuccessStatusCode)
            return new ChargeResult(false, (int)response.StatusCode, null);   // đã hết retry

        var body = await response.Content.ReadFromJsonAsync<ChargeResponse>(ct);
        return new ChargeResult(true, (int)response.StatusCode, body?.ChargeId);
    }
}
```

**FakeGateway** (cổng 5118): `POST /charges` (bắt buộc `Idempotency-Key`), `POST /chaos/{mode}` (`ok`, `fail`, `flaky`, `slow`, `throttle`), `GET /stats` (số request, số lần trừ tiền).

```
dotnet run --project src/17_ApiClients/FakeGateway
```

**Lưu ý** — Quên `HttpMethod.Post` → 405 (không retry) → 502 mọi lúc; luôn truyền `CancellationToken` tới `SendAsync`.

→ README [3.F](README.md#f-gọi-cổng-thanh-toán-với-resilience--fakegateway--tickethub-buổi-41)

## 18. Pipeline resilience Polly v8

**Pipeline chuẩn**

```csharp
services.AddHttpClient<IPaymentGateway, HttpPaymentGateway>(...)
    .AddStandardResilienceHandler(o => o.Retry.DisableForUnsafeHttpMethods());   // tùy chọn: không retry POST
```

Mặc định: xem [19](#19-bảng-mặc-định-và-cấu-hình). Đo thật trên project nháp:

| Cổng | Kết quả |
|---|---|
| 2 lần đầu 503, lần 3 OK | **200** sau ~3 s; cổng nhận 3 request |
| 429 + `Retry-After: 3` | **200** sau ~3,1 s — chờ đúng 3 s |
| Luôn 500 | 4 request (1 + 3 retry), trả **500** (response, không exception) sau ~8,6 s |
| Chậm 15 s | `TimeoutRejectedException` sau **30 s** (3 lần × 10 s chạm timeout tổng); cổng nhận 3 request |

**Pipeline tự cấu hình (TicketHub)** — `Add...` **trước** = nằm **ngoài**.

```csharp
services.AddHttpClient<IPaymentGateway, HttpPaymentGateway>(c => c.BaseAddress = options.BaseUrl)
    .AddResilienceHandler("payment-gateway", pipeline =>
    {
        pipeline.AddTimeout(TimeSpan.FromSeconds(20));                 // tổng — bao mọi lần retry
        pipeline.AddRetry(new HttpRetryStrategyOptions
        {
            MaxRetryAttempts = 3,
            Delay = TimeSpan.FromMilliseconds(500),
            BackoffType = DelayBackoffType.Exponential,
            UseJitter = true
        });
        pipeline.AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions
        {
            MinimumThroughput = 5,
            FailureRatio = 0.5,
            SamplingDuration = TimeSpan.FromSeconds(30),
            BreakDuration = TimeSpan.FromSeconds(15)
        });
        pipeline.AddTimeout(TimeSpan.FromSeconds(3));                  // mỗi lần thử — nằm TRONG retry
    });
```

```mermaid
flowchart LR
    T["Timeout tổng 20 s"] --> R["Retry 3 lần"]
    R --> C["Circuit breaker"]
    C --> A["Timeout mỗi lần 3 s"]
    A --> N["Gọi mạng"]
```

| Đặt sai | Hậu quả |
|---|---|
| Timeout mỗi lần **ngoài** retry | Cắt cả chuỗi retry → retry vô dụng |
| Circuit breaker **ngoài** retry | 4 lần thử chỉ đếm là 1; mạch mở thì retry bên trong không bị chặn |
| Không có timeout tổng | Retry × timeout × `Retry-After` dài → người dùng chờ rất lâu |

**Bắt lỗi ở endpoint**

```csharp
try
{
    var result = await gateway.ChargeAsync(amount, reference, key, ct);
    return result.Succeeded ? Results.Ok(result) : Results.Problem(statusCode: 502);
}
catch (BrokenCircuitException) { return Results.Problem(statusCode: 503); }   // Polly.CircuitBreaker
catch (TimeoutRejectedException) { return Results.Problem(statusCode: 504); } // Polly.Timeout
```

**Ví dụ** — số đo thật TicketHub + FakeGateway (mỗi chế độ một process mới)

| Chế độ cổng | TicketHub | Thời gian | Cổng nhận | Trừ tiền |
|---|---|---|---|---|
| `flaky` (2 lần 503) | 200 | 1,1–1,3 s | 3 | 1 |
| `fail` (luôn 500) | 502 | 2,0–2,5 s | 4 | 0 |
| `throttle` (429, `Retry-After: 3`) | 200 | 3,16 s | 2 | 1 |
| `slow` (15 s) | 504 | 14,7 s | 4 | **1 — sau khi đã 504** |
| `fail`, lần gọi 2 | 503 | 0,27 s | +1 (lần thử thứ 5 → mở mạch) | 0 |
| `fail`, lần gọi 3, 4 | 503 | **0,002 s** | +0 | 0 |
| `flaky` không key × 2 | 200, 200 | ~1 s | 3 + 3 | **2** |

**Lưu ý**
- `HttpRetryStrategyOptions` mặc định đã xử lý 5xx / 408 / 429 / `HttpRequestException` / `TimeoutRejectedException` và đọc `Retry-After` (`throttle`: chờ ~3 s chứ không phải 500 ms).
- Polly ném `TimeoutRejectedException`, **không** phải `TimeoutException` — tự viết `ShouldHandle` thì nhớ xử lý nó.
- Chỉ gắn **một** resilience handler cho một client, không chồng nhiều handler; muốn thay pipeline chuẩn: `.RemoveAllResilienceHandlers()` rồi thêm cái mới.
- Áp cho mọi client: `services.ConfigureHttpClientDefaults(b => b.AddStandardResilienceHandler())`.

→ README [2.R](README.md#r-microsoftextensionshttpresilience-polly-v8-buổi-41), [3.F](README.md#f-gọi-cổng-thanh-toán-với-resilience--fakegateway--tickethub-buổi-41)

---

## 19. Bảng mặc định và cấu hình

**`AddStandardResilienceHandler`** (ngoài → trong)

| # | Chiến lược | Mặc định |
|---|---|---|
| 1 | Rate limiter | 1.000 permit đồng thời, hàng đợi 0 |
| 2 | Timeout tổng | **30 s** |
| 3 | Retry | **3 lần**, exponential, trễ gốc **2 s**, jitter, tôn trọng `Retry-After`; retry **mọi method** |
| 4 | Circuit breaker | Tỉ lệ lỗi **10%**, tối thiểu **100** request, cửa sổ **30 s**, ngắt **5 s** |
| 5 | Timeout mỗi lần thử | **10 s** |

Lỗi được xử lý (retry + breaker): HTTP ≥ 500, 408, 429, `HttpRequestException`, `TimeoutRejectedException`.

**`AddStandardHedgingHandler`** (ngoài → trong)

| # | Chiến lược | Mặc định |
|---|---|---|
| 1 | Timeout tổng | 30 s |
| 2 | Hedging | Tối thiểu 1, tối đa 10 lần thử, trễ 2 s |
| 3 | Rate limiter (theo endpoint) | 1.000 permit, hàng đợi 0 |
| 4 | Circuit breaker (theo endpoint) | 10%, tối thiểu 100, cửa sổ 30 s, ngắt 5 s |
| 5 | Timeout mỗi lần (theo endpoint) | 10 s |

**`HttpClient` / `IHttpClientFactory`**

| Cấu hình | Mặc định | Ghi chú |
|---|---|---|
| `HttpClient.Timeout` | 100 s | Ngoài mọi handler |
| Handler lifetime (`SetHandlerLifetime`) | 2 phút | Hết hạn → handler mới → DNS mới |
| `SocketsHttpHandler.PooledConnectionLifetime` | vô hạn | Đặt (vd. 2 phút) khi dùng `static` client |
| Typed client lifetime | Transient | Không tiêm vào Singleton |

**`Asp.Versioning`**

| Option | Ý nghĩa |
|---|---|
| `DefaultApiVersion` | Version dùng khi không chỉ định (khi bật option dưới) |
| `AssumeDefaultVersionWhenUnspecified` | Không gửi version → coi là mặc định (AV0016: chỉ cho API cũ) |
| `ReportApiVersions` | Thêm header `api-supported-versions`, `api-deprecated-versions` |
| `ApiVersionReader` | Đọc từ URL / query / header; `ApiVersionReader.Combine(...)` |

**OpenAPI (.NET 10)**

| API | Mặc định |
|---|---|
| `AddOpenApi()` | Tài liệu tên `v1`, OpenAPI **3.1** |
| `MapOpenApi()` | `GET /openapi/{documentName}.json` → `/openapi/v1.json` |
| `UseSwaggerUI` | `/swagger` |

## 20. Chọn cái nào

| Câu hỏi | Chọn |
|---|---|
| Lỗi nghiệp vụ trả mã gì? | 400 (TicketHub) / 409 (xung đột trạng thái) / 422 (sai ngữ nghĩa) — **một** quy ước, thống nhất |
| Resource tồn tại nhưng không phải của người gọi? | 404 (không lộ sự tồn tại) |
| Cách version? | URL segment (phổ biến); header khi muốn URL sạch |
| Lưu `Idempotency-Key` ở đâu? | Redis cho tạo thứ thường; **DB cùng transaction** cho đặt vé / thanh toán |
| Offset hay keyset? | Offset: có số trang, dữ liệu vừa; keyset: feed, lịch sử giao dịch, bảng rất lớn |
| Có trả `totalCount`? | Có khi UI cần số trang và bảng nhỏ; không thì `Take(pageSize + 1)` |
| `HttpClient` thế nào? | Có DI → typed client qua factory; không DI → `static` + `PooledConnectionLifetime` |
| Pipeline resilience? | Mặc định `AddStandardResilienceHandler`; cần số khác / thứ tự khác → `AddResilienceHandler`; backend nhiều endpoint, cần độ trễ thấp → hedging |
| Retry POST? | Chỉ khi có `Idempotency-Key` cùng key mọi lần thử; không thì `DisableForUnsafeHttpMethods` |
| Swagger UI hay Scalar? | Cùng đọc `/openapi/v1.json`; TicketHub dùng `Swashbuckle.AspNetCore.SwaggerUI` |
| REST / GraphQL / gRPC? | REST công khai; GraphQL cho nhiều màn hình / BFF; gRPC nội bộ; không cần kết quả ngay → message broker → [12](#12-rest-graphql-grpc) |

## 21. Checklist một REST API tốt

**URL và method**
- [ ] Danh từ số nhiều, chữ thường, gạch nối; hành động ở method
- [ ] `GET` không đổi dữ liệu; `PUT` / `DELETE` idempotent; `POST` quan trọng có `Idempotency-Key`
- [ ] Lọc / sắp xếp / phân trang bằng query, `pageSize` có giới hạn, sort theo whitelist

**Response**
- [ ] Status code đúng ngữ nghĩa; 201 kèm `Location`
- [ ] Lỗi = ProblemDetails, có `traceId`, không stack trace
- [ ] camelCase, ISO 8601 UTC, id là Guid; trả DTO không trả entity

**Tiến hóa**
- [ ] Chiến lược version trước khi có client ngoài; thêm field không phá client; deprecate có thời hạn

**An toàn và vận hành**
- [ ] HTTPS, JWT + phân quyền theo dữ liệu (IDOR)
- [ ] Validate input, giới hạn kích thước, rate limiting (429)
- [ ] Concurrency (`xmin` / ETag + `If-Match`)
- [ ] Log có cấu trúc + correlation id / TraceId (mục 16)
- [ ] OpenAPI đầy đủ, có ví dụ, chỉ mở ở môi trường phù hợp
- [ ] Gọi API ngoài qua `IHttpClientFactory` + resilience, retry POST chỉ khi có idempotency

→ README [2.E](README.md#e-checklist-một-rest-api-tốt--note-kết-quả-của-buổi-buổi-38)

## 22. Bẫy hay gặp

| Triệu chứng | Nguyên nhân | Cách sửa | README |
|---|---|---|---|
| Crawler / prefetch xóa dữ liệu, cache sai | Động từ trong URL, `GET` sửa dữ liệu | Danh từ + method; `GET` luôn safe | [4.A](README.md#a-động-từ-trong-url-sai-method-buổi-38) |
| Client, retry, monitoring không biết là lỗi | Trả 200 kèm `success: false` | Status đúng + ProblemDetails | [4.B](README.md#b-trả-200-cho-mọi-thứ-buổi-38) |
| App bản cũ hỏng ngay khi deploy | Breaking change không version | Thêm field thay vì đổi; version mới | [4.C](README.md#c-breaking-change-không-version-buổi-38) |
| Lần retry parse lỗi, thiếu `Location` | Replay chỉ lưu body / casing khác | Lưu đủ status + header + body, `JsonSerializerOptions.Web` | [4.D](README.md#d-idempotency-chỉ-trả-lại-một-phần-buổi-38) |
| Nhận nhầm response của request khác | Key không fingerprint / không theo người gọi | SHA-256 request → 422; key `{sub}:{key}` | [4.E](README.md#e-idempotency-key-không-có-fingerprint--không-theo-người-gọi-buổi-38) |
| Dòng lặp / mất khi lật trang | Sắp xếp không có cột phụ duy nhất | `ThenBy(Id)`, index `(cột, id)` | [4.F](README.md#f-sắp-xếp-không-có-cột-phụ-duy-nhất-buổi-39) |
| Trang sâu chậm (37 ms ở 190.000), trôi trang | Offset cho feed lớn | Keyset | [4.G](README.md#g-offset-cho-trang-rất-sâu--feed-lớn-buổi-39) |
| Query chậm, lộ cột nhạy cảm, lỗi runtime | Sort / filter động theo tên cột client gửi | Whitelist + `switch`, giá trị lạ → 400 | [4.H](README.md#h-sắp-xếp--lọc-động-theo-tên-cột-từ-client-buổi-39) |
| `q=%` khớp mọi thứ | `ILIKE` không escape | Escape `\`, `%`, `_`; giới hạn độ dài `q` | [4.I](README.md#i-ilike-không-escape-buổi-39) |
| Cache gần như không trúng, Redis đầy rác | Cache mọi tổ hợp tham số | Chỉ cache truy vấn mặc định | [4.J](README.md#j-cache-mọi-tổ-hợp-tham-số-buổi-39) |
| Mọi request 400 / field thiếu trong JSON / 500 lúc chạy | `&&` thay `\|\|`, field thay property, thiếu `%`, `OrderBy(collection)` | Gọi thử từng tham số, đọc JSON thật | [4.K](README.md#k-lỗi-build-qua-nhưng-chạy-sai-khi-viết-lọc--sắp-xếp-buổi-39-gặp-khi-làm-bài) |
| Tài liệu 200 không schema, client sinh ra `object` | `Results.Ok(...)` không khai báo | `TypedResults` + `Results<...>` hoặc `.Produces<T>()` | [4.L](README.md#l-trả-resultsok-mà-không-khai-báo-response-buổi-40) |
| Viết `///` đầy đủ mà tài liệu trống | Project chứa DTO chưa bật `GenerateDocumentationFile` | Bật ở mọi project; `NoWarn 1591` | [4.M](README.md#m-comment-xml-không-lên-tài-liệu-buổi-40) |
| Lộ toàn bộ endpoint | Mở `/swagger` ở production | Chỉ Development hoặc sau xác thực | [4.N](README.md#n-mở-tài-liệu-ở-production-không-bảo-vệ-buổi-40) |
| Client làm theo tài liệu sai | Tài liệu viết tay lệch code | Sinh từ code, review như code | [4.O](README.md#o-tài-liệu-viết-tay-lệch-với-code-buổi-40) |
| Body sai trả 500 + log `Error` | `BadHttpRequestException` không được map | Map trong `IExceptionHandler` → 400 | [4.P](README.md#p-body-sai-trả-500-thay-vì-400-buổi-40-gặp-khi-chạy) |
| Cạn socket / không thấy DNS đổi | `new HttpClient()` mỗi lần / `static` mãi | `IHttpClientFactory` hoặc `PooledConnectionLifetime` | [4.Q](README.md#q-new-httpclient-mỗi-lần--static-httpclient-mãi-mãi-buổi-41) |
| Mất DNS mới dù dùng factory | Typed client tiêm vào Singleton | Dùng trong scoped / transient | [4.Q](README.md#q-new-httpclient-mỗi-lần--static-httpclient-mãi-mãi-buổi-41) |
| Trừ tiền nhiều lần; retry 400 / 404 vô ích | Retry mọi thứ, pipeline chuẩn retry cả POST | Chỉ lỗi tạm thời; POST → `DisableForUnsafeHttpMethods` hoặc cùng key | [4.R](README.md#r-retry-mọi-thứ-buổi-41) |
| Bên kia càng sập khi retry | Không backoff / jitter / breaker | Exponential + jitter + circuit breaker | [4.S](README.md#s-retry-không-backoff--không-jitter-không-circuit-breaker-buổi-41) |
| Retry vô dụng / request treo rất lâu | Sai thứ tự timeout / thiếu timeout tổng | Tổng ngoài cùng, mỗi lần trong cùng | [4.T](README.md#t-đặt-sai-thứ-tự-timeout-buổi-41) |
| Trừ tiền 2 lần sau khi báo timeout | Tưởng client timeout là server đã hủy | `Pending` + cùng key + đối soát | [4.U](README.md#u-tưởng-client-timeout-là-server-đã-hủy-buổi-41) |
| Một nhóm request lỗi làm mọi request 503 | Mạch dùng chung cả client | Tách client / `SelectPipelineByAuthority()` | [3.F](README.md#f-gọi-cổng-thanh-toán-với-resilience--fakegateway--tickethub-buổi-41) |
| 502 mọi lúc; request hủy vẫn chạy tiếp | Quên `HttpMethod.Post` (405); không truyền `CancellationToken` | Kiểm tra method; truyền `ct` tới `SendAsync` | — |

## 23. Câu hỏi phỏng vấn

1. **Thiết kế URL REST đúng thế nào?** Danh từ số nhiều, chữ thường, gạch nối; hành động ở method (`POST /api/events`, `DELETE /api/events/7`); lọc / sắp xếp / phân trang bằng query; hành động không phải CRUD → `POST /api/organizer/events/{id}/publish`. → [1](#1-rest-resource-url-method)
2. **Safe và idempotent khác nhau thế nào?** Safe = không đổi dữ liệu (`GET`, `HEAD`, `OPTIONS`). Idempotent = N lần như 1 lần về trạng thái server: thêm `PUT`, `DELETE` (lần 2 trả 404 vẫn idempotent). `POST`, `PATCH` không theo chuẩn. → [1](#1-rest-resource-url-method)
3. **401 và 403? Khi nào 404 thay 403?** 401 chưa xác thực, 403 đã xác thực nhưng thiếu quyền. Resource không thuộc người gọi → 404 để không lộ sự tồn tại (IDOR). → [2](#2-status-code-và-problemdetails)
4. **400, 409, 422 khác gì?** 400 sai cú pháp / validation; 409 xung đột trạng thái (concurrency, trùng, key đang chạy); 422 đúng cú pháp sai ngữ nghĩa (cùng key khác body). Lỗi trả ProblemDetails (RFC 9457). → [2](#2-status-code-và-problemdetails)
5. **Khi nào cần version API, có những cách nào?** Khi breaking change; thêm field không cần. URL segment (phổ biến), query, header, media type. Bỏ version cũ: deprecated → báo hạn → log ai còn gọi → tắt. → [3](#3-versioning)
6. **POST thanh toán mất response, client gửi lại — làm sao không trừ 2 lần?** `Idempotency-Key` client sinh; server lưu theo `{sub}:{key}`: đã xong → trả y hệt; đang chạy → 409; body khác → 422; lần đầu lỗi → xóa key. Thanh toán lưu key trong DB cùng transaction + `UNIQUE`. → [4](#4-idempotency-key)
7. **Offset và keyset pagination?** Offset nhảy trang tùy ý nhưng trang sâu chậm (lab: 0,19 → 37 ms ở 190.000) và trôi trang; keyset `WHERE (starts_at, id) > (...)` gần như không đổi (0,23 ms), không trôi, chỉ trang kế / trước. → [6](#6-offset-và-keyset-pagination)
8. **Vì sao phải `ThenBy(e => e.Id)`? Vì sao whitelist, giá trị lạ trả 400?** Giá trị trùng → thứ tự không ổn định → dòng lặp / mất giữa trang. Whitelist: chỉ cột có index, không lộ cột nhạy cảm; 400 tránh lỗi âm thầm. → [5](#5-danh-sách-phân-trang-lọc-sắp-xếp)
9. **`totalCount` có giá gì?** Một `COUNT(*)` mỗi request (lab 17,7 ms / 200.000 dòng). Bỏ khi cuộn vô hạn / bảng lớn: `Take(pageSize + 1)` → `hasNextPage`; hoặc đếm ước lượng / cache. → [5](#5-danh-sách-phân-trang-lọc-sắp-xếp)
10. **OpenAPI, Swagger, Swashbuckle, `Microsoft.AspNetCore.OpenApi`?** Chuẩn mô tả / tên cũ + bộ công cụ / thư viện .NET bên thứ ba (bỏ khỏi template từ .NET 9) / bộ sinh có sẵn (.NET 10 → OpenAPI 3.1). File dùng cho UI, sinh client, contract test, gateway. → [7](#7-openapi-swagger-swashbuckle)
11. **Vì sao `TypedResults` cho tài liệu tốt hơn `Results`?** Kiểu trả về nằm trong chữ ký method → .NET biết mọi status + schema; `Results.Ok` trả `IResult` chung → 200 không schema, phải `.Produces<T>()`. → [16](#16-openapi-trong-net-10)
12. **Làm Swagger UI có nút Authorize?** Document transformer khai scheme `Bearer`; operation transformer tìm `IAuthorizeData` → thêm `security` + 401 / 403. → [16](#16-openapi-trong-net-10)
13. **Vì sao không `new HttpClient()` mỗi request, cũng không `static` mãi?** `new` → cạn socket (`TIME_WAIT`); `static` không cấu hình → DNS cũ. Factory tái dùng handler theo vòng đời 2 phút; hoặc `static` + `PooledConnectionLifetime`. → [8](#8-httpclient-và-ihttpclientfactory)
14. **Named và typed client? Bẫy?** Named lấy bằng chuỗi; typed là class nhận `HttpClient`, tiêm interface, kiểu mạnh. Typed là Transient → tiêm vào Singleton thành captive dependency, mất làm mới DNS. → [8](#8-httpclient-và-ihttpclientfactory)
15. **Lỗi nào nên retry? Backoff, jitter để làm gì?** 408, 429, 5xx, `HttpRequestException`, timeout; không 400 / 401 / 403 / 404 / 422. Backoff không đè bên đang quá tải; jitter tránh thundering herd. → [9](#9-lỗi-tạm-thời-và-chiến-lược-resilience)
16. **Circuit breaker hoạt động thế nào?** Closed (đếm lỗi) → Open khi vượt ngưỡng (ném `BrokenCircuitException` ngay) → Half-Open sau thời gian ngắt (thử; được → Closed, lỗi → Open). Trạng thái dùng chung cả client. → [10](#10-circuit-breaker)
17. **Thứ tự strategy trong Polly v8 quan trọng thế nào? Mặc định pipeline chuẩn?** `Add` trước = ngoài: timeout tổng → retry → breaker → timeout mỗi lần. Chuẩn: rate limiter 1.000, tổng 30 s, retry 3 (2 s, exponential, jitter), breaker 10% / 100 / 30 s / 5 s, mỗi lần 10 s. → [18](#18-pipeline-resilience-polly-v8), [19](#19-bảng-mặc-định-và-cấu-hình)
18. **Retry POST nguy hiểm ở đâu, làm an toàn thế nào?** Pipeline chuẩn retry cả POST → trừ tiền nhiều lần. Sinh `Idempotency-Key` một lần trước pipeline (đo: 3 request, trừ 1 lần) hoặc `DisableForUnsafeHttpMethods`. → [11](#11-retry-an-toàn-và-timeout-không-rõ-kết-quả)
19. **Gọi cổng thanh toán bị timeout — coi là thất bại được không?** Không: kết quả chưa biết (đo: 504 rồi cổng vẫn trừ tiền). `Pending`, gửi lại / hỏi bằng cùng key, webhook, đối soát. → [11](#11-retry-an-toàn-và-timeout-không-rõ-kết-quả)
20. **REST, GraphQL, gRPC chọn khi nào?** REST công khai, dễ cache; GraphQL nhiều màn hình / BFF, khó cache; gRPC nội bộ, HTTP/2 + Protobuf, streaming, trình duyệt cần gRPC-Web. Không cần kết quả ngay → message broker + Outbox. → [12](#12-rest-graphql-grpc)

## 24. Nguồn

- HTTP semantics (method, status code) — RFC 9110: https://www.rfc-editor.org/rfc/rfc9110 · ProblemDetails — RFC 9457: https://www.rfc-editor.org/rfc/rfc9457
- `Idempotency-Key` — bản nháp IETF: https://datatracker.ietf.org/doc/draft-ietf-httpapi-idempotency-key-header/ · Stripe: https://docs.stripe.com/api/idempotent_requests
- Microsoft REST API Guidelines: https://github.com/microsoft/api-guidelines
- ASP.NET API Versioning (`Asp.Versioning`): https://github.com/dotnet/aspnet-api-versioning
- Minimal API responses (`TypedResults`, `Results<...>`): https://learn.microsoft.com/en-us/aspnet/core/fundamentals/minimal-apis/responses
- OpenAPI trong ASP.NET Core: https://learn.microsoft.com/en-us/aspnet/core/fundamentals/openapi/overview · transformer: https://learn.microsoft.com/en-us/aspnet/core/fundamentals/openapi/customize-openapi · OpenAPI 3.1: https://spec.openapis.org/oas/v3.1.0
- Swashbuckle: https://github.com/domaindrivendev/Swashbuckle.AspNetCore
- `HttpClient` guidelines: https://learn.microsoft.com/en-us/dotnet/fundamentals/networking/http/httpclient-guidelines · `IHttpClientFactory`: https://learn.microsoft.com/en-us/dotnet/core/extensions/httpclient-factory
- HTTP resilience (`Microsoft.Extensions.Http.Resilience`, mặc định pipeline chuẩn / hedging): https://learn.microsoft.com/en-us/dotnet/core/resilience/http-resilience
- Polly v8 strategies: https://www.pollydocs.org/strategies/
- gRPC trên .NET: https://learn.microsoft.com/en-us/aspnet/core/grpc/ · GraphQL: https://graphql.org/learn/ · Hot Chocolate: https://chillicream.com/docs/hotchocolate
- PostgreSQL row comparison (keyset): https://www.postgresql.org/docs/current/functions-comparisons.html
