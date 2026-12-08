# Validation với FluentValidation — Sổ tay tra cứu (Mục 20)

> Ôn nhanh: lý thuyết ngắn, cú pháp, ví dụ, sơ đồ. Bài học chi tiết và thực hành: [README.md](README.md). Code thật: repo `D:\MyData\MyProjects\TicketHub` (`Events.Application/Validation/`, `Api/Validation/ValidationFilter.cs`).
>
> Phiên bản: .NET 10, `FluentValidation` 12.2.0, `FluentValidation.DependencyInjectionExtensions` 12.2.0 (Apache-2.0), `Microsoft.Extensions.TimeProvider.Testing` 10.0.0.

## Mục lục

- [1. Dữ liệu sai bị chặn ở đâu](#1-dữ-liệu-sai-bị-chặn-ở-đâu)
- [2. Validator đầu tiên](#2-validator-đầu-tiên)
- [3. Rule có sẵn](#3-rule-có-sẵn)
- [4. Câu báo lỗi, mã lỗi, tên field](#4-câu-báo-lỗi-mã-lỗi-tên-field)
- [5. Điều kiện, danh sách, gộp, dừng sớm](#5-điều-kiện-danh-sách-gộp-dừng-sớm)
- [6. Rule dùng chung và rule theo thời gian](#6-rule-dùng-chung-và-rule-theo-thời-gian)
- [7. Rule async](#7-rule-async)
- [8. Gắn vào Minimal API](#8-gắn-vào-minimal-api)
- [9. Response lỗi chuẩn](#9-response-lỗi-chuẩn)
- [10. Unit test validator](#10-unit-test-validator)
- [11. DataAnnotations của .NET 10](#11-dataannotations-của-net-10)
- [12. Bẫy hay gặp](#12-bẫy-hay-gặp)
- [13. Câu hỏi phỏng vấn hay gặp](#13-câu-hỏi-phỏng-vấn-hay-gặp)

---

## 1. Dữ liệu sai bị chặn ở đâu

```mermaid
flowchart LR
    R["Request JSON"] --> B["Binding"]
    B --> V["Validator"]
    V --> D["Domain"]
    D --> DB["Database"]
    B -- "JSON hỏng, sai kiểu, thiếu required" --> E1["400 Invalid request"]
    V -- "rỗng, quá dài, ngoài khoảng" --> E2["400 ValidationProblem: mọi lỗi + mã"]
    D -- "sai trạng thái" --> E3["400 Business rule violated: 1 lỗi"]
    DB -- "vượt cột, trùng UNIQUE" --> E4["500 nếu không ai bắt"]
```

| Lớp | Kiểm tra | Ví dụ TicketHub |
|---|---|---|
| Binding | Cú pháp JSON, kiểu, property `required` có mặt | Thiếu field `venue` → 400 "Invalid request" |
| **Validator** | Hình dạng input, **không cần dữ liệu / trạng thái** | `title` rỗng, > 200 ký tự, ngày quá khứ |
| Domain | Quy tắc theo trạng thái | Chỉ sửa khi còn nháp, tên hạng vé không trùng |
| DB | Lớp cuối, cả race condition | `varchar(200)`, `numeric(12,2)`, `UNIQUE` |

Trước / sau khi có validator (đã chạy trên TicketHub):

| Request | Trước | Sau |
|---|---|---|
| `title` 250 ký tự | **500** (`22001 value too long`) | 400 `event.title.too_long` |
| `price` 100 tỷ | **500** (`22003 numeric field overflow`) | 400 `ticket_type.price.out_of_range` |
| `title` + `venue` rỗng, ngày quá khứ | 400, **1 lỗi** | 400, **3 lỗi** một lần |
| `venue` rỗng | **201 — lưu luôn** | 400 `event.venue.required` |

Domain **vẫn giữ** kiểm tra: entity có thể được tạo từ đường không qua validator (job, seed, test, endpoint quên gắn filter, consumer message).

---

## 2. Validator đầu tiên

```bash
dotnet add package FluentValidation --version 12.2.0
dotnet add package FluentValidation.DependencyInjectionExtensions --version 12.2.0   # project đăng ký DI
```

```csharp
public class AddTicketTypeRequestValidator : AbstractValidator<AddTicketTypeRequest>
{
    public AddTicketTypeRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Price).InclusiveBetween(0, 9_999_999_999.99m);
        RuleFor(x => x.Quantity).InclusiveBetween(1, 100_000);
    }
}

var result = await validator.ValidateAsync(request, ct);
result.IsValid;            // bool
result.Errors;             // List<ValidationFailure>: PropertyName, ErrorMessage, ErrorCode, AttemptedValue
result.ToDictionary();     // { "Name": ["..."] } — key tên C#
```

Mặc định chạy **mọi** rule và gom **mọi** lỗi.

---

## 3. Rule có sẵn

| Rule | Ý nghĩa | Mã mặc định |
|---|---|---|
| `NotNull()` | Khác null | `NotNullValidator` |
| `NotEmpty()` | Khác null, `""`, khoảng trắng, collection rỗng, `default` | `NotEmptyValidator` |
| `Empty()`, `Null()` | Ngược lại | |
| `Length(min, max)`, `MinimumLength`, `MaximumLength` | Độ dài chuỗi | `MaximumLengthValidator`... |
| `Equal`, `NotEqual` | So sánh với giá trị / property khác | |
| `GreaterThan`, `GreaterThanOrEqualTo`, `LessThan`, `LessThanOrEqualTo` | So sánh | `GreaterThanValidator`... |
| `InclusiveBetween(a, b)`, `ExclusiveBetween` | Khoảng | `InclusiveBetweenValidator` |
| `EmailAddress()` | Định dạng email (kiểm tra đơn giản) | |
| `Matches(regex)` | Regex | |
| `IsInEnum()`, `IsEnumName(typeof(T))` | Giá trị enum hợp lệ | |
| `PrecisionScale(12, 2, false)` | Số chữ số / phần thập phân | |
| `Must(x => ...)` | Tự viết điều kiện | `PredicateValidator` |
| `MustAsync(async (x, ct) => ...)` | Điều kiện async | `AsyncPredicateValidator` |

---

## 4. Câu báo lỗi, mã lỗi, tên field

```csharp
RuleFor(x => x.Quantity)
    .InclusiveBetween(1, 100_000)
        .WithErrorCode("ticket_type.quantity.out_of_range")          // mã cho rule NGAY TRƯỚC
        .WithMessage("{PropertyName} must be 1-100000, got {PropertyValue}")
    .WithName("Số lượng");                                           // đổi {PropertyName} trong câu
```

| Placeholder | Giá trị |
|---|---|
| `{PropertyName}` | Tên field (hoặc `WithName`) |
| `{PropertyValue}` | Giá trị client gửi |
| `{MaxLength}`, `{TotalLength}`, `{From}`, `{To}`, `{ComparisonValue}` | Theo từng rule |

Đã thử: `"{PropertyName} must be > 0, got {PropertyValue}"` → `Quantity must be > 0, got 0`.

Ngôn ngữ câu mặc định theo **culture máy chủ** (`vi-VN` → `'Title' không được rỗng.`). Cố định:

```csharp
ValidatorOptions.Global.LanguageManager.Enabled = false;     // luôn tiếng Anh
// hoặc ValidatorOptions.Global.LanguageManager.Culture = new CultureInfo("en");
```

---

## 5. Điều kiện, danh sách, gộp, dừng sớm

```csharp
public class OrderValidator : AbstractValidator<Order>
{
    public OrderValidator()
    {
        // Chỉ kiểm tra khi điều kiện đúng
        RuleFor(x => x.Coupon).NotEmpty().When(x => x.Tier == "VIP").WithMessage("VIP order needs a coupon");

        // Mỗi phần tử của danh sách — key lỗi "Lines[0].Quantity"
        RuleForEach(x => x.Lines).SetValidator(new LineValidator());

        // Dừng ở lỗi đầu của property này (rỗng thì không báo thêm "quá ngắn")
        RuleFor(x => x.Customer).Cascade(CascadeMode.Stop).NotEmpty().MinimumLength(3);

        // Gộp rule của validator khác cùng kiểu
        Include(new OrderBaseRules());
    }
}
```

| Cú pháp | Tác dụng |
|---|---|
| `.When(x => ...)` / `.Unless(...)` | Áp cho rule ngay trước (hoặc cả chuỗi tùy `ApplyConditionTo`) |
| `When(x => ..., () => { RuleFor... })` | Nhóm nhiều rule |
| `RuleForEach(x => x.Items)` | Từng phần tử; `.SetValidator(...)` cho object |
| `Include(new OtherValidator())` | Gộp rule — **trùng** property với `RuleFor` khác → 2 lỗi giống nhau (đã thử) |
| `.Cascade(CascadeMode.Stop)` | Dừng ở lỗi đầu của một rule; `RuleLevelCascadeMode = Stop` cho cả class |

---

## 6. Rule dùng chung và rule theo thời gian

```csharp
public static class EventRuleExtensions
{
    public static IRuleBuilderOptions<T, string> EventTitle<T>(this IRuleBuilder<T, string> rule)
        => rule.NotEmpty().WithErrorCode(EventErrorCodes.TitleRequired)
               .MaximumLength(200).WithErrorCode(EventErrorCodes.TitleTooLong);

    public static IRuleBuilderOptions<T, DateTime> EventStartsAt<T>(this IRuleBuilder<T, DateTime> rule, TimeProvider time)
        => rule.GreaterThan(_ => time.GetUtcNow().UtcDateTime)        // lambda: tính lúc VALIDATE
               .WithMessage("Event must start in the future")
               .WithErrorCode(EventErrorCodes.StartsAtNotInFuture);
}

public class CreateEventRequestValidator : AbstractValidator<CreateEventRequest>
{
    public CreateEventRequestValidator(TimeProvider time)            // DI tiêm TimeProvider
    {
        RuleFor(x => x.Title).EventTitle();
        RuleFor(x => x.StartsAt).EventStartsAt(time);
    }
}
```

| Viết | "Bây giờ" là lúc |
|---|---|
| `GreaterThan(_ => time.GetUtcNow().UtcDateTime)` | Mỗi lần validate ✅ |
| `GreaterThan(DateTime.UtcNow)` | Tạo validator (Scoped → mỗi request; Singleton → **mãi mãi**) |

Mã lỗi gom một chỗ, dạng `<đối tượng>.<field>.<lỗi>`:

```csharp
public static class EventErrorCodes
{
    public const string TitleRequired = "event.title.required";
    public const string TitleTooLong = "event.title.too_long";
    public const string StartsAtNotInFuture = "event.starts_at.not_in_future";
}
```

---

## 7. Rule async

```csharp
RuleFor(x => x.Title)
    .MustAsync(async (title, ct) => !await events.TitleExistsAsync(title, ct))
    .WithMessage("Title already used");

await validator.ValidateAsync(request, ct);   // ✅
validator.Validate(request);                  // ❌ AsyncValidatorInvokedSynchronouslyException → 500 (đã thử)
```

Kiểm tra cần DB (trùng tên, tồn tại) → cân nhắc để use case / domain / `UNIQUE` lo: validator chạy trước cả kiểm quyền, và `UNIQUE` mới chặn được hai request đồng thời.

---

## 8. Gắn vào Minimal API

```csharp
// Program.cs — quét assembly: AbstractValidator<T> → IValidator<T> (Scoped)
builder.Services.AddValidatorsFromAssemblyContaining<CreateEventRequestValidator>();
ValidatorOptions.Global.LanguageManager.Enabled = false;
```

```csharp
public class ValidationFilter<TRequest>(IValidator<TRequest> validator) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var request = context.Arguments.OfType<TRequest>().Single();
        var result = await validator.ValidateAsync(request, context.HttpContext.RequestAborted);
        return result.IsValid ? await next(context) : ToProblem(result.Errors);
    }

    private static IResult ToProblem(IEnumerable<ValidationFailure> failures)
    {
        var byField = failures.GroupBy(f => JsonNamingPolicy.CamelCase.ConvertName(f.PropertyName)).ToList();
        var errors = byField.ToDictionary(g => g.Key, g => g.Select(f => f.ErrorMessage).ToArray());
        var errorCodes = byField.ToDictionary(g => g.Key, g => g.Select(f => f.ErrorCode).ToArray());
        return TypedResults.ValidationProblem(errors, extensions: new Dictionary<string, object?> { ["errorCodes"] = errorCodes });
    }
}
```

```csharp
organizer.MapPost("/", CreateEvent)
    .AddEndpointFilter<ValidationFilter<CreateEventRequest>>()       // thêm trước = chạy trước (bọc ngoài)
    .AddEndpointFilter<IdempotencyFilter<CreateEventRequest>>()
    .ProducesValidationProblem();                                    // OpenAPI: 400 HttpValidationProblemDetails
```

```mermaid
sequenceDiagram
    participant C as Client
    participant VF as ValidationFilter
    participant IF as IdempotencyFilter
    participant H as Handler
    C->>VF: POST /events (title rỗng)
    VF-->>C: 400 errors + errorCodes
    C->>VF: POST /events (đúng)
    VF->>IF: hợp lệ
    IF->>H: key mới
    H-->>C: 201
```

MVC có `FluentValidation.AspNetCore` tự validate; Minimal API tự viết filter (hoặc gói `SharpGrip.FluentValidation.AutoValidation.Endpoints`).

---

## 9. Response lỗi chuẩn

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
  "traceId": "00-776dedde2a4b987bbb44b0565d98d116-8379afaba81c2a20-00"
}
```

| Thành phần | Vì sao |
|---|---|
| ProblemDetails (RFC 9457) | Định dạng chuẩn mọi client đọc được |
| `errors` theo field, key camelCase | Gắn lỗi vào đúng ô input; khớp JSON client gửi |
| Mọi lỗi một lần | Người dùng sửa một lượt |
| `errorCodes` | Đa ngôn ngữ, ổn định khi câu chữ đổi, client xử lý theo mã, thống kê lỗi |
| `traceId` | Tìm log trên Seq |

---

## 10. Unit test validator

```csharp
using FluentValidation.TestHelper;
using Microsoft.Extensions.Time.Testing;      // package Microsoft.Extensions.TimeProvider.Testing

var time = new FakeTimeProvider(new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero));
var validator = new CreateEventRequestValidator(time);

var result = validator.TestValidate(new CreateEventRequest { Title = "", Venue = "HN", StartsAt = new DateTime(2026, 12, 31) });
result.ShouldHaveValidationErrorFor(x => x.Title).WithErrorCode(EventErrorCodes.TitleRequired);
result.ShouldHaveValidationErrorFor(x => x.StartsAt);
result.ShouldNotHaveValidationErrorFor(x => x.Venue);

time.Advance(TimeSpan.FromDays(200));         // tua tới — ngày hợp lệ hôm qua có thể thành quá khứ
```

- `ShouldHaveValidationErrorFor("Lines[0].Quantity")` cho phần tử danh sách.
- `ShouldNotHaveAnyValidationErrors()` → sai thì `ValidationTestException` liệt kê lỗi (đã thử).
- `FakeTimeProvider` **chỉ tua tới**: `Advance` âm → `ArgumentOutOfRangeException` (đã thử) → muốn mốc khác thì tạo `FakeTimeProvider` mới.

---

## 11. DataAnnotations của .NET 10

```csharp
builder.Services.AddValidation();             // Minimal API tự validate, không cần filter

public record DaRequest
{
    [Required, MaxLength(200)] public required string Title { get; init; }
    [Range(1, 1000)] public int Quantity { get; init; }
}
// → 400: "errors": { "Title": ["The field Title must be a string or array type with a maximum length of '200'."],
//                    "Quantity": ["The field Quantity must be between 1 and 1000."] }   (đã thử, key tên C#)
```

| | DataAnnotations (.NET 10) | FluentValidation |
|---|---|---|
| Khai báo | Attribute trên DTO | Class riêng |
| Tự chạy | ✅ | Cần filter |
| Rule phức tạp / `When` / async / cần service | Hạn chế | ✅ |
| Mã lỗi riêng | ❌ | `WithErrorCode` |
| DTO sạch | ❌ | ✅ |
| Thư viện ngoài | Không | Có (Apache-2.0) |

DTO nhỏ, rule đơn giản → DataAnnotations; cần mã lỗi, rule dùng chung / theo thời gian → FluentValidation (TicketHub).

---

## 12. Bẫy hay gặp

| Bẫy | Hậu quả | Cách đúng |
|---|---|---|
| Chỉ dựa vào Domain / DB | 1 lỗi mỗi lần, field lọt, vượt cột → 500 | Validator báo đủ; domain giữ quy tắc trạng thái |
| Giới hạn validator lệch cột DB | Vẫn 500 | Hằng số dùng chung, đối chiếu `HasMaxLength` / `HasPrecision` |
| `Validate()` khi có rule async | `AsyncValidatorInvokedSynchronouslyException` → 500 | `ValidateAsync` |
| Key lỗi tên C# (`"Title"`) | Frontend không gắn được vào ô input | `JsonNamingPolicy.CamelCase.ConvertName` |
| Câu báo lỗi theo culture máy chủ | API nửa Anh nửa Việt | `LanguageManager.Enabled = false`; client dùng mã |
| `GreaterThan(DateTime.UtcNow)` | "Bây giờ" bị chốt lúc tạo validator | Lambda + `TimeProvider` |
| `WithErrorCode` đặt sai chỗ | Mã gắn nhầm rule | Đặt ngay sau rule nó mô tả |
| `Include` + `RuleFor` trùng property | Lỗi lặp hai lần | Mỗi rule một chỗ |
| Validator đọc DB cho mọi thứ | Chậm, chạy trước kiểm quyền, không chặn được race | Để use case / domain / `UNIQUE` |
| Quên gắn filter vào endpoint mới | Request sai lọt vào | Domain vẫn giữ bất biến; test endpoint |
| Tưởng validator bắt thiếu field `required` | Binding chặn trước → không có `errorCodes` | Biết hai loại 400 khác nhau |

---

## 13. Câu hỏi phỏng vấn hay gặp

**Câu 1: Validation input nên đặt ở tầng nào? Đã có validator thì domain còn cần kiểm tra không?**
Nhiều lớp: binding (cú pháp JSON, kiểu, `required`) → validator (hình dạng input, không cần dữ liệu / trạng thái) → domain (quy tắc theo trạng thái) → DB (lớp cuối: độ dài cột, `UNIQUE`, cả race condition). Domain vẫn giữ kiểm tra vì entity có thể được tạo từ đường không qua validator: job, seed, test, consumer message, endpoint quên gắn filter. → xem [mục 1](#1-dữ-liệu-sai-bị-chặn-ở-đâu)

**Câu 2: Không có validator thì có chuyện gì? (ví dụ thực tế)**
Trong TicketHub trước khi thêm validator: `title` 250 ký tự → 500 (`22001 value too long`), `price` 100 tỷ → 500 (`numeric field overflow`), `venue` rỗng → 201 lưu luôn, nhiều lỗi chỉ báo từng cái một. Sau khi thêm: 400 kèm đủ lỗi + mã lỗi trong một lần. → xem [mục 1](#1-dữ-liệu-sai-bị-chặn-ở-đâu)

**Câu 3: FluentValidation và DataAnnotations khác nhau thế nào? Khi nào dùng cái nào?**
DataAnnotations: attribute trên DTO; .NET 10 có `AddValidation()` để Minimal API tự validate; hợp DTO nhỏ, rule đơn giản. FluentValidation: class riêng, DTO sạch, rule phức tạp / `When` / async / cần service, có `WithErrorCode`, dễ unit test; Minimal API cần tự gắn filter. → xem [mục 11](#11-dataannotations-của-net-10)

**Câu 4: `NotNull()` và `NotEmpty()` khác nhau thế nào?**
`NotNull()` chỉ chặn null. `NotEmpty()` chặn null, `""`, chuỗi toàn khoảng trắng, collection rỗng và giá trị `default` (vd. `0`, `Guid.Empty`). → xem [mục 3](#3-rule-có-sẵn)

**Câu 5: Mặc định FluentValidation dừng ở lỗi đầu hay gom hết lỗi? Muốn dừng sớm thì sao?**
Mặc định chạy mọi rule và gom mọi lỗi → người dùng sửa một lượt. Muốn dừng ở lỗi đầu của một property (rỗng thì không báo thêm "quá ngắn"): `.Cascade(CascadeMode.Stop)`; cho cả class: `RuleLevelCascadeMode = CascadeMode.Stop`. → xem [mục 5](#5-điều-kiện-danh-sách-gộp-dừng-sớm)

**Câu 6: Làm sao validate một danh sách con và rule có điều kiện?**
`RuleForEach(x => x.Lines).SetValidator(new LineValidator())` → key lỗi dạng `Lines[0].Quantity`. Điều kiện: `.When(x => ...)` / `.Unless(...)`, hoặc `When(x => ..., () => { RuleFor... })` cho cả nhóm rule. → xem [mục 5](#5-điều-kiện-danh-sách-gộp-dừng-sớm)

**Câu 7: Viết `RuleFor(x => x.StartsAt).GreaterThan(DateTime.UtcNow)` có vấn đề gì?**
"Bây giờ" bị chốt lúc tạo validator: Scoped thì mỗi request, nhưng nếu validator là Singleton thì chốt mãi mãi. Đúng: dùng lambda + `TimeProvider` để tính lúc validate, và test được bằng `FakeTimeProvider`.
```csharp
rule.GreaterThan(_ => time.GetUtcNow().UtcDateTime)
```
→ xem [mục 6](#6-rule-dùng-chung-và-rule-theo-thời-gian)

**Câu 8: Có rule `MustAsync` mà gọi `validator.Validate(...)` thì sao? Có nên kiểm "tên đã tồn tại" trong validator?**
Ném `AsyncValidatorInvokedSynchronouslyException` → 500; phải dùng `ValidateAsync`. Kiểm tra cần DB nên cân nhắc để use case / domain / `UNIQUE` lo: validator chạy trước cả kiểm quyền, và chỉ `UNIQUE` mới chặn được hai request đồng thời. → xem [mục 7](#7-rule-async)

**Câu 9: Gắn FluentValidation vào Minimal API thế nào?**
Đăng ký `AddValidatorsFromAssemblyContaining<T>()` (validator là Scoped). Viết `IEndpointFilter` generic: lấy request từ `context.Arguments`, `ValidateAsync`, không hợp lệ → trả `ValidationProblem`; gắn bằng `.AddEndpointFilter<ValidationFilter<CreateEventRequest>>()`. Filter thêm trước chạy trước — TicketHub đặt validation trước idempotency. MVC thì có `FluentValidation.AspNetCore`. → xem [mục 8](#8-gắn-vào-minimal-api)

**Câu 10: Response lỗi validation nên có hình dạng thế nào?**
ProblemDetails (RFC 9457), status 400, `errors` nhóm theo field với key camelCase (khớp JSON client gửi, gắn được vào ô input), trả mọi lỗi một lần, thêm `errorCodes` (vd. `event.title.required`) để client đa ngôn ngữ và xử lý theo mã, kèm `traceId` để tìm log. → xem [mục 9](#9-response-lỗi-chuẩn)

**Câu 11: Vì sao nên có mã lỗi riêng (`WithErrorCode`) thay vì chỉ câu báo lỗi?**
Câu chữ đổi theo culture máy chủ (`vi-VN` ra tiếng Việt) và có thể sửa bất cứ lúc nào. Mã lỗi ổn định: client dịch đa ngôn ngữ, xử lý theo mã, thống kê lỗi. Bẫy: `WithErrorCode` gắn cho rule **ngay trước** nó. → xem [mục 4](#4-câu-báo-lỗi-mã-lỗi-tên-field)

**Câu 12: Unit test validator thế nào?**
Dùng `FluentValidation.TestHelper`: `validator.TestValidate(request)` rồi `ShouldHaveValidationErrorFor(x => x.Title).WithErrorCode(...)`, `ShouldNotHaveValidationErrorFor(...)`, `ShouldNotHaveAnyValidationErrors()`. Rule theo thời gian thì tiêm `FakeTimeProvider` (chỉ tua tới được). → xem [mục 10](#10-unit-test-validator)

**Câu 13: Client gửi body thiếu field `required`, tại sao response không có `errorCodes` như lỗi validator?**
Vì binding chặn trước khi validator chạy: JSON thiếu property `required` → `BadHttpRequestException` → 400 "Invalid request" (phải map sang 400, không thì thành 500). Có hai loại 400 khác nhau: lỗi binding và `ValidationProblem` của validator. → xem [mục 12](#12-bẫy-hay-gặp)
