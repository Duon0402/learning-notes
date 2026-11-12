# Mục 13: Clean Architecture — Onion, dependency rule, modular monolith

> Roadmap: [roadmap.sh/aspnet-core](https://roadmap.sh/aspnet-core) → Architectural Patterns · Kế hoạch TECH: buổi #79 (học sớm, trước #45 — mở đầu khối project TicketHub), #80 (SOLID, làm trên TicketHub — bổ sung sau)
>
> Phiên bản: .NET 10, ASP.NET Core Minimal API.
>
> Project: [ArchLab/](ArchLab/) — 4 project `Domain` / `Application` / `Infrastructure` / `Api`, cổng **5131**; nghiệp vụ "giữ chỗ cho sự kiện" (tiền thân module Events / Booking của TicketHub).
>
> Tra nhanh: [CHEATSHEET.md](CHEATSHEET.md)

---

## 1. Mục tiêu bài học (Why & What)

- **Vấn đề giải quyết**:
  - Hiểu **dependency rule** — ý chung của Clean / Onion / Hexagonal — và vì sao nó giúp nghiệp vụ không phụ thuộc database, framework.
  - Biết đặt code vào đúng tầng (`Domain`, `Application`, `Infrastructure`, `Api`) và để **project reference** của .NET tự chặn phụ thuộc sai.
  - Phân biệt domain "giàu" (quy tắc nằm trong entity) với domain "nghèo" (entity chỉ có getter / setter).
  - Hiểu **modular monolith** và chốt kiến trúc cho TicketHub kèm sơ đồ.

- **Vị trí trong lộ trình**:
  - Dựa trên mục 10: Service / Repository trong một project, DI ghép interface với cài đặt.
  - Sau mục này: #45 chốt use case, ERD, cấu trúc solution TicketHub theo mục 2.G; #48 dựng solution; #62 tách module đầu tiên thành service; #80 SOLID trên TicketHub.

---

## 2. Bản chất kỹ thuật & Cơ chế bên dưới (Under the Hood)

### A. Vấn đề của kiến trúc tầng kiểu cũ

Mục 10 bạn đã tách `TodoApi` thành Controller → Service → Repository → `AppDbContext`. Chiều phụ thuộc **đi thẳng xuống database**:

```
Controller ──► Service ──► Repository ──► EF Core / SQLite
                  (nghiệp vụ)          (chi tiết kỹ thuật)
```

- Nghiệp vụ (service) phụ thuộc vào chi tiết lưu trữ → đổi SQLite sang PostgreSQL, hay thêm cache, có thể kéo theo sửa service.
- Muốn test nghiệp vụ phải dựng cả database (hoặc giả lập `DbContext`).
- Tất cả nằm chung **một project** → không gì ngăn controller gọi thẳng `AppDbContext`, hay service trả `IActionResult`. Ranh giới chỉ là quy ước, dễ bị phá dần.

### B. Dependency rule và đảo chiều phụ thuộc

**Dependency rule:** phụ thuộc trong code chỉ được **hướng vào trong**, về phía nghiệp vụ. Tầng trong không biết tầng ngoài tồn tại.

Nhưng nghiệp vụ vẫn cần lưu dữ liệu — làm sao gọi database mà không phụ thuộc database? **Đảo chiều phụ thuộc** (chữ D trong SOLID):

```
Kiểu cũ:      Service ───────────────► SqlRepository
                          phụ thuộc

Đảo chiều:    Application                      Infrastructure
              ┌───────────────────┐            ┌──────────────────────────┐
              │ ReserveSeatsHandler│            │ InMemoryEventRepository  │
              │        │ dùng      │  cài đặt   │   (sau này: EF Core)     │
              │        ▼           │◄───────────│                          │
              │ IEventRepository   │            └──────────────────────────┘
              └───────────────────┘
```

- **Interface do tầng trong định nghĩa**, theo nhu cầu của nghiệp vụ (`GetAsync`, `SaveAsync`) — không phải do database quyết định.
- **Tầng ngoài cài đặt** interface đó. Mũi tên phụ thuộc (project reference) đi từ Infrastructure **vào** Application.
- Lúc chạy, DI ghép interface với cài đặt (mục 10 bạn đã làm việc này).

→ bước 3, 4

**So sánh với xưởng xe đạp** (rút ra khi thảo luận buổi học):

| Trong code | Trong xưởng xe đạp |
|---|---|
| **Domain** (`Event`, `ReserveSeats`) | **Chiếc xe** cùng các **luật gắn với chính nó** (khung chịu tối đa 120 kg…) — ở trung tâm, không phụ thuộc gì bên ngoài |
| **Application** (`ReserveSeatsHandler`) | **Quy trình** lắp ráp (thứ tự bước: lấy khung → lắp → kiểm → xuất xưởng) — không chứa luật của xe |
| **Interface** (`IEventRepository`) | **Chuẩn linh kiện do xưởng lắp công bố** |
| **Infrastructure** (`InMemoryEventRepository`) | Nhà cung cấp nguyên liệu, nhà kho: ai làm đúng chuẩn thì dùng được, đổi lúc nào cũng được |
| **Api** | Cửa hàng: nhận đơn, chuyển vào xưởng, trả xe |

- Phân biệt **luật** và **quy trình**: "đổi xưởng / nhà cung cấp thì điều này còn đúng không?" — còn đúng (xe chở tối đa 120 kg) là luật → Domain; là cách làm một việc cụ thể (lắp khung trước, yên sau) là quy trình → Application.
- Domain không chỉ khai báo luật mà **tự thực thi**: vi phạm thì từ chối (`ReserveSeats` ném `DomainException`). Người không cần biết nhà cung cấp là **Application**; Infrastructure **chính là** nhà cung cấp / kho nên biết rõ nhất chi tiết kỹ thuật. Càng vào trong càng ít chi tiết kỹ thuật nhưng nắm luật nghiệp vụ; càng ra ngoài càng nhiều chi tiết kỹ thuật nhưng không nắm luật.
- Không có "tầng dưới": nghiệp vụ ở **giữa** và **đặt chuẩn**; kỹ thuật ở **ngoài** và **làm theo chuẩn** — đó là chỗ khác kiến trúc tầng kiểu cũ (xưởng yên làm kiểu gì, xưởng lắp phải chạy theo).
- Interface chỉ cần ở chỗ **tầng trong cần tầng ngoài**. Gọi **vào trong** (Api → Application, Application → Domain) dùng class trực tiếp — Domain chỉ đổi khi **nghiệp vụ** đổi, không đổi khi **công nghệ** đổi.
- "Bản vẽ" gồm cả kiểu dữ liệu đi qua ranh giới (`Event`, không phải entity EF) và cam kết hành vi (không có thì trả `null`) — cài đặt nào cũng phải giữ.

### C. Onion, Clean, Hexagonal — một ý, ba cái tên

```
            ┌──────────────────────────────────────────┐
            │  Api / Infrastructure (ngoài cùng)       │
            │   ┌──────────────────────────────────┐   │
            │   │  Application (use case)          │   │
            │   │   ┌──────────────────────────┐   │   │
            │   │   │  Domain (entity, quy tắc) │   │   │
            │   │   └──────────────────────────┘   │   │
            │   └──────────────────────────────────┘   │
            └──────────────────────────────────────────┘
                 mọi mũi tên phụ thuộc hướng VÀO trong
```

| Kiến trúc | Tác giả, năm | Cách gọi |
|---|---|---|
| Hexagonal (Ports & Adapters) | Alistair Cockburn, 2005 | Lõi nghiệp vụ + **port** (interface) + **adapter** (cài đặt: HTTP, database…) |
| Onion | Jeffrey Palermo, 2008 | Các vòng: Domain Model → Domain Services → Application Services → ngoài cùng là UI / Infrastructure / Tests |
| Clean | Robert C. Martin, 2012 | Entities → Use Cases → Interface Adapters → Frameworks & Drivers; đặt tên "Dependency Rule" |

Khác nhau chủ yếu ở **tên và số vòng**; cùng một nguyên tắc: nghiệp vụ ở giữa, chi tiết kỹ thuật ở ngoài, phụ thuộc hướng vào trong. Phỏng vấn hỏi "Clean khác Onion thế nào" → trả lời: cùng dependency rule, khác cách chia và đặt tên tầng; Clean nhấn mạnh **use case** thành tầng riêng.

### D. Bốn tầng trong một solution .NET

| Project | Chứa | Reference | Không được biết |
|---|---|---|---|
| `Domain` | Entity, value object, quy tắc nghiệp vụ, `DomainException` | **không gì cả** | EF Core, HTTP, DI, database |
| `Application` | Use case (handler), **interface** cần từ bên ngoài (`IEventRepository`, `IEmailSender`…), DTO | `Domain` | Database cụ thể, ASP.NET Core |
| `Infrastructure` | Cài đặt interface: EF Core `DbContext`, repository, gửi email, gọi API ngoài; `AddInfrastructure()` | `Application` (qua đó thấy `Domain`) | Controller, endpoint |
| `Api` | Endpoint / controller, đổi kết quả thành HTTP; **composition root** (`Program.cs` ghép DI) | `Application`, `Infrastructure` | Quy tắc nghiệp vụ |

- **Project reference là hàng rào**: `Application` không reference `Infrastructure` → viết `new InMemoryEventRepository()` trong `Application` là **lỗi biên dịch**, không phải chỉ "sai quy ước".
- Reference **bắc cầu**: `Api` → `Infrastructure` → `Application` → `Domain` nên `Api` dùng được `DomainException` dù không reference `Domain` trực tiếp.
- .NET không cho reference **vòng**: thêm `Domain` → `Application` khi đã có chiều ngược lại → build lỗi.
- `Api` là ngoại lệ có chủ đích: được biết `Infrastructure` để ghép DI. Ngoài `Program.cs`, code của `Api` chỉ nên gọi `Application`.

→ bước 1, 6

### E. Domain giàu và domain nghèo

| | Domain nghèo (anemic) | Domain giàu (rich) |
|---|---|---|
| Entity | Chỉ property `{ get; set; }` | Property `private set` + method thể hiện hành vi (`ReserveSeats`) |
| Quy tắc nằm ở | Service / handler (`if (event.SoldSeats + qty > event.Capacity) ...`) | Chính entity |
| Rủi ro | Chỗ nào cũng sửa được `SoldSeats` → quy tắc bị bỏ qua hoặc viết lặp ở nhiều nơi | Muốn đổi trạng thái **bắt buộc** đi qua method → quy tắc chỉ ở một chỗ |

Không có tầng nào "thắng" tuyệt đối: CRUD đơn giản (sửa tên category) thì entity nghèo là đủ. Nghiệp vụ có quy tắc thật — **giữ ghế không vượt sức chứa** của TicketHub — thì đặt vào entity.

→ bước 2

### F. Modular monolith

**Monolith** = một app, deploy một lần. **Microservices** = nhiều app độc lập, gọi nhau qua mạng — mạnh nhưng đắt: network lỗi, transaction phân tán, deploy / theo dõi nhiều service.

**Modular monolith** ở giữa: vẫn **một app, một lần deploy, một database**, nhưng bên trong chia **module theo nghiệp vụ** với ranh giới cứng như microservice:

```
                         TicketHub.Api  (một process, một lần deploy)
   ┌────────────────┬────────────────┬────────────────┬────────────────┐
   │ Module Events  │ Module Booking │ Module Payment │ Module Notifi- │
   │ (sự kiện, hạng │ (giữ ghế, đơn) │ (giả lập)      │ cation         │
   │  vé)           │                │                │                │
   │ Domain         │ Domain         │                │                │
   │ Application    │ Application    │  1 project     │  1 project     │
   │ Infrastructure │ Infrastructure │                │                │
   │ Contracts ◄────┼─── Booking chỉ gọi Events qua Contracts            │
   └───────┬────────┴───────┬────────┴───────┬────────┴───────┬────────┘
           ▼                ▼                ▼                ▼
       schema events    schema booking   schema payment   schema notification
                     (cùng một PostgreSQL, mỗi module một schema)
```

Quy tắc giữa các module:
- Mỗi module có `DbContext` và **schema riêng**; **không** join / đọc bảng của module khác.
- Module khác chỉ được reference **`Contracts`** (interface + DTO công khai), không reference `Domain` / `Infrastructure` của nhau.
- Gọi nhau: đồng bộ qua interface trong `Contracts`; bất đồng bộ qua event trong process.

Vì sao hợp với TicketHub: học được ranh giới kiểu microservice mà chưa trả giá vận hành; đến #62 tách service chỉ cần thay "gọi interface" bằng HTTP, "event trong process" bằng RabbitMQ (#64) — ranh giới đã có sẵn.

### G. Quyết định cho TicketHub (kết quả buổi)

**Chọn:** modular monolith; mỗi module theo **Clean Architecture** (dependency rule, interface ở Application, cài đặt ở Infrastructure); **chia tầng theo độ phức tạp**, không áp cứng 4 project cho mọi module.

```
TicketHub/
├─ src/
│  ├─ TicketHub.Api                       ← host duy nhất, composition root: AddEventsModule(), AddBookingModule()…
│  ├─ Modules/
│  │  ├─ Events/
│  │  │  ├─ TicketHub.Events.Domain
│  │  │  ├─ TicketHub.Events.Application
│  │  │  ├─ TicketHub.Events.Infrastructure   (EventsDbContext, schema "events")
│  │  │  └─ TicketHub.Events.Contracts        (interface + DTO cho module khác)
│  │  ├─ Booking/                             (4 project + Contracts, như Events)
│  │  ├─ Payment/                             (1 project + Contracts — nghiệp vụ giả lập, ít quy tắc)
│  │  └─ Notification/                        (1 project — chỉ nhận event và gửi)
│  └─ Shared/TicketHub.SharedKernel       (DomainException, base Entity — giữ thật nhỏ)
└─ tests/
```

| Quyết định | Lý do |
|---|---|
| Events, Booking đủ 4 tầng | Nhiều quy tắc thật: hạng vé, giữ ghế có hạn, chống bán trùng |
| Payment, Notification 1 project | Ít quy tắc; tách 4 project chỉ thêm file rỗng — tách sau khi cần |
| Identity giữ project riêng sẵn có | Đã là Auth Server (OpenIddict); TicketHub chỉ kiểm JWT (#49) |
| Use case = class handler thường | Như `ReserveSeatsHandler`; chưa dùng MediatR / CQRS (MediatR từ v13 cũng đổi sang license thương mại như AutoMapper) |
| Chi tiết entity, ERD, schema | Chốt ở #45 |

→ bước 7

---

## 3. Code & Kịch Bản Thực Hành (Code & Verify)

### A. Bốn tầng và thử phá ranh giới — `ArchLab`

**Đã tạo sẵn:**
- Thư mục mục mới `src/13_CleanArchitecture/`, solution con [ArchLab/](ArchLab/) gồm 4 project đã nối reference đúng chiều, đã thêm vào `learning-notes.slnx`, cổng **5131**.
- `Infrastructure` đã có package `Microsoft.Extensions.DependencyInjection.Abstractions` 10.0.14 (bẫy 4.E).
- Endpoint `POST /events/{id}/reserve?quantity=N` trong `Program.cs`; sự kiện mẫu 100 ghế (`11111111-…`); [ArchLab.Api.http](ArchLab/ArchLab.Api/ArchLab.Api.http) có đủ kịch bản.
- `TODO (bước N)` ở `Event.ReserveSeats`, `ReserveSeatsHandler`, `InMemoryEventRepository`, `AddInfrastructure`.

**Bước 1 — đọc chiều phụ thuộc (mục D).** Đứng ở thư mục gốc:

```powershell
dotnet list src/13_CleanArchitecture/ArchLab/ArchLab.Domain reference
dotnet list src/13_CleanArchitecture/ArchLab/ArchLab.Application reference
dotnet list src/13_CleanArchitecture/ArchLab/ArchLab.Infrastructure reference
dotnet list src/13_CleanArchitecture/ArchLab/ArchLab.Api reference
```

Vẽ lại mũi tên trên giấy, đối chiếu sơ đồ mục C. Thử chạy app ngay bây giờ (`dotnet run --project src/13_CleanArchitecture/ArchLab/ArchLab.Api`) — quan sát lỗi.

**Bước 2 — quy tắc trong Domain (mục E, tự viết).** `Event.ReserveSeats`.

**Bước 3 — use case (mục B, tự viết).** `ReserveSeatsHandler.HandleAsync`: chỉ điều phối, không tự kiểm số ghế.

**Bước 4 — cài đặt ở Infrastructure (mục B, tự viết).** `InMemoryEventRepository` (2 method) và đăng ký trong `AddInfrastructure` — chọn lifetime theo gợi ý trong TODO.

**Bước 5 — chạy.** `dotnet run --project src/13_CleanArchitecture/ArchLab/ArchLab.Api`, gửi lần lượt 4 request trong file `.http`: 200 (còn 70) → 400 → 400 → 404.

**Bước 6 — thử phá ranh giới (mục D, E).** Mỗi thí nghiệm: làm → `dotnet build src/13_CleanArchitecture/ArchLab/ArchLab.Api` → đọc lỗi → **hoàn tác**.
1. Trong `Application`, tạo file có dòng `var repo = new ArchLab.Infrastructure.Persistence.InMemoryEventRepository();`.
2. `dotnet add src/13_CleanArchitecture/ArchLab/ArchLab.Domain reference src/13_CleanArchitecture/ArchLab/ArchLab.Application` — hoàn tác: `dotnet remove src/13_CleanArchitecture/ArchLab/ArchLab.Domain/ArchLab.Domain.csproj reference src/13_CleanArchitecture/ArchLab/ArchLab.Application/ArchLab.Application.csproj` (ghi đủ đường dẫn file `.csproj`), hoặc xóa dòng `<ProjectReference>` trong `ArchLab.Domain.csproj`.
3. Trong `Program.cs`, viết một hàm làm `someEvent.SoldSeats += 500;`.
4. Trong `Domain`, thêm `using Microsoft.EntityFrameworkCore;`.

**Bước 7 — sơ đồ cho TicketHub (mục F, G).** Đọc mục 2.G, rồi trả lời 3 câu ở mục 5 — câu 3 chính là lý giải cho kiến trúc đã chọn.

**Đoán trước khi chạy:**
1. Bước 1: chưa làm TODO nào, chạy app thì sao?
2. Bước 6.1: `Application` tạo `new InMemoryEventRepository()` → ?
3. Bước 6.2: thêm reference `Domain` → `Application` → lệnh `dotnet add` có chặn không? Build thì sao?
4. Bước 6.3: `Api` viết `someEvent.SoldSeats += 500` → ?
5. Bước 4: đăng ký `InMemoryEventRepository` là **Scoped** thay vì Singleton, giữ 30 ghế hai lần liên tiếp → lần hai trả còn bao nhiêu?
6. `Api` không reference `Domain` trực tiếp nhưng `catch (DomainException ...)` — build được không?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. App **không khởi động**: `Unable to resolve service for type 'ArchLab.Application.Events.IEventRepository' while attempting to activate 'ArchLab.Application.Events.ReserveSeatsHandler'` — Development bật `ValidateOnBuild` (mục 10). Interface có rồi nhưng chưa ai cài đặt / đăng ký → phải xong bước 4.
2. **Lỗi biên dịch** `CS0234: The type or namespace name 'Infrastructure' does not exist in the namespace 'ArchLab'` — `Application` không reference `Infrastructure`, compiler chặn luôn.
3. `dotnet add` **không chặn** (báo "Reference … added"). Build lỗi `MSB4006: There is a circular dependency in the target dependency graph` — cả solution không build được, không riêng `Domain`. Công cụ không bảo vệ ranh giới lúc thêm reference; phải tự giữ chiều phụ thuộc.
4. **Lỗi biên dịch** `CS0200: Property or indexer 'Event.SoldSeats' cannot be assigned to -- it is read only` — `private set` buộc mọi thay đổi đi qua `ReserveSeats`.
5. Lần hai vẫn trả **70**: mỗi request một instance mới, dictionary mới khởi tạo lại sự kiện 100 ghế → dữ liệu "bán" bị mất. Lifetime là chuyện của Infrastructure; Application không đổi gì.
6. **Build được** — project reference bắc cầu (`Api` → `Infrastructure` → `Application` → `Domain`).

</details>

---

## 4. Bẫy thường gặp & Best Practices (Gotchas)

### A. Interface repository đặt ở Infrastructure

- **Vấn đề**: để `IEventRepository` cạnh `EfEventRepository` trong Infrastructure → Application phải reference Infrastructure để dùng interface → phụ thuộc lại hướng ra ngoài, mất ý nghĩa đảo chiều.
- **Best Practice**: interface nằm ở tầng **dùng** nó (Application), tầng ngoài cài đặt.

### B. Quy tắc nghiệp vụ trôi ra handler / controller

- **Vấn đề**: entity `{ get; set; }`, kiểm số ghế ở handler → endpoint khác (admin, job nền) sửa `SoldSeats` trực tiếp, bỏ qua quy tắc; quy tắc bị viết lặp ở nhiều nơi.
- **Best Practice**: trạng thái `private set`, đổi qua method của entity; handler chỉ điều phối.

### C. Domain phụ thuộc framework

- **Vấn đề**: thêm package EF Core vào Domain để dùng `[Key]`, `[Column]`, `DbSet`… → Domain dính database; test Domain kéo theo EF.
- **Best Practice**: Domain không có package hạ tầng; cấu hình bảng / cột viết ở Infrastructure bằng Fluent API (`IEntityTypeConfiguration<T>`).

### D. Áp 4 project cho mọi thứ

- **Vấn đề**: CRUD nhỏ hoặc module ít quy tắc cũng tách Domain / Application / Infrastructure / Api + interface cho mọi class → nhiều file rỗng, sửa một tính năng phải mở 6 file; người đọc mất phương hướng.
- **Best Practice**: chia tầng theo độ phức tạp nghiệp vụ (TicketHub: Payment, Notification chỉ 1 project). Kiến trúc phục vụ việc thay đổi dễ, không phải để đủ tầng.

### E. Class library thiếu package của ASP.NET Core

- **Vấn đề**: `classlib` không tự có các package của web → viết `AddInfrastructure(this IServiceCollection services)` báo `CS0234: The type or namespace name 'Extensions' does not exist in the namespace 'Microsoft'` (đã thử).
- **Best Practice**: thêm đúng package nhỏ cần dùng (`Microsoft.Extensions.DependencyInjection.Abstractions`), không kéo cả `Microsoft.AspNetCore.App` vào Infrastructure.

### F. Module đọc thẳng bảng của module khác

- **Vấn đề**: Booking join bảng `events` để lấy giá vé → hai module dính nhau ở database; tách service (#62) phải viết lại.
- **Best Practice**: Booking gọi interface trong `Events.Contracts` (sau này thành HTTP), hoặc lưu bản sao dữ liệu cần thiết khi nhận event.

### G. Lưu trong RAM che mất lỗi quên lưu (gặp khi làm bài)

- **Vấn đề**: repository dictionary trả **tham chiếu** → `ReserveSeats` sửa thẳng object trong dictionary; bỏ `SaveAsync` vẫn "chạy đúng". Đổi sang EF Core mà quên `SaveChangesAsync` thì dữ liệu mất.
- **Best Practice**: handler luôn gọi `SaveAsync`, không giả định repository lưu ở đâu.

### H. Race condition khi nhiều request sửa cùng entity (gặp khi làm bài)

- **Vấn đề**: kiểm tra số ghế và cộng `SoldSeats` là hai bước rời → hai request giữ 70 ghế cuối cùng lúc đều qua kiểm tra → bán 170 / 100 ghế (hoặc mất một lượt bán). Hiếm lộ khi test tay.
- **Best Practice**: `lock` chỉ đúng với một instance; với database dùng optimistic concurrency (PostgreSQL `xmin` + `DbUpdateConcurrencyException`) hoặc `UPDATE ... WHERE sold + n <= capacity` — làm ở module Booking.

---

## 5. Câu hỏi tự vấn kiểm tra (Self-Check Q&A)

**Câu hỏi 1: Dependency rule là gì? Vì sao `IEventRepository` nằm ở Application còn `InMemoryEventRepository` nằm ở Infrastructure?**

- **Trả lời**:
  - Phụ thuộc trong code chỉ hướng **vào trong**, về phía nghiệp vụ; tầng trong không biết tầng ngoài tồn tại.
  - Interface do tầng **dùng** nó định nghĩa, theo nhu cầu nghiệp vụ (chỉ cần "lấy được, lưu được", không cần biết lưu thế nào). Infrastructure **cài đặt** và là nơi duy nhất biết chi tiết (dictionary, EF Core, PostgreSQL); nó reference vào Application → mũi tên vẫn hướng vào trong (đảo chiều phụ thuộc).
  - Hệ quả: đổi sang EF Core chỉ sửa Infrastructure + một dòng DI; test handler bằng repository giả, không cần database.

**Câu hỏi 2: Clean Architecture và Onion Architecture giống và khác nhau thế nào? Khi nào không nên tách đủ 4 tầng?**

- **Trả lời**:
  - Giống: cùng dependency rule — nghiệp vụ ở giữa, kỹ thuật ở ngoài. Khác: cách chia và đặt tên vòng; Clean tách **use case** thành tầng riêng và đặt tên "Dependency Rule". Trong .NET cả hai thường ra cùng kiểu solution Domain / Application / Infrastructure / Api.
  - Không tách đủ 4 tầng khi: CRUD đơn giản, module ít quy tắc (Payment giả lập, Notification), prototype / app nhỏ. Kiến trúc để dễ thay đổi, không phải để đủ tầng.

**Câu hỏi 3: Modular monolith là gì? Vì sao TicketHub chọn nó thay vì làm microservices ngay? Module Booking lấy thông tin sự kiện của module Events bằng cách nào?**

- **Trả lời**:
  - Một app, deploy một lần, một database, nhưng bên trong chia module theo nghiệp vụ với ranh giới cứng như microservice (mỗi module schema riêng, chỉ lộ `Contracts`).
  - Chưa làm microservices vì: microservices đắt (mạng lỗi / chậm, transaction phân tán, vận hành nhiều service); lúc đầu chưa chắc ranh giới — chia sai trong monolith chỉ là refactor; ranh giới đã cứng nên tách sau (#62) chỉ thay gọi interface bằng HTTP, event trong process bằng RabbitMQ.
  - Booking **không** đọc bảng `events`. Đồng bộ: gọi interface trong `Events.Contracts` (trả DTO), chỉ reference `Contracts`. Bất đồng bộ: nhận event của Events, lưu bản sao dữ liệu cần.

---

## 6. Các buổi trong mục

- [x] **Buổi 79:** Clean Architecture và Onion Architecture *(mục 2.A–G, 3.A, 4.A–H)*
- [ ] **Buổi 80:** Refactor project theo tầng rõ ràng hơn, SOLID với ví dụ thật *(làm trên TicketHub)*
