# Microservices — Nền tảng — Sổ tay tra cứu (Mục 23)

> Ôn nhanh: lý thuyết ngắn, so sánh, ví dụ, sơ đồ. Bài học chi tiết và thực hành: [README.md](README.md). Code thật: repo `D:\MyData\MyProjects\TicketHub` (`tests/TicketHub.ArchitectureTests`, `docs/design.md`), lab `NetworkCostLab`, `MessagingLab` trong thư mục này.
>
> Phiên bản: .NET 10, `xunit.v3` 4.0.2. RabbitMQ / Kafka / YARP ở mức khái niệm — làm thật ở #64–66.

## Mục lục

- [1. Microservices là gì](#1-microservices-là-gì)
- [2. Monolith, modular monolith, microservices](#2-monolith-modular-monolith-microservices)
- [3. Lợi ích kèm điều kiện, và cái giá](#3-lợi-ích-kèm-điều-kiện-và-cái-giá)
- [4. Khi nào không dùng, tách thế nào](#4-khi-nào-không-dùng-tách-thế-nào)
- [5. Bounded context và ubiquitous language](#5-bounded-context-và-ubiquitous-language)
- [6. Tìm ranh giới service](#6-tìm-ranh-giới-service)
- [7. Database per service và lấy dữ liệu của service khác](#7-database-per-service-và-lấy-dữ-liệu-của-service-khác)
- [8. Architecture test](#8-architecture-test)
- [9. Đồng bộ và bất đồng bộ](#9-đồng-bộ-và-bất-đồng-bộ)
- [10. Message broker: work queue và pub-sub](#10-message-broker-work-queue-và-pub-sub)
- [11. RabbitMQ và Kafka](#11-rabbitmq-và-kafka)
- [12. Bảo đảm giao message](#12-bảo-đảm-giao-message)
- [13. API Gateway: Ocelot và YARP](#13-api-gateway-ocelot-và-yarp)
- [14. TicketHub: sơ đồ service](#14-tickethub-sơ-đồ-service)
- [15. Trả lời phỏng vấn](#15-trả-lời-phỏng-vấn)
- [16. Bẫy hay gặp](#16-bẫy-hay-gặp)
- [17. Câu hỏi phỏng vấn hay gặp](#17-câu-hỏi-phỏng-vấn-hay-gặp)

---

## 1. Microservices là gì

Một ứng dụng gồm nhiều service nhỏ, mỗi service:

| Đặc điểm | Nghĩa là |
|---|---|
| Theo **năng lực nghiệp vụ** | Events, Booking, Payment — không tách theo tầng kỹ thuật |
| **Deploy độc lập** | Sửa Payment chỉ build / deploy Payment |
| **Sở hữu dữ liệu riêng** | Service khác không đọc thẳng DB, chỉ qua API / event |
| Giao tiếp **qua mạng** | HTTP / gRPC (đồng bộ), broker (bất đồng bộ) |
| Một **team** sở hữu | Từ code tới vận hành |

Cốt lõi là **độc lập**; "nhỏ" chỉ là hệ quả.

## 2. Monolith, modular monolith, microservices

| | Monolith | Modular monolith | Microservices |
|---|---|---|---|
| Deploy | Một | **Một** | Nhiều |
| Ranh giới bên trong | Lỏng | **Chặt** — qua contract / event | Chặt — qua mạng |
| Database | Một, bảng dùng chung | Một DB, **mỗi module một schema** | Mỗi service một DB |
| Gọi nhau | Method | Method qua `*.Contracts` | HTTP / gRPC / message |
| Transaction chung | Có | Có | **Không** |

TicketHub hiện là **modular monolith**: module Events / Booking / Payment, schema `events` / `booking` / `payment`, gọi qua `IEventsModule`, `IPaymentModule`, integration event trong process.

## 3. Lợi ích kèm điều kiện, và cái giá

| Lợi ích | Chỉ có khi |
|---|---|
| Deploy độc lập | API có version, tương thích ngược |
| Scale riêng phần nóng (Booking lúc mở bán) | Phần nóng không phải hỏi service khác mỗi request |
| Cô lập lỗi | Có timeout, circuit breaker, fallback |
| Team tự chủ, công nghệ riêng | Có nhiều team / lý do thật |

| Cái giá | Cụ thể |
|---|---|
| **Mạng** | Lab: gọi method ~0,05 µs, HTTP localhost ~200–290 µs (**~4000×**); có lỗi mới: `HttpRequestException ... actively refused` |
| **Dữ liệu phân tán** | Không transaction chung → eventual consistency, Outbox, saga, consumer idempotent; không `JOIN` qua service |
| **Vận hành** | N pipeline, N deploy, log tập trung, tracing, health check, contract test |
| **Tổ chức** | Conway's law — ranh giới service lệch ranh giới team thì mỗi thay đổi cần nhiều team |

8 ngộ nhận về hệ phân tán: mạng luôn chạy, độ trễ bằng 0, băng thông vô hạn, mạng an toàn, cấu trúc mạng không đổi, một người quản trị, chi phí truyền bằng 0, mạng đồng nhất — đều **sai**.

## 4. Khi nào không dùng, tách thế nào

**Không nên** khi: team nhỏ; domain chưa rõ (MVP); chưa có CI/CD, container, log tập trung, tracing; không có nhu cầu scale / deploy riêng đo được.

**Distributed monolith** = tệ nhất của cả hai: nhiều service nhưng chung DB, gọi đồng bộ dây chuyền, phải deploy cùng lúc. Kiểm tra: *sửa một service có phải deploy service khác không? Service có đọc bảng của service khác không?*

**Lộ trình an toàn:** modular monolith trước (ranh giới module = ranh giới service tương lai) → tách khi có lý do đo được → **strangler fig**: dựng service mới, chuyển dần traffic qua gateway, phần cũ teo dần.

```mermaid
flowchart LR
    M["Modular monolith"] --> N["Tách Notification: chỉ nghe event"]
    N --> P["Tách Payment"]
    P --> EB["Tách Events / Booking: gọi nhau nhiều nhất, sau cùng"]
```

## 5. Bounded context và ubiquitous language

- **Ubiquitous language:** team và chuyên gia nghiệp vụ dùng chung một bộ từ, code đặt tên theo đúng từ đó (`Order.Confirm`, không phải `UpdateStatus(2)`). Chỉ "chung" **bên trong** một context.
- **Bounded context:** vùng mà một từ có **đúng một nghĩa, một model**. Sang context khác cùng từ có thể nghĩa khác → model khác, nối bằng **id**.

| Từ | Events | Booking | Khác |
|---|---|---|---|
| Hạng vé | `TicketType`: tên, giá, số phát hành | `TicketInventory`: `Reserved`, `Sold`, `xmin`; `OrderItem`: snapshot tên + giá | — |
| Người dùng | `Organizer` — vai trò của app | `customer_id` = `sub` | Identity: tài khoản, mật khẩu |

**Context map:**

| Quan hệ | Nghĩa | TicketHub |
|---|---|---|
| Upstream / downstream | Downstream phụ thuộc dữ liệu upstream; upstream không biết downstream | Events → Booking |
| Published language | Hợp đồng upstream cam kết ổn định | `*.Contracts` |
| Anti-corruption layer | Downstream dịch dữ liệu upstream sang model của mình | `TicketTypeCreatedHandler` tạo `TicketInventory` |
| Shared kernel | Phần cùng sở hữu — giữ **rất nhỏ** | `TicketHub.SharedKernel` |

## 6. Tìm ranh giới service

| Câu hỏi | Gợi ý |
|---|---|
| Năng lực nghiệp vụ nào? | Quản lý sự kiện, bán vé, thanh toán, thông báo |
| Dữ liệu nào phải đúng **cùng lúc trong một transaction**? | → cùng service |
| Cái gì thay đổi cùng nhau? | → cùng service |
| Hai phần gọi nhau nhiều cỡ nào? | Gọi nhiều → tách sau / không tách |

- **Aggregate** = ranh giới nhất quán nhỏ nhất (`Order` + `OrderItem`); không bao giờ chia một aggregate cho hai service.
- **Nguyên tắc:** dữ liệu phải nhất quán **ngay** cùng nhau → cùng service; chỉ cắt ở chỗ chấp nhận **nhất quán sau**.
- Ví dụ: `TicketInventory` thuộc **Booking** vì giữ vé = kiểm số còn + tăng `Reserved` + tạo đơn trong **một** transaction (`xmin`). Để ở Events → bán quá hoặc phải saga.

## 7. Database per service và lấy dữ liệu của service khác

**Database per service** = dữ liệu riêng tư, service khác chỉ qua API / event — không bắt buộc mỗi service một máy chủ.

| Mức | Cô lập |
|---|---|
| Bảng riêng trong DB chung | Yếu |
| **Schema riêng trong DB chung** | Vừa — **TicketHub hiện tại** |
| Database riêng cùng máy chủ | Tốt |
| Máy chủ DB riêng | Mạnh nhất, đắt nhất |

Chéo ranh giới chỉ giữ **id**, không khóa ngoại.

| Cách lấy | Được | Mất |
|---|---|---|
| **Gọi API** đồng bộ | Luôn mới | Phụ thuộc lúc chạy, thêm độ trễ |
| **Bản sao qua event** | Tự chủ, nhanh | Trễ, xử lý event trùng / sai thứ tự |
| **Snapshot** (`OrderItem` chép giá) | Đúng lịch sử, không cần cập nhật | Chỉ cho dữ liệu "chụp tại thời điểm" |
| **Ghép ở gateway / BFF** | Client gọi một lần | Chỉ để hiển thị, không dùng cho quyết định nghiệp vụ |

Câu nhớ: *API = mới nhưng phụ thuộc; bản sao = tự chủ nhưng trễ; snapshot = đúng lịch sử; ghép = chỉ hiển thị.*

## 8. Architecture test

Biến luật ranh giới thành test đỏ / xanh (TicketHub: `tests/TicketHub.ArchitectureTests`, không cần Docker):

```csharp
// Module chỉ dùng module khác qua *.Contracts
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

- `GetReferencedAssemblies()` chỉ thấy tham chiếu **thực sự dùng** — `ProjectReference` thừa không làm đỏ.
- Map thêm `Event` vào `BookingDbContext` → đỏ `Expected "booking"`, `Actual "booking,events"`.
- Thư viện có sẵn: NetArchTest, ArchUnitNET.

## 9. Đồng bộ và bất đồng bộ

| | Đồng bộ | Bất đồng bộ |
|---|---|---|
| Cách | Gọi và **chờ** trả lời (HTTP, gRPC) | Gửi message cho broker rồi **đi tiếp** |
| Bên kia phải đang chạy? | Có | Không — message chờ trong queue |
| Nhất quán | Ngay | Sau (eventual) |
| Debug | Dễ | Khó hơn — cần correlation id, tracing |

- Chuỗi đồng bộ: độ sẵn sàng **nhân** (`0,999³ ≈ 99,7%` — thêm ~86 phút chết / tháng so với một service), độ trễ **cộng**.
- **Chọn:** cần câu trả lời **ngay** → đồng bộ (giá khi giữ vé, thanh toán). Báo "**đã xảy ra**" hoặc việc chậm → bất đồng bộ (`TicketTypeCreated`, `OrderConfirmed`, `EventCancelled`).

| Loại message | Nghĩa | Gửi tới | Tên |
|---|---|---|---|
| Command | "Hãy làm X" | Một nơi | Động từ: `SendEmail` |
| Event | "X đã xảy ra" | Ai quan tâm thì nghe | Quá khứ: `OrderConfirmed` |
| Query | "Cho biết X" | Một nơi, thường đồng bộ | `GetPrice` |

TicketHub hôm nay: `IIntegrationEventPublisher` chạy **trong process, tuần tự** — hình thức là event, khi chạy vẫn đồng bộ (handler lỗi → request 500, payment đã lưu mà đơn vẫn Pending).

## 10. Message broker: work queue và pub-sub

Broker lưu message giữa producer và consumer, chờ **ack**; chưa ack thì giao lại.

```mermaid
flowchart LR
    BK["Booking"] --> X["exchange order-confirmed"]
    X --> QN["queue notification"]
    X --> QA["queue analytics"]
    QN --> N1["Notification 1"]
    QN --> N2["Notification 2"]
    QA --> A["Analytics"]
```

| | Work queue | Pub-sub |
|---|---|---|
| Cấu trúc | Nhiều consumer **một** queue | Mỗi service **một queue riêng** gắn cùng exchange |
| Mỗi message tới | **Một** consumer | **Mỗi service một bản** |
| Dùng để | Scale một service | Nhiều bên phản ứng với một event |
| Lab | A gửi email 1, 3; B gửi 2, 4 | `Publish order-1 → 2 queue nhận` |

Thực tế kết hợp: pub-sub giữa **service**, work queue giữa **instance** của một service. Consumer tắt → message nằm chờ (lab: `đang chờ: 3`, bật lại nhận đủ, `còn: 0`).

## 11. RabbitMQ và Kafka

| | RabbitMQ | Kafka |
|---|---|---|
| Mô hình | Queue — broker đẩy, theo dõi ack | Log chỉ ghi thêm — consumer kéo theo offset |
| Sau khi xử lý | **Xóa** | **Giữ** tới hết retention (mặc định 7 ngày) |
| Đọc lại | Không; queue tạo sau không nhận message cũ | Có — group mới đọc từ đầu |
| Định tuyến | Exchange `fanout` / `direct` / `topic` + binding | Topic + partition theo key |
| Thứ tự | Theo queue | Chỉ trong một partition |
| Song song | Thêm consumer | Tối đa = số partition |
| Hợp với | Command / event nghiệp vụ, retry / DLQ | Luồng sự kiện lớn, phân tích, replay |

```mermaid
flowchart LR
    L["topic: order-1 | order-2 | order-3 | order-4"] --> G1["group notification: offset 4"]
    L --> G2["group analytics mới: đọc từ 0"]
```

Chọn: nghiệp vụ giữa service → **RabbitMQ + MassTransit** (TicketHub, #64). Lưu lượng rất lớn, cần lưu lâu, nhiều hệ đọc lại → **Kafka**.

## 12. Bảo đảm giao message

| Mức | Nghĩa | Hệ quả |
|---|---|---|
| At-most-once | Gửi một lần, mất thì thôi | Có thể mất |
| **At-least-once** | Chưa ack thì giao lại | Có thể **trùng** → consumer **idempotent** (#65) |
| Exactly-once | Gần như không có giữa các hệ thật | Thực tế: at-least-once + idempotent |

- Lưu offset **trước** khi xử lý, sập → bỏ sót (at-most-once); xử lý xong **mới** lưu → đọc lại (at-least-once).
- Lưu DB xong, sập trước khi publish → mất event → **Outbox** (#68): lưu event cùng transaction, gửi sau.
- Queue của service phải **durable**, tồn tại độc lập với consumer.

## 13. API Gateway: Ocelot và YARP

```mermaid
flowchart LR
    C["Web / Mobile"] --> GW["API Gateway"]
    GW -- "/api/events/**" --> EV["Events"]
    GW -- "/api/orders/**" --> BK["Booking"]
    GW -- "/connect/**" --> ID["Identity"]
```

| Làm (việc chung) | Không làm |
|---|---|
| Một cửa vào, định tuyến, ẩn cấu trúc bên trong | Nghiệp vụ: tính giá, kiểm tồn kho, điều phối thanh toán |
| Kiểm token, CORS, rate limit, TLS termination | Thay việc service tự kiểm quyền / scope |
| Ghép response (aggregation), BFF | Chạy một instance (điểm chết duy nhất) |
| Correlation id, log truy cập, cache công khai | |

| | Ocelot | YARP |
|---|---|---|
| Là gì | Thư viện gateway cộng đồng | Thư viện reverse proxy của Microsoft |
| Cấu hình | `ocelot.json`: Upstream → Downstream | `ReverseProxy`: Routes / Clusters |
| Có sẵn | Aggregation, rate limit, QoS | Routing, load balancing, health check, transform; còn lại dùng middleware ASP.NET Core |
| Chọn | Dự án cũ đã dùng | Dự án mới — TicketHub #66 |

Cú pháp tham khảo (chạy thật ở #66):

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

## 14. TicketHub: sơ đồ service

```mermaid
flowchart LR
    C["Client"] --> GW["Gateway YARP"]
    GW --> ID["Identity: users, clients"]
    GW --> EV["Events: organizers, events, ticket_types"]
    GW --> BK["Booking: ticket_inventory, orders, order_items"]
    BK -- "đồng bộ: giá, đang mở bán?" --> EV
    BK -- "đồng bộ: thanh toán" --> PM["Payment: payments"]
    EV -. "TicketTypeCreated, EventCancelled" .-> BK
    PM -. "PaymentSucceeded / Failed" .-> BK
    BK -. "OrderConfirmed / OrderCancelled" .-> NT["Notification: email_log"]
```

Mũi tên liền = đồng bộ, đứt = event. Không mũi tên nào vào DB của service khác.

| Service | Sở hữu | Vì sao |
|---|---|---|
| Identity | Tài khoản, mật khẩu, client OAuth | Đăng nhập dùng chung nhiều app |
| Events | `organizers`, `events`, `ticket_types` | Ban tổ chức định nghĩa danh mục; organizer là vai trò của app |
| Booking | `ticket_inventory`, `orders`, `order_items` | Giữ vé cần một transaction (`xmin`) |
| Payment | `payments` (`idempotency_key` UNIQUE) | Luật tiền riêng: idempotent, không rõ kết quả, hoàn tiền |
| Notification | `email_log` | Chỉ nghe event → tách đầu tiên |

Gap hiện tại: `OrganizerEventService.CancelAsync` không báo Booking → đơn Pending chờ tới hết hạn. Đúng ra: Events phát `EventCancelled`, Booking hủy đơn + nhả vé, Payment hoàn tiền, Notification báo khách.

## 15. Trả lời phỏng vấn

Khung: **lợi ích + điều kiện + cái giá + quyết định**.

> "Microservices cho deploy và scale độc lập từng phần — ví dụ Booking chịu tải lúc mở bán mà không phải scale Events. Đổi lại mỗi lời gọi thành gọi mạng — em đo chậm hơn khoảng 4000 lần ngay trên localhost và có thể lỗi; không còn transaction chung nên thanh toán phải dùng event + Outbox, đơn chỉ nhất quán sau một lúc; vận hành cần tracing, CI/CD từng service. Vì vậy project của em bắt đầu là modular monolith — mỗi module một schema, chỉ gọi qua contract, có architecture test giữ ranh giới — rồi tách dần, Notification trước, khi có lý do rõ."

Tránh: "scale tốt, dễ bảo trì, hiện đại" mà không có điều kiện và cái giá.

## 16. Bẫy hay gặp

| Bẫy | Hậu quả | Cách đúng |
|---|---|---|
| Microservices vì "hiện đại" / CV | Chỉ nhận cái giá | Modular monolith trước, tách khi có lý do đo được |
| Distributed monolith | Chậm như microservices, cứng như monolith | DB riêng, deploy độc lập, ít gọi đồng bộ |
| Tách theo tầng kỹ thuật / tách quá nhỏ | Mọi tính năng chạm mọi service | Tách theo năng lực nghiệp vụ, bất biến |
| Một model "dùng chung" (`TicketType`, `User`) | Phình, gắn chặt | Mỗi context model riêng, nối bằng id |
| Chia một transaction cho hai service | Bán quá / saga cho việc đơn giản | Dữ liệu nhất quán cùng nhau → cùng service |
| FK / JOIN chéo ranh giới | Không tách DB được | Chỉ giữ id |
| Shared kernel phình to | Mọi service phụ thuộc nhau | Chỉ thứ thật sự chung, ổn định |
| Ranh giới chỉ trên giấy | Một `ProjectReference` "cho nhanh" là vỡ | Architecture test |
| Chuỗi gọi đồng bộ dài | Sẵn sàng nhân, trễ cộng | Event / bản sao dữ liệu, timeout + circuit breaker |
| Dùng broker cho thứ cần trả lời ngay | Vẫn chờ, thêm phức tạp | HTTP / gRPC |
| Coi "đã publish" là "đã xong" | Mất / trùng message | Idempotent, retry / DLQ, Outbox |
| Kafka như RabbitMQ (hoặc ngược lại) | Thiếu retry / không đọc lại được | Chọn theo nhu cầu (mục 11) |
| Nghiệp vụ trong gateway / một instance | Monolith mới ở cửa / điểm chết | Gateway chỉ việc chung, nhiều instance |
| Quên chi phí vận hành | Không biết request hỏng ở đâu | CI/CD, log tập trung, tracing trước khi tách |

## 17. Câu hỏi phỏng vấn hay gặp

**Câu 1: Microservices là gì? Đặc điểm cốt lõi?**
Ứng dụng gồm nhiều service tách theo **năng lực nghiệp vụ**, mỗi service deploy độc lập, sở hữu dữ liệu riêng, giao tiếp qua mạng, một team sở hữu. Cốt lõi là **độc lập**; "nhỏ" chỉ là hệ quả. → xem [mục 1](#1-microservices-là-gì)

**Câu 2: Monolith, modular monolith, microservices khác nhau thế nào?**
- Monolith: một deploy, ranh giới lỏng, bảng dùng chung.
- Modular monolith: vẫn một deploy, một DB, nhưng ranh giới chặt — mỗi module một schema, gọi nhau qua contract.
- Microservices: nhiều deploy, mỗi service một DB, gọi qua mạng, **không có transaction chung**.
- TicketHub là modular monolith: schema `events` / `booking` / `payment`, gọi qua `IEventsModule`, `IPaymentModule`. → xem [mục 2](#2-monolith-modular-monolith-microservices)

**Câu 3: Ưu và nhược điểm của microservices?**
Khung trả lời: lợi ích + điều kiện + cái giá.
- Lợi ích: deploy / scale riêng, cô lập lỗi, team tự chủ — chỉ có khi API có version, có timeout / circuit breaker.
- Cái giá: gọi mạng chậm và có thể lỗi (lab đo ~4000× so với gọi method), dữ liệu phân tán (eventual consistency, Outbox, saga), vận hành (CI/CD từng service, tracing, log tập trung), Conway's law. → xem [mục 3](#3-lợi-ích-kèm-điều-kiện-và-cái-giá) và [mục 15](#15-trả-lời-phỏng-vấn)

**Câu 4: Khi nào KHÔNG nên dùng microservices?**
Team nhỏ, domain chưa rõ (MVP), chưa có CI/CD / container / log tập trung / tracing, không có nhu cầu scale hay deploy riêng đo được. Khi đó modular monolith là lựa chọn an toàn. → xem [mục 4](#4-khi-nào-không-dùng-tách-thế-nào)

**Câu 5: Distributed monolith là gì? Nhận biết thế nào?**
Nhiều service nhưng chung DB, gọi đồng bộ dây chuyền, phải deploy cùng lúc → chậm như microservices, cứng như monolith. Hai câu kiểm tra: sửa một service có phải deploy service khác không? Service có đọc bảng của service khác không? → xem [mục 4](#4-khi-nào-không-dùng-tách-thế-nào)

**Câu 6: Chuyển từ monolith sang microservices thế nào?**
- Làm modular monolith trước: ranh giới module = ranh giới service tương lai.
- Tách khi có lý do đo được, theo **strangler fig**: dựng service mới, chuyển dần traffic qua gateway, phần cũ teo dần.
- Tách phần ít phụ thuộc trước (TicketHub: Notification chỉ nghe event), phần gọi nhau nhiều sau cùng. → xem [mục 4](#4-khi-nào-không-dùng-tách-thế-nào)

**Câu 7: Bounded context là gì? Dùng để tìm ranh giới service thế nào?**
- Bounded context: vùng mà một từ có đúng một nghĩa, một model. Cùng từ "hạng vé": Events là `TicketType` (tên, giá), Booking là `TicketInventory` (`Reserved`, `Sold`).
- Mỗi context model riêng, nối bằng **id**.
- Ranh giới service: dữ liệu phải nhất quán **ngay** trong một transaction → cùng service; chỉ cắt ở chỗ chấp nhận nhất quán sau. Không chia một aggregate cho hai service. → xem [mục 5](#5-bounded-context-và-ubiquitous-language) và [mục 6](#6-tìm-ranh-giới-service)

**Câu 8: Database per service là gì? Có bắt buộc mỗi service một máy chủ DB không?**
Không. Nghĩa là dữ liệu riêng tư, service khác chỉ đọc qua API / event. Mức cô lập từ bảng riêng → schema riêng (TicketHub hiện tại) → database riêng → máy chủ riêng. Chéo ranh giới chỉ giữ id, không khóa ngoại. → xem [mục 7](#7-database-per-service-và-lấy-dữ-liệu-của-service-khác)

**Câu 9: Service A cần dữ liệu của service B thì lấy thế nào? Không JOIN được thì sao?**
- Gọi API: luôn mới nhưng phụ thuộc lúc chạy.
- Bản sao qua event: tự chủ, nhanh nhưng trễ, phải xử lý trùng / sai thứ tự.
- Snapshot: chép giá vào `OrderItem` — đúng lịch sử.
- Ghép ở gateway / BFF: chỉ để hiển thị. → xem [mục 7](#7-database-per-service-và-lấy-dữ-liệu-của-service-khác)

**Câu 10: Khi nào gọi đồng bộ, khi nào dùng message bất đồng bộ?**
- Cần câu trả lời **ngay** → HTTP / gRPC (giá khi giữ vé, thanh toán).
- Báo "đã xảy ra" hoặc việc chậm → message (`OrderConfirmed`, `EventCancelled`).
- Chuỗi đồng bộ: độ sẵn sàng **nhân** (`0,999³ ≈ 99,7%`), độ trễ **cộng**. → xem [mục 9](#9-đồng-bộ-và-bất-đồng-bộ)

**Câu 11: Command và event khác nhau thế nào?**
Command "hãy làm X", gửi tới **một** nơi, tên động từ (`SendEmail`). Event "X đã xảy ra", ai quan tâm thì nghe, tên quá khứ (`OrderConfirmed`); bên phát không biết ai nghe. → xem [mục 9](#9-đồng-bộ-và-bất-đồng-bộ)

**Câu 12: Work queue và pub-sub khác nhau thế nào?**
Work queue: nhiều consumer chung một queue, mỗi message tới **một** consumer → scale một service. Pub-sub: mỗi service một queue riêng gắn cùng exchange → mỗi service nhận một bản. Thực tế: pub-sub giữa service, work queue giữa các instance của một service. → xem [mục 10](#10-message-broker-work-queue-và-pub-sub)

**Câu 13: RabbitMQ và Kafka khác nhau thế nào? Chọn cái nào?**
- RabbitMQ: queue, broker đẩy, xử lý xong là xóa, có exchange để định tuyến, hợp retry / DLQ.
- Kafka: log chỉ ghi thêm, consumer kéo theo offset, giữ tới hết retention, đọc lại được; thứ tự chỉ trong một partition, song song tối đa = số partition.
- Nghiệp vụ giữa service → RabbitMQ + MassTransit (TicketHub). Luồng sự kiện rất lớn, cần replay → Kafka. → xem [mục 11](#11-rabbitmq-và-kafka)

**Câu 14: At-most-once, at-least-once, exactly-once? Làm sao tránh xử lý trùng?**
Thực tế chọn at-least-once (chưa ack thì giao lại) → có thể trùng → consumer phải **idempotent**. Exactly-once gần như không có giữa các hệ thật. Lưu DB xong mà sập trước khi publish → mất event → dùng **Outbox**. → xem [mục 12](#12-bảo-đảm-giao-message)

**Câu 15: API Gateway làm gì, không nên làm gì? Ocelot hay YARP?**
- Làm việc chung: một cửa vào, định tuyến, kiểm token, CORS, rate limit, TLS, correlation id.
- Không làm nghiệp vụ, không thay việc service tự kiểm quyền; phải chạy nhiều instance (tránh điểm chết duy nhất).
- YARP (Microsoft) cho dự án mới, TicketHub dùng YARP; Ocelot thường gặp ở dự án cũ. → xem [mục 13](#13-api-gateway-ocelot-và-yarp)
