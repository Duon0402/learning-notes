# Mục 13: Clean Architecture — Onion, dependency rule, modular monolith

> Roadmap: [roadmap.sh/aspnet-core](https://roadmap.sh/aspnet-core) → Architectural Patterns · Kế hoạch TECH: buổi #79 (học sớm, trước #45 — mở đầu khối project TicketHub), #80 (SOLID, làm trên TicketHub, học trước #74)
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

- **Buổi 80 — SOLID với ví dụ thật trên TicketHub** (học trước #74; 5 ví dụ là chất liệu cho phần "trình bày kiến trúc 5 phút"):
  - Thuộc định nghĩa SOLID thì dễ. Khó hơn là **nhìn vào code thật và chỉ ra chỗ vi phạm**, rồi nói được **hậu quả đo được** của nó (lỗi, test khó viết, sửa một chỗ phải đụng chỗ khác). Phỏng vấn hay hỏi đúng kiểu này: "cho ví dụ SRP / LSP trong project của bạn".
  - Refactor an toàn: có test chứng minh **trước** khi sửa, đổi từng bước nhỏ, build + test sau mỗi bước.
  - "Refactor theo tầng": `Program.cs` là **composition root** — chỉ nên ghép module. Events / Booking / Payment đã có `AddXxxModule`, riêng Notification (và Kafka #111) vẫn nằm trải trong `Program.cs`.

**5 ví dụ của buổi 80:**

| | Vi phạm trong TicketHub | Hậu quả đo được | Cách sửa |
|---|---|---|---|
| **S** | `Program.cs` 294 dòng, ~75 dòng là chi tiết Notification + MassTransit + Kafka | Không test riêng được phần chọn transport; #111 thêm Kafka phải sửa `Program.cs` | `AddNotifications(configuration)` trong `Notifications/NotificationsRegistration.cs` |
| **O** | Chuỗi `if (Transport == "Grpc") … else …` + `if (Transport == "Bus")` | `"grpc"` (chữ thường) / gõ sai → **lặng lẽ** chạy HTTP | Mỗi transport một class `INotificationTransport`; tên không khớp → dừng lúc khởi động |
| **L** | `GrpcNotificationClient` ép `(long)email.Total` | Cùng `INotificationClient`: REST gửi `301501.50`, gRPC gửi `301501` | Thêm `total_nanos` / `unit_price_nanos` vào proto (kiểu `google.type.Money`) |
| **I** | `IBookingStore` 6 method; `TicketTypeCreatedHandler` chỉ dùng 3 | Bản giả cho handler phải viết đủ 6 method (CS0535 × 6) | Tách `IInventoryStore` (4), `IBookingStore : IInventoryStore` |
| **D** | `PaymentService` bắt `TimeoutRejectedException` / `BrokenCircuitException` của **Polly**; bản giả trong test cũng phải ném exception Polly | Cổng tắt hẳn (connection refused) → `HttpRequestException` lọt qua → **500** thay vì 503 | `PaymentGatewayUnavailableException` thuộc abstraction; `HttpPaymentGateway` tự gói lỗi Polly / mạng |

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

### H. (Buổi 80) SOLID là gì — và không phải là gì

Năm nguyên tắc thiết kế hướng đối tượng do Robert C. Martin gom lại (khoảng 2000). Chung một mục đích: **thay đổi một chỗ thì ít chỗ khác phải đổi theo**, và **thay thế được từng phần** (để test, để đổi công nghệ).

SOLID là **công cụ chẩn đoán**, không phải checklist phải đủ. Câu hỏi đúng khi review: *"thay đổi nào sắp tới sẽ đau, và nguyên tắc nào giải thích vì sao đau?"*. Áp dụng máy móc sinh ra interface một cài đặt, strategy cho hai nhánh `if`, class 5 dòng — code khó đọc hơn mà không dễ đổi hơn (bẫy 4.S).

### I. S — Single Responsibility: một lý do để thay đổi

- Định nghĩa gốc: *"A module should have one, and only one, reason to change"*. Martin sau này nói rõ hơn: **một actor** (nhóm người / nhu cầu) — không phải "class làm một việc nhỏ".
- `Program.cs` của TicketHub đổi vì: thêm module, đổi logging, đổi CORS / auth, thêm health check, **đổi cách gửi email**, **thêm Kafka**… Lịch sử git: `Program.cs` bị sửa trong **26 commit** — gần như mọi buổi. Phần Notification là một "lý do" riêng (#62 → #63 → #64 → #68 → #111 đều sửa đúng khối đó).
- Composition root **được phép** biết mọi thứ — nhưng ở mức "ghép module", không phải "cấu hình chi tiết của từng module". Đó là ý "refactor theo tầng": mỗi module tự cung cấp `AddXxx` (như `AddBookingModule`), `Program.cs` chỉ gọi.
- Lợi ích đo được ngay: tách ra thành method thì **test được không cần dựng cả app** (bước 1: `new ServiceCollection().AddNotifications(config)`).

### J. O — Open/Closed: mở để mở rộng, đóng để sửa

- *"Open for extension, closed for modification"*: thêm hành vi mới bằng **code mới** (class mới), không sửa code đang chạy đúng.
- Dấu hiệu vi phạm điển hình: chuỗi `if / switch` theo **loại**, và mỗi loại mới phải chen thêm một nhánh. Trong TicketHub:

```csharp
if (notificationOptions.Transport == "Grpc") { /* gRPC */ }
else { /* HTTP — kể cả khi Transport = "Bus" hoặc gõ sai */ }
if (notificationOptions.Transport == "Bus") { /* MassTransit + Kafka */ }
else { /* job Hangfire */ }
```

  Hai `if` độc lập → Bus **vẫn đăng ký HTTP client** (thừa); `"grpc"` hay `"Grpcc"` rơi vào `else` → chạy HTTP mà không ai biết.
- Cách sửa: mỗi transport là một class cài `INotificationTransport { Name; Register(...) }`. `AddNotifications` chọn theo tên, không khớp → ném lỗi. Thêm transport mới = **thêm class + một dòng trong danh sách**; ba class cũ không đụng tới.
- "Một dòng trong danh sách" vẫn là sửa — OCP không bao giờ tuyệt đối. Điểm quan trọng: chỗ phải sửa là **một danh sách ở composition root**, không phải logic của transport khác. (Có thể bỏ nốt dòng đó bằng quét assembly / DI `IEnumerable<INotificationTransport>`, nhưng với 3 transport thì không đáng.)

### K. L — Liskov Substitution: cài đặt nào cũng thay được cho nhau

- Barbara Liskov (1987): nếu S là kiểu con của T, chỗ nào dùng T thì thay bằng S **chương trình vẫn đúng**. Với interface trong C#: **mọi cài đặt phải giữ cùng hợp đồng** — không chỉ cùng chữ ký method mà cùng **hành vi mong đợi**.
- Quy tắc kiểm tra: cài đặt con **không được siết tiền điều kiện** (đòi input chặt hơn) và **không được nới hậu điều kiện** (trả kết quả kém hơn / sai lệch).
- `INotificationClient.SendOrderConfirmedAsync(email)` — hợp đồng ngầm: Notification nhận **đúng** đơn hàng này. REST (`NotificationClient`) gửi JSON, `decimal` giữ nguyên `301501.50`. gRPC (`GrpcNotificationClient`):

```csharp
Total = (long)email.Total            // 301501.50m → 301501
UnitPrice = (long)i.UnitPrice        // 150750.75m → 150750
```

  Ép `decimal` → `long` **cắt phần lẻ**, không lỗi, không cảnh báo. Comment trong proto ghi "VND (không có phần lẻ)", nhưng cột `price` là `numeric(12,2)` và validator cho tới `9_999_999_999.99` → giá có phần lẻ **lưu được**. Đổi `Notification:Transport` từ `Http` sang `Grpc` (thay cài đặt) → email đổi số tiền. Đó là vi phạm LSP.
- Cách bắt: **contract test** — **một** bộ test chạy cho **mọi** cài đặt của interface (bước 3: `[Theory]` với `"Http"`, `"Grpc"`).
- Cách sửa sai (bẫy 4.M): ném lỗi khi số tiền có phần lẻ → gRPC đòi input chặt hơn REST = **siết tiền điều kiện**, vẫn vi phạm LSP.
- Cách sửa đúng: hợp đồng gRPC chở được đủ thông tin. Protobuf không có `decimal`; cách chuẩn là `google.type.Money`: `units` (int64, phần nguyên) + `nanos` (int32, phần lẻ × 10⁹). Thêm **trường mới, số mới** (`total_nanos = 6`, `unit_price_nanos = 4`): client cũ không gửi → mặc định 0 → server tính như cũ (tương thích ngược, bẫy 4.N).

### L. I — Interface Segregation: không bắt client phụ thuộc thứ nó không dùng

- *"Clients should not be forced to depend on methods they do not use"*. Interface "béo" → mọi người dùng nó bị kéo theo mọi thay đổi, và **bản giả** (fake / stub) phải cài cả những method không liên quan.
- `IBookingStore` có 6 method: `InventoryExistsAsync`, `GetInventoriesAsync`, `AddInventory`, `AddOrder`, `GetOrderAsync`, `SaveChangesAsync`. Ai dùng gì:

| Client | Dùng |
|---|---|
| `TicketTypeCreatedHandler` | `InventoryExistsAsync`, `AddInventory`, `SaveChangesAsync` |
| `PaymentFailedHandler` / `PaymentSucceededHandler` | `GetOrderAsync`, `GetInventoriesAsync`, `SaveChangesAsync` |
| `BookingService` | gần hết |

- Tách theo nhu cầu: `IInventoryStore` (3 method tồn kho + `SaveChangesAsync`) và `IBookingStore : IInventoryStore` (thêm 2 method đơn hàng). `BookingStore` vẫn **một class** cài cả hai — ISP tách **interface**, không bắt tách class.
- Đăng ký DI: `IInventoryStore` phải trỏ về **cùng** `BookingStore` của scope: `AddScoped<IInventoryStore>(sp => sp.GetRequiredService<IBookingStore>())`. Quên dòng này → bẫy 4.O.
- Trade-off thật: NSubstitute (`Substitute.For<IBookingStore>()`) giấu nỗi đau ISP — mock tự trả mặc định cho method không cấu hình. Nỗi đau hiện ra khi viết **fake tay** hoặc khi interface đổi. Vì thế ISP đáng làm ở chỗ có client **rõ ràng khác nhu cầu** (handler tồn kho chạy từ event của Events), không phải tách mọi interface thành từng method.

### M. D — Dependency Inversion: phụ thuộc abstraction, abstraction không phụ thuộc chi tiết

- Hai vế: (1) module cấp cao (chính sách, nghiệp vụ) và cấp thấp (HTTP, DB, thư viện) **cùng phụ thuộc abstraction**; (2) **abstraction không phụ thuộc chi tiết** — chi tiết phụ thuộc abstraction.
- Vế (1) TicketHub làm tốt: Booking.Application định nghĩa `IBookingStore`, Infrastructure cài; architecture test #55 chặn tham chiếu sai.
- Vế (2) bị lủng ở Payment: `IPaymentGateway.ChargeAsync` **ngầm** hứa "cổng không trả lời thì ném `TimeoutRejectedException` hoặc `BrokenCircuitException`" — đó là exception của **Polly**, thư viện resilience mà `HttpPaymentGateway` dùng. Bằng chứng:
  - `PaymentService` (chính sách "không rõ kết quả → Unknown, không nhả vé") có `using Polly.CircuitBreaker; using Polly.Timeout;`.
  - `FakePaymentGateway` trong test — một cài đặt **không dùng HTTP** — vẫn phải `throw new TimeoutRejectedException(...)`.
  - `DevEndpoints` cũng bắt hai exception Polly.
- Hậu quả: chính sách liệt kê **chi tiết của tầng dưới** và liệt kê **thiếu**. Cổng tắt hẳn → kết nối bị từ chối → pipeline retry 3 lần rồi ném `HttpRequestException` → không ai bắt → **500** (đã đo, bước 5), trong khi đúng ra là 503 "chưa rõ kết quả, thử lại".
- Cách sửa: exception **thuộc abstraction** — `PaymentGatewayUnavailableException` đặt cạnh `IPaymentGateway`. `HttpPaymentGateway` (chi tiết) gói mọi lỗi kỹ thuật (`TimeoutRejectedException`, `BrokenCircuitException`, `HttpRequestException`) thành exception đó. `PaymentService`, `DevEndpoints`, `FakePaymentGateway` không còn biết Polly tồn tại; đổi Polly sang thư viện khác chỉ sửa `HttpPaymentGateway` + `PaymentModule`.
- **DIP ≠ DI**: DI (dependency injection) là **kỹ thuật** đưa dependency vào qua constructor. DIP là **hướng phụ thuộc**. Có thể dùng DI mà vẫn vi phạm DIP — chính là `PaymentService`: nhận `IPaymentGateway` qua DI đàng hoàng, nhưng vẫn phụ thuộc Polly qua exception.

### N. Refactor an toàn — thứ tự làm của buổi này

1. Viết / có sẵn **test mô tả hành vi mong muốn**, chạy để thấy **đỏ đúng chỗ** (đo được vi phạm).
2. Sửa **nhỏ nhất** để xanh.
3. Build 0 lỗi + chạy **toàn bộ** test (refactor không được đổi hành vi khác).
4. Commit từng bước nhỏ ở dự án thật (ở đây: một commit cho cả buổi theo quy ước repo).

Bước 1 (SRP) là refactor thuần: **không đổi hành vi** — test hiện có phải xanh như cũ. Bước 2–5 có **đổi hành vi cố ý** (gõ sai transport → lỗi, gRPC giữ phần lẻ, cổng tắt → 503) — mỗi thay đổi đều có test riêng.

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

### B. SOLID trên TicketHub (buổi 80)

> Chuẩn bị: không cần stack compose. Docker Desktop bật cho bước 4 và 6 (test API dùng Testcontainers). Mọi lệnh chạy ở thư mục gốc **TicketHub**, PowerShell.

**Đã tạo sẵn (TicketHub):**

- **Viết sẵn:**
  - `tests/TicketHub.Api.Tests/Solid/` — 3 file test (11 test), chạy được ngay, **đỏ** cho tới khi bạn sửa:
    - `NotificationsRegistrationTests.cs` (bước 1–2): `AddNotifications` với `Http` / `Grpc` / `grpc` / `Bus` / `Kafka`.
    - `NotificationClientContractTests.cs` (bước 3): contract test cho cả `NotificationClient` và `GrpcNotificationClient`, kèm giả kênh gRPC (`CapturingCallInvoker`) — không cần server thật.
    - `HttpPaymentGatewayTests.cs` (bước 5): `HttpPaymentGateway` với 3 loại lỗi + pipeline resilience thật trỏ vào cổng không ai nghe.
  - `src/TicketHub.Api/Notifications/NotificationsRegistration.cs`: khung `AddNotifications` (đang `throw new NotImplementedException()`), danh sách `Transports`.
  - `src/TicketHub.Api/Notifications/Transports/`: `INotificationTransport` + 3 class `Http` / `Grpc` / `BusNotificationTransport` có sẵn `Name`, thân `Register` để trống.
  - `IPaymentGateway.cs`: class `PaymentGatewayUnavailableException`.
- **Bạn viết** (mỗi chỗ có `TODO (bước N)`):

| Bước | File | Viết gì |
|---|---|---|
| 1 | `Program.cs`, `NotificationsRegistration.cs` | chuyển khối Notification (dòng ~80–156) vào `AddNotifications`, `Program.cs` gọi một dòng |
| 2 | `Transports/*.cs`, `NotificationsRegistration.cs` | chia khối đó vào 3 `Register`; `AddNotifications` chọn theo tên, sai tên → `InvalidOperationException` |
| 3 | `notification.proto`, `GrpcNotificationClient.cs`, `NotificationsGrpcService.cs` (Notification), 2 hàm `Received…` trong test | thêm `total_nanos` / `unit_price_nanos`, tách / ghép phần lẻ |
| 4 | `Abstractions.cs`, `TicketTypeCreatedHandler.cs`, `BookingModule.cs` | tách `IInventoryStore`, handler dùng nó, đăng ký DI |
| 5 | `HttpPaymentGateway.cs`, `PaymentService.cs`, `DevEndpoints.cs`, `FakePaymentGateway.cs` (test) | gateway gói lỗi; 3 chỗ còn lại bắt / ném `PaymentGatewayUnavailableException`, bỏ `using Polly…` |

Lệnh chạy test của một class (xUnit v3 là chương trình chạy được, lọc bằng `-class`):

```powershell
dotnet run --project tests/TicketHub.Api.Tests -- -class "TicketHub.Api.Tests.Solid.NotificationsRegistrationTests"
```

**Bước 1 — SRP: `Program.cs` chỉ ghép module.** Đọc mục 2.I.

Trước khi sửa, chạy test bước 1–2 (đang đỏ vì `AddNotifications` chưa có thân) và đếm dòng:

```powershell
(Get-Content src/TicketHub.Api/Program.cs).Count
dotnet run --project tests/TicketHub.Api.Tests -- -class "TicketHub.Api.Tests.Solid.NotificationsRegistrationTests"
```

Sửa: cắt nguyên khối từ `var notificationOptions = …` tới hết `else { …OrderConfirmedHandler… }` trong `Program.cs`, dán vào `AddNotifications` (đổi `builder.Services` → `services`, `builder.Configuration` → `configuration`), `Program.cs` thay bằng `builder.Services.AddNotifications(builder.Configuration);`. **Chưa** sửa logic `if`. Rồi chạy lại hai lệnh trên.

> **Đoán 1:** (a) `Program.cs` còn khoảng bao nhiêu dòng? (b) Sau khi chuyển nguyên khối, 5 test của `NotificationsRegistrationTests` — test nào xanh, test nào đỏ? Với `Transport = "grpc"` (chữ thường) app chọn client nào, `"Kafka"` thì sao?

<details>
<summary>Đã thử (lab)</summary>

- Trước khi chuyển (khung đang `NotImplementedException`): 5/5 đỏ.
- `Program.cs`: **294 → 216 dòng** (xóa thêm 5 `using` không còn dùng: `Confluent.Kafka`, `MassTransit`, `TicketHub.Api.Kafka`, `TicketHub.Notification.Grpc`, `TicketHub.Booking.Contracts`).
- Chuyển nguyên khối, giữ `Notifications.NotificationsClient` như trong `Program.cs` → **không build được**: `error CS0234: The type or namespace name 'NotificationsClient' does not exist in the namespace 'TicketHub.Api.Notifications'` — xem bẫy 4.I, dùng bí danh `NotificationsGrpc` (đã khai sẵn trong file khung).
- Test: **3/5 xanh** (`Http`, `Grpc`, `Bus`). Đỏ:
  - `grpc` → `Expected: GrpcNotificationClient` · `Actual: NotificationClient` — chữ thường rơi vào `else`, **chạy HTTP mà không báo gì**.
  - `Kafka` → `Assert.Throws() Failure: No exception was thrown` — tên không tồn tại cũng thành HTTP.
- Hai test đỏ này là **hành vi cũ** (refactor bước 1 không đổi hành vi) — bước 2 mới sửa.
</details>

- **Code (lần 1, Claude kiểm):** chuyển khối đúng và đủ: `services` / `configuration`, dùng bí danh `NotificationsGrpc` nên không gặp CS0234. `Program.cs` còn một dòng `builder.Services.AddNotifications(builder.Configuration);`, đã bỏ 4 `using` thừa (`Confluent.Kafka`, `System.Diagnostics`, `TicketHub.Api.Kafka`, `TicketHub.Booking.Contracts`). `using MassTransit` còn sót nhưng vô hại. `Program.cs` **294 → 216 dòng** (diff `+1 −79`), build `0 Error(s)`. **Sai một chỗ:** cuối `AddNotifications` còn `throw new NotImplementedException();` của khung. Khối đã đăng ký xong nhưng method luôn ném lỗi, nên Claude chạy test được **0/5** (cả 5 đều `System.NotImplementedException`, `Unknown_transport…` cũng đỏ vì `Actual: NotImplementedException`, không phải `InvalidOperationException`). Chạy app cũng dừng ngay lúc khởi động. Phải thay bằng `return services;`. Comment "Băm key giống client Java…" bị format đẩy lệch sang phải (sau `EnableIdempotence = true,`), không ảnh hưởng gì.
- **Bạn đoán:** giảm hơn 70 dòng; test 3/5 xanh, đỏ phần `grpc` và `Kafka`.
- **Nhận xét:** đúng cả hai, và khớp lab: giảm 78 dòng; đỏ đúng `grpc` (chữ thường rơi vào `else` → `NotificationClient`) và `Kafka` (không ném lỗi). Ý quan trọng: hai test đỏ này là **hành vi cũ**. Refactor SRP chỉ chuyển chỗ code, không được đổi hành vi, nên "đỏ đúng như trước" mới là kết quả đúng của bước 1. Lưu ý: con số 3/5 chỉ ra được sau khi bỏ dòng `throw` thừa.
- **Code (lần 2, Claude kiểm):** đã thay `throw` bằng `return services;`. Đúng.
- **Bạn chạy:** `NotificationsRegistrationTests` (Test Explorer): 5 test, **3 Passed / 2 Failed**, 274 ms. Khớp Đoán 1 và lab.

**Bước 2 — OCP: mỗi transport một class, tên sai thì dừng.** Đọc mục 2.J.

Chia khối vừa chuyển vào 3 `Register` (mỗi transport tự đăng ký cả handler `OrderConfirmed` của nó: Http / Grpc → `OrderConfirmedHandler`, Bus → `OrderConfirmedBusHandler`). `AddNotifications` tìm transport theo tên (**không phân biệt hoa thường**), không có → `InvalidOperationException` có liệt kê các tên hợp lệ.

```powershell
dotnet run --project tests/TicketHub.Api.Tests -- -class "TicketHub.Api.Tests.Solid.NotificationsRegistrationTests"
# thử khởi động app với tên sai (app dừng trước khi mở cổng, không đụng stack compose)
$env:Notification__Transport = "grpcc"
dotnet run --project src/TicketHub.Api
Remove-Item Env:Notification__Transport
```

> **Đoán 2:** (a) Sau bước này, muốn thêm transport thứ tư (ví dụ gửi thẳng vào Kafka) thì phải sửa / thêm những file nào? (b) Khởi động với `grpcc` in ra gì, và **trước** bước 2 thì chuyện gì xảy ra? (c) Ở chế độ `Bus`, `INotificationClient` còn được đăng ký không — trước và sau bước 2?

<details>
<summary>Đã thử (lab)</summary>

- Test: **5/5 xanh**.
- `grpcc`: app dừng ngay, không mở cổng:

```text
[FTL] Application terminated unexpectedly
System.InvalidOperationException: Notification:Transport 'grpcc' is not supported. Use one of: Http, Grpc, Bus
   at TicketHub.Api.Notifications.NotificationsRegistration.AddNotifications(...) NotificationsRegistration.cs:line 22
```

  Trước bước 2: app chạy bình thường với HTTP client — chỉ phát hiện khi có người hỏi "sao Notification gRPC không nhận được gì".
- Thêm transport mới: **thêm 1 class** `XxxNotificationTransport` + **1 dòng** trong mảng `Transports`. Ba class cũ, `Program.cs`, test cũ không đổi.
- `Bus`: trước bước 2 có đăng ký `INotificationClient` (`NotificationClient` — HTTP, thừa, vì `if` thứ nhất rơi vào `else`); sau bước 2 **không** đăng ký. Xem bẫy 4.K.
</details>

- **Code (lần 1, Claude kiểm, mới làm dở):** build `0 Error(s)`, nhưng các transport **chưa được dùng**, nên test vẫn 3/5 như bước 1.
  - `AddNotifications` vẫn nguyên chuỗi `if / else`: chưa tìm theo `Name`, chưa ném lỗi khi tên không khớp.
  - `GrpcNotificationTransport`: `AddGrpcClient<…>(options => options.Address = options.Address)`. Tham số lambda `options` **che** tham số `options` (NotificationOptions) của `Register`. C# 8+ cho phép che tên trong lambda, nên không lỗi, không cảnh báo. Kết quả là gán `Address` của chính `GrpcClientFactoryOptions` cho nó → địa chỉ `null`. Phải đặt tên khác: `grpc => grpc.Address = options.GrpcUrl`.
  - `HttpNotificationTransport`: cũng che tên ở `AddStandardResilienceHandler(options => …)`. Code vẫn chạy đúng, vì `client.BaseAddress = options.BaseUrl` nằm ngoài lambda đó, nhưng rất dễ nhầm → đổi thành `resilience`.
  - Http và Grpc **thiếu** `AddScoped<IIntegrationEventHandler<OrderConfirmed>, OrderConfirmedHandler>()`. Thiếu dòng này thì đơn xác nhận không xếp job gửi email; test `Http` / `Grpc` vẫn xanh vì không kiểm handler. Hai file cũng đã xóa `using TicketHub.Booking.Contracts` và `TicketHub.SharedKernel` — thêm handler thì cần lại.
  - `BusNotificationTransport.Register` còn trống.
- **Code (lần 2, Claude kiểm):** **đúng**, build `0 Error(s)`, test **5/5**.
  - `AddNotifications` tìm transport bằng `SingleOrDefault` + `OrdinalIgnoreCase`, không có thì ném lỗi kèm danh sách tên; đã bỏ các `using` thừa.
  - Grpc dùng `grpc => grpc.Address = options.GrpcUrl`. Http / Grpc đã có `OrderConfirmedHandler`, Bus chuyển đủ Kafka + MassTransit + `OrderConfirmedBusHandler`.
  - Còn hai điểm nhỏ, không ảnh hưởng chạy. (1) Ở Http, bạn đổi tên **nhầm lambda**: `AddHttpClient(resilience => resilience.BaseAddress = …)` — tham số này là `HttpClient`, nên đặt `client`. Lambda resilience vẫn là `options` và vẫn che `NotificationOptions`. (2) `NotificationsRegistration.cs` còn sót comment về bí danh gRPC trong khi `using` bí danh đã xóa → nên xóa comment.
  - **Claude sửa theo yêu cầu:** lambda của `AddHttpClient` đổi thành `client`, lambda resilience đổi thành `resilience` (hết che tên `options`); xóa comment thừa. Build 0 lỗi, test vẫn 5/5.
  - Claude chạy app với `grpcc`: `[FTL] Application terminated unexpectedly` · `System.InvalidOperationException: Unsupported notification transport 'grpcc'. Available transports: Http, Grpc, Bus` (`NotificationsRegistration.cs:line 28`), dừng trước khi mở cổng.
- **Bạn đoán:** (a) thêm 1 class `XxxNotificationTransport` + 1 dòng trong mảng `Transports`; (c) `Bus` trước bước 2 có đăng ký `INotificationClient`, sau bước 2 không. (b) (trả lời sau) app dừng ngay, không mở cổng, in "grpcc is not supported".
- **Nhận xét:** (a) đúng. Ba class cũ, `Program.cs` và test cũ không phải đụng tới. Dòng trong mảng vẫn là "sửa", nhưng nó nằm ở composition root, không chạm logic của transport khác — OCP thực tế không bao giờ tuyệt đối. (c) đúng. Trước bước 2, `Bus` đăng ký `NotificationClient` (HTTP) **thừa**, vì `if` thứ nhất rơi vào `else`. Hai `if` độc lập nên mỗi transport mới phải kiểm cả hai nhánh. Sau bước 2 thì mất hẳn đăng ký đó → xem bẫy 4.K (job `NotificationJob` cũ còn trong Hangfire). (b) đúng phần **sau** bước 2 (khớp lần Claude chạy). Thiếu vế **trước** bước 2: app khởi động **bình thường**. `"grpcc"` rơi vào `else` → đăng ký HTTP client + job Hangfire → email đi qua REST, không lỗi, không log gì. Chỉ phát hiện khi có người hỏi vì sao service gRPC không nhận được request. Đó chính là giá trị của fail fast: lỗi cấu hình hiện ra lúc deploy, không phải lúc người dùng gặp.
- **Bạn chạy (Claude chạy):** `NotificationsRegistrationTests` **5/5**; app với `grpcc` dừng ngay: `Unsupported notification transport 'grpcc'. Available transports: Http, Grpc, Bus`. Khớp lab.

**Bước 3 — LSP: REST và gRPC phải gửi cùng số tiền.** Đọc mục 2.K.

Chạy contract test **trước khi sửa**:

```powershell
dotnet run --project tests/TicketHub.Api.Tests -- -class "TicketHub.Api.Tests.Solid.NotificationClientContractTests"
```

> **Đoán 3:** (a) Cài đặt nào đỏ, `Expected` / `Actual` là bao nhiêu (đơn: tổng `301_501.50`, đơn giá `150_750.75`)? (b) Lúc build, trình biên dịch có cảnh báo gì về `(long)email.Total` không? (c) Sửa bằng cách "gRPC ném lỗi nếu số tiền có phần lẻ" có được không?

Sửa:
- `notification.proto` (Notification sở hữu, TicketHub dùng chung file): thêm `int32 total_nanos = 6;` vào `OrderConfirmedMessage`, `int32 unit_price_nanos = 4;` vào `OrderConfirmedLine`. **Không** đổi kiểu / số của trường cũ.
- `GrpcNotificationClient`: `Total = phần nguyên`, `TotalNanos = phần lẻ × 1_000_000_000` (tương tự đơn giá). Gợi ý: `decimal.Truncate`.
- `NotificationsGrpcService` (Notification): ghép lại `units + nanos / 1_000_000_000m`.
- Test: 2 hàm `ReceivedTotal` / `ReceivedUnitPrice` ghép giống server.

```powershell
dotnet build src/Services/Notification/TicketHub.Notification.Api
dotnet run --project tests/TicketHub.Api.Tests -- -class "TicketHub.Api.Tests.Solid.NotificationClientContractTests"
```

<details>
<summary>Đã thử (lab)</summary>

- Trước khi sửa: `Http` **xanh**, `Grpc` **đỏ**:

```text
Every_client_delivers_exact_amounts(transport: "Grpc") [FAIL]
  Expected: 301501.50
  Actual:   301501
```

- Build Api: `0 Warning(s)` — ép `decimal` → `long` là **explicit cast**, C# coi như bạn đã chịu trách nhiệm, không cảnh báo mất dữ liệu.
- Sau khi sửa: **2/2 xanh**; build Notification `0 Error(s)`. Proto sinh thêm property `TotalNanos`, `UnitPriceNanos` (snake_case → PascalCase).
- Không chạy thử end-to-end (Notification thật + Mailpit) — contract test kiểm đúng chỗ đổi số; phía server chỉ là phép cộng.
</details>

- **Code (lần 1, Claude kiểm, mới làm dở):** trong proto, 2 dòng `int32 total_nanos = 6;` và `int32 unit_price_nanos = 4;` được đặt **ngoài** khối `message` (ngay trên dòng `message …`). Protobuf không có "trường cấp file" → build Notification **2 lỗi**: `Protos/notification.proto(19,1): error : Expected top-level statement (e.g. "message").` và `(28,1)` tương tự. Trường phải nằm **trong** `{ … }` của message tương ứng. `GrpcNotificationClient`, `NotificationsGrpcService` và 2 hàm `Received…` trong test chưa sửa.
- **Bạn đoán:** (a) cài đặt gRPC đỏ, `Expected: 301501.50`, `Actual: 301501`; (b) build không cảnh báo gì; (c) sửa bằng cách ném lỗi khi có phần lẻ thì **được**.
- **Nhận xét:** (a) và (b) đúng, khớp lab. (b): `(long)` là ép kiểu **tường minh** — compiler coi như bạn đã tự chịu trách nhiệm, nên không có warning (khác với gán ngầm `long x = someDecimal;` sẽ báo CS0266). (c) **sai**. Ném lỗi thì hết sai số tiền, nhưng `GrpcNotificationClient` lại **từ chối** đơn `301_501.50` mà `NotificationClient` (REST) nhận bình thường. Đổi `Transport` từ Http sang Grpc thì đơn trước gửi được email, giờ lại lỗi → vẫn **không thay thế được**. Đây là kiểu vi phạm LSP thứ hai: **siết tiền điều kiện** (cài đặt con đòi input chặt hơn hợp đồng). Contract test vẫn đỏ, chỉ đổi từ `Actual: 301501` thành một exception. Muốn luật "VND không có phần lẻ" thì đặt ở **nguồn** (validator giá vé) cho mọi đường gửi, không đặt ở một cài đặt (bẫy 4.M).
- **Claude sửa theo yêu cầu (lần 2):**
  - Proto: chuyển `total_nanos = 6` vào trong `OrderConfirmedMessage`, `unit_price_nanos = 4` vào trong `OrderConfirmedLine`. Xóa thêm một dòng thừa `total_nanos = 4;` (thiếu kiểu) trong `OrderConfirmedLine`.
  - `GrpcNotificationClient`: thêm `Units(x) = (long)decimal.Truncate(x)` và `Nanos(x) = (int)((x - decimal.Truncate(x)) * 1_000_000_000m)`, gán cho `Total` / `TotalNanos`, `UnitPrice` / `UnitPriceNanos`.
  - `NotificationsGrpcService`: `Amount(units, nanos) = units + nanos / 1_000_000_000m`.
  - Test: 2 hàm `Received…` ghép giống server.
  - Kết quả: build Notification + Api.Tests `0 Error(s)`; namespace `Solid`: **7/11 xanh** (bước 1–3 đủ, gồm contract test **2/2**). 4 đỏ còn lại là `HttpPaymentGatewayTests` của bước 5, đúng như chưa làm.
- **Bạn chạy (Claude chạy):** contract test **2/2** (Http và Grpc cùng nhận `301501.50` / `150750.75`). Khớp lab.

**Bước 4 — ISP: handler tồn kho chỉ thấy tồn kho.** Đọc mục 2.L.

Đo "giá" của interface béo: tạo tạm file `tests/TicketHub.Booking.Tests/Probe.cs`:

```csharp
namespace TicketHub.Booking.Tests;

public class InventoryOnlyFake : TicketHub.Booking.Application.IBookingStore
{
}
```

```powershell
dotnet build tests/TicketHub.Booking.Tests 2>&1 | Select-String "CS0535" | Sort-Object -Unique
```

Sửa `Abstractions.cs` (tách `IInventoryStore`, `IBookingStore : IInventoryStore`) và `TicketTypeCreatedHandler` (nhận `IInventoryStore`). **Chưa** sửa `BookingModule`. Đổi `Probe.cs` sang `: TicketHub.Booking.Application.IInventoryStore`, build lại, rồi **xóa `Probe.cs`** và chạy test API:

```powershell
Remove-Item tests/TicketHub.Booking.Tests/Probe.cs
dotnet run --project tests/TicketHub.Api.Tests
```

> **Đoán 4:** (a) Bản giả phải cài bao nhiêu method với `IBookingStore`, bao nhiêu với `IInventoryStore`? (b) Chưa đăng ký `IInventoryStore` trong DI: build có lỗi không? Test API ra sao — đỏ hết, đỏ vài test tạo hạng vé, hay xanh? (c) Đăng ký bằng `AddScoped<IInventoryStore, BookingStore>()` thay vì chuyển tiếp từ `IBookingStore` thì khác gì?

Rồi thêm vào `BookingModule`: `services.AddScoped<IInventoryStore>(sp => sp.GetRequiredService<IBookingStore>());` và chạy lại test API + `dotnet run --project tests/TicketHub.Booking.Tests`.

<details>
<summary>Đã thử (lab)</summary>

- `IBookingStore`: **6** lỗi `CS0535 'InventoryOnlyFake' does not implement interface member 'IBookingStore.…'` (cả `AddOrder`, `GetOrderAsync` dù handler không đụng tới đơn hàng). `IInventoryStore`: **4** (`AddInventory`, `GetInventoriesAsync`, `InventoryExistsAsync`, `SaveChangesAsync`).
- Chưa đăng ký DI: build **0 lỗi** (DI chỉ kiểm lúc chạy). Test API: **37 đỏ / 44** (lúc đo chưa có test bước 5) — **mọi** test dùng `TicketHubApiFactory` đỏ, không chỉ test tạo hạng vé:

```text
System.AggregateException: Some services are not able to be constructed (Error while validating the service descriptor
'ServiceType: TicketHub.SharedKernel.IIntegrationEventHandler`1[TicketHub.Events.Contracts.TicketTypeCreated] Lifetime: Scoped
ImplementationType: TicketHub.Booking.Application.TicketTypeCreatedHandler': Unable to resolve service for type
'TicketHub.Booking.Application.IInventoryStore' while attempting to activate '...TicketTypeCreatedHandler'.)
```

  `WebApplicationFactory` chạy môi trường **Development** → `ValidateOnBuild = true` → `builder.Build()` kiểm **mọi** đăng ký, thiếu một cái là app không dựng được. 7 test `Solid` (bước 1–3) không dựng app nên vẫn xanh.
- Sau khi đăng ký: test API xanh, Booking.Tests **14/14** (các test cũ dùng `IBookingStore` / `FakeBookingStore` không phải sửa gì — `IBookingStore` vẫn có đủ 6 method qua kế thừa).
</details>

- **Code (lần 1, Claude kiểm):**
  - Tách interface **đúng**: `IInventoryStore` có 4 method, `IBookingStore : IInventoryStore` còn `AddOrder`, `GetOrderAsync`. `TicketTypeCreatedHandler` nhận `IInventoryStore`. Build solution `0 Error(s)`; Booking.Tests **14/14** (test cũ dùng `IBookingStore` / `FakeBookingStore` không phải sửa).
  - Mất comment của `SaveChangesAsync` ("Một lần lưu = một transaction. TicketInventory có xmin → … DbUpdateConcurrencyException") — comment này giải thích lỗi 409 khi hai người giữ vé cùng lúc, nên giữ lại.
  - DI đăng ký `services.AddScoped<IInventoryStore, BookingStore>();` — chính phương án ở Đoán 4c: **chạy được** nhưng mỗi scope có **hai** `BookingStore`. Nên đổi thành chuyển tiếp `services.AddScoped<IInventoryStore>(sp => sp.GetRequiredService<IBookingStore>());` (bẫy 4.P).
  - Không làm bước đo `Probe.cs` (CS0535 6 → 4) và bước chạy test API **trước** khi đăng ký DI.
  - Test API: Claude **chưa chạy được** — Docker Desktop đang tắt, mọi test dùng Testcontainers đỏ vì `DockerUnavailableException: Failed to connect to Docker endpoint at 'npipe://./pipe/docker_engine'` (41/48 đỏ, không liên quan code). 7 test `Solid` bước 1–3 xanh; 4 test bước 5 đỏ như chưa làm.
  - **Claude sửa theo yêu cầu:** DI đổi sang chuyển tiếp `sp => sp.GetRequiredService<IBookingStore>()` (kèm comment); trả lại comment `SaveChangesAsync`. Build solution `0 Error(s)`, Booking.Tests 14/14.
- **Bạn đoán:** (a) 6 method; (b) có lỗi ở môi trường dev; (c) báo lỗi.
- **Nhận xét:**
  - (a) Đúng vế `IBookingStore` (6, khớp lab). Thiếu vế `IInventoryStore`: **4** (`InventoryExistsAsync`, `GetInventoriesAsync`, `AddInventory`, `SaveChangesAsync`). Hai method đơn hàng biến mất khỏi bản giả.
  - (b) Đúng hướng, cần nói rõ hai vế. **Build không lỗi** — compiler không biết gì về DI. Lỗi xảy ra **lúc chạy**: Development bật `ValidateOnBuild`, nên `builder.Build()` kiểm mọi đăng ký và app **không dựng được**. Kết quả: **mọi** test dùng `TicketHubApiFactory` đỏ (lab: 37/44), không chỉ test tạo hạng vé. Production tắt `ValidateOnBuild` → app vẫn khởi động, chỉ lỗi lần đầu cần `TicketTypeCreatedHandler` (bẫy 4.O).
  - (c) **Sai** — không báo lỗi. `AddScoped<IInventoryStore, BookingStore>()` hợp lệ, app chạy, test xanh. Khác biệt nằm ở số instance: mỗi scope có **hai** `BookingStore` (một cho `IBookingStore`, một cho `IInventoryStore`). TicketHub vẫn đúng vì cả hai dùng chung `BookingDbContext` scoped, `SaveChangesAsync` của cái nào cũng lưu hết. Nhưng nếu store có state riêng (cache, danh sách chờ lưu) thì hai bản lệch nhau mà không ai báo. Cách chuyển tiếp `sp => sp.GetRequiredService<IBookingStore>()` đảm bảo **một** instance (bẫy 4.P).
- **Bạn chạy (Claude chạy, Docker đã bật):** build `0 Error(s)`; Api.Tests **57/61** — mọi test dùng `TicketHubApiFactory` xanh (app dựng được, `TicketTypeCreatedHandler` resolve `IInventoryStore` qua chuyển tiếp); 4 đỏ là `HttpPaymentGatewayTests` của bước 5, đúng như chưa làm. Booking.Tests 14/14.

**Bước 5 — DIP: Polly là chi tiết của `HttpPaymentGateway`.** Đọc mục 2.M.

```powershell
Get-ChildItem src, tests -Recurse -Include *.cs | Select-String "using Polly" | Where-Object Path -notmatch "\\obj\\"
dotnet run --project tests/TicketHub.Api.Tests -- -class "TicketHub.Api.Tests.Solid.HttpPaymentGatewayTests"
```

> **Đoán 5:** (a) Trước khi sửa, có những file nào `using Polly`? File nào trong đó **không nên** biết Polly? (b) 4 test của `HttpPaymentGatewayTests` ra sao, và cổng thanh toán tắt hẳn (connection refused) thì `POST /api/orders/{id}/pay` trả mã gì? (c) Nếu chỉ sửa `PaymentService` + `FakePaymentGateway` mà quên `HttpPaymentGateway`, test API (`PaymentEndpointsTests`) có phát hiện không?

Sửa:
- `HttpPaymentGateway`: bọc `SendAsync` trong `try`; `catch (Exception ex) when (ex is TimeoutRejectedException or BrokenCircuitException or HttpRequestException)` → `throw new PaymentGatewayUnavailableException(…, ex)`.
- `PaymentService`: `catch (PaymentGatewayUnavailableException ex)`, xóa 2 `using Polly…`.
- `DevEndpoints`: thay 2 `catch` Polly bằng một `catch (PaymentGatewayUnavailableException)` → 503.
- `FakePaymentGateway.TimeOut`: ném `PaymentGatewayUnavailableException`, xóa `using Polly.Timeout`.

Chạy lại lệnh tìm `using Polly` và test.

<details>
<summary>Đã thử (lab)</summary>

- Trước khi sửa, `using Polly`: `PaymentModule.cs` (cấu hình pipeline — **đúng chỗ**), `PaymentService.cs` ×2, `DevEndpoints.cs` ×2, `FakePaymentGateway.cs` (test) — cộng `HttpPaymentGatewayTests.cs` ×2 (test mới, cần Polly để giả lỗi, không tính).
- `HttpPaymentGatewayTests`: **4/4 đỏ**, `Actual` lần lượt `TimeoutRejectedException`, `BrokenCircuitException`, `HttpRequestException`, và với pipeline thật trỏ vào `127.0.0.1:9`: **`HttpRequestException`** (sau 3 lần retry, ~10 giây).
- Cổng tắt hẳn → Claude cho `FakePaymentGateway` ném `HttpRequestException` (đúng thứ pipeline thật ném ra) rồi chạy `Pay_after_gateway_timeout_can_be_retried_and_succeed`: `HTTP POST /api/orders/…/pay responded 500` · `Expected: ServiceUnavailable` · `Actual: InternalServerError`. `PaymentService` chỉ bắt 2 exception Polly → lỗi kết nối thành 500.
- Sau khi sửa: 4/4 xanh. `using Polly` còn ở `PaymentModule.cs`, `HttpPaymentGateway.cs` (cả hai là chi tiết HTTP) và file test `HttpPaymentGatewayTests.cs`.
- (c) Không phát hiện: `PaymentEndpointsTests` dùng `FakePaymentGateway` — `HttpPaymentGateway` không chạy trong test API. Chỉ `HttpPaymentGatewayTests` (test **cài đặt thật**) bắt được. Xem bẫy 4.Q.
</details>

- **Code (Claude làm theo yêu cầu — "bạn hoàn thành nốt các phần của buổi này"):** `HttpPaymentGateway` bọc `SendAsync` trong `try`, gói `TimeoutRejectedException` / `BrokenCircuitException` / `HttpRequestException` thành `PaymentGatewayUnavailableException` (giữ InnerException); `PaymentService` bắt `PaymentGatewayUnavailableException`; `DevEndpoints` gộp 2 `catch` Polly thành một → 503 kèm `detail`; `FakePaymentGateway.TimeOut` ném `PaymentGatewayUnavailableException(…, new TimeoutException())`. Xóa `using Polly` ở 3 file.
- **Bạn đoán:** (bỏ qua — Claude làm thay). Đáp án: (a) `PaymentModule` (đúng chỗ), `PaymentService`, `DevEndpoints`, `FakePaymentGateway`; 3 file sau không nên biết Polly. (b) 4/4 đỏ; cổng tắt hẳn → **500** thay vì 503. (c) Không — test API dùng `FakePaymentGateway`.
- **Nhận xét:** một mẹo khi đổi loại exception: sau khi sửa, `Select-String "BrokenCircuitException|TimeoutRejectedException"` chỉ còn ra `HttpPaymentGateway` và file test của nó → không còn `catch` chết nào (bẫy 4.R).
- **Bạn chạy (Claude chạy):** `using Polly` còn ở `PaymentModule.cs`, `HttpPaymentGateway.cs`, `HttpPaymentGatewayTests.cs` — khớp lab. Build `0 Error(s)`; `HttpPaymentGatewayTests` **4/4 xanh**.

**Bước 6 — Toàn bộ test + nhìn lại diff.**

```powershell
dotnet build TicketHub.slnx
dotnet run --project tests/TicketHub.Api.Tests
dotnet run --project tests/TicketHub.Booking.Tests
dotnet run --project tests/TicketHub.ArchitectureTests
git diff --stat
```

> **Đoán 6:** Tổng bao nhiêu test (trước buổi này 68)? Có test cũ nào phải sửa không, và vì sao?

<details>
<summary>Đã thử (lab)</summary>

- Build solution `0 Warning(s)` `0 Error(s)`.
- Api.Tests **61/61** (50 cũ + 11 mới), ArchitectureTests **4/4**, Booking.Tests **14/14** → **79** test xanh.
- Test cũ phải sửa: **chỉ `FakePaymentGateway`** (bước 5) — vì nó là một **cài đặt** của `IPaymentGateway`, hợp đồng của abstraction đổi thì mọi cài đặt đổi theo. Không test nào khác phải đụng: hành vi bên ngoài (HTTP API) giữ nguyên.
</details>

- **Bạn chạy (Claude chạy):** build `0 Error(s)`; Api.Tests **61/61**, ArchitectureTests **4/4**, Booking.Tests **14/14** → **79/79** xanh, khớp lab. `git diff --stat`: 12 file sửa, `60 insertions(+), 108 deletions(-)` (Program.cs `-80`), cộng file mới `NotificationsRegistration.cs`, thư mục `Notifications/Transports/` và `tests/…/Solid/`.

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

### I. Chuyển code sang namespace khác → tên bị hiểu khác

Trong `Program.cs` (không có namespace), `Notifications.NotificationsClient` là service gRPC. Dán vào file có `namespace TicketHub.Api.Notifications` → `Notifications` thành **namespace** → `CS0234 … does not exist in the namespace 'TicketHub.Api.Notifications'` (đã đo). Dùng bí danh `using NotificationsGrpc = TicketHub.Notification.Grpc.Notifications;` (như `GrpcNotificationClient` đã làm từ #63).

### J. So sánh chuỗi cấu hình phân biệt hoa thường, không có nhánh "không hợp lệ"

`Transport == "Grpc"` + `else` → `"grpc"`, `"Grpcc"`, `"Kafka"` đều thành HTTP, app vẫn khởi động (đã đo). Cấu hình phải **fail fast**: không khớp → dừng lúc khởi động với thông báo liệt kê giá trị hợp lệ. (Cách khác: `enum` + `ValidateOnStart`.)

### K. Refactor "không đổi hành vi" nhưng vẫn đổi một chút

Bước 2 bỏ đăng ký `INotificationClient` ở chế độ `Bus` (trước đó thừa). Nếu DB Hangfire còn job `NotificationJob` cũ (xếp lúc chạy `Http`) rồi app chạy `Bus`, job đó sẽ không resolve được `INotificationClient` và lỗi — *suy ra từ code, chưa đo*. Refactor nào cũng nên ghi rõ thay đổi hành vi nào là cố ý.

### L. Ép kiểu số làm mất dữ liệu mà không cảnh báo

`(long)decimal`, `(int)long`, `(float)double` — explicit cast nên **không có warning** (đã đo: `0 Warning(s)`). Chỗ nào ép kiểu tiền, hỏi: giá trị nguồn có phần lẻ / vượt giới hạn được không?

### M. Sửa LSP bằng cách ném lỗi

`if (amount % 1 != 0) throw …` trong `GrpcNotificationClient` → hết sai số tiền, nhưng gRPC **từ chối** đơn mà REST nhận → siết tiền điều kiện, vẫn **không thay thế được**. Muốn giới hạn "VND không có phần lẻ" thì đặt luật ở **nguồn** (validator giá vé) cho mọi đường, không ở một cài đặt.

### N. Đổi hợp đồng protobuf không tương thích

Đổi `int64 total = 4` thành `string total = 4`, hay dùng lại số trường cũ cho trường khác → client / server khác phiên bản **đọc sai bit** mà không lỗi. Luôn thêm **trường mới, số mới**; trường mới vắng mặt = giá trị mặc định (0) → hành vi cũ.

### O. Tách interface mà quên đăng ký DI

Build xanh, lỗi chỉ hiện lúc chạy. Development (`ValidateOnBuild`) → app không dựng được, 37 test API đỏ (đã đo). Production tắt `ValidateOnBuild` → app **vẫn khởi động**, chỉ lỗi khi lần đầu cần `TicketTypeCreatedHandler` (tạo hạng vé) — *suy ra từ code, chưa đo*.

### P. Đăng ký interface tách ra như một service độc lập

`AddScoped<IInventoryStore, BookingStore>()` → mỗi scope có **hai** `BookingStore`. Ở TicketHub vẫn chạy vì cả hai dùng chung `BookingDbContext` (scoped), nhưng nếu store có state riêng (cache, danh sách chờ lưu) thì `SaveChangesAsync` của cái này không lưu thứ của cái kia. Chuyển tiếp: `AddScoped<IInventoryStore>(sp => sp.GetRequiredService<IBookingStore>())`.

### Q. Bản giả xanh, bản thật sai

Test tích hợp thay `IPaymentGateway` bằng `FakePaymentGateway` → không bao giờ chạy `HttpPaymentGateway`. Mỗi cài đặt thật có logic riêng (gói lỗi, đổi kiểu) cần **test riêng cho chính nó** (bước 5 `HttpPaymentGatewayTests`, bước 3 contract test).

### R. Đổi abstraction nhưng còn chỗ bắt exception cũ

Sau khi gateway gói lỗi, `catch (BrokenCircuitException)` ở `DevEndpoints` **không bao giờ chạy** nữa → endpoint dev trả 500 — compiler không báo vì bắt exception nào cũng hợp lệ. Trước khi đổi loại exception, tìm **mọi** chỗ bắt nó (`Select-String "BrokenCircuitException"`). *Suy ra từ code, chưa đo.*

### S. SOLID quá tay

Interface cho class chỉ có một cài đặt và không cần thay trong test, strategy cho hai nhánh `if` ổn định, tách mỗi method một interface, class 5 dòng gọi class 5 dòng. Dấu hiệu: thêm một tính năng phải sửa **nhiều** file hơn trước. Payment / Notification của TicketHub cố ý là **một project** (mục 2.G) — SOLID áp ở mức class, không bắt mọi module đủ 4 tầng.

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

**Câu hỏi 4: SRP nói "một lý do để thay đổi". Vì sao "class nhỏ, làm một việc" chưa chắc đã đúng SRP — và vì sao `Program.cs` được phép biết mọi module mà vẫn có thể vi phạm SRP?**

- **Trả lời** *(Claude viết theo yêu cầu)*: SRP đo bằng **lý do thay đổi** (ai / nhu cầu nào bắt sửa), không đo bằng kích thước. Class nhỏ vẫn có thể trộn hai lý do (vd. 10 dòng vừa tính giá vừa định dạng email), còn một class lớn chỉ phục vụ một nhu cầu thì vẫn đúng SRP. `Program.cs` là **composition root**: biết mọi module là đúng việc của nó (lý do thay đổi duy nhất: "cách lắp app"). Nó vi phạm khi chứa luôn **chi tiết** của từng module — trước buổi này ~75 dòng cấu hình Notification / MassTransit / Kafka nằm trong đó, nên đổi transport thông báo cũng phải sửa `Program.cs`. Sau bước 1 chỉ còn một dòng `AddNotifications(...)`.

**Câu hỏi 5: Vì sao contract test (một bộ test chạy cho mọi cài đặt) là cách tự nhiên để bắt vi phạm LSP? Cho một ví dụ LSP khác trong .NET (gợi ý: `ReadOnlyCollection<T>` cài `ICollection<T>`, `Stream.CanSeek`).**

- **Trả lời** *(Claude viết theo yêu cầu)*: LSP là lời hứa "mọi cài đặt cư xử như nhau với cùng hợp đồng". Contract test viết hợp đồng thành test rồi chạy **cùng một bộ** cho mọi cài đặt → cài đặt nào lệch là đỏ ngay (bước 3: REST giữ 301501.50, gRPC ra 301501). Test riêng từng cài đặt thì mỗi test tự đặt kỳ vọng, nên lệch nhau vẫn xanh. Ví dụ .NET: `ReadOnlyCollection<T>` cài `ICollection<T>` nhưng `Add` ném `NotSupportedException` — code nhận `ICollection<T>` rồi gọi `Add` sẽ vỡ (BCL chữa bằng cờ `IsReadOnly`); `Stream.Seek` / `Length` ném với `NetworkStream`, phải hỏi `CanSeek` trước — hợp đồng bị nới bằng cờ thay vì tách interface.

**Câu hỏi 6: DIP khác DI thế nào? `PaymentService` nhận `IPaymentGateway` qua constructor — vì sao vẫn vi phạm DIP trước buổi này?**

- **Trả lời** *(Claude viết theo yêu cầu)*: **DI** là kỹ thuật (đưa phụ thuộc từ ngoài vào, qua constructor). **DIP** là nguyên tắc thiết kế: module cấp cao và cấp thấp cùng phụ thuộc vào **abstraction**, và abstraction không được lộ chi tiết của cấp thấp. `PaymentService` nhận `IPaymentGateway` qua DI nhưng lại `catch` `TimeoutRejectedException` / `BrokenCircuitException` của Polly — tức là vẫn phụ thuộc vào **chi tiết** của cài đặt HTTP. Hệ quả đo được: lỗi kết nối (`HttpRequestException`) lọt qua thành 500, và bản giả trong test cũng phải ném exception Polly. Sau bước 5, abstraction tự có `PaymentGatewayUnavailableException`; Polly chỉ còn ở `PaymentModule` + `HttpPaymentGateway`.

---

## 6. Các buổi trong mục

- [x] **Buổi 79:** Clean Architecture và Onion Architecture *(mục 2.A–G, 3.A, 4.A–H)*
- [x] **Buổi 80:** Refactor project theo tầng rõ ràng hơn, SOLID với ví dụ thật trên TicketHub *(mục 1, 2.H–N, 3.B, 4.I–S, câu hỏi 4–6)*
