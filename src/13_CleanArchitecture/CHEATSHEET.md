# Clean Architecture — Sổ tay tra cứu (Mục 13)

> Ôn nhanh: lý thuyết ngắn, cú pháp, ví dụ, sơ đồ. Bài học chi tiết và thực hành: [README.md](README.md).
>
> Phiên bản: .NET 10, ASP.NET Core Minimal API. Ví dụ lấy từ [ArchLab/](ArchLab/) (giữ chỗ sự kiện) và TicketHub (modular monolith).

## Mục lục

- [1. Vì sao cần kiến trúc](#1-vì-sao-cần-kiến-trúc)
- [2. Dependency rule và đảo chiều phụ thuộc](#2-dependency-rule-và-đảo-chiều-phụ-thuộc)
- [3. Các tầng và cái gì đặt ở đâu](#3-các-tầng-và-cái-gì-đặt-ở-đâu)
- [4. Project reference trong .NET](#4-project-reference-trong-net)
- [5. Domain giàu](#5-domain-giàu)
- [6. Application: use case và interface](#6-application-use-case-và-interface)
- [7. Infrastructure và composition root](#7-infrastructure-và-composition-root)
- [8. So sánh các kiến trúc](#8-so-sánh-các-kiến-trúc)
- [9. Vertical slice](#9-vertical-slice)
- [10. CQRS nhẹ](#10-cqrs-nhẹ)
- [11. Modular monolith](#11-modular-monolith)
- [12. SOLID tóm tắt](#12-solid-tóm-tắt)
- [13. Khi nào không chia tầng](#13-khi-nào-không-chia-tầng)
- [14. Bẫy hay gặp](#14-bẫy-hay-gặp)
- [15. Câu hỏi phỏng vấn hay gặp](#15-câu-hỏi-phỏng-vấn-hay-gặp)

---

## 1. Vì sao cần kiến trúc

Kiến trúc tầng kiểu cũ (N-layer): phụ thuộc **đi thẳng xuống database**.

```mermaid
flowchart LR
    C["Controller"] --> S["Service - nghiệp vụ"] --> R["Repository"] --> D[("EF Core / SQLite")]
```

| Vấn đề | Hệ quả |
|---|---|
| Nghiệp vụ phụ thuộc chi tiết lưu trữ | Đổi DB, thêm cache → sửa cả service |
| Test nghiệp vụ phải dựng database | Test chậm, khó |
| Một project, ranh giới chỉ là quy ước | Controller gọi thẳng `DbContext`, service trả `IActionResult` — ranh giới mục dần |

Mục tiêu của Clean / Onion / Hexagonal: **nghiệp vụ không phụ thuộc framework, database, UI** → dễ test, dễ thay công nghệ, dễ đọc ("nhìn cấu trúc là biết app làm gì").

---

## 2. Dependency rule và đảo chiều phụ thuộc

### 2.1 Dependency rule
Phụ thuộc trong code (using, project reference) chỉ được hướng **vào trong**, về phía nghiệp vụ. Tầng trong **không biết** tầng ngoài tồn tại. Càng vào trong càng ít chi tiết kỹ thuật, càng nắm luật nghiệp vụ.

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

Mọi mũi tên phụ thuộc hướng **vào** vòng trong.

### 2.2 Đảo chiều phụ thuộc (DIP)
Nghiệp vụ cần lưu dữ liệu mà không được phụ thuộc DB → **tầng trong định nghĩa interface** theo nhu cầu của nó, **tầng ngoài cài đặt**. Lúc chạy DI ghép hai bên.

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

- Interface chỉ cần khi **tầng trong cần tầng ngoài**. Gọi vào trong (Api → Application → Domain) dùng class trực tiếp.
- "Hợp đồng" gồm cả kiểu dữ liệu qua ranh giới (`Event` của Domain, không phải entity EF) và hành vi (không có thì trả `null`).

### 2.3 Luồng một request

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

---

## 3. Các tầng và cái gì đặt ở đâu

| Project | Chứa | Reference | Không được biết |
|---|---|---|---|
| `Domain` | Entity, value object, enum, quy tắc nghiệp vụ, `DomainException`, domain event | **không gì cả** | EF Core, HTTP, DI, database |
| `Application` | Use case (handler / service), **interface** cần từ ngoài (`IEventRepository`, `IEmailSender`, `IUnitOfWork`), DTO, validation đầu vào | `Domain` | Database cụ thể, ASP.NET Core |
| `Infrastructure` | `DbContext`, cấu hình EF, repository, migration, cache, gửi email, gọi API ngoài; `AddInfrastructure()` | `Application` | Controller, endpoint |
| `Api` | Endpoint / controller, đổi kết quả → HTTP, middleware, auth; **composition root** (`Program.cs`) | `Application`, `Infrastructure` | Quy tắc nghiệp vụ |

**Luật hay quy trình?** Hỏi: "đổi công nghệ / nhà cung cấp thì điều này còn đúng không?"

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

Ví von xưởng xe đạp (README 2.B): Domain = chiếc xe và luật của nó; Application = quy trình lắp; interface = chuẩn linh kiện do xưởng công bố; Infrastructure = nhà cung cấp làm theo chuẩn; Api = cửa hàng nhận đơn.

---

## 4. Project reference trong .NET

### 4.1 Hàng rào biên dịch
Project reference là thứ **compiler kiểm** → phụ thuộc sai thành **lỗi build**, không chỉ là "sai quy ước".

```mermaid
flowchart LR
    Api["ArchLab.Api"] --> App["ArchLab.Application"]
    Api --> Inf["ArchLab.Infrastructure"]
    Inf --> App
    App --> Dom["ArchLab.Domain"]
```

| Thử | Kết quả |
|---|---|
| `Application` viết `new InMemoryEventRepository()` | `CS0234` — không thấy namespace `Infrastructure` |
| Thêm reference `Domain` → `Application` | `dotnet add` **không chặn**; build lỗi `MSB4006 ... circular dependency` |
| `Api` dùng `DomainException` mà không reference `Domain` | **Build được** — reference **bắc cầu** qua `Infrastructure` → `Application` → `Domain` |
| `Api` viết `someEvent.SoldSeats += 500` | `CS0200` — `private set` |

### 4.2 Lệnh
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
```
- `classlib` không có sẵn package của web → `AddInfrastructure(this IServiceCollection ...)` cần `Microsoft.Extensions.DependencyInjection.Abstractions` (thiếu → `CS0234 ... 'Extensions'`).
- Muốn chặn chặt hơn (vd. cấm `Api` dùng `Infrastructure` ngoài `Program.cs`): viết **architecture test** (thư viện NetArchTest / ArchUnitNET).

---

## 5. Domain giàu

### 5.1 Anemic vs rich

| | Domain nghèo (anemic) | Domain giàu (rich) |
|---|---|---|
| Entity | Chỉ `{ get; set; }` | `private set` + method hành vi |
| Quy tắc ở | Service / handler | Chính entity |
| Rủi ro | Chỗ nào cũng sửa được, quy tắc lặp / bị bỏ qua | Muốn đổi trạng thái **bắt buộc** đi qua method |
| Hợp với | CRUD đơn giản | Nghiệp vụ có quy tắc thật |

### 5.2 Entity
Có **danh tính** (`Id`); hai entity cùng `Id` là một. Tự bảo vệ trạng thái hợp lệ (invariant).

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

### 5.3 Value object
**Không có danh tính**, so sánh theo giá trị, bất biến (immutable). `record` hợp sẵn: so sánh theo giá trị.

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

### 5.4 Aggregate
Cụm entity luôn được sửa **cùng nhau qua một gốc** (aggregate root); bên ngoài chỉ giữ tham chiếu tới gốc. Một transaction sửa một aggregate. Repository làm việc theo aggregate root.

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

| Khái niệm DDD | Một dòng |
|---|---|
| Entity | Có `Id`, trạng thái đổi theo thời gian |
| Value object | Không `Id`, bất biến, so theo giá trị (`Money`, `Address`) |
| Aggregate root | Cửa duy nhất để sửa một cụm, giữ invariant cho cả cụm |
| Domain event | "Điều đã xảy ra" (`EventCancelled`) để phần khác phản ứng, không gọi trực tiếp |
| Domain service | Quy tắc liên quan nhiều aggregate, không thuộc entity nào |

---

## 6. Application: use case và interface

Use case = **một class điều phối**: lấy entity qua interface → gọi quy tắc Domain → lưu. Không chứa luật, không biết DB.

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

Test handler không cần database: truyền một `IEventRepository` giả (fake / mock).

---

## 7. Infrastructure và composition root

### 7.1 Cài đặt + đăng ký DI theo tầng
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
Lifetime là chuyện của Infrastructure: repository `Dictionary` đăng ký **Scoped** → mỗi request dictionary mới → ghế "đã bán" mất. EF Core: repository **Scoped** cùng `DbContext`.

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

### 7.2 Composition root
**Một chỗ duy nhất** biết mọi tầng để ghép interface với cài đặt: `Program.cs` của `Api`. Ngoài `Program.cs`, code `Api` chỉ gọi `Application`.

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
```

Chưa đăng ký `IEventRepository` → Development (`ValidateOnBuild`) không khởi động: `Unable to resolve service for type '...IEventRepository' while attempting to activate '...ReserveSeatsHandler'`.

---

## 8. So sánh các kiến trúc

### 8.1 Clean, Onion, Hexagonal
Cùng một ý: **nghiệp vụ ở giữa, kỹ thuật ở ngoài, phụ thuộc hướng vào trong**. Khác ở tên và số vòng.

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

### 8.2 N-layer vs Clean

| | N-layer truyền thống | Clean / Onion |
|---|---|---|
| Tâm | Database ở đáy, mọi thứ phụ thuộc xuống | Domain ở giữa, không phụ thuộc gì |
| Interface repository | Ở tầng Data (hoặc không có) | Ở Application / Domain |
| Đổi ORM / DB | Ảnh hưởng tầng Business | Chỉ sửa Infrastructure + DI |
| Test nghiệp vụ | Thường cần DB | Repository giả là đủ |
| Độ phức tạp | Thấp | Cao hơn (nhiều project, interface) |

Trả lời phỏng vấn "Clean khác Onion?": cùng dependency rule; khác cách chia và đặt tên vòng; Clean nhấn mạnh **use case** thành tầng riêng. Trong .NET cả hai thường thành cùng kiểu solution Domain / Application / Infrastructure / Api.

---

## 9. Vertical slice

Chia code theo **tính năng** (một use case = một thư mục / file chứa đủ endpoint, request, handler, truy vấn) thay vì theo **tầng kỹ thuật**. Sửa một tính năng chỉ mở một chỗ.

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

Hai cách **kết hợp được**: giữ Domain giàu ở giữa, phần Application / Api tổ chức theo lát.

---

## 10. CQRS nhẹ

**Command** (ghi, đổi trạng thái) và **Query** (đọc, không đổi gì) đi **hai đường riêng**. Bản "nhẹ": cùng một database, chỉ tách code — không cần event sourcing, không cần hai DB.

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

TicketHub làm đúng kiểu này: `OrganizerEventService` (command) và `IEventQueries` / `CachedEventQueries` (query). Use case là **class handler thường**, chưa dùng MediatR (từ v13 MediatR chuyển sang license thương mại).

---

## 11. Modular monolith

### 11.1 So sánh

| | Monolith | Modular monolith | Microservices |
|---|---|---|---|
| Deploy | Một app | Một app | Nhiều app |
| Database | Một | Một, **mỗi module một schema** | Mỗi service một DB |
| Ranh giới | Quy ước | Cứng: chỉ lộ `Contracts` | Mạng |
| Gọi nhau | Gọi hàm bất kỳ | Interface trong `Contracts`, event trong process | HTTP / gRPC / message broker |
| Giá vận hành | Thấp | Thấp | Cao: mạng lỗi, transaction phân tán, nhiều deploy |

### 11.2 TicketHub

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

Quy tắc giữa module:
- Mỗi module `DbContext` + **schema riêng**; **không** join / đọc bảng module khác.
- Chỉ reference `Contracts` (interface + DTO công khai) của module khác.
- Đồng bộ: gọi interface trong `Contracts`. Bất đồng bộ: event trong process, lưu bản sao dữ liệu cần.
- Tách thành service sau (#62): interface → HTTP, event trong process → RabbitMQ — ranh giới đã sẵn.

Chia tầng **theo độ phức tạp**: Events, Booking nhiều quy tắc → 4 tầng; Payment (giả lập), Notification ít quy tắc → 1 project.

---

## 12. SOLID tóm tắt

SOLID là **công cụ chẩn đoán**: "thay đổi nào sắp tới sẽ đau, nguyên tắc nào giải thích vì sao đau?". Không phải checklist phải đủ.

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

### I — một class, hai interface, một instance

```csharp
public interface IInventoryStore { /* InventoryExistsAsync, GetInventoriesAsync, AddInventory, SaveChangesAsync */ }
public interface IBookingStore : IInventoryStore { /* AddOrder, GetOrderAsync */ }

services.AddScoped<IBookingStore, BookingStore>();
services.AddScoped<IInventoryStore>(sp => sp.GetRequiredService<IBookingStore>());  // cùng instance trong scope
// services.AddScoped<IInventoryStore, BookingStore>();  // chạy được nhưng HAI instance mỗi scope
```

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

**DIP ≠ DI**: DI là kỹ thuật đưa dependency qua constructor; DIP là hướng phụ thuộc. `PaymentService` nhận `IPaymentGateway` qua DI mà vẫn phụ thuộc Polly qua exception.

### Refactor an toàn

1. Test mô tả hành vi mong muốn → chạy thấy **đỏ đúng chỗ**.
2. Sửa nhỏ nhất để xanh.
3. Build 0 lỗi + chạy **toàn bộ** test (TicketHub: 68 → 79 test, chỉ `FakePaymentGateway` cũ phải sửa vì nó là một cài đặt của abstraction vừa đổi).
4. Refactor thuần (S) không đổi hành vi — test cũ đỏ vẫn phải đỏ y như trước; thay đổi hành vi cố ý (O, L, D) mỗi cái một test.

---

## 13. Khi nào không chia tầng

| Tình huống | Gợi ý |
|---|---|
| CRUD đơn giản, ít quy tắc | Một project, Minimal API + EF Core thẳng |
| Prototype, tool nội bộ, app nhỏ | Một project, thư mục theo tính năng |
| Module ít quy tắc trong hệ lớn | 1 project cho module đó (Payment, Notification của TicketHub) |
| Nghiệp vụ phức tạp, sống lâu, nhiều người làm | Clean / Onion đủ tầng |
| Nhiều tính năng đọc độc lập | Vertical slice |

Kiến trúc để **dễ thay đổi**, không phải để đủ tầng. Repository bọc `DbContext` cho CRUD đơn giản thường chỉ thêm lớp rỗng (`DbContext` đã là unit of work + repository).

---

## 14. Bẫy hay gặp

- **Interface repository đặt ở Infrastructure** — Application phải reference ra ngoài → interface ở tầng **dùng** nó ([README 4.A](README.md))
- **Quy tắc trôi ra handler / controller** — `{ get; set; }`, kiểm ghế ở handler → `private set` + method entity ([README 4.B](README.md))
- **Domain phụ thuộc framework** — EF attribute trong Domain → Fluent API `IEntityTypeConfiguration<T>` ở Infrastructure ([README 4.C](README.md))
- **Áp 4 project cho mọi thứ** — nhiều file rỗng, sửa một tính năng mở 6 file → chia tầng theo độ phức tạp ([README 4.D](README.md))
- **classlib thiếu package DI** — `CS0234 ... 'Extensions'` → thêm `Microsoft.Extensions.DependencyInjection.Abstractions` ([README 4.E](README.md))
- **Module đọc thẳng bảng module khác** — dính nhau ở DB → gọi qua `Contracts` hoặc lưu bản sao khi nhận event ([README 4.F](README.md))
- **Lưu RAM che lỗi quên lưu** — dictionary trả tham chiếu, bỏ `SaveAsync` vẫn "đúng" → handler luôn gọi `SaveAsync` ([README 4.G](README.md))
- **Race condition sửa cùng entity** — hai request cùng qua kiểm tra ghế → optimistic concurrency (`xmin`) hoặc `UPDATE ... WHERE sold + n <= capacity` ([README 4.H](README.md))
- **Tưởng `dotnet add reference` chặn vòng** — thêm được, build mới lỗi `MSB4006` → tự giữ chiều phụ thuộc, có thể thêm architecture test
- **Trả entity Domain ra API** — lộ cấu trúc nội bộ, vòng lặp serialize, client phụ thuộc entity → trả DTO
- **Application dùng `IQueryable` / `DbContext` của EF** — Application dính EF → interface trả kết quả đã xong (`Task<T>`), hoặc chấp nhận có chủ đích cho phía query
- **Dùng MediatR / CQRS chỉ vì "chuẩn"** — thêm gián tiếp, khó lần theo code → class handler thường là đủ khi chưa cần pipeline
- **Dán code sang namespace khác → tên đổi nghĩa** — `Notifications.NotificationsClient` thành `CS0234` → bí danh `using NotificationsGrpc = …;` ([README 4.I](README.md))
- **So sánh cấu hình phân biệt hoa thường + `else` mặc định** — `"grpc"` lặng lẽ chạy HTTP → `OrdinalIgnoreCase` + tên lạ thì fail fast ([README 4.J](README.md))
- **Ép kiểu tiền `(long)decimal`** — cắt phần lẻ, explicit cast nên **0 warning** → giữ đủ thông tin (units + nanos) ([README 4.L](README.md))
- **Sửa LSP bằng cách ném lỗi** — siết tiền điều kiện, vẫn vi phạm → đặt luật ở nguồn (validator) hoặc mở rộng hợp đồng ([README 4.M](README.md))
- **Đổi kiểu / tái dùng số trường protobuf** — client khác phiên bản đọc sai bit → luôn thêm trường mới, số mới ([README 4.N](README.md))
- **Tách interface quên đăng ký DI** — build xanh, Development (`ValidateOnBuild`) dựng app lỗi, 37 test đỏ ([README 4.O](README.md))
- **`AddScoped<IInventoryStore, BookingStore>()`** — hai instance mỗi scope → chuyển tiếp `sp => sp.GetRequiredService<IBookingStore>()` ([README 4.P](README.md))
- **Fake xanh, bản thật sai** — test API dùng `FakePaymentGateway` nên không chạy `HttpPaymentGateway` → test riêng cho cài đặt thật ([README 4.Q](README.md))
- **Đổi loại exception còn `catch` cũ** — `catch (BrokenCircuitException)` thành code chết, compiler không báo → tìm mọi chỗ bắt trước khi đổi ([README 4.R](README.md))
- **SOLID quá tay** — interface một cài đặt, strategy cho 2 nhánh ổn định → thêm tính năng phải sửa nhiều file hơn là dấu hiệu ([README 4.S](README.md))

---

## 15. Câu hỏi phỏng vấn hay gặp

**Câu 1: Clean Architecture giải quyết vấn đề gì so với N-layer truyền thống?**
N-layer: phụ thuộc đi thẳng xuống database → nghiệp vụ dính chi tiết lưu trữ, đổi DB / thêm cache phải sửa service, test nghiệp vụ phải dựng DB.
Clean: Domain ở giữa, không phụ thuộc framework / DB / UI → test nghiệp vụ bằng repository giả, đổi ORM chỉ sửa Infrastructure + DI. Đổi lại nhiều project, nhiều interface hơn. → xem [mục 8](#8-so-sánh-các-kiến-trúc)

**Câu 2: Dependency rule là gì?**
Phụ thuộc trong code (using, project reference) chỉ hướng **vào trong**, về phía nghiệp vụ. Tầng trong không biết tầng ngoài tồn tại. Càng vào trong càng ít chi tiết kỹ thuật, càng nắm luật nghiệp vụ. → xem [mục 2](#2-dependency-rule-và-đảo-chiều-phụ-thuộc)

**Câu 3: Application cần lưu dữ liệu nhưng không được reference Infrastructure, vậy làm thế nào?**
Đảo chiều phụ thuộc: Application **định nghĩa interface** theo nhu cầu của nó (`IEventRepository` với `GetAsync`, `SaveAsync`), Infrastructure cài đặt và reference vào Application. Lúc chạy, composition root (`Program.cs`) đăng ký DI ghép hai bên.
Bẫy: đặt interface repository ở Infrastructure → Application lại phải reference ra ngoài. → xem [mục 2](#2-dependency-rule-và-đảo-chiều-phụ-thuộc)

**Câu 4: Mỗi tầng Domain / Application / Infrastructure / Api chứa gì?**
- Domain: entity, value object, quy tắc, `DomainException` — không reference gì.
- Application: use case, interface cần từ ngoài, DTO — reference Domain.
- Infrastructure: `DbContext`, cấu hình EF, repository, cache, email — reference Application.
- Api: endpoint, đổi kết quả sang HTTP, auth, composition root.
Câu hỏi để phân loại: "đổi công nghệ thì điều này còn đúng không?" — còn đúng là luật (Domain), không thì là chi tiết kỹ thuật. → xem [mục 3](#3-các-tầng-và-cái-gì-đặt-ở-đâu)

**Câu 5: Làm sao đảm bảo các tầng không reference sai?**
Tách thành project riêng: project reference do compiler kiểm → dùng sai thành lỗi build (`CS0234`), reference vòng → `MSB4006`. Nhưng reference **bắc cầu** vẫn lọt (Api dùng được Domain qua Infrastructure) và `dotnet add reference` không chặn vòng → muốn chặt hơn thì viết architecture test (NetArchTest / ArchUnitNET). → xem [mục 4](#4-project-reference-trong-net)

**Câu 6: Anemic domain model và rich domain model khác nhau thế nào?**
Anemic: entity chỉ `{ get; set; }`, quy tắc nằm ở service → chỗ nào cũng sửa được, quy tắc lặp hoặc bị bỏ qua. Rich: `private set` + method hành vi (`Event.ReserveSeats`) → muốn đổi trạng thái bắt buộc đi qua method, entity tự giữ invariant.
Anemic vẫn ổn cho CRUD đơn giản; rich hợp khi có quy tắc thật. → xem [mục 5](#5-domain-giàu)

**Câu 7: Entity, value object, aggregate root khác nhau thế nào?**
- Entity: có `Id`, hai entity cùng `Id` là một, trạng thái đổi theo thời gian.
- Value object: không `Id`, bất biến, so sánh theo giá trị (`Money`, `Address`); `record` hợp sẵn.
- Aggregate root: cửa duy nhất để sửa một cụm entity, giữ invariant cho cả cụm; một transaction sửa một aggregate, repository làm việc theo aggregate root.
→ xem [mục 5](#5-domain-giàu)

**Câu 8: Composition root là gì?**
Một chỗ duy nhất biết mọi tầng để ghép interface với cài đặt — `Program.cs` của Api. Mỗi tầng / module tự có extension đăng ký (`AddInfrastructure()`, TicketHub: `AddEventsModule()`, `AddBookingModule()`…). Ngoài `Program.cs`, code Api chỉ gọi Application. → xem [mục 7](#7-infrastructure-và-composition-root)

**Câu 9: Clean, Onion, Hexagonal khác nhau thế nào?**
Cùng một ý: nghiệp vụ ở giữa, kỹ thuật ở ngoài, phụ thuộc hướng vào trong. Hexagonal gọi là port (interface) + adapter (cài đặt); Onion chia nhiều vòng quanh Domain Model; Clean nhấn mạnh **use case** thành tầng riêng và đặt tên "Dependency Rule". Trong .NET cả ba thường thành cùng kiểu solution Domain / Application / Infrastructure / Api. → xem [mục 8](#8-so-sánh-các-kiến-trúc)

**Câu 10: Vertical slice là gì? Khác Clean thế nào?**
Chia code theo **tính năng** (một use case một thư mục / file đủ endpoint, request, handler, query) thay vì theo tầng kỹ thuật. Thêm tính năng chỉ chạm một chỗ, chấp nhận trùng lặp để các lát độc lập. Clean hợp domain phức tạp nhiều quy tắc dùng chung. Hai cách kết hợp được: Domain giàu ở giữa, Application / Api tổ chức theo lát. → xem [mục 9](#9-vertical-slice)

**Câu 11: CQRS là gì? Có cần MediatR, hai database, event sourcing không?**
Tách đường ghi (command: đi qua Domain, tracking, `SaveChanges`) và đường đọc (query: `AsNoTracking`, `Select` thẳng ra DTO, hay được cache). Bản "nhẹ" dùng chung một database, chỉ tách code — không cần event sourcing hay hai DB.
Không bắt buộc MediatR: TicketHub dùng class handler thường (`OrganizerEventService` cho command, `IEventQueries` / `CachedEventQueries` cho query). → xem [mục 10](#10-cqrs-nhẹ)

**Câu 12: Modular monolith là gì? Vì sao không làm microservices ngay từ đầu?**
Một app deploy, nhưng chia module có ranh giới cứng: mỗi module `DbContext` + schema riêng, chỉ reference `Contracts` của module khác, không join bảng của nhau.
Giá vận hành thấp như monolith (không mạng lỗi, không transaction phân tán), nhưng ranh giới đã sẵn để tách thành service sau (interface → HTTP, event trong process → message broker). TicketHub đi theo hướng này. → xem [mục 11](#11-modular-monolith)

**Câu 13: Giải thích SOLID kèm ví dụ trong project của bạn.**
- S: `Program.cs` của TicketHub chứa ~75 dòng chi tiết Notification / Kafka → tách `AddNotifications`; `Program.cs` chỉ ghép module (294 → 216 dòng) và phần chọn transport test được riêng.
- O: chuỗi `if (Transport == "Grpc") … else` → mỗi transport một class `INotificationTransport`; sai tên thì dừng lúc khởi động thay vì lặng lẽ chạy HTTP.
- L: `GrpcNotificationClient` ép `(long)decimal` → email qua gRPC mất phần lẻ, REST thì không. Bắt bằng contract test, sửa bằng `units + nanos` trong proto.
- I: `TicketTypeCreatedHandler` chỉ cần tồn kho → tách `IInventoryStore` khỏi `IBookingStore`.
- D: `PaymentService` bắt exception của Polly → `PaymentGatewayUnavailableException` thuộc abstraction; cổng tắt hẳn trả 503 thay vì 500.
→ xem [mục 12](#12-solid-tóm-tắt)

**Câu 14: Hai request cùng giữ ghế, cả hai đều qua kiểm tra "còn đủ ghế" trong Domain. Xử lý thế nào?**
Kiểm tra trong entity chỉ đúng trong một request; hai request đọc cùng trạng thái cũ rồi cùng lưu → bán quá. Sửa bằng optimistic concurrency (PostgreSQL `xmin` làm concurrency token → request sau nhận lỗi concurrency), hoặc một câu `UPDATE ... WHERE sold + n <= capacity` để DB kiểm nguyên tử. → xem [mục 14](#14-bẫy-hay-gặp)

**Câu 15: Có phải dự án nào cũng nên áp Clean Architecture không?**
Không. CRUD đơn giản, prototype, tool nội bộ → một project, Minimal API + EF Core thẳng. Áp 4 project cho mọi thứ sinh nhiều file rỗng, sửa một tính năng mở 6 file. Chia tầng theo độ phức tạp: TicketHub cho Events, Booking 4 tầng, còn Payment, Notification chỉ 1 project. Kiến trúc để dễ thay đổi, không phải để đủ tầng. → xem [mục 13](#13-khi-nào-không-chia-tầng)

**Câu 16: DIP khác DI thế nào?**
DI là **kỹ thuật** đưa dependency từ ngoài vào (constructor). DIP là **nguyên tắc**: cấp cao và cấp thấp cùng phụ thuộc abstraction, và abstraction không lộ chi tiết cấp thấp. Dùng DI vẫn vi phạm DIP được: `PaymentService` nhận `IPaymentGateway` qua constructor nhưng `catch (TimeoutRejectedException)` của Polly → hợp đồng ngầm phụ thuộc thư viện của cài đặt HTTP; fake trong test cũng phải ném exception Polly. → xem [mục 12](#12-solid-tóm-tắt)

**Câu 17: Làm sao phát hiện vi phạm LSP trước khi lên production?**
Contract test: **một** bộ test chạy cho **mọi** cài đặt của interface (`[Theory]` theo tên cài đặt). Cài đặt nào lệch hợp đồng là đỏ. Hai kiểu vi phạm: nới hậu điều kiện (gRPC cắt phần lẻ) và siết tiền điều kiện (ném lỗi với input mà bản khác nhận). Ví dụ trong BCL: `ReadOnlyCollection<T>.Add` ném `NotSupportedException`, `NetworkStream.Seek` — phải hỏi cờ `IsReadOnly` / `CanSeek`. → xem [mục 12](#12-solid-tóm-tắt)

**Câu 18: Refactor một chỗ quan trọng thế nào cho an toàn?**
Có test mô tả hành vi **trước** khi sửa và thấy nó đỏ đúng chỗ; sửa từng bước nhỏ; sau mỗi bước build + chạy toàn bộ test. Phân biệt refactor thuần (không đổi hành vi — test cũ giữ nguyên kết quả) với thay đổi hành vi cố ý (mỗi cái một test mới). Chú ý test dùng bản giả: cài đặt thật cần test riêng. → xem [mục 12](#12-solid-tóm-tắt)
