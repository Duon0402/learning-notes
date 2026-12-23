# Clean Architecture — Sổ tay tra cứu (Mục 13)

> **Dùng khi:** cần nhớ lại dependency rule, đặt code vào đúng tầng, giải thích kiến trúc TicketHub, kể ví dụ SOLID thật, ôn phỏng vấn.
> **Phiên bản:** .NET 10, ASP.NET Core Minimal API.
> **Bài học đầy đủ + số đo thật:** [README.md](README.md) · **Code thật:** [ArchLab/](ArchLab/) (4 project `Domain` / `Application` / `Infrastructure` / `Api`, cổng 5131) · TicketHub — `src/Modules/*`, `src/TicketHub.Api/Notifications/`, `tests/TicketHub.ArchitectureTests/`, `tests/TicketHub.Api.Tests/Solid/`.

## Mục lục

- [0. Tra nhanh](#0-tra-nhanh)
- **Khái niệm**
  - [1. Vì sao cần kiến trúc](#1-vì-sao-cần-kiến-trúc)
  - [2. Dependency rule và đảo chiều phụ thuộc](#2-dependency-rule-và-đảo-chiều-phụ-thuộc)
  - [3. Các tầng và cái gì đặt ở đâu](#3-các-tầng-và-cái-gì-đặt-ở-đâu)
  - [4. Domain giàu và các khối DDD](#4-domain-giàu-và-các-khối-ddd)
  - [5. Domain event và integration event](#5-domain-event-và-integration-event)
  - [6. Application: use case và interface](#6-application-use-case-và-interface)
  - [7. Repository và Unit of Work](#7-repository-và-unit-of-work)
  - [8. CQRS nhẹ và MediatR](#8-cqrs-nhẹ-và-mediatr)
  - [9. Vertical slice](#9-vertical-slice)
  - [10. Modular monolith](#10-modular-monolith)
  - [11. SOLID](#11-solid)
- **Thực hành**
  - [12. Project reference và lệnh .NET](#12-project-reference-và-lệnh-net)
  - [13. Infrastructure và composition root](#13-infrastructure-và-composition-root)
  - [14. Architecture test](#14-architecture-test)
- **Tra cứu**
  - [15. So sánh các kiến trúc](#15-so-sánh-các-kiến-trúc)
  - [16. Khi nào không chia tầng](#16-khi-nào-không-chia-tầng)
  - [17. Bẫy hay gặp](#17-bẫy-hay-gặp)
  - [18. Câu hỏi phỏng vấn](#18-câu-hỏi-phỏng-vấn)
  - [19. Nguồn](#19-nguồn)

---

## 0. Tra nhanh

| Cần làm gì | Lệnh / API / cú pháp | Xem |
|---|---|---|
| Application cần lưu dữ liệu mà không reference Infrastructure | Interface ở Application, cài đặt ở Infrastructure, DI ghép | [2](#2-dependency-rule-và-đảo-chiều-phụ-thuộc) |
| Phân loại một đoạn code vào tầng nào | Hỏi "đổi công nghệ / nhà cung cấp thì còn đúng không?" | [3](#3-các-tầng-và-cái-gì-đặt-ở-đâu) |
| Bắt mọi thay đổi trạng thái đi qua quy tắc | `private set` + method hành vi (`Event.ReserveSeats`) | [4](#4-domain-giàu-và-các-khối-ddd) |
| Value object so theo giá trị | `public sealed record Money` | [4](#4-domain-giàu-và-các-khối-ddd) |
| Nối project đúng chiều | `dotnet add ArchLab.Application reference ArchLab.Domain` | [12](#12-project-reference-và-lệnh-net) |
| Đăng ký DI theo tầng / module | `AddInfrastructure()`, `AddEventsModule(cs)`, `AddNotifications(config)` | [13](#13-infrastructure-và-composition-root) |
| Hai interface, cùng một instance | `AddScoped<IInventoryStore>(sp => sp.GetRequiredService<IBookingStore>())` | [11](#i--một-class-hai-interface-một-instance) |
| Chọn cài đặt theo tên cấu hình, sai tên thì dừng | `SingleOrDefault(... OrdinalIgnoreCase) ?? throw` | [11](#o--strategy-thay-chuỗi-if) |
| Bắt vi phạm LSP | Contract test `[Theory]` chạy cho mọi cài đặt | [11](#l--sửa-đúng-và-sửa-sai) |
| Chặn reference sai mà compiler không chặn | Architecture test (reflection / NetArchTest / ArchUnitNET) | [14](#14-architecture-test) |
| Tách đọc / ghi không cần thư viện | Command qua Domain + `SaveChanges`; query `AsNoTracking` + `Select` DTO | [8](#8-cqrs-nhẹ-và-mediatr) |
| Module lấy dữ liệu module khác | Gọi interface trong `Contracts` hoặc nhận event, lưu bản sao | [10](#10-modular-monolith) |

---

## 1. Vì sao cần kiến trúc

**Là gì** — Kiến trúc tầng kiểu cũ (N-layer): phụ thuộc **đi thẳng xuống database**. Clean / Onion / Hexagonal muốn **nghiệp vụ không phụ thuộc framework, database, UI** → dễ test, dễ thay công nghệ, dễ đọc ("nhìn cấu trúc là biết app làm gì").

**Sơ đồ**

```mermaid
flowchart LR
    C["Controller"] --> S["Service - nghiệp vụ"] --> R["Repository"] --> D[("EF Core / SQLite")]
```

| Vấn đề | Hệ quả |
|---|---|
| Nghiệp vụ phụ thuộc chi tiết lưu trữ | Đổi DB, thêm cache → sửa cả service |
| Test nghiệp vụ phải dựng database | Test chậm, khó |
| Một project, ranh giới chỉ là quy ước | Controller gọi thẳng `DbContext`, service trả `IActionResult` — ranh giới mục dần |

→ README [2.A](README.md#a-vấn-đề-của-kiến-trúc-tầng-kiểu-cũ)

## 2. Dependency rule và đảo chiều phụ thuộc

**Là gì**
- **Dependency rule**: phụ thuộc trong code (using, project reference) chỉ được hướng **vào trong**, về phía nghiệp vụ. Tầng trong **không biết** tầng ngoài tồn tại. Càng vào trong càng ít chi tiết kỹ thuật, càng nắm luật nghiệp vụ.
- **Đảo chiều phụ thuộc (DIP)**: nghiệp vụ cần lưu dữ liệu mà không được phụ thuộc DB → **tầng trong định nghĩa interface** theo nhu cầu của nó, **tầng ngoài cài đặt**. Lúc chạy DI ghép hai bên.

**Sơ đồ** — các vòng, mọi mũi tên phụ thuộc hướng **vào** vòng trong:

```mermaid
flowchart TB
    subgraph OUT["Ngoài cùng: Api, Infrastructure - EF Core, Redis, HTTP"]
        subgraph APP["Application - use case, interface"]
            subgraph DOM["Domain - entity, quy tắc"]
                E["Event.ReserveSeats"]
            end
        end
    end
```

Đảo chiều:

```mermaid
flowchart LR
    subgraph A["Application"]
        H["ReserveSeatsHandler"] -- "dùng" --> I["IEventRepository"]
    end
    subgraph INF["Infrastructure"]
        R["InMemoryEventRepository / EfEventRepository"]
    end
    R -- "cài đặt - reference hướng vào" --> I
```

| | Kiểu cũ | Đảo chiều |
|---|---|---|
| Interface nằm ở | Cạnh cài đặt (tầng dưới) hoặc không có | Tầng **dùng** nó (Application) |
| Ai quyết định hình dạng interface | Database / công nghệ | Nhu cầu nghiệp vụ (`GetAsync`, `SaveAsync`) |
| Mũi tên reference | Application → Infrastructure | Infrastructure → Application |

Luồng một request:

```mermaid
sequenceDiagram
    participant Api as Api endpoint
    participant H as ReserveSeatsHandler
    participant R as IEventRepository
    participant E as Event - Domain
    Api->>H: HandleAsync id, quantity
    H->>R: GetAsync id
    R-->>H: Event
    H->>E: ReserveSeats quantity
    E-->>H: OK hoặc DomainException
    H->>R: SaveAsync event
    H-->>Api: số ghế còn
    Api-->>Api: đổi thành 200 / 400 / 404
```

**Ví dụ** — xưởng xe đạp (README 2.B): Domain = chiếc xe và luật của nó (khung chịu tối đa 120 kg); Application = quy trình lắp; interface = chuẩn linh kiện do xưởng công bố; Infrastructure = nhà cung cấp làm theo chuẩn; Api = cửa hàng nhận đơn. Không có "tầng dưới": nghiệp vụ ở **giữa** và **đặt chuẩn**, kỹ thuật ở **ngoài** và **làm theo chuẩn**.

**Lưu ý**
- Interface chỉ cần khi **tầng trong cần tầng ngoài**. Gọi vào trong (Api → Application → Domain) dùng class trực tiếp.
- "Hợp đồng" gồm cả kiểu dữ liệu qua ranh giới (`Event` của Domain, không phải entity EF) và hành vi (không có thì trả `null`).
- Domain không chỉ khai báo luật mà **tự thực thi**: vi phạm thì ném `DomainException`.

→ README [2.B](README.md#b-dependency-rule-và-đảo-chiều-phụ-thuộc)

## 3. Các tầng và cái gì đặt ở đâu

**Là gì**

| Project | Chứa | Reference | Không được biết |
|---|---|---|---|
| `Domain` | Entity, value object, enum, quy tắc nghiệp vụ, `DomainException`, domain event | **không gì cả** | EF Core, HTTP, DI, database |
| `Application` | Use case (handler / service), **interface** cần từ ngoài (`IEventRepository`, `IEmailSender`, `IUnitOfWork`), DTO, validation đầu vào | `Domain` | Database cụ thể, ASP.NET Core |
| `Infrastructure` | `DbContext`, cấu hình EF, repository, migration, cache, gửi email, gọi API ngoài; `AddInfrastructure()` | `Application` (qua đó thấy `Domain`) | Controller, endpoint |
| `Api` | Endpoint / controller, đổi kết quả → HTTP, middleware, auth; **composition root** (`Program.cs`) | `Application`, `Infrastructure` | Quy tắc nghiệp vụ |

**Ví dụ** — **luật hay quy trình?** Hỏi: "đổi công nghệ / nhà cung cấp thì điều này còn đúng không?"

| Ví dụ | Đặt ở |
|---|---|
| Không giữ quá số ghế còn lại | Domain (luật) |
| Chỉ sửa được sự kiện khi còn nháp | Domain |
| Lấy sự kiện → giữ ghế → lưu → gửi email | Application (quy trình) |
| Interface `IEmailSender` | Application |
| `SmtpEmailSender`, `EventsDbContext`, `CachedEventQueries` | Infrastructure |
| Trả `400` khi `DomainException`, `[Authorize]`, đọc query string | Api |
| Kiểm `quantity` có trong request không (định dạng) | Api / Application |
| Cấu hình cột, index (`HasMaxLength`, `HasIndex`) | Infrastructure (Fluent API) |

**Lưu ý** — `Api` là ngoại lệ có chủ đích: được biết `Infrastructure` để ghép DI. Ngoài `Program.cs`, code `Api` chỉ gọi `Application`.

→ README [2.D](README.md#d-bốn-tầng-trong-một-solution-net)

## 4. Domain giàu và các khối DDD

**Là gì** — Domain giàu: quy tắc nằm trong entity, muốn đổi trạng thái **bắt buộc** đi qua method. Domain nghèo: entity chỉ có getter / setter, quy tắc nằm ở service.

| | Domain nghèo (anemic) | Domain giàu (rich) |
|---|---|---|
| Entity | Chỉ `{ get; set; }` | `private set` + method hành vi |
| Quy tắc ở | Service / handler | Chính entity |
| Rủi ro | Chỗ nào cũng sửa được, quy tắc lặp / bị bỏ qua | Muốn đổi trạng thái **bắt buộc** đi qua method |
| Hợp với | CRUD đơn giản | Nghiệp vụ có quy tắc thật |

**Cú pháp — entity**: có **danh tính** (`Id`); hai entity cùng `Id` là một. Tự bảo vệ trạng thái hợp lệ (invariant).

```csharp
public class Event
{
    public Guid Id { get; private set; }
    public string Name { get; private set; }
    public int Capacity { get; private set; }
    public int SoldSeats { get; private set; }          // chỉ đổi qua ReserveSeats
    public int AvailableSeats => Capacity - SoldSeats;

    public Event(Guid id, string name, int capacity)
    {
        if (capacity <= 0) throw new DomainException("Capacity must be positive");
        Id = id;
        Name = name;
        Capacity = capacity;
    }

    public void ReserveSeats(int quantity)
    {
        if (quantity <= 0) throw new DomainException("Quantity must be positive");
        if (quantity > AvailableSeats) throw new DomainException($"Only {AvailableSeats} seats left");
        SoldSeats += quantity;
    }
}

public class DomainException(string message) : Exception(message);
```

**Cú pháp — value object**: **không có danh tính**, so sánh theo giá trị, bất biến (immutable). `record` hợp sẵn: so sánh theo giá trị.

```csharp
public sealed record Money
{
    public decimal Amount { get; }
    public string Currency { get; }

    public Money(decimal amount, string currency)
    {
        if (amount < 0) throw new DomainException("Amount must not be negative");
        Amount = amount;
        Currency = currency;
    }

    public Money Add(Money other) => other.Currency == Currency
        ? new Money(Amount + other.Amount, Currency)
        : throw new DomainException("Currency mismatch");
}
// new Money(10, "VND") == new Money(10, "VND")  → true
```

**Cú pháp — aggregate**: cụm entity luôn được sửa **cùng nhau qua một gốc** (aggregate root); bên ngoài chỉ giữ tham chiếu tới gốc. Một transaction sửa một aggregate. Repository làm việc theo aggregate root.

```csharp
public class Event   // aggregate root
{
    private readonly List<TicketType> _ticketTypes = [];
    public IReadOnlyList<TicketType> TicketTypes => _ticketTypes;   // bên ngoài không Add trực tiếp được
    public EventStatus Status { get; private set; }

    public void AddTicketType(string name, Money price, int quantity)
    {
        if (Status != EventStatus.Draft) throw new DomainException("Only draft events can be edited");
        _ticketTypes.Add(new TicketType(name, price, quantity));
    }
}
```

**Các khối DDD**

| Khái niệm DDD | Một dòng |
|---|---|
| Entity | Có `Id`, trạng thái đổi theo thời gian |
| Value object | Không `Id`, bất biến, so theo giá trị (`Money`, `Address`) |
| Aggregate root | Cửa duy nhất để sửa một cụm, giữ invariant cho cả cụm |
| Domain event | "Điều đã xảy ra" (`EventCancelled`) để phần khác phản ứng, không gọi trực tiếp (mục 5) |
| Domain service | Quy tắc liên quan nhiều aggregate, không thuộc entity nào |
| Repository | Lấy / lưu **cả aggregate** qua gốc, interface ở tầng trong (mục 7) |
| Bounded context | Vùng mà một mô hình và bộ từ ngữ có nghĩa nhất quán; TicketHub: mỗi module ≈ một bounded context |
| Ubiquitous language | Tên trong code trùng từ nghiệp vụ dùng (`ReserveSeats`, không phải `UpdateSoldSeats`) |

**Lưu ý**
- Không có kiểu nào "thắng" tuyệt đối: CRUD đơn giản (sửa tên category) thì entity nghèo là đủ; **giữ ghế không vượt sức chứa** thì đặt vào entity.
- Aggregate nên nhỏ; tham chiếu aggregate khác bằng **Id**, không bằng object.
- Kiểm tra trong entity chỉ đúng trong một request; hai request đồng thời cần concurrency ở DB ([bẫy](#17-bẫy-hay-gặp), README 4.H).

→ README [2.E](README.md#e-domain-giàu-và-domain-nghèo), bước 2

## 5. Domain event và integration event

**Là gì**
- **Domain event**: "điều đã xảy ra" trong một aggregate (`EventCancelled`), phát và xử lý **trong cùng process / cùng bounded context**, thường cùng transaction. Giúp tách tác dụng phụ khỏi entity thay vì gọi trực tiếp.
- **Integration event**: báo cho **module / service khác**, đi qua `Contracts` (trong process) hoặc message broker; nên ghi qua **outbox** cùng transaction để không mất (dual write).

| | Domain event | Integration event |
|---|---|---|
| Phạm vi | Trong một bounded context | Giữa module / service |
| Kiểu dữ liệu | Kiểu của Domain | DTO công khai trong `Contracts` |
| Transaction | Thường cùng transaction với thay đổi | Sau khi commit (outbox → relay) |
| Ví dụ TicketHub | — | `TicketTypeCreated` (Events.Contracts) → `TicketTypeCreatedHandler` của Booking tạo tồn kho; `OrderConfirmed` → Notification |

**Sơ đồ**

```mermaid
flowchart LR
    EV["Events: tạo hạng vé"] -->|"TicketTypeCreated (Contracts)"| BK["Booking: TicketTypeCreatedHandler"]
    BK --> INV[("schema booking: tồn kho - bản sao")]
```

**Lưu ý** — Event cho phép module khác **lưu bản sao** dữ liệu cần thay vì đọc bảng của nhau; đến khi tách service (#62) chỉ đổi kênh chuyển (trong process → RabbitMQ).

## 6. Application: use case và interface

**Là gì** — Use case = **một class điều phối**: lấy entity qua interface → gọi quy tắc Domain → lưu. Không chứa luật, không biết DB.

**Cú pháp**

```csharp
// Application/Events/IEventRepository.cs — interface ở tầng DÙNG nó
public interface IEventRepository
{
    Task<Event?> GetAsync(Guid id);
    Task SaveAsync(Event @event);
}

// Application/Events/ReserveSeatsHandler.cs
public class ReserveSeatsHandler(IEventRepository events)
{
    public async Task<int?> HandleAsync(Guid eventId, int quantity)
    {
        var @event = await events.GetAsync(eventId);
        if (@event == null) return null;
        @event.ReserveSeats(quantity);      // luật ở Domain
        await events.SaveAsync(@event);     // luôn lưu, không giả định repository lưu ở đâu
        return @event.AvailableSeats;
    }
}
```

**Ví dụ** (đo thật, ArchLab bước 5) — sự kiện mẫu 100 ghế, 4 request trong file `.http`: **200 (còn 70) → 400 → 400 → 404**.

**Lưu ý**
- Test handler không cần database: truyền một `IEventRepository` giả (fake / mock).
- Repository RAM trả **tham chiếu** → bỏ `SaveAsync` vẫn "chạy đúng"; sang EF Core thì mất dữ liệu → handler luôn gọi `SaveAsync`.

→ README [2.B](README.md#b-dependency-rule-và-đảo-chiều-phụ-thuộc), bước 3–5

## 7. Repository và Unit of Work

**Là gì**
- **Repository**: giả làm một collection aggregate trong bộ nhớ (`GetAsync`, `Add`), giấu chi tiết lưu trữ sau interface ở tầng trong.
- **Unit of Work**: gom mọi thay đổi trong một nghiệp vụ, lưu **một lần, một transaction** (`SaveChangesAsync`).
- EF Core: `DbContext` **đã là** Unit of Work, `DbSet<T>` đã là repository.

| Cách | Ưu | Nhược | Khi nào |
|---|---|---|---|
| Dùng thẳng `DbContext` trong handler | Ít lớp, đủ sức mạnh LINQ | Application dính EF Core | CRUD, vertical slice, phía query |
| Repository theo aggregate (`IEventRepository`, `IBookingStore`) | Domain / Application không biết EF, test bằng fake | Thêm lớp; dễ thành "generic repository" rỗng | Nghiệp vụ có quy tắc (Events, Booking) |
| Generic repository `IRepository<T>` bọc `DbSet` | — | Lớp rỗng, lộ `IQueryable` hoặc mất sức mạnh LINQ | Thường **không nên** |

**Ví dụ** — TicketHub Booking: `IBookingStore` có `SaveChangesAsync` (một lần lưu = một transaction; `TicketInventory` có `xmin` → `DbUpdateConcurrencyException` → 409).

**Lưu ý** — Repository bọc `DbContext` cho CRUD đơn giản thường chỉ thêm lớp rỗng. Repository trả `IQueryable` → Application lại dính EF.

## 8. CQRS nhẹ và MediatR

**Là gì** — **Command** (ghi, đổi trạng thái) và **Query** (đọc, không đổi gì) đi **hai đường riêng**. Bản "nhẹ": cùng một database, chỉ tách code — không cần event sourcing, không cần hai DB.

**Sơ đồ**

```mermaid
flowchart LR
    W["POST cancel"] --> CMD["Command: OrganizerEventService"] --> DOM["Domain Event.Cancel"] --> REPO["Repository + SaveChanges"] --> DB[("PostgreSQL")]
    R["GET detail"] --> Q["Query: IEventQueries"] --> DTO["Select thẳng ra DTO, AsNoTracking"] --> DB
```

| | Command | Query |
|---|---|---|
| Đi qua Domain | Có — để giữ quy tắc | Không cần |
| Trả về | Kết quả thành công / lỗi, Id | DTO cho màn hình |
| EF Core | Tracking, `SaveChangesAsync` | `AsNoTracking`, `Select` projection |
| Cache | Xóa cache sau khi lưu | Hay được cache (decorator) |

**MediatR** — thư viện "mediator": endpoint gửi `IRequest`, handler tương ứng xử lý; **pipeline behavior** cho việc cắt ngang (validation, logging, transaction).

| | Class handler thường | MediatR |
|---|---|---|
| Lần theo code | F12 tới thẳng handler | Qua `Send`, phải tìm handler theo kiểu |
| Việc cắt ngang | Decorator / middleware / filter | Pipeline behavior |
| Phụ thuộc | Không | Package; từ v13 license thương mại |

**Ví dụ** — TicketHub: `OrganizerEventService` (command) và `IEventQueries` / `CachedEventQueries` (query). Use case là **class handler thường**, chưa dùng MediatR (từ v13 MediatR chuyển sang license thương mại, như AutoMapper).

**Lưu ý** — CQRS không bắt buộc MediatR, hai database hay event sourcing. Dùng MediatR / CQRS chỉ vì "chuẩn" → thêm gián tiếp, khó lần theo code.

→ README [2.G](README.md#g-quyết-định-cho-tickethub-kết-quả-buổi)

## 9. Vertical slice

**Là gì** — Chia code theo **tính năng** (một use case = một thư mục / file chứa đủ endpoint, request, handler, truy vấn) thay vì theo **tầng kỹ thuật**. Sửa một tính năng chỉ mở một chỗ.

**Ví dụ**

```text
Chia theo tầng (Clean)              Chia theo lát dọc (Vertical slice)
Application/                        Features/
  Events/ReserveSeatsHandler.cs       Events/
  Events/CancelEventHandler.cs          ReserveSeats.cs   ← endpoint + request + handler
Infrastructure/                         CancelEvent.cs
  EventRepository.cs                    GetEventDetail.cs ← query đọc thẳng DbContext
Api/
  EventEndpoints.cs
```

**Sơ đồ**

```mermaid
flowchart TB
    subgraph L["Theo tầng: một tính năng cắt ngang mọi tầng"]
        direction LR
        A1["Api"] --- A2["Application"] --- A3["Infrastructure"]
    end
    subgraph V["Theo lát: mỗi tính năng là một cột"]
        direction LR
        F1["ReserveSeats"]
        F2["CancelEvent"]
        F3["GetEventDetail"]
    end
```

| | Clean (theo tầng) | Vertical slice |
|---|---|---|
| Đơn vị tổ chức | Tầng kỹ thuật | Tính năng |
| Thêm tính năng | Chạm nhiều project | Thêm một file / thư mục |
| Trùng lặp | Ít (dùng chung repository) | Chấp nhận trùng để các lát độc lập |
| Hợp với | Domain phức tạp, nhiều quy tắc dùng chung | Nhiều tính năng CRUD / đọc độc lập |

**Lưu ý** — Hai cách **kết hợp được**: giữ Domain giàu ở giữa, phần Application / Api tổ chức theo lát.

## 10. Modular monolith

**Là gì** — **Một app, một lần deploy, một database**, nhưng bên trong chia **module theo nghiệp vụ** với ranh giới cứng như microservice.

| | Monolith | Modular monolith | Microservices |
|---|---|---|---|
| Deploy | Một app | Một app | Nhiều app |
| Database | Một | Một, **mỗi module một schema** | Mỗi service một DB |
| Ranh giới | Quy ước | Cứng: chỉ lộ `Contracts` | Mạng |
| Gọi nhau | Gọi hàm bất kỳ | Interface trong `Contracts`, event trong process | HTTP / gRPC / message broker |
| Giá vận hành | Thấp | Thấp | Cao: mạng lỗi, transaction phân tán, nhiều deploy |

**Sơ đồ** — TicketHub:

```mermaid
flowchart TB
    API["TicketHub.Api - host duy nhất, composition root"]
    API --> EV["Module Events - 4 tầng + Contracts"]
    API --> BK["Module Booking - 4 tầng + Contracts"]
    API --> PM["Module Payment - 1 project + Contracts"]
    API --> NT["Module Notification - 1 project"]
    BK -- "chỉ reference" --> EVC["Events.Contracts"]
    EV --> S1[("schema events")]
    BK --> S2[("schema booking")]
    PM --> S3[("schema payment")]
```

```text
src/
├─ TicketHub.Api                  ← AddEventsModule(), AddBookingModule()…
├─ Modules/
│  ├─ Events/   Domain · Application · Infrastructure (EventsDbContext, schema "events") · Contracts
│  ├─ Booking/  Domain · Application · Infrastructure · Contracts
│  ├─ Payment/  1 project + Contracts
│  └─ Notification/  1 project
└─ Shared/                        (DomainException, base Entity — giữ thật nhỏ)
```

**Quy tắc giữa module**
- Mỗi module `DbContext` + **schema riêng**; **không** join / đọc bảng module khác.
- Chỉ reference `Contracts` (interface + DTO công khai) của module khác.
- Đồng bộ: gọi interface trong `Contracts`. Bất đồng bộ: event trong process, lưu bản sao dữ liệu cần.
- Tách thành service sau (#62): interface → HTTP, event trong process → RabbitMQ — ranh giới đã sẵn.

**Quyết định TicketHub**

| Quyết định | Lý do |
|---|---|
| Events, Booking đủ 4 tầng | Nhiều quy tắc thật: hạng vé, giữ ghế có hạn, chống bán trùng |
| Payment, Notification 1 project | Ít quy tắc; tách 4 project chỉ thêm file rỗng — tách sau khi cần |
| Identity giữ project riêng sẵn có | Đã là Auth Server (OpenIddict); TicketHub chỉ kiểm JWT (#49) |
| Use case = class handler thường | Chưa dùng MediatR (mục 8) |

**Lưu ý** — Chia tầng **theo độ phức tạp**, không áp cứng 4 project cho mọi module. Vì sao chưa microservices: ranh giới lúc đầu chưa chắc — chia sai trong monolith chỉ là refactor.

→ README [2.F](README.md#f-modular-monolith), [2.G](README.md#g-quyết-định-cho-tickethub-kết-quả-buổi)

## 11. SOLID

**Là gì** — Năm nguyên tắc thiết kế hướng đối tượng do Robert C. Martin gom lại (khoảng 2000). SOLID là **công cụ chẩn đoán**: "thay đổi nào sắp tới sẽ đau, nguyên tắc nào giải thích vì sao đau?". Không phải checklist phải đủ.

| Chữ | Nguyên tắc | Một dòng | Dấu hiệu vi phạm |
|---|---|---|---|
| **S** | Single Responsibility | Một **lý do thay đổi** (một actor), không phải "class nhỏ" | File bị sửa ở gần như mọi tính năng (`Program.cs` 26 commit) |
| **O** | Open/Closed | Thêm hành vi = thêm code mới, không sửa code đang đúng | Chuỗi `if / switch` theo **loại**, mỗi loại mới chen một nhánh |
| **L** | Liskov Substitution | Mọi cài đặt giữ **cùng hợp đồng** (cả hành vi, không chỉ chữ ký) | Đổi cài đặt → kết quả khác; cài đặt con ném lỗi với input mà bản khác nhận |
| **I** | Interface Segregation | Client không phụ thuộc method nó không dùng | Fake viết tay phải cài cả đống method không liên quan |
| **D** | Dependency Inversion | Cấp cao và cấp thấp cùng phụ thuộc abstraction; abstraction **không lộ chi tiết** | Chính sách `using` thư viện của tầng dưới (`using Polly…` trong service) |

### Ví dụ thật trong TicketHub (buổi 80)

| | Vi phạm | Hậu quả đo được | Cách sửa | Test chứng minh |
|---|---|---|---|---|
| **S** | `Program.cs` 294 dòng, ~75 dòng chi tiết Notification + MassTransit + Kafka | Không test riêng được phần chọn transport | `services.AddNotifications(config)` → `Program.cs` 216 dòng | `new ServiceCollection().AddNotifications(cfg)`, không dựng cả app |
| **O** | `if (Transport == "Grpc") … else …` | `"grpc"`, `"Grpcc"` lặng lẽ chạy HTTP | Mỗi transport một class `INotificationTransport`, sai tên → dừng lúc khởi động | `Unknown_transport_fails_at_startup` |
| **L** | `GrpcNotificationClient`: `(long)email.Total` | REST gửi `301501.50`, gRPC gửi `301501`, **0 warning** | Proto thêm `total_nanos = 6` (kiểu `google.type.Money`) | Contract test `[Theory("Http","Grpc")]` |
| **I** | `IBookingStore` 6 method, `TicketTypeCreatedHandler` dùng 3 | Fake cho handler: CS0535 × 6 | `IInventoryStore` (4), `IBookingStore : IInventoryStore` | Fake chỉ còn 4 method |
| **D** | `PaymentService` bắt exception **Polly** | Cổng tắt hẳn → `HttpRequestException` lọt → **500** thay vì 503 | `PaymentGatewayUnavailableException` thuộc abstraction, `HttpPaymentGateway` gói lỗi | `HttpPaymentGatewayTests` (4 test) |

Ví dụ nhỏ hơn từ các buổi trước: S — `CachedEventQueries` tách khỏi `EventQueries`; O — thêm cache bằng decorator; I — `IEventQueries` (đọc) tách `IEventRepository` (ghi); D — `IEventRepository` đặt ở Application.

Số đo thêm (README 3.B): S — chuyển nguyên khối, test 3/5 xanh (đỏ `grpc`, `Kafka` = **hành vi cũ**, refactor thuần không được đổi); O — tên sai `grpcc` → `InvalidOperationException: Unsupported notification transport 'grpcc'. Available transports: Http, Grpc, Bus`, app dừng trước khi mở cổng; I — quên đăng ký DI → build 0 lỗi nhưng **37/44** test API đỏ (`ValidateOnBuild`); D — pipeline thật trỏ vào cổng không ai nghe ném `HttpRequestException` sau 3 lần retry (~10 giây).

### O — strategy thay chuỗi `if`

```mermaid
flowchart LR
    P["Program.cs<br/>AddNotifications(config)"] --> R["NotificationsRegistration<br/>tìm theo tên, OrdinalIgnoreCase"]
    R -->|"Http"| H["HttpNotificationTransport"]
    R -->|"Grpc"| G["GrpcNotificationTransport"]
    R -->|"Bus"| B["BusNotificationTransport"]
    R -->|"tên khác"| X["InvalidOperationException<br/>app dừng lúc khởi động"]
```

```csharp
public interface INotificationTransport
{
    string Name { get; }
    void Register(IServiceCollection services, IConfiguration configuration, NotificationOptions options);
}

var transport = Transports.SingleOrDefault(t => string.Equals(t.Name, options.Transport, StringComparison.OrdinalIgnoreCase))
    ?? throw new InvalidOperationException($"Unsupported notification transport '{options.Transport}'. Available transports: {availableTransports}");
transport.Register(services, configuration, options);
```

Thêm transport mới = **một class + một dòng trong danh sách**; 3 class cũ không đụng. OCP không bao giờ tuyệt đối — điểm cần là chỗ phải sửa nằm ở composition root.

### L — sửa đúng và sửa sai

```csharp
// SAI: siết tiền điều kiện — gRPC từ chối đơn mà REST nhận → vẫn không thay thế được
if (amount % 1 != 0) throw new ArgumentException(...);

// ĐÚNG: hợp đồng chở đủ thông tin (units + nanos, trường MỚI số MỚI → tương thích ngược)
Total = (long)decimal.Truncate(x), TotalNanos = (int)((x - decimal.Truncate(x)) * 1_000_000_000m)
```

Hai kiểu vi phạm LSP: **siết tiền điều kiện** (đòi input chặt hơn) và **nới hậu điều kiện** (trả kết quả kém hơn). `google.type.Money`: `units` (int64) + `nanos` (int32, phần lẻ × 10⁹).

### I — một class, hai interface, một instance

```csharp
public interface IInventoryStore { /* InventoryExistsAsync, GetInventoriesAsync, AddInventory, SaveChangesAsync */ }
public interface IBookingStore : IInventoryStore { /* AddOrder, GetOrderAsync */ }

services.AddScoped<IBookingStore, BookingStore>();
services.AddScoped<IInventoryStore>(sp => sp.GetRequiredService<IBookingStore>());  // cùng instance trong scope
// services.AddScoped<IInventoryStore, BookingStore>();  // chạy được nhưng HAI instance mỗi scope
```

ISP tách **interface**, không bắt tách class. NSubstitute giấu nỗi đau ISP (mock tự trả mặc định); nỗi đau hiện ra khi viết fake tay.

### D — exception thuộc abstraction

```mermaid
flowchart LR
    subgraph Truoc["Trước"]
        PS1["PaymentService"] -->|"catch TimeoutRejected / BrokenCircuit"| Polly1["Polly"]
        Fake1["FakePaymentGateway (test)"] -->|"throw TimeoutRejected"| Polly1
    end
    subgraph Sau["Sau"]
        PS2["PaymentService"] -->|"catch"| Ex["PaymentGatewayUnavailableException<br/>(cạnh IPaymentGateway)"]
        Fake2["FakePaymentGateway"] -->|"throw"| Ex
        Http["HttpPaymentGateway"] -->|"gói Polly + HttpRequestException"| Ex
        Http --> Polly2["Polly"]
    end
```

```csharp
try { sent = await httpClient.SendAsync(request, ct); }
catch (Exception ex) when (ex is TimeoutRejectedException or BrokenCircuitException or HttpRequestException)
{
    throw new PaymentGatewayUnavailableException($"Payment gateway is unavailable: {ex.Message}", ex);
}
```

**DIP ≠ DI**: DI là kỹ thuật đưa dependency qua constructor; DIP là hướng phụ thuộc. `PaymentService` nhận `IPaymentGateway` qua DI mà vẫn phụ thuộc Polly qua exception. Sau khi sửa, `using Polly` chỉ còn ở `PaymentModule.cs`, `HttpPaymentGateway.cs` (chi tiết HTTP) và file test của nó.

### Refactor an toàn

1. Test mô tả hành vi mong muốn → chạy thấy **đỏ đúng chỗ**.
2. Sửa nhỏ nhất để xanh.
3. Build 0 lỗi + chạy **toàn bộ** test (TicketHub: 68 → 79 test, chỉ `FakePaymentGateway` cũ phải sửa vì nó là một cài đặt của abstraction vừa đổi).
4. Refactor thuần (S) không đổi hành vi — test cũ đỏ vẫn phải đỏ y như trước; thay đổi hành vi cố ý (O, L, D) mỗi cái một test.

→ README [2.H](README.md#h-buổi-80-solid-là-gì--và-không-phải-là-gì), [2.I](README.md#i-s--single-responsibility-một-lý-do-để-thay-đổi), [2.J](README.md#j-o--openclosed-mở-để-mở-rộng-đóng-để-sửa), [2.K](README.md#k-l--liskov-substitution-cài-đặt-nào-cũng-thay-được-cho-nhau), [2.L](README.md#l-i--interface-segregation-không-bắt-client-phụ-thuộc-thứ-nó-không-dùng), [2.M](README.md#m-d--dependency-inversion-phụ-thuộc-abstraction-abstraction-không-phụ-thuộc-chi-tiết), [2.N](README.md#n-refactor-an-toàn--thứ-tự-làm-của-buổi-này), [3.B](README.md#b-solid-trên-tickethub-buổi-80)

---

## 12. Project reference và lệnh .NET

**Là gì** — Project reference là thứ **compiler kiểm** → phụ thuộc sai thành **lỗi build**, không chỉ là "sai quy ước".

**Sơ đồ**

```mermaid
flowchart LR
    Api["ArchLab.Api"] --> App["ArchLab.Application"]
    Api --> Inf["ArchLab.Infrastructure"]
    Inf --> App
    App --> Dom["ArchLab.Domain"]
```

**Cú pháp**

```powershell
dotnet new sln -n ArchLab
dotnet new classlib -n ArchLab.Domain
dotnet new classlib -n ArchLab.Application
dotnet new classlib -n ArchLab.Infrastructure
dotnet new web -n ArchLab.Api
dotnet sln add ArchLab.Domain ArchLab.Application ArchLab.Infrastructure ArchLab.Api
dotnet add ArchLab.Application reference ArchLab.Domain
dotnet add ArchLab.Infrastructure reference ArchLab.Application
dotnet add ArchLab.Api reference ArchLab.Application ArchLab.Infrastructure
dotnet add ArchLab.Infrastructure package Microsoft.Extensions.DependencyInjection.Abstractions
dotnet list ArchLab.Api reference
# gỡ reference: ghi đủ đường dẫn file .csproj
dotnet remove ArchLab.Domain/ArchLab.Domain.csproj reference ArchLab.Application/ArchLab.Application.csproj
```

**Ví dụ** — thử phá ranh giới (đo thật, ArchLab bước 1, 4, 6):

| Thử | Kết quả |
|---|---|
| Chạy app khi chưa đăng ký `IEventRepository` | Không khởi động: `Unable to resolve service for type '...IEventRepository' while attempting to activate '...ReserveSeatsHandler'` (Development bật `ValidateOnBuild`) |
| `Application` viết `new InMemoryEventRepository()` | `CS0234` — không thấy namespace `Infrastructure` |
| Thêm reference `Domain` → `Application` | `dotnet add` **không chặn**; build lỗi `MSB4006 ... circular dependency` (cả solution) |
| `Api` dùng `DomainException` mà không reference `Domain` | **Build được** — reference **bắc cầu** qua `Infrastructure` → `Application` → `Domain` |
| `Api` viết `someEvent.SoldSeats += 500` | `CS0200` — `private set` |
| Repository dictionary đăng ký **Scoped**, giữ 30 ghế hai lần | Lần hai vẫn **70** — mỗi request dictionary mới |

**Lưu ý**
- `classlib` không có sẵn package của web → `AddInfrastructure(this IServiceCollection ...)` cần `Microsoft.Extensions.DependencyInjection.Abstractions` (thiếu → `CS0234 ... 'Extensions'`).
- Reference bắc cầu và vòng không được chặn lúc `dotnet add` → muốn chặt hơn thì viết **architecture test** (mục 14).

→ README [2.D](README.md#d-bốn-tầng-trong-một-solution-net), [3.A](README.md#a-bốn-tầng-và-thử-phá-ranh-giới--archlab)

## 13. Infrastructure và composition root

**Là gì**
- Infrastructure cài đặt interface và tự cung cấp extension đăng ký DI (`AddInfrastructure`, `AddXxxModule`).
- **Composition root**: **một chỗ duy nhất** biết mọi tầng để ghép interface với cài đặt — `Program.cs` của `Api`, ở mức "ghép module", không phải "cấu hình chi tiết từng module".

**Cú pháp — đăng ký DI theo tầng**

```csharp
// Infrastructure/DependencyInjection.cs
public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        services.AddSingleton<IEventRepository, InMemoryEventRepository>();   // RAM → Singleton
        return services;
    }
}
```

Cấu hình EF đặt ở Infrastructure, Domain không dính attribute:

```csharp
public class EventConfiguration : IEntityTypeConfiguration<Event>
{
    public void Configure(EntityTypeBuilder<Event> builder)
    {
        builder.ToTable("events", "events");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Name).HasMaxLength(200);
        builder.Ignore(e => e.AvailableSeats);
    }
}
```

**Cú pháp — composition root**

```csharp
// Api/Program.cs
builder.Services.AddInfrastructure();
builder.Services.AddScoped<ReserveSeatsHandler>();

app.MapPost("/events/{id:guid}/reserve", async (Guid id, int quantity, ReserveSeatsHandler handler) =>
{
    try
    {
        var left = await handler.HandleAsync(id, quantity);
        return left == null ? Results.NotFound() : Results.Ok(new { availableSeats = left });
    }
    catch (DomainException ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});
```

TicketHub — mỗi module một extension, `Api` chỉ gọi tên module:

```csharp
builder.Services
    .AddEventsModule(connectionString)
    .AddBookingModule(connectionString)
    .AddPaymentModule(connectionString);
builder.Services.AddNotifications(builder.Configuration);   // buổi 80: Program.cs 294 → 216 dòng
```

**Lưu ý**
- Lifetime là chuyện của Infrastructure: repository `Dictionary` đăng ký **Scoped** → mỗi request dictionary mới → ghế "đã bán" mất. EF Core: repository **Scoped** cùng `DbContext`.
- Chưa đăng ký `IEventRepository` → Development (`ValidateOnBuild`) không khởi động: `Unable to resolve service for type '...IEventRepository' while attempting to activate '...ReserveSeatsHandler'`. Production mặc định không bật `ValidateOnBuild` → lỗi chỉ hiện khi lần đầu resolve.
- Extension đăng ký test được riêng: `new ServiceCollection().AddNotifications(config)`, không dựng cả app.

→ README [2.I](README.md#i-s--single-responsibility-một-lý-do-để-thay-đổi), bước 4

## 14. Architecture test

**Là gì** — Test kiểm **luật phụ thuộc** mà compiler không chặn (reference bắc cầu, module dùng `Infrastructure` của module khác, Domain dính EF). Chạy trong CI như test thường.

**Cú pháp** — TicketHub (`tests/TicketHub.ArchitectureTests/ModuleBoundaryTests.cs`, buổi #55) dùng **reflection thuần**, không thư viện:

```csharp
// Module khác mà assembly này dùng tới, NGOẠI TRỪ Contracts và SharedKernel (được phép)
private static List<string> ForbiddenReferences(Assembly assembly, string ownModule) =>
    assembly.GetReferencedAssemblies()
        .Select(r => r.Name!)
        .Where(n => n.StartsWith("TicketHub.")
            && !n.StartsWith($"TicketHub.{ownModule}")
            && !n.EndsWith(".Contracts")
            && n != "TicketHub.SharedKernel")
        .ToList();
```

Thư viện hay dùng (cú pháp NetArchTest):

```csharp
var result = Types.InAssembly(typeof(Event).Assembly)
    .ShouldNot().HaveDependencyOn("Microsoft.EntityFrameworkCore")
    .GetResult();
Assert.True(result.IsSuccessful);
```

**Ví dụ** — buổi 80 bước 6: ArchitectureTests **4/4** xanh trong tổng **79/79** test.

**Lưu ý** — `GetReferencedAssemblies()` chỉ liệt kê assembly **thực sự dùng** sau khi biên dịch; reference khai trong `.csproj` mà không dùng thì không hiện.

---

## 15. So sánh các kiến trúc

**Clean, Onion, Hexagonal** — cùng một ý: **nghiệp vụ ở giữa, kỹ thuật ở ngoài, phụ thuộc hướng vào trong**. Khác ở tên và số vòng.

| Kiến trúc | Tác giả, năm | Cách gọi |
|---|---|---|
| Hexagonal (Ports & Adapters) | Alistair Cockburn, 2005 | Lõi + **port** (interface) + **adapter** (cài đặt: HTTP, DB, queue) |
| Onion | Jeffrey Palermo, 2008 | Domain Model → Domain Services → Application Services → UI / Infrastructure / Tests |
| Clean | Robert C. Martin, 2012 | Entities → Use Cases → Interface Adapters → Frameworks & Drivers; đặt tên "Dependency Rule" |

Hexagonal bằng hình:

```mermaid
flowchart LR
    HTTP["Adapter vào: HTTP endpoint"] --> PIN["Port vào: use case"]
    PIN --> CORE["Lõi nghiệp vụ"]
    CORE --> POUT["Port ra: IEventRepository, IEmailSender"]
    PG["Adapter ra: EF Core PostgreSQL"] -- "cài đặt" --> POUT
    SMTP["Adapter ra: SMTP"] -- "cài đặt" --> POUT
```

**N-layer vs Clean**

| | N-layer truyền thống | Clean / Onion |
|---|---|---|
| Tâm | Database ở đáy, mọi thứ phụ thuộc xuống | Domain ở giữa, không phụ thuộc gì |
| Interface repository | Ở tầng Data (hoặc không có) | Ở Application / Domain |
| Đổi ORM / DB | Ảnh hưởng tầng Business | Chỉ sửa Infrastructure + DI |
| Test nghiệp vụ | Thường cần DB | Repository giả là đủ |
| Độ phức tạp | Thấp | Cao hơn (nhiều project, interface) |

Trả lời phỏng vấn "Clean khác Onion?": cùng dependency rule; khác cách chia và đặt tên vòng; Clean nhấn mạnh **use case** thành tầng riêng. Trong .NET cả hai thường thành cùng kiểu solution Domain / Application / Infrastructure / Api.

Xem thêm: Clean vs Vertical slice → [9](#9-vertical-slice); Monolith / Modular monolith / Microservices → [10](#10-modular-monolith); Repository hay `DbContext` thẳng → [7](#7-repository-và-unit-of-work); handler thường hay MediatR → [8](#8-cqrs-nhẹ-và-mediatr).

→ README [2.C](README.md#c-onion-clean-hexagonal--một-ý-ba-cái-tên)

## 16. Khi nào không chia tầng

| Tình huống | Gợi ý |
|---|---|
| CRUD đơn giản, ít quy tắc | Một project, Minimal API + EF Core thẳng |
| Prototype, tool nội bộ, app nhỏ | Một project, thư mục theo tính năng |
| Module ít quy tắc trong hệ lớn | 1 project cho module đó (Payment, Notification của TicketHub) |
| Nghiệp vụ phức tạp, sống lâu, nhiều người làm | Clean / Onion đủ tầng |
| Nhiều tính năng đọc độc lập | Vertical slice |

Kiến trúc để **dễ thay đổi**, không phải để đủ tầng. Repository bọc `DbContext` cho CRUD đơn giản thường chỉ thêm lớp rỗng (`DbContext` đã là unit of work + repository).

→ README [4.D](README.md#d-áp-4-project-cho-mọi-thứ), [4.S](README.md#s-solid-quá-tay)

## 17. Bẫy hay gặp

| Triệu chứng | Nguyên nhân | Cách sửa | README |
|---|---|---|---|
| Application phải reference Infrastructure | Interface repository đặt cạnh cài đặt ở Infrastructure | Interface ở tầng **dùng** nó | [4.A](README.md#a-interface-repository-đặt-ở-infrastructure) |
| Quy tắc lặp / bị bỏ qua ở endpoint khác | Entity `{ get; set; }`, kiểm ghế ở handler | `private set` + method entity | [4.B](README.md#b-quy-tắc-nghiệp-vụ-trôi-ra-handler--controller) |
| Test Domain kéo theo EF | EF attribute / package trong Domain | Fluent API `IEntityTypeConfiguration<T>` ở Infrastructure | [4.C](README.md#c-domain-phụ-thuộc-framework) |
| Nhiều file rỗng, sửa một tính năng mở 6 file | Áp 4 project cho mọi thứ | Chia tầng theo độ phức tạp | [4.D](README.md#d-áp-4-project-cho-mọi-thứ) |
| `CS0234 ... 'Extensions'` | classlib thiếu package DI | `Microsoft.Extensions.DependencyInjection.Abstractions` | [4.E](README.md#e-class-library-thiếu-package-của-aspnet-core) |
| Hai module dính nhau ở DB, tách service phải viết lại | Module đọc thẳng bảng module khác | Gọi qua `Contracts` hoặc lưu bản sao khi nhận event | [4.F](README.md#f-module-đọc-thẳng-bảng-của-module-khác) |
| Bỏ `SaveAsync` vẫn "đúng", sang EF mất dữ liệu | Dictionary trả tham chiếu | Handler luôn gọi `SaveAsync` | [4.G](README.md#g-lưu-trong-ram-che-mất-lỗi-quên-lưu-gặp-khi-làm-bài) |
| Bán 170 / 100 ghế | Hai request cùng qua kiểm tra ghế | Optimistic concurrency (`xmin`) hoặc `UPDATE ... WHERE sold + n <= capacity` | [4.H](README.md#h-race-condition-khi-nhiều-request-sửa-cùng-entity-gặp-khi-làm-bài) |
| Build lỗi `MSB4006` sau khi `dotnet add reference` thành công | `dotnet add reference` không chặn vòng | Tự giữ chiều phụ thuộc, thêm architecture test | [3.A](README.md#a-bốn-tầng-và-thử-phá-ranh-giới--archlab) |
| Client phụ thuộc cấu trúc nội bộ, vòng lặp serialize | Trả entity Domain ra API | Trả DTO | — |
| Application dính EF | Dùng `IQueryable` / `DbContext` trong Application | Interface trả kết quả đã xong (`Task<T>`), hoặc chấp nhận có chủ đích cho phía query | — |
| Khó lần theo code, thêm gián tiếp | Dùng MediatR / CQRS chỉ vì "chuẩn" | Class handler thường khi chưa cần pipeline | — |
| `CS0234` sau khi dán code sang file có namespace | `Notifications.NotificationsClient` thành tên namespace | Bí danh `using NotificationsGrpc = …;` | [4.I](README.md#i-chuyển-code-sang-namespace-khác--tên-bị-hiểu-khác) |
| `"grpc"` lặng lẽ chạy HTTP | So sánh phân biệt hoa thường + `else` mặc định | `OrdinalIgnoreCase` + tên lạ thì fail fast (hoặc `enum` + `ValidateOnStart`) | [4.J](README.md#j-so-sánh-chuỗi-cấu-hình-phân-biệt-hoa-thường-không-có-nhánh-không-hợp-lệ) |
| Job Hangfire cũ lỗi sau refactor | Refactor bỏ đăng ký `INotificationClient` ở `Bus` | Ghi rõ thay đổi hành vi cố ý (suy ra từ code, chưa đo) | [4.K](README.md#k-refactor-không-đổi-hành-vi-nhưng-vẫn-đổi-một-chút) |
| Mất phần lẻ tiền, **0 warning** | Ép kiểu tường minh `(long)decimal` | Giữ đủ thông tin (units + nanos) | [4.L](README.md#l-ép-kiểu-số-làm-mất-dữ-liệu-mà-không-cảnh-báo) |
| Contract test vẫn đỏ, chỉ đổi sang exception | Sửa LSP bằng cách ném lỗi (siết tiền điều kiện) | Luật đặt ở nguồn (validator) hoặc mở rộng hợp đồng | [4.M](README.md#m-sửa-lsp-bằng-cách-ném-lỗi) |
| Client khác phiên bản đọc sai số | Đổi kiểu / tái dùng số trường protobuf | Luôn thêm trường mới, số mới | [4.N](README.md#n-đổi-hợp-đồng-protobuf-không-tương-thích) |
| Build xanh, 37 test API đỏ | Tách interface quên đăng ký DI (`ValidateOnBuild`) | Đăng ký interface mới | [4.O](README.md#o-tách-interface-mà-quên-đăng-ký-di) |
| Hai `BookingStore` mỗi scope | `AddScoped<IInventoryStore, BookingStore>()` | Chuyển tiếp `sp => sp.GetRequiredService<IBookingStore>()` | [4.P](README.md#p-đăng-ký-interface-tách-ra-như-một-service-độc-lập) |
| Test xanh, bản thật sai | Test API dùng `FakePaymentGateway`, không chạy `HttpPaymentGateway` | Test riêng cho cài đặt thật | [4.Q](README.md#q-bản-giả-xanh-bản-thật-sai) |
| Endpoint trả 500 sau khi đổi exception | `catch (BrokenCircuitException)` cũ thành code chết | Tìm mọi chỗ bắt trước khi đổi | [4.R](README.md#r-đổi-abstraction-nhưng-còn-chỗ-bắt-exception-cũ) |
| Thêm tính năng phải sửa nhiều file hơn | SOLID quá tay (interface một cài đặt, strategy cho 2 nhánh) | Áp SOLID ở chỗ thay đổi thật sự đau | [4.S](README.md#s-solid-quá-tay) |

## 18. Câu hỏi phỏng vấn

1. **Clean Architecture giải quyết vấn đề gì so với N-layer truyền thống?** N-layer: phụ thuộc đi thẳng xuống database → nghiệp vụ dính chi tiết lưu trữ, đổi DB / thêm cache phải sửa service, test nghiệp vụ phải dựng DB. Clean: Domain ở giữa, không phụ thuộc framework / DB / UI → test nghiệp vụ bằng repository giả, đổi ORM chỉ sửa Infrastructure + DI. Đổi lại nhiều project, nhiều interface hơn. → [15](#15-so-sánh-các-kiến-trúc)
2. **Dependency rule là gì?** Phụ thuộc trong code (using, project reference) chỉ hướng **vào trong**, về phía nghiệp vụ. Tầng trong không biết tầng ngoài tồn tại. Càng vào trong càng ít chi tiết kỹ thuật, càng nắm luật nghiệp vụ. → [2](#2-dependency-rule-và-đảo-chiều-phụ-thuộc)
3. **Application cần lưu dữ liệu nhưng không được reference Infrastructure, vậy làm thế nào?** Đảo chiều phụ thuộc: Application **định nghĩa interface** theo nhu cầu của nó (`IEventRepository` với `GetAsync`, `SaveAsync`), Infrastructure cài đặt và reference vào Application. Lúc chạy, composition root (`Program.cs`) đăng ký DI ghép hai bên. Bẫy: đặt interface repository ở Infrastructure → Application lại phải reference ra ngoài. → [2](#2-dependency-rule-và-đảo-chiều-phụ-thuộc)
4. **Mỗi tầng Domain / Application / Infrastructure / Api chứa gì?** Domain: entity, value object, quy tắc, `DomainException` — không reference gì. Application: use case, interface cần từ ngoài, DTO — reference Domain. Infrastructure: `DbContext`, cấu hình EF, repository, cache, email — reference Application. Api: endpoint, đổi kết quả sang HTTP, auth, composition root. Câu hỏi để phân loại: "đổi công nghệ thì điều này còn đúng không?" — còn đúng là luật (Domain), không thì là chi tiết kỹ thuật. → [3](#3-các-tầng-và-cái-gì-đặt-ở-đâu)
5. **Làm sao đảm bảo các tầng không reference sai?** Tách thành project riêng: project reference do compiler kiểm → dùng sai thành lỗi build (`CS0234`), reference vòng → `MSB4006`. Nhưng reference **bắc cầu** vẫn lọt (Api dùng được Domain qua Infrastructure) và `dotnet add reference` không chặn vòng → muốn chặt hơn thì viết architecture test (NetArchTest / ArchUnitNET, hoặc reflection như TicketHub). → [12](#12-project-reference-và-lệnh-net), [14](#14-architecture-test)
6. **Anemic domain model và rich domain model khác nhau thế nào?** Anemic: entity chỉ `{ get; set; }`, quy tắc nằm ở service → chỗ nào cũng sửa được, quy tắc lặp hoặc bị bỏ qua. Rich: `private set` + method hành vi (`Event.ReserveSeats`) → muốn đổi trạng thái bắt buộc đi qua method, entity tự giữ invariant. Anemic vẫn ổn cho CRUD đơn giản; rich hợp khi có quy tắc thật. → [4](#4-domain-giàu-và-các-khối-ddd)
7. **Entity, value object, aggregate root khác nhau thế nào?** Entity: có `Id`, hai entity cùng `Id` là một, trạng thái đổi theo thời gian. Value object: không `Id`, bất biến, so sánh theo giá trị (`Money`, `Address`); `record` hợp sẵn. Aggregate root: cửa duy nhất để sửa một cụm entity, giữ invariant cho cả cụm; một transaction sửa một aggregate, repository làm việc theo aggregate root. → [4](#4-domain-giàu-và-các-khối-ddd)
8. **Composition root là gì?** Một chỗ duy nhất biết mọi tầng để ghép interface với cài đặt — `Program.cs` của Api. Mỗi tầng / module tự có extension đăng ký (`AddInfrastructure()`, TicketHub: `AddEventsModule()`, `AddBookingModule()`…). Ngoài `Program.cs`, code Api chỉ gọi Application. → [13](#13-infrastructure-và-composition-root)
9. **Clean, Onion, Hexagonal khác nhau thế nào?** Cùng một ý: nghiệp vụ ở giữa, kỹ thuật ở ngoài, phụ thuộc hướng vào trong. Hexagonal gọi là port (interface) + adapter (cài đặt); Onion chia nhiều vòng quanh Domain Model; Clean nhấn mạnh **use case** thành tầng riêng và đặt tên "Dependency Rule". Trong .NET cả ba thường thành cùng kiểu solution Domain / Application / Infrastructure / Api. → [15](#15-so-sánh-các-kiến-trúc)
10. **Vertical slice là gì? Khác Clean thế nào?** Chia code theo **tính năng** (một use case một thư mục / file đủ endpoint, request, handler, query) thay vì theo tầng kỹ thuật. Thêm tính năng chỉ chạm một chỗ, chấp nhận trùng lặp để các lát độc lập. Clean hợp domain phức tạp nhiều quy tắc dùng chung. Hai cách kết hợp được: Domain giàu ở giữa, Application / Api tổ chức theo lát. → [9](#9-vertical-slice)
11. **CQRS là gì? Có cần MediatR, hai database, event sourcing không?** Tách đường ghi (command: đi qua Domain, tracking, `SaveChanges`) và đường đọc (query: `AsNoTracking`, `Select` thẳng ra DTO, hay được cache). Bản "nhẹ" dùng chung một database, chỉ tách code — không cần event sourcing hay hai DB. Không bắt buộc MediatR: TicketHub dùng class handler thường (`OrganizerEventService` cho command, `IEventQueries` / `CachedEventQueries` cho query). → [8](#8-cqrs-nhẹ-và-mediatr)
12. **Modular monolith là gì? Vì sao không làm microservices ngay từ đầu?** Một app deploy, nhưng chia module có ranh giới cứng: mỗi module `DbContext` + schema riêng, chỉ reference `Contracts` của module khác, không join bảng của nhau. Giá vận hành thấp như monolith (không mạng lỗi, không transaction phân tán), nhưng ranh giới đã sẵn để tách thành service sau (interface → HTTP, event trong process → message broker). TicketHub đi theo hướng này. → [10](#10-modular-monolith)
13. **Giải thích SOLID kèm ví dụ trong project của bạn.** → [11](#11-solid)
    - S: `Program.cs` của TicketHub chứa ~75 dòng chi tiết Notification / Kafka → tách `AddNotifications`; `Program.cs` chỉ ghép module (294 → 216 dòng) và phần chọn transport test được riêng.
    - O: chuỗi `if (Transport == "Grpc") … else` → mỗi transport một class `INotificationTransport`; sai tên thì dừng lúc khởi động thay vì lặng lẽ chạy HTTP.
    - L: `GrpcNotificationClient` ép `(long)decimal` → email qua gRPC mất phần lẻ, REST thì không. Bắt bằng contract test, sửa bằng `units + nanos` trong proto.
    - I: `TicketTypeCreatedHandler` chỉ cần tồn kho → tách `IInventoryStore` khỏi `IBookingStore`.
    - D: `PaymentService` bắt exception của Polly → `PaymentGatewayUnavailableException` thuộc abstraction; cổng tắt hẳn trả 503 thay vì 500.
14. **Hai request cùng giữ ghế, cả hai đều qua kiểm tra "còn đủ ghế" trong Domain. Xử lý thế nào?** Kiểm tra trong entity chỉ đúng trong một request; hai request đọc cùng trạng thái cũ rồi cùng lưu → bán quá. Sửa bằng optimistic concurrency (PostgreSQL `xmin` làm concurrency token → request sau nhận lỗi concurrency), hoặc một câu `UPDATE ... WHERE sold + n <= capacity` để DB kiểm nguyên tử. → [17](#17-bẫy-hay-gặp)
15. **Có phải dự án nào cũng nên áp Clean Architecture không?** Không. CRUD đơn giản, prototype, tool nội bộ → một project, Minimal API + EF Core thẳng. Áp 4 project cho mọi thứ sinh nhiều file rỗng, sửa một tính năng mở 6 file. Chia tầng theo độ phức tạp: TicketHub cho Events, Booking 4 tầng, còn Payment, Notification chỉ 1 project. Kiến trúc để dễ thay đổi, không phải để đủ tầng. → [16](#16-khi-nào-không-chia-tầng)
16. **DIP khác DI thế nào?** DI là **kỹ thuật** đưa dependency từ ngoài vào (constructor). DIP là **nguyên tắc**: cấp cao và cấp thấp cùng phụ thuộc abstraction, và abstraction không lộ chi tiết cấp thấp. Dùng DI vẫn vi phạm DIP được: `PaymentService` nhận `IPaymentGateway` qua constructor nhưng `catch (TimeoutRejectedException)` của Polly → hợp đồng ngầm phụ thuộc thư viện của cài đặt HTTP; fake trong test cũng phải ném exception Polly. → [11](#d--exception-thuộc-abstraction)
17. **Làm sao phát hiện vi phạm LSP trước khi lên production?** Contract test: **một** bộ test chạy cho **mọi** cài đặt của interface (`[Theory]` theo tên cài đặt). Cài đặt nào lệch hợp đồng là đỏ. Hai kiểu vi phạm: nới hậu điều kiện (gRPC cắt phần lẻ) và siết tiền điều kiện (ném lỗi với input mà bản khác nhận). Ví dụ trong BCL: `ReadOnlyCollection<T>.Add` ném `NotSupportedException`, `NetworkStream.Seek` — phải hỏi cờ `IsReadOnly` / `CanSeek`. → [11](#l--sửa-đúng-và-sửa-sai)
18. **Refactor một chỗ quan trọng thế nào cho an toàn?** Có test mô tả hành vi **trước** khi sửa và thấy nó đỏ đúng chỗ; sửa từng bước nhỏ; sau mỗi bước build + chạy toàn bộ test. Phân biệt refactor thuần (không đổi hành vi — test cũ giữ nguyên kết quả) với thay đổi hành vi cố ý (mỗi cái một test mới). Chú ý test dùng bản giả: cài đặt thật cần test riêng. → [11](#refactor-an-toàn)
19. **Domain event khác integration event thế nào?** Domain event: điều đã xảy ra trong một bounded context, xử lý trong process, thường cùng transaction. Integration event: báo cho module / service khác qua `Contracts` hoặc broker, ghi qua outbox để không mất. TicketHub: `TicketTypeCreated` từ Events → Booking tạo tồn kho (bản sao). → [5](#5-domain-event-và-integration-event)
20. **Có nên viết repository trên EF Core không?** `DbContext` đã là Unit of Work + repository. Generic repository bọc `DbSet` thường là lớp rỗng. Repository **theo aggregate** đáng làm khi muốn Domain / Application không biết EF và test bằng fake (Events, Booking); CRUD / phía query dùng `DbContext` thẳng là đủ. → [7](#7-repository-và-unit-of-work)

## 19. Nguồn

- Microsoft — Common web application architectures (Clean Architecture trong ASP.NET Core): https://learn.microsoft.com/en-us/dotnet/architecture/modern-web-apps-azure/common-web-application-architectures
- Microsoft — DDD, CQRS trong microservice (entity, value object, aggregate, domain event): https://learn.microsoft.com/en-us/dotnet/architecture/microservices/microservice-ddd-cqrs-patterns/
- Microsoft — Domain events: https://learn.microsoft.com/en-us/dotnet/architecture/microservices/microservice-ddd-cqrs-patterns/domain-events-design-implementation
- Microsoft — Repository và Unit of Work với EF Core: https://learn.microsoft.com/en-us/dotnet/architecture/microservices/microservice-ddd-cqrs-patterns/infrastructure-persistence-layer-design
- Microsoft — `DbContext` (là Unit of Work + Repository): https://learn.microsoft.com/en-us/dotnet/api/microsoft.entityframeworkcore.dbcontext
- Microsoft — DI trong ASP.NET Core (scope validation, `ValidateOnBuild` ở Development): https://learn.microsoft.com/en-us/aspnet/core/fundamentals/dependency-injection
- Robert C. Martin — The Clean Architecture (2012): https://blog.cleancoder.com/uncle-bob/2012/08/13/the-clean-architecture.html
- Alistair Cockburn — Hexagonal Architecture: https://alistair.cockburn.us/hexagonal-architecture/
- Jeffrey Palermo — The Onion Architecture (2008): https://jeffreypalermo.com/2008/07/the-onion-architecture-part-1/
- Protobuf — cập nhật message an toàn: https://protobuf.dev/programming-guides/proto3/#updating · `google.type.Money`: https://github.com/googleapis/googleapis/blob/master/google/type/money.proto
- NetArchTest: https://github.com/BenMorris/NetArchTest · ArchUnitNET: https://github.com/TNG/ArchUnitNET · MediatR: https://github.com/jbogard/MediatR
