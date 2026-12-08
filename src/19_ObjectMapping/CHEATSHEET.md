# Object Mapping — AutoMapper, Mapster, Mapperly, viết tay — Sổ tay tra cứu (Mục 19)

> Ôn nhanh: lý thuyết ngắn, cú pháp, ví dụ, sơ đồ. Bài học chi tiết và thực hành: [README.md](README.md). Code chạy được: [MappingLab/](MappingLab/).
>
> Phiên bản: .NET 10, `AutoMapper` 16.3.0, `Mapster` 10.0.13, `Riok.Mapperly` 4.3.1, EF Core 10.

## Mục lục

- [1. Vì sao map Entity ↔ DTO](#1-vì-sao-map-entity--dto)
- [2. Ví dụ dùng chung](#2-ví-dụ-dùng-chung)
- [3. Viết tay](#3-viết-tay)
- [4. AutoMapper](#4-automapper)
- [5. License AutoMapper](#5-license-automapper)
- [6. Mapster](#6-mapster)
- [7. Mapperly](#7-mapperly)
- [8. Mapping và EF Core](#8-mapping-và-ef-core)
- [9. So sánh và chọn](#9-so-sánh-và-chọn)
- [10. Bẫy hay gặp](#10-bẫy-hay-gặp)
- [11. Câu hỏi phỏng vấn hay gặp](#11-câu-hỏi-phỏng-vấn-hay-gặp)

---

## 1. Vì sao map Entity ↔ DTO

| | Entity | DTO |
|---|---|---|
| Là gì | Mô hình nghiệp vụ + lưu trữ | Hợp đồng API |
| Chứa | Navigation, cột nội bộ, quy tắc (`Publish()`) | Chỉ field client cần, đặt tên theo client |
| Đổi khi | DB / nghiệp vụ đổi | API đổi (có version) |

Trả thẳng entity → lộ cột nội bộ, vòng tham chiếu khi serialize, đổi DB = đổi API.

```mermaid
flowchart LR
    DB["Bảng events"] --> E["Entity Event"]
    E -- "đọc: project / map" --> D["EventSummaryDto"]
    R["CreateEventRequest"] -- "ghi: method domain" --> E2["Event.Create(...)"]
```

Đọc: entity → DTO (map được). Ghi: request → **method của domain** (không map thẳng vào entity).

---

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

Dữ liệu mẫu:

| Event.Title | Status | Organizer.Name | TicketTypes (Price) |
|---|---|---|---|
| Concert mùa đông | Published | Nhà hát Lớn | VIP 500.000 · Thường 200.000 |

DTO mong muốn:

| Title | Status | OrganizerName | TicketTypesCount | MinPrice |
|---|---|---|---|---|
| Concert mùa đông | "Published" | Nhà hát Lớn | 2 | 200.000 |

---

## 3. Viết tay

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

- Đổi tên property → **lỗi biên dịch**. DTO có `required` / constructor → quên gán cũng lỗi biên dịch.
- Null → `NullReferenceException` ngay (không giấu lỗi).
- Nhược: nhiều dòng lặp; hàm và `Expression` là hai bản (có thể chỉ giữ `Expression` rồi `.Compile()` khi cần dùng trong bộ nhớ).

---

## 4. AutoMapper

### 4.1 Cài và đăng ký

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

### 4.2 Profile và quy ước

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

| DTO | Nguồn | Quy ước |
|---|---|---|
| `Title` | `Title` | Cùng tên |
| `OrganizerName` | `Organizer.Name` | **Flattening** |
| `TicketTypesCount` | `TicketTypes.Count` | Flattening tới `Count` |
| `Status` (string) | `Status` (enum) | Enum → chuỗi |
| `MinPrice` | — | **Không đoán được → 0, không báo** |

### 4.3 Cấu hình hay dùng

```csharp
CreateMap<Event, EventDetailDto>()
    .ForMember(d => d.Capacity, o => o.MapFrom(s => s.TicketTypes.Sum(t => t.Quantity)))
    .ForMember(d => d.InternalNote, o => o.Ignore())                 // cố ý không map
    .ForMember(d => d.Venue, o => o.NullSubstitute("Chưa có địa điểm"))
    .ForMember(d => d.Discount, o => o.Condition(s => s.Status == EventStatus.Published));

CreateMap<TicketType, TicketTypeDto>().ReverseMap();                 // map cả hai chiều
CreateMap<Money, string>().ConvertUsing(m => $"{m.Amount:N0} {m.Currency}");   // tự viết cả hàm
```

### 4.4 Dùng

```csharp
var dto = mapper.Map<EventSummaryDto>(entity);
var dtos = mapper.Map<List<EventSummaryDto>>(entities);   // collection tự map từng phần tử
mapper.Map(request, existingDto);                           // map vào object có sẵn

var list = await db.Events.ProjectTo<EventSummaryDto>(mapper.ConfigurationProvider).ToListAsync(ct);   // dịch sang SQL
```

### 4.5 Lỗi lộ ra lúc nào

| Tình huống (đã thử) | `Map` | `AssertConfigurationIsValid()` |
|---|---|---|
| Field đích không có nguồn | Giá trị mặc định, **không báo** | `AutoMapperConfigurationException` — `Unmapped properties: MinPrice` |
| Chưa `CreateMap` cặp type | `AutoMapperMappingException: Missing type map configuration` | — |
| Quên `Include` navigation | Flattening bỏ qua null → **trống, không báo** | — |

Assert kiểm tra **mọi** map → một unit test bảo vệ cả dự án:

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

---

## 5. License AutoMapper

| Bản | License |
|---|---|
| ≤ 14 | MIT — không còn cập nhật |
| ≥ 15 (07/2025, Lucky Penny Software) | **RPL 1.5** (phần mềm của bạn phải công bố mã nguồn) **hoặc** license thương mại (có Community miễn phí cho tổ chức nhỏ — xem trang Lucky Penny) |

- Không có key: **vẫn chạy**, log `warn`:
  ```text
  You do not have a valid license key for the Lucky Penny software AutoMapper. This is allowed for development and testing scenarios. If you are running in production you are required to have a licensed version.
  ```
- Key = JWT kiểm tra trên máy (không gọi mạng); key sai → log `crit`, vẫn map.
- MediatR đổi license cùng đợt.
- NU1903: 16.2.0 bị cảnh báo lỗ hổng mức cao → dùng 16.3.0.

---

## 6. Mapster

```bash
dotnet add package Mapster --version 10.0.13
```

```csharp
// Không cấu hình — chạy ngay (cùng tên, flattening, enum → chuỗi)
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

`ProjectToType` vs `ProjectTo` (đã thử): Mapster lấy `Status` dạng số rồi đổi chuỗi trong .NET; AutoMapper / `Select` đổi bằng `CASE` trong SQL.

---

## 7. Mapperly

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

Field tính toán (`MinPrice`) không thêm được bằng `with` trong projection → danh sách cần field tính toán thì dùng `Select` viết tay.

Cảnh báo **lúc build** (đã thử):

| Mã | Nghĩa |
|---|---|
| `RMG012` | Field đích không tìm thấy nguồn (`MinPrice`) |
| `RMG020` | Field nguồn không được map (`OrganizerId`) |

Có thể nâng thành lỗi: `<WarningsAsErrors>RMG012;RMG020</WarningsAsErrors>` trong `.csproj`. Code sinh ra xem được bằng F12 / `obj/.../generated`.

---

## 8. Mapping và EF Core

### 8.1 Hai cách

| Cách | SQL (đã thử) |
|---|---|
| `ProjectTo` / `ProjectToType` / `Select(expression)` | Chỉ cột DTO cần + `JOIN` + subquery |
| `ToList()` rồi `Map` | **Mọi cột** của bảng; navigation chỉ có nếu `Include` |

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

### 8.2 Quên `Include` rồi mới map (đã thử)

| Nạp | AutoMapper | Viết tay |
|---|---|---|
| `Include(TicketTypes)`, quên `Organizer` | `OrganizerName` **trống** | `NullReferenceException` |
| Không `Include` gì | `AutoMapperMappingException` → gốc `Sequence contains no elements` | — |

→ Danh sách đọc: **luôn project trong truy vấn**.

---

## 9. So sánh và chọn

| | AutoMapper 16 | Mapster 10 | Mapperly 4 | Viết tay |
|---|---|---|---|---|
| License | RPL 1.5 / thương mại | MIT | Apache-2.0 | — |
| Cách chạy | Expression lúc khởi động | Expression lúc chạy | Sinh code lúc biên dịch | Code thường |
| Cần cấu hình | `CreateMap` | Không | `partial` method | — |
| Thiếu nguồn | Mặc định im lặng; Assert bắt | Mặc định im lặng; `Compile()` bắt | Cảnh báo build | Lỗi build (`required`) |
| Projection EF | `ProjectTo` | `ProjectToType` | `IQueryable` method | `Select` |
| Debug / F12 | Khó | Khó | Đọc được code sinh | Dễ |

Tốc độ (Release, Stopwatch, 1 triệu lần, lượt cuối):

| DTO | Viết tay | Mapperly | Mapster | AutoMapper |
|---|---|---|---|---|
| Phẳng | 12 ns | 12 ns | 24 ns | 66 ns |
| Có `Min(...)` | 48 ns | 53 ns | 716 ns | 782 ns |

20 object × 800 ns = 16 µs ≪ truy vấn DB vài ms → **tốc độ hiếm khi là lý do chọn**.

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

**TicketHub**: giữ `Select` projection viết tay (`EventQueries`); ghi qua `Event.Create` / `Publish`; nhiều DTO → Mapperly. Không AutoMapper (lỗi im lặng + license, repo private không đáp ứng RPL).

---

## 10. Bẫy hay gặp

| Bẫy | Hậu quả | Cách đúng |
|---|---|---|
| Không gọi `AssertConfigurationIsValid` | Field mới / đổi tên → 0 / null im lặng | Unit test Assert; Mapster `RequireDestinationMemberSource` + `Compile()` |
| `ToList()` rồi `Map` cho danh sách | Đọc mọi cột, phải `Include`, quên thì trống im lặng | `ProjectTo` / `Select` |
| `ReverseMap` / `Adapt` request vào entity | Bỏ qua quy tắc domain, mass assignment (`Status`, `OrganizerId`) | Method của domain |
| Logic nghiệp vụ trong `MapFrom` | Khó tìm, khó test, F12 không tới | Mapping chỉ chép / đổi hình dạng |
| Nâng AutoMapper / MediatR ≥ 15 không xem license | Vi phạm license ở production (app vẫn chạy) | Có key / giữ v14 / đổi thư viện |
| Đổi tên property bằng IDE | AutoMapper / Mapster hỏng map, build vẫn xanh | Assert trong test; hoặc viết tay / Mapperly |
| `Min` / `Max` trên danh sách có thể rỗng | `Sequence contains no elements` | Kiểm tra rỗng, hoặc `Min(t => (decimal?)t.Price)` |
| Bỏ qua cảnh báo NU1903 | Dùng bản có lỗ hổng | Nâng bản (AutoMapper 16.2.0 → 16.3.0) |

---

## 11. Câu hỏi phỏng vấn hay gặp

**Câu 1: Vì sao không trả thẳng entity ra API mà phải map sang DTO?**
Entity là mô hình nghiệp vụ + lưu trữ; DTO là hợp đồng API. Trả thẳng entity → lộ cột nội bộ, vòng tham chiếu khi serialize navigation, đổi DB là đổi API. DTO chỉ chứa field client cần, đặt tên theo client. → xem [mục 1](#1-vì-sao-map-entity--dto)

**Câu 2: Map request vào entity (`ReverseMap`, `Adapt`) có nên không?**
Không nên. Bỏ qua quy tắc domain và dễ dính mass assignment (client gửi kèm `Status`, `OrganizerId`). Chiều ghi gọi method của domain: `Event.Create(...)`, `Publish()`. Mapping chỉ dùng cho chiều đọc entity → DTO. → xem [mục 1](#1-vì-sao-map-entity--dto)

**Câu 3: AutoMapper dùng quy ước gì? Field không khớp quy ước thì sao?**
Cùng tên, flattening (`OrganizerName` ← `Organizer.Name`, `TicketTypesCount` ← `TicketTypes.Count`), enum → chuỗi. Field không đoán được (vd. `MinPrice`) → giá trị mặc định 0, **không báo lỗi**. Phải `ForMember(... MapFrom(...))`. → xem [mục 4.2](#42-profile-và-quy-ước)

**Câu 4: Làm sao phát hiện sớm lỗi map im lặng của AutoMapper?**
Viết một unit test gọi `configuration.AssertConfigurationIsValid()`: kiểm mọi map, field đích không có nguồn → `AutoMapperConfigurationException` "Unmapped properties". Với Mapster: `RequireDestinationMemberSource = true` + `config.Compile()`. Bẫy kèm theo: đổi tên property bằng IDE thì build vẫn xanh nhưng map hỏng. → xem [mục 4.5](#45-lỗi-lộ-ra-lúc-nào)

**Câu 5: `ProjectTo` khác `ToList()` rồi `Map` thế nào?**
`ProjectTo` / `ProjectToType` / `Select(expression)` dịch mapping thành SQL: chỉ lấy cột DTO cần + `JOIN` + subquery, không cần `Include`. `ToList()` rồi `Map` đọc mọi cột, entity được track, navigation chỉ có nếu `Include` — quên thì AutoMapper để trống im lặng. Danh sách đọc từ DB → luôn project trong truy vấn. → xem [mục 8.1](#81-hai-cách)

**Câu 6: Quên `Include` rồi mới map thì chuyện gì xảy ra?**
Đã thử: AutoMapper để `OrganizerName` trống, không báo; viết tay ném `NullReferenceException`. Không `Include` gì mà có `Min(...)` → `Sequence contains no elements`. → xem [mục 8.2](#82-quên-include-rồi-mới-map-đã-thử)

**Câu 7: AutoMapper, Mapster, Mapperly khác nhau thế nào?**
- AutoMapper: dựng Expression lúc khởi động, cần `CreateMap`, từ v15 đổi license (RPL 1.5 / thương mại).
- Mapster: dựng lúc chạy, không cần cấu hình, MIT.
- Mapperly: source generator sinh code lúc biên dịch, thiếu nguồn → cảnh báo build (`RMG012`, `RMG020`), F12 đọc được code sinh, Apache-2.0. → xem [mục 9](#9-so-sánh-và-chọn)

**Câu 8: Dùng thư viện mapper có làm app chậm không?**
Có chậm hơn viết tay (lab: DTO có `Min(...)` — viết tay 48 ns, Mapperly 53 ns, AutoMapper 782 ns), nhưng 20 object × 800 ns = 16 µs, rất nhỏ so với truy vấn DB vài ms. Tốc độ hiếm khi là lý do chọn; lý do chính là lỗi lộ ra lúc nào, debug, license. → xem [mục 9](#9-so-sánh-và-chọn)

**Câu 9: Chuyện license của AutoMapper là gì?**
Từ v15 (07/2025, Lucky Penny Software): RPL 1.5 hoặc license thương mại. Không có key app vẫn chạy, chỉ log cảnh báo → dễ vi phạm ở production mà không biết. MediatR đổi license cùng đợt. Lựa chọn: mua key, giữ v14 (MIT, không còn cập nhật), hoặc đổi thư viện. → xem [mục 5](#5-license-automapper)

**Câu 10: Viết tay mapping có ưu nhược gì?**
Ưu: đổi tên property → lỗi biên dịch; DTO `required` → quên gán cũng lỗi; null → lỗi ngay, không giấu; dễ debug. Nhược: nhiều dòng lặp, phải giữ hai bản (hàm cho object + `Expression` cho EF). → xem [mục 3](#3-viết-tay)

**Câu 11: Có nên đặt logic nghiệp vụ trong `MapFrom` không?**
Không. Khó tìm, khó test, F12 không tới. Mapping chỉ chép / đổi hình dạng; logic để ở domain / service. → xem [mục 10](#10-bẫy-hay-gặp)

**Câu 12: Trong project của bạn chọn cách map nào, vì sao?**
TicketHub: đọc danh sách bằng `Select` projection viết tay (`EventQueries`); ghi qua `Event.Create` / `Publish`; nếu nhiều DTO thì Mapperly (lỗi lúc build, miễn phí). Không dùng AutoMapper vì lỗi im lặng và license (repo private không đáp ứng RPL). → xem [mục 9](#9-so-sánh-và-chọn)
