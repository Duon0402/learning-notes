# Nháp buổi 56: Giao tiếp đồng bộ vs bất đồng bộ — Message Broker và API Gateway (mức khái niệm)

> Kế hoạch TECH: buổi #56 (⭐ 🔴 Bắt buộc) · Kết quả cần có: **Note mô tả luồng pub-sub và vai trò của gateway**.
>
> Buổi khái niệm: chưa dựng RabbitMQ / Kafka / YARP thật (để dành #64–66). Thực hành bằng **MessagingLab** — một broker và một log mô phỏng trong bộ nhớ, để **thấy** khác biệt giữa work queue, pub-sub, queue kiểu RabbitMQ và log kiểu Kafka; rồi đối chiếu với cách TicketHub đang "phát event". Kết quả "đã thử" chạy trên bản lời giải trong thư mục nháp.

---

## 1. Mục tiêu (→ README mục 1)

- Phân biệt **đồng bộ** (chờ câu trả lời) và **bất đồng bộ** (gửi message rồi đi tiếp); biết cái giá của từng kiểu và chọn đúng cho từng lời gọi.
- Hiểu **message broker**: queue, ack, hai mô hình **work queue** (chia việc) và **pub-sub** (mỗi bên nhận một bản).
- So sánh **RabbitMQ** (queue — đọc xong là xóa) và **Kafka** (log — đọc không xóa, đọc lại được) ở mức khái niệm.
- Hiểu **API Gateway** làm gì / không nên làm gì; Ocelot vs YARP.

---

## 2. Bản chất (→ README mục 2.N–T)

### N. Đồng bộ và bất đồng bộ — khác nhau ở chỗ "có chờ không"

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

### O. Message broker — người trung gian giữ message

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

### P. RabbitMQ — queue "thông minh": giao xong, ack xong là xóa

- Producer publish vào **exchange**, không vào queue. Exchange dựa vào **binding** để chép message sang queue: `fanout` (mọi queue đã bind), `direct` (đúng routing key), `topic` (routing key theo mẫu, vd. `order.*`).
- Broker **đẩy** (push) message cho consumer, theo dõi ack từng message; **ack xong là xóa** — không đọc lại được. Queue tạo **sau** khi publish thì không nhận được message cũ.
- Mạnh ở: định tuyến linh hoạt, retry / dead-letter / ưu tiên có sẵn, độ trễ thấp, hợp với **command và event nghiệp vụ** giữa các service. Đây là lựa chọn phổ biến nhất trong các dự án .NET (thường đi cùng **MassTransit** — #64).
- (RabbitMQ 4.x khuyên dùng **quorum queue** cho dữ liệu quan trọng; còn có **stream** — kiểu log giống Kafka. Không cần nhớ ở mức này.)

### Q. Kafka — log "ngốc", consumer tự nhớ đã đọc tới đâu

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

### R. "Đã gửi" không có nghĩa "đã xử lý" — các mức bảo đảm giao

- **At-most-once:** gửi một lần, mất thì thôi. **At-least-once:** chưa ack thì giao lại → **có thể trùng** → consumer phải **idempotent** (#65). **Exactly-once** giữa các hệ thống thật gần như không có — thực tế là at-least-once + idempotent.
- Producer cũng có thể mất event: lưu DB xong, chưa kịp publish thì sập → **Outbox** (#68): lưu event vào cùng transaction với dữ liệu, gửi sau.

### S. TicketHub đang "phát event" thế nào — bất đồng bộ về hình thức, đồng bộ khi chạy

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

### T. API Gateway — một cửa vào cho client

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

## 3. Thực hành (→ README mục 3.E–F)

### E. MessagingLab — thấy work queue, pub-sub, queue vs log

**Đã làm sẵn:** `src/23_Microservices/MessagingLab` (console, không cần Docker):
- `MiniBroker` — mô phỏng RabbitMQ: exchange fanout, binding, queue, nhiều consumer chia vòng tròn, ack xong là xóa.
- `MiniLog` — mô phỏng Kafka: log chỉ ghi thêm, offset theo consumer group.
- `Program.cs` — 5 phần: (1) gọi đồng bộ khi Notification tắt, (2) work queue, (3) pub-sub, (4) bất đồng bộ khi Notification tắt, (5) log kiểu Kafka.

**Bạn viết** (`TODO buổi #56`):
1. `MiniBroker.Publish` — fanout: chép message vào mọi queue đã bind, trả về số queue nhận.
2. `MiniLog.Poll` — đọc từ offset của group tới cuối log, lưu offset mới, **không xóa**.

Chạy: `dotnet run --project src/23_Microservices/MessagingLab`. Chưa viết TODO thì phần 1 chạy xong, phần 2 dừng ở `NotImplementedException: TODO buổi #56 (bước 1)`.

### F. Note: luồng pub-sub và vai trò gateway trên TicketHub — kết quả của buổi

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

## 4. Bẫy thường gặp (→ README mục 4.L–P)

### L. Chuỗi gọi đồng bộ dài

A → B → C → D đều chờ nhau: độ sẵn sàng nhân, độ trễ cộng, một service chậm kéo cả chuỗi (và hết thread / connection) → "distributed monolith" (#54). Chỉ gọi đồng bộ khi cần câu trả lời ngay; còn lại dùng event hoặc bản sao dữ liệu.

### M. Dùng broker cho thứ cần câu trả lời ngay

Gửi `GetPrice` qua queue rồi chờ queue trả lời → vẫn phải chờ, mà thêm broker, timeout, correlation id. Cần câu trả lời ngay thì gọi HTTP / gRPC thẳng.

### N. Coi "đã publish" là "đã xong"

Publish thành công chỉ nghĩa là broker đã nhận. Consumer có thể lỗi, nhận trùng, nhận sai thứ tự; producer có thể sập giữa lưu DB và publish. → Idempotent consumer, retry / DLQ (#65), Outbox (#68).

### O. Dùng Kafka như RabbitMQ (và ngược lại)

Kafka không có retry / DLQ / định tuyến sẵn như RabbitMQ, thứ tự chỉ trong partition, số consumer song song bị giới hạn bởi số partition. RabbitMQ không đọc lại được message cũ. Chọn theo nhu cầu (bảng 2.Q), không theo "cái nào nổi hơn".

### P. Nhét nghiệp vụ vào gateway / gateway một instance

Tính giá, kiểm quyền theo dữ liệu đơn… trong gateway → mọi đội sửa chung một chỗ, deploy chung → mất lợi ích tách service. Gateway chỉ một instance → chết là cả hệ thống chết.

---

## 5. Câu hỏi tự kiểm tra (→ README mục 5, câu 7–9)

**Câu hỏi 7 (buổi 56): Giao tiếp đồng bộ và bất đồng bộ khác nhau thế nào? Cái giá của từng kiểu, và khi nào chọn kiểu nào — cho ví dụ trên TicketHub.**

**Trả lời** *(Claude trả lời theo yêu cầu)*:
- **Đồng bộ:** bên gọi gửi request và **chờ** response (HTTP, gRPC). Cái giá: phụ thuộc lúc chạy — bên kia chết / chậm thì mình chết / chậm theo; độ sẵn sàng của chuỗi **nhân** lại (3 service 99,9% → ~99,7%), độ trễ **cộng** dồn. Được: đơn giản, có câu trả lời ngay, nhất quán tức thì, dễ debug.
- **Bất đồng bộ:** bên gửi đưa message cho broker rồi **đi tiếp**; bên nhận xử lý khi rảnh. Được: bên nhận tắt không ảnh hưởng bên gửi (message chờ trong queue), dễ thêm bên nghe, dàn tải lúc cao điểm. Cái giá: nhất quán sau; message trùng / sai thứ tự / mất nếu không cẩn thận (idempotent, Outbox); thêm broker phải vận hành; khó trace hơn.
- **Chọn:** cần câu trả lời **ngay** để đi bước tiếp → đồng bộ (Booking hỏi giá khi giữ vé, gọi Payment khi thanh toán). Báo "**đã xảy ra**" để bên khác tự phản ứng, hoặc việc chậm không cần người dùng chờ → bất đồng bộ (`TicketTypeCreated`, `OrderConfirmed` → gửi mail, `EventCancelled`).
- Lưu ý TicketHub: `IIntegrationEventPublisher` hiện chạy **trong process, tuần tự** → hình thức là event nhưng khi chạy vẫn đồng bộ (handler lỗi thì request lỗi, payment đã lưu mà đơn vẫn Pending). Thay bằng RabbitMQ ở #64 mới thật sự bất đồng bộ.

**Câu hỏi 8 (buổi 56): Work queue và pub-sub khác nhau thế nào? RabbitMQ và Kafka khác nhau ở đâu, khi nào chọn cái nào?**

**Trả lời** *(Claude trả lời theo yêu cầu)*:
- **Work queue:** nhiều consumer cùng **một** queue → mỗi message chỉ **một** consumer xử lý (lab: A gửi 1, 3; B gửi 2, 4) — dùng để scale một service. **Pub-sub:** mỗi service **một queue riêng** gắn vào cùng exchange → **mỗi service một bản** — nhiều bên phản ứng với cùng một event mà bên phát không biết họ. Thực tế kết hợp: pub-sub giữa các service, work queue giữa các instance của một service.
- **RabbitMQ:** broker "thông minh" — exchange + binding định tuyến (fanout / direct / topic), đẩy message cho consumer, **ack xong là xóa**; có sẵn retry, dead-letter; queue tạo sau không nhận message cũ.
- **Kafka:** log chỉ ghi thêm, chia partition; consumer **kéo** theo offset của group; **đọc không xóa**, giữ theo retention → group mới đọc lại từ đầu (lab: analytics đọc đủ 4); thứ tự chỉ trong một partition; chịu lưu lượng rất lớn.
- **Chọn:** command / event nghiệp vụ giữa các service, cần retry / DLQ / định tuyến linh hoạt → **RabbitMQ** (+ MassTransit) — TicketHub dùng cái này. Luồng sự kiện lưu lượng lớn, cần lưu lâu và nhiều hệ đọc lại (phân tích, đồng bộ dữ liệu, event sourcing) → **Kafka**.

**Câu hỏi 9 (buổi 56): API Gateway làm những việc gì, không nên làm gì? So sánh ngắn Ocelot và YARP.**

**Trả lời** *(Claude trả lời theo yêu cầu)*:
- **Làm** (việc chung, không nghiệp vụ): một cửa vào duy nhất cho client; **định tuyến** theo đường dẫn tới service, ẩn cấu trúc bên trong (tách / gộp service không đổi URL client); **kiểm token** ở cửa, CORS, **rate limiting**, TLS termination; **ghép** response nhiều service cho một màn hình (aggregation / BFF); gắn correlation id, log truy cập, cache response công khai.
- **Không làm:** nghiệp vụ (tính giá, kiểm tồn kho, điều phối thanh toán) — gateway sẽ thành "monolith mới ở cửa", mọi đội phải sửa và deploy chung. Không thay việc service tự kiểm quyền / scope. Không chạy một instance (điểm chết duy nhất) — chạy nhiều instance sau load balancer.
- **Ocelot:** thư viện gateway cộng đồng, cấu hình `ocelot.json` (Upstream → Downstream), có sẵn aggregation, rate limit, QoS. **YARP:** thư viện reverse proxy của Microsoft, cấu hình `ReverseProxy` (Routes / Clusters), hiệu năng cao, tùy biến bằng code + middleware ASP.NET Core (auth, rate limiter có sẵn); được khuyên cho dự án mới — TicketHub dùng YARP ở #66.
