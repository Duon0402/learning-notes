# Object Mapping — Sổ tay tra cứu (Mục 19)

> **Dùng khi:** cần chuyển Entity ↔ DTO, chọn giữa viết tay / AutoMapper / Mapster / Mapperly, tra cú pháp cấu hình, kiểm tra license trước khi nâng bản, ôn phỏng vấn.
> **Phiên bản:** .NET 10 · `AutoMapper` 16.3.0 (license Lucky Penny; 16.2.0 bị cảnh báo lỗ hổng NU1903) · `Mapster` 10.0.13 (MIT) · `Riok.Mapperly` 4.3.1 (Apache-2.0) · EF Core SQLite 10.0.14.
> **Bài học đầy đủ + số đo thật:** [README.md](README.md) · **Code chạy được:** [MappingLab/](MappingLab/) (`Domain.cs`, `Dtos.cs`, `ManualMapping.cs`, `AutoMapperMapping.cs`, `MapsterMapping.cs`, `MapperlyMapping.cs`) · TicketHub **không** đổi — giữ `Select` projection viết tay trong `EventQueries`.

## Mục lục

- [0. Tra nhanh](#0-tra-nhanh)
- **Khái niệm**
  - [1. Vì sao map Entity ↔ DTO](#1-vì-sao-map-entity--dto)
  - [2. Ví dụ dùng chung](#2-ví-dụ-dùng-chung)
  - [3. Lỗi mapping lộ ra lúc nào](#3-lỗi-mapping-lộ-ra-lúc-nào)
- **Thực hành**
  - [4. Viết tay](#4-viết-tay)
  - [5. AutoMapper](#5-automapper)
  - [6. License AutoMapper và MediatR](#6-license-automapper-và-mediatr)
  - [7. Mapster](#7-mapster)
  - [8. Mapperly](#8-mapperly)
  - [9. Mapping và EF Core](#9-mapping-và-ef-core)
  - [10. TicketHub: chọn cách nào](#10-tickethub-chọn-cách-nào)
- **Tra cứu**
  - [11. AutoMapper, Mapster, Mapperly hay viết tay](#11-automapper-mapster-mapperly-hay-viết-tay)
  - [12. Bảng API tương đương](#12-bảng-api-tương-đương)
  - [13. Bẫy hay gặp](#13-bẫy-hay-gặp)
  - [14. Câu hỏi phỏng vấn](#14-câu-hỏi-phỏng-vấn)
  - [15. Nguồn](#15-nguồn)

---

## 0. Tra nhanh

| Cần làm gì | Lệnh / API / cú pháp | Xem |
|---|---|---|
| Map viết tay object trong bộ nhớ | Extension method `e.ToSummary()` trả `new Dto { ... }` | [4](#4-viết-tay) |
| Danh sách đọc từ DB, chỉ lấy cột DTO cần | `db.Events.AsNoTracking().Select(Projection)` / `ProjectTo<T>(config)` / `ProjectToType<T>(config)` | [9](#9-mapping-và-ef-core) |
| Khai báo map AutoMapper | `CreateMap<Event, EventSummaryDto>()` trong `Profile` | [5.2](#52-profile-và-quy-ước) |
| Field không khớp quy ước | `.ForMember(d => d.X, o => o.MapFrom(s => ...))` | [5.3](#53-cấu-hình-hay-dùng) |
| Cố ý bỏ một field đích | AutoMapper `o.Ignore()` · Mapster `.Ignore(d => d.X)` · Mapperly `[MapperIgnoreTarget]` | [12](#12-bảng-api-tương-đương) |
| Bắt map thiếu nguồn sớm (AutoMapper) | Unit test `configuration.AssertConfigurationIsValid()` | [5.5](#55-lỗi-lộ-ra-lúc-nào) |
| Bắt map thiếu nguồn sớm (Mapster) | `RequireDestinationMemberSource = true` + `config.Compile()` | [7](#7-mapster) |
| Bắt map thiếu nguồn lúc build (Mapperly) | Cảnh báo `RMG012`; nâng thành lỗi bằng `WarningsAsErrors` / `.editorconfig` | [8](#8-mapperly) |
| Đăng ký AutoMapper vào DI | `services.AddAutoMapper(cfg => cfg.LicenseKey = ..., typeof(EventProfile))` | [5.1](#51-cài-và-đăng-ký) |
| Map không cần cấu hình | Mapster `entity.Adapt<Dto>()` | [7](#7-mapster) |
| Request → entity (chiều ghi) | **Không map** — gọi method domain `Event.Create(...)` | [1](#1-vì-sao-map-entity--dto) |
| Kiểm tra license trước khi nâng bản | AutoMapper ≥ 15, MediatR ≥ 13 → Lucky Penny | [6](#6-license-automapper-và-mediatr) |

---

## 1. Vì sao map Entity ↔ DTO

**Là gì** — Entity là mô hình **nghiệp vụ + lưu trữ**; DTO là **hợp đồng API** — chỉ những gì client cần, đặt tên theo client. Mapping là bước chép / đổi hình dạng dữ liệu giữa hai bên.

| | Entity | DTO |
|---|---|---|
| Là gì | Mô hình nghiệp vụ + lưu trữ | Hợp đồng API |
| Chứa | Navigation, cột nội bộ, quy tắc (`Publish()`) | Chỉ field client cần, đặt tên theo client |
| Đổi khi | DB / nghiệp vụ đổi | API đổi (có version) |

Trả thẳng entity → lộ cột nội bộ (`OrganizerId`, `Description` dài), vòng tham chiếu khi serialize navigation, đổi DB = đổi API (mục 9). Viết tay mỗi DTO một hàm `new Dto { A = s.A, ... }` thì lặp nhiều dòng → thư viện mapping hứa "khai báo một lần, tự map theo quy ước".

**Sơ đồ**

```mermaid
flowchart LR
    DB["Bảng events"] --> E["Entity Event"]
    E -- "đọc: project / map" --> D["EventSummaryDto"]
    R["CreateEventRequest"] -- "ghi: method domain" --> E2["Event.Create(...)"]
```

**Lưu ý** — Đọc: entity → DTO (map được). Ghi: request → **method của domain** (không `ReverseMap` / `Adapt` thẳng vào entity — bỏ qua quy tắc, dính mass assignment).

→ README [2.A](README.md#a-vì-sao-phải-map-entity--dto-buổi-43)

## 2. Ví dụ dùng chung

```csharp
public class Event
{
    public Guid Id { get; set; }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";   // cột nặng, danh sách không cần
    public EventStatus Status { get; set; }          // enum
    public Organizer Organizer { get; set; } = null!;
    public List<TicketType> TicketTypes { get; set; } = [];
}

public record EventSummaryDto
{
    public Guid Id { get; init; }
    public string Title { get; init; } = "";
    public string Status { get; init; } = "";        // ← enum
    public string OrganizerName { get; init; } = ""; // ← Organizer.Name
    public int TicketTypesCount { get; init; }       // ← TicketTypes.Count
    public decimal MinPrice { get; init; }           // ← tính: Min(Price)
}
```

Dữ liệu mẫu (seed của MappingLab: 1 sự kiện, `Description` 5.000 ký tự, 2 hạng vé):

| Event.Title | Status | Organizer.Name | TicketTypes (Price) |
|---|---|---|---|
| Concert mùa đông | Published | Nhà hát Lớn | VIP 500.000 · Thường 200.000 |

DTO mong muốn:

| Title | Status | OrganizerName | TicketTypesCount | MinPrice |
|---|---|---|---|---|
| Concert mùa đông | "Published" | Nhà hát Lớn | 2 | 200.000 |

DTO thứ hai trong lab: `EventCapacityDto` với `Capacity` = tổng `Quantity` (đúng ra 400).

## 3. Lỗi mapping lộ ra lúc nào

**Là gì** — Tiêu chí quan trọng nhất khi chọn cách map: sai tên / thiếu field thì **ai báo, lúc nào**. Tốc độ và số dòng code xếp sau.

**Sơ đồ**

```mermaid
flowchart LR
    A["Viết tay / Mapperly"] -- "sai tên, thiếu field" --> B["Biên dịch: lỗi / cảnh báo"]
    C["AutoMapper / Mapster có validate"] -- "sai tên, thiếu field" --> D["Khởi động / unit test: exception"]
    E["AutoMapper / Mapster không validate"] -- "sai tên, thiếu field" --> F["Chạy thật: giá trị mặc định, không ai biết"]
```

| Cách | Field đích không có nguồn (đã thử) | Đổi tên property bằng IDE |
|---|---|---|
| Viết tay | Lỗi biên dịch nếu DTO dùng `required` / constructor; quên gán thì không ai bắt | Đổi theo, build đỏ nếu lệch |
| Mapperly | Cảnh báo build `RMG012` | Cảnh báo build |
| AutoMapper | `Map` để **0**, không báo; `AssertConfigurationIsValid` ném lỗi | Build xanh, map hỏng im lặng |
| Mapster | `Adapt` để **0**, không báo; `RequireDestinationMemberSource` + `Compile()` ném lỗi | Build xanh, map hỏng im lặng |

**Lưu ý** — AutoMapper / Mapster map theo **tên lúc chạy** → "Find All References" của `Organizer.Name` không ra `EventSummaryDto.OrganizerName`.

→ README [2.D](README.md#d-các-lựa-chọn-thay-thế-buổi-43), [4.F](README.md#f-tìm-usages--đổi-tên-không-thấy-mapping-buổi-43)

---

## 4. Viết tay

**Cú pháp**

```csharp
public static class EventMappings
{
    // Object trong bộ nhớ
    public static EventSummaryDto ToSummary(this Event e) => new()
    {
        Id = e.Id,
        Title = e.Title,
        Status = e.Status.ToString(),
        OrganizerName = e.Organizer.Name,
        TicketTypesCount = e.TicketTypes.Count,
        MinPrice = e.TicketTypes.Min(t => t.Price)
    };

    // Cho EF: Expression → dịch thành SQL
    public static readonly Expression<Func<Event, EventSummaryDto>> Projection = e => new EventSummaryDto
    {
        Id = e.Id,
        Title = e.Title,
        Status = e.Status.ToString(),
        OrganizerName = e.Organizer.Name,
        TicketTypesCount = e.TicketTypes.Count,
        MinPrice = e.TicketTypes.Min(t => t.Price)
    };
}

var dto = entity.ToSummary();
var list = await db.Events.AsNoTracking().Select(EventMappings.Projection).ToListAsync(ct);
```

**Lưu ý**
- Đổi tên property → **lỗi biên dịch**. DTO có `required` / constructor → quên gán cũng lỗi biên dịch.
- Null → `NullReferenceException` ngay (không giấu lỗi). F12 / Find References / debug từng dòng được.
- Nhược: nhiều dòng lặp; hàm và `Expression` là hai bản (có thể chỉ giữ `Expression` rồi `.Compile()` khi cần dùng trong bộ nhớ).

→ README [2.A](README.md#a-vì-sao-phải-map-entity--dto-buổi-43), [2.F](README.md#f-chọn-cho-tickethub-buổi-43)

## 5. AutoMapper

**Là gì** — Thư viện map theo **quy ước tên**: khai báo cặp type bằng `CreateMap` trong `Profile`, cấu hình được dựng thành Expression lúc tạo `MapperConfiguration` (khởi động), dùng qua `IMapper`.

### 5.1 Cài và đăng ký

```bash
dotnet add package AutoMapper --version 16.3.0
```

```csharp
// ASP.NET Core — tiêm IMapper
builder.Services.AddAutoMapper(cfg => cfg.LicenseKey = builder.Configuration["AutoMapper:LicenseKey"], typeof(EventProfile));

// Không có DI (console, test) — v15+ cần ILoggerFactory
var configuration = new MapperConfiguration(cfg => cfg.AddProfile<EventProfile>(), loggerFactory);
IMapper mapper = configuration.CreateMapper();
```

**Lưu ý** — `MapperConfiguration` tốn chi phí dựng → tạo **một lần** (DI đăng ký singleton). Gói `AutoMapper.Extensions.Microsoft.DependencyInjection` cũ đã gộp vào gói chính từ v13.

### 5.2 Profile và quy ước

```csharp
public class EventProfile : Profile
{
    public EventProfile()
    {
        CreateMap<Event, EventSummaryDto>()
            .ForMember(d => d.MinPrice, o => o.MapFrom(s => s.TicketTypes.Min(t => t.Price)));
    }
}
```

**Ví dụ** — chỉ `CreateMap<Event, EventSummaryDto>()`, chưa `ForMember` (đã thử):

| DTO | Nguồn | Quy ước | Kết quả lab |
|---|---|---|---|
| `Title`, `Venue`, `StartsAt` | Cùng tên | Trùng tên | đúng |
| `OrganizerName` | `Organizer.Name` | **Flattening**: tên navigation + tên property | `Nhà hát Lớn` |
| `TicketTypesCount` | `TicketTypes.Count` | Flattening tới `Count` | `2` |
| `Status` (string) | `Status` (enum) | Enum → chuỗi | `Published` |
| `MinPrice` | — | Không đoán được | **0, không báo** |

→ README [2.B](README.md#b-automapper--quy-ước-và-cấu-hình-buổi-43)

### 5.3 Cấu hình hay dùng

```csharp
CreateMap<Event, EventDetailDto>()
    .ForMember(d => d.Capacity, o => o.MapFrom(s => s.TicketTypes.Sum(t => t.Quantity)))
    .ForMember(d => d.InternalNote, o => o.Ignore())                 // cố ý không map
    .ForMember(d => d.Venue, o => o.NullSubstitute("Chưa có địa điểm"))
    .ForMember(d => d.Discount, o => o.Condition(s => s.Status == EventStatus.Published));

CreateMap<TicketType, TicketTypeDto>().ReverseMap();                 // map cả hai chiều
CreateMap<Money, string>().ConvertUsing(m => $"{m.Amount:N0} {m.Currency}");   // tự viết cả hàm
CreateMap<Event, EventCardDto>(MemberList.Source);                   // Assert kiểm field NGUỒN thay vì field đích
```

| API | Dùng khi |
|---|---|
| `ForMember(d, o => o.MapFrom(...))` | Field đích lấy từ biểu thức |
| `o.Ignore()` | Cố ý bỏ field (để Assert không đỏ) |
| `o.NullSubstitute(x)` | Nguồn null thì dùng giá trị thay thế |
| `o.Condition(...)` | Chỉ map khi điều kiện đúng |
| `ReverseMap()` | Thêm map ngược DTO → nguồn (cẩn thận với entity — mục 13) |
| `ConvertUsing(...)` | Tự viết toàn bộ phép chuyển cho cặp type |
| `BeforeMap` / `AfterMap` | Chạy code trước / sau khi map (không dịch được sang SQL) |
| `CreateMap<S, D>(MemberList.Source / None)` | Đổi danh sách member mà Assert kiểm tra |

### 5.4 Dùng

```csharp
var dto = mapper.Map<EventSummaryDto>(entity);
var dtos = mapper.Map<List<EventSummaryDto>>(entities);   // collection tự map từng phần tử
mapper.Map(request, existingDto);                           // map vào object có sẵn

var list = await db.Events.ProjectTo<EventSummaryDto>(mapper.ConfigurationProvider).ToListAsync(ct);   // dịch sang SQL
```

### 5.5 Lỗi lộ ra lúc nào

| Tình huống (đã thử) | `Map` | `AssertConfigurationIsValid()` |
|---|---|---|
| Field đích không có nguồn (`MinPrice`, `Capacity`) | Giá trị mặc định (0), **không báo** | `AutoMapperConfigurationException` — `Unmapped properties: MinPrice` |
| Chưa `CreateMap` cặp type | `AutoMapperMappingException: Missing type map configuration or unsupported mapping.` | — |
| Quên `Include` navigation | Flattening bỏ qua null → **trống, không báo** | — |

- Assert kiểm tra **mọi** map: thêm một map hỏng (`EventCapacityDto`) thì map đang đúng (`EventSummaryDto`) cũng làm Assert đỏ (đã thử). Sửa `Capacity` bằng `MapFrom(s => s.TicketTypes.Sum(t => t.Quantity))` → `Capacity = 400`, Assert OK.
- Gọi Assert trong **unit test** (hoặc lúc khởi động ở Development) — không gọi thì lỗi chỉ lộ ra khi người dùng thấy số 0.

```csharp
[Fact]
public void Mapping_configuration_is_valid()
{
    var configuration = new MapperConfiguration(cfg => cfg.AddProfile<EventProfile>(), NullLoggerFactory.Instance);
    configuration.AssertConfigurationIsValid();
}
```

```text
Unmapped members were found. Review the types and members below.
Event -> EventCapacityDto (Destination member list)
Unmapped properties:
Capacity
```

→ README [2.B](README.md#b-automapper--quy-ước-và-cấu-hình-buổi-43), [4.A](README.md#a-không-gọi-assertconfigurationisvalid-buổi-43)

## 6. License AutoMapper và MediatR

**Là gì** — Từ 07/2025 AutoMapper và MediatR thuộc **Lucky Penny Software**, phát hành theo license kép.

| Thư viện | Bản MIT (miễn phí, không còn vá) | Bản Lucky Penny |
|---|---|---|
| AutoMapper | ≤ 14 | **≥ 15** |
| MediatR | ≤ 12 | **≥ 13** |

Bản Lucky Penny = **RPL 1.5** (phần mềm của bạn phải công bố mã nguồn) **hoặc** license thương mại. Có **Community** miễn phí (vẫn phải đăng ký key) cho công ty / cá nhân doanh thu < 5 triệu USD/năm, tổ chức phi lợi nhuận ngân sách < 5 triệu USD, dùng cho giáo dục và môi trường non-production — điều kiện chi tiết đọc lại trang license khi dùng thật.

**Ví dụ** (đã thử, AutoMapper 16):
- Không có key: **vẫn chạy**, mỗi lần tạo `MapperConfiguration` log `warn`:
  ```text
  You do not have a valid license key for the Lucky Penny software AutoMapper. This is allowed for development and testing scenarios. If you are running in production you are required to have a licensed version.
  ```
- Key là **JWT kiểm tra ngay trên máy** (không gọi mạng); key sai → log `crit` "Error validating the Lucky Penny software license key", vẫn map bình thường.

**Lưu ý**
- App vẫn chạy khi thiếu key → dễ vi phạm license ở production mà không biết. Lựa chọn: mua key / Community, giữ bản MIT cũ (không còn vá lỗi), hoặc chuyển Mapster / Mapperly / viết tay.
- NU1903: AutoMapper 16.2.0 bị cảnh báo lỗ hổng mức cao → dùng 16.3.0.

→ README [2.C](README.md#c-license-của-automapper-buổi-43), [4.E](README.md#e-nâng-automapper-lên-v15--mediatr-lên-v13-mà-không-xem-license-buổi-43)

## 7. Mapster

**Là gì** — Thư viện mapping **MIT**, dựng Expression **lúc chạy**, map được ngay **không cần cấu hình** (cùng tên, flattening, enum → chuỗi). Có `Mapster.Tool` để sinh code lúc build nếu muốn.

**Cú pháp**

```bash
dotnet add package Mapster --version 10.0.13
```

```csharp
// Không cấu hình — chạy ngay
var dto = entity.Adapt<EventSummaryDto>();            // MinPrice = 0, không báo

// Có cấu hình
var config = new TypeAdapterConfig { RequireDestinationMemberSource = true };
config.NewConfig<Event, EventSummaryDto>()
    .Map(d => d.MinPrice, s => s.TicketTypes.Min(t => t.Price))
    .Ignore(d => d.InternalNote);
config.Compile();                                     // thiếu nguồn → CompileException ngay

var dto2 = entity.Adapt<EventSummaryDto>(config);
var list = await db.Events.ProjectToType<EventSummaryDto>(config).ToListAsync(ct);
```

Gom cấu hình theo module:

```csharp
public class EventMappingRegister : IRegister
{
    public void Register(TypeAdapterConfig config)
        => config.NewConfig<Event, EventSummaryDto>().Map(d => d.MinPrice, s => s.TicketTypes.Min(t => t.Price));
}

TypeAdapterConfig.GlobalSettings.Scan(typeof(EventMappingRegister).Assembly);
```

**Ví dụ** (đã thử) — `Adapt<EventSummaryDto>()` không cấu hình: `MinPrice = 0`; `Adapt<EventCapacityDto>()`: `Capacity = 0`, **không** lỗi. Bật `RequireDestinationMemberSource = true` + `Compile()` → map thiếu nguồn ném `CompileException` lúc `Compile()`.

**Lưu ý** — `ProjectToType` vs `ProjectTo` (đã thử): Mapster lấy `Status` dạng số rồi đổi chuỗi trong .NET; AutoMapper / `Select` đổi bằng `CASE` trong SQL.

→ README [2.D](README.md#d-các-lựa-chọn-thay-thế-buổi-43)

## 8. Mapperly

**Là gì** — **Source generator** (Apache-2.0): khai báo `partial` method trong class có `[Mapper]`, code map được **sinh lúc biên dịch** → không reflection lúc chạy, nhanh như viết tay, F12 đọc được code sinh ra, thiếu / thừa field → **cảnh báo build**.

**Cú pháp**

```bash
dotnet add package Riok.Mapperly --version 4.3.1
```

```csharp
[Riok.Mapperly.Abstractions.Mapper]      // tên đầy đủ nếu cùng project có Mapster (cũng có [Mapper])
public partial class EventMapperly
{
    [MapProperty(nameof(Event.Organizer) + "." + nameof(Organizer.Name), nameof(EventSummaryDto.OrganizerName))]
    [MapperIgnoreSource(nameof(Event.Description))]
    [MapperIgnoreTarget(nameof(EventSummaryDto.MinPrice))]
    private partial EventSummaryDto MapCore(Event source);         // code SINH lúc biên dịch

    // Field tính toán: viết tay phần đó
    public EventSummaryDto ToSummary(Event source)
        => MapCore(source) with { MinPrice = source.TicketTypes.Min(t => t.Price) };
}
```

Projection cho EF — cấu hình đặt ở method map **object**, method `IQueryable` dùng lại nó (đặt attribute lên method `IQueryable` → cảnh báo `RMG065` và bị bỏ qua — đã thử):

```csharp
[Riok.Mapperly.Abstractions.Mapper]
public static partial class EventQueryMapper
{
    public static partial IQueryable<EventSummaryDto> ProjectToSummary(this IQueryable<Event> query);

    [MapProperty(nameof(Event.Organizer) + "." + nameof(Organizer.Name), nameof(EventSummaryDto.OrganizerName))]
    [MapperIgnoreSource(nameof(Event.Description))]
    [MapperIgnoreTarget(nameof(EventSummaryDto.MinPrice))]
    private static partial EventSummaryDto Map(Event source);
}

var list = await db.Events.ProjectToSummary().ToListAsync(ct);
// SQL: Id, Title, ..., CASE Status, o.Name AS OrganizerName, (SELECT COUNT(*) ...) — không có MinPrice
```

**Ví dụ** — cảnh báo **lúc build** (đã thử):

| Mã | Nghĩa |
|---|---|
| `RMG012` | Field đích không tìm thấy nguồn (`MinPrice`) |
| `RMG020` | Field nguồn không được map (`OrganizerId`) |
| `RMG065` | Cấu hình object mapping đặt lên method `IQueryable` projection → bị bỏ qua |

**Lưu ý**
- Nâng thành lỗi: `<WarningsAsErrors>RMG012;RMG020</WarningsAsErrors>` trong `.csproj`, hoặc `.editorconfig`: `dotnet_diagnostic.RMG020.severity = error`.
- Mapperly tự flattening theo PascalCase (`OrganizerName` ← `Organizer.Name`); `[MapProperty]` dùng khi tên không suy ra được hoặc muốn ghi rõ.
- Field tính toán (`MinPrice`) không thêm được bằng `with` trong projection → danh sách cần field tính toán thì dùng `Select` viết tay.
- Code sinh ra xem bằng F12 hoặc trong `obj/.../generated`.

→ README [2.D](README.md#d-các-lựa-chọn-thay-thế-buổi-43)

## 9. Mapping và EF Core

### 9.1 Map trong SQL hay map sau khi nạp

**Là gì** — `ProjectTo` / `ProjectToType` / `Select(expression)` dịch mapping thành **câu SQL**: chỉ cột DTO cần, navigation thành `JOIN`, phép tính thành subquery, **không cần `Include`**, không tạo entity, không tracking. `ToList()` rồi `Map` nạp **entity đầy đủ** rồi mới map trong bộ nhớ.

| Cách | SQL (đã thử) | Ghi chú |
|---|---|---|
| `db.Events.ProjectTo<EventSummaryDto>(config)` | Chỉ cột DTO + `INNER JOIN Organizers` + subquery `COUNT(*)` / `MIN(Price)` | **Giống hệt** `Select` viết tay; **không** đọc `Description` |
| `db.Events.ProjectToType<EventSummaryDto>(config)` | Gần giống — enum → chuỗi phía .NET thay vì `CASE` | Mapster |
| `db.Events.Select(ManualMapping.Projection)` | Như `ProjectTo` | Cách TicketHub đang làm |
| `db.Events.ToList()` rồi `mapper.Map(...)` | **Mọi cột** của bảng (`e.Description`, `e.OrganizerId`, ...) | Navigation chỉ có nếu `Include` |

```sql
-- ProjectTo<EventSummaryDto> = Select(EventMappings.Projection)
SELECT e.Id, e.Title,
       CASE e.Status WHEN 0 THEN 'Draft' WHEN 1 THEN 'Published' WHEN 2 THEN 'Cancelled' END AS Status,
       o.Name AS OrganizerName,
       (SELECT COUNT(*) FROM TicketType t WHERE e.Id = t.EventId) AS TicketTypesCount,
       (SELECT MIN(t0.Price) FROM TicketType t0 WHERE e.Id = t0.EventId) AS MinPrice
FROM Events e
INNER JOIN Organizers o ON e.OrganizerId = o.Id;

-- ToList() rồi Map
SELECT e.Id, e.Description, e.OrganizerId, e.StartsAt, e.Status, e.Title, e.Venue
FROM Events e;
```

**Sơ đồ**

```mermaid
flowchart LR
    Q["db.Events"] --> P["ProjectTo / Select"]
    P --> S1["SQL: đúng cột DTO + JOIN"]
    S1 --> D1["DTO"]
    Q --> L["ToList"]
    L --> S2["SQL: mọi cột, thiếu navigation nếu quên Include"]
    S2 --> E["Entity được track"]
    E --> M["Map"]
    M --> D2["DTO"]
```

**Lưu ý** — `ProjectTo` chỉ dịch được những gì biểu diễn bằng Expression: `BeforeMap` / `AfterMap`, custom resolver, `ConvertUsing(Func)` không chạy trong projection. Cần logic như vậy thì project ra DTO trung gian rồi xử lý tiếp trong bộ nhớ.

### 9.2 Quên `Include` rồi mới map (đã thử)

| Nạp | AutoMapper | Viết tay |
|---|---|---|
| `Include(TicketTypes)`, quên `Organizer` | `OrganizerName` **trống**, không lỗi | `NullReferenceException` |
| Không `Include` gì | `AutoMapperMappingException` → gốc `InvalidOperationException: Sequence contains no elements` (`Min` trên danh sách rỗng) | — |

→ AutoMapper bỏ qua null khi flattening → lỗi **im lặng**; viết tay ném lỗi ngay. Danh sách đọc: **luôn project trong truy vấn** (`ProjectTo` / `Select`, thêm `AsNoTracking`). `ToList()` + `Map` chỉ hợp khi cần entity thật để xử lý nghiệp vụ.

→ README [2.E](README.md#e-mapping-và-ef-core-map-trong-sql-hay-map-sau-khi-nạp-buổi-43), [4.B](README.md#b-nạp-entity-rồi-mới-map-buổi-43)

## 10. TicketHub: chọn cách nào

- **Phía đọc**: giữ **`Select` projection viết tay** trong `EventQueries` (mục 14): SQL chỉ lấy cột cần (giống hệt `ProjectTo`), lỗi lộ lúc biên dịch, không phụ thuộc thư viện.
- **Phía ghi**: tạo / sửa entity bằng method domain (`Event.Create(...)`, `Publish()`) — **không** `ReverseMap` / `Adapt` request vào entity.
- **Khi số DTO tăng nhiều**: chọn **Mapperly** (lỗi lúc build, Apache-2.0, nhanh như viết tay); Mapster nếu cần cấu hình lúc chạy.
- **Không AutoMapper** cho dự án mới: lỗi im lặng lúc chạy + license (repo TicketHub private, không công bố mã nguồn → không đáp ứng RPL).

→ README [2.F](README.md#f-chọn-cho-tickethub-buổi-43)

---

## 11. AutoMapper, Mapster, Mapperly hay viết tay

| | AutoMapper 16 | Mapster 10 | Mapperly 4 | Viết tay |
|---|---|---|---|---|
| License | RPL 1.5 / thương mại (Lucky Penny) | **MIT** | **Apache-2.0** | — |
| Cách chạy | Dựng Expression lúc khởi động | Dựng Expression lúc chạy (có thể sinh code bằng Mapster.Tool) | **Source generator**: sinh code C# lúc biên dịch | Code thường |
| Cần cấu hình mới chạy | Có (`CreateMap`) | **Không** — `Adapt<T>()` chạy ngay | Có (`partial` method) | — |
| Field đích không có nguồn | Mặc định 0; Assert bắt | Mặc định 0; `RequireDestinationMemberSource` + `Compile()` bắt | Cảnh báo build `RMG012` | Lỗi build nếu `required` / constructor |
| Field nguồn không dùng | — | — | Cảnh báo `RMG020` | — |
| Projection EF | `ProjectTo<T>(config)` | `ProjectToType<T>(config)` | Method `IQueryable` partial | `Select(expression)` |
| Debug / F12 | Khó — cấu hình, không phải code | Khó | **Đọc được code sinh ra** | Dễ |

Tốc độ (Stopwatch, Release, 1 triệu lần, lượt cuối sau JIT — bảng đo ở README 2.D):

| DTO | Viết tay | Mapperly | Mapster | AutoMapper |
|---|---|---|---|---|
| Phẳng (6 field, không tính toán) | 12 ns | 12 ns | 24 ns | 66 ns |
| Có `MinPrice = TicketTypes.Min(...)` | 46 ns | 54 ns | 701 ns | 800 ns |

Chậm nhất ~15–17 lần nhanh nhất (do `Min` trong Expression; DTO phẳng chỉ chênh ~2–5 lần). 20 object × 800 ns = **16 µs** ≪ truy vấn DB vài **ms** → **tốc độ hiếm khi là lý do chọn**; lỗi lộ ra lúc nào và license quan trọng hơn.

**Sơ đồ chọn**

```mermaid
flowchart TD
    A["Cần map DTO"] --> B{"Danh sách đọc từ DB?"}
    B -- "Có" --> P["Project trong truy vấn: Select / ProjectTo / Mapperly IQueryable"]
    B -- "Không" --> C{"Request vào entity?"}
    C -- "Có" --> DM["Method của domain, không map"]
    C -- "Không" --> E{"Ít DTO?"}
    E -- "Có" --> M["Viết tay"]
    E -- "Không, nhiều DTO" --> F["Mapperly - lỗi lúc build, miễn phí"]
```

→ README [2.D](README.md#d-các-lựa-chọn-thay-thế-buổi-43)

## 12. Bảng API tương đương

| Việc | AutoMapper | Mapster | Mapperly |
|---|---|---|---|
| Khai báo cặp type | `CreateMap<S, D>()` trong `Profile` | `config.NewConfig<S, D>()` (hoặc không cần) | `partial D Map(S source)` trong class `[Mapper]` |
| Field lấy từ biểu thức / đường dẫn | `ForMember(d => d.X, o => o.MapFrom(s => ...))` | `.Map(d => d.X, s => ...)` | `[MapProperty("A.B", "X")]` |
| Bỏ field đích | `o.Ignore()` | `.Ignore(d => d.X)` | `[MapperIgnoreTarget("X")]` |
| Bỏ field nguồn | `CreateMap(MemberList.Source)` + `ForSourceMember(..., o => o.DoNotValidate())` | — | `[MapperIgnoreSource("X")]` |
| Map ngược | `ReverseMap()` | `.TwoWays()` | Khai thêm method chiều ngược |
| Kiểm tra cấu hình | `AssertConfigurationIsValid()` | `RequireDestinationMemberSource` + `Compile()` | Cảnh báo build (`RMG012`, `RMG020`) |
| Projection EF | `ProjectTo<D>(config)` | `ProjectToType<D>(config)` | `partial IQueryable<D> Project(this IQueryable<S> q)` |
| Gom cấu hình theo module | `Profile` + `AddAutoMapper(typeof(...))` | `IRegister` + `GlobalSettings.Scan(...)` | Nhiều class `[Mapper]` |
| Dùng | `mapper.Map<D>(s)` | `s.Adapt<D>()` | `mapper.Map(s)` / extension |

## 13. Bẫy hay gặp

| Triệu chứng | Nguyên nhân | Cách sửa | README |
|---|---|---|---|
| DTO ra `0` / `null` mà không ai báo | Field mới / đổi tên, không gọi `AssertConfigurationIsValid` | Unit test Assert; Mapster `RequireDestinationMemberSource` + `Compile()` | [4.A](README.md#a-không-gọi-assertconfigurationisvalid-buổi-43) |
| Assert đỏ ở map đang đúng | Assert kiểm **mọi** map, một map khác hỏng | Đọc tên cặp type trong thông báo, sửa map đó hoặc `Ignore()` | [2.B](README.md#b-automapper--quy-ước-và-cấu-hình-buổi-43) |
| SQL đọc mọi cột (cả `Description`), `OrganizerName` trống | `ToList()` rồi `Map`, quên `Include` | `ProjectTo` / `ProjectToType` / `Select` | [4.B](README.md#b-nạp-entity-rồi-mới-map-buổi-43) |
| `Sequence contains no elements` khi map | `Min` / `Max` trên danh sách rỗng (chưa `Include`, hoặc sự kiện chưa có vé) | Project trong truy vấn; hoặc `Min(t => (decimal?)t.Price)` | [2.E](README.md#e-mapping-và-ef-core-map-trong-sql-hay-map-sau-khi-nạp-buổi-43) |
| Client đổi được `Status`, `OrganizerId` | `ReverseMap` / `Adapt` request vào entity → mass assignment, bỏ qua quy tắc domain | Method của domain | [4.C](README.md#c-map-ngược-dto--entity-reversemap-adapt-vào-entity-buổi-43) |
| Logic khó tìm, F12 không tới | Logic nghiệp vụ trong `MapFrom` (gọi service, tính giá, kiểm quyền) | Mapping chỉ chép / đổi hình dạng | [4.D](README.md#d-nhét-logic-nghiệp-vụ-vào-profile-buổi-43) |
| Log `warn` "valid license key" ở production | AutoMapper ≥ 15 / MediatR ≥ 13 không có key | Mua key / Community, giữ bản MIT cũ, hoặc đổi thư viện | [4.E](README.md#e-nâng-automapper-lên-v15--mediatr-lên-v13-mà-không-xem-license-buổi-43) |
| Đổi tên bằng IDE, build xanh nhưng map hỏng | AutoMapper / Mapster map theo tên lúc chạy | Assert trong test; hoặc viết tay / Mapperly | [4.F](README.md#f-tìm-usages--đổi-tên-không-thấy-mapping-buổi-43) |
| `Missing type map configuration` | Chưa `CreateMap` cặp type | Thêm `CreateMap` | [2.B](README.md#b-automapper--quy-ước-và-cấu-hình-buổi-43) |
| Cấu hình Mapperly bị bỏ qua, cảnh báo `RMG065` | Attribute đặt lên method `IQueryable` | Đặt lên method map object | — |
| Cảnh báo NU1903 | AutoMapper 16.2.0 có lỗ hổng | Nâng lên 16.3.0 | — |

## 14. Câu hỏi phỏng vấn

1. **Vì sao không trả thẳng entity ra API mà phải map sang DTO?** Entity là mô hình nghiệp vụ + lưu trữ; DTO là hợp đồng API. Trả entity → lộ cột nội bộ, vòng tham chiếu khi serialize, đổi DB là đổi API. → [1](#1-vì-sao-map-entity--dto)
2. **Map request vào entity (`ReverseMap`, `Adapt`) có nên không?** Không: bỏ qua quy tắc domain, dễ mass assignment (`Status`, `OrganizerId`). Chiều ghi gọi `Event.Create(...)`, `Publish()`; mapping chỉ cho chiều đọc. → [1](#1-vì-sao-map-entity--dto)
3. **AutoMapper dùng quy ước gì? Field không khớp thì sao?** Cùng tên, flattening (`OrganizerName` ← `Organizer.Name`, `TicketTypesCount` ← `TicketTypes.Count`), enum → chuỗi. Không đoán được (`MinPrice`) → 0, **không báo**; phải `ForMember(... MapFrom(...))`. → [5.2](#52-profile-và-quy-ước)
4. **Làm sao phát hiện sớm lỗi map im lặng của AutoMapper?** Unit test gọi `AssertConfigurationIsValid()` — kiểm mọi map, ném `AutoMapperConfigurationException` "Unmapped properties"; field cố ý bỏ thì `Ignore()`. Mapster: `RequireDestinationMemberSource` + `Compile()`. → [5.5](#55-lỗi-lộ-ra-lúc-nào)
5. **Lỗi mapping lộ ra lúc nào với từng cách?** Viết tay / Mapperly: biên dịch. AutoMapper / Mapster có validate: khởi động / unit test. Không validate: lúc chạy, giá trị mặc định im lặng. → [3](#3-lỗi-mapping-lộ-ra-lúc-nào)
6. **`ProjectTo` khác `ToList()` rồi `Map` thế nào?** `ProjectTo` dịch thành SQL: đúng cột DTO + `JOIN` + subquery, không cần `Include`, không tracking. `ToList()` + `Map` đọc mọi cột, cần `Include`, quên thì AutoMapper để trống im lặng. Danh sách → project. → [9.1](#91-map-trong-sql-hay-map-sau-khi-nạp)
7. **Quên `Include` rồi mới map thì sao?** AutoMapper: `OrganizerName` trống, không báo; viết tay: `NullReferenceException`. Không `Include` gì mà có `Min(...)` → `Sequence contains no elements`. → [9.2](#92-quên-include-rồi-mới-map-đã-thử)
8. **`ProjectTo` có giới hạn gì?** Chỉ dịch được phần biểu diễn bằng Expression; `BeforeMap` / `AfterMap`, custom resolver, `ConvertUsing(Func)` không chạy trong projection. → [9.1](#91-map-trong-sql-hay-map-sau-khi-nạp)
9. **AutoMapper, Mapster, Mapperly khác nhau thế nào?** AutoMapper: Expression lúc khởi động, cần `CreateMap`, license Lucky Penny từ v15. Mapster: Expression lúc chạy, không cần cấu hình, MIT. Mapperly: source generator, cảnh báo build `RMG012` / `RMG020`, đọc được code sinh, Apache-2.0. → [11](#11-automapper-mapster-mapperly-hay-viết-tay)
10. **Source generator (Mapperly) lợi gì so với reflection / Expression lúc chạy?** Code sinh lúc build: không tốn chi phí dựng lúc chạy, nhanh như viết tay, lỗi lộ lúc build, debug / F12 được, hợp AOT / trimming. → [8](#8-mapperly)
11. **Dùng thư viện mapper có làm app chậm không?** Có, nhưng nhỏ: lab DTO có `Min(...)` viết tay 46 ns, AutoMapper 800 ns; 20 object × 800 ns = 16 µs ≪ truy vấn DB vài ms. → [11](#11-automapper-mapster-mapperly-hay-viết-tay)
12. **Chuyện license AutoMapper / MediatR là gì?** Từ 07/2025 (AutoMapper 15, MediatR 13) thuộc Lucky Penny: RPL 1.5 hoặc thương mại, có Community miễn phí cho tổ chức nhỏ. Không key vẫn chạy, chỉ log `warn` → dễ vi phạm ở production. → [6](#6-license-automapper-và-mediatr)
13. **Viết tay mapping có ưu nhược gì?** Ưu: lỗi biên dịch, `required` bắt quên gán, null ném ngay, dễ debug, không phụ thuộc thư viện. Nhược: lặp nhiều dòng, giữ hai bản (hàm + `Expression`). → [4](#4-viết-tay)
14. **Có nên đặt logic nghiệp vụ trong `MapFrom`?** Không — khó tìm, khó test, F12 không tới. Mapping chỉ chép / đổi hình dạng. → [13](#13-bẫy-hay-gặp)
15. **Đổi tên property bằng IDE thì mapping thế nào?** Viết tay / Mapperly: lỗi / cảnh báo build. AutoMapper / Mapster: build xanh, map hỏng im lặng — chỉ Assert trong test bắt được. → [3](#3-lỗi-mapping-lộ-ra-lúc-nào)
16. **Mapster dùng khi nào?** Muốn map nhanh không cần cấu hình, license MIT, cần cấu hình lúc chạy; nhớ bật `RequireDestinationMemberSource` + `Compile()` để bắt lỗi sớm. → [7](#7-mapster)
17. **Trong project của bạn chọn cách map nào, vì sao?** TicketHub: đọc bằng `Select` projection viết tay (`EventQueries`), ghi qua `Event.Create` / `Publish`; nhiều DTO thì Mapperly. Không AutoMapper vì lỗi im lặng + license. → [10](#10-tickethub-chọn-cách-nào)

## 15. Nguồn

- AutoMapper — Documentation (Getting started, Configuration validation, Queryable Extensions / `ProjectTo`): https://docs.automapper.io/
- AutoMapper — trang chủ và pricing / license (Lucky Penny): https://automapper.io/
- Jimmy Bogard — AutoMapper and MediatR Commercial Editions Launch Today (02/07/2025): https://www.jimmybogard.com/automapper-and-mediatr-commercial-editions-launch-today/
- Mapster (MIT): https://github.com/MapsterMapper/Mapster · Wiki: https://github.com/MapsterMapper/Mapster/wiki
- Mapperly (Apache-2.0): https://github.com/riok/mapperly · Docs: https://mapperly.riok.app/docs/intro/ · Analyzer diagnostics: https://mapperly.riok.app/docs/configuration/analyzer-diagnostics/ · Flattening: https://mapperly.riok.app/docs/configuration/flattening/
- EF Core — Efficient querying (projection): https://learn.microsoft.com/ef/core/performance/efficient-querying
