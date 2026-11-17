# Nháp buổi 50: xUnit — unit test đầu tiên cho Service layer

> Kế hoạch TECH: buổi #50 (🔴 Bắt buộc) · Kết quả cần có: **Có 5 unit test chạy pass**.
>
> Làm **trên TicketHub**: project test đầu tiên `tests/TicketHub.Booking.Tests`, test `BookingService.HoldAsync` (US-01) và `Order` — không database, không HTTP. Kết quả "đã thử" chạy trên project nháp xUnit v3 4.0.2 trỏ vào code TicketHub và bản nháp TicketHub.

---

## 1. Mục tiêu (→ README mục 1)

- Biết unit test là gì, khác integration test thế nào, phần nào của TicketHub hợp để unit test.
- Dựng project xUnit v3 trên **.NET 10** (Microsoft.Testing.Platform), chạy bằng `dotnet test`.
- Viết test theo **Arrange – Act – Assert**: `[Fact]`, `[Theory]`, các `Assert` hay dùng, test async.
- Thay phụ thuộc bằng **bản giả viết tay** (fake) và đồng hồ giả `FakeTimeProvider` → test nhanh, độc lập, kết quả luôn như nhau.

---

## 2. Bản chất (→ README mục 2.A–E)

### A. Unit test và các loại test khác

```mermaid
flowchart TB
    E2E["End-to-end: trình duyệt / client thật gọi hệ thống chạy đủ"]
    INT["Integration: API + DB thật (WebApplicationFactory — #52)"]
    UNIT["Unit: một class, phụ thuộc thay bằng bản giả — buổi này"]
    E2E --- INT --- UNIT
```

| | Unit | Integration | End-to-end |
|---|---|---|---|
| Kiểm | Một đơn vị logic (class / method) | Nhiều phần ghép lại + hạ tầng thật | Cả hệ thống như người dùng |
| Phụ thuộc | Giả (fake / mock) | Thật (DB, HTTP pipeline) | Thật hết |
| Tốc độ | Mili giây | Giây | Chục giây – phút |
| Bắt được | Sai logic nghiệp vụ | Sai cấu hình, SQL, mapping, middleware, concurrency | Sai luồng người dùng |
| Số lượng | Nhiều nhất | Vừa | Ít |

TicketHub hợp để unit test: **Domain** (`Order`, `TicketInventory`, `Event` — code thuần), **Application service** (`BookingService` — phụ thuộc qua interface → thay bằng bản giả), **validator** (buổi 44). Không hợp: `BookingStore` / truy vấn EF / `xmin` → integration test (#52).

### B. xUnit v3 — cú pháp

```csharp
public class OrderTests                       // mỗi class là một nhóm test
{
    [Fact]                                    // một test, không tham số
    public void Expire_pending_order_after_hold_time_sets_expired() { ... }

    [Theory]                                  // một test chạy với nhiều bộ dữ liệu
    [InlineData(0)]
    [InlineData(5)]
    public void AddItem_with_quantity_out_of_range_throws(int quantity) { ... }

    [Fact]
    public async Task Hold_...()               // test async: async Task / ValueTask (KHÔNG async void)
    {
        await _service.HoldAsync(..., TestContext.Current.CancellationToken);
    }
}
```

| Assert | Dùng khi |
|---|---|
| `Assert.Equal(expected, actual)` | So giá trị (thứ tự: **mong đợi trước**) |
| `Assert.True / False / Null / NotNull` | Điều kiện |
| `Assert.Empty(list)`, `Assert.Single(list)` (trả phần tử duy nhất) | Danh sách |
| `Assert.Collection(list, a => ..., b => ...)` | Kiểm từng phần tử theo thứ tự |
| `Assert.Throws<T>(() => ...)` | Ném **đúng kiểu** `T` (lớp con cũng fail) — trả exception để kiểm `Message` |
| `Assert.ThrowsAny<T>(...)` | `T` hoặc lớp con |
| `await Assert.ThrowsAsync<T>(() => ...)` | Phiên bản async — **phải `await`** |
| `Assert.Skip("lý do")` (v3) | Bỏ qua test lúc chạy (hiện "skipped") |

Vòng đời: xUnit tạo **một instance mới của class cho mỗi test** (đã thử: test 1 thấy instance 1, test 2 thấy instance 2) → constructor = chuẩn bị chung, field không bị test khác làm bẩn; dọn dẹp: `IDisposable` / `IAsyncLifetime`; dùng chung thứ đắt (DB, server) giữa các test: `IClassFixture<T>` (#52). Các **class** chạy song song với nhau, test trong một class chạy tuần tự.

`[Theory]`: mỗi `InlineData` là **một test riêng** trong kết quả (`AddItem_...(quantity: 0)`, `(quantity: 5)`...); dữ liệu phức tạp → `[MemberData]` / `TheoryData<T>`.

Analyzer của xUnit v3 chặn lỗi lúc build (đã thử):

| Mã | Mức | Nội dung |
|---|---|---|
| `xUnit1049` | **error** | `async void` test bị bỏ ở v3 → `async Task` |
| `xUnit2021` | **error** | `Assert.ThrowsAsync` không `await` (test sẽ pass dù không ném) |
| `xUnit1051` | warning | Method nhận `CancellationToken` → truyền `TestContext.Current.CancellationToken` |

### C. xUnit v3 trên .NET 10: Microsoft.Testing.Platform

```xml
<PropertyGroup>
  <OutputType>Exe</OutputType>                <!-- v3: project test là chương trình chạy được -->
</PropertyGroup>
<ItemGroup>
  <PackageReference Include="Microsoft.NET.Test.Sdk" Version="18.11.0" />
  <PackageReference Include="xunit.v3" Version="4.0.2" />
  <PackageReference Include="xunit.runner.visualstudio" Version="4.0.1" />
  <Using Include="Xunit" />                   <!-- template có sẵn; tự tạo thì thiếu → 'Fact' could not be found -->
</ItemGroup>
```

`dotnet test` kiểu cũ (VSTest) bị từ chối trên .NET 10 SDK (đã thử):

```text
error : Testing with VSTest target is no longer supported by Microsoft.Testing.Platform on .NET 10 SDK and later.
If you use dotnet test, you should opt-in to the new dotnet test experience.
```

→ `global.json` ở gốc repo bật chế độ mới:

```json
{ "test": { "runner": "Microsoft.Testing.Platform" } }
```

```bash
dotnet test                                                        # mọi project test trong solution
dotnet test --project tests/TicketHub.Booking.Tests
dotnet test -- --filter-class "*BookingServiceHoldTests"           # tham số sau -- đi vào xUnit
dotnet test -- --filter-method "*not_on_sale*"
```

Kết quả: `failed ...` kèm `Expected / Actual` và dòng code, cuối là `total / failed / succeeded / skipped`.

### D. Viết test tốt

```csharp
[Fact]
public async Task Hold_available_tickets_creates_pending_order_and_reserves_them()
{
    // Arrange — dựng dữ liệu
    var vip = AddTicketType(price: 500_000, quantity: 10);

    // Act — gọi ĐÚNG MỘT hành động cần kiểm
    var result = await _service.HoldAsync("user-1", "user1@test.local", Request((vip, 2)), TestContext.Current.CancellationToken);

    // Assert — kiểm kết quả và tác dụng phụ
    var order = Assert.Single(_store.Orders);
    Assert.Equal(OrderStatus.Pending, order.Status);
    Assert.Equal(2, _store.Inventories[vip].Reserved);
    Assert.Equal(1, _store.SaveChangesCount);
}
```

- Tên = **hành động + điều kiện + kết quả mong đợi** (`Hold_when_event_is_not_on_sale_throws_and_saves_nothing`) — đọc danh sách test là đọc được quy tắc nghiệp vụ.
- Một test kiểm **một hành vi**; nhiều `Assert` cho cùng hành vi là được.
- **Tất định**: không `DateTime.UtcNow`, `Guid` ngẫu nhiên trong điều kiện, mạng, file → `FakeTimeProvider` (`Advance` để tua tới — chỉ tua tới được, buổi 44).
- Kiểm cả **đường lỗi** và **tác dụng phụ**: lỗi thì không lưu gì (`SaveChangesCount == 0`), tồn kho không đổi.

### E. Bản giả (test double)

| Loại | Là gì | TicketHub |
|---|---|---|
| Dummy | Truyền cho đủ tham số, không dùng | `FakePaymentModule` trong test giữ vé |
| Stub | Trả giá trị cấu hình sẵn | `FakeEventsModule` (trả hạng vé đã đăng ký) |
| **Fake** | Cài đặt đơn giản chạy được thật | `FakeBookingStore` (Dictionary thay database) |
| Spy | Ghi lại đã được gọi thế nào | `SaveChangesCount`, `FakePaymentModule.Calls` |
| Mock | Thư viện tạo, cài kỳ vọng + kiểm lời gọi | Buổi #51 (NSubstitute / Moq) |

Viết tay: rõ ràng, không thư viện, nhưng mỗi interface một class, interface đổi là sửa fake. **Giới hạn**: `FakeBookingStore` không có transaction, không `xmin` → **không** bắt được bán quá khi hai người giữ cùng lúc (#110) — việc của integration test với PostgreSQL thật.

---

## 3. Thực hành (→ README mục 3.A)

### A. Project test đầu tiên — TicketHub

**Đã làm sẵn:**
- `global.json` (gốc TicketHub): `dotnet test` dùng Microsoft.Testing.Platform.
- `tests/TicketHub.Booking.Tests` (xunit.v3 4.0.2, `Microsoft.Extensions.TimeProvider.Testing` 10.0.0; tham chiếu `Booking.Application`), thêm vào `TicketHub.slnx`.
- `Fakes/`: `FakeBookingStore`, `FakeEventsModule`, `FakePaymentModule`.
- `BookingServiceHoldTests`: constructor dựng `FakeTimeProvider` + fake + `BookingService`; helper `AddTicketType(...)`, `Request(...)`; **một test mẫu** đầy đủ (`Hold_available_tickets_creates_pending_order_and_reserves_them`).
- 5 test khung có `Assert.Skip("TODO buổi #50")` (chạy hiện **skipped**, không pass giả).

**Bạn viết** (`TODO (buổi #50)`):
1. `Hold_when_event_is_not_on_sale_throws_and_saves_nothing`
2. `Hold_when_event_has_already_started_throws` — dùng `_time.Advance(...)`
3. `Hold_more_than_available_throws_with_remaining_count`
4. `Hold_two_ticket_types_creates_one_order_with_both_items`
5. `OrderTests.AddItem_with_quantity_out_of_range_throws` — đổi thành `[Theory]` + `[InlineData]`

Chạy: `dotnet test` (gốc TicketHub) hoặc Test Explorer của Visual Studio.

**Đoán trước khi chạy:**
1. Chưa viết gì, chạy `dotnet test` → `total / succeeded / skipped` bao nhiêu? Vì sao khung dùng `Assert.Skip` thay vì để trống thân test?
2. `[Theory]` có `[InlineData(0)]`, `[InlineData(5)]`, `[InlineData(-1)]` → kết quả đếm là 1 test hay 3? Nếu lỡ thêm `[InlineData(4)]` thì sao?
3. Constructor của `BookingServiceHoldTests` tạo `FakeBookingStore` mới. Test 3 giữ 2 vé — test 4 chạy sau có thấy 2 vé đó đã bị giữ không?
4. Viết `Assert.Throws<Exception>(...)` trong khi code ném `DomainException` → pass hay fail?
5. Quên `await` trước `Assert.ThrowsAsync<DomainException>(...)` → chuyện gì xảy ra? Còn viết test `public async void`?
6. Bỏ `global.json` rồi chạy `dotnet test` trên .NET 10 SDK → ?
7. Vì sao test 2 ("đã diễn ra") gần như không viết được nếu `BookingService` dùng `DateTime.UtcNow` thay vì `TimeProvider`?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. `total: 6, succeeded: 1, skipped: 5` (đã thử). Thân test trống → **pass** (không có Assert nào fail) → báo "6 pass" mà chưa kiểm gì; `Assert.Skip` hiện rõ còn việc chưa làm.
2. **3 test** riêng (`AddItem_...(quantity: 0)`, `(quantity: 5)`, `(quantity: -1)`) — sau khi xong: `total 8, succeeded 8` (đã thử). Thêm `4` → test đó **fail**: `Assert.Throws() Failure: No exception was thrown`, `Expected: typeof(TicketHub.SharedKernel.DomainException)` — 4 là hợp lệ (`MaxTicketsPerType = 4`).
3. **Không** — mỗi test một instance mới của class → store mới, rỗng (đã thử: instance 1, instance 2). Test độc lập, chạy thứ tự nào cũng được.
4. **Fail**: `Assert.Throws() Failure: Exception type was not an exact match`, `Expected: typeof(System.Exception)`, `Actual: typeof(TicketHub.SharedKernel.DomainException)`. Muốn chấp nhận lớp con: `Assert.ThrowsAny<Exception>`.
5. **Không build được**: `error xUnit2021: Assert.ThrowsAsync is async. The resulting task should be awaited`; `async void` → `error xUnit1049: Support for 'async void' unit tests has been removed from xUnit.net v3` (đã thử). Ở xUnit v2 / không có analyzer: test pass dù không ném gì.
6. `error : Testing with VSTest target is no longer supported by Microsoft.Testing.Platform on .NET 10 SDK and later. If you use dotnet test, you should opt-in to the new dotnet test experience.` (đã thử).
7. "Bây giờ" là giờ thật của máy chạy test → muốn sự kiện "đã diễn ra" phải đặt giờ bắt đầu trong quá khứ (validator / domain lúc tạo chặn), hoặc chờ thật; test chạy hôm nay pass, mai có thể fail. `FakeTimeProvider`: test tự quyết "bây giờ", `Advance` tua qua giờ bắt đầu.

</details>

---

## 4. Bẫy thường gặp (→ README mục 4.A–F)

### A. Test trống / chỉ gọi mà không Assert

Luôn pass → báo cáo "xanh" mà không bảo vệ gì. Mỗi test có Assert kiểm kết quả; khung chưa xong dùng `Assert.Skip`.

### B. Phụ thuộc giờ thật, dữ liệu ngẫu nhiên, thứ tự chạy

`DateTime.UtcNow`, dữ liệu dùng chung giữa test (field `static`, DB chung) → test lúc pass lúc fail ("flaky"). `TimeProvider` + `FakeTimeProvider`; mỗi test tự dựng dữ liệu (constructor).

### C. `Assert.Throws` với kiểu cha / không kiểm thông báo

`Throws<Exception>` fail vì cần đúng kiểu; chỉ kiểm "có ném" thì sai lỗi khác vẫn pass → `Throws<DomainException>` + kiểm `Message` (vd. `"Only 1 tickets left"`).

### D. Test async sai

`async void`, quên `await` `ThrowsAsync` → v3 chặn bằng analyzer (error). Không bỏ qua cảnh báo `xUnit1051` (truyền `TestContext.Current.CancellationToken`).

### E. Tưởng unit test bắt được mọi lỗi

Fake không có transaction / `xmin` / SQL thật → bán quá khi đồng thời, sai cấu hình EF, sai migration đều lọt. Unit test cho logic; integration test (#52) cho phần ghép với hạ tầng.

### F. `dotnet test` trên .NET 10 không chạy

Thiếu `global.json` (Microsoft.Testing.Platform) → lỗi VSTest; tự tạo project thiếu `<Using Include="Xunit" />` → `'Fact' could not be found`. Dùng `dotnet new xunit` hoặc chép cấu hình từ project mẫu.

---

## 5. Câu hỏi tự kiểm tra (→ README mục 5, câu 1–3)

**Câu hỏi 1 (buổi 50): Unit test khác integration test thế nào? Phần nào của TicketHub hợp để unit test, phần nào không? Vì sao unit test cần nhanh và tất định?**

- **Trả lời**:
  - **Unit**: kiểm **một đơn vị logic** (class / method), phụ thuộc thay bằng **bản giả**, chạy mili giây, bắt **sai logic nghiệp vụ**, số lượng nhiều nhất. **Integration**: kiểm **nhiều phần ghép lại + hạ tầng thật** (DB, HTTP pipeline), chạy giây, bắt sai cấu hình, SQL, mapping EF, middleware, concurrency, số lượng vừa.
  - **TicketHub hợp unit test**: Domain (`Order`, `TicketInventory`, `Event` — code thuần), Application service (`BookingService`, handler thanh toán — phụ thuộc qua interface → fake), validator (FluentValidation `TestValidate`), job có `TimeProvider`. **Không hợp**: `BookingStore` / truy vấn EF / `xmin` / migration / `ValidationFilter` + pipeline → integration test (#52).
  - **Nhanh** vì chạy **rất thường xuyên**: mỗi lần sửa code, trước mỗi commit, trên CI — hàng trăm / nghìn test phải xong trong vài giây (7 test ≈ 1,5 giây) thì người ta mới chịu chạy. **Tất định** (cùng code → cùng kết quả) vì test fail phải **có nghĩa là có bug**: test lúc pass lúc fail (phụ thuộc giờ thật, dữ liệu dùng chung, mạng) khiến người ta bỏ qua cả test fail thật → `FakeTimeProvider`, mỗi test tự dựng dữ liệu.
  - *Nhận xét:* phần so sánh đúng và đủ. Thiếu: phần nào của TicketHub hợp / không hợp unit test; lý do "nhanh và tất định" còn chung chung — cần nói rõ: chạy thường xuyên nên phải nhanh, fail phải đáng tin nên phải tất định.

**Câu hỏi 2 (buổi 50): `[Fact]` và `[Theory]` khác nhau thế nào? xUnit tạo instance của class test ra sao, điều đó giúp gì? Một test tốt gồm những phần nào (AAA, tên test)?**

- **Trả lời**:
  - **`[Fact]`**: một test, không tham số — một tình huống cố định. **`[Theory]`**: một test chạy với **nhiều bộ dữ liệu** (`[InlineData]`, `[MemberData]`, `TheoryData<T>`); mỗi bộ là **một test riêng** trong kết quả (`AddItem_...(quantity: 0)`, `(quantity: 5)`) — hợp kiểm giá trị biên (0, 5 sai; 4 đúng).
  - **Vòng đời**: xUnit tạo **một instance mới của class cho mỗi test** → constructor = phần chuẩn bị chung (`FakeTimeProvider`, fake, `BookingService` mới), field không bị test khác làm bẩn (test giữ 2 vé không ảnh hưởng test sau), test chạy thứ tự nào cũng được; dọn dẹp bằng `IDisposable` / `IAsyncLifetime`; thứ đắt dùng chung → `IClassFixture<T>`. Các class chạy song song → tránh field `static` dùng chung.
  - **Test tốt**: **Arrange** (dựng dữ liệu / trạng thái — kể cả lần giữ vé trước), **Act** (gọi **đúng một** hành động cần kiểm), **Assert** (kiểm kết quả **và** tác dụng phụ — lỗi thì không lưu, tồn kho không đổi); tên = **hành động + điều kiện + kết quả** (`Hold_when_event_is_not_on_sale_throws_and_saves_nothing`); một hành vi mỗi test; tất định (`FakeTimeProvider`); `Assert.Throws<đúng kiểu>` + kiểm `Message`; chưa xong thì `Assert.Skip`, không để trống.
  - *Nhận xét:* đúng ba ý chính (Fact / Theory, mỗi test một instance, AAA). Thiếu: mỗi bộ dữ liệu của Theory là một test riêng (dùng cho giá trị biên), constructor là chỗ chuẩn bị chung, ý nghĩa từng phần AAA (một Act, kiểm cả tác dụng phụ) và cách đặt tên test.

**Câu hỏi 3 (buổi 50): Dummy / stub / fake / spy / mock khác nhau thế nào? `FakeBookingStore` thuộc loại nào, nó không giúp kiểm được điều gì của TicketHub?**

- **Trả lời**:
  - **Dummy**: truyền cho đủ tham số, không dùng (`FakePaymentModule` trong test giữ vé). **Stub**: trả giá trị cấu hình sẵn (`FakeEventsModule`). **Fake**: cài đặt đơn giản nhưng chạy được thật (`FakeBookingStore` — Dictionary thay DB). **Spy**: ghi lại đã được gọi thế nào (`SaveChangesCount`, `FakePaymentModule.Calls`). **Mock**: thư viện tạo, cài kỳ vọng + kiểm lời gọi (#51).
  - **`FakeBookingStore`** là **fake** (lưu / đọc thật trong bộ nhớ), kiêm **spy** (`SaveChangesCount` để kiểm "lỗi thì không lưu").
  - **Không kiểm được**: transaction (lỗi giữa chừng có rollback không), **`xmin` / optimistic concurrency** → hai người giữ vé cuối cùng lúc vẫn "bán quá" được trong fake (US-01, đã thử đúng trên PostgreSQL ở #110); SQL / mapping EF thật (cột, `numeric(12,2)`, `Include`, `HasConversion`), ràng buộc DB (`UNIQUE`, khóa ngoại), migration. Fake chỉ đúng **bằng** những gì mình viết vào nó — muốn chắc phần đó phải integration test với DB thật (#52).
  - *Nhận xét:* năm định nghĩa đúng, xếp `FakeBookingStore` đúng loại. Thiếu vế cuối của câu hỏi: fake **không** giúp kiểm transaction, concurrency (`xmin`), SQL / mapping và ràng buộc DB thật; bổ sung `SaveChangesCount` là dạng spy.
