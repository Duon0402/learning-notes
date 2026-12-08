# API Clients — REST, pagination, OpenAPI, HttpClientFactory và resilience — Sổ tay tra cứu (Mục 17)

> Ôn nhanh: lý thuyết ngắn, cú pháp, ví dụ, sơ đồ. Bài học chi tiết và thực hành: [README.md](README.md). Code thật: repo `D:\MyData\MyProjects\TicketHub`, [RestLab/](RestLab/), [lab39/setup.sql](lab39/setup.sql), [FakeGateway/](FakeGateway/).
>
> Phiên bản: .NET 10, `Asp.Versioning.Http` 10.2.3, `Microsoft.AspNetCore.OpenApi` 10.0.14 (OpenAPI 3.1), `Swashbuckle.AspNetCore.SwaggerUI` 10.3.1, `Microsoft.Extensions.Http.Resilience` 10.11.0 (Polly v8), PostgreSQL.

## Mục lục

- [1. REST cốt lõi](#1-rest-cốt-lõi)
- [2. Status code và ProblemDetails](#2-status-code-và-problemdetails)
- [3. Versioning](#3-versioning)
- [4. Idempotency-Key](#4-idempotency-key)
- [5. Phân trang: offset và keyset](#5-phân-trang-offset-và-keyset)
- [6. Lọc và sắp xếp](#6-lọc-và-sắp-xếp)
- [7. OpenAPI trong .NET 10](#7-openapi-trong-net-10)
- [8. HttpClient và IHttpClientFactory](#8-httpclient-và-ihttpclientfactory)
- [9. Lỗi tạm thời và chiến lược resilience](#9-lỗi-tạm-thời-và-chiến-lược-resilience)
- [10. Pipeline resilience với Polly v8](#10-pipeline-resilience-với-polly-v8)
- [11. Retry an toàn và timeout không rõ kết quả](#11-retry-an-toàn-và-timeout-không-rõ-kết-quả)
- [12. REST, GraphQL, gRPC](#12-rest-graphql-grpc)
- [13. Checklist một REST API tốt](#13-checklist-một-rest-api-tốt)
- [14. Bẫy hay gặp](#14-bẫy-hay-gặp)
- [15. Câu hỏi phỏng vấn hay gặp](#15-câu-hỏi-phỏng-vấn-hay-gặp)

---

## 1. REST cốt lõi

### 1.1 URL là danh từ, hành động nằm ở method

| ❌ Sai | ✅ Đúng |
|---|---|
| `POST /api/createEvent` | `POST /api/events` |
| `GET /api/getEventById?id=7` | `GET /api/events/7` |
| `POST /api/events/7/delete` | `DELETE /api/events/7` |
| `GET /api/Events/7/TicketTypes` | `GET /api/events/7/ticket-types` |

- Danh từ **số nhiều**, chữ thường, gạch nối; lồng tối đa 1–2 cấp.
- Hành động không phải CRUD → sub-resource động từ được chấp nhận: `POST /api/organizer/events/{id}/publish`.
- Lọc / sắp xếp / phân trang → **query string**.

### 1.2 Safe và idempotent

- **Safe**: không đổi dữ liệu server.
- **Idempotent**: gọi N lần, **trạng thái server** như gọi 1 lần (không đòi response giống nhau).

| Method | Dùng cho | Safe | Idempotent |
|---|---|---|---|
| `GET`, `HEAD`, `OPTIONS` | Đọc / metadata | ✅ | ✅ |
| `PUT` | Thay **toàn bộ** resource | ❌ | ✅ |
| `DELETE` | Xóa | ❌ | ✅ — lần 2 trả 404, nhưng bản ghi vẫn "không còn" |
| `PATCH` | Sửa một phần | ❌ | ❌ theo chuẩn ("cộng thêm 1") |
| `POST` | Tạo mới / hành động | ❌ | ❌ — gửi 2 lần tạo 2 bản ghi |

Safe ⇒ idempotent; ngược lại không đúng.

---

## 2. Status code và ProblemDetails

### 2.1 Bảng tra

| Code | Khi nào |
|---|---|
| **200** | Đọc thành công |
| **201** + `Location` | Tạo thành công |
| **202** | Đã nhận, xử lý sau (hàng đợi) |
| **204** | Thành công, không có body (`PUT`, `DELETE`, publish) |
| **400** | Sai cú pháp / không qua validation |
| **401** | Chưa xác thực (thiếu / sai / hết hạn token) |
| **403** | Đã xác thực, không đủ quyền |
| **404** | Không có — hoặc không phải của bạn (chống IDOR) |
| **409** | Xung đột trạng thái: concurrency, trùng, cùng `Idempotency-Key` đang chạy |
| **412** | `If-Match` sai (ETag) |
| **415** | Sai `Content-Type` |
| **422** | Đúng cú pháp, sai ngữ nghĩa (cùng key mà body khác) |
| **429** + `Retry-After` | Quá nhiều request |
| **500** | Lỗi server (không lộ stack trace) |
| **502 / 503 / 504** | Server phía sau trả lỗi / không sẵn sàng / quá lâu |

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

### 2.2 ProblemDetails (RFC 9457)

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "One or more validation errors occurred.",
  "status": 400,
  "errors": { "sort": ["Allowed values: startsAt, -startsAt, price, -price, title"] },
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01"
}
```

```csharp
return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["sort"] = ["..."] });   // 400 + errors
return TypedResults.Problem(statusCode: 409, title: "Event already published");
```

Body JSON thiếu field `required` → `BadHttpRequestException` → **phải map sang 400** trong `IExceptionHandler`, không thì thành 500:

```csharp
BadHttpRequestException badRequest => (badRequest.StatusCode, "Invalid request"),
```

---

## 3. Versioning

### 3.1 Khi nào cần

**Breaking change** — đổi tên / xóa field, đổi kiểu, đổi hình dạng response, đổi ngữ nghĩa. Thêm field / endpoint mới **không** cần version mới.

| Cách | Ví dụ | Ưu | Nhược |
|---|---|---|---|
| URL segment | `/api/v2/events/7` | Rõ, dễ test, cache / log theo URL | URL đổi giữa các version |
| Query string | `?api-version=2.0` | URL resource giữ nguyên | Dễ quên, lẫn với filter |
| Header | `X-Api-Version: 2.0` | URL sạch | Khó thử trên trình duyệt, cache phải `Vary` |
| Media type | `Accept: application/vnd.tickethub.v2+json` | Đúng lý thuyết REST | Phức tạp nhất |

### 3.2 `Asp.Versioning.Http`

```csharp
builder.Services.AddApiVersioning(o =>
{
    o.DefaultApiVersion = new ApiVersion(1, 0);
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

| Gửi | Kết quả (đã thử) |
|---|---|
| `/api/v1/events/7` | 200, body v1, header `api-deprecated-versions: 1.0` |
| `/api/v3/events/7` | **404** |
| `?api-version=1.0` + `X-Api-Version: 2.0` | **400** `AmbiguousApiVersion` |

`AssumeDefaultVersionWhenUnspecified = true` → analyzer **AV0016** cảnh báo: chỉ dành cho API cũ chưa từng có version.

Bỏ version cũ: deprecated (header) → thông báo thời hạn → log xem ai còn gọi → tắt.

---

## 4. Idempotency-Key

### 4.1 Vấn đề và luồng

`POST` → response bị mất → client **không biết** đã tạo chưa → gửi lại → 2 đơn / trừ tiền 2 lần.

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

### 4.2 Quy tắc

| Tình huống | Trả |
|---|---|
| Lần đầu | Ghi `processing` → chạy → lưu kết quả (TTL ~24 giờ) |
| Gửi lại, đã xong, body giống | Response **y hệt** + `Idempotent-Replayed: true` |
| Gửi lại khi lần đầu **đang chạy** | **409** |
| Cùng key, **body khác** (fingerprint = SHA-256 của body) | **422** |
| Lần đầu lỗi | Xóa key → cho gửi lại |

- Key do **client** sinh (UUID); phạm vi theo **người gọi**: `idempotency:{sub}:{key}`.
- Lưu ở đâu:
  - `IDistributedCache` / Redis: nhanh, tự hết hạn; `IDistributedCache` không có "ghi nếu chưa có" → khe hở khi 2 request đúng cùng lúc (Redis `SET NX` đóng được).
  - **Database cùng transaction** + `UNIQUE (sub, key)`: chắc nhất — dùng cho đặt vé / thanh toán.

### 4.3 TicketHub — endpoint filter

```csharp
public class IdempotencyFilter<TRequest>(IDistributedCache cache) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        var key = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
        if (key is null) return await next(context);                  // không gửi key → chạy bình thường

        var cacheKey = $"idempotency:{http.User.FindFirstValue("sub")}:{key}";
        var fingerprint = Hash(context.Arguments.OfType<TRequest>().Single());

        var stored = await cache.GetStringAsync(cacheKey);
        if (stored is not null) return Replay(stored, fingerprint);     // 409 / 422 / trả lại y hệt

        await cache.SetStringAsync(cacheKey, Processing(fingerprint), Ttl);
        var result = await next(context);
        await Store(cacheKey, fingerprint, result);                     // status + Location + body
        return result;
    }
}

group.MapPost("/", CreateEvent).AddEndpointFilter<IdempotencyFilter<CreateEventRequest>>();
```

---

## 5. Phân trang: offset và keyset

### 5.1 Hình dạng request / response

```
GET /api/events?page=2&pageSize=20&q=concert&maxPrice=300000&sort=-startsAt
```

```json
{ "items": [ ... ], "page": 2, "pageSize": 20, "totalCount": 137, "totalPages": 7, "hasNextPage": true }
```

```csharp
public record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => (TotalCount + PageSize - 1) / PageSize;    // property → được serialize
    public bool HasNextPage => Page < TotalPages;
}
```

`pageSize` **kẹp** (vd. 1–50), không tin client.

### 5.2 Offset và keyset

```sql
-- Offset: đọc rồi bỏ n dòng
SELECT * FROM events ORDER BY starts_at, id LIMIT 20 OFFSET 190000;

-- Keyset: nhảy thẳng vào index (starts_at, id), con trỏ = dòng cuối trang trước
SELECT * FROM events
WHERE (starts_at, id) > ('2028-01-31 20:00+00', '01a1...')
ORDER BY starts_at, id LIMIT 20;
```

| Truy vấn (200.000 dòng, index `(starts_at, id)`) | Thời gian |
|---|---|
| `OFFSET 0` | ~0,2–0,3 ms |
| `OFFSET 190000` | **~37–58 ms** — `Index Scan rows=190020` |
| Keyset ở cùng vị trí | **~0,2–0,3 ms** — `Index Cond: ROW(starts_at, id) > ROW(...)` |
| `count(*)` toàn bảng | ~18 ms (Seq Scan) — trả mỗi request nếu có `totalCount` |

| | Offset | Keyset |
|---|---|---|
| Nhảy tới trang bất kỳ | ✅ | ❌ chỉ trang kế / trước |
| Trang sâu | Chậm dần theo n | Không đổi |
| Dữ liệu thay đổi giữa hai lần đọc | **Trôi trang** | Không trôi |
| Hợp với | Danh sách có số trang (TicketHub) | Feed cuộn mãi, lịch sử giao dịch, đồng bộ |

### 5.3 Trôi trang — ví dụ

Trước — đọc trang 1 (`LIMIT 3 OFFSET 0`):

| # | title |
|---|---|
| 1 | A |
| 2 | B |
| 3 | C |

Có người chèn sự kiện **Z** lên đầu. Sau — đọc trang 2 (`LIMIT 3 OFFSET 3`):

| # | title |
|---|---|
| 4 | **C** ← lặp lại |
| 5 | D |
| 6 | E |

Xóa thì ngược lại: một dòng **bị bỏ sót**. Keyset (`WHERE (starts_at, id) > C`) bắt đầu đúng từ D.

### 5.4 Keyset trong EF Core

```csharp
var page = await db.Events
    .Where(e => e.StartsAt > lastStartsAt || (e.StartsAt == lastStartsAt && e.Id.CompareTo(lastId) > 0))
    .OrderBy(e => e.StartsAt).ThenBy(e => e.Id)
    .Take(pageSize + 1)                           // lấy dư 1 dòng → biết còn trang sau, khỏi COUNT
    .ToListAsync(ct);
var hasNext = page.Count > pageSize;
// cursor = Base64(StartsAt, Id) của dòng cuối — client không cần hiểu
```

---

## 6. Lọc và sắp xếp

### 6.1 Sắp xếp: whitelist + ổn định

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
```

- Giá trị lạ → **400** (không âm thầm dùng mặc định).
- Luôn `ThenBy(Id)` — nhiều dòng trùng `StartsAt` thì DB trả thứ tự tùy ý → dòng nhảy trang.

### 6.2 Lọc

```csharp
if (!string.IsNullOrWhiteSpace(q))
    query = query.Where(e => EF.Functions.ILike(e.Title, $"%{Escape(q)}%", "\\"));
if (maxPrice is not null)
    query = query.Where(e => e.TicketTypes.Any(t => t.Price <= maxPrice));

static string Escape(string s) => s.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
```

| `q` client gửi | Không escape | Có escape |
|---|---|---|
| `%` | `ILIKE '%%%'` → khớp **tất cả** | Chỉ tiêu đề chứa ký tự `%` |
| `a_c` | Khớp cả "abc" | Chỉ "a_c" |

- Giá trị đi qua tham số → không SQL injection, nhưng vẫn có **wildcard injection**.
- `ILIKE '%x%'` không dùng B-tree → bảng lớn: `pg_trgm` / full-text. `LIKE 'x%'` trên DB collation không phải `C` cần index `text_pattern_ops`.

### 6.3 `COUNT` và cache

- `totalCount` = một câu `COUNT(*)` nữa → bảng lớn: bỏ đi (`Take(pageSize + 1)`), đếm ước lượng, hoặc cache.
- Cache danh sách chỉ cho tổ hợp tham số **ít, hay gặp**; có `q` / `sort` / `maxPrice` → bỏ qua cache (mỗi tổ hợp một key rác).

---

## 7. OpenAPI trong .NET 10

### 7.1 Tên nào là gì

| Tên | Là gì |
|---|---|
| **OpenAPI** | Chuẩn mô tả REST API (JSON / YAML) — 3.0, 3.1 |
| **Swagger** | Tên cũ của chuẩn (≤ 2.0) + bộ công cụ (Swagger UI) |
| **Swashbuckle** | Thư viện .NET sinh tài liệu; từ .NET 9 bỏ khỏi template — giờ chỉ dùng gói `SwaggerUI` |
| **`Microsoft.AspNetCore.OpenApi`** | Bộ sinh có sẵn; .NET 10 sinh **OpenAPI 3.1** |

```mermaid
flowchart LR
    E["Endpoint + metadata + XML comment"] --> G["AddOpenApi"]
    G --> T["Transformer"]
    T --> J["openapi v1.json"]
    J --> U["Swagger UI / Scalar"]
    J --> C["Sinh client: NSwag, Kiota"]
```

### 7.2 Cú pháp

```csharp
builder.Services.AddOpenApi(o =>
{
    o.AddDocumentTransformer((doc, ctx, ct) => { doc.Info.Title = "TicketHub API"; return Task.CompletedTask; });
    o.AddOperationTransformer<AuthResponsesTransformer>();
});

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();                                                         // /openapi/v1.json
    app.UseSwaggerUI(o => o.SwaggerEndpoint("/openapi/v1.json", "TicketHub v1"));   // /swagger
}
```

```xml
<GenerateDocumentationFile>true</GenerateDocumentationFile>  <!-- MỌI project chứa DTO / endpoint -->
```

### 7.3 Metadata endpoint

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

### 7.4 Ví dụ trong schema

```csharp
public record CreateEventRequest
{
    /// <summary>Tên sự kiện.</summary>
    /// <example>Đêm nhạc Trịnh Công Sơn</example>
    public required string Title { get; init; }
}
```

- `<example>` chỉ ăn trên **property** — record dạng `(string Title)` chỉ có `<param>` → `description`.
- `decimal` hiện `["number", "string"]` + `pattern`: do JSON web cho đọc số từ chuỗi, không phải lỗi.

### 7.5 Transformer

| Loại | Chạy trên | Dùng cho |
|---|---|---|
| Document | Cả tài liệu | `Info`, security scheme `Bearer`, server |
| Operation | Từng endpoint | Có `IAuthorizeData` → thêm `security` + 401 / 403 |
| Schema | Từng kiểu | Sửa schema / ví dụ kiểu không sửa được |

---

## 8. HttpClient và IHttpClientFactory

### 8.1 Ba cách dùng

| Cách | Vấn đề |
|---|---|
| `new HttpClient()` mỗi request | Mỗi lần mở TCP mới; socket đóng còn `TIME_WAIT` vài phút → **cạn socket** |
| `static HttpClient` dùng mãi | Kết nối giữ lâu → **không thấy DNS đổi** (deploy blue/green, failover, pod đổi IP) |
| **`IHttpClientFactory`** | Gom và tái dùng `HttpMessageHandler` (vòng đời 2 phút) → giữ kết nối + làm mới DNS; chỗ gắn handler |

Không có DI (console) mà vẫn muốn `static`:

```csharp
static readonly HttpClient Client = new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(2) });
```

### 8.2 Named và typed client

```csharp
// Named — lấy bằng tên chuỗi
services.AddHttpClient("gw", c => c.BaseAddress = new Uri("http://localhost:5118"));
var client = factory.CreateClient("gw");

// Typed — một class nhận HttpClient, tiêm interface vào nơi dùng
services.AddHttpClient<IPaymentGateway, HttpPaymentGateway>(c => c.BaseAddress = options.BaseUrl);
```

| | Named | Typed |
|---|---|---|
| Lấy ra | `factory.CreateClient("gw")` | Tiêm `IPaymentGateway` |
| Kiểu | Chuỗi — gõ sai không lỗi biên dịch | Kiểu mạnh, gói URL / header / JSON trong 1 class |
| Lifetime | — | **Transient** — đừng tiêm vào Singleton (captive dependency) |

### 8.3 Typed client gọi cổng thanh toán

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

```mermaid
flowchart LR
    A["HttpPaymentGateway"] --> B["Handler resilience"]
    B --> C["Handler log"]
    C --> D["SocketsHttpHandler: TCP"]
    D --> E["Cổng thanh toán"]
```

---

## 9. Lỗi tạm thời và chiến lược resilience

**Lỗi tạm thời** — gọi lại sau một lúc có thể thành công: **408, 429, 5xx**, `HttpRequestException`, timeout. **Không** retry 400 / 401 / 403 / 404 / 422.

| Chiến lược | Giải quyết | Tham số |
|---|---|---|
| **Retry** | Lỗi chốc lát | Số lần, trễ gốc, **backoff** (0,5 → 1 → 2 s), **jitter** |
| **Timeout** | Chờ vô hạn giữ thread / kết nối / người dùng | Mỗi lần thử + tổng |
| **Circuit breaker** | Bên kia đang sập: fail nhanh, không đè thêm | Tỉ lệ lỗi, throughput tối thiểu, cửa sổ, thời gian ngắt |
| Rate limiter | Giới hạn request đồng thời gửi đi | Permit |
| Hedging | Request đầu chậm → gửi thêm bản song song | Độ trễ |
| Fallback | Lỗi → giá trị thay thế | Hàm |

- **Backoff**: bên kia lỗi thường vì quá tải → retry dồn dập chỉ đè thêm.
- **Jitter**: 1.000 client cùng lỗi ở giây 0 → không jitter thì cùng retry ở giây 0,5, 1,5... (**thundering herd**).

```mermaid
stateDiagram-v2
    [*] --> Closed
    Closed --> Open: tỉ lệ lỗi vượt ngưỡng
    Open --> HalfOpen: hết thời gian ngắt
    HalfOpen --> Closed: request thử thành công
    HalfOpen --> Open: request thử lỗi
```

- **Closed**: gọi bình thường, đếm.
- **Open**: ném `BrokenCircuitException` trong **0 ms**, không gọi mạng.
- **Half-Open**: cho 1 request thử.
- Trạng thái mạch **dùng chung cho cả client** (không theo request): lỗi của nhóm request này chặn luôn nhóm khác.

---

## 10. Pipeline resilience với Polly v8

### 10.1 Pipeline chuẩn

```csharp
services.AddHttpClient<IPaymentGateway, HttpPaymentGateway>(...)
    .AddStandardResilienceHandler(o => o.Retry.DisableForUnsafeHttpMethods());   // tùy chọn: không retry POST
```

| Thứ tự (ngoài → trong) | Mặc định |
|---|---|
| 1. Rate limiter | 1.000 đồng thời |
| 2. Timeout tổng | **30 s** |
| 3. Retry | **3 lần**, exponential, trễ gốc **2 s**, jitter, tôn trọng `Retry-After` |
| 4. Circuit breaker | 10% lỗi, tối thiểu **100** request / 30 s, ngắt **5 s** |
| 5. Timeout mỗi lần | **10 s** |

### 10.2 Pipeline tự cấu hình (TicketHub)

```csharp
services.AddHttpClient<IPaymentGateway, HttpPaymentGateway>(c => c.BaseAddress = options.BaseUrl)
    .AddResilienceHandler("payment-gateway", pipeline =>
    {
        pipeline.AddTimeout(TimeSpan.FromSeconds(20));                 // tổng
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
        pipeline.AddTimeout(TimeSpan.FromSeconds(3));                  // mỗi lần thử
    });
```

`Add...` **trước** = nằm **ngoài**. `HttpRetryStrategyOptions` đã biết retry 5xx / 408 / 429 / `HttpRequestException` / timeout và đọc `Retry-After`.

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

### 10.3 Bắt lỗi ở endpoint

```csharp
try
{
    var result = await gateway.ChargeAsync(amount, reference, key, ct);
    return result.Succeeded ? Results.Ok(result) : Results.Problem(statusCode: 502);
}
catch (BrokenCircuitException) { return Results.Problem(statusCode: 503); }   // Polly.CircuitBreaker
catch (TimeoutRejectedException) { return Results.Problem(statusCode: 504); } // Polly.Timeout
```

### 10.4 Số đo thật — TicketHub + FakeGateway

| Chế độ cổng | TicketHub | Thời gian | Cổng nhận | Trừ tiền |
|---|---|---|---|---|
| `flaky` (2 lần 503) | 200 | ~1,3 s | 3 | 1 |
| `fail` (luôn 500) | 502 | ~2–2,5 s | 4 | 0 |
| `throttle` (429, `Retry-After: 3`) | 200 | 3,16 s | 2 | 1 |
| `slow` (15 s) | 504 | 14,7 s | 4 | **1 — sau khi đã 504** |
| `fail`, lần gọi 2 | 503 | 0,27 s | +1 (lần thử thứ 5 → mở mạch) | 0 |
| `fail`, lần gọi 3+ | 503 | **0,002 s** | +0 | 0 |

Pipeline chuẩn (cùng FakeGateway): `fail` → 4 request, trả 500 sau ~8,6 s; `slow` → `TimeoutRejectedException` ở **30 s** (3 lần × 10 s chạm timeout tổng).

---

## 11. Retry an toàn và timeout không rõ kết quả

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

- Pipeline chuẩn **retry cả POST**. Không có chống trùng → trừ tiền nhiều lần.
- Hai cách: tắt retry cho POST (`DisableForUnsafeHttpMethods`) **hoặc** gửi `Idempotency-Key` sinh **một lần trước pipeline**.
- Key sinh ở server mỗi lần gọi endpoint → an toàn **trong** một lần gọi, nhưng bấm 2 lần = 2 key = trừ 2 lần → chống bấm 2 lần thì **client** sinh key.
- **Client timeout ≠ server dừng** (đã đo: 504 rồi cổng vẫn trừ tiền). Kết quả là **chưa biết**:

| ❌ Sai | ✅ Đúng |
|---|---|
| Coi là thất bại, hủy, cho thanh toán lại bằng key mới → trừ 2 lần | Đánh dấu `Pending`; gửi lại **cùng key** / hỏi trạng thái theo key; chờ webhook; job đối soát chốt kết quả |

---

## 12. REST, GraphQL, gRPC

### 12.1 So sánh

| | REST | GraphQL | gRPC |
|---|---|---|---|
| Ý tưởng | Resource + method | Client truy vấn đúng field cần | Gọi hàm từ xa theo hợp đồng |
| Giao thức | HTTP/1.1, 2 · JSON | HTTP POST `/graphql` · JSON | **HTTP/2** · **Protobuf** nhị phân |
| Hợp đồng | OpenAPI (tùy chọn) | Schema bắt buộc | `.proto` bắt buộc, sinh code |
| Lấy dữ liệu | Thừa / thiếu, gọi nhiều lần | Một request, đúng field, lồng nhau | Đúng message định nghĩa |
| Streaming | Hạn chế (SSE, WebSocket) | Subscription | 4 kiểu có sẵn |
| Cache HTTP | **Dễ** | Khó | Khó |
| Trình duyệt | ✅ | ✅ | ❌ cần gRPC-Web |
| Hợp với | API công khai, CRUD | Nhiều màn hình / client, BFF | Service ↔ service nội bộ |
| .NET | ASP.NET Core | Hot Chocolate | `Grpc.AspNetCore`, `Grpc.Net.Client` |

### 12.2 Cùng một nhu cầu, ba kiểu

"Lấy tên sự kiện 7 và giá các hạng vé":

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

### 12.3 Chọn cho TicketHub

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

- Bây giờ (modular monolith): **REST** ra ngoài; module gọi nhau **trong process** (interface / MediatR).
- Khi tách microservice: gọi đồng bộ nội bộ → **gRPC**; phát sự kiện → **message broker** (Outbox, #68). Chưa cần GraphQL.

---

## 13. Checklist một REST API tốt

**URL và method**
- [ ] Danh từ số nhiều, chữ thường, gạch nối; hành động ở method
- [ ] `GET` không đổi dữ liệu; `POST` quan trọng có `Idempotency-Key`
- [ ] Lọc / sắp xếp / phân trang bằng query, `pageSize` có giới hạn, sort theo whitelist

**Response**
- [ ] Status code đúng ngữ nghĩa; 201 kèm `Location`
- [ ] Lỗi = ProblemDetails, có `traceId`, không stack trace
- [ ] camelCase, ISO 8601 UTC, id là Guid; trả DTO không trả entity

**Tiến hóa**
- [ ] Chiến lược version trước khi có client ngoài; deprecate có thời hạn

**An toàn và vận hành**
- [ ] HTTPS, JWT + phân quyền theo dữ liệu (IDOR)
- [ ] Validate input, giới hạn kích thước, rate limiting (429)
- [ ] Concurrency (`xmin` / ETag + `If-Match`)
- [ ] Log có cấu trúc + correlation id / TraceId
- [ ] OpenAPI đầy đủ, có ví dụ, chỉ mở ở môi trường phù hợp
- [ ] Gọi API ngoài qua `IHttpClientFactory` + resilience, retry POST chỉ khi có idempotency

---

## 14. Bẫy hay gặp

| Bẫy | Hậu quả | Cách đúng |
|---|---|---|
| Động từ trong URL, `GET` sửa dữ liệu | Crawler / prefetch gọi nhầm, cache sai | Danh từ + method |
| Trả 200 cho mọi thứ (lỗi nằm trong body) | Client, retry, monitoring không biết là lỗi | Status code đúng + ProblemDetails |
| Breaking change không version | Client cũ vỡ | Version mới; thêm field thì không cần |
| Idempotency chỉ trả lại body, quên status / `Location` / casing | Replay khác lần đầu | Lưu đủ status + header + body (`JsonSerializerOptions.Web`) |
| Key không fingerprint / không theo người gọi | Nhận nhầm response của request khác | SHA-256 body → 422; key `{sub}:{key}` |
| Sắp xếp không có cột phụ duy nhất | Dòng nhảy trang | `ThenBy(Id)` |
| Offset cho trang rất sâu / feed lớn | Chậm dần, trôi trang | Keyset |
| Sort theo tên cột client gửi | Cột không index, cột nhạy cảm | Whitelist, giá trị lạ → 400 |
| `ILIKE` không escape | `q=%` khớp tất cả | Escape `\`, `%`, `_` |
| Cache mọi tổ hợp tham số | Tỉ lệ trúng thấp, Redis đầy rác | Chỉ cache truy vấn mặc định |
| Build qua nhưng chạy sai: `&&` thay `\|\|`, field thay property, thiếu `%`, `OrderBy(collection)` | Lọc / sắp sai, field không serialize | Test từng tham số bằng request thật |
| `Results.Ok(...)` không khai báo response | Tài liệu 200 không schema | `TypedResults` hoặc `.Produces<T>()` |
| Comment XML không lên tài liệu | Thiếu mô tả / ví dụ | `GenerateDocumentationFile` ở **mọi** project; `<example>` trên property |
| Mở OpenAPI ở production không bảo vệ | Bản đồ cho kẻ tấn công | Chỉ Development hoặc có xác thực |
| Body thiếu field `required` → 500 | Client tưởng server lỗi | Map `BadHttpRequestException` → 400 |
| `new HttpClient()` mỗi lần / `static` mãi | Cạn socket / DNS cũ | `IHttpClientFactory` |
| Retry mọi lỗi (cả 400, 404) | Tốn tải vô ích | Chỉ lỗi tạm thời |
| Retry không backoff, không jitter, không circuit breaker | Đạp đổ bên đang yếu | Exponential + jitter + breaker |
| Sai thứ tự timeout | Retry vô dụng / không giới hạn tổng | Tổng ngoài cùng, mỗi lần trong cùng |
| Tưởng client timeout là server đã hủy | Hủy đơn rồi thanh toán lại → trừ 2 lần | `Pending` + cùng key + đối soát |
| Typed client tiêm vào Singleton | Giữ `HttpClient` mãi, mất làm mới DNS | Dùng trong scoped / transient |
| Quên `HttpMethod.Post` / không truyền `CancellationToken` | 405 không retry → 502 mọi lúc; request bị hủy vẫn chạy tiếp | Kiểm tra method; truyền `ct` tới `SendAsync` |

---

## 15. Câu hỏi phỏng vấn hay gặp

**Câu 1: Thiết kế URL REST đúng thế nào?**
URL là danh từ số nhiều, chữ thường, gạch nối; hành động nằm ở HTTP method: `POST /api/events`, `GET /api/events/7`, `DELETE /api/events/7`. Lọc / sắp xếp / phân trang đi bằng query string. Hành động không phải CRUD thì chấp nhận sub-resource: `POST /api/organizer/events/{id}/publish`. → xem [mục 1.1](#11-url-là-danh-từ-hành-động-nằm-ở-method)

**Câu 2: Safe và idempotent khác nhau thế nào? `PUT`, `PATCH`, `POST`, `DELETE` thuộc loại nào?**
Safe = không đổi dữ liệu server (`GET`, `HEAD`, `OPTIONS`). Idempotent = gọi N lần, trạng thái server như gọi 1 lần (response có thể khác). `PUT`, `DELETE` idempotent (lần 2 `DELETE` trả 404 nhưng bản ghi vẫn "không còn"); `POST`, `PATCH` không idempotent theo chuẩn. Safe ⇒ idempotent, ngược lại không đúng. → xem [mục 1.2](#12-safe-và-idempotent)

**Câu 3: 401 và 403 khác nhau thế nào? Khi nào trả 404 thay vì 403?**
401 = chưa xác thực (thiếu / sai / hết hạn token). 403 = đã xác thực nhưng không đủ quyền. Resource tồn tại nhưng không thuộc về người gọi → trả 404 để không lộ sự tồn tại (chống IDOR). → xem [mục 2.1](#21-bảng-tra)

**Câu 4: 400, 409, 422 khác nhau thế nào?**
400: sai cú pháp / không qua validation. 409: xung đột trạng thái (concurrency, trùng, cùng `Idempotency-Key` đang chạy). 422: đúng cú pháp nhưng sai ngữ nghĩa (vd. cùng key mà body khác). Lỗi trả theo ProblemDetails (RFC 9457), có `traceId`, không lộ stack trace. → xem [mục 2](#2-status-code-và-problemdetails)

**Câu 5: Khi nào cần version API? Có những cách versioning nào?**
Khi có breaking change: đổi tên / xóa field, đổi kiểu, đổi hình dạng response. Thêm field / endpoint thì không cần. Cách: URL segment (`/api/v2/...`, rõ, dễ test), query string, header, media type. Bỏ version cũ: đánh dấu deprecated → báo thời hạn → log xem ai còn gọi → tắt. → xem [mục 3.1](#31-khi-nào-cần)

**Câu 6: Client gửi `POST` thanh toán, response bị mất, client gửi lại. Làm sao không trừ tiền 2 lần?**
Dùng `Idempotency-Key` do client sinh (UUID). Server lưu kết quả theo `{sub}:{key}`: gửi lại khi đã xong → trả response y hệt; lần đầu đang chạy → 409; cùng key mà body khác (fingerprint SHA-256) → 422; lần đầu lỗi → xóa key cho gửi lại. Đặt vé / thanh toán nên lưu key trong database cùng transaction + `UNIQUE (sub, key)`. Trong TicketHub làm bằng endpoint filter `IdempotencyFilter`. → xem [mục 4.2](#42-quy-tắc)

**Câu 7: Offset pagination và keyset (cursor) pagination khác nhau thế nào?**
- Offset: nhảy tới trang bất kỳ, nhưng trang sâu chậm dần (lab 200.000 dòng: `OFFSET 190000` ~37–58 ms) và bị trôi trang khi dữ liệu thay đổi.
- Keyset: `WHERE (starts_at, id) > (...)` nhảy thẳng vào index, tốc độ không đổi (~0,2–0,3 ms), không trôi trang; chỉ đi trang kế / trước.
Offset hợp danh sách có số trang; keyset hợp feed cuộn mãi, lịch sử giao dịch. → xem [mục 5.2](#52-offset-và-keyset)

**Câu 8: Vì sao khi sắp xếp phải thêm `ThenBy(e => e.Id)`?**
Nhiều dòng trùng giá trị sort (vd. cùng `StartsAt`) thì DB trả thứ tự tùy ý → dòng nhảy trang, lặp hoặc mất. Thêm cột phụ duy nhất cho thứ tự ổn định. Thêm nữa: sort theo whitelist, giá trị lạ → 400. → xem [mục 6.1](#61-sắp-xếp-whitelist--ổn-định)

**Câu 9: Vì sao không nên `new HttpClient()` mỗi request, cũng không nên `static HttpClient` dùng mãi?**
`new` mỗi lần: mở TCP mới, socket đóng còn `TIME_WAIT` → cạn socket. `static` mãi: kết nối giữ lâu → không thấy DNS đổi. `IHttpClientFactory` gom và tái dùng `HttpMessageHandler` (vòng đời 2 phút) → vừa giữ kết nối vừa làm mới DNS, lại là chỗ gắn handler (resilience, log). Không có DI thì dùng `SocketsHttpHandler` với `PooledConnectionLifetime`. → xem [mục 8.1](#81-ba-cách-dùng)

**Câu 10: Named client và typed client khác nhau? Bẫy khi dùng typed client?**
Named: lấy bằng chuỗi `factory.CreateClient("gw")`, gõ sai không lỗi biên dịch. Typed: class nhận `HttpClient`, tiêm interface, gói URL / header / JSON một chỗ. Bẫy: typed client là Transient → tiêm vào Singleton thì giữ `HttpClient` mãi (captive dependency), mất làm mới DNS. → xem [mục 8.2](#82-named-và-typed-client)

**Câu 11: Lỗi nào nên retry? Backoff và jitter để làm gì?**
Chỉ lỗi tạm thời: 408, 429, 5xx, `HttpRequestException`, timeout. Không retry 400 / 401 / 403 / 404 / 422. Backoff (0,5 → 1 → 2 s) vì bên kia thường lỗi do quá tải, retry dồn dập chỉ đè thêm. Jitter để nhiều client không retry cùng lúc (thundering herd). → xem [mục 9](#9-lỗi-tạm-thời-và-chiến-lược-resilience)

**Câu 12: Circuit breaker hoạt động thế nào?**
Ba trạng thái: Closed (gọi bình thường, đếm lỗi) → Open khi tỉ lệ lỗi vượt ngưỡng (ném `BrokenCircuitException` ngay, không gọi mạng) → Half-Open sau thời gian ngắt (cho 1 request thử; thành công → Closed, lỗi → Open). Trạng thái dùng chung cho cả client. Đo trong TicketHub: mạch mở thì request trả 503 trong ~0,002 s. → xem [mục 9](#9-lỗi-tạm-thời-và-chiến-lược-resilience)

**Câu 13: Thứ tự các strategy trong pipeline Polly v8 quan trọng thế nào?**
`Add...` trước = nằm ngoài. Đúng: timeout tổng → retry → circuit breaker → timeout mỗi lần. Sai: timeout mỗi lần đặt ngoài retry → cắt cả chuỗi retry; breaker ngoài retry → 4 lần thử chỉ đếm là 1; không có timeout tổng → người dùng chờ rất lâu. `AddStandardResilienceHandler` có sẵn: timeout tổng 30 s, retry 3 lần, breaker, timeout mỗi lần 10 s. → xem [mục 10.2](#102-pipeline-tự-cấu-hình-tickethub)

**Câu 14: Gọi cổng thanh toán bị timeout. Có nên coi là thất bại và cho người dùng thanh toán lại không?**
Không. Client timeout ≠ server đã dừng: trong lab TicketHub, trả 504 rồi cổng vẫn trừ tiền. Kết quả là "chưa biết" → đánh dấu `Pending`, gửi lại / hỏi trạng thái bằng **cùng** `Idempotency-Key`, chờ webhook, job đối soát chốt kết quả. Key phải sinh một lần trước pipeline để mọi lần retry cùng key; pipeline chuẩn retry cả `POST`. → xem [mục 11](#11-retry-an-toàn-và-timeout-không-rõ-kết-quả)

**Câu 15: REST, GraphQL, gRPC — khi nào dùng cái nào?**
REST: API công khai, CRUD, dễ cache HTTP, trình duyệt gọi được. GraphQL: nhiều màn hình / client cần dữ liệu khác nhau, một request lấy đúng field (BFF). gRPC: service ↔ service nội bộ, HTTP/2 + Protobuf, hợp đồng `.proto`, có streaming; trình duyệt cần gRPC-Web. Việc không cần kết quả ngay → message broker + Outbox. → xem [mục 12.1](#121-so-sánh)
