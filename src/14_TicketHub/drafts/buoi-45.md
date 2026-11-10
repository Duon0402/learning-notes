# Nháp buổi 45: Chốt ý tưởng TicketHub — use case, user story, ERD, cấu trúc solution

> Kế hoạch TECH: buổi #45 (🔴 Bắt buộc) · Kết quả cần có: **tài liệu ~2 trang mô tả project kèm ERD, cấu trúc solution (modular monolith) và sơ đồ tách service dự kiến**.
>
> File nháp — khi xong mục 14 (hoặc khi gom các buổi project) sẽ gộp vào [README.md](../README.md), rồi xóa thư mục `drafts/`.
>
> Sản phẩm của buổi nằm ở repo riêng: `D:\MyData\MyProjects\TicketHub` → [docs/design.md](../../../../TicketHub/docs/design.md) (repo local, chưa có remote — bạn tự tạo GitHub repo khi muốn). Buổi này là buổi **thiết kế**, không có code.

---

## 1. Mục tiêu (→ README mục 1)

- Biết viết **use case**, **user story** kèm **tiêu chí chấp nhận** — thứ đi phỏng vấn hay được hỏi "bạn phân tích yêu cầu thế nào".
- Đọc / vẽ **ERD** và quyết định **dữ liệu thuộc module nào** — câu hỏi khó nhất khi chia module / service.
- Có tài liệu thiết kế TicketHub làm "hợp đồng" cho #48 trở đi.

---

## 2. Bản chất (→ README mục 2.A–E)

### A. Use case và user story

| | Use case | User story |
|---|---|---|
| Trả lời | Hệ thống **làm được gì**, cho **ai** | **Ai** cần gì và **vì sao** |
| Dạng | Tên hành động + tác nhân: "UC-05 Giữ vé — Khách" | "**Là** khách, **tôi muốn** giữ vé vài phút **để** kịp thanh toán mà không bị mua mất" |
| Dùng để | Vẽ phạm vi, chia module | Giao việc, viết test, nói chuyện với người dùng |

Vế **"để…"** quan trọng nhất: nó cho biết giá trị thật, giúp chọn giải pháp (giữ vé **10 phút** vì mục đích là "kịp thanh toán", không phải giữ mãi).

**Tiêu chí chấp nhận** (acceptance criteria) biến story thành thứ **kiểm tra được**: mỗi tiêu chí là một tình huống cụ thể "cho … khi … thì …" (Given / When / Then). Tiêu chí tốt:
- Có số liệu, trạng thái cụ thể ("còn 5 vé, giữ 2 → còn 3"), không chung chung ("hệ thống hoạt động đúng").
- Có cả **đường lỗi** (giữ quá số còn, sự kiện đã hủy), không chỉ đường thành công.
- Mỗi tiêu chí sau này thành **một test** (#50–53).

→ bước 1, 3

### B. ERD — sơ đồ thực thể và quan hệ

ERD vẽ **bảng** (thực thể), **cột** và **quan hệ** giữa chúng. Ký hiệu chân quạ (crow's foot) trong Mermaid:

| Ký hiệu | Nghĩa | Ví dụ TicketHub |
|---|---|---|
| `\|\|--\|{` | một — **một hoặc nhiều** | Sự kiện có ít nhất một hạng vé |
| `\|\|--o{` | một — **không hoặc nhiều** | Đơn có thể chưa có lần thanh toán nào |
| `\|\|--\|\|` | một — một | (không dùng trong MVP) |

Đọc từ trái sang phải: `ORDERS ||--|{ ORDER_ITEMS` = "một đơn gồm **một hoặc nhiều** dòng vé; mỗi dòng thuộc **đúng một** đơn".

Mermaid vẽ được ngay trên GitHub / VS Code (khối ` ```mermaid `), không cần công cụ ngoài.

→ bước 2

### C. Dữ liệu thuộc module nào

Trong modular monolith (mục 13, 2.F), câu hỏi khó nhất không phải "có bảng gì" mà là **bảng nào thuộc module nào**. Nguyên tắc: **ai thay đổi dữ liệu theo nghiệp vụ của mình thì sở hữu nó.**

Ví dụ TicketHub — **số vé còn**:
- Số lượng **phát hành** (100 vé hạng VIP) do ban tổ chức quyết định → Events.
- Số vé **đang giữ / đã bán** thay đổi mỗi lần đặt vé → nghiệp vụ Booking.
- Nếu để số còn ở Events: giữ vé phải **sửa bảng của Events** và **tạo đơn ở Booking** → một thao tác chạm hai module, hai schema → không còn một transaction gọn, và khi tách service thành transaction phân tán.
- Chọn: Booking giữ `ticket_inventory`; Events phát event `TicketTypeCreated` để Booking tạo dòng. Giữ vé = kiểm tra + trừ + tạo đơn **trong một schema, một transaction**.

Hai kỹ thuật đi kèm:
- **Tham chiếu bằng Id, không khóa ngoại chéo module**: `order_items.ticket_type_id` trỏ sang Events nhưng không có FOREIGN KEY → schema tách được ra database khác.
- **Bản sao lúc đặt** (snapshot): `order_items` lưu tên và giá hạng vé tại thời điểm đặt → Events đổi giá sau đó không làm sai đơn cũ; Booking hiển thị đơn không cần gọi Events.

→ bước 4

### D. Vòng đời (state machine)

Đơn hàng không chỉ là bảng mà là **một vòng đời**: `Pending` → `Confirmed` / `PaymentFailed` / `Expired` / `Cancelled`. Vẽ trước giúp:
- Thấy mọi lối ra của `Pending` → không quên trả vé ở lối nào (mọi trạng thái kết thúc trừ `Confirmed` đều nhả vé).
- Biết chuyển trạng thái nào **không hợp lệ** (đơn `Expired` không được thanh toán) → thành quy tắc trong Domain (`Order.Confirm()` ném `DomainException` nếu không `Pending`), đúng kiểu domain giàu ở mục 13.

### E. Phạm vi MVP và "ngoài phạm vi"

Ghi rõ **những gì không làm** quan trọng ngang những gì làm: chặn việc phình tính năng giữa chừng (sơ đồ ghế, mã giảm giá, hoàn vé đều hấp dẫn nhưng mỗi thứ đủ cho vài buổi). MVP chọn đủ để luyện các kỹ thuật trong kế hoạch: cache, job nền, chống tranh chấp, idempotency, Outbox, Saga.

---

## 3. Thực hành (→ README mục 3.A)

**Đã tạo sẵn:**
- Repo `D:\MyData\MyProjects\TicketHub` (`git init`, nhánh `main`, chưa commit, chưa có remote): `README.md`, [docs/design.md](../../../../TicketHub/docs/design.md) — 8 mục: phạm vi, tác nhân, use case, user story, ERD, vòng đời đơn, kiến trúc, lộ trình tách service.
- Hai `TODO (bước 3)` trong mục 4 của `design.md`.

Mở `design.md` trong VS Code, bấm `Ctrl+Shift+V` (Markdown Preview) để xem sơ đồ Mermaid. Không hiện sơ đồ thì cài extension **Markdown Preview Mermaid Support**, hoặc xem trên GitHub sau khi push.

**Bước 1 — đọc phạm vi và use case** (mục 1–3 của `design.md`, mục 2.A, 2.E ở đây). Có use case nào bạn thấy thiếu cho một trang bán vé không? Ghi lại — thuộc MVP hay để sau?

**Bước 2 — đọc ERD** (mục 5 của `design.md`, mục 2.B). Tự đọc thành lời 4 quan hệ trong sơ đồ.

**Bước 3 — tự viết 2 user story (tự viết).** US-06 (xem danh sách sự kiện), US-07 (xem đơn của tôi) trong `design.md`, theo mẫu US-01…US-05.

**Bước 4 — soi các quyết định dữ liệu** (mục 2.C, 2.D). Trả lời các câu đoán dưới đây **trước** khi đọc đáp án.

**Đoán trước khi đọc đáp án:**
1. Nếu `ticket_inventory` (số vé còn) nằm ở module Events thì thao tác giữ vé gặp vấn đề gì?
2. Vì sao `order_items` lưu lại `ticket_type_name` và `unit_price` thay vì join sang bảng `ticket_types` khi cần?
3. Vì sao `order_items.ticket_type_id` **không** có khóa ngoại tới `ticket_types`?
4. TicketHub không có bảng `users`. Vậy làm sao biết đơn nào của ai, email gửi tới đâu?
5. `payments.idempotency_key` có ràng buộc duy nhất (UK) để làm gì?
6. Vì sao tách **Notification** thành service đầu tiên mà không phải Booking?

<details>
<summary>Đáp án (mở sau khi tự trả lời)</summary>

1. Giữ vé phải vừa trừ số còn (bảng Events) vừa tạo đơn (bảng Booking) → một thao tác sửa hai module / hai schema; module Booking phải ghi vào dữ liệu của Events (phá ranh giới), và khi tách service thì thành transaction phân tán, dễ lệch (trừ vé xong nhưng tạo đơn lỗi).
2. **Snapshot**: giá và tên có thể đổi sau khi đặt; đơn phải giữ đúng giá lúc mua. Ngoài ra Booking không được đọc bảng Events — có bản sao thì xem đơn không cần gọi sang module khác.
3. Khóa ngoại chéo schema trói hai module vào cùng một database; muốn tách Events / Booking thành service với database riêng thì phải gỡ. Tính đúng đắn giữ bằng nghiệp vụ (Booking chỉ tạo inventory khi nhận `TicketTypeCreated`).
4. JWT do Identity cấp có claim `sub` (Id người dùng), `email`, `name`. Đơn lưu `customer_id = sub`; email lấy từ claim lúc đặt (hoặc lưu kèm đơn). Người dùng là việc của Identity.
5. Chống **trừ tiền hai lần** khi client gửi lại cùng yêu cầu (bấm hai lần, timeout rồi thử lại): lần sau trùng key → database từ chối / trả kết quả lần trước thay vì tạo thanh toán mới.
6. Notification chỉ **nhận event**, không module nào gọi đồng bộ vào nó, không tham gia giữ vé / thanh toán → tách ra nếu lỗi thì chỉ chậm email, không hỏng đặt vé. Booking nằm giữa mọi luồng, nhiều gọi đồng bộ → tách cuối.

</details>

---

## 4. Bẫy thường gặp (→ README mục 4.A–E)

### A. User story không có "để…"

- **Vấn đề**: "Là khách, tôi muốn giữ vé" — thiếu lý do → không biết giữ bao lâu, giữ bao nhiêu, có cần nhả không.
- **Best Practice**: luôn có vế "để…"; quyết định kỹ thuật (10 phút, tối đa 4 vé) truy được về lý do đó.

### B. Tiêu chí chấp nhận chung chung

- **Vấn đề**: "Giữ vé hoạt động đúng", "hiển thị nhanh" → không test được, mỗi người hiểu một kiểu.
- **Best Practice**: số liệu và trạng thái cụ thể, có đường lỗi; mỗi tiêu chí viết được thành một test.

### C. Chia module theo bảng thay vì theo nghiệp vụ

- **Vấn đề**: "bảng `ticket_types` thuộc Events nên mọi thứ liên quan vé để Events" → giữ vé chạm hai module.
- **Best Practice**: hỏi "ai thay đổi dữ liệu này theo nghiệp vụ của mình"; chấp nhận một khái niệm (hạng vé) xuất hiện ở hai module với hai vai trò (danh mục / tồn kho).

### D. Khóa ngoại và join chéo module

- **Vấn đề**: tiện tay thêm FOREIGN KEY / join giữa schema `booking` và `events` → monolith "dính", tách service phải đập lại.
- **Best Practice**: tham chiếu bằng Id, dữ liệu cần thì lấy qua `Contracts` hoặc lưu bản sao.

### E. Phạm vi không có "ngoài phạm vi"

- **Vấn đề**: thêm dần sơ đồ ghế, mã giảm giá… → project kéo dài, không xong bản nào để đưa vào CV.
- **Best Practice**: bảng "Trong / Ngoài MVP" ngay từ đầu; thêm tính năng = sửa tài liệu + ghi lý do (mục 8 `design.md`).

---

## 5. Câu hỏi tự kiểm tra (→ README mục 5, câu 1–3)

**Câu hỏi 1: Use case và user story khác nhau thế nào? Tiêu chí chấp nhận tốt cần gì?**

- **Trả lời**:
  - Use case: hệ thống **làm được gì, cho ai** — danh sách chức năng nhìn từ ngoài, chưa liên quan code ("UC-05 Giữ vé — Khách"); dùng vẽ phạm vi, chia module.
  - User story: **nhu cầu và lý do** của người dùng — "Là … tôi muốn … để …"; nói muốn gì và vì sao, không nói bấm nút nào.
  - Tiêu chí chấp nhận: điều kiện cụ thể để story coi là xong. Tốt khi: có số liệu / trạng thái cụ thể; có đường lỗi và trường hợp đặc biệt; mỗi tiêu chí viết được thành một test.

**Câu hỏi 2: Vì sao số vé còn (`ticket_inventory`) thuộc Booking chứ không thuộc Events, dù hạng vé do Events tạo?**

- **Trả lời**:
  - Ai thay đổi dữ liệu theo nghiệp vụ của mình thì sở hữu: Events quyết định số **phát hành**; số **đang giữ / đã bán** đổi theo đặt vé, nhả vé, thanh toán — nghiệp vụ Booking.
  - Giữ vé = kiểm tra + trừ + tạo đơn phải trọn vẹn → nằm trong một schema, một transaction. Để ở Events thì một thao tác chạm hai module: dễ "mất vé" khi bước sau lỗi, tách service phải dùng Saga.
  - Hai module nối bằng event `TicketTypeCreated` (Events phát, Booking tạo dòng tồn kho).

**Câu hỏi 3: Kể 2 kỹ thuật giữ ranh giới dữ liệu giữa các module trong TicketHub và lợi ích khi tách service sau này.**

- **Trả lời**:
  - Tham chiếu bằng Id, không khóa ngoại chéo module → database không trói hai module; tách service mang schema đi không phải gỡ ràng buộc.
  - Mỗi module chỉ đọc / ghi bảng của mình, không join chéo → tách service không phải viết lại truy vấn.
  - Cần dữ liệu module khác: gọi qua `Contracts` (sau đổi thành HTTP client) hoặc lưu bản sao (`order_items` giữ tên / giá, `orders` giữ email) → không cần gọi sang, service kia chết vẫn chạy.
  - Ranh giới cứng từ khi còn monolith → tách (#62) chủ yếu đổi cách giao tiếp, không đập lại dữ liệu.
