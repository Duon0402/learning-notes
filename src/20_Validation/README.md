# Mục 20: Validation — FluentValidation cho request model

> Roadmap: [roadmap.sh/aspnet-core](https://roadmap.sh/aspnet-core) → Good-to-Know Libraries (FluentValidation) · Kế hoạch TECH: buổi #44
>
> Phiên bản: .NET 10, `FluentValidation` 12.2.0 + `FluentValidation.DependencyInjectionExtensions` 12.2.0 (Apache-2.0). Làm **trên repo [TicketHub](https://github.com/Duon0402/TicketHub)**: `Events.Application/Validation/`, `Api/Validation/ValidationFilter.cs`.
>
> Tra nhanh: [CHEATSHEET.md](CHEATSHEET.md)

---

## 1. Mục tiêu bài học (Why & What)

- **Vấn đề giải quyết**:
  - *(Buổi 44)* Phân biệt các lớp kiểm tra dữ liệu: đọc JSON (binding), **validator** (hình dạng input), domain (quy tắc theo trạng thái), ràng buộc DB.
  - *(Buổi 44)* Viết validator bằng FluentValidation: rule có sẵn, rule dùng chung, mã lỗi riêng, rule async.
  - *(Buổi 44)* Gắn vào Minimal API bằng endpoint filter → **400 ValidationProblem**: mọi lỗi một lần, theo field (camelCase), kèm **mã lỗi**.
  - *(Buổi 44)* So với validation có sẵn của .NET 10 (DataAnnotations + `AddValidation()`).

- **Vị trí trong lộ trình**:
  - Dựa trên mục 13 (domain giữ bất biến), mục 14 (TicketHub, `DomainException`), mục 17 (ProblemDetails, `BadHttpRequestException`, endpoint filter `IdempotencyFilter`), mục 15 (giới hạn cột `varchar` / `numeric`).
  - Sau mục này: unit test validator và `FakeTimeProvider` (Testing), validate message của consumer khi có RabbitMQ (#64–65).

---

## 2. Bản chất kỹ thuật & Cơ chế bên dưới (Under the Hood)

### A. Dữ liệu sai đi qua những lớp nào (buổi 44)

```mermaid
flowchart LR
    R["Request JSON"] --> B["1. Binding: đọc JSON thành object"]
    B --> V["2. Validator: hình dạng, độ dài, khoảng giá trị"]
    V --> D["3. Domain: quy tắc theo trạng thái"]
    D --> DB["4. DB: kiểu cột, NOT NULL, UNIQUE"]
```

| Lớp | Bắt cái gì | Lỗi ra sao |
|---|---|---|
| 1. Binding | JSON hỏng, sai kiểu (`"price": "abc"`), thiếu property `required` | `BadHttpRequestException` → 400 "Invalid request" (mục 17, bẫy 4.P) |
| 2. **Validator** | Rỗng, quá dài, ngoài khoảng, sai định dạng, ngày quá khứ — **không cần đọc DB / trạng thái** | 400 ValidationProblem: **mọi** lỗi, theo field, có mã |
| 3. Domain | Chỉ sửa khi còn nháp, tên hạng vé trùng, publish phải có hạng vé | `DomainException` → 400 "Business rule violated", **một** lỗi |
| 4. DB | Vượt `varchar(200)`, `numeric(12,2)`, vi phạm `UNIQUE` | `DbUpdateException` → **500** nếu không ai bắt trước |

TicketHub **trước buổi này** (đã thử):

| Request | Kết quả |
|---|---|
| `title` 250 ký tự | **500** — DB `22001: value too long for type character varying(200)` |
| `price` = 100 tỷ | **500** — DB `22003: numeric field overflow` |
| `title` rỗng + `venue` rỗng + ngày quá khứ | 400 nhưng **một** lỗi: `"detail": "Title is required"` |
| `venue` rỗng | **201** — lưu sự kiện không có địa điểm (Domain không kiểm tra `Venue`) |

→ Validator là lớp **chặn sớm và báo đủ**; domain vẫn giữ quy tắc của mình (phòng thủ nhiều lớp — validator có thể bị bỏ qua khi entity được tạo từ chỗ khác: job, seed, test).

### B. FluentValidation — cú pháp (buổi 44)

```csharp
public class AddTicketTypeRequestValidator : AbstractValidator<AddTicketTypeRequest>
{
    public AddTicketTypeRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Price).InclusiveBetween(0, 9_999_999_999.99m);
        RuleFor(x => x.Quantity).InclusiveBetween(1, 100_000)
            .WithErrorCode("ticket_type.quantity.out_of_range")      // mã cho rule ngay trước nó
            .WithMessage("Quantity must be between 1 and 100000");
    }
}
```

| Rule | Ý nghĩa |
|---|---|
| `NotNull()` / `NotEmpty()` | Khác null / khác null, chuỗi rỗng, khoảng trắng, collection rỗng, giá trị mặc định |
| `Length(a, b)`, `MaximumLength(n)` | Độ dài chuỗi |
| `GreaterThan`, `InclusiveBetween`, `ExclusiveBetween` | So sánh / khoảng |
| `EmailAddress()`, `Matches(regex)`, `IsInEnum()` | Định dạng |
| `Must(x => ...)` / `MustAsync(async (x, ct) => ...)` | Tự viết điều kiện |
| `When(x => ...)` / `Unless(...)` | Chỉ áp rule khi điều kiện đúng |
| `RuleForEach(x => x.Items).SetValidator(new ItemValidator())` | Mỗi phần tử của danh sách (key lỗi `Items[0].Price`) |
| `Include(new OtherValidator())` | Gộp rule của validator khác |

- Mặc định **chạy hết mọi rule** và gom mọi lỗi; `.Cascade(CascadeMode.Stop)` (hoặc `RuleLevelCascadeMode`) dừng ở lỗi đầu của một property.
- Mã lỗi mặc định là tên validator: `NotEmptyValidator`, `MaximumLengthValidator`, `GreaterThanValidator`, `AsyncPredicateValidator` (đã thử) → đặt mã riêng bằng `WithErrorCode`.
- Rule dùng chung cho nhiều validator: extension method trên `IRuleBuilder<T, TProperty>` (TicketHub: `EventTitle()`, `EventVenue()`, `EventStartsAt(time)` cho cả tạo và sửa).
- Giá trị thay đổi theo thời gian → dạng lambda `GreaterThan(_ => time.GetUtcNow().UtcDateTime)`: tính lúc **validate**; `GreaterThan(DateTime.UtcNow)` chốt giá trị lúc **tạo validator**.

### C. Gắn vào Minimal API (buổi 44)

```csharp
// Đăng ký: quét assembly, mọi AbstractValidator<T> → IValidator<T> (mặc định Scoped)
builder.Services.AddValidatorsFromAssemblyContaining<CreateEventRequestValidator>();

// Endpoint filter: chạy trước handler
public class ValidationFilter<TRequest>(IValidator<TRequest> validator) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var request = context.Arguments.OfType<TRequest>().Single();
        var result = await validator.ValidateAsync(request, context.HttpContext.RequestAborted);
        return result.IsValid ? await next(context) : ToProblem(result.Errors);
    }
}

organizer.MapPost("/", ...).AddEndpointFilter<ValidationFilter<CreateEventRequest>>();
```

- MVC có gói `FluentValidation.AspNetCore` tự validate; Minimal API không có → tự viết filter (vài dòng) hoặc dùng gói cộng đồng `SharpGrip.FluentValidation.AutoValidation.Endpoints`.
- **Luôn `ValidateAsync`**: validator có rule async (`MustAsync`) mà gọi `Validate()` → `AsyncValidatorInvokedSynchronouslyException` → **500** (đã thử).
- Key lỗi mặc định là **tên C#** (`"Title"`), lệch với JSON client gửi (`"title"`) — FluentValidation `ToDictionary()` và cả validation có sẵn của .NET 10 đều vậy (đã thử) → đổi bằng `JsonNamingPolicy.CamelCase.ConvertName(...)` trong filter (giữ câu báo lỗi "'Title' must not be empty."); `ValidatorOptions.Global.PropertyNameResolver` cũng được nhưng đổi luôn tên trong câu báo lỗi thành `'title'`.

### D. Lỗi rõ ràng kèm mã lỗi chuẩn (buổi 44)

Response 400 sau buổi này (đã thử trên TicketHub):

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "One or more validation errors occurred.",
  "status": 400,
  "errors": {
    "title": ["'Title' must not be empty."],
    "venue": ["'Venue' must not be empty."],
    "startsAt": ["Event must start in the future"]
  },
  "errorCodes": {
    "title": ["event.title.required"],
    "venue": ["event.venue.required"],
    "startsAt": ["event.starts_at.not_in_future"]
  },
  "traceId": "00-838b1254709fc6f076ba77becb464583-196c1b8b7da51b8a-00"
}
```

- **Chuẩn**: RFC 9457 ProblemDetails / `HttpValidationProblemDetails` (`errors` theo field) — client nào cũng đọc được, giống lỗi của model binding / `ValidationProblem` ở mục 17.
- **Mã lỗi** (`errorCodes`, extension của ProblemDetails): client (web, mobile) so **mã** để hiện thông báo theo ngôn ngữ của mình / gắn đúng ô input; câu chữ tiếng Anh chỉ để người đọc log. Mã ổn định, chữ thường, dạng `<đối tượng>.<field>.<lỗi>`, gom một chỗ (`EventErrorCodes`).
- Câu báo lỗi mặc định **đổi theo ngôn ngữ máy chủ**: culture `vi-VN` → `'Title' không được rỗng.` (đã thử) → API đặt `ValidatorOptions.Global.LanguageManager.Enabled = false` cho thống nhất tiếng Anh (đã thử: culture `vi-VN` vẫn ra tiếng Anh).

### E. Validation có sẵn của .NET 10 (buổi 44)

.NET 10 thêm validation tự động cho Minimal API, dùng **DataAnnotations**:

```csharp
builder.Services.AddValidation();

public record DaRequest
{
    [Required, MaxLength(200)] public required string Title { get; init; }
    [Range(1, 1000)] public int Quantity { get; init; }
}
// Sai → 400 tự động (đã thử):
// "errors": { "Title": ["The field Title must be a string or array type with a maximum length of '200'."],
//             "Quantity": ["The field Quantity must be between 1 and 1000."] }
```

| | DataAnnotations + `AddValidation()` (.NET 10) | FluentValidation |
|---|---|---|
| Khai báo | Attribute trên DTO | Class validator riêng |
| Tự chạy | ✅ không cần filter | Cần filter (Minimal API) |
| Rule phức tạp (phụ thuộc nhau, `When`, async, cần service) | Hạn chế (`IValidatableObject`, attribute tự viết) | ✅ |
| DTO "sạch" (Application không gắn attribute) | ❌ | ✅ |
| Mã lỗi riêng | Không có sẵn | `WithErrorCode` |
| Thư viện ngoài | Không | Có (Apache-2.0) |

DTO nhỏ, rule đơn giản → DataAnnotations là đủ; TicketHub cần mã lỗi, rule dùng chung, rule theo thời gian (`TimeProvider`) → FluentValidation.

---

## 3. Code & Kịch Bản Thực Hành (Code & Verify)

### A. Validate request của ban tổ chức — TicketHub (buổi 44)

**Đã làm sẵn:**
- Package: `FluentValidation` 12.2.0 (Events.Application), `FluentValidation.DependencyInjectionExtensions` 12.2.0 (Api).
- `Events.Application/Validation/EventErrorCodes.cs`: hằng mã lỗi.
- `Events.Application/Validation/EventRequestValidators.cs`: khung `EventRuleExtensions` (3 rule dùng chung), `CreateEventRequestValidator` / `UpdateEventRequestValidator` (đã gọi 3 rule), khung `AddTicketTypeRequestValidator`.
- `Api/Validation/ValidationFilter.cs`: khung filter + `ToProblem`.
- `Program.cs`: `AddValidatorsFromAssemblyContaining<CreateEventRequestValidator>()`, `LanguageManager.Enabled = false`.
- `EventsEndpoints.cs`: gắn `ValidationFilter<...>` vào tạo sự kiện (**trước** `IdempotencyFilter`), sửa sự kiện, thêm hạng vé; `ProducesValidationProblem()` cho OpenAPI.

**Bạn viết** (`TODO (buổi #44)`):
1. `EventRuleExtensions`: `EventTitle`, `EventVenue`, `EventStartsAt` (rule + `WithErrorCode`).
2. `AddTicketTypeRequestValidator`: `Name`, `Price`, `Quantity`.
3. `ValidationFilter`: `ValidateAsync` → hợp lệ thì `next`, sai thì `ToProblem`; trong `ToProblem` dựng `errors` + `errorCodes` → `TypedResults.ValidationProblem(...)`.

> Chưa xong bước 1 thì 3 endpoint gắn filter trả 500: tạo filter cần `IValidator<T>`, dựng validator gọi extension còn `throw new NotImplementedException()`.

Chạy thử bằng `TicketHub.Api.http` (cần Identity 7026 để lấy token, `tickethub-db` + `tickethub-redis`).

**Đoán trước khi chạy:**
1. Bản **chưa có validator**: tạo sự kiện với `title` dài 250 ký tự → mã gì? Thêm hạng vé `price` = 100.000.000.000 → mã gì?
2. Bản chưa có validator: `{"title":"","venue":"","startsAt":"2020-01-01T00:00:00Z"}` → bao nhiêu lỗi trong response? Còn `{"title":"Có tên","venue":"", ...ngày tương lai}`?
3. **Sau khi code**: gửi lại request câu 2 → bao nhiêu lỗi? Key trong `errors` là `"title"` hay `"Title"`? Nếu `ToProblem` dùng thẳng `result.ToDictionary()` thì sao?
4. Sau khi code: body **thiếu hẳn** field `venue` (`{"title":"x","startsAt":"..."}`) → ai trả lỗi, validator hay chỗ khác? Response có `errorCodes` không?
5. Sau khi code: gửi request sai kèm `Idempotency-Key: k1` (→ 400), sửa body cho đúng rồi gửi lại **cùng** `k1` → 201, 400 hay 422?
6. Nếu filter gọi `validator.Validate(request)` (đồng bộ) và sau này validator có thêm `MustAsync` (vd. kiểm tra tên trùng trong DB) → chuyện gì xảy ra?
7. Bỏ dòng `LanguageManager.Enabled = false` và chạy TicketHub trên máy cài Windows tiếng Việt (culture `vi-VN`) → câu báo lỗi của `NotEmpty` ra sao?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. Cả hai **500** — lỗi rơi xuống DB: `22001: value too long for type character varying(200)` và `22003: numeric field overflow`; không ai bắt `DbUpdateException` → `UnhandledExceptionHandler` → 500.
2. **Một** lỗi: `"title": "Business rule violated", "detail": "Title is required"` — Domain ném ở lỗi đầu tiên. `venue` rỗng → **201**, sự kiện được lưu với địa điểm rỗng (Domain không kiểm tra `Venue`).
3. **Ba** lỗi một lần: `title` (`event.title.required`), `venue` (`event.venue.required`), `startsAt` (`event.starts_at.not_in_future`); key **`"title"`** nhờ `JsonNamingPolicy.CamelCase`. Dùng `result.ToDictionary()` → key `"Title"`, `"Venue"`, `"StartsAt"` (tên C#) — lệch với JSON client gửi.
4. **Không phải validator**: bước đọc JSON ném `BadHttpRequestException` (thiếu property `required`) trước khi filter chạy → 400 `"title": "Invalid request"`, `"detail": "Failed to read parameter \"CreateEventRequest request\" from the request body as JSON."`, **không** có `errors` / `errorCodes`.
5. **201** — `ValidationFilter` đứng ngoài `IdempotencyFilter` → request sai bị chặn trước khi chạm kho key, `k1` chưa từng được ghi. (Nếu đặt ngược thứ tự thì vẫn 201 vì `IdempotencyFilter` xóa key khi kết quả không phải 2xx — nhưng tốn một lần ghi / xóa Redis.)
6. **500** — `AsyncValidatorInvokedSynchronouslyException: Validator "..." contains asynchronous rules but was invoked synchronously. Please call ValidateAsync rather than Validate.` (đã thử). Luôn dùng `ValidateAsync` trong filter.
7. Ra **tiếng Việt**: `'Title' không được rỗng.` (đã thử với culture `vi-VN`) — API thành nửa Anh nửa Việt tùy máy chủ. Giữ `LanguageManager.Enabled = false`; client hiển thị theo `errorCodes`.

</details>

---

## 4. Bẫy thường gặp & Best Practices (Gotchas)

### A. Chỉ dựa vào Domain / DB để kiểm tra input (buổi 44)

Domain báo từng lỗi một (người dùng sửa xong lại gặp lỗi tiếp), field không được kiểm tra thì lọt (`venue` rỗng), vượt giới hạn cột thì thành 500. Validator báo đủ một lần, có mã; domain giữ quy tắc theo trạng thái.

### B. Giới hạn trong validator lệch cấu hình cột (buổi 44)

`MaximumLength(250)` trong validator nhưng cột `varchar(200)` → vẫn 500. Đặt hằng số dùng chung (`TitleMaxLength = 200`) và đối chiếu với `HasMaxLength` / `HasPrecision`.

### C. Gọi `Validate()` khi có rule async (buổi 44)

`AsyncValidatorInvokedSynchronouslyException` → 500. Filter luôn `ValidateAsync(request, RequestAborted)`.

### D. Key lỗi theo tên C# (buổi 44)

`"Title"` thay vì `"title"` → frontend không gắn được lỗi vào ô input. Đổi sang camelCase trong filter.

### E. Câu báo lỗi đổi theo ngôn ngữ máy chủ (buổi 44)

Cùng code, máy dev tiếng Anh ra "must not be empty", server tiếng Việt ra "không được rỗng". Tắt `LanguageManager` (hoặc đặt `Culture` cố định); client dùng mã lỗi.

### F. Validator đọc DB cho mọi thứ (buổi 44)

`MustAsync` kiểm tra trùng tên, tồn tại khóa ngoại... → validator chậm, chạy trước cả kiểm quyền, trùng việc với domain / `UNIQUE`. Validator cho hình dạng input; kiểm tra phụ thuộc dữ liệu để use case / domain / ràng buộc DB lo (DB vẫn là lớp cuối cho race condition).

---

## 5. Câu hỏi tự vấn kiểm tra (Self-Check Q&A)

**Câu hỏi 1 (buổi 44): Dữ liệu sai được chặn ở những lớp nào (binding, validator, domain, DB)? Mỗi lớp nên kiểm tra gì? Vì sao đã có validator mà domain vẫn giữ kiểm tra?**

- **Trả lời**:
  - **Binding** (đọc JSON): JSON hỏng, sai kiểu (`"price": "abc"`), thiếu property `required` → 400 "Invalid request", không có `errors` / mã.
  - **Validator**: hình dạng input **không cần dữ liệu / trạng thái**: rỗng, quá dài (khớp `varchar`), ngoài khoảng (khớp `numeric(12,2)`), sai định dạng, ngày quá khứ → báo **mọi** lỗi một lần, theo field, kèm mã.
  - **Domain**: quy tắc **phụ thuộc trạng thái / dữ liệu đã có**: chỉ sửa khi còn nháp, tên hạng vé không trùng, publish phải có hạng vé, không hủy hai lần.
  - **DB**: lớp cuối — kiểu / độ dài cột, `NOT NULL`, `UNIQUE`, khóa ngoại; bắt cả trường hợp hai request **đồng thời** mà các lớp trên đều cho qua (race condition).
  - **Vì sao domain vẫn giữ kiểm tra**: (1) validator chỉ thấy request, không biết trạng thái entity (sự kiện có còn nháp không); (2) **phòng thủ nhiều lớp** — entity có thể được tạo / sửa từ đường khác không đi qua filter (background job, seed, test, endpoint khác, sau này consumer của message broker) → bất biến phải nằm trong chính entity (`Event.Create`, `Publish`) để không đường nào tạo được entity sai; (3) validator có thể bị gỡ / quên gắn vào endpoint mới.
  - *Nhận xét:* bốn lớp đúng. Lý do giữ kiểm tra ở domain mới nêu một ý (validator không biết trạng thái); thiếu ý quan trọng hơn: entity phải tự bảo vệ bất biến vì có nhiều đường tạo / sửa entity không qua validator.

**Câu hỏi 2 (buổi 44): "Lỗi rõ ràng kèm mã lỗi chuẩn" nghĩa là response trông thế nào? Vì sao cần mã lỗi khi đã có câu báo lỗi?**

- **Trả lời**:
  - **Response**: status **400**, thân là **ProblemDetails** chuẩn RFC 9457 (`HttpValidationProblemDetails`): `type`, `title`, `status`, `traceId`; `errors` gom **theo field** (key camelCase khớp JSON client gửi), **mọi** lỗi trong một lần; extension `errorCodes` cùng cấu trúc với mã ổn định (`event.title.required`). "Chuẩn" = định dạng mọi client / thư viện đã biết đọc, giống lỗi binding / `ValidationProblem` khác của API.
  - **Vì sao cần mã lỗi**: (1) **đa ngôn ngữ** — client tự hiện câu theo ngôn ngữ người dùng từ mã, server chỉ trả tiếng Anh; (2) **ổn định** — câu chữ có thể sửa (sửa chính tả, đổi cách nói) mà client không vỡ, còn so chuỗi câu báo lỗi thì vỡ; (3) client **xử lý theo mã**: gắn lỗi vào đúng ô input, bật hành vi riêng (vd. `event.starts_at.not_in_future` → mở lại date picker); (4) **thống kê / giám sát**: đếm lỗi theo mã trên log (Seq) để biết người dùng hay sai ở đâu; (5) tài liệu API liệt kê được danh sách mã.
  - *Nhận xét:* đúng ý chính (có cả mã lẫn câu; mã phục vụ đa ngôn ngữ). Thiếu: response theo chuẩn ProblemDetails, lỗi gom theo field và trả đủ một lần, và các lý do khác của mã lỗi — ổn định khi câu chữ đổi, client xử lý theo mã, thống kê lỗi.

**Câu hỏi 3 (buổi 44): Gắn FluentValidation vào Minimal API thế nào? So với validation DataAnnotations có sẵn của .NET 10 thì chọn cái nào cho TicketHub, vì sao?**

- **Trả lời**:
  - **Gắn vào Minimal API**: (1) `builder.Services.AddValidatorsFromAssemblyContaining<CreateEventRequestValidator>()` (gói `FluentValidation.DependencyInjectionExtensions`) — quét assembly, mọi `AbstractValidator<T>` thành `IValidator<T>` (Scoped); (2) `ValidationFilter<TRequest>` (`IEndpointFilter`) lấy request trong `context.Arguments`, **`ValidateAsync`** (không `Validate` — rule async → 500), hợp lệ thì `next`, sai thì `TypedResults.ValidationProblem(errors, extensions: errorCodes)` với key camelCase; (3) `.AddEndpointFilter<ValidationFilter<CreateEventRequest>>()` trên từng endpoint, đặt **trước** `IdempotencyFilter` để request sai không chạm kho key. Minimal API không có tự validate như gói `FluentValidation.AspNetCore` (MVC) → tự viết filter hoặc dùng gói cộng đồng.
  - **DataAnnotations (.NET 10, `AddValidation()`)**: attribute trên DTO, tự chạy không cần filter, đủ cho DTO nhỏ / rule đơn giản; nhưng rule phức tạp hạn chế, không có mã lỗi riêng, DTO trong Application bị gắn attribute, key lỗi cũng là tên C#.
  - **TicketHub chọn FluentValidation**: cần **mã lỗi** (`WithErrorCode`), **rule dùng chung** cho tạo / sửa (`EventTitle()`...), rule **theo thời gian** (`GreaterThan(_ => time.GetUtcNow()...)` với `TimeProvider` tiêm qua DI — test được), sau này rule async / `When`; Apache-2.0, không vướng license như AutoMapper.
  - *Nhận xét:* đúng cả ba ý chính (đăng ký, gắn filter, khi nào chọn cái nào). Bổ sung: bên trong filter phải dùng `ValidateAsync` và trả `ValidationProblem` có `errorCodes` + key camelCase; thứ tự filter (validation trước idempotency); DataAnnotations của .NET 10 tự chạy không cần filter.

---

## 6. Các buổi trong mục

- [x] **Buổi 44:** FluentValidation: validate request model *(mục 2.A–E, 3.A, 4.A–F · làm trên TicketHub)*
