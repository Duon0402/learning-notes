# Testing — xUnit, mock, integration test — Sổ tay tra cứu (Mục 22)

> **Dùng khi:** cần nhớ lại cách viết unit / integration test trong .NET, tra attribute xUnit v3, cú pháp NSubstitute, lệnh `dotnet test` / coverage, ôn phỏng vấn.
> **Phiên bản:** .NET 10 · `xunit.v3` 4.0.2 · `xunit.runner.visualstudio` 4.0.1 · `Microsoft.NET.Test.Sdk` 18.11.0 (`dotnet test` chạy bằng Microsoft.Testing.Platform qua `global.json`) · `Microsoft.Extensions.TimeProvider.Testing` 10.0.0 · `NSubstitute` 6.2.0 + `NSubstitute.Analyzers.CSharp` 1.0.17 · `Microsoft.Extensions.Diagnostics.Testing` 10.11.0 · `Microsoft.AspNetCore.Mvc.Testing` 10.0.15 · `Testcontainers.PostgreSql` 4.17.0 (`postgres:18-alpine`) · `Microsoft.Testing.Extensions.CodeCoverage` 18.12.0.
> **Bài học đầy đủ + số đo thật:** [README.md](README.md) · **Code thật:** TicketHub — `global.json`, `tests/TicketHub.Booking.Tests` (unit: `Fakes/`, `BookingServiceHoldTests`, `BookingServicePayTests`, `PaymentResultHandlersTests`), `tests/TicketHub.Api.Tests` (integration: `Infrastructure/TicketHubApiFactory.cs`, `TestAuthHandler.cs`, `Scenarios.cs`, `FakePaymentGateway.cs`).

## Mục lục

- [0. Tra nhanh](#0-tra-nhanh)
- **Khái niệm**
  - [1. Các loại test và kim tự tháp](#1-các-loại-test-và-kim-tự-tháp)
  - [2. xUnit v3 trên .NET 10 (Microsoft.Testing.Platform)](#2-xunit-v3-trên-net-10-microsofttestingplatform)
  - [3. Viết một test tốt](#3-viết-một-test-tốt)
  - [4. Vòng đời, fixture, chạy song song](#4-vòng-đời-fixture-chạy-song-song)
  - [5. Bản giả (test double) và đồng hồ giả](#5-bản-giả-test-double-và-đồng-hồ-giả)
  - [6. NSubstitute (và Moq)](#6-nsubstitute-và-moq)
  - [7. Kiểm trạng thái hay kiểm tương tác](#7-kiểm-trạng-thái-hay-kiểm-tương-tác)
  - [8. Kiểm log: FakeLogger](#8-kiểm-log-fakelogger)
  - [9. Integration test: WebApplicationFactory](#9-integration-test-webapplicationfactory)
  - [10. Database thật: Testcontainers](#10-database-thật-testcontainers)
  - [11. Thay hạ tầng: ConfigureTestServices](#11-thay-hạ-tầng-configuretestservices)
  - [12. Dùng chung app, test vẫn độc lập](#12-dùng-chung-app-test-vẫn-độc-lập)
  - [13. Code coverage](#13-code-coverage)
  - [14. Coverage không đo chất lượng: mutation testing](#14-coverage-không-đo-chất-lượng-mutation-testing)
  - [15. TDD và các kiểu test khác](#15-tdd-và-các-kiểu-test-khác)
- **Thực hành**
  - [16. TicketHub: unit test (buổi 50–51)](#16-tickethub-unit-test-buổi-5051)
  - [17. TicketHub: integration test (buổi 52)](#17-tickethub-integration-test-buổi-52)
  - [18. TicketHub: phủ endpoint chính (buổi 53)](#18-tickethub-phủ-endpoint-chính-buổi-53)
- **Tra cứu**
  - [19. Attribute và API xUnit v3](#19-attribute-và-api-xunit-v3)
  - [20. Assert hay dùng](#20-assert-hay-dùng)
  - [21. Lệnh dotnet test và coverage](#21-lệnh-dotnet-test-và-coverage)
  - [22. Bảng so sánh](#22-bảng-so-sánh)
  - [23. Bẫy hay gặp](#23-bẫy-hay-gặp)
  - [24. Câu hỏi phỏng vấn](#24-câu-hỏi-phỏng-vấn)
  - [25. Nguồn](#25-nguồn)

---

## 0. Tra nhanh

| Cần làm gì | Lệnh / API / cú pháp | Xem |
|---|---|---|
| Chạy mọi test trong solution | `dotnet test` (cần `global.json` bật Microsoft.Testing.Platform) | [2](#2-xunit-v3-trên-net-10-microsofttestingplatform) |
| Chạy một project (unit, không cần Docker) | `dotnet test --project tests/TicketHub.Booking.Tests` | [21](#21-lệnh-dotnet-test-và-coverage) |
| Lọc theo class / method | `dotnet test -- --filter-class "*PaymentEndpointsTests"` · `--filter-method "*Hold*"` | [21](#21-lệnh-dotnet-test-và-coverage) |
| Một test chạy với nhiều bộ dữ liệu | `[Theory]` + `[InlineData(...)]` / `[MemberData]` / `TheoryData<T>` | [19](#19-attribute-và-api-xunit-v3) |
| Test chưa xong mà không "pass giả" | `Assert.Skip("TODO")` | [3](#3-viết-một-test-tốt) |
| Kiểm ném đúng exception | `var ex = await Assert.ThrowsAsync<DomainException>(...)` rồi kiểm `ex.Message` | [20](#20-assert-hay-dùng) |
| Tua thời gian trong test | `FakeTimeProvider` + `Advance(...)`; code dùng `TimeProvider` | [5](#5-bản-giả-test-double-và-đồng-hồ-giả) |
| Tạo mock / stub | `Substitute.For<IX>()` + `.Returns(...)` | [6](#6-nsubstitute-và-moq) |
| Kiểm đã gọi / không gọi | `.Received(1).M(...)` / `.DidNotReceive().M(...)` | [7](#7-kiểm-trạng-thái-hay-kiểm-tương-tác) |
| Kiểm log | `FakeLogger<T>` → `Collector.GetSnapshot()` | [8](#8-kiểm-log-fakelogger) |
| Chạy API thật trong test | `WebApplicationFactory<Program>` → `CreateClient()` | [9](#9-integration-test-webapplicationfactory) |
| PostgreSQL thật, dùng xong bỏ | `new PostgreSqlBuilder("postgres:18-alpine").Build()` | [10](#10-database-thật-testcontainers) |
| Thay JWT / Redis / cổng thanh toán | `builder.ConfigureTestServices(...)` | [11](#11-thay-hạ-tầng-configuretestservices) |
| Một app + một container cho mọi class | `ICollectionFixture<T>` + `[Collection(...)]` | [12](#12-dùng-chung-app-test-vẫn-độc-lập) |
| Đo coverage | `dotnet test --coverage --coverage-output-format cobertura` | [13](#13-code-coverage) |
| Biết test có kiểm thật không | Cố ý làm hỏng code (mutation testing, Stryker.NET) | [14](#14-coverage-không-đo-chất-lượng-mutation-testing) |

---

## 1. Các loại test và kim tự tháp

**Là gì**

| | Unit | Integration | End-to-end |
|---|---|---|---|
| Kiểm | Một đơn vị logic (class / method) | Nhiều phần ghép + hạ tầng thật (DB, pipeline HTTP) | Cả hệ thống như người dùng (UI / nhiều service) |
| Phụ thuộc | Bản giả (fake / mock) | Thật (chỉ thay thứ bên ngoài) | Thật hết |
| Tốc độ | Mili giây | Giây | Chục giây – phút |
| Bắt được | Sai logic nghiệp vụ | Sai route, auth, filter, JSON, SQL / mapping EF, migration, middleware, concurrency | Sai luồng người dùng |
| Số lượng | Nhiều nhất | Vừa | Ít |

**Sơ đồ** — kim tự tháp test

```mermaid
flowchart TD
    E2E["End-to-end: ít, chậm, dễ vỡ"] --> INT["Integration: vừa, giây, chỗ ghép + hạ tầng"]
    INT --> UNIT["Unit: nhiều, mili giây, logic"]
```

**Ví dụ** (TicketHub)
- Hợp unit test: **Domain** (`Order`, `TicketInventory`, `Event` — code thuần), **Application service** (`BookingService`, handler thanh toán — phụ thuộc qua interface), **validator**, job có `TimeProvider`.
- Không hợp unit test: `BookingStore`, truy vấn EF, `xmin`, migration, `ValidationFilter` + pipeline → integration test.
- Đo thật: 14 unit test ≈ 1 giây; 7 integration test ≈ 10 giây + Docker.

**Lưu ý**
- Unit test phải **nhanh** (chạy mỗi lần sửa, trước commit, trên CI) và **tất định** (fail phải có nghĩa là có bug; test lúc pass lúc fail khiến người ta bỏ qua cả fail thật).
- Integration test không thay unit test và ngược lại.

→ README [2.A](README.md#a-unit-test-và-các-loại-test-khác-buổi-50), [2.N](README.md#n-kim-tự-tháp-test-buổi-52)

## 2. xUnit v3 trên .NET 10 (Microsoft.Testing.Platform)

**Là gì** — xUnit v3: project test là **chương trình chạy được** (`OutputType=Exe`). .NET 10 SDK chạy `dotnet test` theo **Microsoft.Testing.Platform** (MTP) thay VSTest; bật bằng `global.json`.

**Cú pháp**

```xml
<!-- tests/X.Tests/X.Tests.csproj -->
<PropertyGroup>
  <TargetFramework>net10.0</TargetFramework>
  <OutputType>Exe</OutputType>   <!-- xUnit v3: project test là chương trình chạy được -->
</PropertyGroup>
<ItemGroup>
  <PackageReference Include="Microsoft.NET.Test.Sdk" Version="18.11.0" />
  <PackageReference Include="xunit.v3" Version="4.0.2" />
  <PackageReference Include="xunit.runner.visualstudio" Version="4.0.1" />
</ItemGroup>
<ItemGroup>
  <Using Include="Xunit" />      <!-- template có sẵn; tự tạo thì thiếu → 'Fact' could not be found -->
</ItemGroup>
```

```json
// global.json ở gốc repo
{ "test": { "runner": "Microsoft.Testing.Platform" } }
```

```bash
dotnet test                                                   # mọi project test trong solution
dotnet test --project tests/TicketHub.Booking.Tests
dotnet test -- --filter-class "*BookingServiceHoldTests"      # tham số sau -- đi vào test app (xUnit)
dotnet test -- --filter-method "*not_on_sale*"
```

**Ví dụ** — thiếu `global.json` trên .NET 10 SDK (đo thật):

```text
error : Testing with VSTest target is no longer supported by Microsoft.Testing.Platform on .NET 10 SDK and later.
If you use dotnet test, you should opt-in to the new dotnet test experience.
```

Kết quả chạy: `failed ...` kèm `Expected / Actual` và dòng code, cuối là `total / failed / succeeded / skipped`.

**Analyzer xUnit v3** chặn lỗi lúc build (đã thử):

| Mã | Mức | Nội dung |
|---|---|---|
| `xUnit1049` | **error** | `async void` test bị bỏ ở v3 → `async Task` |
| `xUnit2021` | **error** | `Assert.ThrowsAsync` không `await` (test sẽ pass dù không ném) |
| `xUnit1051` | warning | Method nhận `CancellationToken` → truyền `TestContext.Current.CancellationToken` |

**Lưu ý**
- Khi bật MTP qua `global.json`, **mọi** project test trong lần chạy phải dùng MTP.
- Tham số mở rộng (`--coverage`, `--report-trx`…) chỉ có khi project tham chiếu package extension tương ứng; không có → lỗi option không nhận ra.

→ README [2.B](README.md#b-xunit-v3--cú-pháp-buổi-50), [2.C](README.md#c-xunit-v3-trên-net-10-microsofttestingplatform-buổi-50)

## 3. Viết một test tốt

**Là gì** — **Arrange – Act – Assert**: dựng dữ liệu → gọi **đúng một** hành động → kiểm kết quả **và** tác dụng phụ.

**Cú pháp**

```csharp
public class BookingServiceHoldTests              // xUnit tạo INSTANCE MỚI cho MỖI test → constructor = chuẩn bị chung
{
    private readonly FakeTimeProvider _time = new(Now);
    private readonly FakeBookingStore _store = new();

    [Fact]
    public async Task Hold_when_event_is_not_on_sale_throws_and_saves_nothing()   // hành động + điều kiện + kết quả
    {
        var ticketTypeId = AddTicketType(onSale: false);                                       // Arrange

        var ex = await Assert.ThrowsAsync<DomainException>(                                     // Act (đúng một)
            () => _service.HoldAsync("user-1", "u@test", Request((ticketTypeId, 2)), TestContext.Current.CancellationToken));

        Assert.Equal("Event is not on sale", ex.Message);                                       // Assert: kết quả
        Assert.Equal(0, _store.SaveChangesCount);                                               //  + tác dụng phụ
    }

    [Theory]                                       // mỗi InlineData = một test riêng → hợp kiểm giá trị biên
    [InlineData(0)]
    [InlineData(5)]
    public void AddItem_with_quantity_out_of_range_throws(int quantity) { /* ... */ }
}
```

**Ví dụ** — test "đường vui" mẫu của TicketHub:

```csharp
var vip = AddTicketType(price: 500_000, quantity: 10);
var result = await _service.HoldAsync("user-1", "user1@test.local", Request((vip, 2)), TestContext.Current.CancellationToken);
var order = Assert.Single(_store.Orders);
Assert.Equal(OrderStatus.Pending, order.Status);
Assert.Equal(2, _store.Inventories[vip].Reserved);
Assert.Equal(1, _store.SaveChangesCount);
```

**Lưu ý**
- Tên = **hành động + điều kiện + kết quả mong đợi** → đọc danh sách test là đọc được quy tắc nghiệp vụ.
- Một test kiểm **một hành vi**; nhiều `Assert` cho cùng hành vi là được.
- **Tất định**: không `DateTime.UtcNow`, `Guid` ngẫu nhiên trong điều kiện, mạng, file → `FakeTimeProvider`.
- Kiểm cả **đường lỗi** và **tác dụng phụ**: lỗi thì không lưu (`SaveChangesCount == 0`), tồn kho không đổi.
- Test chưa xong: `Assert.Skip("TODO")` — thân test trống sẽ **pass** mà không kiểm gì.
- Test async: `async Task` / `ValueTask`, **không** `async void`.

→ README [2.D](README.md#d-viết-test-tốt-buổi-50)

## 4. Vòng đời, fixture, chạy song song

**Là gì** — xUnit tạo **một instance mới của class test cho mỗi test** (đã thử: test 1 thấy instance 1, test 2 thấy instance 2) → field không bị test khác làm bẩn, chạy thứ tự nào cũng được.

| Cần | Dùng | Phạm vi |
|---|---|---|
| Chuẩn bị chung (rẻ) | Constructor | Mỗi test |
| Dọn dẹp | `IDisposable` / `IAsyncDisposable` | Mỗi test |
| Chuẩn bị async | `IAsyncLifetime` (`InitializeAsync` / `DisposeAsync`, v3 trả `ValueTask`) | Mỗi test hoặc fixture |
| Dùng chung thứ đắt trong một class | `IClassFixture<T>` (nhận `T` qua constructor) | Một class |
| Dùng chung giữa nhiều class | `[CollectionDefinition]` + `ICollectionFixture<T>`, class gắn `[Collection("tên")]` | Một collection |
| Dùng chung cả assembly (v3) | `[assembly: AssemblyFixture(typeof(T))]` | Cả assembly |

**Chạy song song** — mặc định mỗi class là một collection riêng; **các collection chạy song song**, test **trong một collection chạy tuần tự**. Tắt hẳn: `[assembly: CollectionBehavior(DisableTestParallelization = true)]`.

**Lưu ý**
- Class chạy song song → tránh field `static` dùng chung.
- Thứ đắt (app, container) đặt trong fixture, không trong constructor (constructor chạy lại mỗi test).

→ README [2.B](README.md#b-xunit-v3--cú-pháp-buổi-50), [2.M](README.md#m-chia-sẻ-app-giữa-các-test--collection-fixture-buổi-52)

## 5. Bản giả (test double) và đồng hồ giả

**Là gì**

| Loại | Là gì | TicketHub |
|---|---|---|
| Dummy | Truyền cho đủ tham số, không dùng | `FakePaymentModule` trong test giữ vé |
| Stub | Trả giá trị cấu hình sẵn | `FakeEventsModule` (trả hạng vé đã đăng ký) |
| **Fake** | Cài đặt đơn giản chạy được thật | `FakeBookingStore` (Dictionary thay DB), `FakeTimeProvider`, `FakeLogger` |
| Spy | Ghi lại đã được gọi thế nào | `SaveChangesCount`, `FakePaymentModule.Calls`, `FakePaymentGateway.CallsFor` |
| Mock | Thư viện tạo, cài kỳ vọng + kiểm lời gọi | NSubstitute / Moq |

**Cú pháp** — đồng hồ giả (`Microsoft.Extensions.TimeProvider.Testing`):

```csharp
var time = new FakeTimeProvider(new DateTimeOffset(2027, 1, 10, 3, 0, 0, TimeSpan.Zero));
time.Advance(TimeSpan.FromHours(2));   // tua đồng hồ — chỉ tiến, không lùi
```

**Ví dụ** — test "sự kiện đã diễn ra": với `DateTime.UtcNow` thì "bây giờ" là giờ thật của máy → phải đặt giờ bắt đầu trong quá khứ (validator / domain chặn lúc tạo) hoặc chờ thật; hôm nay pass, mai có thể fail. Với `FakeTimeProvider`: test tự quyết "bây giờ", `Advance` tua qua giờ bắt đầu.

**Lưu ý**
- Fake viết tay: rõ ràng, không thư viện; nhưng mỗi interface một class, interface đổi là sửa fake.
- **Giới hạn**: `FakeBookingStore` không có transaction, không `xmin`, không SQL thật → **không** bắt được bán quá khi hai người giữ cùng lúc — việc của integration test với PostgreSQL thật.
- Fake chỉ đúng **bằng** những gì mình viết vào nó.

→ README [2.E](README.md#e-bản-giả-test-double-buổi-50)

## 6. NSubstitute (và Moq)

**Là gì** — Thư viện mock **sinh class giả lúc chạy** (NSubstitute dùng Castle DynamicProxy): cài interface (hoặc ghi đè member `virtual`), ghi lại mọi lời gọi, trả giá trị đã cấu hình.

**Cú pháp**

```csharp
var payments = Substitute.For<IPaymentModule>();                        // tạo bản giả

payments.PayAsync(orderId, Arg.Any<decimal>(), Arg.Any<CancellationToken>())
    .Returns(PaymentOutcome.Failed);                                     // stub; Task<T> tự bọc

await payments.Received(1).PayAsync(orderId, 1_000_000, Arg.Any<CancellationToken>());   // mock: đúng 1 lần
await payments.DidNotReceive().PayAsync(Arg.Any<Guid>(), Arg.Any<decimal>(), Arg.Any<CancellationToken>());
```

| Cú pháp | Nghĩa |
|---|---|
| `Substitute.For<IX>()` | Tạo bản giả |
| `.Returns(x)` / `.Returns(x, y)` | Trả `x` (lần lượt `x` rồi `y`); method `Task<T>` → tự bọc `Task.FromResult` |
| `.Returns(ci => ...)` | Trả theo tham số lúc gọi (`ci.Arg<T>()`) |
| `Arg.Any<T>()` / `Arg.Is<T>(v => ...)` | Tham số nào cũng khớp / khớp theo điều kiện |
| `.Received(n)` / `.DidNotReceive()` | Đã gọi đúng `n` lần / chưa gọi lần nào |
| `.ThrowsAsync(ex)` (`NSubstitute.ExceptionExtensions`) | Giả lỗi |

**Chưa cấu hình** → trả **giá trị mặc định**: class → `null`, số / enum → `0`, `Task<T>` → task đã xong chứa giá trị mặc định đó, `string` → `""`, interface → một substitute lồng.

**Ví dụ** (đo thật)
- Xóa dòng stub `Returns(PaymentOutcome.Failed)` → `result.Payment` là `"Succeeded"`: enum chưa cấu hình = 0 = `Succeeded` (phần tử đầu). Test "trả Succeeded" pass nhờ mặc định chứ không phải vì code đúng.
- Stub bằng `CancellationToken.None` trong khi lời gọi thật mang token khác → không khớp → trả `null` → fail ở `Assert.NotNull(result)`.
- `Received(2)` trong khi gọi 1 lần → `Expected to receive exactly 2 calls matching: PayAsync(...)` … `Actually received 1 matching call`.

**Lưu ý**
- Chỉ chặn được **interface** và member **`virtual`**; extension method / `static` / member thường → không (`NS1001`). Bật `NSubstitute.Analyzers.CSharp`.
- Substitute **không có trạng thái**: `AddOrder` rồi `GetOrderAsync` không trả lại đơn đó → cần trạng thái thì viết fake tay.
- Tham số "phụ" (token) luôn `Arg.Any<T>()`; giá trị quan trọng (số tiền, id) so đúng khi **kiểm** (`Received`).

| NSubstitute 6.2.0 | Moq 4.21.0 |
|---|---|
| `var p = Substitute.For<IX>();` | `var p = new Mock<IX>();` truyền `p.Object` |
| `p.M(Arg.Any<int>()).Returns(v);` | `p.Setup(x => x.M(It.IsAny<int>())).ReturnsAsync(v);` |
| `p.Received(1).M(...)` | `p.Verify(x => x.M(...), Times.Once)` |
| `Arg.Is<T>(v => ...)` | `It.Is<T>(v => ...)` |
| Giấy phép BSD-3 | BSD-3 |

Moq 4.20.0 (8/2023) từng nhúng **SponsorLink** (lúc build đọc email trong git config, băm rồi gửi đi) → bị phản đối, gỡ ở bản sau; nhiều team chuyển sang NSubstitute. Dự án đang dùng gì thì theo đó.

→ README [2.F](README.md#f-thư-viện-mock-làm-gì-buổi-51), [2.H](README.md#h-nsubstitute-và-moq-buổi-51), [3.B](README.md#b-mock-phụ-thuộc--tickethub-buổi-51)

## 7. Kiểm trạng thái hay kiểm tương tác

**Là gì**
- **Kiểm trạng thái** (state): gọi xong, xem kết quả trả về và object thật đổi thế nào (`order.Status == Confirmed`, `inventory.Sold == 2`). **Ưu tiên** — không phụ thuộc code làm bằng cách nào.
- **Kiểm tương tác** (interaction): phụ thuộc có được gọi không, mấy lần, tham số gì (`Received` / `DidNotReceive`). Dùng khi **lời gọi chính là kết quả**: trừ tiền, lưu, gửi mail — nhất là **không được gọi** (đơn hết hạn thì không trừ tiền).

**Sơ đồ**

```mermaid
flowchart TD
    Q{"Có kết quả / trạng thái để nhìn?"} -->|Có| S["Kiểm trạng thái: kết quả trả về, order.Status, inventory.Sold"]
    Q -->|Không - lời gọi chính là kết quả| I["Kiểm tương tác: Received / DidNotReceive (trừ tiền, lưu, gửi mail)"]
```

**Ví dụ** — `BookingService.PayAsync`: đáng kiểm `IPaymentModule.PayAsync` **đúng 1 lần, đúng số tiền** khi đơn Pending; **không lần nào** khi đơn của người khác / đã Confirmed / hết hạn. Không đáng kiểm: `GetOrderAsync` được gọi 1 lần (chi tiết cài đặt).

**Lưu ý**
- **Over-specification**: kiểm mọi lời gọi đọc → đổi cài đặt (gộp truy vấn, thêm cache) là test vỡ dù hành vi đúng.
- Không mock **entity / domain** (`Order`, `TicketInventory`) — dùng object thật; chỉ giả **ranh giới** (store, module khác, đồng hồ).
- "Don't mock what you don't own": không mock `DbContext` / `HttpClient`, bọc sau interface của mình.

→ README [2.G](README.md#g-stub-và-mock--kiểm-trạng-thái-hay-kiểm-tương-tác-buổi-51)

## 8. Kiểm log: FakeLogger

**Là gì** — `logger.LogCritical(...)` là **extension method** (static) → mock không chặn được; thứ thật sự được gọi là `ILogger.Log<TState>(...)` với state nội bộ, rất khó so khớp. `FakeLogger<T>` (`Microsoft.Extensions.Diagnostics.Testing`) là `ILogger` thật, ghi lại mọi dòng log thành `FakeLogRecord`.

**Cú pháp**

```csharp
var logger = new FakeLogger<PaymentSucceededHandler>();
// ... chạy handler ...
var log = Assert.Single(logger.Collector.GetSnapshot());
Assert.Equal(LogLevel.Critical, log.Level);
Assert.Contains("needs refund", log.Message);   // Message = câu đã điền tham số
```

`FakeLogRecord`: `Level`, `Message`, `Exception`, `StructuredState`. `Collector`: `GetSnapshot()`, `LatestRecord`, `Count`.

**Ví dụ** (đo thật) — dùng `Substitute.For<ILogger<T>>()` rồi `Received().LogCritical(...)`: build cảnh báo `NS1001` + `NS5000`; chạy **fail** `Actually received no matching calls. Received 1 non-matching call`.

**Lưu ý** — Kiểm log khi log **là hành vi cần có** (Critical "cần hoàn tiền" cho người vận hành); không kiểm từng dòng Information.

→ README [2.I](README.md#i-log-fakelogger-thay-vì-mock-ilogger-buổi-51)

## 9. Integration test: WebApplicationFactory

**Là gì** — `WebApplicationFactory<Program>` (`Microsoft.AspNetCore.Mvc.Testing`) chạy `Program.cs` thật nhưng thay Kestrel bằng **TestServer** (trong bộ nhớ, không mở cổng, không qua mạng). `CreateClient()` → `HttpClient` gửi thẳng vào pipeline.

**Sơ đồ**

```mermaid
sequenceDiagram
    participant T as Test
    participant C as HttpClient
    participant S as TestServer
    participant D as PostgreSQL container
    T->>C: CreateClientFor("customer-1")
    C->>S: POST /api/orders
    S->>S: middleware, auth, filter, endpoint, service
    S->>D: SQL thật (EF, xmin)
    S-->>C: 201 + Location
    C-->>T: kiểm status, body, header
```

**Cú pháp**

```csharp
public class TicketHubApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:TicketHub", _postgres.GetConnectionString()); // ghi đè cấu hình
        builder.ConfigureTestServices(services => { /* thay service — chạy SAU Program.cs */ });
    }
}
```

```csharp
// Đọc Problem Details / lỗi validation
using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
Assert.True(body.RootElement.GetProperty("errors").TryGetProperty("title", out _));
```

**Ví dụ** — lỗi ở chỗ ghép mà unit test không thấy (gặp trong buổi 52): sai route / method → **405** (`POST /api/events` chỉ có GET, `PUT /api/organizer/events` thiếu `{id}`); không đăng nhập → **401**, không phải ban tổ chức → **403**; body sai → **400** với key `"title"` camelCase; job nền chạy trước migration → `42P01`.

**Lưu ý**
- Môi trường mặc định **Development** → đọc `appsettings.Development.json`, có endpoint dev.
- .NET 10 tự sinh `public partial class Program` cho top-level statements (đã thử: không cần tự thêm).
- Kiểm status **+** body (`ReadFromJsonAsync<T>`, `JsonDocument`) **+** header (`Location`) **+** tác dụng thật (GET lại / đọc DB).
- Ghi đè riêng một test: `factory.WithWebHostBuilder(b => ...)` — tạo app mới, tốn thời gian.

→ README [2.J](README.md#j-integration-test-và-webapplicationfactory-buổi-52)

## 10. Database thật: Testcontainers

**Là gì** — Testcontainers chạy container Docker (PostgreSQL đúng phiên bản production) cho test, cổng ngẫu nhiên, dùng xong xóa.

| Cách | Ưu | Nhược |
|---|---|---|
| EF InMemory / SQLite | Nhanh, không cần Docker | **Không phải PostgreSQL**: không `xmin`, không `numeric(12,2)`, SQL / ràng buộc / transaction khác, migration Npgsql không chạy → lọt lỗi thật |
| DB dev `tickethub` | Có sẵn | Ghi bẩn dữ liệu thật, phụ thuộc trạng thái máy, CI không có |
| **Testcontainers** | Đúng image production, mỗi lần một DB trắng, chạy migration từ đầu, CI chạy được | Cần Docker; chậm hơn |

**Cú pháp**

```csharp
private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();

public async ValueTask InitializeAsync()
{
    await _postgres.StartAsync();               // container mới, cổng ngẫu nhiên
    using var scope = Services.CreateScope();   // app dựng lần đầu
    var db = scope.ServiceProvider.GetRequiredService<EventsDbContext>();
    if (db.Database.GetConnectionString() != _postgres.GetConnectionString())
        throw new InvalidOperationException("Not the test database");   // chốt an toàn
    await db.Database.MigrateAsync();                                  // + Booking, Payment
}

public override async ValueTask DisposeAsync()
{
    await _postgres.DisposeAsync();
    await base.DisposeAsync();
}
```

**Ví dụ** (đo thật) — lần đầu ≈ 25 giây (tải `testcontainers/ryuk`, khởi động PostgreSQL, migration 3 module, dựng app); các lần sau 7 test ≈ 10 giây, phần lớn là khởi động container.

**Lưu ý**
- Container **Ryuk** (`testcontainers/ryuk`) xóa container kể cả khi tiến trình test chết giữa chừng.
- Docker tắt → lỗi ngay ở `StartAsync` (`DockerUnavailableException`), cả collection fail.
- Chốt an toàn chỉ là lưới cuối: Program.cs đã chạy **trước** nó (Hangfire `AddOrUpdate` ghi vào schema `hangfire`). Lớp bảo vệ chính là dòng `UseSetting` ghi đè connection string.

→ README [2.K](README.md#k-database-thật-cho-test-testcontainers-buổi-52)

## 11. Thay hạ tầng: ConfigureTestServices

**Là gì** — `ConfigureTestServices` chạy **sau** đăng ký của `Program.cs` → ghi đè được service thật. Chỉ thay thứ **nằm ngoài app** hoặc không phải đối tượng cần kiểm.

| Thật (Program.cs) | Trong test | Vì sao |
|---|---|---|
| JWT do Identity cấp (`Authority` = 7026) | `TestAuthHandler`: header `X-Test-User: <sub>` → đã đăng nhập, scope `tickethub.api` | Không chạy Identity, không cần token thật; đóng vai ai cũng được |
| Redis (`IDistributedCache`, SignalR backplane) | `AddDistributedMemoryCache()`, `DefaultHubLifetimeManager<>` | Một instance, không cần container Redis |
| PostgreSQL `tickethub` | **Giữ thật** — chỉ đổi connection string sang container | Cần kiểm SQL, `xmin` |
| Job nền `ExpiredOrderReleaseJob` | Gỡ khỏi hosted service | Chạy trước migration → `42P01: relation "booking.orders" does not exist`; chạy ngầm làm kết quả khó đoán |
| Cổng thanh toán HTTP (`IPaymentGateway`) | `FakePaymentGateway` (singleton, cấu hình **theo đơn**) | Hệ thống của người khác, qua mạng |

**Cú pháp**

```csharp
builder.ConfigureTestServices(services =>
{
    services.AddAuthentication(TestAuthHandler.SchemeName)
        .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, null);
    services.RemoveAll<IPaymentGateway>();
    services.AddSingleton<FakePaymentGateway>();
    services.AddSingleton<IPaymentGateway>(sp => sp.GetRequiredService<FakePaymentGateway>());
});
```

**Ví dụ**
- Phân quyền vẫn là code thật: không header → handler trả `NoResult` → **401**; có header nhưng chưa là ban tổ chức → `OrganizerRequirementHandler` không `Succeed` → **403**.
- Xóa đoạn `AddAuthentication(TestAuthHandler...)` (đo thật): `Published_event_is_visible_to_anonymous_users` fail `401 (Unauthorized)` ở `/api/dev/organizers/me` — scheme mặc định lại là JWT, header bị bỏ qua; `Health_check_reaches_database` vẫn pass.
- `FakePaymentGateway`: `RespondWith(orderId, status)`, `TimeOut(orderId)`, `Succeed(orderId)`, `CallsFor(orderId)`; khóa theo idempotency key `order-{id}`, mặc định thành công. Giữ thật phần còn lại: endpoint `/pay` → `BookingService` → `PaymentService` → bảng `payment.payments` → event → handler Booking.

**Lưu ý** — Giữ thật: route + method, middleware, policy (`organizer` đọc bảng `events.organizers`), `ValidationFilter`, JSON, service, EF, migration, `xmin`. Thay càng nhiều thì càng giống unit test.

→ README [2.L](README.md#l-thay-phần-hạ-tầng-không-có-trong-test--configuretestservices-buổi-52), [2.Q](README.md#q-bản-giả-cho-dịch-vụ-bên-ngoài-trong-integration-test-buổi-53)

## 12. Dùng chung app, test vẫn độc lập

**Là gì** — Dựng app + container tốn vài giây → **một lần** cho mọi class (collection fixture). Đổi lại, mọi test dùng chung một DB và một bản giả singleton → độc lập phải đến từ **dữ liệu riêng**.

**Cú pháp**

```csharp
[CollectionDefinition(Name)]
public class ApiCollection : ICollectionFixture<TicketHubApiFactory> { public const string Name = "api"; }

[Collection(ApiCollection.Name)]                       // mọi class: CHUNG một factory, chạy tuần tự
public class OrdersEndpointsTests(TicketHubApiFactory factory) { }
```

**Ví dụ** (đo thật)
- **10 khách tranh 1 vé cuối** (`Task.WhenAll`): đúng một `201`, chín `409` (đã thử 4 lần, vị trí `201` đổi mỗi lần), `Reserved = 1`. Mười request cùng đọc `Available = 1` → người lưu đầu thắng; 9 người sau `UPDATE … WHERE xmin = <cũ>` không khớp → `DbUpdateConcurrencyException` → **409**. `400` chỉ xảy ra với người đọc **sau** khi người thắng đã lưu. Với `FakeBookingStore` không bao giờ ra `409`.
- Đổi sang `IClassFixture<TicketHubApiFactory>` (mỗi class một factory) → class thứ hai **fail**: `The entry point exited without ever building an IHost`, lỗi gốc `The logger is already frozen.` (`Log.Logger = …CreateBootstrapLogger()` là static, chỉ đóng băng được một lần; `catch` trong Program.cs nuốt lỗi).

**Lưu ý**
- Test trong cùng collection chạy **tuần tự**; khác collection mới song song.
- Mỗi test tự tạo dữ liệu **mới**: `Scenarios.NewUser("customer")` (sub có Guid), sự kiện / hạng vé mới, từ khóa riêng `?q=<guid>`; không dùng sub cố định `"customer"`.
- Chỉ kiểm dữ liệu **của mình** — không đếm cả bảng, không `== 1` cho thứ cả DB dùng chung.
- Bản giả singleton cấu hình **theo khóa riêng** (`order-{id}`), không có "chế độ" chung.
- Chuẩn bị dữ liệu **qua API**; đọc thẳng DB chỉ khi API không cho xem: `factory.Services.CreateScope()` → `BookingDbContext`.
- Cách khác: xóa sạch DB giữa các test (thư viện **Respawn**) — chắc hơn nhưng chậm hơn, không chạy song song được.

→ README [2.M](README.md#m-chia-sẻ-app-giữa-các-test--collection-fixture-buổi-52), [3.C](README.md#c-integration-test--tickethub-buổi-52)

## 13. Code coverage

**Là gì**
- **Line coverage**: % dòng được chạy ít nhất một lần khi chạy test.
- **Branch coverage**: % nhánh (`if` đúng / sai, `switch`, `??`, `?.`) được đi qua — chặt hơn: `if (a && b)` chạy một lần là đủ line nhưng chưa đủ branch.

**Cú pháp** — .NET 10 + MTP: thêm package `Microsoft.Testing.Extensions.CodeCoverage` vào **mỗi** project test.

```bash
dotnet test --coverage --coverage-output-format cobertura --results-directory ./coverage
dotnet tool install -g dotnet-reportgenerator-globaltool
reportgenerator -reports:coverage/*.xml -targetdir:coverage/html
```

**Ví dụ** (đo thật, TicketHub)

| | Trước (#52) | Sau (#53) |
|---|---|---|
| Số test | 21 (14 unit + 7 integration) | **44** (14 unit + 30 integration) |
| Line coverage (không tính migration) | 942 / 1523 = **61,9%** | 1195 / 1523 = **78,5%** |
| Thời gian `dotnet test` | ≈ 12 giây | ≈ 15 giây |

**Lưu ý**
- Mỗi project test ra một file `*.cobertura.xml` → **gộp** theo file nguồn + số dòng (dòng do unit **hoặc** integration test chạy đều tính).
- Bỏ khỏi phép tính phần không phải logic: migration (sinh tự động), file trong `obj/`.
- Với MTP, Coverlet collector kiểu VSTest không dùng được; dùng extension Microsoft Code Coverage.

→ README [2.O](README.md#o-code-coverage-buổi-53)

## 14. Coverage không đo chất lượng: mutation testing

**Là gì** — Coverage chỉ biết dòng **đã chạy**, không biết test có **kiểm đúng** không. Kiểm chất lượng test: **cố ý làm hỏng code** xem test có đỏ không (mutation testing — tự làm tay hoặc **Stryker.NET**).

**Ví dụ** (đo thật)
- Đổi `StatusCode >= 500` thành `>= 503` trong `PaymentService` → `Pay_when_gateway_fails_with_5xx_returns_503_and_keeps_order_pending` fail `Expected: ServiceUnavailable, Actual: OK`; coverage **gần như không đổi**.
- Test bán quá buổi 52 lúc kiểm `inventory.Quantity == 1` (thay vì `Reserved`) vẫn phủ đủ dòng — nhưng không bắt được bán quá.

**Lưu ý — không đuổi 100%**
- Phần còn lại thường là code ghép hạ tầng (OpenAPI, SignalR hub, vòng lặp job nền, HttpClient tới cổng thật): test đắt, dễ vỡ, ít logic.
- Mục tiêu hợp lý: **logic nghiệp vụ + endpoint chính phủ cao**, tổng ~70–80%.
- Đuổi con số → test "chạy qua dòng" không Assert, con số đẹp mà không bảo vệ gì.

→ README [2.P](README.md#p-coverage-không-đo-chất-lượng-test-buổi-53)

## 15. TDD và các kiểu test khác

**Là gì** — Các khái niệm hay hỏi, ngoài phạm vi thực hành của mục.

| Khái niệm | Ý chính |
|---|---|
| **TDD** (Test-Driven Development) | Vòng **Red → Green → Refactor**: viết test fail trước, viết code tối thiểu cho pass, rồi dọn code khi test vẫn xanh |
| **Regression test** | Bug tìm được → viết test tái hiện trước khi sửa, để bug không quay lại |
| **Contract test** | Kiểm hợp đồng API giữa các service (consumer-driven, vd. Pact) — cần khi tách microservices |
| **Snapshot / approval test** | Lưu output (JSON, HTML) đã duyệt, lần sau so khác biệt (vd. Verify) |
| **Architecture test** | Kiểm phụ thuộc giữa project / tầng bằng test (NetArchTest, ArchUnitNET) |
| **Flaky test** | Lúc pass lúc fail: giờ thật, random, thứ tự chạy, dữ liệu / trạng thái dùng chung, mạng |
| **Testing trophy** | Biến thể của kim tự tháp, nhấn mạnh integration test cho app web — vẫn cần nhiều unit test cho logic |

**Lưu ý** — Thư viện assertion: FluentAssertions từ v8 (01/2025) đổi sang giấy phép thương mại; dùng `Assert` của xUnit, Shouldly hoặc bản fork cộng đồng nếu cần.

---

## 16. TicketHub: unit test (buổi 50–51)

**Buổi 50** — `tests/TicketHub.Booking.Tests`, fake viết tay (`FakeBookingStore`, `FakeEventsModule`, `FakePaymentModule`), `FakeTimeProvider`.

| Thí nghiệm | Kết quả đo thật |
|---|---|
| Chạy khi chưa viết test (1 mẫu + 5 khung `Assert.Skip`) | `total: 6, succeeded: 1, skipped: 5` |
| `[Theory]` với `0`, `5`, `-1` | **3 test** riêng; sau khi xong `total 8, succeeded 8` |
| Thêm `[InlineData(4)]` | Fail `No exception was thrown` — 4 hợp lệ (`MaxTicketsPerType = 4`) |
| Test 4 có thấy vé test 3 đã giữ? | **Không** — mỗi test một instance, store mới |
| `Assert.Throws<Exception>` khi code ném `DomainException` | Fail `Exception type was not an exact match` → dùng `ThrowsAny<Exception>` |
| Quên `await` `ThrowsAsync` / `async void` | Không build được: `xUnit2021` / `xUnit1049` |
| Bỏ `global.json` | Lỗi VSTest không còn được hỗ trợ |

**Buổi 51** — `BookingServicePayTests`, `PaymentResultHandlersTests` dùng NSubstitute + `FakeLogger`.

| Thí nghiệm | Kết quả đo thật |
|---|---|
| Chạy khi chưa viết test | `total: 14, succeeded: 9, skipped: 5`; xong: `14 / 14` |
| Bỏ stub `Failed` | `result.Payment == "Succeeded"` nhờ mặc định enum |
| Stub với `CancellationToken.None` | Không khớp → `null` → fail ở `Assert.NotNull(result)` |
| Stub cổng `Failed`, xem `OrderStatus` | Vẫn `Pending`: `BookingService.PayAsync` không đổi trạng thái — `PaymentFailedHandler` (qua event) mới làm |
| `Received(2)` thay `Received(1)` | `Expected to receive exactly 2 calls` … `Actually received 1 matching call` |
| Mock `ILogger` | `NS1001` + `NS5000`; fail `Received 1 non-matching call` |

→ README [3.A](README.md#a-project-test-đầu-tiên--tickethub-buổi-50), [3.B](README.md#b-mock-phụ-thuộc--tickethub-buổi-51)

## 17. TicketHub: integration test (buổi 52)

**Hạ tầng test** — `tests/TicketHub.Api.Tests`: `TicketHubApiFactory` (container `postgres:18-alpine`, ghi đè connection string, migration 3 module + chốt an toàn, thay auth + Redis, `CreateClientFor(sub)`), `ApiCollection`, `TestAuthHandler`, `Scenarios` (`NewUser`, `CreateOnSaleTicketTypeAsync`). Cần Docker Desktop chạy (không cần `tickethub-db` / `tickethub-redis`).

| Test | Kiểm |
|---|---|
| `Create_event_without_login_returns_401` | Không header → 401 |
| `Create_event_when_not_organizer_returns_403` | Policy `organizer` đọc DB thật |
| `Create_event_with_empty_title_returns_400_with_error_for_title` | `ValidationFilter`, key `title`, đọc bằng `JsonDocument` |
| `Hold_tickets_returns_201_and_only_owner_can_read_order` | Header `Location`; người khác đọc → 404 (chống IDOR) |
| `Many_customers_holding_the_last_ticket_at_once_sell_only_one` | `xmin`: 1 × 201, 9 × 409 |

| Thí nghiệm | Kết quả đo thật |
|---|---|
| Chạy khi chưa viết test | `total: 21, succeeded: 16, skipped: 5`; cảnh báo `CS9113: Parameter 'factory' is unread`; xong: `21 / 21` |
| Thời gian | Lần đầu ≈ 25 giây; sau ≈ 10 giây cho 7 test |
| Mỗi class một factory | `The logger is already frozen` |

→ README [3.C](README.md#c-integration-test--tickethub-buổi-52)

## 18. TicketHub: phủ endpoint chính (buổi 53)

23 test mới, 4 file:

| File | Test |
|---|---|
| `PublicEventsEndpointsTests` | Ẩn bản nháp; lọc `maxPrice` + `sort=price`; phân trang; `sort` lạ → 400; bản nháp chỉ chủ xem (người khác / khách 404); id không có → 404 |
| `OrganizerEventsEndpointsTests` | "Sự kiện của tôi"; sửa bản nháp 204; sửa của người khác 404; `quantity 0` → 400; đăng bán khi chưa có hạng vé → 400; sửa sự kiện đã đăng bán → 400; hủy hai lần → 400; Idempotency-Key gửi lại → cùng id; cùng key khác body → 422 |
| `PaymentEndpointsTests` | Thành công → Confirmed, `Sold 2`; trả hai lần → cổng gọi 1 lần; 402 → PaymentFailed + nhả vé; 502 → 503, đơn Pending, vé vẫn giữ; timeout → 503 rồi thử lại thành công (cổng gọi 2 lần); trả đơn người khác → 404 |
| `ExpiredOrderReleaserTests` | Đơn quá hạn → Expired + trả vé; chưa hết hạn → giữ nguyên (đồng hồ giả, DbContext thật) |

| Project | Trước | Sau |
|---|---|---|
| TicketHub.Api | 63,9% | 77,8% |
| Events.Application | 64,8% | 95,1% |
| Events.Infrastructure | 59,6% | 88,7% |
| Payment | 45,5% | 62,1% |
| Booking.Infrastructure | 36,9% | 58,9% |

- Trước buổi 53: Booking.Application 88,9%; thấp nhất `IdempotencyFilter` 9%, `PaymentService` 12,5%, `EventQueries` 22%, job nhả vé 0%.
- Cố ý để thấp: `HttpPaymentGateway` 0% (thay bằng bản giả), vòng lặp `ExpiredOrderReleaseJob` 0% (logic một lượt ở `ExpiredOrderReleaser` đã phủ), `DailySalesReportJob`, `OpenApiExtensions`, `EventsHub`, `DevEndpoints`.
- Gọi `Scenarios.NewEvent()` hai lần cho cùng Idempotency-Key → **422** (suy luận): `StartsAt` lấy giờ thật khác vài micro giây → fingerprint body khác.
- Kiểm `ReleaseBatchAsync(...) == 1` không ổn định (suy luận): đơn Pending của test khác cũng bị nhả → kiểm theo đơn của mình.

→ README [3.D](README.md#d-phủ-endpoint-chính--tickethub-buổi-53)

---

## 19. Attribute và API xUnit v3

| Attribute / API | Dùng cho | Ghi chú |
|---|---|---|
| `[Fact]` | Một test không tham số | `Skip = "lý do"`, `Timeout = ms`, `Explicit = true` (v3: chỉ chạy khi chọn rõ) |
| `[Theory]` | Một test, nhiều bộ dữ liệu | Mỗi bộ là một test riêng trong kết quả |
| `[InlineData(...)]` | Dữ liệu hằng | Chỉ kiểu hằng số (không `decimal`, không object) |
| `[MemberData(nameof(X))]` | Dữ liệu từ property / method static | Kết hợp `TheoryData<T1, T2>` cho kiểu an toàn |
| `[ClassData(typeof(X))]` | Dữ liệu từ một class | |
| `[Trait("Category", "Integration")]` | Gắn nhãn để lọc | `--filter-trait "Category=Integration"` |
| `[Collection("tên")]` / `[CollectionDefinition("tên")]` | Nhóm class dùng chung fixture, chạy tuần tự | |
| `IClassFixture<T>` / `ICollectionFixture<T>` | Fixture theo class / collection | Xem [4](#4-vòng-đời-fixture-chạy-song-song) |
| `[assembly: AssemblyFixture(typeof(T))]` | Fixture cho cả assembly (v3) | |
| `[assembly: CollectionBehavior(DisableTestParallelization = true)]` | Tắt chạy song song | |
| `IAsyncLifetime` | `InitializeAsync` / `DisposeAsync` | v3 trả `ValueTask` |
| `TestContext.Current` | Ngữ cảnh test (v3) | `.CancellationToken` truyền vào lời gọi async (`xUnit1051`) |
| `ITestOutputHelper` | Ghi output của test | Nhận qua constructor; v3 cũng có ở `TestContext.Current.TestOutputHelper` |

## 20. Assert hay dùng

| Assert | Dùng khi |
|---|---|
| `Assert.Equal(expected, actual)` | So giá trị — **mong đợi trước** |
| `Assert.NotEqual`, `Assert.Same` / `NotSame` | Khác giá trị / cùng tham chiếu |
| `Assert.True / False / Null / NotNull` | Điều kiện |
| `Assert.Empty(list)` / `NotEmpty` | Danh sách rỗng / không rỗng |
| `Assert.Single(list)` / `Assert.Single(list, x => ...)` | Đúng một phần tử — **trả về** phần tử đó |
| `Assert.Contains(x, list)` / `Assert.Contains("chuỗi con", s)` | Chứa phần tử / chuỗi con |
| `Assert.All(list, x => ...)` | Mọi phần tử thỏa |
| `Assert.Collection(list, a => ..., b => ...)` | Kiểm từng phần tử theo thứ tự |
| `Assert.Equivalent(expected, actual)` | So cấu trúc (property theo tên), không cần cùng kiểu |
| `Assert.IsType<T>(x)` / `IsAssignableFrom<T>` | Đúng kiểu / kiểu con |
| `Assert.Throws<T>(() => ...)` | Ném **đúng kiểu** `T` (lớp con → fail); trả exception để kiểm `Message` |
| `Assert.ThrowsAny<T>(...)` | `T` hoặc lớp con |
| `await Assert.ThrowsAsync<T>(() => ...)` | Bản async — **phải `await`** (`xUnit2021`) |
| `Assert.Skip("lý do")` / `SkipUnless` / `SkipWhen` (v3) | Bỏ qua lúc chạy, hiện "skipped" |

## 21. Lệnh dotnet test và coverage

| Lệnh | Tác dụng |
|---|---|
| `dotnet test` | Mọi project test của solution / project ở thư mục hiện tại |
| `dotnet test --project <đường dẫn>` | Một project (cách tài liệu ghi; trên SDK 10.0.401 viết thẳng `dotnet test tests/X` cũng chạy — đã thử) |
| `dotnet test --solution <file>` | Một solution |
| `dotnet test --no-build` | Không build lại (ngụ ý `--no-restore`) |
| `dotnet test --list-tests` | Liệt kê test, không chạy |
| `dotnet test --results-directory ./x` | Thư mục kết quả |
| `dotnet test --minimum-expected-tests N` | Fail nếu chạy ít hơn N test (bắt lỗi "lọc nhầm, không test nào chạy") |
| `dotnet test -- --filter-class "*X"` | Lọc theo class (xUnit v3 qua MTP) |
| `dotnet test -- --filter-method "*Y*"` | Lọc theo method |
| `dotnet test -- --filter-namespace "A.B"` | Lọc theo namespace |
| `dotnet test -- --filter-trait "Category=Integration"` | Lọc theo trait; phủ định: `--filter-not-trait`, `--filter-not-class`… |
| `dotnet test --coverage --coverage-output-format cobertura` | Đo coverage (cần `Microsoft.Testing.Extensions.CodeCoverage`) |
| `reportgenerator -reports:coverage/*.xml -targetdir:coverage/html` | Báo cáo HTML (`dotnet-reportgenerator-globaltool`) |

- Tham số đặt **sau `--`** được chuyển cho test app (xUnit); trước `--` là của `dotnet test`.
- Chỉ chạy unit test (không cần Docker): chọn riêng project `tests/TicketHub.Booking.Tests`.

## 22. Bảng so sánh

**Fixture xUnit**

| | Constructor | `IClassFixture<T>` | `ICollectionFixture<T>` | `AssemblyFixture` (v3) |
|---|---|---|---|---|
| Tạo | Mỗi test | Một lần / class | Một lần / collection | Một lần / assembly |
| Song song | — | Class khác chạy song song | Class trong collection chạy tuần tự | Không đổi cách song song |
| Dùng cho | Chuẩn bị rẻ | Thứ đắt của một class | App + container dùng chung (TicketHub) | Tài nguyên cả assembly |

**Framework test .NET**

| | xUnit | NUnit | MSTest |
|---|---|---|---|
| Test | `[Fact]` / `[Theory]` | `[Test]` / `[TestCase]` | `[TestMethod]` / `[DataRow]` |
| Chuẩn bị | Constructor, `IAsyncLifetime` | `[SetUp]` / `[OneTimeSetUp]` | `[TestInitialize]` / `[ClassInitialize]` |
| Instance | Mới cho mỗi test | Một cho cả fixture (mặc định) | Mới cho mỗi test |
| Dùng chung | Class / collection fixture | `[OneTimeSetUp]` | `[ClassInitialize]` / `[AssemblyInitialize]` |

**Fake tay hay thư viện mock**

| Viết fake tay | NSubstitute / Moq |
|---|---|
| Có **trạng thái / logic chạy thật** (thêm rồi đọc lại) | Không trạng thái; cấu hình từng test |
| Mỗi interface một class, interface đổi là sửa | Không viết class; interface thêm method không phải sửa |
| Tự viết bộ đếm (spy) | `Received` / `DidNotReceive` có sẵn |
| Dùng khi dùng lại ở rất nhiều test, cần hành vi | Dùng khi cần stub nhanh, kiểm lời gọi ra ngoài |

Fake "chính chủ" có sẵn thì dùng luôn: `FakeTimeProvider`, `FakeLogger`.

## 23. Bẫy hay gặp

| Triệu chứng | Nguyên nhân | Cách sửa | README |
|---|---|---|---|
| Xanh mà không bảo vệ gì | Test trống / gọi mà không Assert | Mỗi test có Assert; khung chưa xong dùng `Assert.Skip` | [4.A](README.md#a-test-trống--chỉ-gọi-mà-không-assert-buổi-50) |
| Test lúc pass lúc fail (flaky) | `DateTime.UtcNow`, field `static`, DB chung, thứ tự chạy | `TimeProvider` + `FakeTimeProvider`; dữ liệu riêng mỗi test | [4.B](README.md#b-phụ-thuộc-giờ-thật-dữ-liệu-ngẫu-nhiên-thứ-tự-chạy-buổi-50) |
| `Exception type was not an exact match` | `Throws<Exception>` cần đúng kiểu | `Throws<DomainException>` + kiểm `Message` (hoặc `ThrowsAny`) | [4.C](README.md#c-assertthrows-với-kiểu-cha--không-kiểm-thông-báo-buổi-50) |
| Build lỗi `xUnit2021` / `xUnit1049` | Quên `await ThrowsAsync` / `async void` | `await`; `async Task` | [4.D](README.md#d-test-async-sai-buổi-50) |
| Unit test xanh, production bán quá | Fake không có transaction / `xmin` | Integration test với PostgreSQL thật | [4.E](README.md#e-tưởng-unit-test-bắt-được-mọi-lỗi-buổi-50) |
| `Testing with VSTest target is no longer supported` / `'Fact' could not be found` | Thiếu `global.json` / thiếu `<Using Include="Xunit" />` | Thêm `global.json`; dùng `dotnet new xunit` hoặc chép cấu hình | [4.F](README.md#f-dotnet-test-trên-net-10-không-chạy-buổi-50) |
| Test pass dù quên stub | Mặc định trùng giá trị mong đợi (`Succeeded = 0`) | Stub giá trị **khác mặc định**, kiểm thêm `Received` | [4.G](README.md#g-quên-cấu-hình-test-vẫn-pass-buổi-51) |
| Stub "không chạy", `null` ở chỗ khác | Tham số cụ thể (token) không khớp lời gọi thật | `Arg.Any<T>()` cho tham số phụ | [4.H](README.md#h-tham-số-không-khớp--stub-không-chạy-buổi-51) |
| Cấu hình / kiểm "không ăn", `NS1001` | Extension / `static` / member không `virtual` | Mock interface; log dùng `FakeLogger` | [4.I](README.md#i-mock-thứ-không-chặn-được-buổi-51) |
| `_store.Received(1);` không kiểm gì (`NS5000`) | Thiếu lời gọi member sau `Received` | `_store.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>())` | [4.J](README.md#j-received-không-kèm-lời-gọi-buổi-51) |
| Đổi cài đặt là test vỡ dù hành vi đúng | Mock quá tay: kiểm lời gọi đọc, mock entity | Kiểm kết quả + tác dụng ra ngoài; entity dùng thật | [4.K](README.md#k-mock-quá-tay-over-mocking--over-specification-buổi-51) |
| Mock pass, chương trình thật vẫn sai | Mock chỉ đúng bằng cấu hình; không chạy handler | Integration test cho cả chuỗi | [4.L](README.md#l-mock-pass-chương-trình-thật-vẫn-sai-buổi-51) |
| Test ghi vào DB dev | Quên ghi đè connection string | `UseSetting` + chốt kiểm trước migrate; Testcontainers | [4.M](README.md#m-test-chạy-trên-database-thật--database-dùng-chung-buổi-52) |
| Test xanh, production lỗi SQL / `xmin` | EF InMemory / SQLite thay PostgreSQL | DB đúng loại + phiên bản (Testcontainers) | [4.N](README.md#n-thay-hạ-tầng-bằng-thứ-giống-giống-buổi-52) |
| Chạy riêng pass, chạy chung fail | Test phụ thuộc nhau qua dữ liệu chung, sub cố định | Dữ liệu riêng (`Scenarios.NewUser`), chỉ kiểm của mình; hoặc Respawn | [4.O](README.md#o-test-phụ-thuộc-nhau-qua-dữ-liệu-chung-buổi-52) |
| `The logger is already frozen` / `exited without ever building an IHost` | Mỗi class một factory + Serilog bootstrap logger static | Collection fixture dùng chung | [4.P](README.md#p-mỗi-class-một-factory-buổi-52) |
| `201` mà dữ liệu sai | Chỉ kiểm status code | Kiểm body, header `Location`, GET lại / đọc DB | [4.Q](README.md#q-chỉ-kiểm-status-code-buổi-52) |
| Cả collection fail ở `StartAsync` | Docker tắt | Bật Docker; chỉ chạy unit project khi không có Docker | [4.R](README.md#r-quên-docker--chạy-test-integration-ở-mọi-nơi-buổi-52) |
| Coverage đẹp, không bảo vệ gì | Test chỉ để "chạy qua dòng" | Ưu tiên logic + luồng chính | [4.S](README.md#s-đuổi-con-số-coverage-buổi-53) |
| Coverage cao vẫn lọt bug | Assert sai (`Quantity` thay `Reserved`) | Cố ý làm hỏng code thử (mutation testing) | [4.T](README.md#t-coverage-cao--test-tốt-buổi-53) |
| Test thanh toán kết quả tùy thứ tự | Bản giả singleton có "chế độ" chung | Cấu hình theo khóa riêng (`order-{id}`) | [4.U](README.md#u-bản-giả-dùng-chung-có-trạng-thái-chung-buổi-53) |
| `== 1` đúng khi chạy riêng, sai khi chạy chung | Đếm trên dữ liệu dùng chung | Lọc theo dữ liệu của mình (`?q=`, id vừa tạo) rồi đếm | [4.V](README.md#v-kiểm-số-lượng-trên-dữ-liệu-dùng-chung-buổi-53) |
| `405 Method Not Allowed` | Sai route / method (`PUT` thay `POST`, thiếu `{id}`) | Đọc `*Endpoints.cs`; integration test bắt được | [3.C](README.md#c-integration-test--tickethub-buổi-52) |
| Log lỗi `42P01 relation does not exist` khi test khởi động | Job nền chạy trước migration | Gỡ hosted service trong `ConfigureTestServices` | [2.L](README.md#l-thay-phần-hạ-tầng-không-có-trong-test--configuretestservices-buổi-52) |
| Hai Act trong một test | Không biết hành động nào sai | Một Act, phần trước là Arrange | [2.D](README.md#d-viết-test-tốt-buổi-50) |

## 24. Câu hỏi phỏng vấn

1. **Unit, integration, end-to-end khác nhau thế nào?** Unit: một class, phụ thuộc giả, mili giây, bắt sai logic. Integration: nhiều phần ghép + hạ tầng thật, giây, bắt sai route / auth / SQL / migration / concurrency. E2E: cả hệ thống, chậm, dễ vỡ → ít nhất. → [1](#1-các-loại-test-và-kim-tự-tháp)
2. **Vì sao unit test phải nhanh và tất định?** Chạy rất thường xuyên (mỗi lần sửa, CI); fail phải có nghĩa là có bug — flaky khiến người ta bỏ qua fail thật. → [1](#1-các-loại-test-và-kim-tự-tháp)
3. **Một test tốt trông thế nào?** AAA với đúng một Act; tên = hành động + điều kiện + kết quả; một hành vi; tất định; kiểm cả tác dụng phụ và đường lỗi. → [3](#3-viết-một-test-tốt)
4. **`[Fact]` và `[Theory]`?** Fact: một test không tham số. Theory + `InlineData` / `MemberData`: cùng code nhiều bộ dữ liệu, mỗi bộ một test riêng → hợp giá trị biên. → [19](#19-attribute-và-api-xunit-v3)
5. **xUnit tạo instance class test thế nào? Dùng chung thứ đắt ra sao?** Mỗi test một instance mới → constructor là setup, field không bị bẩn. Thứ đắt: `IClassFixture` / `ICollectionFixture`; collection chạy song song, trong collection tuần tự. → [4](#4-vòng-đời-fixture-chạy-song-song)
6. **Dummy, stub, fake, spy, mock?** Dummy: cho đủ tham số. Stub: trả giá trị sẵn. Fake: cài đặt đơn giản chạy thật. Spy: ghi lời gọi. Mock: thư viện tạo, cấu hình + kiểm lời gọi. `FakeBookingStore` là fake kiêm spy. → [5](#5-bản-giả-test-double-và-đồng-hồ-giả)
7. **Code dùng `DateTime.UtcNow` thì test "đơn hết hạn" thế nào?** Inject `TimeProvider`, test dùng `FakeTimeProvider` + `Advance`. → [5](#5-bản-giả-test-double-và-đồng-hồ-giả)
8. **Thư viện mock hoạt động thế nào, mock được gì?** Sinh class giả lúc chạy (DynamicProxy), ghi lời gọi, trả giá trị cấu hình; chỉ chặn interface và member `virtual`. → [6](#6-nsubstitute-và-moq)
9. **Mock chưa cấu hình trả gì? Bẫy ở đâu?** Mặc định: `null`, `0` / enum đầu, `""`, substitute lồng → test có thể pass nhờ mặc định (`PaymentOutcome.Succeeded`). Stub giá trị khác mặc định; token dùng `Arg.Any`. → [6](#6-nsubstitute-và-moq)
10. **Khi nào kiểm trạng thái, khi nào kiểm tương tác?** Ưu tiên trạng thái; tương tác khi lời gọi ra ngoài chính là kết quả (trừ tiền, gửi mail), nhất là "không được gọi". Không verify lời gọi đọc (over-specification). → [7](#7-kiểm-trạng-thái-hay-kiểm-tương-tác)
11. **Vì sao không mock `ILogger.LogError` được?** Extension method (static); thật ra gọi `ILogger.Log<TState>` với state nội bộ. Dùng `FakeLogger<T>`. → [8](#8-kiểm-log-fakelogger)
12. **NSubstitute hay Moq?** Cùng sức mạnh; NSubstitute gọn (không `.Object`, không lambda), có analyzer; Moq dính sự cố SponsorLink 4.20.0. Dự án dùng gì theo đó. → [6](#6-nsubstitute-và-moq)
13. **`WebApplicationFactory` làm gì?** Chạy `Program.cs` thật với TestServer trong bộ nhớ (không mạng), môi trường Development; `CreateClient` đi qua middleware → auth → filter → endpoint → EF. → [9](#9-integration-test-webapplicationfactory)
14. **Vì sao không dùng EF InMemory / SQLite cho integration test?** Không phải PostgreSQL: không `xmin`, SQL / kiểu cột / ràng buộc / transaction khác → xanh mà production lỗi. Testcontainers: đúng image, DB trắng mỗi lần, chạy migration; đổi lại cần Docker, chậm hơn. → [10](#10-database-thật-testcontainers)
15. **Integration test thay gì, giữ gì?** Thay thứ bên ngoài (JWT Identity, Redis, cổng thanh toán, job nền) qua `ConfigureTestServices` (chạy sau Program.cs); giữ route, middleware, policy, filter, EF, PostgreSQL. → [11](#11-thay-hạ-tầng-configuretestservices)
16. **Dùng chung DB mà test vẫn độc lập thế nào?** Collection fixture; mỗi test tạo dữ liệu riêng, chỉ kiểm dữ liệu của mình; bản giả cấu hình theo khóa riêng; hoặc Respawn reset DB. → [12](#12-dùng-chung-app-test-vẫn-độc-lập)
17. **Test xử lý đồng thời (hai người mua vé cuối) thế nào?** Integration test với DB thật, bắn song song (`Task.WhenAll`). TicketHub: 10 người → 1 × 201, 9 × 409, `Reserved = 1`. Fake không bắt được. → [12](#12-dùng-chung-app-test-vẫn-độc-lập)
18. **Line và branch coverage? Coverage bao nhiêu là đủ?** Line: dòng đã chạy; branch: nhánh đã đi — chặt hơn. Không đuổi 100%; logic nghiệp vụ + endpoint chính cao, tổng ~70–80% (TicketHub 61,9% → 78,5%). → [13](#13-code-coverage)
19. **Coverage cao có nghĩa test tốt không?** Không — chỉ biết dòng đã chạy. Kiểm bằng mutation testing (Stryker.NET, hoặc tự làm hỏng `>= 500` → `>= 503`). → [14](#14-coverage-không-đo-chất-lượng-mutation-testing)
20. **TDD là gì?** Red → Green → Refactor: test fail trước, code tối thiểu cho xanh, rồi dọn code. → [15](#15-tdd-và-các-kiểu-test-khác)

## 25. Nguồn

- xUnit.net v3 — Getting started, Microsoft Testing Platform: https://xunit.net/docs/getting-started/v3/getting-started · https://xunit.net/docs/getting-started/v3/microsoft-testing-platform
- xUnit.net — Shared context (fixture): https://xunit.net/docs/shared-context · Running tests in parallel: https://xunit.net/docs/running-tests-in-parallel
- `dotnet test` với Microsoft.Testing.Platform: https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-test-mtp
- Microsoft.Testing.Platform — code coverage: https://learn.microsoft.com/en-us/dotnet/core/testing/microsoft-testing-platform-code-coverage
- Unit testing best practices (.NET): https://learn.microsoft.com/en-us/dotnet/core/testing/unit-testing-best-practices
- Integration tests in ASP.NET Core (`WebApplicationFactory`): https://learn.microsoft.com/en-us/aspnet/core/test/integration-tests
- `FakeTimeProvider`: https://learn.microsoft.com/en-us/dotnet/api/microsoft.extensions.time.testing.faketimeprovider
- `FakeLogger<T>`: https://learn.microsoft.com/en-us/dotnet/api/microsoft.extensions.logging.testing.fakelogger-1
- NSubstitute: https://nsubstitute.github.io/help/getting-started/
- Testcontainers for .NET — PostgreSQL module: https://dotnet.testcontainers.org/modules/postgres/
- Stryker.NET: https://stryker-mutator.io/docs/stryker-net/introduction/
