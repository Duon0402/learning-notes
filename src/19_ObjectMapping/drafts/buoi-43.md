# Nháp buổi 43: AutoMapper — cấu hình mapping giữa DTO và Entity, so sánh Mapster / Mapperly / viết tay

> Kế hoạch TECH: buổi #43 (🟡 Nên học) · Kết quả cần có: **Mapping profile hoạt động, bỏ được mapping thủ công. Note: AutoMapper từ v15 dùng license thương mại → so sánh với Mapster / mapping tay**.
>
> Làm trên project console [MappingLab/](../MappingLab/) (SQLite trong RAM, in câu SQL). TicketHub **không** thêm AutoMapper — lý do ở mục 2.F. Mọi kết quả ghi "đã thử" đã chạy trên bản nháp của chính lab này.

> **Trạng thái (13/11/2026, chuyển sang máy khác — đọc phần này trước khi làm tiếp)**
>
> | Bước quy trình | Tình trạng |
> |---|---|
> | Khung lab + bài học nháp | ✅ Xong (Claude). Build 0 lỗi / 0 cảnh báo. Đáp án đoán đã chạy thật trên bản nháp |
> | Đoán câu 1 | ✅ Đã chữa — bạn đoán "mọi field nhận giá trị mặc định": **sai một nửa** — `OrganizerName` / `TicketTypesCount` / `Status` vẫn có dữ liệu nhờ quy ước (flattening, enum → chuỗi), chỉ `MinPrice = 0`; Assert **lỗi** (`Unmapped properties: MinPrice`) |
> | Đoán câu 2 | ✅ Đã chữa — "trước khi tạo map thì lỗi, sau đó `Capacity = 0`": **đúng**; thiếu ý Assert ở bước 1–2 **đỏ lại** vì Assert kiểm tra **toàn bộ** cấu hình |
> | Đoán câu 3–7 | ⏳ Chưa trả lời |
> | Code TODO (`AutoMapperMapping.cs`, `MapsterMapping.cs`) | ⏳ Chưa làm |
> | Review → Q&A câu 1–3 → tick checklist → đóng mục 19 (gộp README, CHEATSHEET, thẻ Anki `19-object-mapping`) → commit `feat:` | ⏳ |
>
> **Cho phiên Claude mới:** làm theo [docs/quy-trinh-hoc.md](../../../docs/quy-trinh-hoc.md); trả lời bằng tiếng Việt; người học tự code TODO, Claude review rồi chấm Q&A và ghi câu trả lời vào mục 5 file này; mọi khẳng định mới phải chạy thử trước khi ghi; **không commit khi chưa được yêu cầu**, không thêm dòng Co-Authored-By; khi đóng mục thì CHEATSHEET là "sổ tay ôn tập" cả chủ đề (lý thuyết ngắn, cú pháp, ví dụ, sơ đồ Mermaid chỉ dùng cú pháp cơ bản) và bộ thẻ Anki phải build 0 WARN (`anki/build_deck.py`, khai báo SECTIONS / TARGETS / EXPECTED_TOPICS). Xóa khối trạng thái này khi gộp vào README.

---

## 1. Mục tiêu (→ README mục 1)

- Hiểu vì sao cần chuyển Entity ↔ DTO và cái giá của viết tay.
- Dùng AutoMapper: quy ước tự map, `Profile`, `ForMember`, `AssertConfigurationIsValid`, `ProjectTo` với EF Core.
- Biết chuyện **license** của AutoMapper từ v15 và các lựa chọn thay thế: **Mapster** (MIT), **Mapperly** (source generator, Apache-2.0), viết tay.
- Biết lỗi mapping lộ ra **lúc nào** (biên dịch / khởi động / chạy) với từng cách, và chọn cách phù hợp cho TicketHub.

---

## 2. Bản chất (→ README mục 2.A–F)

### A. Vì sao phải map Entity ↔ DTO

- Entity là mô hình **nghiệp vụ + lưu trữ** (navigation, cột nội bộ, quy tắc). DTO là **hợp đồng API** — chỉ những gì client cần, đặt tên theo client.
- Trả thẳng entity: lộ cột nội bộ (`OrganizerId`, `Description` dài), vòng tham chiếu khi serialize, đổi DB là đổi API (mục 9).
- Viết tay mỗi DTO một hàm `new Dto { A = s.A, B = s.B, ... }` → nhiều dòng lặp lại. Thư viện mapping hứa: **khai báo một lần, tự map theo quy ước**.

### B. AutoMapper — quy ước và cấu hình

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

### C. License của AutoMapper

- Từ **v15 (07/2025)** AutoMapper thuộc **Lucky Penny Software**. File `LICENSE.md` trong package 16.2.0: dùng theo **RPL 1.5** (phải công bố mã nguồn phần mềm của bạn) **hoặc** mua license thương mại. Theo trang của Lucky Penny có bản Community miễn phí cho tổ chức nhỏ — điều kiện cụ thể cần đọc lại trang license khi dùng thật.
- Bản **14 trở về trước**: MIT, nhưng không còn được cập nhật / vá lỗi.
- Không có key (đã thử): **vẫn chạy**, mỗi lần tạo `MapperConfiguration` ghi log `warn`:
  ```
  You do not have a valid license key for the Lucky Penny software AutoMapper. This is allowed for development and testing scenarios. If you are running in production you are required to have a licensed version.
  ```
- Key là một **JWT kiểm tra ngay trên máy** (không gọi mạng); key sai → log `crit` "Error validating the Lucky Penny software license key", vẫn map bình thường (đã thử).
- MediatR cũng chuyển sang Lucky Penny cùng đợt — dự án công ty cần kiểm tra license trước khi nâng bản.

### D. Các lựa chọn thay thế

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

### E. Mapping và EF Core: map trong SQL hay map sau khi nạp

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

### F. Chọn cho TicketHub

- Phía đọc đã dùng **`Select` projection viết tay** trong `EventQueries` (mục 14, #39): SQL chỉ lấy cột cần, lỗi lộ lúc biên dịch, không phụ thuộc thư viện → **giữ nguyên**.
- Phía ghi không map DTO → entity: tạo entity bằng `Event.Create(...)` để đi qua quy tắc nghiệp vụ — **không** `ReverseMap` / `Adapt` request vào entity.
- Khi số DTO tăng nhiều và viết tay thành gánh nặng: chọn **Mapperly** (lỗi lúc biên dịch, không license, nhanh như viết tay); Mapster nếu cần cấu hình lúc chạy. Không thêm AutoMapper vào dự án mới vì license + lỗi chỉ lộ lúc chạy.

---

## 3. Thực hành (→ README mục 3.A)

### A. MappingLab — AutoMapper, Mapster, Mapperly, viết tay

**Đã làm sẵn** ([MappingLab/](../MappingLab/), trong `learning-notes.slnx`):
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

## 4. Bẫy thường gặp (→ README mục 4.A–F)

### A. Không gọi `AssertConfigurationIsValid`

Thêm field vào DTO, đổi tên property entity → AutoMapper / Mapster để giá trị mặc định, không ai biết tới khi người dùng thấy `0` / `null`. Đặt Assert trong unit test (`new MapperConfiguration(...).AssertConfigurationIsValid()`), Mapster: `RequireDestinationMemberSource` + `Compile()`.

### B. Nạp entity rồi mới map

`ToList()` rồi `Map` → đọc mọi cột (cả cột nặng), cần `Include` đủ, quên thì AutoMapper **im lặng** để trống. Danh sách đọc: `ProjectTo` / `ProjectToType` / `Select`.

### C. Map ngược DTO → Entity (`ReverseMap`, `Adapt` vào entity)

Ghi đè thẳng property → bỏ qua quy tắc nghiệp vụ trong entity (`Publish()` kiểm tra có hạng vé), dễ dính **mass assignment** (client gửi thêm `OrganizerId`, `Status`). Tạo / sửa entity bằng method của domain.

### D. Nhét logic nghiệp vụ vào profile

`MapFrom` gọi service, tính giá, kiểm tra quyền → logic nằm trong cấu hình, khó tìm, khó test, khó debug (F12 không tới). Mapping chỉ chép / đổi hình dạng dữ liệu.

### E. Nâng AutoMapper / MediatR lên v15+ mà không xem license

Production không có key → vi phạm license (log chỉ cảnh báo, app vẫn chạy nên dễ không để ý). Kiểm tra điều kiện license, hoặc giữ v14 (MIT, không còn vá lỗi), hoặc chuyển Mapster / Mapperly / viết tay.

### F. Tìm usages / đổi tên không thấy mapping

AutoMapper / Mapster map theo **tên lúc chạy** → "Find All References" của `Organizer.Name` không ra `EventSummaryDto.OrganizerName`; đổi tên bằng refactor của IDE làm hỏng map mà build vẫn xanh. Viết tay / Mapperly: đổi tên → lỗi / cảnh báo biên dịch.

---

## 5. Câu hỏi tự kiểm tra (→ README mục 5, câu 1–3)

**Câu hỏi 1 (buổi 43): Mapping viết tay và AutoMapper mỗi cách được gì, mất gì? Lỗi mapping lộ ra lúc nào với mỗi cách, và làm sao để AutoMapper báo lỗi sớm?**

- **Trả lời**:

**Câu hỏi 2 (buổi 43): `ProjectTo` khác `ToList()` rồi `Map` thế nào (SQL, `Include`, lỗi)? Với endpoint danh sách nên dùng cách nào?**

- **Trả lời**:

**Câu hỏi 3 (buổi 43): License của AutoMapper đổi thế nào từ v15? So sánh AutoMapper, Mapster, Mapperly, viết tay và chọn cho TicketHub — vì sao?**

- **Trả lời**:
