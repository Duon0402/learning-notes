# Microservices — Nền tảng — Sổ tay tra cứu (Mục 23)

> **Dùng khi:** cần nhớ lại microservices là gì, đánh đổi so với (modular) monolith, cách tìm ranh giới service, chọn đồng bộ / bất đồng bộ, RabbitMQ / Kafka / API Gateway ở mức khái niệm, ôn phỏng vấn.
> **Phiên bản:** .NET 10 · `xunit.v3` 4.0.2 (architecture test, không cần Docker) · RabbitMQ / Kafka / YARP ở mức khái niệm — làm thật ở #64–66.
> **Bài học đầy đủ + số đo thật:** [README.md](README.md) · **Code thật:** lab [NetworkCostLab](NetworkCostLab) (cổng 5401), [MessagingLab](MessagingLab) trong thư mục này; TicketHub — `tests/TicketHub.ArchitectureTests`, `docs/design.md`, `src/Shared/TicketHub.SharedKernel` (`IIntegrationEventPublisher`).

## Mục lục

- [0. Tra nhanh](#0-tra-nhanh)
- **Khái niệm**
  - [1. Microservices là gì](#1-microservices-là-gì)
  - [2. Monolith, modular monolith, microservices](#2-monolith-modular-monolith-microservices)
  - [3. Lợi ích — kèm điều kiện](#3-lợi-ích--kèm-điều-kiện)
  - [4. Cái giá: mạng, dữ liệu, vận hành, tổ chức](#4-cái-giá-mạng-dữ-liệu-vận-hành-tổ-chức)
  - [5. Khi nào không dùng, distributed monolith](#5-khi-nào-không-dùng-distributed-monolith)
  - [6. Modular monolith là bước đệm, strangler fig](#6-modular-monolith-là-bước-đệm-strangler-fig)
  - [7. Bounded context và ubiquitous language](#7-bounded-context-và-ubiquitous-language)
  - [8. Context map](#8-context-map)
  - [9. Tìm ranh giới service, aggregate](#9-tìm-ranh-giới-service-aggregate)
  - [10. Database per service](#10-database-per-service)
  - [11. Lấy dữ liệu của service khác](#11-lấy-dữ-liệu-của-service-khác)
  - [12. Đồng bộ và bất đồng bộ](#12-đồng-bộ-và-bất-đồng-bộ)
  - [13. Message broker: work queue và pub-sub](#13-message-broker-work-queue-và-pub-sub)
  - [14. RabbitMQ và Kafka](#14-rabbitmq-và-kafka)
  - [15. Bảo đảm giao message](#15-bảo-đảm-giao-message)
  - [16. API Gateway, BFF](#16-api-gateway-bff)
  - [17. Các mẫu đi kèm khi tách service](#17-các-mẫu-đi-kèm-khi-tách-service)
- **Thực hành**
  - [18. Architecture test (TicketHub)](#18-architecture-test-tickethub)
  - [19. Lab NetworkCostLab và MessagingLab](#19-lab-networkcostlab-và-messaginglab)
  - [20. TicketHub: phân loại lời gọi và sơ đồ service](#20-tickethub-phân-loại-lời-gọi-và-sơ-đồ-service)
  - [21. YARP và Ocelot: cấu hình mẫu](#21-yarp-và-ocelot-cấu-hình-mẫu)
- **Tra cứu**
  - [22. Bảng chọn nhanh](#22-bảng-chọn-nhanh)
  - [23. Khung trả lời "vì sao dùng microservices"](#23-khung-trả-lời-vì-sao-dùng-microservices)
  - [24. Bẫy hay gặp](#24-bẫy-hay-gặp)
  - [25. Câu hỏi phỏng vấn](#25-câu-hỏi-phỏng-vấn)
  - [26. Nguồn](#26-nguồn)

---

## 0. Tra nhanh

| Cần làm gì | Cách / API / cú pháp | Xem |
|---|---|---|
| Nói microservices là gì trong 1 câu | Nhiều service theo năng lực nghiệp vụ, deploy độc lập, sở hữu dữ liệu riêng, nói chuyện qua mạng, một team sở hữu | [1](#1-microservices-là-gì) |
| Kiểm tra có phải distributed monolith | "Sửa một service có phải deploy service khác?" · "Service có đọc bảng của service khác?" | [5](#5-khi-nào-không-dùng-distributed-monolith) |
| Chọn ranh giới service | Dữ liệu phải đúng **trong một transaction** → cùng service; chỉ cắt chỗ chấp nhận nhất quán sau | [9](#9-tìm-ranh-giới-service-aggregate) |
| Booking cần dữ liệu của Events | API (mới nhưng phụ thuộc) · bản sao qua event (tự chủ nhưng trễ) · snapshot · ghép ở gateway | [11](#11-lấy-dữ-liệu-của-service-khác) |
| Chọn đồng bộ hay message | Cần câu trả lời **ngay** → HTTP / gRPC; báo "**đã xảy ra**" / việc chậm → message | [12](#12-đồng-bộ-và-bất-đồng-bộ) |
| Mỗi service nhận một bản event | Pub-sub: mỗi service một queue riêng bind vào cùng exchange | [13](#13-message-broker-work-queue-và-pub-sub) |
| Scale một consumer | Work queue: nhiều instance cùng một queue | [13](#13-message-broker-work-queue-và-pub-sub) |
| Cần đọc lại event cũ | Kafka (log, group mới đọc từ đầu); RabbitMQ không đọc lại được | [14](#14-rabbitmq-và-kafka) |
| Không mất event khi lưu DB rồi publish | Transactional Outbox (#68) | [17](#17-các-mẫu-đi-kèm-khi-tách-service) |
| Transaction trải nhiều service | Saga (choreography / orchestration) + compensating action (#69) | [17](#17-các-mẫu-đi-kèm-khi-tách-service) |
| Chống xử lý trùng | Consumer idempotent / Inbox (#65) | [15](#15-bảo-đảm-giao-message) |
| Giữ luật ranh giới tự động | Architecture test: `GetReferencedAssemblies()`, schema của DbContext | [18](#18-architecture-test-tickethub) |
| Gateway cho dự án .NET mới | YARP: `AddReverseProxy().LoadFromConfig(...)` + `MapReverseProxy()` | [21](#21-yarp-và-ocelot-cấu-hình-mẫu) |
| Tính độ sẵn sàng chuỗi gọi đồng bộ | Nhân lại: `0,999³ ≈ 99,7%` | [12](#12-đồng-bộ-và-bất-đồng-bộ) |

---

## 1. Microservices là gì

**Là gì** — Một ứng dụng gồm nhiều service nhỏ; cốt lõi là **độc lập** (deploy, dữ liệu, team), "nhỏ" chỉ là hệ quả.

| Đặc điểm | Nghĩa là | Không phải |
|---|---|---|
| Theo **năng lực nghiệp vụ** | Events, Booking, Payment — mỗi service một việc của doanh nghiệp | Tách theo tầng kỹ thuật (API service, DB service) |
| **Deploy độc lập** | Sửa Payment → build, test, deploy riêng Payment | Nhiều project nhưng luôn deploy cùng lúc |
| **Sở hữu dữ liệu riêng** | Chỉ Booking đọc / ghi bảng Booking; service khác qua API / event | Nhiều service dùng chung một database |
| Giao tiếp **qua mạng** | HTTP / gRPC (đồng bộ), message broker (bất đồng bộ) | Gọi method trong cùng process |
| Một **team** sở hữu | Chịu trách nhiệm từ code tới vận hành | Một team ôm 15 service |

→ README [2.A](README.md#a-microservices-là-gì-buổi-54)

## 2. Monolith, modular monolith, microservices

| | Monolith | Modular monolith | Microservices |
|---|---|---|---|
| Đơn vị deploy | Một | **Một** | Nhiều |
| Ranh giới bên trong | Lỏng — class nào gọi class nào cũng được | **Chặt** — chỉ qua contract / event | Chặt — qua mạng |
| Database | Một, bảng dùng chung | Một DB, **mỗi module một schema**, không đọc chéo | Mỗi service một DB |
| Gọi nhau | Method | Method qua interface `*.Contracts` | HTTP / gRPC / message |
| Transaction chung | Có | Có (cùng DB) | **Không** |

**Ví dụ** — TicketHub hiện là **modular monolith**:
- Module Events, Booking, Payment (+ Notification); mỗi module một schema PostgreSQL (`events`, `booking`, `payment`) và một DbContext.
- Gọi qua `*.Contracts`: Booking → `IEventsModule.GetTicketTypesForBookingAsync` (giá, trạng thái bán), Booking → `IPaymentModule.PayAsync`.
- Event giữa module (#110): `TicketTypeCreated` (Events → Booking tạo tồn kho), `PaymentSucceeded` / `PaymentFailed` (Payment → Booking) — bus **trong process**.
- Một process, một lần deploy.

→ README [2.B](README.md#b-monolith-modular-monolith-microservices-buổi-54)

## 3. Lợi ích — kèm điều kiện

**Là gì** — Mỗi lợi ích chỉ có khi thỏa điều kiện; không có điều kiện thì chỉ còn cái giá.

| Lợi ích | Ví dụ TicketHub | Chỉ có khi |
|---|---|---|
| Deploy độc lập | Sửa Payment không deploy lại Events | API có version, tương thích ngược |
| Scale riêng phần nóng | Mở bán vé concert: Booking chịu tải gấp nhiều lần Events | Phần nóng không phải chờ service khác mỗi request |
| Cô lập lỗi | Payment chết, khách vẫn xem sự kiện | Gọi nhau có timeout, circuit breaker, fallback (#41) |
| Team tự chủ | Team Payment tự chọn lịch release | Có nhiều team; một người thì không có lợi ích này |
| Công nghệ khác nhau | Search dùng Elasticsearch | Có lý do thật, không chỉ vì thích |

→ README [2.C](README.md#c-lợi-ích--và-điều-kiện-để-có-được-buổi-54)

## 4. Cái giá: mạng, dữ liệu, vận hành, tổ chức

| Cái giá | Cụ thể |
|---|---|
| **Mạng** | Chậm hơn và **có thể hỏng**. Lab `NetworkCostLab` (Release, đo thật): gọi method **0,058 µs**, HTTP + JSON localhost **228 µs** → **~4000×** (lần chạy khác 0,049 µs vs 288 µs — số dao động, bậc độ lớn giữ nguyên). Giữa các máy thêm cỡ 0,5–1 ms. Service tắt → `HttpRequestException: No connection could be made because the target machine actively refused it` — monolith không có loại lỗi này |
| **Dữ liệu phân tán** | Không transaction chung. Hôm nay `/pay` trả `Confirmed` ngay (handler chạy cùng request); tách Payment → `Pending`, lát sau mới `Confirmed` = **eventual consistency**; đã trừ tiền mà Booking chưa nhận event → Outbox (#68), saga (#69), consumer idempotent. Không `JOIN` qua service |
| **Vận hành** | N pipeline CI/CD, N deploy, N bộ log → log tập trung + **distributed tracing** (#71), version API, contract test, broker, gateway, orchestration (#73) |
| **Tổ chức** | **Conway's law**: kiến trúc phản chiếu cấu trúc giao tiếp của tổ chức. Service lệch ranh giới team → mỗi thay đổi cần nhiều team họp |

**8 ngộ nhận về hệ phân tán** (fallacies of distributed computing) — đều **sai**: mạng luôn chạy · độ trễ bằng 0 · băng thông vô hạn · mạng an toàn · cấu trúc mạng không đổi · có một người quản trị · chi phí truyền bằng 0 · mạng đồng nhất.

**Lưu ý** — Thời gian gọi HTTP đi vào: serialize JSON, tạo request, network stack (loopback), Kestrel parse, routing, handler, serialize response, deserialize.

→ README [2.D](README.md#d-cái-giá-buổi-54), [3.B](README.md#b-soi-tickethub-tách-thì-cái-gì-đổi-buổi-54)

## 5. Khi nào không dùng, distributed monolith

**Không nên dùng khi**
- **Team nhỏ** (1–5 người): không có lợi ích "team tự chủ", chỉ gánh vận hành.
- **Domain chưa rõ** (MVP): ranh giới còn đổi → tách sai thì sửa qua mạng rất đắt (chuyển dữ liệu giữa DB, đổi API nhiều service).
- **Chưa có nền vận hành**: CI/CD tự động, container, log tập trung, tracing, monitoring.
- **Không có nhu cầu đo được**: scale riêng, deploy riêng, cô lập lỗi.

**Distributed monolith** (tệ nhất của cả hai) — nhiều service nhưng **chung DB**, gọi đồng bộ dây chuyền, phải **deploy cùng lúc** → chậm như microservices, cứng như monolith.

**Ví dụ** — Tách 3 service nhưng vẫn chung DB `tickethub`, Booking `JOIN` sang `events.events` "cho nhanh" → **không** phải microservices: đổi schema `events` làm hỏng Booking, không deploy độc lập, DB là điểm chết chung.

→ README [2.E](README.md#e-khi-nào-không-nên-dùng-buổi-54)

## 6. Modular monolith là bước đệm, strangler fig

**Là gì**
- Bắt đầu bằng modular monolith: ranh giới module = ranh giới service tương lai; luật "mỗi module một schema, chỉ gọi qua Contracts / event" giữ cho việc tách **chỉ là đổi cách vận chuyển** (method → HTTP, bus trong process → broker).
- Tách **khi có lý do đo được**: một module cần scale riêng, deploy riêng, team riêng.
- **Strangler fig**: dựng service mới, chuyển dần traffic sang (qua gateway), phần cũ teo dần — thay vì viết lại toàn bộ một lần.

**Sơ đồ** — thứ tự tách TicketHub dự kiến: phần ít phụ thuộc, ranh giới rõ trước.

```mermaid
flowchart LR
    M["Modular monolith"] --> N["Tách Notification: chỉ nghe event (#62)"]
    N --> P["Tách Payment"]
    P --> EB["Tách Events / Booking: gọi nhau mỗi lần giữ vé, sau cùng"]
```

→ README [2.F](README.md#f-modular-monolith-là-bước-đệm-buổi-54)

## 7. Bounded context và ubiquitous language

**Là gì**
- **Ubiquitous language**: team và chuyên gia nghiệp vụ dùng **cùng một bộ từ**, code đặt tên đúng theo từ đó (`Order.Confirm`, `TicketInventory.Reserve`, không phải `UpdateStatus(2)`). Chỉ "chung" **bên trong** một context.
- **Bounded context**: vùng mà một từ có **đúng một nghĩa, một model**. Sang context khác, cùng từ có thể nghĩa khác → model khác, nối bằng **id** (không khóa ngoại chéo).

**Ví dụ** — cùng một từ trong TicketHub:

| Từ | Events | Booking | Payment / khác |
|---|---|---|---|
| **Hạng vé** | `TicketType`: tên, giá, **số lượng phát hành** | `TicketInventory`: `Reserved`, `Sold`, `Available`, `xmin`; `OrderItem`: **snapshot** tên + giá lúc đặt | — |
| **Người dùng** | `Organizer` (`identity_sub`, `display_name`) — vai trò **của app** | `customer_id` (= `sub`) + `customer_email` (bản sao lúc đặt) | Identity: tài khoản, mật khẩu, đăng nhập |
| **Đơn hàng** | — | `Order` đủ vòng đời: Pending → Confirmed / Expired / PaymentFailed / Cancelled | `Payment` chỉ biết `orderId` + `amount` + idempotency key |

**Lưu ý** — Một class `TicketType` / `User` "dùng chung cho cả hệ thống" sẽ phình field, mọi module sửa nó → gắn chặt nhau.

→ README [2.H](README.md#h-bounded-context-và-ubiquitous-language-buổi-55)

## 8. Context map

| Quan hệ | Nghĩa | TicketHub |
|---|---|---|
| Upstream / downstream | Downstream phụ thuộc dữ liệu upstream; upstream không biết downstream | Events (upstream) → Booking; Payment phát kết quả, Booking nghe |
| Published language | Hợp đồng upstream cam kết giữ ổn định | `*.Contracts`: `IEventsModule`, `BookableTicketType`, `TicketTypeCreated`, `PaymentSucceeded` |
| Anti-corruption layer | Downstream **dịch** dữ liệu upstream sang model của mình | `TicketTypeCreatedHandler` tạo `TicketInventory`; `OrderItem` chép tên / giá thay vì tham chiếu `TicketType` |
| Shared kernel | Phần cả hai cùng sở hữu — giữ **rất nhỏ** | `TicketHub.SharedKernel` (`DomainException`, `IIntegrationEvent`); tách service → gói NuGet có version hoặc mỗi service bản riêng |

→ README [2.I](README.md#i-quan-hệ-giữa-các-context-context-map--mức-cơ-bản-buổi-55)

## 9. Tìm ranh giới service, aggregate

| Câu hỏi | TicketHub |
|---|---|
| **Năng lực nghiệp vụ** nào? | Quản lý sự kiện, bán vé, thanh toán, thông báo |
| Dữ liệu nào **phải đúng cùng lúc trong một transaction**? → cùng service | Giữ vé = kiểm số còn + trừ số còn + tạo đơn → tồn kho và đơn cùng ở Booking |
| Cái gì **thay đổi cùng nhau**? | Đổi luật giữ vé (10 phút, tối đa 4 vé) chỉ đụng Booking |
| Hai phần **nói chuyện** nhiều cỡ nào? | Booking ↔ Events gọi mỗi lần giữ vé → tách sau cùng; Notification chỉ nhận event → tách đầu tiên |
| **Team** nào sở hữu? | (dự án một người — dùng các câu trên) |

- **Aggregate** = ranh giới nhất quán **nhỏ nhất** (`Order` + `OrderItem` luôn lưu cùng nhau; `TicketInventory` có `xmin`). Một transaction nên sửa **một** aggregate.
- Ranh giới **service ≥ aggregate**: không bao giờ chia một aggregate cho hai service.

**Ví dụ — ai giữ số vé còn?** Số phát hành là của Events, nhưng **đếm vé đang giữ / đã bán là nghiệp vụ bán vé** → `TicketInventory` thuộc Booking: giữ vé nằm trọn trong một service, chống bán quá bằng `xmin` trong **một** transaction. Để ở Events → giữ vé sửa hai service → bán quá hoặc phải saga cho từng lần giữ vé.

**Lưu ý** — Ranh giới theo **nghiệp vụ / bất biến**, không theo bảng hay theo danh từ.

→ README [2.J](README.md#j-tìm-ranh-giới-service-buổi-55)

## 10. Database per service

**Là gì** — Dữ liệu của service là **riêng tư**: service khác **không đọc / ghi thẳng**, chỉ qua API hoặc event của chủ sở hữu. **Không** bắt buộc mỗi service một máy chủ DB.

| Mức | Cách | Cô lập |
|---|---|---|
| Bảng riêng trong DB chung | Quy ước "không đụng bảng người khác" | Yếu — dễ lỡ tay `JOIN` |
| **Schema riêng** trong DB chung | `events.*`, `booking.*`, `payment.*`; mỗi DbContext một schema; production: mỗi service một user DB chỉ có quyền trên schema mình | Vừa — **TicketHub hiện tại** |
| Database riêng (cùng máy chủ) | `tickethub_events`, `tickethub_booking` | Tốt |
| Máy chủ DB riêng | Mỗi service một PostgreSQL (có thể khác loại DB) | Mạnh nhất, đắt nhất |

**Ví dụ** — TicketHub giữ đúng luật ở mức schema (đã kiểm): FK chỉ **trong cùng schema** (`order_items → orders` ở `booking`, `ticket_types → events` ở `events`); module chỉ tham chiếu `*.Contracts` của nhau.

| Được | Mất |
|---|---|
| Đổi schema của mình không hỏng ai; scale / backup / chọn loại DB riêng; một DB chết không kéo tất cả | Không `JOIN` / transaction chéo service; dữ liệu trùng có chủ đích; báo cáo tổng hợp phải ghép nhiều nơi |

→ README [2.K](README.md#k-database-per-service-buổi-55)

## 11. Lấy dữ liệu của service khác

| Cách | TicketHub | Được | Mất |
|---|---|---|---|
| **Gọi API** (đồng bộ) | `HoldAsync` → `IEventsModule.GetTicketTypesForBookingAsync` | Luôn mới | Phụ thuộc lúc chạy (bên kia chết → mình hỏng), thêm độ trễ |
| **Bản sao qua event** (local read model) | `TicketTypeCreated` → Booking tạo `TicketInventory` | Tự chủ, nhanh | **Cũ một chút** (eventual), xử lý event trễ / trùng / sai thứ tự |
| **Snapshot** (chụp lúc xảy ra) | `OrderItem` chép tên + giá; `Order.CustomerEmail` | Đúng nghiệp vụ lịch sử, không cần cập nhật | Chỉ cho dữ liệu "chụp tại thời điểm" |
| **Ghép ở gateway / BFF** (API composition) | Trang sự kiện: thông tin từ Events + số vé còn từ Booking | Client gọi một lần, gateway gọi song song | Chỉ để **hiển thị**; một bên lỗi thì màn hình thiếu |

**Ví dụ** — Khách giữ 2 vé VIP giá 500.000, sau đó ban tổ chức đổi thành 700.000 → đơn vẫn hiện **500.000** (`order_items.unit_price`) — snapshot, đúng nghiệp vụ.

**Lưu ý** — **Bản sao** phải cập nhật theo nguồn; **snapshot** cố ý không cập nhật. Câu nhớ: *API = mới nhưng phụ thuộc; bản sao = tự chủ nhưng trễ; snapshot = đúng lịch sử; ghép = chỉ hiển thị.*

→ README [2.L](README.md#l-lấy-dữ-liệu-của-service-khác-buổi-55)

## 12. Đồng bộ và bất đồng bộ

**Là gì** — Khác nhau ở chỗ **có chờ không**.

| | Đồng bộ (request / response) | Bất đồng bộ (message) |
|---|---|---|
| Cách làm | Gọi B (HTTP, gRPC) và **chờ** trả lời | Gửi message cho broker rồi **đi tiếp** |
| B phải đang chạy? | **Có** — B chết / chậm thì A chết / chậm theo | **Không** — message chờ trong broker |
| A nhận gì | Câu trả lời ngay | Chỉ biết "broker đã nhận"; kết quả (nếu cần) đến sau |
| Nhất quán | Ngay | **Sau** (eventual consistency) |
| Debug | Dễ: một luồng, một stack trace | Khó hơn: cần correlation id / tracing (#70–71) |

**Chuỗi đồng bộ — độ sẵn sàng nhân lên, độ trễ cộng lại**: 3 service mỗi cái 99,9% → `0,999³ ≈ 99,7%`. Một tháng (~43.200 phút): một service chết ~43 phút, cả chuỗi ~130 phút → thêm **~86 phút**. 4 service → ~99,6%.

**Chọn**

| Cần gì | Dùng | Ví dụ TicketHub |
|---|---|---|
| **Câu trả lời ngay** để quyết định bước tiếp | Đồng bộ (query / command) | Booking hỏi Events giá + đang mở bán; Booking gọi Payment trừ tiền |
| **Báo "đã xảy ra"**, bên khác tự phản ứng | Bất đồng bộ (event) | `TicketTypeCreated` → mở tồn kho; `OrderConfirmed` → gửi mail |
| Việc nặng / chậm, người dùng không cần chờ | Bất đồng bộ (work queue) | Gửi email, xuất PDF vé |

| Loại message | Nghĩa | Gửi tới | Tên |
|---|---|---|---|
| **Command** | "Hãy làm X" | **Một** nơi | Động từ: `SendEmail` |
| **Event** | "X đã xảy ra" | Ai quan tâm thì nghe; bên phát không biết ai | Quá khứ: `OrderConfirmed` |
| **Query** | "Cho tôi biết X" | Một nơi, thường đồng bộ | `GetPrice` |

**Lưu ý** — Bất đồng bộ **không** "tốt hơn": đổi phụ thuộc lúc chạy lấy dữ liệu trễ, message trùng / sai thứ tự, phải vận hành broker.

→ README [2.N](README.md#n-đồng-bộ-và-bất-đồng-bộ--khác-nhau-ở-chỗ-có-chờ-không-buổi-56)

## 13. Message broker: work queue và pub-sub

**Là gì** — Broker (RabbitMQ, Kafka, Azure Service Bus, Amazon SQS…) là server riêng giữa **producer** và **consumer**: nhận, **lưu** (trên đĩa nếu durable), giao, chờ **ack**. Không ack / consumer lỗi → giao lại (#65: retry, DLQ).

**Sơ đồ**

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

| | Work queue (competing consumers) | Pub-sub |
|---|---|---|
| Cấu trúc | Nhiều consumer **một** queue | Mỗi service **một queue riêng** bind cùng exchange |
| Mỗi message tới | **Một** consumer | **Mỗi service một bản** |
| Dùng để | Scale một service | Nhiều bên phản ứng một event; thêm bên nghe không sửa producer |
| Lab (đo thật) | A gửi email 1, 3; B gửi 2, 4 | `Publish order-1 → 2 queue nhận` |

**Lưu ý**
- Thực tế kết hợp: pub-sub giữa **service**, work queue giữa **instance** của một service (3 Notification chia nhau queue `notification`).
- Queue của service phải **durable**, sống độc lập với consumer; xóa queue khi consumer tắt → message trong đó mất, mail không bao giờ gửi. Chỉ queue tạm (thông báo realtime theo instance) mới tự xóa.

→ README [2.O](README.md#o-message-broker--người-trung-gian-giữ-message-buổi-56)

## 14. RabbitMQ và Kafka

**RabbitMQ — queue "thông minh"**
- Producer publish vào **exchange**, không vào queue; exchange theo **binding** chép sang queue: `fanout` (mọi queue đã bind), `direct` (đúng routing key), `topic` (mẫu, vd. `order.*`), `headers` (theo header).
- Broker **đẩy** (push) cho consumer, theo dõi ack từng message; **ack xong là xóa**. Mặc định chia vòng tròn; có `prefetch` thì ai rảnh nhận trước.
- Exchange không có binding phù hợp → message bị **bỏ** (trừ khi publish với `mandatory` hoặc có alternate exchange). Queue tạo **sau** khi publish không nhận message cũ.
- RabbitMQ 4.x khuyên **quorum queue** cho dữ liệu quan trọng; có **stream** (kiểu log).

**Kafka — log "ngốc"**
- **Topic** là log chỉ ghi thêm, chia **partition**; mỗi message có **offset**.
- Đọc **không xóa**: giữ tới hết retention (mặc định 7 ngày). Mỗi **consumer group** tự lưu offset → group mới đọc lại từ đầu (replay).
- Thứ tự chỉ **trong một partition** (cùng key → cùng partition); song song tối đa = số partition. Kafka 4.0 chỉ còn KRaft (bỏ ZooKeeper). Chi tiết: [mục 30](../30_Kafka/CHEATSHEET.md).

| | RabbitMQ | Kafka |
|---|---|---|
| Mô hình | Queue: broker đẩy, theo dõi ack | Log: consumer kéo (pull) theo offset |
| Sau khi xử lý | **Xóa** | **Giữ** tới hết retention |
| Đọc lại | Không | Có — reset offset / group mới |
| Định tuyến | Exchange + binding linh hoạt | Topic + partition (key) |
| Thứ tự | Theo queue (mất khi nhiều consumer / retry) | Trong một partition |
| Song song | Thêm consumer | Tối đa = số partition |
| Retry / DLQ | Có sẵn | Tự làm |
| Hợp với | Command / event nghiệp vụ, task queue | Luồng sự kiện lưu lượng lớn, phân tích, replay, event sourcing |
| Vận hành | Nhẹ hơn | Nặng hơn (cluster, partition, retention) |

**Sơ đồ** (lab phần 5)

```mermaid
flowchart LR
    L["log: order-1 | order-2 | order-3 | order-4"] --> G1["group notification: offset 4"]
    L --> G2["group analytics mới: đọc từ 0"]
```

**Lưu ý** — Chọn: nghiệp vụ giữa service, vài trăm – vài nghìn msg/s → **RabbitMQ + MassTransit** (TicketHub, #64). Lưu dòng sự kiện để nhiều hệ đọc lại, lưu lượng rất lớn → **Kafka**.

→ README [2.P](README.md#p-rabbitmq--queue-thông-minh-giao-xong-ack-xong-là-xóa-buổi-56), [2.Q](README.md#q-kafka--log-ngốc-consumer-tự-nhớ-đã-đọc-tới-đâu-buổi-56)

## 15. Bảo đảm giao message

| Mức | Nghĩa | Hệ quả |
|---|---|---|
| At-most-once | Gửi một lần, mất thì thôi | Có thể **mất** |
| **At-least-once** | Chưa ack thì giao lại | Có thể **trùng** → consumer **idempotent** (#65) |
| Exactly-once | Gần như không có giữa các hệ thật | Thực tế: at-least-once + idempotent |

- Lưu offset **trước** khi xử lý, sập → bỏ sót (at-most-once); xử lý xong **mới** lưu → đọc lại (at-least-once). Kafka mặc định tự commit định kỳ.
- Producer cũng mất event: lưu DB xong, sập trước khi publish → **Outbox** (#68): lưu event cùng transaction với dữ liệu, gửi sau.
- "Đã publish" chỉ nghĩa là broker đã nhận — không phải đã xử lý.

→ README [2.R](README.md#r-đã-gửi-không-có-nghĩa-đã-xử-lý--các-mức-bảo-đảm-giao-buổi-56)

## 16. API Gateway, BFF

**Là gì** — Một cửa vào cho client; gateway là **reverse proxy** chuyển request tới đúng service.

**Sơ đồ**

```mermaid
flowchart LR
    C["Web / Mobile"] --> GW["API Gateway"]
    GW -- "/api/events/**" --> EV["Events"]
    GW -- "/api/orders/**" --> BK["Booking"]
    GW -- "/connect/**" --> ID["Identity"]
```

| Làm (việc chung, không nghiệp vụ) | Không làm |
|---|---|
| Một địa chỉ, định tuyến theo path / host, ẩn cấu trúc bên trong | Nghiệp vụ: tính giá, kiểm tồn kho, điều phối thanh toán ("monolith mới ở cửa") |
| Kiểm token một lần ở cửa, CORS, rate limiting, TLS termination | Thay việc service tự kiểm quyền / scope (#66) |
| Ghép response (aggregation); **BFF** = mỗi loại client một gateway riêng | Chạy một instance (điểm chết duy nhất) — chạy nhiều instance sau load balancer |
| Gắn correlation id, log truy cập, cache response công khai | |

| | Ocelot | YARP |
|---|---|---|
| Là gì | Thư viện gateway cộng đồng cho ASP.NET Core | Thư viện **reverse proxy** của Microsoft (repo `dotnet/yarp`) |
| Cấu hình | `ocelot.json`: Upstream → Downstream | Section `ReverseProxy`: Routes / Clusters (appsettings hoặc code) |
| Có sẵn | Aggregation, rate limit, QoS (Polly), cache | Routing, load balancing, health check, transform; auth / rate limiter dùng middleware ASP.NET Core |
| Chọn | Dự án cũ đã dùng | Dự án mới — TicketHub #66 |

→ README [2.T](README.md#t-api-gateway--một-cửa-vào-cho-client-buổi-56)

## 17. Các mẫu đi kèm khi tách service

**Là gì** — Mức khái niệm, để trả lời phỏng vấn; làm thật ở các buổi ghi trong ngoặc.

| Mẫu | Giải quyết | Ý chính |
|---|---|---|
| **Transactional Outbox** (#68) | Lưu DB xong mà publish thất bại / sập → mất event (dual write) | Ghi event vào bảng outbox **cùng transaction**; tiến trình riêng đọc bảng và publish |
| **Idempotent consumer / Inbox** (#65) | At-least-once → nhận trùng | Lưu id message đã xử lý cùng transaction với kết quả, hoặc upsert theo id |
| **Saga** (#69) | Nghiệp vụ trải nhiều service, không có transaction chung | Chuỗi transaction cục bộ; bước sau lỗi → chạy **compensating action** đảo bước trước. **Choreography**: mỗi service nghe event và phát event tiếp, không ai điều phối. **Orchestration**: một orchestrator ra lệnh từng bước |
| **API composition / BFF** | Màn hình cần dữ liệu nhiều service | Gateway / BFF gọi song song rồi ghép ([11](#11-lấy-dữ-liệu-của-service-khác)) |
| **CQRS + read model** | Truy vấn chéo service, không `JOIN` được | Giữ bản sao dữ liệu cần đọc, cập nhật qua event |
| **Timeout, retry, circuit breaker** (#41, #67) | Lỗi dây chuyền khi gọi đồng bộ | Không chờ vô hạn; retry có backoff cho lỗi tạm thời; mạch mở thì trả lỗi nhanh / fallback |
| **Service discovery** | Địa chỉ instance thay đổi | Gọi theo tên (DNS của Docker / Kubernetes Service, Aspire service discovery) thay vì IP cố định |
| **Correlation id + distributed tracing** (#70–71) | Không biết request hỏng ở service nào | Gắn id ở cửa, truyền qua mọi lời gọi / message (W3C `traceparent`, OpenTelemetry) |
| **API versioning + contract test** | Deploy độc lập mà không làm vỡ bên gọi | Tương thích ngược, version API; consumer-driven contract test |
| **Strangler fig** | Chuyển monolith sang service | Tách dần qua gateway ([6](#6-modular-monolith-là-bước-đệm-strangler-fig)) |

**Lưu ý** — Mỗi mẫu là một khoản "cái giá" của microservices; monolith không cần phần lớn chúng.

---

## 18. Architecture test (TicketHub)

**Là gì** — Luật "chỉ qua Contracts, không đọc dữ liệu của nhau" chỉ là lời hứa → biến thành test đỏ / xanh. Project `tests/TicketHub.ArchitectureTests` (xunit.v3, tham chiếu `TicketHub.Api` để thấy mọi assembly `TicketHub.*`), không cần Docker.

**Cú pháp**

```csharp
// Module chỉ dùng module khác qua *.Contracts (+ SharedKernel)
var violations = ModuleAssemblies("Booking")
    .SelectMany(a => a.GetReferencedAssemblies()
        .Select(r => r.Name!)
        .Where(n => n.StartsWith("TicketHub.") && !n.StartsWith("TicketHub.Booking")
            && !n.EndsWith(".Contracts") && n != "TicketHub.SharedKernel")
        .Select(r => $"{a.GetName().Name} -> {r}"))
    .ToList();
Assert.Empty(violations);

// DbContext chỉ map schema của mình — dựng model EF, không cần DB thật
var options = new DbContextOptionsBuilder<BookingDbContext>().UseNpgsql("Host=unused").Options;
using var db = new BookingDbContext(options);
Assert.Equal("booking", string.Join(",", db.Model.GetEntityTypes().Select(e => e.GetSchema()).Distinct()));
```

**Ví dụ** (test: `Booking_uses_other_modules_only_through_contracts`, `Events_does_not_depend_on_any_other_module`, `Payment_uses_other_modules_only_through_contracts`, `Each_DbContext_maps_only_its_own_schema`; chạy `dotnet test tests/TicketHub.ArchitectureTests`)

| Thử | Kết quả đo thật |
|---|---|
| Chưa viết TODO | `total: 4, succeeded: 1, skipped: 3`; xong → `4 / 4` |
| Thêm `ProjectReference` Booking.Application → Events.Domain nhưng **không dùng** | **Xanh** — trình biên dịch bỏ tham chiếu không dùng |
| Dùng thật `typeof(TicketHub.Events.Domain.Events.Event)` | Đỏ: `Assert.Empty() Failure: Collection was not empty` — `["TicketHub.Booking.Application -> TicketHub.Events.Domain"]` |
| `BookingDbContext` map thêm `Event` vào bảng `events.events` | **Hai** test đỏ: tham chiếu chéo và `Expected: "booking"`, `Actual: "booking,events"` |

**Lưu ý**
- `GetReferencedAssemblies()` chỉ thấy tham chiếu **thực sự dùng**; muốn chặn cả tham chiếu thừa → kiểm file `.csproj` / luật trong build.
- Thư viện có sẵn: NetArchTest, ArchUnitNET (luật theo namespace, kiểu, tên); reflection tự viết đủ cho luật đơn giản.

→ README [2.M](README.md#m-giữ-ranh-giới-bằng-test--architecture-test-buổi-55), [3.C](README.md#c-architecture-test--tickethub-buổi-55), [3.D](README.md#d-sơ-đồ-service-và-dữ-liệu-buổi-55--kết-quả-của-buổi)

## 19. Lab NetworkCostLab và MessagingLab

**NetworkCostLab** — console vừa chạy minimal API "Events" (cổng 5401) vừa đóng vai "Booking": gọi method 2000 lần, gọi `GET /ticket-types/{id}` qua `HttpClient` 2000 lần, rồi tắt "Events".

```bash
cd src/23_Microservices/NetworkCostLab
dotnet run -c Release      # Release để số đo không bị debug làm chậm
```

| Đo | Kết quả |
|---|---|
| In-process vs HTTP localhost | `0,058 µs` vs `227,6 µs` / lần → ~4000× (lần khác 0,049 vs 288) |
| Tắt Events rồi gọi | `HttpRequestException: … actively refused it. (localhost:5401)` |

**MessagingLab** — console, không Docker: `MiniBroker` (mô phỏng RabbitMQ: fanout, binding, chia vòng tròn, ack là xóa), `MiniLog` (mô phỏng Kafka: log + offset theo group).

```bash
dotnet run --project src/23_Microservices/MessagingLab
```

| Phần | Kết quả đo thật |
|---|---|
| 1. Gọi đồng bộ khi Notification tắt | Mua vé **lỗi** |
| 2. Work queue, 4 email, 2 worker | A: email-1, 3 · B: email-2, 4 — mỗi email đúng một lần |
| 3. Pub-sub | `Publish order-1 → 2 queue nhận`; exchange `order-cancelled` chưa bind → 0, message bị bỏ |
| 4. Bất đồng bộ khi Notification tắt | Booking không lỗi; `Queue 'notification' đang chờ: 3 message`; bật lại nhận đủ, `còn: 0 message` |
| 5. Log kiểu Kafka | `notification`: `[order-1, order-2, order-3]` → `[order-4]` → `[]`; group mới `analytics`: cả 4; `Log vẫn còn 4 message` |
| Bind queue `analytics` **sau** khi publish | `Publish order-1 → 1 queue nhận` — analytics **không** nhận (RabbitMQ thật cũng vậy) |

**Lưu ý** — Cùng sự cố Notification tắt: đồng bộ thì **mua vé lỗi**, bất đồng bộ thì **mail đến muộn**.

→ README [3.A](README.md#a-đo-cái-giá-của-mạng--networkcostlab-buổi-54), [3.E](README.md#e-messaginglab--thấy-work-queue-pub-sub-queue-vs-log-buổi-56), [3.F](README.md#f-note-luồng-pub-sub-và-vai-trò-gateway-trên-tickethub-buổi-56--kết-quả-của-buổi)

## 20. TicketHub: phân loại lời gọi và sơ đồ service

**Hôm nay: event về hình thức, đồng bộ khi chạy** — `IIntegrationEventPublisher` cài bằng `InProcessIntegrationEventPublisher`: tìm handler trong DI, gọi **lần lượt trong cùng request**.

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

Hệ quả: handler `PaymentSucceeded` ném lỗi → request **500**, payment `Succeeded` **đã lưu**, đơn vẫn **Pending** (tiền trừ mà đơn chưa xác nhận); process sập giữa chừng → event mất; chỉ chạy khi mọi module cùng process → #64 (RabbitMQ + MassTransit, **giữ nguyên interface**), #68 (Outbox).

**Tách thành service thì cái gì đổi**

| Chỗ gắn | Đang là | Tách ra thì | Kiểu |
|---|---|---|---|
| Booking hỏi giá / trạng thái bán | Method qua `IEventsModule` | HTTP / gRPC tới Events (timeout, retry, circuit breaker) **hoặc** bản sao trong Booking qua event | Đồng bộ |
| Booking trừ tiền | Method qua `IPaymentModule` | HTTP tới Payment; timeout → "không rõ kết quả" (Unknown + idempotency key, #110) | Đồng bộ |
| Payment báo kết quả | Event trong process, cùng request | Broker (#64–65) + Outbox (#68): Booking cập nhật **sau**, `/pay` trả `Pending` | Event |
| Events báo hạng vé mới | Event trong process | Broker; tồn kho tạo trễ → giữ vé ngay sau đó có thể "not available" | Event `TicketTypeCreated` |
| Đơn xác nhận → mail | — | Mail muộn chấp nhận được; Notification chết không hỏng mua vé | Event `OrderConfirmed` |
| Ban tổ chức hủy sự kiện | `CancelAsync` chỉ đổi trạng thái + SignalR, **không** báo Booking → đơn Pending chờ job nhả vé (10 phút) | Booking hủy đơn Pending + nhả vé, Payment hoàn tiền, Notification báo khách; Events không sửa dữ liệu người khác | Event `EventCancelled` |

**Sơ đồ service** (liền = đồng bộ, đứt = event)

```mermaid
flowchart LR
    C["Client"] --> GW["Gateway YARP: định tuyến, kiểm token"]
    GW --> ID["Identity: users, password_hash, clients"]
    GW --> EV["Events: organizers, events, ticket_types"]
    GW --> BK["Booking: ticket_inventory, orders, order_items"]
    BK -- "đồng bộ: giá, đang mở bán?" --> EV
    BK -- "đồng bộ: thanh toán đơn" --> PM["Payment: payments"]
    EV -. "TicketTypeCreated, EventCancelled" .-> BK
    PM -. "PaymentSucceeded / Failed" .-> BK
    BK -. "OrderConfirmed / OrderCancelled" .-> NT["Notification: email_log"]
    BK -. "OrderCancelled đã trả tiền" .-> PM
```

| Service | Sở hữu | Vì sao | Giữ của người khác |
|---|---|---|---|
| Identity | `users`, `password_hash`, `clients` OAuth | Đăng nhập dùng chung nhiều app, luật bảo mật riêng | — |
| Events | `organizers`, `events`, `ticket_types` | Ban tổ chức định nghĩa danh mục; organizer là vai trò **của app** | `organizers.user_id` = `sub` |
| Booking | `ticket_inventory`, `orders`, `order_items` | Kiểm + trừ + tạo đơn trong **một** transaction (`xmin`) | `ticket_type_id`, `event_id`; snapshot tên + giá |
| Payment | `payments` (`idempotency_key` UNIQUE) | Luật tiền riêng: idempotent, "không rõ kết quả", hoàn tiền | `order_id` |
| Notification | `email_log` | Chỉ nghe event, không ai hỏi nó → tách đầu tiên | `order_id`, email từ event |
| Gateway | không có dữ liệu nghiệp vụ | Chỉ định tuyến + kiểm token | — |

**Lưu ý**
- Không mũi tên nào vào DB của service khác; chéo ranh giới chỉ giữ **id**.
- Events là upstream (khớp test `Events_does_not_depend_on_any_other_module`); Booking là trung tâm downstream; Notification là lá.
- Thứ tự tách: **Notification → Payment → Events / Booking**.
- Gateway TicketHub **làm**: định tuyến `/api/events/**`, `/api/organizer/**` → Events, `/api/orders/**` → Booking, `/connect/**` → Identity; kiểm JWT; rate limit endpoint giữ vé; correlation id; CORS; ≥ 2 instance. **Không làm**: tính giá, kiểm tồn kho, quyết định thanh toán.

→ README [2.S](README.md#s-tickethub-đang-phát-event-thế-nào--bất-đồng-bộ-về-hình-thức-đồng-bộ-khi-chạy-buổi-56), [3.B](README.md#b-soi-tickethub-tách-thì-cái-gì-đổi-buổi-54), [3.D](README.md#d-sơ-đồ-service-và-dữ-liệu-buổi-55--kết-quả-của-buổi), [3.F](README.md#f-note-luồng-pub-sub-và-vai-trò-gateway-trên-tickethub-buổi-56--kết-quả-của-buổi)

## 21. YARP và Ocelot: cấu hình mẫu

Cú pháp tham khảo — chạy thật ở #66.

```json
// YARP — appsettings.json
"ReverseProxy": {
  "Routes": {
    "events": { "ClusterId": "events", "Match": { "Path": "/api/events/{**catch-all}" } }
  },
  "Clusters": {
    "events": { "Destinations": { "d1": { "Address": "http://events:8080/" } } }
  }
}
```

```csharp
// YARP — Program.cs (gói NuGet Yarp.ReverseProxy)
builder.Services.AddReverseProxy().LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));
app.MapReverseProxy();
```

```json
// Ocelot — ocelot.json
{
  "Routes": [
    {
      "UpstreamPathTemplate": "/api/events/{everything}",
      "UpstreamHttpMethod": [ "GET" ],
      "DownstreamPathTemplate": "/api/events/{everything}",
      "DownstreamScheme": "http",
      "DownstreamHostAndPorts": [ { "Host": "events", "Port": 8080 } ]
    }
  ]
}
```

| Khái niệm | YARP | Ocelot |
|---|---|---|
| Luật khớp request | Route (`Match.Path`, `{**catch-all}`) | `UpstreamPathTemplate` + `UpstreamHttpMethod` |
| Đích | Cluster → Destinations (nhiều địa chỉ = load balancing) | `DownstreamHostAndPorts` |
| Đổi path / header | Transforms | `DownstreamPathTemplate` |

---

## 22. Bảng chọn nhanh

| Tình huống | Chọn | Lý do |
|---|---|---|
| Sản phẩm mới, team 1–5 người | Modular monolith | Ranh giới còn đổi, chưa có nền vận hành |
| Một phần cần scale / deploy riêng, có nhiều team, có CI/CD + tracing | Tách service phần đó (strangler fig) | Có lý do đo được |
| Cần câu trả lời để đi bước tiếp | HTTP / gRPC + timeout + circuit breaker | Nhất quán ngay |
| Báo việc đã xảy ra, nhiều bên phản ứng | Event qua broker (pub-sub) | Bên phát không chờ, không biết bên nghe |
| Việc chậm, người dùng không cần chờ | Work queue | Dàn tải, thêm worker |
| Event nghiệp vụ giữa service, cần retry / DLQ | RabbitMQ + MassTransit | Routing, retry có sẵn |
| Luồng sự kiện rất lớn, cần replay / nhiều hệ đọc | Kafka | Log giữ lâu, đọc lại |
| Dữ liệu đọc thường xuyên của service khác, chấp nhận trễ | Bản sao qua event | Tự chủ lúc chạy |
| Giá trị lịch sử (giá lúc mua) | Snapshot | Không được cập nhật theo nguồn |
| Gateway .NET dự án mới | YARP | Microsoft duy trì, tùy biến bằng code |

## 23. Khung trả lời "vì sao dùng microservices"

Khung: **lợi ích + điều kiện + cái giá + quyết định**. Tránh: "scale tốt, dễ bảo trì, hiện đại" không kèm điều kiện và cái giá.

> "Microservices cho deploy và scale độc lập từng phần — ví dụ Booking chịu tải lúc mở bán vé mà không phải scale Events. Đổi lại mỗi lời gọi thành gọi mạng: đo trên máy em chậm hơn khoảng 4000 lần so với gọi trong process, và có thể lỗi; không còn transaction chung nên thanh toán phải dùng event + Outbox, đơn hàng chỉ nhất quán sau một lúc; vận hành cần tracing, CI/CD cho từng service. Vì vậy project của em bắt đầu là modular monolith — mỗi module một schema, chỉ gọi qua contract, có architecture test giữ ranh giới — rồi mới tách Notification ra trước khi có lý do rõ."

Khi hỏi "vì sao project cá nhân dùng microservices": nói thật là quy mô không *cần* — dùng để luyện vấn đề thật của hệ phân tán; giảm rủi ro bằng modular monolith trước, tách dần (Notification trước); kể cái giá đã gặp; ở dự án thật chỉ tách khi có lý do đo được. Chỉ nói "để học công nghệ mới" → nghe như chọn kiến trúc vì CV.

→ README [2.G](README.md#g-trả-lời-phỏng-vấn-không-sáo-rỗng-buổi-54), [5](README.md#5-câu-hỏi-tự-vấn-kiểm-tra-self-check-qa)

## 24. Bẫy hay gặp

| Triệu chứng | Nguyên nhân | Cách sửa | README |
|---|---|---|---|
| Chỉ thấy cái giá, không thấy lợi ích | Microservices vì "hiện đại" / CV | Modular monolith trước, tách khi có lý do đo được | [4.A](README.md#a-microservices-vì-hiện-đại--vì-cv-buổi-54) |
| Sửa một service phải deploy service khác | Distributed monolith: chung DB, gọi đồng bộ dây chuyền | DB riêng, deploy độc lập, ít gọi đồng bộ | [4.B](README.md#b-distributed-monolith-buổi-54) |
| Mọi tính năng chạm mọi service | Tách theo tầng kỹ thuật (API / Data / Validation service) | Tách theo năng lực nghiệp vụ | [4.C](README.md#c-tách-theo-tầng-kỹ-thuật-buổi-54) |
| Một thao tác cần 5 lời gọi mạng | Tách quá nhỏ (nanoservice), mỗi entity một service | Ranh giới = dữ liệu thay đổi cùng nhau | [4.D](README.md#d-tách-quá-nhỏ-nanoservice-buổi-54) |
| Trễ cộng dồn, một service chết cả chuỗi chết | Chuỗi gọi đồng bộ dài (4 × 99,9% → 99,6%) | Event / bản sao, timeout + circuit breaker | [4.E](README.md#e-chuỗi-gọi-đồng-bộ-dài-buổi-54) |
| Không biết request hỏng ở service nào | Quên chi phí vận hành | CI/CD, log tập trung, tracing, health check **trước** khi tách | [4.F](README.md#f-quên-chi-phí-vận-hành-buổi-54) |
| Một class phình field, đổi chỗ này hỏng chỗ kia | Model "dùng chung" (`TicketType`, `User`) | Mỗi context model riêng, nối bằng id | [4.G](README.md#g-một-model-dùng-chung-cho-mọi-nơi-buổi-55) |
| Bán quá / phải saga cho thao tác đơn giản | Chia dữ liệu cần một transaction cho hai service | Nhất quán cùng nhau → cùng service | [4.H](README.md#h-chia-một-nghiệp-vụ-cần-transaction-cho-hai-service-buổi-55) |
| Không tách DB được | FK / `JOIN` chéo ranh giới | Chéo ranh giới chỉ giữ id | [4.I](README.md#i-khóa-ngoại--join-chéo-ranh-giới-buổi-55) |
| Mọi service phụ thuộc nhau qua một project | Shared kernel phình to | Chỉ thứ thật sự chung, ổn định | [4.J](README.md#j-shared-kernel-phình-to-buổi-55) |
| Một `ProjectReference` "cho nhanh" phá ranh giới | Luật chỉ trên giấy | Architecture test + review | [4.K](README.md#k-ranh-giới-chỉ-nằm-trên-giấy-buổi-55) |
| Một service chậm kéo cả hệ, hết thread / connection | Gọi đồng bộ cho mọi thứ | Đồng bộ chỉ khi cần trả lời ngay | [4.L](README.md#l-gọi-đồng-bộ-cho-mọi-thứ-buổi-56) |
| Vẫn phải chờ, thêm broker + correlation id | Dùng broker cho thứ cần trả lời ngay (`GetPrice` qua queue) | HTTP / gRPC thẳng | [4.M](README.md#m-dùng-broker-cho-thứ-cần-câu-trả-lời-ngay-buổi-56) |
| Mất / trùng / sai thứ tự message | Coi "đã publish" là "đã xong" | Idempotent consumer, retry / DLQ, Outbox | [4.N](README.md#n-coi-đã-publish-là-đã-xong-buổi-56) |
| Thiếu retry / DLQ, hoặc không đọc lại được | Dùng Kafka như RabbitMQ (hoặc ngược lại) | Chọn theo nhu cầu ([14](#14-rabbitmq-và-kafka)) | [4.O](README.md#o-dùng-kafka-như-rabbitmq-và-ngược-lại-buổi-56) |
| Mọi đội sửa chung gateway / gateway chết là sập hết | Nghiệp vụ trong gateway, một instance | Gateway chỉ việc chung, nhiều instance | [4.P](README.md#p-nhét-nghiệp-vụ-vào-gateway--gateway-một-instance-buổi-56) |
| Message gửi mà không queue nào nhận | Exchange chưa có binding / queue tạo sau khi publish | Khai báo queue + binding **trước** khi gửi; `mandatory` / alternate exchange | [3.F](README.md#f-note-luồng-pub-sub-và-vai-trò-gateway-trên-tickethub-buổi-56--kết-quả-của-buổi) |
| Tiền trừ mà đơn vẫn Pending, request 500 | Bus trong process: handler lỗi sau khi payment đã lưu | Broker giao lại (#64) + Outbox (#68) | [2.S](README.md#s-tickethub-đang-phát-event-thế-nào--bất-đồng-bộ-về-hình-thức-đồng-bộ-khi-chạy-buổi-56) |

## 25. Câu hỏi phỏng vấn

1. **Microservices là gì? Đặc điểm cốt lõi?** Nhiều service theo năng lực nghiệp vụ, deploy độc lập, sở hữu dữ liệu riêng, giao tiếp qua mạng, một team sở hữu. Cốt lõi là độc lập; "nhỏ" là hệ quả. → [1](#1-microservices-là-gì)
2. **Monolith, modular monolith, microservices khác nhau thế nào?** Monolith: một deploy, ranh giới lỏng. Modular monolith: một deploy, một DB nhưng mỗi module một schema, gọi qua contract, vẫn có transaction chung. Microservices: nhiều deploy, DB riêng, qua mạng, không transaction chung. → [2](#2-monolith-modular-monolith-microservices)
3. **Ưu và nhược điểm?** Lợi ích (deploy / scale riêng, cô lập lỗi, team tự chủ) chỉ có khi API có version, có timeout / circuit breaker, có nhiều team. Cái giá: mạng (~4000× chậm hơn ngay trên localhost, có thể lỗi), dữ liệu phân tán, vận hành, Conway's law. → [3](#3-lợi-ích--kèm-điều-kiện), [4](#4-cái-giá-mạng-dữ-liệu-vận-hành-tổ-chức)
4. **Khi nào không nên dùng?** Team nhỏ, domain chưa rõ, chưa có CI/CD / tracing / log tập trung, không có nhu cầu đo được. → [5](#5-khi-nào-không-dùng-distributed-monolith)
5. **Distributed monolith là gì, nhận biết thế nào?** Nhiều service nhưng chung DB, gọi đồng bộ dây chuyền, deploy cùng lúc. Hỏi: sửa một service có phải deploy service khác? Có đọc bảng của nhau? → [5](#5-khi-nào-không-dùng-distributed-monolith)
6. **Chuyển monolith sang microservices thế nào?** Modular monolith trước; tách khi có lý do đo được theo strangler fig qua gateway; phần ít phụ thuộc trước (Notification). → [6](#6-modular-monolith-là-bước-đệm-strangler-fig)
7. **Bounded context, ubiquitous language?** Vùng một từ có đúng một nghĩa / một model; bộ từ chung trong context đó. "Hạng vé": Events `TicketType`, Booking `TicketInventory`, nối bằng id. → [7](#7-bounded-context-và-ubiquitous-language)
8. **Anti-corruption layer, shared kernel?** ACL: downstream dịch model upstream sang model của mình. Shared kernel: phần cùng sở hữu, phải rất nhỏ. → [8](#8-context-map)
9. **Tìm ranh giới service thế nào?** Năng lực nghiệp vụ; dữ liệu phải đúng trong một transaction → cùng service; cái thay đổi cùng nhau; mức nói chuyện. Không chia một aggregate. → [9](#9-tìm-ranh-giới-service-aggregate)
10. **Database per service có bắt buộc mỗi service một máy chủ DB?** Không — nghĩa là dữ liệu riêng tư, chỉ qua API / event. Mức: bảng → schema (TicketHub) → database → máy chủ. → [10](#10-database-per-service)
11. **Service A cần dữ liệu B, không JOIN được thì sao?** API (mới, phụ thuộc), bản sao qua event (tự chủ, trễ), snapshot (lịch sử), ghép ở gateway (chỉ hiển thị). → [11](#11-lấy-dữ-liệu-của-service-khác)
12. **Khi nào đồng bộ, khi nào bất đồng bộ?** Cần trả lời ngay → HTTP / gRPC; báo đã xảy ra / việc chậm → message. Chuỗi đồng bộ: sẵn sàng nhân (`0,999³ ≈ 99,7%`), trễ cộng. → [12](#12-đồng-bộ-và-bất-đồng-bộ)
13. **Command, event, query khác nhau?** Command: "hãy làm", một nơi, động từ. Event: "đã xảy ra", ai quan tâm thì nghe, quá khứ. Query: hỏi, thường đồng bộ. → [12](#12-đồng-bộ-và-bất-đồng-bộ)
14. **Work queue và pub-sub?** Work queue: nhiều consumer một queue, mỗi message một consumer (scale). Pub-sub: mỗi service một queue bind cùng exchange, mỗi bên một bản. → [13](#13-message-broker-work-queue-và-pub-sub)
15. **RabbitMQ và Kafka khác nhau, chọn cái nào?** RabbitMQ: queue, push, ack xong xóa, routing / DLQ có sẵn. Kafka: log, pull theo offset, giữ theo retention, replay, thứ tự trong partition. Nghiệp vụ giữa service → RabbitMQ; luồng lớn cần replay → Kafka. → [14](#14-rabbitmq-và-kafka)
16. **At-least-once và cách tránh xử lý trùng?** Chưa ack thì giao lại → có thể trùng → consumer idempotent / Inbox; exactly-once giữa hệ thật gần như không có. → [15](#15-bảo-đảm-giao-message)
17. **Lưu DB xong publish event bị lỗi thì sao?** Dual write → dùng Transactional Outbox: ghi event cùng transaction, relay gửi sau. → [17](#17-các-mẫu-đi-kèm-khi-tách-service)
18. **Saga là gì? Choreography khác orchestration?** Chuỗi transaction cục bộ + compensating action khi lỗi. Choreography: service nghe / phát event, không ai điều phối; orchestration: một orchestrator ra lệnh từng bước. → [17](#17-các-mẫu-đi-kèm-khi-tách-service)
19. **API Gateway làm gì, không làm gì? Ocelot hay YARP?** Định tuyến, kiểm token, CORS, rate limit, TLS, aggregation / BFF, correlation id; không nghiệp vụ, không thay service tự kiểm quyền, nhiều instance. YARP cho dự án mới; Ocelot hay gặp ở dự án cũ. → [16](#16-api-gateway-bff)
20. **Giữ ranh giới module không bị phá thế nào?** Architecture test: kiểm assembly chỉ tham chiếu `*.Contracts`, DbContext chỉ map schema của mình; NetArchTest / ArchUnitNET. → [18](#18-architecture-test-tickethub)

## 26. Nguồn

- Martin Fowler & James Lewis — Microservices: https://martinfowler.com/articles/microservices.html · Bounded Context: https://martinfowler.com/bliki/BoundedContext.html · Strangler Fig: https://martinfowler.com/bliki/StranglerFigApplication.html
- microservices.io (Chris Richardson) — pattern language: https://microservices.io/patterns/microservices.html · Database per service: https://microservices.io/patterns/data/database-per-service.html · Saga: https://microservices.io/patterns/data/saga.html · Transactional Outbox: https://microservices.io/patterns/data/transactional-outbox.html · API Gateway / BFF: https://microservices.io/patterns/apigateway.html
- Microsoft — .NET Microservices: Architecture for Containerized .NET Applications: https://learn.microsoft.com/dotnet/architecture/microservices/ · Azure Architecture Center, microservices: https://learn.microsoft.com/azure/architecture/microservices/
- YARP (Microsoft Learn): https://learn.microsoft.com/aspnet/core/fundamentals/servers/yarp/yarp-overview · repo: https://github.com/dotnet/yarp
- Ocelot: https://ocelot.readthedocs.io/
- RabbitMQ — tutorials: https://www.rabbitmq.com/tutorials · exchanges: https://www.rabbitmq.com/docs/exchanges · quorum queues: https://www.rabbitmq.com/docs/quorum-queues
- Apache Kafka — documentation: https://kafka.apache.org/documentation/
- NetArchTest: https://github.com/BenMorris/NetArchTest · ArchUnitNET: https://github.com/TNG/ArchUnitNET
