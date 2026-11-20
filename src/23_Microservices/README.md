# Mục 23: Microservices — Nền tảng

> Roadmap: [roadmap.sh/aspnet-core](https://roadmap.sh/aspnet-core) → Microservices · Kế hoạch TECH: buổi #54–56
>
> Phiên bản: .NET 10. Buổi 54: lab `NetworkCostLab` (Web SDK, cổng 5401). Buổi 55: **trên repo [TicketHub](https://github.com/Duon0402/TicketHub)** — `tests/TicketHub.ArchitectureTests` (`xunit.v3` 4.0.2, không cần Docker). Buổi 56: lab `MessagingLab` (console, broker / log mô phỏng trong bộ nhớ — RabbitMQ, Kafka, YARP thật để dành #64–66).
>
> Tra nhanh: [CHEATSHEET.md](CHEATSHEET.md)

---

## 1. Mục tiêu bài học (Why & What)

- **Vấn đề giải quyết**:
  - *(Buổi 54)* Nói được microservices **là gì** bằng các đặc điểm cụ thể (không phải "chia nhỏ app"), phân biệt monolith / modular monolith / microservices.
  - *(Buổi 54)* Kể được **lợi ích thật** (kèm điều kiện để có được) và **cái giá** (mạng, dữ liệu phân tán, vận hành, tổ chức) — có số đo và ví dụ trên TicketHub.
  - *(Buổi 54)* Biết khi nào **không** nên dùng, nhận ra "distributed monolith".
  - *(Buổi 54)* Có câu trả lời phỏng vấn dựa trên đánh đổi, không sáo rỗng.
  - *(Buổi 55)* Hiểu **bounded context** và **ubiquitous language** (DDD cơ bản): cùng một từ, mỗi ngữ cảnh một nghĩa → mỗi ngữ cảnh một model riêng.
  - *(Buổi 55)* Biết cách tìm ranh giới service: theo năng lực nghiệp vụ, theo dữ liệu **phải nhất quán cùng nhau**, theo mức "nói chuyện" giữa các phần.
  - *(Buổi 55)* Hiểu **database per service**: các mức (bảng riêng, schema riêng, database riêng), và các cách lấy dữ liệu của service khác (gọi API, bản sao qua event, ghép ở gateway).
  - *(Buổi 55)* Biến luật ranh giới thành **test tự động** (architecture test).
  - *(Buổi 55)* Vẽ được sơ đồ service của TicketHub: ai sở hữu dữ liệu nào, vì sao.
  - *(Buổi 56)* Phân biệt **đồng bộ** (chờ câu trả lời) và **bất đồng bộ** (gửi message rồi đi tiếp); biết cái giá của từng kiểu và chọn đúng cho từng lời gọi.
  - *(Buổi 56)* Hiểu **message broker**: queue, ack, hai mô hình **work queue** (chia việc) và **pub-sub** (mỗi bên nhận một bản).
  - *(Buổi 56)* So sánh **RabbitMQ** (queue — đọc xong là xóa) và **Kafka** (log — đọc không xóa, đọc lại được) ở mức khái niệm.
  - *(Buổi 56)* Hiểu **API Gateway** làm gì / không nên làm gì; Ocelot vs YARP.

- **Vị trí trong lộ trình**:
  - Dựa trên mục 13 (Clean Architecture), mục 14 / TicketHub (modular monolith: mỗi module một schema, gọi nhau qua `*.Contracts`, integration event trong process), mục 22 (test — architecture test dùng lại xUnit).
  - Sau mục này: container hóa (#57–59), tách Notification thành service thật (#62), gRPC (#63), RabbitMQ + MassTransit (#64–65), YARP gateway (#66), resilience (#67), Outbox / saga (#68–69), log tập trung / tracing (#70–71).

---

## 2. Bản chất kỹ thuật & Cơ chế bên dưới (Under the Hood)

### A. Microservices là gì (buổi 54)

Một ứng dụng gồm **nhiều service nhỏ**, mỗi service:

| Đặc điểm | Nghĩa là | Không phải |
|---|---|---|
| Theo **năng lực nghiệp vụ** | Events, Booking, Payment — mỗi service một việc của doanh nghiệp | Tách theo tầng kỹ thuật (API service, DB service) |
| **Deploy độc lập** | Sửa Payment → build, test, deploy riêng Payment, không đụng service khác | Nhiều project nhưng luôn deploy cùng lúc |
| **Sở hữu dữ liệu riêng** | Chỉ Booking đọc / ghi bảng của Booking; service khác hỏi qua API / event | Nhiều service dùng chung một database |
| Giao tiếp **qua mạng** | HTTP / gRPC (đồng bộ), message broker (bất đồng bộ) | Gọi method trong cùng process |
| Một **team** sở hữu | Team chịu trách nhiệm từ code tới vận hành | Một team ôm 15 service |

Cốt lõi là **độc lập** (deploy, dữ liệu, team) — kích thước "nhỏ" chỉ là hệ quả.

### B. Monolith, modular monolith, microservices (buổi 54)

| | Monolith | Modular monolith | Microservices |
|---|---|---|---|
| Đơn vị deploy | Một | **Một** | Nhiều |
| Ranh giới bên trong | Lỏng — class nào gọi class nào cũng được | **Chặt** — module chỉ gọi nhau qua contract / event | Chặt — qua mạng |
| Database | Một, bảng dùng chung | Một DB, **mỗi module một schema**, không đọc chéo | Mỗi service một DB |
| Gọi nhau | Method | Method qua interface `Contracts` | HTTP / gRPC / message |
| Transaction chung | Có | Có (nếu cần, cùng DB) | **Không** |

**TicketHub hiện là modular monolith**:
- 3 module Events, Booking, Payment (+ Notification), mỗi module một **schema** PostgreSQL (`events`, `booking`, `payment`) và một DbContext.
- Gọi nhau qua `*.Contracts`: Booking → `IEventsModule.GetTicketTypesForBookingAsync` (lấy giá, trạng thái bán), Booking → `IPaymentModule.PayAsync`.
- Event giữa module (buổi #110): `TicketTypeCreated` (Events → Booking tạo tồn kho), `PaymentSucceeded` / `PaymentFailed` (Payment → Booking) — bus **trong process**.
- Một process, một lần deploy.

### C. Lợi ích — và điều kiện để có được (buổi 54)

| Lợi ích | Ví dụ TicketHub | Chỉ có khi |
|---|---|---|
| Deploy độc lập | Sửa Payment không deploy lại Events | Service không phụ thuộc phiên bản của nhau (API có version, tương thích ngược) |
| Scale riêng phần nóng | Mở bán vé concert: Booking chịu tải gấp 100 lần Events | Phần nóng thật sự tách được, không chờ service khác mỗi request |
| Cô lập lỗi | Payment chết, khách vẫn xem sự kiện | Gọi nhau có timeout, circuit breaker, fallback (#41) |
| Team tự chủ | Team Payment tự chọn lịch release | Có nhiều team; một người thì không có lợi ích này |
| Công nghệ khác nhau | Search dùng Elasticsearch | Có lý do thật, không chỉ vì thích |

### D. Cái giá (buổi 54)

**1. Mạng** — gọi qua mạng chậm hơn và **có thể hỏng**:
- Lab `NetworkCostLab` (đã thử): gọi method trong process **0,058 µs**; gọi HTTP + JSON **ngay trên cùng máy** **228 µs** (~4000 lần). Qua mạng thật giữa các máy: thêm cỡ mili giây.
- Service bên kia tắt: `HttpRequestException: No connection could be made because the target machine actively refused it` — trong monolith không có loại lỗi này.
- "8 ngộ nhận về hệ phân tán" (fallacies of distributed computing): mạng luôn chạy, độ trễ bằng 0, băng thông vô hạn, mạng an toàn, cấu trúc mạng không đổi, có một người quản trị, chi phí truyền bằng 0, mạng đồng nhất — đều **sai**.

**2. Dữ liệu phân tán** — không còn transaction chung:
- Hiện tại `PaymentService` lưu payment rồi phát `PaymentSucceeded`; handler của Booking chạy **ngay trong cùng request** → response `/pay` đã là `Confirmed` (test buổi #53 kiểm điều này).
- Tách Payment ra service riêng: event đi qua broker → Booking xử lý **sau** → response trả `Pending`, vài trăm ms sau mới `Confirmed` = **eventual consistency**. Lỗi giữa chừng (đã trừ tiền, Booking chưa nhận event) → cần Outbox (#68), saga (#69), idempotent consumer.
- Không `JOIN` qua service: "doanh số theo sự kiện" (#47 đọc bảng Booking) muốn kèm tên sự kiện → phải gọi Events hoặc giữ bản sao.

**3. Vận hành**: N service = N pipeline CI/CD, N lần deploy, N bộ log → cần log tập trung + **distributed tracing** (#71) để theo một request qua nhiều service; version API giữa các service; test khó hơn (contract test); hạ tầng: broker, gateway (#56), container orchestration (#73).

**4. Tổ chức** — **Conway's law**: kiến trúc hệ thống phản chiếu cấu trúc giao tiếp của tổ chức. Service chia khác ranh giới team → mỗi thay đổi cần nhiều team họp.

### E. Khi nào KHÔNG nên dùng (buổi 54)

- **Team nhỏ** (1–5 người): không có lợi ích "team tự chủ", chỉ gánh chi phí vận hành.
- **Domain chưa rõ** (sản phẩm mới, MVP): ranh giới còn đổi → tách sai thì sửa ranh giới qua mạng rất đắt (chuyển dữ liệu giữa DB, đổi API của nhiều service).
- **Chưa có nền vận hành**: CI/CD tự động, container, log tập trung, tracing, monitoring.
- **Không có nhu cầu** scale riêng / deploy riêng / cô lập lỗi.
- **Distributed monolith** (tệ nhất của cả hai): nhiều service nhưng **dùng chung DB**, gọi nhau đồng bộ thành chuỗi dài, phải **deploy cùng lúc** → chịu cái giá của mạng mà không có lợi ích độc lập.

### F. Modular monolith là bước đệm (buổi 54)

- Bắt đầu bằng modular monolith (cách TicketHub làm): ranh giới module = ranh giới service tương lai; luật "mỗi module một schema, chỉ gọi qua Contracts / event" giữ cho việc tách **chỉ là đổi cách vận chuyển** (method → HTTP, bus trong process → broker).
- Tách **khi có lý do đo được**: một module cần scale riêng, deploy riêng, team riêng.
- **Strangler fig**: tách dần từng phần — dựng service mới, chuyển dần traffic sang (qua gateway), phần cũ teo dần — thay vì viết lại toàn bộ một lần.
- Thứ tự tách hợp lý: phần ít phụ thuộc, ranh giới rõ, hưởng lợi rõ (TicketHub dự kiến: Notification trước — #62).

### G. Trả lời phỏng vấn không sáo rỗng (buổi 54)

Sáo rỗng: "microservices giúp scale tốt, dễ bảo trì, mỗi service độc lập".

Có đánh đổi — khung **lợi ích + điều kiện + cái giá + quyết định**:
> "Microservices cho deploy và scale độc lập từng phần — ví dụ Booking chịu tải lúc mở bán vé mà không phải scale Events. Đổi lại mỗi lời gọi thành gọi mạng: đo trên máy em chậm hơn khoảng 4000 lần so với gọi trong process, và có thể lỗi; không còn transaction chung nên thanh toán phải dùng event + Outbox, đơn hàng chỉ nhất quán sau một lúc; vận hành cần tracing, CI/CD cho từng service. Vì vậy project của em bắt đầu là modular monolith — mỗi module một schema, chỉ gọi qua contract — rồi mới tách Notification ra trước khi có lý do rõ."

### H. Bounded context và ubiquitous language (buổi 55)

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

### I. Quan hệ giữa các context (context map — mức cơ bản) (buổi 55)

- **Upstream / downstream**: Events là **upstream** của Booking (Booking cần dữ liệu Events, Events không biết Booking tồn tại). Payment phát kết quả, Booking nghe.
- **Published language** (hợp đồng công bố): thứ upstream cam kết giữ ổn định — trong TicketHub là project `*.Contracts`: `IEventsModule`, `BookableTicketType`, `TicketTypeCreated`, `PaymentSucceeded`.
- **Anti-corruption layer** (lớp chống "nhiễm"): downstream **dịch** dữ liệu upstream sang model của mình thay vì dùng thẳng — `TicketTypeCreatedHandler` nhận event rồi tạo `TicketInventory` của Booking; `OrderItem` chép tên / giá thay vì giữ tham chiếu tới `TicketType` của Events.
- **Shared kernel**: phần **cả hai cùng sở hữu** — `TicketHub.SharedKernel` (`DomainException`, `IIntegrationEvent`). Phải giữ **rất nhỏ**: đổi nó là đổi mọi module; khi tách service thành gói NuGet có version (hoặc mỗi service tự có bản riêng).

### J. Tìm ranh giới service (buổi 55)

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

### K. Database per service (buổi 55)

**Nghĩa**: dữ liệu của service là **riêng tư** — service khác **không đọc / ghi thẳng**, chỉ qua API hoặc event của chủ sở hữu. Không phải bắt buộc mỗi service một máy chủ DB.

| Mức | Cách | Cô lập |
|---|---|---|
| Bảng riêng trong DB chung | Quy ước "không đụng bảng người khác" | Yếu — dễ lỡ tay `JOIN` |
| **Schema riêng** trong DB chung | `events.*`, `booking.*`, `payment.*`; mỗi DbContext một schema; (production: mỗi service một user DB chỉ có quyền trên schema của mình) | Vừa — **TicketHub hiện tại** |
| Database riêng (cùng máy chủ) | `tickethub_events`, `tickethub_booking` | Tốt |
| Máy chủ DB riêng | Mỗi service một PostgreSQL (có thể khác loại DB) | Mạnh nhất, đắt nhất |

TicketHub đã giữ đúng luật ở mức schema (đã kiểm): khóa ngoại chỉ **trong cùng schema** (`order_items → orders` ở `booking`, `ticket_types → events` ở `events`); module chỉ tham chiếu `*.Contracts` của nhau.

**Lợi**: đổi schema của mình không làm hỏng ai; scale / backup / chọn loại DB riêng; một DB chết không kéo tất cả. **Giá**: không `JOIN` / transaction chéo service; dữ liệu trùng lặp có chủ đích; báo cáo tổng hợp phải ghép từ nhiều nơi.

### L. Lấy dữ liệu của service khác (buổi 55)

| Cách | TicketHub | Đánh đổi |
|---|---|---|
| **Gọi API** của chủ sở hữu (đồng bộ) | `HoldAsync` → `IEventsModule.GetTicketTypesForBookingAsync` | Luôn mới; nhưng phụ thuộc lúc chạy (service kia chết → mình hỏng theo), thêm độ trễ |
| **Bản sao qua event** (local read model) | `TicketTypeCreated` → Booking tạo `TicketInventory` | Không phụ thuộc lúc chạy, nhanh; nhưng **cũ một chút** (eventual), phải xử lý event đến trễ / lặp |
| **Snapshot** (chụp lại lúc xảy ra) | `OrderItem` chép tên + giá; `Order.CustomerEmail` | Đúng theo nghĩa nghiệp vụ: đơn cũ **phải** giữ giá cũ — không cần cập nhật |
| **Ghép ở gateway / BFF** (API composition) | Trang sự kiện: thông tin từ Events + số vé còn từ Booking | Client gọi một lần; gateway gọi song song nhiều service |

Phân biệt **bản sao** (phải cập nhật theo nguồn) và **snapshot** (cố ý không cập nhật — sự thật lịch sử).

### M. Giữ ranh giới bằng test — architecture test (buổi 55)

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

### N. Đồng bộ và bất đồng bộ — khác nhau ở chỗ "có chờ không" (buổi 56)

| | Đồng bộ (request / response) | Bất đồng bộ (message) |
|---|---|---|
| Cách làm | A gọi B (HTTP, gRPC) và **chờ** trả lời mới đi tiếp | A gửi message cho broker rồi **đi tiếp**; B xử lý khi nào rảnh |
| A cần B đang chạy? | **Có** — B chết / chậm thì A chết / chậm theo | **Không** — message nằm chờ trong broker |
| A nhận được gì | Câu trả lời ngay (giá, kết quả thanh toán) | Chỉ biết "broker đã nhận"; kết quả (nếu cần) đến sau |
| Nhất quán | Ngay lập tức | **Nhất quán sau** (eventual consistency) |
| Dễ hiểu / debug | Dễ: một luồng, một stack trace | Khó hơn: luồng bị cắt khúc, cần correlation id / tracing (#70–71) |

**Chi phí của chuỗi gọi đồng bộ — độ sẵn sàng nhân lên, độ trễ cộng lại.** Booking giữ vé phải gọi Events, thanh toán phải gọi Payment; mỗi service sẵn sàng 99,9% → luồng cần cả ba chạy: `0,999³ ≈ 99,7%` — tức thêm khoảng **2 lần** thời gian chết so với một service. Chuỗi càng dài càng tệ; độ trễ mạng (#54 lab: ~0,2 ms mỗi lời gọi localhost, thật còn hơn) cộng dồn.

**Nhưng bất đồng bộ không phải "tốt hơn"** — nó đổi sự phụ thuộc lúc chạy lấy độ phức tạp: dữ liệu trễ, message có thể trùng / sai thứ tự, phải vận hành broker. Quy tắc chọn:

| Cần gì | Dùng | Ví dụ TicketHub |
|---|---|---|
| **Câu trả lời ngay** để quyết định bước tiếp | Đồng bộ (query / command) | Booking hỏi Events giá + đang mở bán; Booking gọi Payment trừ tiền |
| **Báo "đã xảy ra"**, các bên khác tự phản ứng | Bất đồng bộ (event) | `TicketTypeCreated` → Booking mở tồn kho; `OrderConfirmed` → gửi mail |
| Việc nặng / chậm, không cần người dùng chờ | Bất đồng bộ (work queue) | Gửi email, xuất PDF vé |

Ba loại message: **command** ("hãy làm X", gửi cho **một** nơi, tên động từ: `SendEmail`), **event** ("X đã xảy ra", ai quan tâm thì nghe, tên quá khứ: `OrderConfirmed`), **query** ("cho tôi biết X" — thường đồng bộ).

### O. Message broker — người trung gian giữ message (buổi 56)

Broker là một server riêng (RabbitMQ, Kafka, Azure Service Bus, Amazon SQS…) đứng giữa bên gửi (**producer**) và bên nhận (**consumer**): nhận message, **lưu** lại (trên đĩa nếu khai báo durable), giao cho consumer, chờ **ack** (xác nhận xử lý xong). Consumer lỗi / không ack → broker giao lại (#65: retry, dead-letter queue).

Hai mô hình cơ bản:

```mermaid
flowchart LR
    subgraph WQ["Work queue - chia việc"]
        P1["Producer"] --> Q1["queue send-email"]
        Q1 --> W1["worker A"]
        Q1 --> W2["worker B"]
    end
    subgraph PS["Pub-sub - mỗi bên một bản"]
        P2["Booking"] --> X["exchange order-confirmed"]
        X --> QN["queue notification"]
        X --> QA["queue analytics"]
        QN --> N["Notification"]
        QA --> A["Analytics"]
    end
```

- **Work queue (competing consumers):** nhiều consumer **cùng một queue** → mỗi message chỉ **một** consumer xử lý. Dùng để **scale** một service: thêm worker là xử lý nhanh hơn.
- **Pub-sub:** mỗi service nghe **queue riêng** gắn vào cùng một exchange / topic → **mỗi service nhận một bản**. Producer không biết có bao nhiêu bên nghe — thêm Analytics không phải sửa Booking.
- Kết hợp: Notification chạy 3 instance cùng nghe queue `notification` → giữa các **service** là pub-sub, giữa các **instance** của một service là work queue.

### P. RabbitMQ — queue "thông minh": giao xong, ack xong là xóa (buổi 56)

- Producer publish vào **exchange**, không vào queue. Exchange dựa vào **binding** để chép message sang queue: `fanout` (mọi queue đã bind), `direct` (đúng routing key), `topic` (routing key theo mẫu, vd. `order.*`).
- Broker **đẩy** (push) message cho consumer, theo dõi ack từng message; **ack xong là xóa** — không đọc lại được. Queue tạo **sau** khi publish thì không nhận được message cũ.
- Mạnh ở: định tuyến linh hoạt, retry / dead-letter / ưu tiên có sẵn, độ trễ thấp, hợp với **command và event nghiệp vụ** giữa các service. Đây là lựa chọn phổ biến nhất trong các dự án .NET (thường đi cùng **MassTransit** — #64).
- (RabbitMQ 4.x khuyên dùng **quorum queue** cho dữ liệu quan trọng; còn có **stream** — kiểu log giống Kafka. Không cần nhớ ở mức này.)

### Q. Kafka — log "ngốc", consumer tự nhớ đã đọc tới đâu (buổi 56)

- **Topic** là log **chỉ ghi thêm**; mỗi message có **offset** (số thứ tự). Topic chia thành nhiều **partition** để chạy song song.
- Đọc **không xóa**: message giữ tới hết thời gian lưu (retention, mặc định 7 ngày, có thể giữ mãi). Mỗi **consumer group** tự lưu offset của mình → group mới có thể đọc lại **từ đầu** (replay), group cũ đọc tiếp từ chỗ dừng.
- Thứ tự chỉ đảm bảo **trong một partition** (cùng key, vd. `orderId` → cùng partition). Trong một group, mỗi partition chỉ một consumer → số consumer chạy song song tối đa = số partition.
- Mạnh ở: lưu lượng rất lớn, lưu lâu và đọc lại (event sourcing, phân tích, đồng bộ dữ liệu sang hệ khác, log / metric), nhiều hệ đọc cùng một dòng dữ liệu. Kafka 4.0 bỏ hẳn ZooKeeper (chỉ còn chế độ KRaft).

| | RabbitMQ | Kafka |
|---|---|---|
| Mô hình | Queue: broker giao và theo dõi ack | Log: consumer kéo (pull) theo offset |
| Sau khi xử lý | **Xóa** | **Giữ** tới hết retention |
| Đọc lại | Không | Có — đặt lại offset / group mới |
| Định tuyến | Exchange + binding linh hoạt | Theo topic + partition (key) |
| Thứ tự | Theo queue (mất khi nhiều consumer / retry) | Trong một partition |
| Hợp với | Command / event nghiệp vụ, task queue | Luồng sự kiện lưu lượng lớn, phân tích, replay |
| Vận hành | Nhẹ hơn | Nặng hơn (cluster, partition, retention) |

**Chọn thế nào (câu trả lời phỏng vấn):** "Giao tiếp nghiệp vụ giữa các service, vài trăm–vài nghìn message/giây → RabbitMQ (+ MassTransit). Cần lưu dòng sự kiện để nhiều hệ đọc lại, lưu lượng rất lớn → Kafka." TicketHub chọn RabbitMQ.

### R. "Đã gửi" không có nghĩa "đã xử lý" — các mức bảo đảm giao (buổi 56)

- **At-most-once:** gửi một lần, mất thì thôi. **At-least-once:** chưa ack thì giao lại → **có thể trùng** → consumer phải **idempotent** (#65). **Exactly-once** giữa các hệ thống thật gần như không có — thực tế là at-least-once + idempotent.
- Producer cũng có thể mất event: lưu DB xong, chưa kịp publish thì sập → **Outbox** (#68): lưu event vào cùng transaction với dữ liệu, gửi sau.

### S. TicketHub đang "phát event" thế nào — bất đồng bộ về hình thức, đồng bộ khi chạy (buổi 56)

TicketHub đã có `IIntegrationEventPublisher` (SharedKernel): Events phát `TicketTypeCreated`, Payment phát `PaymentSucceeded` / `PaymentFailed`, module phát **không biết ai nhận** — đúng tinh thần pub-sub. Nhưng cài đặt hiện tại là `InProcessIntegrationEventPublisher`: tìm handler trong DI và **gọi lần lượt trong cùng request**:

```mermaid
sequenceDiagram
    participant API as POST pay
    participant PM as Payment
    participant BUS as InProcess publisher
    participant BK as Booking handler
    API->>PM: PayAsync
    PM->>PM: lưu payment Succeeded
    PM->>BUS: PublishAsync PaymentSucceeded
    BUS->>BK: HandleAsync, chờ xong
    BK-->>BUS: đơn Confirmed
    BUS-->>PM: xong
    PM-->>API: 200
```

Hệ quả: (1) handler lỗi → request lỗi, nhưng payment **đã lưu** → hai module lệch nhau; (2) process sập giữa chừng → event mất, không ai giao lại; (3) chỉ chạy được khi mọi module **cùng process**. Đây là lý do có #64 (thay cài đặt bằng RabbitMQ + MassTransit, **giữ nguyên interface**) và #68 (Outbox). Interface đúng từ đầu thì đổi cài đặt không phải sửa nghiệp vụ.

### T. API Gateway — một cửa vào cho client (buổi 56)

```mermaid
flowchart LR
    C["Web / Mobile"] --> GW["API Gateway"]
    GW -- "/api/events/**" --> EV["Events"]
    GW -- "/api/orders/**" --> BK["Booking"]
    GW -- "/connect/**" --> ID["Identity"]
```

Client chỉ biết **một** địa chỉ; gateway là **reverse proxy** chuyển request tới đúng service. Việc của gateway (những thứ **chung, không nghiệp vụ**):
- **Định tuyến** theo đường dẫn / host; ẩn cấu trúc service bên trong (tách / gộp service không đổi URL của client).
- **Kiểm token** một lần ở cửa (service vẫn nên kiểm lại scope — #66), CORS, **rate limiting**, TLS termination.
- Ghép response từ nhiều service cho một màn hình (**aggregation**); biến thể **BFF** (Backend for Frontend): mỗi loại client một gateway riêng.
- Gắn correlation id, ghi log truy cập, cache response công khai.

**Không** đặt nghiệp vụ vào gateway (tính giá, kiểm tồn kho…) — gateway thành "monolith mới ở cửa", mọi đội phải sửa nó. Gateway là điểm đi qua của mọi request → chạy **nhiều instance** sau load balancer, tránh thành điểm chết duy nhất.

| | Ocelot | YARP |
|---|---|---|
| Là gì | Thư viện gateway cho ASP.NET Core, cấu hình bằng `ocelot.json` (Upstream / Downstream) | Thư viện **reverse proxy** của Microsoft, cấu hình `ReverseProxy` (Routes / Clusters) trong appsettings hoặc code |
| Có sẵn | Aggregation, rate limit, QoS (Polly), cache | Định tuyến, load balancing, health check, transform; còn lại dùng middleware ASP.NET Core (auth, rate limiter có sẵn trong .NET) |
| Ghi chú | Cộng đồng duy trì, từng có giai đoạn chậm cập nhật | Hiệu năng cao, Microsoft dùng nội bộ, được khuyên cho dự án mới |

TicketHub sẽ dùng **YARP** ở #66.

---

## 3. Code & Kịch Bản Thực Hành (Code & Verify)

### A. Đo cái giá của mạng — `NetworkCostLab` (buổi 54)

**Đã làm sẵn:** `src/23_Microservices/NetworkCostLab` — một console app vừa **chạy** một minimal API "Events" (cổng 5401) vừa đóng vai "Booking":
1. Gọi `catalog.GetTicketType(id)` 2000 lần (cùng process).
2. Gọi `GET /ticket-types/{id}` 2000 lần qua `HttpClient` (HTTP + JSON, localhost).
3. Tắt "Events" rồi gọi lại.

Chạy (Release để số đo không bị debug làm chậm):

```bash
cd src/23_Microservices/NetworkCostLab
dotnet run -c Release
```

### B. Soi TicketHub: tách thì cái gì đổi? (buổi 54)

Mở các file sau trong TicketHub và điền bảng (đáp án ở `<details>` dưới):

| Chỗ gắn hai module | File | Đang là | Tách thành service thì |
|---|---|---|---|
| Booking hỏi giá / trạng thái bán | `Booking.Application/BookingService.cs` (`HoldAsync`) → `IEventsModule` | ? | ? |
| Booking gọi thanh toán | `BookingService.PayAsync` → `IPaymentModule` | ? | ? |
| Payment báo kết quả | `Payment/PaymentService.cs` → `PaymentSucceeded` → `PaymentResultHandlers.cs` | ? | ? |
| Events báo hạng vé mới | `TicketTypeCreated` → `TicketTypeCreatedHandler` | ? | ? |

**Đoán trước khi chạy / trả lời:**
1. `NetworkCostLab`: gọi qua HTTP trên **cùng máy** chậm hơn gọi method khoảng bao nhiêu lần — 2, 50 hay hàng nghìn? Thời gian đi đâu?
2. Tắt "Events" rồi gọi → lỗi gì? Trong TicketHub hiện tại (monolith), lỗi tương tự có thể xảy ra khi Booking gọi `IEventsModule` không?
3. Test `Pay_succeeds_confirms_order_and_sells_tickets` (buổi #53) kiểm response `/pay` có `OrderStatus == "Confirmed"`. Tách Payment thành service riêng (event qua broker) → test này còn đúng không? Vì sao?
4. Tách Events ra: Events chết thì khách **giữ vé** được không? Làm sao để Booking bớt phụ thuộc Events lúc giữ vé?
5. Tách 3 service nhưng **vẫn dùng chung** database `tickethub` (mỗi service một schema, nhưng Booking vẫn `JOIN` sang `events.events` cho nhanh) → có phải microservices không? Rủi ro gì?

<details>
<summary>Kết quả (mở sau khi tự chạy / tự nghĩ)</summary>

1. **Hàng nghìn lần** (đã thử, Release): in-process `0,058 µs / lần`, HTTP local `227,6 µs / lần` → ~4000× (lần chạy khác: 0,049 µs vs 288 µs — số dao động, bậc độ lớn giữ nguyên). Thời gian đi vào: serialize JSON, tạo request HTTP, đi qua network stack của hệ điều hành (loopback), Kestrel parse request, routing, chạy handler, serialize response, gửi về, deserialize. Giữa hai máy thật còn cộng độ trễ mạng (≈ 0,5–1 ms trong cùng data center).
2. `HttpRequestException: No connection could be made because the target machine actively refused it. (localhost:5401)` (đã thử). Monolith: **không** — `IEventsModule` là object trong cùng process, gọi method không thể "từ chối kết nối"; chỉ có lỗi của chính code / database. Đây là loại lỗi mới microservices mang lại (thêm timeout, service quá tải, mạng chập chờn).
3. **Không còn đúng** *(suy luận)*: hiện handler `PaymentSucceeded` chạy trong cùng request (bus trong process) nên response đã `Confirmed`. Tách ra: Payment trả lời Booking xong, event đi qua broker và Booking xử lý **sau** → response `Pending`, lát sau mới `Confirmed` (eventual consistency). Test phải đổi: chờ / thăm dò (poll) tới khi `Confirmed`, hoặc tách thành test riêng cho từng service + contract test.
4. *(Suy luận)* Hiện `HoldAsync` gọi đồng bộ `IEventsModule` mỗi lần giữ vé → Events chết thì **giữ vé hỏng theo** (lỗi dây chuyền). Giảm phụ thuộc: Booking giữ **bản sao** dữ liệu cần (giá, trạng thái bán, giờ bắt đầu) cập nhật qua event (`TicketTypeCreated` đã làm vậy cho tồn kho — mở rộng thêm `EventPublished`, `TicketTypePriceChanged`...) → giữ vé chỉ đọc DB của Booking. Đổi lại: bản sao có thể **cũ** vài trăm ms.
5. **Không** — đó là distributed monolith: đổi schema `events` làm hỏng Booking, không deploy độc lập được, DB là điểm chết chung, không scale DB riêng. "Database per service" (#55) nghĩa là service khác **không đọc trực tiếp** dữ liệu của mình — chỉ qua API / event.

**Bảng TicketHub:**

| Chỗ gắn | Đang là | Tách thành service thì |
|---|---|---|
| Booking hỏi giá / trạng thái bán | Gọi method đồng bộ qua `IEventsModule` | HTTP / gRPC tới Events (chậm, có thể lỗi → timeout, retry, circuit breaker) **hoặc** bản sao dữ liệu trong Booking qua event |
| Booking gọi thanh toán | Gọi method đồng bộ qua `IPaymentModule` | HTTP tới Payment; timeout → "không rõ kết quả" (đã có Unknown + idempotency key — buổi #110) |
| Payment báo kết quả | Event trong process, handler chạy cùng request | Message qua broker (RabbitMQ #64–65) + Outbox (#68): Booking cập nhật **sau** |
| Events báo hạng vé mới | Event trong process | Message qua broker; Booking tạo tồn kho trễ một chút → giữ vé ngay sau khi tạo hạng vé có thể báo "not available" |

</details>

### C. Architecture test — TicketHub (buổi 55)

**Đã làm sẵn:** project `tests/TicketHub.ArchitectureTests` (xunit.v3, tham chiếu `TicketHub.Api` → thấy mọi assembly `TicketHub.*`), thêm vào `TicketHub.slnx`:
- Helper: `AllAssemblies` (nạp mọi assembly TicketHub), `ModuleAssemblies("Booking")`, `ForbiddenReferences(assembly, module)`, `SchemaOf<TContext>(...)`.
- **Test mẫu**: `Booking_uses_other_modules_only_through_contracts`.

**Bạn viết** (`TODO buổi #55`):
1. `Events_does_not_depend_on_any_other_module` — Events là upstream: không biết Booking / Payment, kể cả Contracts của họ.
2. `Payment_uses_other_modules_only_through_contracts`
3. `Each_DbContext_maps_only_its_own_schema`

Chạy: `dotnet test tests/TicketHub.ArchitectureTests` (không cần Docker).

### D. Sơ đồ service và dữ liệu (buổi 55 — kết quả của buổi)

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

### E. MessagingLab — thấy work queue, pub-sub, queue vs log (buổi 56)

**Đã làm sẵn:** `src/23_Microservices/MessagingLab` (console, không cần Docker):
- `MiniBroker` — mô phỏng RabbitMQ: exchange fanout, binding, queue, nhiều consumer chia vòng tròn, ack xong là xóa.
- `MiniLog` — mô phỏng Kafka: log chỉ ghi thêm, offset theo consumer group.
- `Program.cs` — 5 phần: (1) gọi đồng bộ khi Notification tắt, (2) work queue, (3) pub-sub, (4) bất đồng bộ khi Notification tắt, (5) log kiểu Kafka.

**Bạn viết** (`TODO buổi #56`):
1. `MiniBroker.Publish` — fanout: chép message vào mọi queue đã bind, trả về số queue nhận.
2. `MiniLog.Poll` — đọc từ offset của group tới cuối log, lưu offset mới, **không xóa**.

Chạy: `dotnet run --project src/23_Microservices/MessagingLab`. Chưa viết TODO thì phần 1 chạy xong, phần 2 dừng ở `NotImplementedException: TODO buổi #56 (bước 1)`.

### F. Note: luồng pub-sub và vai trò gateway trên TicketHub (buổi 56 — kết quả của buổi)

Phân loại các lời gọi giữa module của TicketHub (khi tách service) thành **đồng bộ** hay **event**, kèm lý do:

| Tình huống | Đồng bộ hay event? | Vì sao |
|---|---|---|
| Booking cần giá + trạng thái mở bán khi giữ vé | ? | ? |
| Booking trừ tiền khi khách bấm thanh toán | ? | ? |
| Events tạo hạng vé mới, Booking cần mở tồn kho | ? | ? |
| Đơn được xác nhận, cần gửi mail cho khách | ? | ? |
| Ban tổ chức hủy sự kiện | ? | ? |

Rồi vẽ (Mermaid) **luồng pub-sub `OrderConfirmed`** qua broker tới Notification (3 instance) và Analytics, và ghi 3–4 dòng: **gateway của TicketHub làm gì, không làm gì**.

**Đoán trước khi chạy / trả lời:**
1. Phần 2: 4 email, 2 worker cùng nghe queue `send-email`. Mỗi email được gửi mấy lần? Worker nào gửi email nào?
2. Phần 3: publish `order-1` vào exchange `order-confirmed` (bind với `notification` và `analytics`) → mấy queue nhận? Publish vào exchange `order-cancelled` chưa ai bind → message đi đâu?
3. Phần 4: Notification tắt, Booking xác nhận 3 đơn. Booking có lỗi như phần 1 không? Queue `notification` đang chờ mấy message? Bật Notification lại thì sao, sau đó queue còn mấy?
4. Phần 5: `notification` đọc 3 lần (giữa lần 1 và 2 có thêm `order-4`), rồi group **mới** `analytics` đọc — mỗi lần được gì? Nếu ở phần 3, queue `analytics` được bind **sau** khi publish `order-1` thì Analytics có nhận `order-1` không? Khác Kafka chỗ nào?
5. TicketHub: handler `PaymentSucceeded` của Booking ném exception (vd. DB của Booking lỗi). Request thanh toán trả gì? Bản ghi payment `Succeeded` còn trong DB không? Đơn ở trạng thái nào?
6. Booking gọi đồng bộ Events và Payment, mỗi service sẵn sàng 99,9%. Luồng mua vé (cần cả ba) sẵn sàng bao nhiêu %? Một tháng (~43.200 phút) chết thêm bao nhiêu phút so với một service?

<details>
<summary>Kết quả (mở sau khi tự chạy / tự nghĩ)</summary>

1. Mỗi email **đúng một lần** (đã thử): `worker-A gửi email-1`, `worker-B gửi email-2`, `worker-A gửi email-3`, `worker-B gửi email-4` — chia vòng tròn. Thêm worker = chia nhỏ việc, không nhân bản. (RabbitMQ thật cũng chia vòng tròn mặc định; với `prefetch` thì ai rảnh nhận trước.)
2. **2 queue** (đã thử: `Publish order-1 → 2 queue nhận`, rồi `notification nhận order-1`, `analytics nhận order-1`). Exchange không binding → **0**, message bị **bỏ** — RabbitMQ thật cũng vậy (trừ khi bật `mandatory` hoặc alternate exchange). Vì thế consumer phải khai báo queue + binding **trước** khi producer gửi.
3. **Không lỗi** (đã thử): 3 dòng `xác nhận xong (Booking không chờ Notification)`; Analytics vẫn nhận ngay; `Queue 'notification' đang chờ: 3 message`. Bật lại → nhận đủ `order-2`, `order-3`, `order-4`, rồi `còn: 0 message (ack xong là xóa)`. So với phần 1: cùng một sự cố, đồng bộ thì **mua vé lỗi**, bất đồng bộ thì **mail đến muộn**.
4. (đã thử) Lần 1 `[order-1, order-2, order-3]`, lần 2 `[order-4]`, lần 3 `[]`; `analytics` (group mới) `[order-1, order-2, order-3, order-4]`; `Log vẫn còn 4 message`. Bind queue **sau** khi publish → **không** nhận `order-1` (đã thử: `Publish order-1 → 1 queue nhận`, chỉ `notification nhận order-1`) — RabbitMQ thật cũng vậy. Khác Kafka: Kafka giữ log nên group mới đọc lại được quá khứ; RabbitMQ chỉ giao cho queue có mặt **lúc publish** và xóa sau ack.
5. *(Đọc code `InProcessIntegrationEventPublisher` + `PaymentService`)* Request **lỗi 500** (exception đi ngược qua `PublishAsync` → `PayAsync` → endpoint). Payment `Succeeded` **đã lưu** trước khi publish → vẫn còn. Đơn vẫn **Pending** → tiền đã trừ mà đơn chưa xác nhận, rồi job nhả vé có thể cho đơn hết hạn. Đó là giới hạn của bus trong process: không lưu event, không giao lại → #64 (broker giao lại khi consumer lỗi), #68 (Outbox).
6. `0,999³ = 0,997` → **≈ 99,7%**. Một service chết ~43 phút/tháng; cả chuỗi ~130 phút → thêm **~86 phút**/tháng. Chuỗi đồng bộ càng dài càng tụt — lý do chỉ gọi đồng bộ khi **thật sự cần câu trả lời ngay**.

**Bài mẫu 3.F:**

| Tình huống | Kiểu | Vì sao |
|---|---|---|
| Giá + trạng thái mở bán khi giữ vé | Đồng bộ (hoặc bản sao qua event) | Cần ngay để quyết định giữ vé; muốn bớt phụ thuộc Events thì Booking giữ bản sao giá / trạng thái cập nhật qua event (#55 — đổi lấy dữ liệu trễ) |
| Trừ tiền khi thanh toán | Đồng bộ | Khách đang chờ kết quả; không thể trả "đã nhận" rồi để khách đoán |
| Tạo hạng vé → mở tồn kho | Event `TicketTypeCreated` | Events không cần chờ Booking; Booking chậm vài giây không sao |
| Đơn xác nhận → gửi mail | Event `OrderConfirmed` | Mail đến muộn chấp nhận được; Notification chết không được làm hỏng mua vé |
| Hủy sự kiện | Event `EventCancelled` | Booking tự hủy đơn của mình, Payment tự hoàn tiền — Events không sửa dữ liệu người khác (#55) |

```mermaid
flowchart LR
    BK["Booking"] -- "publish OrderConfirmed" --> X["exchange order-confirmed"]
    X --> QN["queue notification"]
    X --> QA["queue analytics"]
    QN --> N1["Notification 1"]
    QN --> N2["Notification 2"]
    QN --> N3["Notification 3"]
    QA --> A["Analytics"]
```

- Pub-sub giữa **service** (Notification, Analytics mỗi bên một bản); work queue giữa **instance** (3 Notification chia nhau). Booking không biết ai nghe; thêm service nghe = thêm queue + binding.
- **Gateway TicketHub làm:** một địa chỉ cho web / mobile, định tuyến `/api/events/**` → Events, `/api/orders/**` → Booking, kiểm JWT từ Identity, rate limit endpoint giữ vé, gắn correlation id. **Không làm:** tính giá, kiểm tồn kho, gọi Payment — nghiệp vụ ở service.

</details>

**Review code TODO** (bạn viết, output khớp lời giải cả 5 phần): `Publish` đúng (không binding → 0; mỗi queue một bản). `Poll` đúng; gợi ý nhỏ: đặt tên `messages` (số nhiều), gọn hơn với `_offsets.GetValueOrDefault(group, 0)`.

> **Câu hỏi thêm:** (1) Trong `Poll`, lưu offset **trước** khi xử lý mà sập giữa chừng → message đó bị bỏ qua (**at-most-once**); xử lý xong **mới** lưu offset mà sập trước khi lưu → lần sau đọc lại (**at-least-once** → cần idempotent, #65). Kafka mặc định tự commit offset định kỳ; muốn at-least-once chắc chắn thì commit sau khi xử lý. (2) Xóa queue khi Notification tắt → 3 message trong queue mất theo, publish sau đó chỉ còn `analytics` nhận → mail không bao giờ gửi. Vì vậy queue của service phải **durable** và tồn tại độc lập với consumer; chỉ queue tạm (vd. mỗi instance nhận thông báo realtime) mới tự xóa.

**Bài làm 3.F** *(Claude làm theo yêu cầu)*

Phân loại lời gọi khi TicketHub tách service:

| Tình huống | Kiểu | Vì sao |
|---|---|---|
| Booking cần giá + trạng thái mở bán khi giữ vé | **Đồng bộ** | Phải biết ngay mới quyết định giữ được hay không. Muốn bớt phụ thuộc Events: Booking giữ bản sao giá / trạng thái cập nhật qua event — đổi lấy dữ liệu trễ vài giây (#55 2.L) |
| Booking trừ tiền khi khách bấm thanh toán | **Đồng bộ** | Khách đang chờ kết quả trên màn hình; cổng thanh toán cũng trả lời đồng bộ |
| Events tạo hạng vé mới → Booking mở tồn kho | **Event** `TicketTypeCreated` | Events không cần biết Booking làm gì; Booking chậm vài giây không ảnh hưởng ban tổ chức |
| Đơn xác nhận → gửi mail | **Event** `OrderConfirmed` | Mail muộn chấp nhận được; Notification chết không được làm hỏng việc mua vé (lab phần 1 vs 4) |
| Ban tổ chức hủy sự kiện | **Event** `EventCancelled` | Nhiều bên phản ứng (Booking hủy đơn, Payment hoàn tiền, Notification báo khách); Events không sửa dữ liệu của người khác |

Luồng pub-sub `OrderConfirmed` (từng bước, có ack):

```mermaid
sequenceDiagram
    participant BK as Booking
    participant X as Exchange order-confirmed
    participant QN as Queue notification
    participant QA as Queue analytics
    participant N as Notification x3
    participant A as Analytics
    BK->>BK: lưu đơn Confirmed
    BK->>X: publish OrderConfirmed
    X->>QN: chép một bản
    X->>QA: chép một bản
    BK-->>BK: trả 200 cho khách, không chờ
    QN->>N: giao cho 1 trong 3 instance
    N->>N: gửi mail
    N-->>QN: ack, message bị xóa
    QA->>A: giao
    A-->>QA: ack
```

- Giữa **service**: pub-sub — mỗi service một queue riêng, mỗi bên một bản; thêm service nghe = thêm queue + binding, Booking không sửa gì.
- Giữa **instance** của một service: work queue — 3 Notification chia nhau queue `notification`, scale bằng cách thêm instance.
- Chưa ack mà instance sập → broker giao lại cho instance khác (at-least-once) → gửi mail phải idempotent (#65). Lưu đơn xong mà sập trước khi publish → mất event → Outbox (#68).

Gateway của TicketHub:
- **Làm:** một địa chỉ cho web / mobile; định tuyến `/api/events/**`, `/api/organizer/**` → Events, `/api/orders/**` → Booking, `/connect/**` → Identity; kiểm JWT một lần ở cửa; rate limit endpoint giữ vé (chống spam giữ chỗ); gắn correlation id; CORS. Chạy ≥ 2 instance.
- **Không làm:** tính giá, kiểm tồn kho, quyết định thanh toán, gọi nối các service cho nghiệp vụ — mọi luật nghiệp vụ ở service; service vẫn tự kiểm quyền / scope của mình.

---

## 4. Bẫy thường gặp & Best Practices (Gotchas)

### A. Microservices vì "hiện đại" / vì CV (buổi 54)

Không có vấn đề cần giải (scale riêng, deploy riêng, nhiều team) → chỉ nhận cái giá. Bắt đầu modular monolith, tách khi có lý do đo được.

### B. Distributed monolith (buổi 54)

Chung DB, gọi nhau đồng bộ dây chuyền, deploy cùng lúc → chậm như microservices, cứng như monolith. Kiểm tra: "sửa một service có phải deploy service khác không?", "service có đọc bảng của service khác không?".

### C. Tách theo tầng kỹ thuật (buổi 54)

"API service", "Data service", "Validation service" → mọi tính năng chạm mọi service. Tách theo **năng lực nghiệp vụ** (Events, Booking, Payment).

### D. Tách quá nhỏ (nanoservice) (buổi 54)

Mỗi bảng / mỗi entity một service → một thao tác nghiệp vụ cần 5 lời gọi mạng, không transaction. Ranh giới = nhóm dữ liệu thay đổi cùng nhau (#55 — bounded context).

### E. Chuỗi gọi đồng bộ dài (buổi 54)

A → B → C → D: độ trễ cộng dồn, một service chết là cả chuỗi chết, xác suất thành công nhân dồn (4 service 99,9% → 99,6%). Ưu tiên event / bản sao dữ liệu, gọi đồng bộ có timeout + circuit breaker.

### F. Quên chi phí vận hành (buổi 54)

Không có CI/CD, log tập trung, tracing, health check → không ai biết request hỏng ở service nào. Chuẩn bị nền vận hành **trước** khi tách.

### G. Một model "dùng chung" cho mọi nơi (buổi 55)

`TicketType` / `User` chung cho cả hệ thống → phình field, mọi module sửa nó, đổi một chỗ hỏng chỗ khác. Mỗi context model riêng, nối bằng id.

### H. Chia một nghiệp vụ cần transaction cho hai service (buổi 55)

Tồn kho ở Events, đơn ở Booking → giữ vé không còn atomic → bán quá hoặc phải saga cho thao tác lẽ ra đơn giản. Dữ liệu phải nhất quán cùng nhau → cùng service.

### I. Khóa ngoại / JOIN chéo ranh giới (buổi 55)

`booking.order_items.ticket_type_id` có FK sang `events.ticket_types` → không tách DB được, xóa / đổi bên kia làm hỏng bên này. Chéo ranh giới chỉ giữ **id**, không FK.

### J. Shared kernel phình to (buổi 55)

Nhét DTO, entity, helper của mọi module vào `SharedKernel` "cho tiện" → mọi service phụ thuộc nhau qua nó. Chỉ để thứ thật sự chung và ổn định (`DomainException`, interface event).

### K. Ranh giới chỉ nằm trên giấy (buổi 55)

Luật trong `design.md` không ai kiểm → một `ProjectReference` "cho nhanh" là vỡ. Architecture test + review.

### L. Gọi đồng bộ cho mọi thứ (buổi 56)

A → B → C → D đều chờ nhau: độ sẵn sàng nhân, độ trễ cộng, một service chậm kéo cả chuỗi (và hết thread / connection) → "distributed monolith" (#54). Chỉ gọi đồng bộ khi cần câu trả lời ngay; còn lại dùng event hoặc bản sao dữ liệu.

### M. Dùng broker cho thứ cần câu trả lời ngay (buổi 56)

Gửi `GetPrice` qua queue rồi chờ queue trả lời → vẫn phải chờ, mà thêm broker, timeout, correlation id. Cần câu trả lời ngay thì gọi HTTP / gRPC thẳng.

### N. Coi "đã publish" là "đã xong" (buổi 56)

Publish thành công chỉ nghĩa là broker đã nhận. Consumer có thể lỗi, nhận trùng, nhận sai thứ tự; producer có thể sập giữa lưu DB và publish. → Idempotent consumer, retry / DLQ (#65), Outbox (#68).

### O. Dùng Kafka như RabbitMQ (và ngược lại) (buổi 56)

Kafka không có retry / DLQ / định tuyến sẵn như RabbitMQ, thứ tự chỉ trong partition, số consumer song song bị giới hạn bởi số partition. RabbitMQ không đọc lại được message cũ. Chọn theo nhu cầu (bảng 2.Q), không theo "cái nào nổi hơn".

### P. Nhét nghiệp vụ vào gateway / gateway một instance (buổi 56)

Tính giá, kiểm quyền theo dữ liệu đơn… trong gateway → mọi đội sửa chung một chỗ, deploy chung → mất lợi ích tách service. Gateway chỉ một instance → chết là cả hệ thống chết.

---

## 5. Câu hỏi tự vấn kiểm tra (Self-Check Q&A)

**Câu hỏi 1 (buổi 54): Microservices là gì — nêu các đặc điểm cốt lõi? Khác modular monolith (như TicketHub hiện tại) ở đâu?**

- **Trả lời**:
  - **Microservices**: một ứng dụng gồm nhiều service nhỏ, mỗi service: (1) một **năng lực nghiệp vụ** (Events, Booking, Payment — không tách theo tầng kỹ thuật); (2) **deploy độc lập**; (3) **sở hữu dữ liệu riêng** — database per service, service khác không đọc thẳng, chỉ qua API / event; (4) giao tiếp **qua mạng** (HTTP / gRPC đồng bộ, message broker bất đồng bộ); (5) **một team** sở hữu từ code tới vận hành. Cốt lõi là **độc lập**; "nhỏ" chỉ là hệ quả.
  - **Khác modular monolith** (TicketHub hiện tại):
    - Deploy: modular monolith **một** process, một lần deploy; microservices mỗi service deploy riêng.
    - Gọi nhau: TicketHub gọi **method** qua `Contracts` (`IEventsModule`, `IPaymentModule` — 0,05 µs, không lỗi mạng) và event **trong process**; microservices gọi qua mạng (~4000× chậm hơn ngay trên localhost, có thể lỗi) và broker.
    - Dữ liệu: TicketHub **một database, mỗi module một schema** (`events`, `booking`, `payment`), vẫn có thể dùng transaction chung; microservices mỗi service một DB, **không** transaction chung → eventual consistency, Outbox, saga.
    - Giống nhau: cả hai đều có **ranh giới chặt** theo nghiệp vụ (module chỉ nói chuyện qua contract / event, không đọc bảng của nhau) — vì vậy modular monolith là bước đệm: tách sau này chủ yếu là đổi cách vận chuyển.
  - *Nhận xét:* đúng và đủ năm đặc điểm cốt lõi. Thiếu vế thứ hai: so sánh với modular monolith (một lần deploy, gọi method trong process, một DB nhiều schema / transaction chung — giống nhau ở ranh giới chặt).

**Câu hỏi 2 (buổi 54): Microservices đem lại gì và phải trả giá gì? Kể bằng số đo / ví dụ cụ thể trên TicketHub.**

- **Trả lời**:
  - **Lợi ích — mỗi cái kèm điều kiện**:
    - **Deploy độc lập**: sửa Payment không deploy lại Events — *chỉ khi* API giữa service có version, tương thích ngược.
    - **Scale riêng phần nóng**: lúc mở bán vé concert Booking chịu tải gấp nhiều lần Events → chỉ thêm instance Booking — *chỉ khi* Booking không phải hỏi Events mỗi request.
    - **Cô lập lỗi**: Payment chết, khách vẫn xem sự kiện — *chỉ khi* có timeout, circuit breaker, fallback (#41).
    - **Team tự chủ**, **công nghệ khác nhau** (Search dùng Elasticsearch) — *chỉ khi* có nhiều team / lý do thật.
  - **Cái giá**:
    - **Mạng**: `NetworkCostLab` — gọi method 0,049 µs, HTTP ngay trên localhost 214 µs (~4400×); giữa các máy thêm ~0,5–1 ms. Service bên kia tắt → `HttpRequestException ... actively refused` — loại lỗi monolith không có. Chuỗi gọi đồng bộ: độ trễ cộng dồn, xác suất thành công nhân dồn.
    - **Dữ liệu phân tán**: không transaction chung. TicketHub hôm nay: `/pay` trả `Confirmed` ngay vì handler chạy cùng request; tách Payment → response `Pending`, lát sau mới `Confirmed` (eventual consistency); lỗi giữa chừng (đã trừ tiền, Booking chưa nhận event) → cần Outbox (#68), saga (#69), consumer idempotent. Không `JOIN` qua service (báo cáo doanh số kèm tên sự kiện phải gọi Events / giữ bản sao).
    - **Vận hành**: N service = N pipeline CI/CD, N lần deploy, log rải rác → cần log tập trung, distributed tracing (#71), health check, version API, contract test; thêm hạ tầng: broker, gateway, orchestration.
    - **Tổ chức**: Conway's law — ranh giới service lệch ranh giới team → mỗi thay đổi cần nhiều team phối hợp.
  - *Nhận xét:* đúng danh sách lợi ích và hai cái giá đầu (mạng, dữ liệu phân tán). Thiếu: **điều kiện** để có từng lợi ích, **số đo / ví dụ TicketHub** (đề bài yêu cầu — 214 µs vs 0,049 µs, `/pay` từ `Confirmed` thành `Pending`), và hai cái giá vận hành + tổ chức. Đây chính là chỗ phân biệt câu trả lời có đánh đổi với câu sáo rỗng.

**Câu hỏi 3 (buổi 54): Khi nào KHÔNG nên dùng microservices? Nếu phỏng vấn hỏi "vì sao project của bạn dùng microservices?", bạn trả lời thế nào?**

- **Trả lời**:
  - **Không nên dùng khi**:
    - **Team nhỏ** (1–5 người): không có lợi ích "team tự chủ", chỉ gánh thêm vận hành.
    - **Domain chưa rõ** (sản phẩm mới, MVP): ranh giới còn đổi → tách sai thì sửa qua mạng rất đắt (chuyển dữ liệu giữa DB, đổi API nhiều service).
    - **Chưa có nền vận hành**: CI/CD tự động, container, log tập trung, tracing, monitoring.
    - **Không có nhu cầu đo được**: không cần scale riêng, deploy riêng, cô lập lỗi.
    - Nếu chỉ làm được **distributed monolith** (chung DB, gọi đồng bộ dây chuyền, deploy cùng lúc) → tệ hơn monolith.
  - **Trả lời phỏng vấn** — thật thà về mục đích học, nhưng cho thấy hiểu đánh đổi và quyết định có kiểm soát:
    > "Về quy mô thì TicketHub không *cần* microservices — một người làm, tải nhỏ; một monolith là đủ. Em dùng nó làm bài toán để luyện các vấn đề thật của hệ phân tán. Vì vậy em bắt đầu bằng **modular monolith**: mỗi module một schema, chỉ gọi nhau qua contract và integration event, có test cho từng luồng. Rồi em tách dần theo kiểu strangler fig, bắt đầu từ Notification vì nó ít phụ thuộc nhất. Khi tách em gặp đúng các cái giá đã đo được: gọi HTTP chậm hơn gọi method khoảng 4000 lần ngay trên localhost; thanh toán không còn transaction chung nên đơn hàng chuyển sang eventual consistency, cần Outbox và consumer idempotent; phải thêm tracing để theo request qua nhiều service. Ở dự án thật, em sẽ chỉ tách khi có lý do đo được — một phần cần scale riêng hoặc nhiều team cần deploy độc lập."
  - Vì sao không chỉ nói "để học công nghệ mới": người phỏng vấn nghe thành "chọn kiến trúc vì CV". Câu trả lời tốt cho thấy (1) biết nó **không** cần thiết ở quy mô này, (2) giảm rủi ro bằng modular monolith trước, (3) kể được cái giá cụ thể đã gặp, (4) biết điều kiện để dùng ở dự án thật.
  - *Nhận xét:* đúng hai điều kiện (nghiệp vụ đơn giản, team ít người). Thiếu: domain chưa rõ, chưa có nền vận hành, không có nhu cầu scale / deploy riêng, distributed monolith. Phần phỏng vấn trung thực nhưng chỉ dừng ở "muốn học công nghệ mới" → dễ bị hiểu là chọn kiến trúc vì CV; cần kèm cách giảm rủi ro (modular monolith trước, tách dần) và đánh đổi đã gặp.

**Câu hỏi 4 (buổi 55): Bounded context và ubiquitous language là gì? Cho ví dụ trên TicketHub về cùng một từ mà mỗi ngữ cảnh hiểu khác nhau.**

- **Trả lời**:
  - **Bounded context:** vùng mà trong đó một từ có đúng một nghĩa và một model; sang ngữ cảnh khác, cùng từ đó có thể mang nghĩa khác hoặc model khác.
  - **Ubiquitous language:** team và chuyên gia nghiệp vụ dùng chung một bộ từ, và code cũng đặt tên đúng theo bộ từ đó.
  - **Ví dụ "hạng vé":** ở Events là `TicketType` (tên, giá, số phát hành — thứ ban tổ chức định nghĩa); ở Booking là `TicketInventory` (`Reserved`, `Sold`, còn bao nhiêu — thứ khách giữ / mua) cộng snapshot tên + giá trong `OrderItem`. Hai bên nối với nhau chỉ bằng `ticket_type_id`.
  - *Nhận xét:* Đúng cả hai định nghĩa và ví dụ chuẩn. Bổ sung: (1) ubiquitous language chỉ "phổ quát" **bên trong** một bounded context — không cố ép cả hệ thống dùng một nghĩa; ranh giới context chính là chỗ ngôn ngữ đổi nghĩa. (2) Ví dụ nên nói thêm **mỗi bên quan tâm thuộc tính gì** (Events: giá, số phát hành; Booking: đã giữ, đã bán) và **nối bằng id**, không dùng chung một class `TicketType` — đó là lý do tách model chứ không chỉ đổi tên. Ví dụ khác: "khách hàng" ở Identity là tài khoản đăng nhập, ở Booking chỉ là `customer_id = sub`.

**Câu hỏi 5 (buổi 55): Database per service nghĩa là gì, có những mức nào, TicketHub đang ở mức nào? Khi Booking cần dữ liệu của Events thì có những cách nào — đánh đổi của từng cách?**

- **Trả lời**:
  - **Database per service:** dữ liệu của service là riêng tư — service khác không đọc / ghi thẳng, chỉ qua API hoặc event của chính service sở hữu.
  - **Các mức** (cách ly tăng dần): bảng riêng trong DB chung → **schema riêng trong DB chung** → database riêng cùng máy chủ → máy chủ DB riêng. **TicketHub đang ở mức schema riêng** (`booking`, `events`, `payment` trong cùng DB `tickethub`), không FK chéo schema, test `Each_DbContext_maps_only_its_own_schema` giữ luật này.
  - **Các cách lấy dữ liệu của Events và đánh đổi:**

  | Cách | Được | Mất |
  |---|---|---|
  | Gọi API đồng bộ (Booking hỏi giá, trạng thái bán) | Luôn mới nhất, đơn giản | Phụ thuộc lúc chạy: Events chết / chậm → giữ vé chết / chậm theo; thêm độ trễ mạng |
  | Bản sao qua event (Booking giữ bảng `ticket_types` riêng, cập nhật khi nghe event) | Tự chủ, đọc nhanh, Events chết vẫn chạy | Dữ liệu trễ (eventual consistency), phải xử lý event trùng / mất / sai thứ tự |
  | Snapshot (chép giá vào `order_items` lúc giữ) | Đúng nghiệp vụ lịch sử, không cần đồng bộ lại | Chỉ hợp với dữ liệu "chụp tại thời điểm", không dùng để đọc giá hiện tại |
  | Ghép ở Gateway / BFF (gọi hai service rồi ghép cho màn hình) | Service không biết nhau, hợp màn hình đọc nhiều nguồn | Chỉ để **hiển thị**; nhiều lời gọi, một bên lỗi thì màn hình thiếu; không dùng cho quyết định nghiệp vụ |

  - *Nhận xét:* Định nghĩa đúng, đủ 4 cách. Hai chỗ cần sửa: (1) mức 2 là **schema riêng trong DB chung** (không phải "trong DB riêng" — DB riêng là mức 3); (2) chưa trả lời **TicketHub đang ở mức nào** (schema riêng) và **đánh đổi** từng cách — phần quan trọng nhất khi phỏng vấn, xem bảng trên. Câu chốt dễ nhớ: *API = mới nhưng phụ thuộc; bản sao = tự chủ nhưng trễ; snapshot = đúng lịch sử; ghép ở gateway = chỉ để hiển thị.*

**Câu hỏi 6 (buổi 55): Vì sao số vé còn (`TicketInventory`) thuộc Booking chứ không thuộc Events? Rút ra nguyên tắc chọn ranh giới service.**

- **Trả lời**:
  - Lý do quyết định là **transaction**, không phải "ai dùng thì người đó giữ" (Events cũng quan tâm số vé: số phát hành, hiển thị còn / hết vé). Giữ vé = kiểm số còn + tăng `Reserved` + tạo đơn — ba việc phải thành công **cùng nhau** trong **một** transaction (khóa lạc quan `xmin` chống bán quá) → tồn kho phải ở cùng service với đơn.
  - Nếu tồn kho ở Events, đơn ở Booking → mỗi lần giữ vé sửa dữ liệu ở **hai** service → không còn transaction chung → hoặc bán quá, hoặc phải saga / bù trừ cho một thao tác lẽ ra đơn giản (bẫy 4.H). Events vẫn biết "còn vé hay không" qua event hoặc hỏi Booking — hiển thị trễ vài giây không sao.
  - **Nguyên tắc chọn ranh giới:** dữ liệu phải **nhất quán ngay cùng nhau** (một bất biến, một transaction) thì ở **cùng** service; chỉ cắt ở chỗ **chấp nhận được nhất quán sau** và ít gọi qua lại. Ranh giới theo **nghiệp vụ / bất biến**, không theo bảng hay theo danh từ.
  - *Nhận xét:* đúng một nửa — mới nêu "Booking cần, Events không quan tâm". Thiếu lý do quyết định (một transaction cho kiểm + trừ + tạo đơn) và nguyên tắc rút ra.

**Câu hỏi 7 (buổi 56): Giao tiếp đồng bộ và bất đồng bộ khác nhau thế nào? Cái giá của từng kiểu, và khi nào chọn kiểu nào — cho ví dụ trên TicketHub.**

- **Trả lời** *(Claude trả lời theo yêu cầu)*:
  - **Đồng bộ:** bên gọi gửi request và **chờ** response (HTTP, gRPC). Cái giá: phụ thuộc lúc chạy — bên kia chết / chậm thì mình chết / chậm theo; độ sẵn sàng của chuỗi **nhân** lại (3 service 99,9% → ~99,7%), độ trễ **cộng** dồn. Được: đơn giản, có câu trả lời ngay, nhất quán tức thì, dễ debug.
  - **Bất đồng bộ:** bên gửi đưa message cho broker rồi **đi tiếp**; bên nhận xử lý khi rảnh. Được: bên nhận tắt không ảnh hưởng bên gửi (message chờ trong queue), dễ thêm bên nghe, dàn tải lúc cao điểm. Cái giá: nhất quán sau; message trùng / sai thứ tự / mất nếu không cẩn thận (idempotent, Outbox); thêm broker phải vận hành; khó trace hơn.
  - **Chọn:** cần câu trả lời **ngay** để đi bước tiếp → đồng bộ (Booking hỏi giá khi giữ vé, gọi Payment khi thanh toán). Báo "**đã xảy ra**" để bên khác tự phản ứng, hoặc việc chậm không cần người dùng chờ → bất đồng bộ (`TicketTypeCreated`, `OrderConfirmed` → gửi mail, `EventCancelled`).
  - Lưu ý TicketHub: `IIntegrationEventPublisher` hiện chạy **trong process, tuần tự** → hình thức là event nhưng khi chạy vẫn đồng bộ (handler lỗi thì request lỗi, payment đã lưu mà đơn vẫn Pending). Thay bằng RabbitMQ ở #64 mới thật sự bất đồng bộ.

**Câu hỏi 8 (buổi 56): Work queue và pub-sub khác nhau thế nào? RabbitMQ và Kafka khác nhau ở đâu, khi nào chọn cái nào?**

- **Trả lời** *(Claude trả lời theo yêu cầu)*:
  - **Work queue:** nhiều consumer cùng **một** queue → mỗi message chỉ **một** consumer xử lý (lab: A gửi 1, 3; B gửi 2, 4) — dùng để scale một service. **Pub-sub:** mỗi service **một queue riêng** gắn vào cùng exchange → **mỗi service một bản** — nhiều bên phản ứng với cùng một event mà bên phát không biết họ. Thực tế kết hợp: pub-sub giữa các service, work queue giữa các instance của một service.
  - **RabbitMQ:** broker "thông minh" — exchange + binding định tuyến (fanout / direct / topic), đẩy message cho consumer, **ack xong là xóa**; có sẵn retry, dead-letter; queue tạo sau không nhận message cũ.
  - **Kafka:** log chỉ ghi thêm, chia partition; consumer **kéo** theo offset của group; **đọc không xóa**, giữ theo retention → group mới đọc lại từ đầu (lab: analytics đọc đủ 4); thứ tự chỉ trong một partition; chịu lưu lượng rất lớn.
  - **Chọn:** command / event nghiệp vụ giữa các service, cần retry / DLQ / định tuyến linh hoạt → **RabbitMQ** (+ MassTransit) — TicketHub dùng cái này. Luồng sự kiện lưu lượng lớn, cần lưu lâu và nhiều hệ đọc lại (phân tích, đồng bộ dữ liệu, event sourcing) → **Kafka**.

**Câu hỏi 9 (buổi 56): API Gateway làm những việc gì, không nên làm gì? So sánh ngắn Ocelot và YARP.**

- **Trả lời** *(Claude trả lời theo yêu cầu)*:
  - **Làm** (việc chung, không nghiệp vụ): một cửa vào duy nhất cho client; **định tuyến** theo đường dẫn tới service, ẩn cấu trúc bên trong (tách / gộp service không đổi URL client); **kiểm token** ở cửa, CORS, **rate limiting**, TLS termination; **ghép** response nhiều service cho một màn hình (aggregation / BFF); gắn correlation id, log truy cập, cache response công khai.
  - **Không làm:** nghiệp vụ (tính giá, kiểm tồn kho, điều phối thanh toán) — gateway sẽ thành "monolith mới ở cửa", mọi đội phải sửa và deploy chung. Không thay việc service tự kiểm quyền / scope. Không chạy một instance (điểm chết duy nhất) — chạy nhiều instance sau load balancer.
  - **Ocelot:** thư viện gateway cộng đồng, cấu hình `ocelot.json` (Upstream → Downstream), có sẵn aggregation, rate limit, QoS. **YARP:** thư viện reverse proxy của Microsoft, cấu hình `ReverseProxy` (Routes / Clusters), hiệu năng cao, tùy biến bằng code + middleware ASP.NET Core (auth, rate limiter có sẵn); được khuyên cho dự án mới — TicketHub dùng YARP ở #66.

---

## 6. Các buổi trong mục

- [x] **Buổi 54:** ⭐ Microservices: khái niệm, ưu nhược điểm, khi nào KHÔNG nên dùng; so sánh với modular monolith *(mục 2.A–G, 3.A–B, 4.A–F · lab NetworkCostLab)*
- [x] **Buổi 55:** ⭐ Thiết kế tách service cho project: bounded context (DDD cơ bản), database per service, ranh giới dữ liệu *(mục 2.H–M, 3.C–D, 4.G–K · làm trên TicketHub)*
- [x] **Buổi 56:** ⭐ Giao tiếp đồng bộ vs bất đồng bộ. Message Broker (RabbitMQ, Kafka) và API Gateway (Ocelot, YARP) mức khái niệm *(mục 2.N–T, 3.E–F, 4.L–P · lab MessagingLab)*
