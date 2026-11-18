# Nháp buổi 55: Thiết kế tách service — bounded context, database per service, ranh giới dữ liệu

> Kế hoạch TECH: buổi #55 (⭐ 🔴 Bắt buộc) · Kết quả cần có: **Sơ đồ các service của project: mỗi service sở hữu dữ liệu nào và vì sao**.
>
> Làm **trên TicketHub**: đọc ranh giới hiện có (`docs/design.md`, các `*.Contracts`, schema), viết **architecture test** để build tự chặn việc vượt ranh giới (`tests/TicketHub.ArchitectureTests`), rồi vẽ sơ đồ service + dữ liệu. Kết quả "đã thử" chạy trên bản nháp TicketHub.

---

## 1. Mục tiêu (→ README mục 1)

- Hiểu **bounded context** và **ubiquitous language** (DDD cơ bản): cùng một từ, mỗi ngữ cảnh một nghĩa → mỗi ngữ cảnh một model riêng.
- Biết cách tìm ranh giới service: theo năng lực nghiệp vụ, theo dữ liệu **phải nhất quán cùng nhau**, theo mức "nói chuyện" giữa các phần.
- Hiểu **database per service**: các mức (bảng riêng, schema riêng, database riêng), và các cách lấy dữ liệu của service khác (gọi API, bản sao qua event, ghép ở gateway).
- Biến luật ranh giới thành **test tự động** (architecture test).
- Vẽ được sơ đồ service của TicketHub: ai sở hữu dữ liệu nào, vì sao.

---

## 2. Bản chất (→ README mục 2.H–M)

### H. Bounded context và ubiquitous language

- **Ubiquitous language** (ngôn ngữ chung): team và chuyên gia nghiệp vụ dùng **cùng một bộ từ**, và code đặt tên đúng theo từ đó (`Order.Confirm`, `TicketInventory.Reserve`, không phải `UpdateStatus(2)`).
- **Bounded context** (ngữ cảnh có ranh giới): vùng mà trong đó một từ có **đúng một nghĩa** và một model. Sang ngữ cảnh khác, cùng từ đó có thể nghĩa khác → model khác.
- Lỗi hay gặp: một class `TicketType` / `User` "dùng chung cho cả hệ thống" phình ra đủ field cho mọi nơi, mọi module sửa nó → gắn chặt nhau.

Cùng một từ trong TicketHub:

| Từ | Events | Booking | Payment / khác |
|---|---|---|---|
| **Hạng vé** | `TicketType`: tên, giá, **số lượng phát hành** — thứ ban tổ chức định nghĩa | `TicketInventory`: `Reserved`, `Sold`, `Available`, `xmin` — thứ bị tranh khi bán; `OrderItem`: **bản sao** tên + giá lúc đặt | — |
| **Người dùng** | `Organizer` (`identity_sub`, `display_name`) — vai trò **của app** | `customer_id` (sub) + `customer_email` (bản sao lúc đặt) | Identity: tài khoản, mật khẩu, đăng nhập |
| **Đơn hàng** | — | `Order` đủ vòng đời: Pending → Confirmed / Expired / PaymentFailed / Cancelled | `Payment` chỉ biết `orderId` + `amount` + idempotency key |

Mỗi ngữ cảnh chỉ giữ **phần nó cần**, nối với nhau bằng **id** (không khóa ngoại chéo).

### I. Quan hệ giữa các context (context map — mức cơ bản)

- **Upstream / downstream**: Events là **upstream** của Booking (Booking cần dữ liệu Events, Events không biết Booking tồn tại). Payment phát kết quả, Booking nghe.
- **Published language** (hợp đồng công bố): thứ upstream cam kết giữ ổn định — trong TicketHub là project `*.Contracts`: `IEventsModule`, `BookableTicketType`, `TicketTypeCreated`, `PaymentSucceeded`.
- **Anti-corruption layer** (lớp chống "nhiễm"): downstream **dịch** dữ liệu upstream sang model của mình thay vì dùng thẳng — `TicketTypeCreatedHandler` nhận event rồi tạo `TicketInventory` của Booking; `OrderItem` chép tên / giá thay vì giữ tham chiếu tới `TicketType` của Events.
- **Shared kernel**: phần **cả hai cùng sở hữu** — `TicketHub.SharedKernel` (`DomainException`, `IIntegrationEvent`). Phải giữ **rất nhỏ**: đổi nó là đổi mọi module; khi tách service thành gói NuGet có version (hoặc mỗi service tự có bản riêng).

### J. Tìm ranh giới service

| Câu hỏi | TicketHub |
|---|---|
| **Năng lực nghiệp vụ** nào? | Quản lý sự kiện, bán vé, thanh toán, thông báo |
| Dữ liệu nào **phải đúng cùng lúc** trong một transaction? → cùng một service | Giữ vé = kiểm số còn + trừ số còn + tạo đơn → **tồn kho và đơn cùng ở Booking** |
| Cái gì **thay đổi cùng nhau**? | Đổi luật giữ vé (10 phút, tối đa 4 vé) chỉ đụng Booking |
| Hai phần **nói chuyện** nhiều cỡ nào? | Booking ↔ Events gọi mỗi lần giữ vé → tách sau cùng; Notification chỉ nhận event → tách đầu tiên (#62) |
| **Team** nào sở hữu? | (dự án một người — dùng các câu trên) |

- **Aggregate** = ranh giới nhất quán **nhỏ nhất**: `Order` + `OrderItem` luôn lưu cùng nhau; `TicketInventory` có `xmin`. Một transaction nên chỉ sửa **một** aggregate (giữ vé là ngoại lệ có chủ đích: đơn + tồn kho cùng service, cùng DB).
- Ranh giới **service** ≥ ranh giới aggregate: không bao giờ chia một aggregate cho hai service.

**Quyết định của TicketHub: ai giữ số vé còn?** Số lượng phát hành là của Events (ban tổ chức quyết định), nhưng **đếm vé đang giữ / đã bán là nghiệp vụ bán vé** → `TicketInventory` thuộc Booking. Nhờ vậy giữ vé nằm trọn trong một service, chống bán quá bằng `xmin` trong **một** transaction. Nếu tồn kho ở Events: giữ vé phải sửa dữ liệu ở **hai** service → không còn transaction chung → bán quá hoặc phải saga cho từng lần giữ vé.

### K. Database per service

**Nghĩa**: dữ liệu của service là **riêng tư** — service khác **không đọc / ghi thẳng**, chỉ qua API hoặc event của chủ sở hữu. Không phải bắt buộc mỗi service một máy chủ DB.

| Mức | Cách | Cô lập |
|---|---|---|
| Bảng riêng trong DB chung | Quy ước "không đụng bảng người khác" | Yếu — dễ lỡ tay `JOIN` |
| **Schema riêng** trong DB chung | `events.*`, `booking.*`, `payment.*`; mỗi DbContext một schema; (production: mỗi service một user DB chỉ có quyền trên schema của mình) | Vừa — **TicketHub hiện tại** |
| Database riêng (cùng máy chủ) | `tickethub_events`, `tickethub_booking` | Tốt |
| Máy chủ DB riêng | Mỗi service một PostgreSQL (có thể khác loại DB) | Mạnh nhất, đắt nhất |

TicketHub đã giữ đúng luật ở mức schema (đã kiểm): khóa ngoại chỉ **trong cùng schema** (`order_items → orders` ở `booking`, `ticket_types → events` ở `events`); module chỉ tham chiếu `*.Contracts` của nhau.

**Lợi**: đổi schema của mình không làm hỏng ai; scale / backup / chọn loại DB riêng; một DB chết không kéo tất cả. **Giá**: không `JOIN` / transaction chéo service; dữ liệu trùng lặp có chủ đích; báo cáo tổng hợp phải ghép từ nhiều nơi.

### L. Lấy dữ liệu của service khác

| Cách | TicketHub | Đánh đổi |
|---|---|---|
| **Gọi API** của chủ sở hữu (đồng bộ) | `HoldAsync` → `IEventsModule.GetTicketTypesForBookingAsync` | Luôn mới; nhưng phụ thuộc lúc chạy (service kia chết → mình hỏng theo), thêm độ trễ |
| **Bản sao qua event** (local read model) | `TicketTypeCreated` → Booking tạo `TicketInventory` | Không phụ thuộc lúc chạy, nhanh; nhưng **cũ một chút** (eventual), phải xử lý event đến trễ / lặp |
| **Snapshot** (chụp lại lúc xảy ra) | `OrderItem` chép tên + giá; `Order.CustomerEmail` | Đúng theo nghĩa nghiệp vụ: đơn cũ **phải** giữ giá cũ — không cần cập nhật |
| **Ghép ở gateway / BFF** (API composition) | Trang sự kiện: thông tin từ Events + số vé còn từ Booking | Client gọi một lần; gateway gọi song song nhiều service |

Phân biệt **bản sao** (phải cập nhật theo nguồn) và **snapshot** (cố ý không cập nhật — sự thật lịch sử).

### M. Giữ ranh giới bằng test — architecture test

Luật "chỉ qua Contracts, không đọc dữ liệu của nhau" chỉ là lời hứa trong tài liệu → ngày nào đó ai đó thêm một `ProjectReference` "cho nhanh". **Architecture test** biến luật thành test đỏ / xanh:

```csharp
// Assembly nào của Booking dùng tới module khác ngoài *.Contracts?
assembly.GetReferencedAssemblies()
    .Where(n => n.Name!.StartsWith("TicketHub.") && !n.Name.StartsWith("TicketHub.Booking")
             && !n.Name.EndsWith(".Contracts") && n.Name != "TicketHub.SharedKernel");

// DbContext chỉ map bảng trong schema của mình (dựng model EF, không cần DB thật)
new BookingDbContext(new DbContextOptionsBuilder<BookingDbContext>().UseNpgsql("Host=unused").Options)
    .Model.GetEntityTypes().Select(e => e.GetSchema());   // → chỉ "booking"
```

- `GetReferencedAssemblies()` chỉ liệt kê assembly **thực sự được dùng** trong code đã biên dịch — `ProjectReference` thừa mà không dùng thì không hiện (đã thử).
- Thư viện có sẵn: NetArchTest, ArchUnitNET (luật theo namespace, kiểu, tên); tự viết bằng reflection như trên là đủ cho luật đơn giản.

---

## 3. Thực hành (→ README mục 3.C–D)

### C. Architecture test — TicketHub

**Đã làm sẵn:** project `tests/TicketHub.ArchitectureTests` (xunit.v3, tham chiếu `TicketHub.Api` → thấy mọi assembly `TicketHub.*`), thêm vào `TicketHub.slnx`:
- Helper: `AllAssemblies` (nạp mọi assembly TicketHub), `ModuleAssemblies("Booking")`, `ForbiddenReferences(assembly, module)`, `SchemaOf<TContext>(...)`.
- **Test mẫu**: `Booking_uses_other_modules_only_through_contracts`.

**Bạn viết** (`TODO buổi #55`):
1. `Events_does_not_depend_on_any_other_module` — Events là upstream: không biết Booking / Payment, kể cả Contracts của họ.
2. `Payment_uses_other_modules_only_through_contracts`
3. `Each_DbContext_maps_only_its_own_schema`

Chạy: `dotnet test tests/TicketHub.ArchitectureTests` (không cần Docker).

### D. Sơ đồ service và dữ liệu — kết quả của buổi

Vẽ bằng Mermaid (`flowchart LR`) — mỗi service một khối ghi **dữ liệu nó sở hữu**, mũi tên ghi **cách** nói chuyện (đồng bộ / event). Có: Identity, Events, Booking, Payment, Notification, Gateway. Rồi trả lời ngắn cho mỗi service: **vì sao** dữ liệu đó thuộc nó.

Gợi ý khung:

```mermaid
flowchart LR
    GW["Gateway"] --> EV["Events: ..."]
    BK["Booking: ..."] -- "đồng bộ: ..." --> EV
    EV -. "event: ..." .-> BK
```

**Đoán trước khi chạy / trả lời:**
1. Chưa viết gì, chạy `dotnet test tests/TicketHub.ArchitectureTests` → `total / succeeded / skipped`?
2. Thêm `<ProjectReference>` từ `Booking.Application` sang `Events.Domain` nhưng **không dùng** kiểu nào của nó → test mẫu đỏ hay xanh? Vì sao?
3. Thêm một dòng trong `Booking.Application` dùng thật `typeof(TicketHub.Events.Domain.Events.Event)` → test nào đỏ, báo gì?
4. Trong `BookingDbContext` thêm `modelBuilder.Entity<Event>().ToTable("events", "events")` ("cho Booking đọc thẳng bảng sự kiện") → những test nào đỏ?
5. Khách giữ 2 vé VIP giá 500.000; sau đó ban tổ chức đổi giá VIP thành 700.000 (giả sử cho sửa). Đơn của khách hiển thị giá nào? Đó là bản sao hay snapshot?
6. Ban tổ chức **hủy** sự kiện đang có 2 đơn Pending. Hiện tại TicketHub làm gì với 2 đơn đó? Nên làm gì, ai phát / ai nghe?

<details>
<summary>Kết quả (mở sau khi tự chạy / tự nghĩ)</summary>

1. `total: 4, succeeded: 1, skipped: 3` (đã thử). Sau khi xong: `4 / 4`. Toàn solution: unit + integration + architecture.
2. **Xanh** (đã thử): trình biên dịch chỉ ghi vào assembly những tham chiếu **thực sự dùng** — tham chiếu thừa biến mất sau khi build. Test kiểm **sự phụ thuộc thật**, không kiểm file `.csproj`. (Muốn chặn cả tham chiếu thừa: kiểm file `.csproj` hoặc dùng luật trong build.)
3. Test mẫu **đỏ** (đã thử): `Assert.Empty() Failure: Collection was not empty` — `["TicketHub.Booking.Application -> TicketHub.Events.Domain"]`. Thông điệp chỉ thẳng assembly nào vượt ranh giới.
4. **Hai** test đỏ (đã thử — kèm thêm tham chiếu `Booking.Infrastructure → Events.Domain` để biên dịch được): `Booking_uses_other_modules_only_through_contracts` (`TicketHub.Booking.Infrastructure -> TicketHub.Events.Domain`) và `Each_DbContext_maps_only_its_own_schema` (`Expected: "booking"`, `Actual: "booking,events"`).
5. **500.000** (đọc code: `HoldAsync` gọi `order.AddItem(..., ticketType.Name, ticketType.Price, ...)` → chép vào `order_items.unit_price`). Đó là **snapshot** — đúng nghiệp vụ: khách giữ ở giá nào thì trả giá đó; không được "cập nhật theo nguồn".
6. *(Đọc code)* `OrganizerEventService.CancelAsync` chỉ đổi trạng thái sự kiện + báo SignalR — **không** báo Booking. Đơn Pending nằm đó tới khi job nhả vé (#46) cho hết hạn sau 10 phút; giữ vé mới thì bị chặn (Booking hỏi `EventIsOnSale`). Nên: Events phát **`EventCancelled`** (integration event), Booking nghe → hủy đơn Pending của sự kiện, nhả vé; đơn Confirmed → cần hoàn tiền (Payment nghe, ngoài MVP). Events **không** tự sửa đơn của Booking — mỗi service chỉ sửa dữ liệu của mình.

**Sơ đồ mẫu:**

```mermaid
flowchart LR
    C["Client"] --> GW["Gateway YARP"]
    GW --> ID["Identity: tài khoản, mật khẩu, client, token"]
    GW --> EV["Events: organizers, events, ticket_types"]
    GW --> BK["Booking: ticket_inventory, orders, order_items"]
    BK -- "đồng bộ: lấy giá, trạng thái bán" --> EV
    BK -- "đồng bộ: trừ tiền" --> PM["Payment: payments"]
    EV -. "event: TicketTypeCreated" .-> BK
    PM -. "event: PaymentSucceeded / Failed" .-> BK
    BK -. "event: OrderConfirmed" .-> NT["Notification: email_log"]
```

| Service | Sở hữu | Vì sao |
|---|---|---|
| Identity | Tài khoản, mật khẩu, client OAuth | Đăng nhập là năng lực riêng, dùng chung cho nhiều app; app khác chỉ cần `sub` trong token |
| Events | `organizers`, `events`, `ticket_types` (tên, giá, số phát hành) | Ban tổ chức định nghĩa danh mục; `organizers` là **vai trò của app** (không phải của Identity) → cấp / gỡ quyền có hiệu lực ngay |
| Booking | `ticket_inventory`, `orders`, `order_items` | Giữ vé = kiểm + trừ số còn + tạo đơn phải đúng trong **một** transaction (`xmin`) → tồn kho và đơn cùng chỗ; `order_items` snapshot giá |
| Payment | `payments` (`idempotency_key` UNIQUE) | Tiền là nghiệp vụ riêng, luật riêng (idempotent, không rõ kết quả); Booking chỉ cần kết quả |
| Notification | `email_log` | Chỉ nhận event, không ai cần hỏi nó → tách đầu tiên |

</details>

**Bài làm 3.D** *(Claude vẽ theo yêu cầu; bổ sung so với mẫu: luồng hủy sự kiện từ câu đoán 6)*

```mermaid
flowchart LR
    C["Client"] --> GW["Gateway YARP: định tuyến, kiểm token"]
    GW --> ID["Identity: users, password_hash, clients"]
    GW --> EV["Events: organizers, events, ticket_types"]
    GW --> BK["Booking: ticket_inventory, orders, order_items"]
    ID -. "token JWT: chỉ sub" .-> GW
    BK -- "đồng bộ: giá, đang mở bán?" --> EV
    BK -- "đồng bộ: thanh toán đơn" --> PM["Payment: payments"]
    EV -. "event: TicketTypeCreated" .-> BK
    EV -. "event: EventCancelled" .-> BK
    PM -. "event: PaymentSucceeded / Failed" .-> BK
    BK -. "event: OrderConfirmed / OrderCancelled" .-> NT["Notification: email_log"]
    BK -. "event: OrderCancelled đã trả tiền" .-> PM
```

Đọc sơ đồ:
- **Mũi tên liền = đồng bộ** (cần câu trả lời ngay mới đi tiếp): Booking phải biết giá và trạng thái bán **lúc giữ vé**; phải biết thanh toán được hay không **lúc trả tiền**.
- **Mũi tên đứt = event** (báo "đã xảy ra", bên phát không chờ): tạo hạng vé → Booking mở tồn kho; hủy sự kiện → Booking tự hủy đơn Pending, nhả vé; đơn đã trả tiền bị hủy → Payment hoàn tiền; mọi thay đổi đơn → Notification gửi mail.
- **Không mũi tên nào đi vào DB của service khác** — chỉ qua API hoặc event; chéo ranh giới chỉ giữ **id** (`ticket_type_id`, `event_id`, `customer_id = sub`).
- **Chiều phụ thuộc:** Events là upstream, không biết ai nghe mình (khớp test `Events_does_not_depend_on_any_other_module`); Booking là trung tâm downstream; Notification là lá — không ai gọi nó.

| Service | Sở hữu | Vì sao thuộc service này | Giữ của người khác (chỉ id / snapshot) |
|---|---|---|---|
| Identity | `users`, `password_hash`, `clients` OAuth | Đăng nhập dùng chung cho nhiều app, luật bảo mật riêng | — |
| Events | `organizers`, `events`, `ticket_types` (tên, giá, số phát hành) | Ban tổ chức định nghĩa danh mục; quyền organizer là vai trò **của app** nên ở đây, không ở Identity | `organizers.user_id` = `sub` |
| Booking | `ticket_inventory`, `orders`, `order_items` | Kiểm số còn + trừ + tạo đơn phải nằm trong **một** transaction (`xmin`) → tồn kho đi cùng đơn | `ticket_type_id`, `event_id`; **snapshot** tên + giá trong `order_items` |
| Payment | `payments` (`idempotency_key` UNIQUE) | Tiền có luật riêng: idempotent, kết quả "không rõ", hoàn tiền; Booking chỉ cần kết quả | `order_id` |
| Notification | `email_log` | Chỉ nghe event, không ai cần hỏi nó → dễ tách nhất, tách đầu tiên | `order_id`, email lấy từ event |
| Gateway | không có dữ liệu nghiệp vụ | Chỉ định tuyến + kiểm token; không chứa logic để không thành "monolith mới" ở cửa | — |

Thứ tự tách nếu làm thật (strangler fig, xem #54): **Notification → Payment → Events / Booking**. Events và Booking tách sau cùng vì Booking gọi đồng bộ sang Events mỗi lần giữ vé — tách sớm là trả giá mạng (#54 lab) cho luồng nóng nhất.

---

## 4. Bẫy thường gặp (→ README mục 4.G–K)

### G. Một model "dùng chung" cho mọi nơi

`TicketType` / `User` chung cho cả hệ thống → phình field, mọi module sửa nó, đổi một chỗ hỏng chỗ khác. Mỗi context model riêng, nối bằng id.

### H. Chia một nghiệp vụ cần transaction cho hai service

Tồn kho ở Events, đơn ở Booking → giữ vé không còn atomic → bán quá hoặc phải saga cho thao tác lẽ ra đơn giản. Dữ liệu phải nhất quán cùng nhau → cùng service.

### I. Khóa ngoại / JOIN chéo ranh giới

`booking.order_items.ticket_type_id` có FK sang `events.ticket_types` → không tách DB được, xóa / đổi bên kia làm hỏng bên này. Chéo ranh giới chỉ giữ **id**, không FK.

### J. Shared kernel phình to

Nhét DTO, entity, helper của mọi module vào `SharedKernel` "cho tiện" → mọi service phụ thuộc nhau qua nó. Chỉ để thứ thật sự chung và ổn định (`DomainException`, interface event).

### K. Ranh giới chỉ nằm trên giấy

Luật trong `design.md` không ai kiểm → một `ProjectReference` "cho nhanh" là vỡ. Architecture test + review.

---

## 5. Câu hỏi tự kiểm tra (→ README mục 5, câu 4–6)

**Câu hỏi 4 (buổi 55): Bounded context và ubiquitous language là gì? Cho ví dụ trên TicketHub về cùng một từ mà mỗi ngữ cảnh hiểu khác nhau.**

**Trả lời:**
- **Bounded context:** vùng mà trong đó một từ có đúng một nghĩa và một model; sang ngữ cảnh khác, cùng từ đó có thể mang nghĩa khác hoặc model khác.
- **Ubiquitous language:** team và chuyên gia nghiệp vụ dùng chung một bộ từ, và code cũng đặt tên đúng theo bộ từ đó.
- **Ví dụ "hạng vé":** ở Events là `TicketType` (tên, giá, số phát hành — thứ ban tổ chức định nghĩa); ở Booking là `TicketInventory` (`Reserved`, `Sold`, còn bao nhiêu — thứ khách giữ / mua) cộng snapshot tên + giá trong `OrderItem`. Hai bên nối với nhau chỉ bằng `ticket_type_id`.

> **Nhận xét:** Đúng cả hai định nghĩa và ví dụ chuẩn. Bổ sung: (1) ubiquitous language chỉ "phổ quát" **bên trong** một bounded context — không cố ép cả hệ thống dùng một nghĩa; ranh giới context chính là chỗ ngôn ngữ đổi nghĩa. (2) Ví dụ nên nói thêm **mỗi bên quan tâm thuộc tính gì** (Events: giá, số phát hành; Booking: đã giữ, đã bán) và **nối bằng id**, không dùng chung một class `TicketType` — đó là lý do tách model chứ không chỉ đổi tên. Ví dụ khác: "khách hàng" ở Identity là tài khoản đăng nhập, ở Booking chỉ là `customer_id = sub`.

**Câu hỏi 5 (buổi 55): Database per service nghĩa là gì, có những mức nào, TicketHub đang ở mức nào? Khi Booking cần dữ liệu của Events thì có những cách nào — đánh đổi của từng cách?**

**Trả lời:**
- **Database per service:** dữ liệu của service là riêng tư — service khác không đọc / ghi thẳng, chỉ qua API hoặc event của chính service sở hữu.
- **Các mức** (cách ly tăng dần): bảng riêng trong DB chung → **schema riêng trong DB chung** → database riêng cùng máy chủ → máy chủ DB riêng. **TicketHub đang ở mức schema riêng** (`booking`, `events`, `payment` trong cùng DB `tickethub`), không FK chéo schema, test `Each_DbContext_maps_only_its_own_schema` giữ luật này.
- **Các cách lấy dữ liệu của Events và đánh đổi:**

| Cách | Được | Mất |
|---|---|---|
| Gọi API đồng bộ (Booking hỏi giá, trạng thái bán) | Luôn mới nhất, đơn giản | Phụ thuộc lúc chạy: Events chết / chậm → giữ vé chết / chậm theo; thêm độ trễ mạng |
| Bản sao qua event (Booking giữ bảng `ticket_types` riêng, cập nhật khi nghe event) | Tự chủ, đọc nhanh, Events chết vẫn chạy | Dữ liệu trễ (eventual consistency), phải xử lý event trùng / mất / sai thứ tự |
| Snapshot (chép giá vào `order_items` lúc giữ) | Đúng nghiệp vụ lịch sử, không cần đồng bộ lại | Chỉ hợp với dữ liệu "chụp tại thời điểm", không dùng để đọc giá hiện tại |
| Ghép ở Gateway / BFF (gọi hai service rồi ghép cho màn hình) | Service không biết nhau, hợp màn hình đọc nhiều nguồn | Chỉ để **hiển thị**; nhiều lời gọi, một bên lỗi thì màn hình thiếu; không dùng cho quyết định nghiệp vụ |

> **Nhận xét:** Định nghĩa đúng, đủ 4 cách. Hai chỗ cần sửa: (1) mức 2 là **schema riêng trong DB chung** (không phải "trong DB riêng" — DB riêng là mức 3); (2) chưa trả lời **TicketHub đang ở mức nào** (schema riêng) và **đánh đổi** từng cách — phần quan trọng nhất khi phỏng vấn, xem bảng trên. Câu chốt dễ nhớ: *API = mới nhưng phụ thuộc; bản sao = tự chủ nhưng trễ; snapshot = đúng lịch sử; ghép ở gateway = chỉ để hiển thị.*

**Câu hỏi 6 (buổi 55): Vì sao số vé còn (`TicketInventory`) thuộc Booking chứ không thuộc Events? Rút ra nguyên tắc chọn ranh giới service.**

**Trả lời:**
- Vì nghiệp vụ của Booking cần biết `TicketInventory` còn bao nhiêu, còn Events không quan tâm cái đó.

> **Nhận xét:** Đúng một nửa. "Ai dùng thì người đó giữ" chưa đủ — Events **có** quan tâm số vé (số phát hành, hiển thị "còn vé / hết vé"). Lý do quyết định là **transaction**: giữ vé = kiểm số còn + tăng `Reserved` + tạo đơn, ba việc phải thành công **cùng nhau** trong **một** transaction (khóa lạc quan `xmin` chống bán quá). Nếu tồn kho ở Events, đơn ở Booking → không còn một transaction → hoặc bán quá, hoặc phải saga / bù trừ cho một thao tác lẽ ra đơn giản (bẫy 4.H). Events vẫn biết "còn vé hay không" qua event hoặc hỏi Booking — dữ liệu hiển thị trễ vài giây không sao.
>
> **Nguyên tắc chọn ranh giới:** dữ liệu phải **nhất quán ngay cùng nhau** (một bất biến, một transaction) thì ở **cùng** service; chỉ cắt ở chỗ **chấp nhận được nhất quán sau** (eventual consistency) và ít gọi qua lại. Ranh giới theo **nghiệp vụ / bất biến**, không theo bảng hay theo danh từ.
