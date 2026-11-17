# Nháp buổi 51: NSubstitute — mock phụ thuộc khi unit test

> Kế hoạch TECH: buổi #51 (🔴 Bắt buộc) · Kết quả cần có: **Test chạy được mà không cần database**.
>
> Làm **trên TicketHub** `tests/TicketHub.Booking.Tests`: test `BookingService.PayAsync` (US-02) và hai handler kết quả thanh toán bằng **NSubstitute** thay cho class fake viết tay. Kết quả "đã thử" chạy trên project nháp NSubstitute 6.2.0 trỏ vào code TicketHub và bản nháp TicketHub có lời giải.

---

## 1. Mục tiêu (→ README mục 1)

- Dùng thư viện mock (**NSubstitute**) tạo bản giả cho interface lúc chạy: cấu hình giá trị trả về (stub), kiểm lời gọi (mock).
- Phân biệt **kiểm trạng thái** (state) và **kiểm tương tác** (interaction) — khi nào nên dùng `Received` / `DidNotReceive`.
- Kiểm log bằng `FakeLogger` (vì `LogXxx` là extension method, mock không chặn được).
- Biết Moq viết tương đương ra sao và chọn thư viện nào; biết các bẫy: giá trị mặc định khi chưa cấu hình, so khớp tham số, mock quá tay.

---

## 2. Bản chất (→ README mục 2.F–I)

### F. Thư viện mock làm gì

Buổi #50 viết tay `FakeBookingStore`, `FakeEventsModule`, `FakePaymentModule` — mỗi interface một class. Thư viện mock **sinh class đó lúc chạy** (NSubstitute dùng Castle DynamicProxy): class cài interface (hoặc ghi đè member `virtual`), ghi lại mọi lời gọi, trả giá trị mình cấu hình.

```csharp
var payments = Substitute.For<IPaymentModule>();                       // tạo bản giả

payments.PayAsync(orderId, Arg.Any<decimal>(), Arg.Any<CancellationToken>())
    .Returns(PaymentOutcome.Failed);                                    // stub: gọi thế này → trả thế kia

await payments.Received(1).PayAsync(orderId, 1_000_000, Arg.Any<CancellationToken>()); // mock: đã được gọi đúng 1 lần
await payments.DidNotReceive().PayAsync(Arg.Any<Guid>(), Arg.Any<decimal>(), Arg.Any<CancellationToken>());
```

| Cú pháp | Nghĩa |
|---|---|
| `Substitute.For<IX>()` | Tạo bản giả |
| `.Returns(x)` / `.Returns(x, y)` | Trả `x` (lần lượt `x` rồi `y`); method `Task<T>` → tự bọc `Task.FromResult` |
| `Arg.Any<T>()` / `Arg.Is<T>(v => ...)` | Tham số nào cũng khớp / khớp theo điều kiện |
| `.Received(n)` / `.DidNotReceive()` | Kiểm đã gọi đúng `n` lần / chưa gọi lần nào |
| `.ThrowsAsync(ex)` (`NSubstitute.ExceptionExtensions`) | Giả lỗi |

**Chưa cấu hình** thì trả **giá trị mặc định**: kiểu tham chiếu (class) → `null`, enum / số → `0`, `Task<T>` → task đã xong chứa giá trị mặc định đó; `string` → `""`; kiểu interface → một substitute lồng.

### G. Stub và mock — kiểm trạng thái hay kiểm tương tác

- **Kiểm trạng thái** (state): gọi xong, xem kết quả trả về và object thật đổi thế nào (`order.Status == Confirmed`, `inventory.Sold == 2`). Ưu tiên cách này — không phụ thuộc code làm **bằng cách nào**.
- **Kiểm tương tác** (interaction): xem có gọi phụ thuộc không, mấy lần, tham số gì. Dùng khi **lời gọi chính là kết quả** cần có: trừ tiền (`IPaymentModule.PayAsync`), lưu (`SaveChangesAsync`), gửi mail — và nhất là **không được gọi** (đơn hết hạn thì không trừ tiền).
- Không kiểm những lời gọi "đọc" nội bộ (`GetOrderAsync` được gọi 1 lần) — đổi cách cài đặt là test vỡ dù hành vi vẫn đúng (**over-specification**).
- Không mock **entity / domain** (`Order`, `TicketInventory`) — dùng object thật; chỉ giả **ranh giới** (store, module khác, đồng hồ).

### H. NSubstitute và Moq

| | NSubstitute 6.2.0 | Moq 4.21.0 |
|---|---|---|
| Tạo | `var p = Substitute.For<IPaymentModule>();` | `var p = new Mock<IPaymentModule>();` truyền `p.Object` |
| Stub | `p.PayAsync(id, Arg.Any<decimal>(), Arg.Any<CancellationToken>()).Returns(PaymentOutcome.Failed);` | `p.Setup(x => x.PayAsync(id, It.IsAny<decimal>(), It.IsAny<CancellationToken>())).ReturnsAsync(PaymentOutcome.Failed);` |
| Kiểm gọi | `p.Received(1).PayAsync(...)` | `p.Verify(x => x.PayAsync(...), Times.Once)` |
| Giấy phép | BSD-3 | BSD-3 |

Cùng sức mạnh; NSubstitute gọn hơn (không `.Object`, không lambda). Moq: tháng 8/2023 bản 4.20.0 nhúng **SponsorLink** (lúc build đọc email trong git config, băm rồi gửi đi) → cộng đồng phản đối, gỡ ở bản sau; nhiều team chuyển sang NSubstitute. Bài này dùng NSubstitute + `NSubstitute.Analyzers.CSharp` 1.0.17 (cảnh báo dùng sai lúc build).

### I. Log: `FakeLogger` thay vì mock `ILogger`

`logger.LogCritical(...)` là **extension method** (static) → NSubstitute không chặn được; thứ thực sự được gọi là `ILogger.Log<TState>(...)` với state nội bộ, rất khó so khớp. `Microsoft.Extensions.Diagnostics.Testing` 10.11.0 có `FakeLogger<T>`: ghi lại mọi dòng log.

```csharp
var logger = new FakeLogger<PaymentSucceededHandler>();
// ... chạy handler ...
var log = Assert.Single(logger.Collector.GetSnapshot());
Assert.Equal(LogLevel.Critical, log.Level);
Assert.Contains("needs refund", log.Message);   // Message = câu đã điền tham số
```

Kiểm log khi log **là hành vi cần có** (Critical "cần hoàn tiền" để người vận hành xử lý); không kiểm từng dòng Information.

---

## 3. Thực hành (→ README mục 3.B)

### B. Mock phụ thuộc — TicketHub

**Đã làm sẵn:**
- Thêm package vào `tests/TicketHub.Booking.Tests`: `NSubstitute` 6.2.0, `NSubstitute.Analyzers.CSharp` 1.0.17, `Microsoft.Extensions.Diagnostics.Testing` 10.11.0.
- `BookingServicePayTests`: store / events / payments là `Substitute.For<...>()`, `FakeTimeProvider`; helper `PendingOrder(customerId)` (đơn 2 vé × 500.000, cấu hình `GetOrderAsync` trả đơn); **test mẫu** `Pay_pending_order_charges_total_once`.
- `PaymentResultHandlersTests`: store là substitute, logger là `FakeLogger<T>`; helper `HeldOrder()` (đơn Pending + tồn kho đã giữ 2 vé, cấu hình store trả cả hai); **test mẫu** `Succeeded_confirms_order_and_moves_tickets_to_sold`.
- 5 test khung có `Assert.Skip("TODO buổi #51")`. Test giữ vé của #50 vẫn dùng fake viết tay — để so sánh.

**Bạn viết** (`TODO buổi #51`):
1. `Pay_order_of_another_customer_returns_null_and_does_not_charge`
2. `Pay_confirmed_order_returns_already_paid_without_charging`
3. `Pay_expired_order_throws_and_does_not_charge` — dùng `_time.Advance(...)`
4. `Succeeded_for_expired_order_logs_critical_and_saves_nothing` — dùng `FakeLogger`
5. `Failed_marks_order_and_releases_tickets`

Chạy: `dotnet test` (gốc TicketHub) hoặc Test Explorer.

**Đoán trước khi chạy:**
1. Chưa viết gì, chạy `dotnet test` → `total / succeeded / skipped` bao nhiêu?
2. Test mẫu xóa dòng `_payments.PayAsync(...).Returns(PaymentOutcome.Failed)` (không cấu hình gì) → `result.Payment` là gì? Nguy hiểm ở đâu nếu test chỉ kiểm `Assert.Equal("Succeeded", result.Payment)`?
3. Trong `PendingOrder`, đổi `Arg.Any<CancellationToken>()` thành `CancellationToken.None` (test vẫn truyền `TestContext.Current.CancellationToken`) → `PayAsync` trả gì, test mẫu fail ở dòng nào?
4. Test mẫu stub cổng trả `Failed` — nhưng `result.OrderStatus` là `"Pending"`, không phải `"PaymentFailed"`. Vì sao? Ai đổi trạng thái đơn trong chương trình thật?
5. Đổi `Received(1)` thành `Received(2)` trong test mẫu → báo lỗi gì?
6. Thay `FakeLogger` bằng `Substitute.For<ILogger<PaymentSucceededHandler>>()` rồi kiểm `logger.Received().LogCritical(...)` → build và chạy ra sao?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. `total: 14, succeeded: 9, skipped: 5` (đã thử) — 7 test #50 + 2 test mẫu; sau khi xong: `total 14, succeeded 14` (đã thử trên bản có lời giải).
2. `"Succeeded"` (đã thử): `PaymentOutcome` chưa cấu hình → `default` = giá trị 0 = `Succeeded` (phần tử đầu enum). Test "trả Succeeded" **pass dù không hề cấu hình** — pass vì giá trị mặc định chứ không phải vì code đúng. Vì vậy test mẫu cố ý stub `Failed`.
3. Stub chỉ khớp đúng token `None`, lời gọi thật mang token khác → không khớp → trả mặc định `null` (đã thử) → `PayAsync` coi như "không có đơn" → trả `null` → fail ở `Assert.NotNull(result)`. Token (và tham số "phụ") luôn dùng `Arg.Any<CancellationToken>()`.
4. `BookingService.PayAsync` **không** đổi trạng thái đơn — nó chỉ gọi Payment và trả kết quả (đã thử: `OrderStatus = Pending, Payment = Failed`). Chương trình thật: `PaymentService` phát event `PaymentFailed` → `PaymentFailedHandler` (Booking) mới `MarkPaymentFailed` + nhả vé. Unit test thay Payment bằng substitute → không có event, không handler chạy → test handler riêng (test 4–5); ghép cả chuỗi là việc integration test (#52).
5. `Expected to receive exactly 2 calls matching: PayAsync(...)` … `Actually received 1 matching call` (đã thử) — liệt kê luôn lời gọi thật.
6. Build có cảnh báo của analyzer: `NS1001` (member `LogCritical` không chặn được — extension method) và `NS5000` (Received không kiểm gì); chạy **fail**: `Actually received no matching calls. Received 1 non-matching call` (đã thử) — lời gọi thật là `ILogger.Log<...>(...)`, không phải `LogCritical`. → dùng `FakeLogger`.

</details>

---

## 4. Bẫy thường gặp (→ README mục 4.G–L)

### G. Quên cấu hình, test vẫn pass

Substitute chưa cấu hình trả mặc định (`null`, `0`, enum đầu tiên) → test có thể pass vì mặc định trùng giá trị mong đợi (`PaymentOutcome.Succeeded`). Stub giá trị **khác mặc định**, hoặc kiểm thêm `Received`.

### H. Tham số không khớp → stub "không chạy"

Stub với giá trị cụ thể (token, số tiền, id) mà lời gọi thật khác một chút → trả mặc định, lỗi lại hiện ở chỗ khác (`null` → "không có đơn"). Tham số không quan trọng dùng `Arg.Any<T>()`; `decimal` / id quan trọng thì so đúng giá trị khi **kiểm** (`Received`).

### I. Mock thứ không chặn được

Extension method (`ILogger.LogXxx`), method `static`, member không `virtual` của class → NSubstitute không chặn, cấu hình / kiểm "không ăn" (`NS1001`). Mock **interface**; log dùng `FakeLogger`; bật `NSubstitute.Analyzers.CSharp`.

### J. `Received()` không kèm lời gọi

`_store.Received(1);` đứng một mình không kiểm gì (`NS5000`) — phải gọi member ngay sau: `_store.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>())`.

### K. Mock quá tay (over-mocking / over-specification)

Mock cả entity, kiểm mọi lời gọi đọc (`GetOrderAsync` 1 lần, `GetInventoriesAsync` với đúng list) → test chép lại code, đổi cài đặt là vỡ dù hành vi đúng. Kiểm **kết quả + tác dụng ra ngoài** (trừ tiền, lưu, log Critical); entity dùng thật; "don't mock what you don't own" — đừng mock `DbContext` / `HttpClient`, bọc sau interface của mình.

### L. Mock pass, chương trình thật vẫn sai

Mock đúng **bằng** những gì mình cấu hình: stub `PayAsync` trả `Failed` không có nghĩa `PaymentService` thật trả `Failed` khi cổng 402, cũng không chạy handler. Unit test cho logic từng class; integration test (#52) cho chuỗi thật.

---

## 5. Câu hỏi tự kiểm tra (→ README mục 5, câu 4–6)

**Câu hỏi 4 (buổi 51): Thư viện mock (NSubstitute) khác fake viết tay (buổi #50) thế nào? Nó tạo bản giả bằng cách nào? Khi nào vẫn nên viết fake tay?**

- **Trả lời**:
  - **Cách tạo**: `Substitute.For<IX>()` → lúc chạy sinh một class cài interface (Castle DynamicProxy), **ghi lại mọi lời gọi**, trả giá trị đã cấu hình (`.Returns`); chưa cấu hình → giá trị mặc định (`null`, `0`, enum đầu tiên — `PaymentOutcome.Succeeded`). Chỉ chặn được **interface** và member **`virtual`** — không chặn extension / `static` / member thường (`NS1001`).
  - **Khác fake viết tay**: không phải viết class `Fake*` cho mỗi interface, interface thêm method không phải sửa fake; **mỗi test tự cấu hình** đúng phần mình cần ngay trong test (đọc test là thấy dữ liệu); **kiểm lời gọi có sẵn** (`Received(1)`, `DidNotReceive`) thay vì tự viết bộ đếm (`SaveChangesCount`, `Calls`). Đổi lại: không có **hành vi** — substitute không "nhớ" gì (`AddOrder` rồi `GetOrderAsync` không trả lại đơn đó), cấu hình sai tham số là âm thầm trả mặc định.
  - **Vẫn nên viết fake tay** khi bản giả cần **trạng thái / logic chạy được thật**: store trong bộ nhớ thêm rồi đọc lại (`FakeBookingStore` cho test `HoldAsync` — nhiều lần giữ vé nối nhau), dùng lại ở rất nhiều test (cấu hình mock lặp đi lặp lại), hoặc phụ thuộc không phải interface. Fake "chính chủ" có sẵn thì dùng luôn: `FakeTimeProvider`, `FakeLogger`.
  - *Nhận xét:* đúng phần cơ chế (sinh class lúc chạy, ghi lời gọi, trả giá trị cấu hình, chưa cấu hình → mặc định). Thiếu: so sánh với fake tay (không viết class, cấu hình theo từng test, `Received` có sẵn; đổi lại không có trạng thái) và vế "khi nào vẫn viết fake tay"; nói thêm giới hạn chỉ chặn interface / `virtual`.

**Câu hỏi 5 (buổi 51): Kiểm trạng thái và kiểm tương tác (`Received` / `DidNotReceive`) khác nhau thế nào? Trong test `PayAsync`, lời gọi nào đáng kiểm, lời gọi nào không? Mock quá tay gây hại gì?**

- **Trả lời**:
  - **Kiểm trạng thái**: gọi xong, xem **kết quả trả về** và **object thật đã đổi thế nào** (`result.Payment == "AlreadyPaid"`, `order.Status == PaymentFailed`, `inventory.Reserved == 0`). Không quan tâm code làm bằng cách nào → ưu tiên.
  - **Kiểm tương tác**: xem phụ thuộc **có được gọi không, mấy lần, tham số gì** — `Received(n)` (đúng `n` lần), `DidNotReceive()` (không lần nào). Dùng khi **lời gọi chính là hành vi cần có** và không có trạng thái nào để nhìn: trừ tiền, lưu, gửi mail.
  - **Trong `PayAsync`**: đáng kiểm — `IPaymentModule.PayAsync`: **đúng 1 lần, đúng số tiền** khi đơn Pending (`Received(1).PayAsync(order.Id, 1_000_000, ...)`); **không lần nào** khi đơn không phải của mình / đã Confirmed / hết hạn (`DidNotReceive`) — sai ở đây là trừ tiền khách. Không đáng kiểm — lời gọi **đọc**: `GetOrderAsync` được gọi 1 lần, gọi trước hay sau `GetUtcNow`; đó là chi tiết cài đặt, kết quả đúng thì chắc chắn đã đọc.
  - **Mock quá tay** (kiểm mọi lời gọi, mock cả entity): test thành bản sao của code → **đổi cách cài đặt** (gộp truy vấn, thêm cache, đổi thứ tự) là test vỡ dù hành vi vẫn đúng → người ta sửa test cho "xanh" theo code mới, test hết bảo vệ; mock entity (`Order`) thì test đi qua logic giả thay vì logic thật cần kiểm.
  - *Nhận xét:* đúng nghĩa `Received(n)` / `DidNotReceive()` và đúng lời gọi đáng kiểm (đã gọi thanh toán chưa). Thiếu: định nghĩa kiểm trạng thái và so với kiểm tương tác, lời gọi **không** đáng kiểm (đọc dữ liệu), và tác hại của mock quá tay (test vỡ khi đổi cài đặt dù hành vi đúng).

**Câu hỏi 6 (buổi 51): Vì sao không kiểm log bằng `Substitute.For<ILogger<T>>()` được? `FakeLogger` giải quyết thế nào? Chọn NSubstitute hay Moq, vì sao?**

- **Trả lời**:
  - **Không kiểm được**: `logger.LogCritical(...)` là **extension method** (static, nằm ngoài interface) → NSubstitute không chặn được. Thứ thực sự gọi vào substitute là `ILogger.Log<TState>(level, eventId, state, exception, formatter)` với `state` là kiểu nội bộ của thư viện log → rất khó so khớp. Kết quả (đã thử): analyzer cảnh báo `NS1001` + `NS5000`, test **fail** "Actually received no matching calls. Received 1 non-matching call".
  - **`FakeLogger<T>`** (`Microsoft.Extensions.Diagnostics.Testing`): một `ILogger` thật, **ghi lại mọi dòng log** thành `FakeLogRecord` (`Level`, `Message` — câu đã điền tham số, `Exception`, `StructuredState`); đọc qua `logger.Collector`: `GetSnapshot()`, `LatestRecord`, `Count`. Test kiểm như dữ liệu bình thường: `Assert.Single` → `Level == Critical` → `Message` chứa `"needs refund"`.
  - **Chọn NSubstitute**: cú pháp gọn — gọi method như code thật rồi `.Returns(...)`, `Received(1).PayAsync(...)`; không có `.Object`, không lambda `Setup(x => ...)` / `Verify(..., Times.Once)`. Có analyzer (`NSubstitute.Analyzers.CSharp`) bắt dùng sai lúc build. Giấy phép BSD-3, không có sự cố kiểu **SponsorLink** của Moq 4.20.0 (2023, đọc email trong git config lúc build). Moq vẫn dùng tốt, phổ biến ở code cũ — đọc được cả hai; dự án đang dùng gì thì theo đó.
  - *Nhận xét:* đúng lý do chính (extension method nên không chặn được) và chọn NSubstitute vì cú pháp đơn giản. Thiếu: thứ thực sự được gọi là `ILogger.Log<TState>` khó so khớp, cách `FakeLogger` hoạt động (ghi lại `FakeLogRecord`, đọc qua `Collector`), thêm lý do chọn (analyzer, sự cố SponsorLink của Moq).
