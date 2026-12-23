# Mục 19: Object Mapping — AutoMapper, Mapster, Mapperly và mapping viết tay

> Roadmap: [roadmap.sh/aspnet-core](https://roadmap.sh/aspnet-core) → Object Mapping (AutoMapper, Mapster, Manual Mapping) · Kế hoạch TECH: buổi #43
>
> Phiên bản: .NET 10, `AutoMapper` 16.3.0 (license Lucky Penny; 16.2.0 bị cảnh báo lỗ hổng NU1903), `Mapster` 10.0.13 (MIT), `Riok.Mapperly` 4.3.1 (Apache-2.0), EF Core SQLite 10.0.14 — project console [MappingLab/](MappingLab/). TicketHub **không** đổi (giữ `Select` projection viết tay — mục 2.F).
>
> Tra nhanh: [CHEATSHEET.md](CHEATSHEET.md)

---

## 1. Mục tiêu bài học (Why & What)

- **Vấn đề giải quyết**:
  - *(Buổi 43)* Hiểu vì sao cần chuyển Entity ↔ DTO và cái giá của viết tay.
  - *(Buổi 43)* Dùng AutoMapper: quy ước tự map, `Profile`, `ForMember`, `AssertConfigurationIsValid`, `ProjectTo` với EF Core.
  - *(Buổi 43)* Biết chuyện **license** của AutoMapper từ v15 và các lựa chọn thay thế: **Mapster** (MIT), **Mapperly** (source generator, Apache-2.0), viết tay.
  - *(Buổi 43)* Biết lỗi mapping lộ ra **lúc nào** (biên dịch / khởi động / chạy) với từng cách, và chọn cách phù hợp cho TicketHub.

- **Vị trí trong lộ trình**:
  - Dựa trên mục 9 (DTO, không trả entity), mục 7 (EF Core projection, `Include`), mục 14 (TicketHub — `EventQueries` dùng `Select`), mục 13 (domain giữ quy tắc → không map DTO vào entity).
  - Sau mục này: mục 20+ (Validation, Testing — đặt `AssertConfigurationIsValid` trong unit test), chọn thư viện có license phù hợp khi làm dự án công ty.

---

## 2. Bản chất kỹ thuật & Cơ chế bên dưới (Under the Hood)

### A. Vì sao phải map Entity ↔ DTO (buổi 43)

- Entity là mô hình **nghiệp vụ + lưu trữ** (navigation, cột nội bộ, quy tắc). DTO là **hợp đồng API** — chỉ những gì client cần, đặt tên theo client.
- Trả thẳng entity: lộ cột nội bộ (`OrganizerId`, `Description` dài), vòng tham chiếu khi serialize, đổi DB là đổi API (mục 9).
- Viết tay mỗi DTO một hàm `new Dto { A = s.A, B = s.B, ... }` → nhiều dòng lặp lại. Thư viện mapping hứa: **khai báo một lần, tự map theo quy ước**.

### B. AutoMapper — quy ước và cấu hình (buổi 43)

```csharp
public class EventProfile : Profile
{
    public EventProfile()
    {
        CreateMap<Event, EventSummaryDto>()
            .ForMember(d => d.MinPrice, o => o.MapFrom(s => s.TicketTypes.Min(t => t.Price)));
    }
}

var configuration = new MapperConfiguration(cfg => cfg.AddProfile<EventProfile>(), loggerFactory);   // v15+: cần ILoggerFactory
configuration.AssertConfigurationIsValid();
var dto = configuration.CreateMapper().Map<EventSummaryDto>(entity);

// ASP.NET Core
builder.Services.AddAutoMapper(cfg => cfg.LicenseKey = "...", typeof(EventProfile));   // tiêm IMapper
```

Quy ước tự map (đã thử, chỉ với `CreateMap<Event, EventSummaryDto>()` không cấu hình gì thêm):

| Field DTO | Lấy từ | Quy ước |
|---|---|---|
| `Title`, `Venue`, `StartsAt` | Cùng tên | Trùng tên |
| `OrganizerName` | `Organizer.Name` | **Flattening**: tên navigation + tên property |
| `TicketTypesCount` | `TicketTypes.Count` | Flattening tới `Count` |
| `Status` (string) | `Status` (enum) | Tự đổi enum → chuỗi |
| `MinPrice` | — | Không đoán được → **0**, không báo lỗi |

Cấu hình hay dùng: `ForMember(d => d.X, o => o.MapFrom(s => ...))`, `o.Ignore()`, `ReverseMap()` (map ngược DTO → entity), `ConvertUsing(...)` (tự viết cả hàm), `BeforeMap` / `AfterMap`.

**Lỗi lộ ra lúc nào** (đã thử):

| Tình huống | `Map` | `AssertConfigurationIsValid()` |
|---|---|---|
| Field DTO không có nguồn (`MinPrice`, `Capacity`) | Để **giá trị mặc định** (0), **không báo** | `AutoMapperConfigurationException` — liệt kê `Unmapped properties: MinPrice` |
| Chưa `CreateMap` cho cặp type | `AutoMapperMappingException: Missing type map configuration or unsupported mapping.` | — |

- `AssertConfigurationIsValid` kiểm tra **mọi** map trong cấu hình: thêm một map hỏng (`EventCapacityDto`) thì map đang đúng (`EventSummaryDto`) cũng làm Assert đỏ (đã thử).
- Gọi Assert trong **unit test** (hoặc lúc khởi động) — không gọi thì lỗi chỉ lộ ra khi người dùng thấy số 0.

### C. License của AutoMapper (buổi 43)

- Từ **v15 (07/2025)** AutoMapper thuộc **Lucky Penny Software**. File `LICENSE.md` trong package 16.2.0 (giống 16.3.0): dùng theo **RPL 1.5** (phải công bố mã nguồn phần mềm của bạn) **hoặc** mua license thương mại. Theo trang của Lucky Penny có bản Community miễn phí cho tổ chức nhỏ — điều kiện cụ thể cần đọc lại trang license khi dùng thật.
- Bản **14 trở về trước**: MIT, nhưng không còn được cập nhật / vá lỗi.
- Không có key (đã thử): **vẫn chạy**, mỗi lần tạo `MapperConfiguration` ghi log `warn`:
  ```
  You do not have a valid license key for the Lucky Penny software AutoMapper. This is allowed for development and testing scenarios. If you are running in production you are required to have a licensed version.
  ```
- Key là một **JWT kiểm tra ngay trên máy** (không gọi mạng); key sai → log `crit` "Error validating the Lucky Penny software license key", vẫn map bình thường (đã thử).
- MediatR cũng chuyển sang Lucky Penny cùng đợt — dự án công ty cần kiểm tra license trước khi nâng bản.

### D. Các lựa chọn thay thế (buổi 43)

| | AutoMapper 16 | Mapster 10 | Mapperly 4 | Viết tay |
|---|---|---|---|---|
| License | RPL 1.5 / thương mại | **MIT** | **Apache-2.0** | — |
| Cách chạy | Dựng Expression lúc khởi động | Dựng Expression lúc chạy (có thể sinh code bằng Mapster.Tool) | **Source generator**: sinh code C# lúc biên dịch | Code thường |
| Cần cấu hình mới chạy | Có (`CreateMap`) | **Không** — `entity.Adapt<Dto>()` chạy ngay | Có (khai báo `partial` method) | — |
| Field đích không có nguồn | Mặc định 0; Assert bắt | Mặc định 0 (đã thử); `RequireDestinationMemberSource` + `Compile()` bắt | **Cảnh báo lúc build** `RMG012` (đã thử) | **Lỗi biên dịch** nếu dùng `required` / constructor; quên gán thì không ai bắt |
| Field nguồn không dùng | — | — | Cảnh báo `RMG020` (đã thử) | — |
| Projection cho EF | `ProjectTo<T>(config)` | `ProjectToType<T>(config)` | `IQueryable` projection method | `Select(expression)` |
| Debug / F12 | Khó — cấu hình, không phải code | Khó | **Đọc được code sinh ra** | Dễ |
| Tốc độ (DTO phẳng, đã thử) | ~66 ns | ~24 ns | ~12 ns | ~12 ns |

Số đo bằng Stopwatch, Release, 1 triệu lần, lấy lượt cuối (sau JIT):

| DTO | Viết tay | Mapperly | Mapster | AutoMapper |
|---|---|---|---|---|
| Phẳng (6 field, không tính toán) | 12 ns | 12 ns | 24 ns | 66 ns |
| Có `MinPrice = TicketTypes.Min(...)` | 46 ns | 54 ns | 701 ns | 800 ns |

→ Chênh nhau vài chục tới vài trăm **nano**giây mỗi object; một truy vấn DB là vài **mili**giây (nhiều hơn ~10.000 lần). Tốc độ hiếm khi là lý do chọn — **lỗi lộ ra lúc nào** và **license** quan trọng hơn.

```mermaid
flowchart LR
    A["Viết tay / Mapperly"] -- "sai tên, thiếu field" --> B["Biên dịch: lỗi / cảnh báo"]
    C["AutoMapper / Mapster có validate"] -- "sai tên, thiếu field" --> D["Khởi động / unit test: exception"]
    E["AutoMapper / Mapster không validate"] -- "sai tên, thiếu field" --> F["Chạy thật: giá trị mặc định, không ai biết"]
```

### E. Mapping và EF Core: map trong SQL hay map sau khi nạp (buổi 43)

| Cách | SQL (đã thử) | Ghi chú |
|---|---|---|
| `db.Events.ProjectTo<EventSummaryDto>(config)` | `SELECT e.Id, e.Title, ..., o.Name AS OrganizerName, (SELECT COUNT(*) ...), (SELECT MIN(t0.Price) ...) FROM Events e INNER JOIN Organizers o` | **Giống hệt** `Select` viết tay; **không** đọc cột `Description` |
| `db.Events.ProjectToType<EventSummaryDto>(config)` (Mapster) | Gần giống — đổi enum → chuỗi ở phía .NET thay vì `CASE` trong SQL | |
| `db.Events.Select(ManualMapping.Projection)` | Như `ProjectTo` | Cách TicketHub đang làm |
| `db.Events.ToList()` rồi `mapper.Map(...)` | `SELECT e.Id, e.Description, e.OrganizerId, ...` — **mọi cột** của bảng | Thiếu navigation nếu quên `Include` |

Quên `Include` rồi mới `Map` (đã thử):

| Nạp | AutoMapper | Viết tay |
|---|---|---|
| `Include(TicketTypes)`, quên `Organizer` | `OrganizerName` **trống**, không lỗi | `NullReferenceException` |
| Không `Include` gì | `AutoMapperMappingException` → gốc `InvalidOperationException: Sequence contains no elements` (`Min` trên danh sách rỗng) | — |

→ AutoMapper bỏ qua null khi flattening → lỗi **im lặng**; viết tay ném lỗi ngay. Với danh sách đọc, luôn **project trong truy vấn** (`ProjectTo` / `Select`), không nạp entity rồi map.

### F. Chọn cho TicketHub (buổi 43)

- Phía đọc đã dùng **`Select` projection viết tay** trong `EventQueries` (mục 14, #39): SQL chỉ lấy cột cần, lỗi lộ lúc biên dịch, không phụ thuộc thư viện → **giữ nguyên**.
- Phía ghi không map DTO → entity: tạo entity bằng `Event.Create(...)` để đi qua quy tắc nghiệp vụ — **không** `ReverseMap` / `Adapt` request vào entity.
- Khi số DTO tăng nhiều và viết tay thành gánh nặng: chọn **Mapperly** (lỗi lúc biên dịch, không license, nhanh như viết tay); Mapster nếu cần cấu hình lúc chạy. Không thêm AutoMapper vào dự án mới vì license + lỗi chỉ lộ lúc chạy.

---

## 3. Code & Kịch Bản Thực Hành (Code & Verify)

### A. MappingLab — AutoMapper, Mapster, Mapperly, viết tay (buổi 43)

**Đã làm sẵn** ([MappingLab/](MappingLab/), trong `learning-notes.slnx`):
- `Domain.cs`: `Event`, `Organizer`, `TicketType`, `LabDbContext` (SQLite trong RAM), seed 1 sự kiện có `Description` 5.000 ký tự + 2 hạng vé.
- `Dtos.cs`: `EventSummaryDto` (đặt tên theo quy ước flattening), `EventCapacityDto`.
- `ManualMapping.cs` (viết tay: hàm + `Expression` cho EF), `MapperlyMapping.cs` (Mapperly, xong sẵn).
- `Program.cs`: chạy lần lượt các bước, in câu SQL; bước chưa làm in `⏭ Chưa làm TODO`.

**Bạn viết** (`TODO (buổi #43)`):
1. `AutoMapperMapping.cs`: `CreateMap<Event, EventSummaryDto>()` **chưa** `ForMember`; `CreateConfiguration` trả `new MapperConfiguration(cfg => cfg.AddProfile<EventProfile>(), loggerFactory)` → chạy.
2. Thêm `ForMember` cho `MinPrice` → chạy.
3. Thêm `CreateMap<Event, EventCapacityDto>()` → chạy; rồi (3b) sửa để Assert qua: `Capacity` = tổng `Quantity`.
4. `ListWithProjectTo`: `db.Events.ProjectTo<EventSummaryDto>(configuration).ToList()` → chạy, so 2 câu SQL.
5. (Không phải viết) đọc kết quả bước 5.
6. `MapsterMapping.cs`: `TypeAdapterConfig` (`RequireDestinationMemberSource`, `Map` cho `MinPrice`, `Compile()`), `ProjectToType`.
7. `dotnet run -c Release -- bench`.

Chạy: `dotnet run --project src/19_ObjectMapping/MappingLab` (từ thư mục `learning-notes`).

**Đoán trước khi chạy:**
1. Bước 1 — chỉ `CreateMap<Event, EventSummaryDto>()`: `OrganizerName`, `TicketTypesCount`, `Status`, `MinPrice` ra giá trị gì? `AssertConfigurationIsValid` OK hay lỗi?
2. Bước 3 — trước khi thêm `CreateMap<Event, EventCapacityDto>()`, bước 3 in gì? Thêm xong (chưa sửa 3b): bước 3 in `Capacity` bao nhiêu, và kết quả Assert ở bước 1–2 (đang OK sau bước 2) có đổi không?
3. Lab không có license key AutoMapper. Chương trình có chạy không? Nếu có thì có dấu hiệu gì?
4. Bước 4 — câu SQL của `ProjectTo` có đọc cột `Description` không? Khác gì câu SQL của `Select` viết tay?
5. Bước 5 — nạp entity bằng `Include(TicketTypes)` nhưng quên `Include(Organizer)`, rồi map: AutoMapper ra gì, viết tay ra gì? Không `Include` gì thì AutoMapper ra gì?
6. Bước 6 — `sample.Adapt<EventSummaryDto>()` **không** cấu hình: `MinPrice` bao nhiêu? `Adapt<EventCapacityDto>()` có báo lỗi về `Capacity` không?
7. Bước 7 — xếp 4 cách từ nhanh tới chậm. Chậm nhất chậm hơn nhanh nhất khoảng bao nhiêu lần? Với một API mỗi request đọc 20 sự kiện từ DB, có đáng lo không?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. `OrganizerName = Nhà hát Lớn` (flattening `Organizer.Name`), `TicketTypesCount = 2` (`TicketTypes.Count`), `Status = Published` (enum → chuỗi), **`MinPrice = 0`** — không lỗi lúc `Map`. Assert **lỗi**: `Unmapped properties: MinPrice`.
2. Trước khi thêm map: `💥 AutoMapperMappingException: Missing type map configuration or unsupported mapping.` (AutoMapper không tự map cặp type chưa khai báo). Thêm xong: **`Capacity = 0`** im lặng; Assert ở bước 1–2 **đỏ lại** với `Unmapped properties: Capacity` — Assert kiểm tra **mọi** map. Sửa 3b (`MapFrom(s => s.TicketTypes.Sum(t => t.Quantity))`) → `Capacity = 400`, Assert OK.
3. **Chạy bình thường**, mỗi lần tạo cấu hình ghi `warn: LuckyPennySoftware.AutoMapper.License ... This is allowed for development and testing scenarios. If you are running in production you are required to have a licensed version.`
4. **Không** đọc `Description`; chỉ lấy đúng cột của DTO + `INNER JOIN Organizers` + 2 subquery `COUNT(*)` / `MIN(Price)`. **Giống hệt** câu SQL của `Select` viết tay (kể cả `CASE` đổi enum → chuỗi).
5. Quên `Organizer`: AutoMapper → `OrganizerName` **trống**, không lỗi; viết tay → `NullReferenceException`. Không `Include` gì: AutoMapper → `AutoMapperMappingException`, gốc `InvalidOperationException: Sequence contains no elements` (`Min` trên danh sách hạng vé rỗng).
6. `MinPrice = 0` (không tự đoán được, không báo); `Capacity = 0`, **không** lỗi — Mapster mặc định không kiểm tra. Có `RequireDestinationMemberSource = true` + `Compile()` thì map thiếu nguồn ném `CompileException` lúc `Compile()` (đã thử).
7. Lượt cuối: viết tay ~46 ns ≈ Mapperly ~54 ns ≪ Mapster ~700 ns < AutoMapper ~800 ns — chậm nhất ~**15–17 lần** (do `MinPrice` gọi `Min` trong Expression; DTO phẳng chỉ chênh ~2–5 lần). 20 object × 800 ns = **16 µs**, còn truy vấn DB vài **ms** → **không đáng lo** cho API thường.

</details>

---

## 4. Bẫy thường gặp & Best Practices (Gotchas)

### A. Không gọi `AssertConfigurationIsValid` (buổi 43)

Thêm field vào DTO, đổi tên property entity → AutoMapper / Mapster để giá trị mặc định, không ai biết tới khi người dùng thấy `0` / `null`. Đặt Assert trong unit test (`new MapperConfiguration(...).AssertConfigurationIsValid()`), Mapster: `RequireDestinationMemberSource` + `Compile()`.

### B. Nạp entity rồi mới map (buổi 43)

`ToList()` rồi `Map` → đọc mọi cột (cả cột nặng), cần `Include` đủ, quên thì AutoMapper **im lặng** để trống. Danh sách đọc: `ProjectTo` / `ProjectToType` / `Select`.

### C. Map ngược DTO → Entity (`ReverseMap`, `Adapt` vào entity) (buổi 43)

Ghi đè thẳng property → bỏ qua quy tắc nghiệp vụ trong entity (`Publish()` kiểm tra có hạng vé), dễ dính **mass assignment** (client gửi thêm `OrganizerId`, `Status`). Tạo / sửa entity bằng method của domain.

### D. Nhét logic nghiệp vụ vào profile (buổi 43)

`MapFrom` gọi service, tính giá, kiểm tra quyền → logic nằm trong cấu hình, khó tìm, khó test, khó debug (F12 không tới). Mapping chỉ chép / đổi hình dạng dữ liệu.

### E. Nâng AutoMapper lên v15+ / MediatR lên v13+ mà không xem license (buổi 43)

Production không có key → vi phạm license (log chỉ cảnh báo, app vẫn chạy nên dễ không để ý). Kiểm tra điều kiện license, hoặc giữ v14 (MIT, không còn vá lỗi), hoặc chuyển Mapster / Mapperly / viết tay.

### F. Tìm usages / đổi tên không thấy mapping (buổi 43)

AutoMapper / Mapster map theo **tên lúc chạy** → "Find All References" của `Organizer.Name` không ra `EventSummaryDto.OrganizerName`; đổi tên bằng refactor của IDE làm hỏng map mà build vẫn xanh. Viết tay / Mapperly: đổi tên → lỗi / cảnh báo biên dịch.

---

## 5. Câu hỏi tự vấn kiểm tra (Self-Check Q&A)

**Câu hỏi 1 (buổi 43): Mapping viết tay và AutoMapper mỗi cách được gì, mất gì? Lỗi mapping lộ ra lúc nào với mỗi cách, và làm sao để AutoMapper báo lỗi sớm?**

- **Trả lời**:
  - **Viết tay** — được: lỗi **lúc biên dịch** (đổi tên property → build đỏ; DTO dùng `required` / constructor thì quên gán cũng đỏ), F12 / Find References / debug từng dòng, null ném `NullReferenceException` ngay (không giấu lỗi), nhanh nhất (~48 ns), không phụ thuộc thư viện / license. Mất: nhiều dòng lặp lại, thêm field phải nhớ sửa mọi chỗ map.
  - **AutoMapper** — được: ít code nhờ quy ước (cùng tên, flattening `OrganizerName` ← `Organizer.Name`, `TicketTypesCount`, enum → chuỗi), `ProjectTo` dịch sang SQL, cấu hình tập trung trong `Profile`. Mất: lỗi **lúc chạy**, khó debug / tìm usages, flattening bỏ qua null (quên `Include` → trống im lặng), chậm hơn (~780 ns với field tính toán — vẫn không đáng kể so với DB), license từ v15.
  - **Lỗi lộ ra lúc nào với AutoMapper**: field đích không có nguồn (`MinPrice`, `Capacity`) → `Map` **không báo**, để giá trị mặc định; chỉ khi **chưa `CreateMap`** cặp type thì `Map` mới ném `AutoMapperMappingException` lúc chạy.
  - **Báo lỗi sớm**: gọi `configuration.AssertConfigurationIsValid()` trong **unit test** (hoặc lúc khởi động ở Development) — kiểm tra **mọi** map, liệt kê `Unmapped properties`; field cố ý bỏ thì `o.Ignore()`. Mapster: `RequireDestinationMemberSource = true` + `Compile()`.
  - *Nhận xét:* ý viết tay đúng nhưng thiếu điểm quan trọng nhất — lỗi lộ **lúc biên dịch**. Ý AutoMapper chưa chính xác: quên cấu hình field thì **không** báo lỗi lúc chạy mà **im lặng** để 0 / null (đã thấy ở câu đoán 1, 2, 6); chưa nêu ưu điểm của AutoMapper và chưa trả lời cách báo lỗi sớm (`AssertConfigurationIsValid`).

**Câu hỏi 2 (buổi 43): `ProjectTo` khác `ToList()` rồi `Map` thế nào (SQL, `Include`, lỗi)? Với endpoint danh sách nên dùng cách nào?**

- **Trả lời**:
  - **`ProjectTo`** (`ProjectToType`, `Select(expression)`): mapping được dịch thành **câu SQL** — chỉ `SELECT` cột DTO cần, navigation thành `JOIN` (`o.Name AS OrganizerName`), phép tính thành subquery (`COUNT(*)`, `MIN(Price)`); **không cần `Include`** (EF tự JOIN theo biểu thức); không đọc cột nặng (`Description`); không tạo entity, không change tracking. Lab: SQL của `ProjectTo` giống hệt `Select` viết tay.
  - **`ToList()` rồi `Map`**: EF nạp **entity đầy đủ** — mọi cột của bảng (cả `Description` 5.000 ký tự), entity được track; navigation **chỉ có nếu `Include`** (thêm JOIN / truy vấn, nạp cả cột không cần của bảng con). Quên `Include` → AutoMapper **im lặng** (`OrganizerName` trống) hoặc ném lỗi khó hiểu (`Sequence contains no elements` khi `Min` trên danh sách rỗng); viết tay thì `NullReferenceException`.
  - **Endpoint danh sách**: dùng **`ProjectTo` / `Select`** (TicketHub: `Select` trong `EventQueries`, thêm `AsNoTracking`). `ToList()` + `Map` chỉ hợp khi cần entity thật để xử lý nghiệp vụ rồi mới trả DTO (phía ghi).
  - *Nhận xét:* ý chính đúng (project chỉ lấy cột cần, dịch thành SQL; cách kia nạp cả dữ liệu). Thiếu: vai trò của `Include` (project không cần, map sau phải có), cách lỗi xảy ra khi quên `Include` (im lặng với AutoMapper — bước 5), và chưa chốt nên dùng cách nào cho endpoint danh sách.

**Câu hỏi 3 (buổi 43): License của AutoMapper đổi thế nào từ v15? So sánh AutoMapper, Mapster, Mapperly, viết tay và chọn cho TicketHub — vì sao?**

- **Trả lời**:
  - **License**: tới v14 là MIT. Từ **v15 (07/2025)** thuộc Lucky Penny: **RPL 1.5** (dùng miễn phí nhưng phần mềm của bạn phải công bố mã nguồn) **hoặc** license thương mại (có bản Community miễn phí cho tổ chức nhỏ — xem điều kiện trên trang Lucky Penny). Không có key vẫn chạy, chỉ log `warn` "allowed for development and testing... production requires a licensed version". MediatR đổi cùng đợt.
  - **Mapster**: **MIT**, chạy không cần cấu hình, lỗi lúc chạy (bật `RequireDestinationMemberSource` + `Compile()` để bắt sớm), ~716 ns với field tính toán. **Mapperly**: **Apache-2.0** — miễn phí, kể cả thương mại; source generator → **cảnh báo lúc biên dịch** (`RMG012`, `RMG020`), code sinh ra đọc / debug được, nhanh như viết tay (~53 ns). **Viết tay**: lỗi lúc biên dịch, dễ debug, nhiều dòng lặp.
  - **TicketHub**: giữ **viết tay** — phía đọc đã là `Select` projection trong `EventQueries` (SQL chỉ lấy cột cần, giống hệt `ProjectTo`), phía ghi tạo entity qua method domain (`Event.Create`, `Publish`) chứ không map DTO → entity. Nhiều DTO hơn thì thêm **Mapperly** (lỗi lúc biên dịch, không license). Không chọn AutoMapper: lỗi im lặng lúc chạy + license (repo TicketHub private, không công bố mã nguồn → không đáp ứng RPL).
  - *Nhận xét:* ý license đúng hướng (production phải trả phí, trừ khi công bố mã nguồn theo RPL / đủ điều kiện Community). **Sai**: Mapperly không cần license — Apache-2.0, miễn phí cả thương mại; Mapster MIT. Chọn Mapster hoặc viết tay là chấp nhận được, nhưng lý do "dự án cá nhân, phi thương mại" chưa phải lý do chính: TicketHub đã có `Select` projection viết tay, và tiêu chí quan trọng hơn là **lỗi lộ ra lúc nào** — viết tay / Mapperly báo lúc biên dịch, Mapster / AutoMapper im lặng lúc chạy.

---

## 6. Các buổi trong mục

- [x] **Buổi 43:** AutoMapper: cấu hình mapping giữa DTO và Entity *(mục 2.A–F, 3.A, 4.A–F · MappingLab)*
