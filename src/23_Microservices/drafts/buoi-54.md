# Nháp buổi 54: Microservices — khái niệm, đánh đổi, khi nào KHÔNG nên dùng

> Kế hoạch TECH: buổi #54 (⭐ 🔴 Bắt buộc) · Kết quả cần có: **Note nêu rõ đánh đổi, tránh trả lời sáo rỗng khi phỏng vấn**.
>
> Chủ đề mới → lý thuyết chi tiết + thực hành ngay: đo cái giá của mạng bằng lab nhỏ (`NetworkCostLab`), rồi soi chính **TicketHub** (modular monolith) xem chỗ nào sẽ đổi nếu tách thành microservices. Kết quả "đã thử" chạy trên .NET 10.

---

## 1. Mục tiêu (→ README mục 1)

- Nói được microservices **là gì** bằng các đặc điểm cụ thể (không phải "chia nhỏ app"), phân biệt monolith / modular monolith / microservices.
- Kể được **lợi ích thật** (kèm điều kiện để có được) và **cái giá** (mạng, dữ liệu phân tán, vận hành, tổ chức) — có số đo và ví dụ trên TicketHub.
- Biết khi nào **không** nên dùng, nhận ra "distributed monolith".
- Có câu trả lời phỏng vấn dựa trên đánh đổi, không sáo rỗng.

---

## 2. Bản chất (→ README mục 2.A–G)

### A. Microservices là gì

Một ứng dụng gồm **nhiều service nhỏ**, mỗi service:

| Đặc điểm | Nghĩa là | Không phải |
|---|---|---|
| Theo **năng lực nghiệp vụ** | Events, Booking, Payment — mỗi service một việc của doanh nghiệp | Tách theo tầng kỹ thuật (API service, DB service) |
| **Deploy độc lập** | Sửa Payment → build, test, deploy riêng Payment, không đụng service khác | Nhiều project nhưng luôn deploy cùng lúc |
| **Sở hữu dữ liệu riêng** | Chỉ Booking đọc / ghi bảng của Booking; service khác hỏi qua API / event | Nhiều service dùng chung một database |
| Giao tiếp **qua mạng** | HTTP / gRPC (đồng bộ), message broker (bất đồng bộ) | Gọi method trong cùng process |
| Một **team** sở hữu | Team chịu trách nhiệm từ code tới vận hành | Một team ôm 15 service |

Cốt lõi là **độc lập** (deploy, dữ liệu, team) — kích thước "nhỏ" chỉ là hệ quả.

### B. Monolith, modular monolith, microservices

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

### C. Lợi ích — và điều kiện để có được

| Lợi ích | Ví dụ TicketHub | Chỉ có khi |
|---|---|---|
| Deploy độc lập | Sửa Payment không deploy lại Events | Service không phụ thuộc phiên bản của nhau (API có version, tương thích ngược) |
| Scale riêng phần nóng | Mở bán vé concert: Booking chịu tải gấp 100 lần Events | Phần nóng thật sự tách được, không chờ service khác mỗi request |
| Cô lập lỗi | Payment chết, khách vẫn xem sự kiện | Gọi nhau có timeout, circuit breaker, fallback (#41) |
| Team tự chủ | Team Payment tự chọn lịch release | Có nhiều team; một người thì không có lợi ích này |
| Công nghệ khác nhau | Search dùng Elasticsearch | Có lý do thật, không chỉ vì thích |

### D. Cái giá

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

### E. Khi nào KHÔNG nên dùng

- **Team nhỏ** (1–5 người): không có lợi ích "team tự chủ", chỉ gánh chi phí vận hành.
- **Domain chưa rõ** (sản phẩm mới, MVP): ranh giới còn đổi → tách sai thì sửa ranh giới qua mạng rất đắt (chuyển dữ liệu giữa DB, đổi API của nhiều service).
- **Chưa có nền vận hành**: CI/CD tự động, container, log tập trung, tracing, monitoring.
- **Không có nhu cầu** scale riêng / deploy riêng / cô lập lỗi.
- **Distributed monolith** (tệ nhất của cả hai): nhiều service nhưng **dùng chung DB**, gọi nhau đồng bộ thành chuỗi dài, phải **deploy cùng lúc** → chịu cái giá của mạng mà không có lợi ích độc lập.

### F. Modular monolith là bước đệm

- Bắt đầu bằng modular monolith (cách TicketHub làm): ranh giới module = ranh giới service tương lai; luật "mỗi module một schema, chỉ gọi qua Contracts / event" giữ cho việc tách **chỉ là đổi cách vận chuyển** (method → HTTP, bus trong process → broker).
- Tách **khi có lý do đo được**: một module cần scale riêng, deploy riêng, team riêng.
- **Strangler fig**: tách dần từng phần — dựng service mới, chuyển dần traffic sang (qua gateway), phần cũ teo dần — thay vì viết lại toàn bộ một lần.
- Thứ tự tách hợp lý: phần ít phụ thuộc, ranh giới rõ, hưởng lợi rõ (TicketHub dự kiến: Notification trước — #62).

### G. Trả lời phỏng vấn không sáo rỗng

Sáo rỗng: "microservices giúp scale tốt, dễ bảo trì, mỗi service độc lập".

Có đánh đổi — khung **lợi ích + điều kiện + cái giá + quyết định**:
> "Microservices cho deploy và scale độc lập từng phần — ví dụ Booking chịu tải lúc mở bán vé mà không phải scale Events. Đổi lại mỗi lời gọi thành gọi mạng: đo trên máy em chậm hơn khoảng 4000 lần so với gọi trong process, và có thể lỗi; không còn transaction chung nên thanh toán phải dùng event + Outbox, đơn hàng chỉ nhất quán sau một lúc; vận hành cần tracing, CI/CD cho từng service. Vì vậy project của em bắt đầu là modular monolith — mỗi module một schema, chỉ gọi qua contract — rồi mới tách Notification ra trước khi có lý do rõ."

---

## 3. Thực hành (→ README mục 3.A–B)

### A. Đo cái giá của mạng — `NetworkCostLab`

**Đã làm sẵn:** `src/23_Microservices/NetworkCostLab` — một console app vừa **chạy** một minimal API "Events" (cổng 5401) vừa đóng vai "Booking":
1. Gọi `catalog.GetTicketType(id)` 2000 lần (cùng process).
2. Gọi `GET /ticket-types/{id}` 2000 lần qua `HttpClient` (HTTP + JSON, localhost).
3. Tắt "Events" rồi gọi lại.

Chạy (Release để số đo không bị debug làm chậm):

```bash
cd src/23_Microservices/NetworkCostLab
dotnet run -c Release
```

### B. Soi TicketHub: tách thì cái gì đổi?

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

---

## 4. Bẫy thường gặp (→ README mục 4.A–F)

### A. Microservices vì "hiện đại" / vì CV

Không có vấn đề cần giải (scale riêng, deploy riêng, nhiều team) → chỉ nhận cái giá. Bắt đầu modular monolith, tách khi có lý do đo được.

### B. Distributed monolith

Chung DB, gọi nhau đồng bộ dây chuyền, deploy cùng lúc → chậm như microservices, cứng như monolith. Kiểm tra: "sửa một service có phải deploy service khác không?", "service có đọc bảng của service khác không?".

### C. Tách theo tầng kỹ thuật

"API service", "Data service", "Validation service" → mọi tính năng chạm mọi service. Tách theo **năng lực nghiệp vụ** (Events, Booking, Payment).

### D. Tách quá nhỏ (nanoservice)

Mỗi bảng / mỗi entity một service → một thao tác nghiệp vụ cần 5 lời gọi mạng, không transaction. Ranh giới = nhóm dữ liệu thay đổi cùng nhau (#55 — bounded context).

### E. Chuỗi gọi đồng bộ dài

A → B → C → D: độ trễ cộng dồn, một service chết là cả chuỗi chết, xác suất thành công nhân dồn (4 service 99,9% → 99,6%). Ưu tiên event / bản sao dữ liệu, gọi đồng bộ có timeout + circuit breaker.

### F. Quên chi phí vận hành

Không có CI/CD, log tập trung, tracing, health check → không ai biết request hỏng ở service nào. Chuẩn bị nền vận hành **trước** khi tách.

---

## 5. Câu hỏi tự kiểm tra (→ README mục 5, câu 1–3)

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
