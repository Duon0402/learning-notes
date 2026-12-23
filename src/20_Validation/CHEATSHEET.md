# Validation với FluentValidation — Sổ tay tra cứu (Mục 20)

> **Dùng khi:** cần nhớ lại các lớp kiểm tra dữ liệu, tra cú pháp FluentValidation, gắn validation vào Minimal API, dựng response 400 chuẩn, ôn phỏng vấn.
> **Phiên bản:** .NET 10 · `FluentValidation` 12.2.0 · `FluentValidation.DependencyInjectionExtensions` 12.2.0 (Apache-2.0) · `Microsoft.Extensions.TimeProvider.Testing` 10.0.0 (unit test).
> **Bài học đầy đủ + số đo thật:** [README.md](README.md) · **Code thật:** TicketHub — `Events.Application/Validation/` (`EventErrorCodes.cs`, `EventRequestValidators.cs`), `Api/Validation/ValidationFilter.cs`, `EventsEndpoints.cs`, `Program.cs`.

## Mục lục

- [0. Tra nhanh](#0-tra-nhanh)
- **Khái niệm**
  - [1. Dữ liệu sai bị chặn ở đâu](#1-dữ-liệu-sai-bị-chặn-ở-đâu)
  - [2. Validator và ValidationResult](#2-validator-và-validationresult)
  - [3. Rule có sẵn](#3-rule-có-sẵn)
  - [4. Câu báo lỗi, mã lỗi, tên field](#4-câu-báo-lỗi-mã-lỗi-tên-field)
  - [5. Điều kiện, danh sách, gộp, dừng sớm](#5-điều-kiện-danh-sách-gộp-dừng-sớm)
  - [6. Rule dùng chung và rule theo thời gian](#6-rule-dùng-chung-và-rule-theo-thời-gian)
  - [7. Rule async](#7-rule-async)
  - [8. Validation có sẵn của .NET 10 (DataAnnotations)](#8-validation-có-sẵn-của-net-10-dataannotations)
- **Thực hành**
  - [9. Đăng ký DI](#9-đăng-ký-di)
  - [10. Gắn vào Minimal API bằng endpoint filter](#10-gắn-vào-minimal-api-bằng-endpoint-filter)
  - [11. Response lỗi chuẩn](#11-response-lỗi-chuẩn)
  - [12. Unit test validator](#12-unit-test-validator)
  - [13. TicketHub: trước và sau validator](#13-tickethub-trước-và-sau-validator)
- **Tra cứu**
  - [14. Chọn cách validate nào](#14-chọn-cách-validate-nào)
  - [15. Bảng cấu hình hay dùng](#15-bảng-cấu-hình-hay-dùng)
  - [16. Bẫy hay gặp](#16-bẫy-hay-gặp)
  - [17. Câu hỏi phỏng vấn](#17-câu-hỏi-phỏng-vấn)
  - [18. Nguồn](#18-nguồn)

---

## 0. Tra nhanh

| Cần làm gì | Lệnh / API / cú pháp | Xem |
|---|---|---|
| Cài gói | `dotnet add package FluentValidation` + `FluentValidation.DependencyInjectionExtensions` | [2](#2-validator-và-validationresult) |
| Viết validator | `class X : AbstractValidator<T>` + `RuleFor(x => x.Prop).NotEmpty()...` | [2](#2-validator-và-validationresult) |
| Đăng ký mọi validator | `AddValidatorsFromAssemblyContaining<T>()` (mặc định Scoped) | [9](#9-đăng-ký-di) |
| Chạy validate | `await validator.ValidateAsync(request, ct)` — không dùng `Validate()` khi có rule async | [7](#7-rule-async) |
| Đặt mã lỗi riêng | `.WithErrorCode("event.title.required")` ngay sau rule | [4](#4-câu-báo-lỗi-mã-lỗi-tên-field) |
| Đổi câu báo lỗi | `.WithMessage("{PropertyName} ... {PropertyValue}")` | [4](#4-câu-báo-lỗi-mã-lỗi-tên-field) |
| Câu báo lỗi luôn tiếng Anh | `ValidatorOptions.Global.LanguageManager.Enabled = false` | [4](#4-câu-báo-lỗi-mã-lỗi-tên-field) |
| Rule có điều kiện | `.When(x => ...)` / `.Unless(...)` | [5](#5-điều-kiện-danh-sách-gộp-dừng-sớm) |
| Validate từng phần tử danh sách | `RuleForEach(x => x.Lines).SetValidator(new LineValidator())` | [5](#5-điều-kiện-danh-sách-gộp-dừng-sớm) |
| Dừng ở lỗi đầu của property | `.Cascade(CascadeMode.Stop)` | [5](#5-điều-kiện-danh-sách-gộp-dừng-sớm) |
| Rule dùng chung | Extension method trên `IRuleBuilder<T, TProperty>` | [6](#6-rule-dùng-chung-và-rule-theo-thời-gian) |
| So với "bây giờ" | `GreaterThan(_ => time.GetUtcNow().UtcDateTime)` + `TimeProvider` | [6](#6-rule-dùng-chung-và-rule-theo-thời-gian) |
| Validate trong Minimal API | `IEndpointFilter` + `.AddEndpointFilter<ValidationFilter<T>>()` | [10](#10-gắn-vào-minimal-api-bằng-endpoint-filter) |
| Trả 400 chuẩn có mã lỗi | `TypedResults.ValidationProblem(errors, extensions: { errorCodes })` | [11](#11-response-lỗi-chuẩn) |
| Key lỗi camelCase | `JsonNamingPolicy.CamelCase.ConvertName(f.PropertyName)` | [10](#10-gắn-vào-minimal-api-bằng-endpoint-filter) |
| Unit test | `validator.TestValidate(x).ShouldHaveValidationErrorFor(x => x.Title)` | [12](#12-unit-test-validator) |
| Validation có sẵn .NET 10 | `builder.Services.AddValidation()` + DataAnnotations | [8](#8-validation-có-sẵn-của-net-10-dataannotations) |

---

## 1. Dữ liệu sai bị chặn ở đâu

**Là gì** — Dữ liệu sai đi qua 4 lớp; mỗi lớp bắt một loại lỗi và trả lỗi theo cách riêng. Validator là lớp **chặn sớm và báo đủ**; domain vẫn giữ quy tắc của mình (phòng thủ nhiều lớp).

**Sơ đồ**

```mermaid
flowchart LR
    R["Request JSON"] --> B["1. Binding"]
    B --> V["2. Validator"]
    V --> D["3. Domain"]
    D --> DB["4. Database"]
    B -- "JSON hỏng, sai kiểu, thiếu required" --> E1["400 Invalid request"]
    V -- "rỗng, quá dài, ngoài khoảng" --> E2["400 ValidationProblem: mọi lỗi + mã"]
    D -- "sai trạng thái" --> E3["400 Business rule violated: 1 lỗi"]
    DB -- "vượt cột, trùng UNIQUE" --> E4["500 nếu không ai bắt"]
```

| Lớp | Bắt cái gì | Lỗi ra sao | Ví dụ TicketHub |
|---|---|---|---|
| 1. Binding | JSON hỏng, sai kiểu (`"price": "abc"`), thiếu property `required` | `BadHttpRequestException` → 400 "Invalid request" (mục 17) | Thiếu field `venue` |
| 2. **Validator** | Hình dạng input, **không cần đọc DB / trạng thái**: rỗng, quá dài, ngoài khoảng, sai định dạng, ngày quá khứ | 400 ValidationProblem: **mọi** lỗi, theo field, có mã | `title` rỗng, > 200 ký tự |
| 3. Domain | Quy tắc theo trạng thái | `DomainException` → 400 "Business rule violated", **một** lỗi | Chỉ sửa khi còn nháp, tên hạng vé không trùng, publish phải có hạng vé |
| 4. DB | Lớp cuối, cả race condition | `DbUpdateException` → **500** nếu không ai bắt | `varchar(200)`, `numeric(12,2)`, `UNIQUE` |

**Lưu ý**
- Domain **vẫn giữ** kiểm tra: (1) validator chỉ thấy request, không biết trạng thái entity; (2) entity có thể được tạo / sửa từ đường không qua validator (job, seed, test, consumer message, endpoint quên gắn filter); (3) validator có thể bị gỡ / quên gắn.
- DB là lớp duy nhất chặn được hai request **đồng thời** mà các lớp trên đều cho qua (`UNIQUE`).

→ README [2.A](README.md#a-dữ-liệu-sai-đi-qua-những-lớp-nào-buổi-44)

## 2. Validator và ValidationResult

**Là gì** — Một class kế thừa `AbstractValidator<T>`, khai báo rule trong constructor. Validator tách khỏi DTO → DTO "sạch", không gắn attribute.

**Cú pháp**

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
        RuleFor(x => x.Quantity).InclusiveBetween(1, 100_000)
            .WithErrorCode("ticket_type.quantity.out_of_range")
            .WithMessage("Quantity must be between 1 and 100000");
    }
}

var result = await validator.ValidateAsync(request, ct);
result.IsValid;            // bool
result.Errors;             // List<ValidationFailure>: PropertyName, ErrorMessage, ErrorCode, AttemptedValue, Severity
result.ToDictionary();     // { "Name": ["..."] } — key tên C#

await validator.ValidateAndThrowAsync(request, ct);   // sai → ném FluentValidation.ValidationException
```

**Lưu ý**
- Mặc định chạy **mọi** rule và gom **mọi** lỗi (người dùng sửa một lượt).
- `ValidateAndThrowAsync` hợp khi validate trong pipeline (MediatR behavior) rồi để exception handler map sang 400; ở endpoint filter thì trả `ValidationProblem` trực tiếp, không cần exception.
- FluentValidation 12 cần .NET 8 trở lên.

→ README [2.B](README.md#b-fluentvalidation--cú-pháp-buổi-44)

## 3. Rule có sẵn

| Rule | Ý nghĩa | Mã mặc định |
|---|---|---|
| `NotNull()` | Khác null | `NotNullValidator` |
| `NotEmpty()` | Khác null, `""`, khoảng trắng, collection rỗng, `default` (`0`, `Guid.Empty`) | `NotEmptyValidator` |
| `Empty()`, `Null()` | Ngược lại | |
| `Length(min, max)`, `MinimumLength`, `MaximumLength` | Độ dài chuỗi | `MaximumLengthValidator`... |
| `Equal`, `NotEqual` | So sánh với giá trị / property khác | |
| `GreaterThan`, `GreaterThanOrEqualTo`, `LessThan`, `LessThanOrEqualTo` | So sánh | `GreaterThanValidator`... |
| `InclusiveBetween(a, b)`, `ExclusiveBetween` | Khoảng | `InclusiveBetweenValidator` |
| `EmailAddress()` | Mặc định chỉ kiểm có `@` không ở đầu / cuối (giống `EmailAddressAttribute` của ASP.NET Core) | |
| `Matches(regex)` | Regex | |
| `IsInEnum()`, `IsEnumName(typeof(T))` | Giá trị enum hợp lệ | |
| `PrecisionScale(12, 2, false)` | Tổng chữ số / phần thập phân; tham số 3 = bỏ qua số 0 cuối | |
| `Must(x => ...)` | Tự viết điều kiện | `PredicateValidator` |
| `MustAsync(async (x, ct) => ...)` | Điều kiện async | `AsyncPredicateValidator` |

**Lưu ý** — Mã mặc định = tên class validator (đã thử: `NotEmptyValidator`, `MaximumLengthValidator`, `GreaterThanValidator`, `AsyncPredicateValidator`) → đặt mã riêng bằng `WithErrorCode`. `PrecisionScale(12, 2, ...)` khớp cột `numeric(12,2)`.

→ README [2.B](README.md#b-fluentvalidation--cú-pháp-buổi-44)

## 4. Câu báo lỗi, mã lỗi, tên field

**Cú pháp**

```csharp
RuleFor(x => x.Quantity)
    .InclusiveBetween(1, 100_000)
        .WithErrorCode("ticket_type.quantity.out_of_range")          // mã cho rule NGAY TRƯỚC
        .WithMessage("{PropertyName} must be 1-100000, got {PropertyValue}")
        .WithSeverity(Severity.Warning)                               // nhãn mức độ (mặc định Error)
    .WithName("Số lượng");                                           // đổi {PropertyName} trong câu
```

| Placeholder | Giá trị |
|---|---|
| `{PropertyName}` | Tên field (hoặc `WithName`) |
| `{PropertyValue}` | Giá trị client gửi |
| `{MaxLength}`, `{TotalLength}`, `{From}`, `{To}`, `{ComparisonValue}` | Theo từng rule |

| API | Đổi cái gì |
|---|---|
| `WithMessage` | Câu báo lỗi |
| `WithErrorCode` | `ErrorCode` (mặc định tên validator) |
| `WithName` | Tên hiển thị trong câu (`{PropertyName}`), **không** đổi `PropertyName` của lỗi |
| `OverridePropertyName` | `PropertyName` của lỗi (key trong dictionary) |
| `WithSeverity` | `Error` / `Warning` / `Info` — lỗi Warning vẫn nằm trong `Errors` |
| `WithState(x => ...)` | Gắn object tùy ý vào `CustomState` |

**Ví dụ** (đã thử) — `"{PropertyName} must be > 0, got {PropertyValue}"` → `Quantity must be > 0, got 0`.

**Ngôn ngữ câu báo lỗi** — mặc định theo **culture máy chủ**: `vi-VN` → `'Title' không được rỗng.` (đã thử). Cố định:

```csharp
ValidatorOptions.Global.LanguageManager.Enabled = false;     // luôn tiếng Anh (đã thử: vi-VN vẫn ra tiếng Anh)
// hoặc ValidatorOptions.Global.LanguageManager.Culture = new CultureInfo("en");
```

**Key lỗi** — `PropertyName` là **tên C#** (`"Title"`), lệch với JSON client gửi (`"title"`):

| Cách đổi sang camelCase | Câu báo lỗi |
|---|---|
| `JsonNamingPolicy.CamelCase.ConvertName(...)` trong filter (TicketHub) | Giữ `'Title' must not be empty.` |
| `ValidatorOptions.Global.PropertyNameResolver` | Đổi luôn thành `'title' must not be empty.` |

**Lưu ý** — Mã lỗi ổn định, chữ thường, dạng `<đối tượng>.<field>.<lỗi>`, gom một chỗ (`EventErrorCodes`). Client so **mã**, câu chữ tiếng Anh chỉ để người đọc log.

→ README [2.C](README.md#c-gắn-vào-minimal-api-buổi-44), [2.D](README.md#d-lỗi-rõ-ràng-kèm-mã-lỗi-chuẩn-buổi-44)

## 5. Điều kiện, danh sách, gộp, dừng sớm

**Cú pháp**

```csharp
public class OrderValidator : AbstractValidator<Order>
{
    public OrderValidator(IValidator<Line> lineValidator)            // v12: tiêm validator con qua constructor
    {
        // Chỉ kiểm tra khi điều kiện đúng
        RuleFor(x => x.Coupon).NotEmpty().When(x => x.Tier == "VIP").WithMessage("VIP order needs a coupon");

        // Mỗi phần tử của danh sách — key lỗi "Lines[0].Quantity"
        RuleForEach(x => x.Lines).SetValidator(lineValidator);

        // Object con không cần class riêng
        RuleFor(x => x.Address).ChildRules(a => a.RuleFor(y => y.City).NotEmpty());

        // Dừng ở lỗi đầu của property này (rỗng thì không báo thêm "quá ngắn")
        RuleFor(x => x.Customer).Cascade(CascadeMode.Stop).NotEmpty().MinimumLength(3);

        // Rule chỉ chạy khi rule trước đạt
        RuleFor(x => x.Email).NotEmpty().DependentRules(() => RuleFor(x => x.Email).EmailAddress());

        // Gộp rule của validator khác cùng kiểu
        Include(new OrderBaseRules());
    }
}
```

| Cú pháp | Tác dụng |
|---|---|
| `.When(x => ...)` / `.Unless(...)` | Áp cho mọi rule trước nó trong chuỗi (mặc định); `ApplyConditionTo.CurrentValidator` để chỉ áp rule ngay trước |
| `When(x => ..., () => { RuleFor... })` | Nhóm nhiều rule; `.Otherwise(...)` cho nhánh còn lại |
| `RuleForEach(x => x.Items)` | Từng phần tử; `.SetValidator(...)` cho object, `.ChildRules(...)` viết tại chỗ |
| `Include(new OtherValidator())` | Gộp rule — **trùng** property với `RuleFor` khác → 2 lỗi giống nhau (đã thử) |
| `.Cascade(CascadeMode.Stop)` | Dừng ở lỗi đầu của một rule; `RuleLevelCascadeMode = CascadeMode.Stop` cho cả class |
| `ClassLevelCascadeMode = CascadeMode.Stop` | Dừng cả validator khi một rule lỗi |
| `DependentRules(() => ...)` | Rule con chỉ chạy khi rule cha không lỗi |
| `RuleSet("Create", () => ...)` + `ValidateAsync(x, o => o.IncludeRuleSets("Create"))` | Nhóm rule chạy theo tình huống |
| `RuleFor(x => x).Custom((x, ctx) => ctx.AddFailure(...))` | Tự thêm lỗi, nhiều lỗi một lúc |

**Lưu ý** — FluentValidation 12 đã **bỏ** `CascadeMode.StopOnFirstFailure`, `AbstractValidator.CascadeMode`, `Transform`, `InjectValidator` → dùng `CascadeMode.Stop`, `ClassLevelCascadeMode` / `RuleLevelCascadeMode`, tiêm validator con qua constructor.

→ README [2.B](README.md#b-fluentvalidation--cú-pháp-buổi-44)

## 6. Rule dùng chung và rule theo thời gian

**Là gì** — Rule lặp ở nhiều validator (tạo và sửa sự kiện) → extension method trên `IRuleBuilder<T, TProperty>`. Rule so với "bây giờ" → tiêm `TimeProvider`, dùng dạng **lambda** để tính lúc validate.

**Cú pháp** (TicketHub)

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
        RuleFor(x => x.Venue).EventVenue();
        RuleFor(x => x.StartsAt).EventStartsAt(time);
    }
}

public static class EventErrorCodes
{
    public const string TitleRequired = "event.title.required";
    public const string TitleTooLong = "event.title.too_long";
    public const string StartsAtNotInFuture = "event.starts_at.not_in_future";
}
```

| Viết | "Bây giờ" là lúc |
|---|---|
| `GreaterThan(_ => time.GetUtcNow().UtcDateTime)` | Mỗi lần validate (đúng) |
| `GreaterThan(DateTime.UtcNow)` | Tạo validator (Scoped → mỗi request; Singleton → **mãi mãi**) |

**Lưu ý** — Giới hạn trong validator phải khớp cột DB: đặt hằng số dùng chung (`TitleMaxLength = 200`) và đối chiếu với `HasMaxLength` / `HasPrecision`.

→ README [2.B](README.md#b-fluentvalidation--cú-pháp-buổi-44), [4.B](README.md#b-giới-hạn-trong-validator-lệch-cấu-hình-cột-buổi-44)

## 7. Rule async

**Cú pháp**

```csharp
RuleFor(x => x.Title)
    .MustAsync(async (title, ct) => !await events.TitleExistsAsync(title, ct))
    .WithMessage("Title already used");

await validator.ValidateAsync(request, ct);   // đúng
validator.Validate(request);                  // sai: AsyncValidatorInvokedSynchronouslyException → 500 (đã thử)
```

**Ví dụ** (đã thử) — `Validator "..." contains asynchronous rules but was invoked synchronously. Please call ValidateAsync rather than Validate.`

**Lưu ý** — Kiểm tra cần DB (trùng tên, khóa ngoại tồn tại) → cân nhắc để use case / domain / `UNIQUE` lo: validator chạy trước cả kiểm quyền, làm chậm mọi request, và chỉ `UNIQUE` mới chặn được hai request đồng thời.

→ README [4.C](README.md#c-gọi-validate-khi-có-rule-async-buổi-44), [4.F](README.md#f-validator-đọc-db-cho-mọi-thứ-buổi-44)

## 8. Validation có sẵn của .NET 10 (DataAnnotations)

**Là gì** — .NET 10 thêm validation tự động cho Minimal API (`Microsoft.Extensions.Validation`, source generator): `AddValidation()` rồi đặt attribute DataAnnotations lên tham số / DTO; áp cho query, header, body. Sai → 400 tự động, không cần filter.

**Cú pháp**

```csharp
builder.Services.AddValidation();

public record DaRequest
{
    [Required, MaxLength(200)] public required string Title { get; init; }
    [Range(1, 1000)] public int Quantity { get; init; }
}

app.MapPost("/raw", Handler).DisableValidation();   // tắt cho một endpoint
```

**Ví dụ** (đã thử, key là tên C#)

```
"errors": { "Title": ["The field Title must be a string or array type with a maximum length of '200'."],
            "Quantity": ["The field Quantity must be between 1 and 1000."] }
```

**Lưu ý**
- Rule phức tạp: `IValidatableObject` hoặc `ValidationAttribute` tự viết.
- Đổi hình dạng response lỗi qua `IProblemDetailsService`.
- MVC (`[ApiController]`) vốn đã tự trả 400 từ DataAnnotations (ModelState) từ trước .NET 10.

→ README [2.E](README.md#e-validation-có-sẵn-của-net-10-buổi-44)

---

## 9. Đăng ký DI

```csharp
// Program.cs — quét assembly: mọi AbstractValidator<T> public → IValidator<T>
builder.Services.AddValidatorsFromAssemblyContaining<CreateEventRequestValidator>();
// tham số: lifetime (mặc định ServiceLifetime.Scoped), includeInternalTypes (mặc định false)
ValidatorOptions.Global.LanguageManager.Enabled = false;
```

**Lưu ý**
- Validator Scoped → tiêm được `DbContext`, `TimeProvider`...; validator Singleton thì không được tiêm service Scoped.
- Validator khai `internal` sẽ **không** được quét nếu không bật `includeInternalTypes: true`.

→ README [2.C](README.md#c-gắn-vào-minimal-api-buổi-44)

## 10. Gắn vào Minimal API bằng endpoint filter

**Là gì** — Minimal API không có tự validate như MVC → viết một `IEndpointFilter` generic (vài dòng) chạy trước handler.

**Cú pháp**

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

organizer.MapPost("/", CreateEvent)
    .AddEndpointFilter<ValidationFilter<CreateEventRequest>>()       // thêm trước = chạy trước (bọc ngoài)
    .AddEndpointFilter<IdempotencyFilter<CreateEventRequest>>()
    .ProducesValidationProblem();                                    // OpenAPI: 400 HttpValidationProblemDetails
```

**Sơ đồ**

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

**Ví dụ** (đã thử)
- Request sai kèm `Idempotency-Key: k1` → 400; sửa body, gửi lại cùng `k1` → **201**: validation đứng ngoài idempotency nên request sai không chạm kho key.
- Body **thiếu hẳn** field `required` → binding ném `BadHttpRequestException` **trước** khi filter chạy → 400 "Invalid request", **không** có `errors` / `errorCodes`.
- Chưa viết xong rule dùng chung (còn `NotImplementedException`) → 3 endpoint gắn filter trả 500 vì DI không dựng được validator.

**Lưu ý**
- MVC có gói `FluentValidation.AspNetCore` (auto-validation) — tài liệu FluentValidation **không còn khuyến nghị** cho dự án mới và gói không còn được hỗ trợ. Minimal API: tự viết filter, hoặc gói cộng đồng `SharpGrip.FluentValidation.AutoValidation.Endpoints`.
- **Luôn** `ValidateAsync(request, RequestAborted)`.

→ README [2.C](README.md#c-gắn-vào-minimal-api-buổi-44), [3.A](README.md#a-validate-request-của-ban-tổ-chức--tickethub-buổi-44)

## 11. Response lỗi chuẩn

**Ví dụ** (đã thử trên TicketHub)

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

| Thành phần | Vì sao |
|---|---|
| ProblemDetails (RFC 9457), `HttpValidationProblemDetails` | Định dạng chuẩn mọi client đọc được, giống lỗi binding / `ValidationProblem` khác của API |
| `errors` theo field, key camelCase | Gắn lỗi vào đúng ô input; khớp JSON client gửi |
| Mọi lỗi một lần | Người dùng sửa một lượt |
| `errorCodes` (extension) | Đa ngôn ngữ, ổn định khi câu chữ đổi, client xử lý theo mã, thống kê lỗi trên log, liệt kê được trong tài liệu API |
| `traceId` | Tìm log trên Seq |

→ README [2.D](README.md#d-lỗi-rõ-ràng-kèm-mã-lỗi-chuẩn-buổi-44)

## 12. Unit test validator

**Cú pháp**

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

**Lưu ý**
- `ShouldHaveValidationErrorFor("Lines[0].Quantity")` cho phần tử danh sách.
- `ShouldNotHaveAnyValidationErrors()` → sai thì `ValidationTestException` liệt kê lỗi (đã thử). FluentValidation 12 đổi `ShouldHaveAnyValidationError` → `ShouldHaveValidationErrors`.
- Rule async: `await validator.TestValidateAsync(...)`.
- `FakeTimeProvider` **chỉ tua tới**: `Advance` âm → `ArgumentOutOfRangeException` (đã thử) → muốn mốc khác thì tạo `FakeTimeProvider` mới.

## 13. TicketHub: trước và sau validator

| Request | Trước (đã thử) | Sau (đã thử) |
|---|---|---|
| `title` 250 ký tự | **500** (`22001 value too long for type character varying(200)`) | 400 `event.title.too_long` |
| `price` 100 tỷ | **500** (`22003 numeric field overflow`) | 400 `ticket_type.price.out_of_range` |
| `title` + `venue` rỗng, ngày quá khứ | 400, **1 lỗi** (`"detail": "Title is required"`) | 400, **3 lỗi** một lần, key camelCase |
| `venue` rỗng | **201 — lưu luôn** (Domain không kiểm `Venue`) | 400 `event.venue.required` |
| Bỏ `LanguageManager.Enabled = false`, culture `vi-VN` | — | `'Title' không được rỗng.` |

**Đã làm sẵn / bạn viết** — `EventErrorCodes`, khung `EventRuleExtensions` (`EventTitle`, `EventVenue`, `EventStartsAt`), `CreateEventRequestValidator` / `UpdateEventRequestValidator`, `AddTicketTypeRequestValidator`, `ValidationFilter` + `ToProblem`; filter gắn vào tạo sự kiện (trước `IdempotencyFilter`), sửa sự kiện, thêm hạng vé. Chạy bằng `TicketHub.Api.http` (cần Identity 7026, `tickethub-db`, `tickethub-redis`).

→ README [3.A](README.md#a-validate-request-của-ban-tổ-chức--tickethub-buổi-44)

---

## 14. Chọn cách validate nào

| | DataAnnotations + `AddValidation()` (.NET 10) | FluentValidation |
|---|---|---|
| Khai báo | Attribute trên DTO | Class validator riêng |
| Tự chạy | Có, không cần filter | Cần filter (Minimal API) |
| Rule phức tạp (phụ thuộc nhau, `When`, async, cần service) | Hạn chế (`IValidatableObject`, attribute tự viết) | Có |
| DTO "sạch" (Application không gắn attribute) | Không | Có |
| Mã lỗi riêng | Không có sẵn | `WithErrorCode` |
| Unit test | Qua `Validator.TryValidateObject` / endpoint | `TestValidate` gọn |
| Thư viện ngoài | Không | Có (Apache-2.0) |

| Cách gắn | Khi nào |
|---|---|
| Endpoint filter tự viết (TicketHub) | Minimal API, muốn kiểm soát response (`errorCodes`, camelCase) |
| `SharpGrip.FluentValidation.AutoValidation.Endpoints` | Minimal API, không muốn tự viết filter |
| `FluentValidation.AspNetCore` auto-validation | Dự án MVC cũ — không khuyến nghị cho dự án mới |
| Gọi tay `ValidateAsync` trong handler / MVC action | Ít endpoint, cần linh hoạt |
| Pipeline behavior của MediatR (`ValidateAndThrowAsync`) | Dự án CQRS dùng MediatR; lưu ý MediatR từ v13 (07/2025) chuyển sang license kép RPL-1.5 / thương mại |

**Kết luận** — DTO nhỏ, rule đơn giản → DataAnnotations là đủ. TicketHub cần mã lỗi, rule dùng chung cho tạo / sửa, rule theo thời gian (`TimeProvider`), sau này rule async / `When` → FluentValidation (Apache-2.0, không vướng license như AutoMapper / MediatR).

→ README [2.E](README.md#e-validation-có-sẵn-của-net-10-buổi-44)

## 15. Bảng cấu hình hay dùng

**`ValidatorOptions.Global`** (đặt một lần lúc khởi động)

| Thuộc tính | Mặc định | Ghi chú |
|---|---|---|
| `LanguageManager.Enabled` | true | false → luôn tiếng Anh |
| `LanguageManager.Culture` | null (theo `CurrentUICulture`) | Đặt cố định culture |
| `DefaultRuleLevelCascadeMode` | `Continue` | `Stop` → mọi rule dừng ở lỗi đầu |
| `DefaultClassLevelCascadeMode` | `Continue` | `Stop` → validator dừng ở rule lỗi đầu |
| `PropertyNameResolver` | tên C# | Đổi `PropertyName` (cả key lẫn câu) |
| `DisplayNameResolver` | tên C# tách từ | Đổi tên hiện trong câu |

**Trên từng validator / rule**

| Cấu hình | Mặc định | Ghi chú |
|---|---|---|
| `RuleLevelCascadeMode` | `Continue` | Cho cả class |
| `ClassLevelCascadeMode` | `Continue` | |
| `.Cascade(...)` | `Continue` | Cho một rule |
| `.When(..., ApplyConditionTo)` | `AllValidators` | `CurrentValidator` → chỉ rule ngay trước |
| `.WithSeverity(...)` | `Error` | |

**Đăng ký DI** — `AddValidatorsFromAssemblyContaining<T>(lifetime = Scoped, filter = null, includeInternalTypes = false)`.

## 16. Bẫy hay gặp

| Triệu chứng | Nguyên nhân | Cách sửa | README |
|---|---|---|---|
| Lỗi báo từng cái một, field lọt (`venue` rỗng → 201), vượt cột → 500 | Chỉ dựa vào Domain / DB | Validator báo đủ; domain giữ quy tắc trạng thái | [4.A](README.md#a-chỉ-dựa-vào-domain--db-để-kiểm-tra-input-buổi-44) |
| Có validator mà vẫn 500 `22001` | Giới hạn validator lệch cột DB | Hằng số dùng chung, đối chiếu `HasMaxLength` / `HasPrecision` | [4.B](README.md#b-giới-hạn-trong-validator-lệch-cấu-hình-cột-buổi-44) |
| 500 `AsyncValidatorInvokedSynchronouslyException` | `Validate()` khi có rule async | `ValidateAsync` | [4.C](README.md#c-gọi-validate-khi-có-rule-async-buổi-44) |
| Frontend không gắn được lỗi vào ô input | Key lỗi tên C# (`"Title"`) | `JsonNamingPolicy.CamelCase.ConvertName` | [4.D](README.md#d-key-lỗi-theo-tên-c-buổi-44) |
| API nửa Anh nửa Việt | Câu báo lỗi theo culture máy chủ | `LanguageManager.Enabled = false`; client dùng mã | [4.E](README.md#e-câu-báo-lỗi-đổi-theo-ngôn-ngữ-máy-chủ-buổi-44) |
| Validator chậm, chạy trước kiểm quyền, vẫn lọt trùng khi đồng thời | Validator đọc DB cho mọi thứ | Để use case / domain / `UNIQUE` | [4.F](README.md#f-validator-đọc-db-cho-mọi-thứ-buổi-44) |
| Ngày hôm qua vẫn "ở tương lai" | `GreaterThan(DateTime.UtcNow)` chốt lúc tạo validator | Lambda + `TimeProvider` | [2.B](README.md#b-fluentvalidation--cú-pháp-buổi-44) |
| Mã lỗi gắn nhầm rule | `WithErrorCode` đặt sai chỗ | Đặt ngay sau rule nó mô tả | [2.B](README.md#b-fluentvalidation--cú-pháp-buổi-44) |
| Cùng lỗi lặp hai lần | `Include` + `RuleFor` trùng property | Mỗi rule một chỗ | — |
| Request sai lọt vào endpoint mới | Quên gắn filter | Domain vẫn giữ bất biến; test endpoint | [2.A](README.md#a-dữ-liệu-sai-đi-qua-những-lớp-nào-buổi-44) |
| 400 không có `errors` / `errorCodes` | Thiếu field `required` → binding chặn trước validator | Biết hai loại 400 khác nhau | [3.A](README.md#a-validate-request-của-ban-tổ-chức--tickethub-buổi-44) |
| Endpoint gắn filter trả 500 ngay | DI không dựng được validator (rule ném lúc dựng, thiếu service) | Sửa constructor validator | [3.A](README.md#a-validate-request-của-ban-tổ-chức--tickethub-buổi-44) |
| Validator không được dùng, `IValidator<T>` không resolve | Class `internal` không được quét | `includeInternalTypes: true` hoặc để `public` | — |
| Code cũ không biên dịch khi lên v12 | `StopOnFirstFailure`, `Transform`, `InjectValidator` đã bị bỏ | `CascadeMode.Stop`, tiêm validator con | — |

## 17. Câu hỏi phỏng vấn

1. **Validation input nên đặt ở tầng nào? Đã có validator thì domain còn cần kiểm tra không?** Nhiều lớp: binding (JSON, kiểu, `required`) → validator (hình dạng input, không cần dữ liệu / trạng thái) → domain (quy tắc theo trạng thái) → DB (độ dài cột, `UNIQUE`, cả race condition). Domain vẫn giữ vì entity có thể được tạo từ đường không qua validator (job, seed, test, consumer, endpoint quên filter). → [1](#1-dữ-liệu-sai-bị-chặn-ở-đâu)
2. **Không có validator thì có chuyện gì?** TicketHub: `title` 250 ký tự → 500 (`22001`), `price` 100 tỷ → 500 (`22003`), `venue` rỗng → 201 lưu luôn, nhiều lỗi chỉ báo từng cái. Sau khi thêm: 400 đủ lỗi + mã một lần. → [13](#13-tickethub-trước-và-sau-validator)
3. **FluentValidation và DataAnnotations khác nhau thế nào? Khi nào dùng cái nào?** DataAnnotations: attribute trên DTO, .NET 10 `AddValidation()` tự chạy, hợp DTO nhỏ. FluentValidation: class riêng, DTO sạch, rule phức tạp / async / cần service, `WithErrorCode`, dễ test; Minimal API cần filter. → [14](#14-chọn-cách-validate-nào)
4. **`NotNull()` và `NotEmpty()` khác nhau thế nào?** `NotNull` chỉ chặn null; `NotEmpty` chặn null, `""`, khoảng trắng, collection rỗng, `default` (`0`, `Guid.Empty`). → [3](#3-rule-có-sẵn)
5. **Mặc định dừng ở lỗi đầu hay gom hết?** Gom hết. Dừng sớm một rule: `.Cascade(CascadeMode.Stop)`; cả class: `RuleLevelCascadeMode`; dừng cả validator: `ClassLevelCascadeMode`. → [5](#5-điều-kiện-danh-sách-gộp-dừng-sớm)
6. **Validate danh sách con và rule có điều kiện?** `RuleForEach(...).SetValidator(...)` (key `Lines[0].Quantity`); `.When` / `.Unless`, hoặc `When(..., () => {...})` cho nhóm. → [5](#5-điều-kiện-danh-sách-gộp-dừng-sớm)
7. **`GreaterThan(DateTime.UtcNow)` có vấn đề gì?** "Bây giờ" bị chốt lúc tạo validator (Singleton → mãi mãi). Dùng lambda + `TimeProvider`, test bằng `FakeTimeProvider`. → [6](#6-rule-dùng-chung-và-rule-theo-thời-gian)
8. **Có `MustAsync` mà gọi `Validate()`?** `AsyncValidatorInvokedSynchronouslyException` → 500; dùng `ValidateAsync`. → [7](#7-rule-async)
9. **Có nên kiểm "tên đã tồn tại" trong validator?** Cân nhắc: chậm, chạy trước kiểm quyền, không chặn được hai request đồng thời → để use case / domain / `UNIQUE`. → [7](#7-rule-async)
10. **Gắn FluentValidation vào Minimal API thế nào?** `AddValidatorsFromAssemblyContaining<T>()` (Scoped) + `IEndpointFilter` generic: lấy request từ `context.Arguments`, `ValidateAsync`, sai → `ValidationProblem`; filter thêm trước chạy trước — validation trước idempotency. → [10](#10-gắn-vào-minimal-api-bằng-endpoint-filter)
11. **`FluentValidation.AspNetCore` auto-validation còn nên dùng không?** Không khuyến nghị cho dự án mới, gói không còn được hỗ trợ; validate tường minh (filter, gọi tay) hoặc gói cộng đồng SharpGrip. → [10](#10-gắn-vào-minimal-api-bằng-endpoint-filter)
12. **Response lỗi validation nên trông thế nào?** ProblemDetails RFC 9457, 400, `errors` theo field (camelCase), mọi lỗi một lần, extension `errorCodes`, `traceId`. → [11](#11-response-lỗi-chuẩn)
13. **Vì sao cần mã lỗi riêng?** Câu chữ đổi theo culture và có thể sửa; mã ổn định → client dịch đa ngôn ngữ, xử lý theo mã, thống kê lỗi. `WithErrorCode` gắn cho rule ngay trước nó. → [4](#4-câu-báo-lỗi-mã-lỗi-tên-field)
14. **Vì sao key lỗi ra `"Title"` thay vì `"title"`?** `PropertyName` là tên C#; đổi bằng `JsonNamingPolicy.CamelCase` trong filter (giữ câu) hoặc `PropertyNameResolver` (đổi cả câu). Validation có sẵn .NET 10 cũng ra tên C#. → [4](#4-câu-báo-lỗi-mã-lỗi-tên-field)
15. **Unit test validator thế nào?** `TestValidate` + `ShouldHaveValidationErrorFor(...).WithErrorCode(...)`, `ShouldNotHaveAnyValidationErrors()`; rule thời gian tiêm `FakeTimeProvider` (chỉ tua tới). → [12](#12-unit-test-validator)
16. **Body thiếu field `required` sao không có `errorCodes`?** Binding ném `BadHttpRequestException` trước khi filter chạy → 400 "Invalid request". Có hai loại 400 khác nhau. → [10](#10-gắn-vào-minimal-api-bằng-endpoint-filter)
17. **Validation có sẵn của .NET 10 làm được gì?** `AddValidation()` + DataAnnotations cho query / header / body, `IValidatableObject` cho rule phức tạp, `DisableValidation()` tắt theo endpoint, đổi response qua `IProblemDetailsService`. → [8](#8-validation-có-sẵn-của-net-10-dataannotations)
18. **Validator nên có lifetime gì?** Mặc định Scoped (tiêm được `DbContext`); Singleton không được tiêm service Scoped và dễ chốt giá trị như "bây giờ". → [9](#9-đăng-ký-di)

## 18. Nguồn

- FluentValidation — tài liệu: https://docs.fluentvalidation.net/en/latest/ · rule có sẵn: https://docs.fluentvalidation.net/en/latest/built-in-validators.html · ASP.NET Core (auto-validation không khuyến nghị, Minimal API): https://docs.fluentvalidation.net/en/latest/aspnet.html · nâng lên v12: https://docs.fluentvalidation.net/en/latest/upgrading-to-12.html · test: https://docs.fluentvalidation.net/en/latest/testing.html
- FluentValidation — mã nguồn, license Apache-2.0: https://github.com/FluentValidation/FluentValidation
- Minimal API validation (.NET 10): https://learn.microsoft.com/en-us/aspnet/core/fundamentals/minimal-apis?view=aspnetcore-10.0#validation-support-in-minimal-apis
- Endpoint filter: https://learn.microsoft.com/en-us/aspnet/core/fundamentals/minimal-apis/min-api-filters
- ProblemDetails RFC 9457: https://www.rfc-editor.org/rfc/rfc9457
- `FakeTimeProvider`: https://learn.microsoft.com/en-us/dotnet/api/microsoft.extensions.time.testing.faketimeprovider
- SharpGrip auto-validation: https://github.com/SharpGrip/FluentValidation.AutoValidation
- MediatR (license): https://github.com/LuckyPennySoftware/MediatR
