# Nháp buổi 40: Swagger và OpenAPI — tài liệu đầy đủ cho TicketHub

> Kế hoạch TECH: buổi #40 (🟡 Nên học) · Kết quả cần có: **Swagger UI mô tả rõ mọi endpoint kèm ví dụ**.
>
> .NET 10: `Microsoft.AspNetCore.OpenApi` 10.0.14 (sinh tài liệu, sẵn của Microsoft) + `Swashbuckle.AspNetCore.SwaggerUI` 10.3.1 (chỉ phần giao diện). Mọi kết quả đã chạy thử trước trên project nháp.

---

## 1. Mục tiêu (→ README mục 1)

- Phân biệt **OpenAPI** (bản mô tả API, file JSON) và **Swagger UI / Scalar** (giao diện đọc bản mô tả đó).
- Dùng bộ sinh OpenAPI có sẵn của .NET 10: `AddOpenApi`, `MapOpenApi`, transformer.
- Mô tả endpoint đầy đủ: tên, tóm tắt, mô tả, mọi status code có thể trả, request / response có ví dụ.
- Khai báo xác thực JWT trong tài liệu để thử API ngay trên Swagger UI.

---

## 2. Bản chất (→ README mục 2.K–O)

### K. OpenAPI, Swagger, Swashbuckle — tên nào là gì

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

### L. Bộ sinh OpenAPI của .NET 10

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

### M. Transformer — sửa tài liệu sau khi .NET dựng

| Loại | Chạy trên | Dùng cho |
|---|---|---|
| `AddDocumentTransformer` | Cả tài liệu | `Info` (tên, mô tả, version), khai báo security scheme, server |
| `AddOperationTransformer` | Từng endpoint | Gắn yêu cầu token cho endpoint có `RequireAuthorization`, thêm response chung (401 / 403) |
| `AddSchemaTransformer` | Từng schema | Sửa schema của một kiểu (vd. ví dụ cho kiểu không sửa được) |

TicketHub: [OpenApiExtensions.cs](https://github.com/Duon0402/TicketHub) — document transformer khai báo scheme `Bearer`; operation transformer tìm `IAuthorizeData` trong metadata endpoint → thêm `security` + 401 / 403.

### N. Mô tả request / response có ví dụ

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

### O. Tài liệu tốt cần gì

- [ ] Mỗi endpoint: `summary` ngắn, `description` nói **quy tắc** (ai được gọi, khi nào 404 / 409)
- [ ] **Mọi** status code có thể trả, kể cả lỗi (400 ValidationProblem, 401, 403, 404, 409, 422)
- [ ] Schema request / response có mô tả field và ví dụ thực tế (không "string", "0")
- [ ] `operationId` ổn định (`WithName`) — client sinh tự động dựa vào nó
- [ ] Security scheme khai báo đúng, endpoint cần token được đánh dấu
- [ ] Tài liệu sinh từ code (không viết tay) → luôn khớp code; chỉ mở ở môi trường phù hợp

---

## 3. Thực hành (→ README mục 3.E)

### E. Tài liệu OpenAPI + Swagger UI cho TicketHub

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

---

## 4. Bẫy thường gặp (→ README mục 4.K–O)

### K. Trả `Results.Ok(...)` mà không khai báo response

- **Vấn đề**: tài liệu có 200 nhưng không schema, không có 404 / 409 → client đoán mò, code sinh tự động trả `object`.
- **Best Practice**: `TypedResults` + kiểu trả về `Results<...>`, hoặc `.Produces<T>()` / `.ProducesProblem(...)` cho từng status.

### L. Comment XML không lên tài liệu

- **Vấn đề**: viết `/// <summary>` đầy đủ nhưng project chứa DTO chưa bật `GenerateDocumentationFile` → mất hết; bật rồi thì hàng trăm cảnh báo CS1591.
- **Best Practice**: bật ở **mọi** project có kiểu xuất hiện trong API; `<NoWarn>1591</NoWarn>` nếu không muốn bắt buộc comment mọi public member.

### M. Mở tài liệu ở production không bảo vệ

- **Vấn đề**: `/swagger` + `/openapi/v1.json` công khai → lộ toàn bộ endpoint, kể cả endpoint nội bộ / dev.
- **Best Practice**: chỉ map ở Development, hoặc đặt sau xác thực; endpoint dev (`/api/dev/...`) không bao giờ lên production.

### N. Tài liệu viết tay lệch với code

- **Vấn đề**: file YAML / wiki viết tay → sửa code quên sửa tài liệu → client làm theo tài liệu sai.
- **Best Practice**: sinh từ code (metadata + comment XML); review tài liệu như review code; có thể sinh file lúc build (`Microsoft.Extensions.ApiDescription.Server`) để so khác biệt trong PR.

### O. Body sai trả 500 thay vì 400 (buổi 40, gặp khi chạy)

- **Vấn đề**: thiếu field `required` / JSON sai → minimal API ném `BadHttpRequestException` (mang sẵn `StatusCode = 400`); có `UseExceptionHandler` mà không handler nào nhận → thành **500** + log `Error` (gặp khi thử TicketHub sau khi đổi request record sang `required`; lỗi có từ trước — #35 gửi JSON sai mã hóa cũng 500).
- **Best Practice**: map `BadHttpRequestException badRequest => (badRequest.StatusCode, "Invalid request")` trong `IExceptionHandler` → 400 ProblemDetails + log `Warning`; tài liệu khai báo 400 cho endpoint có body.

---

## 5. Câu hỏi tự kiểm tra (→ README mục 5, câu 7–9)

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
