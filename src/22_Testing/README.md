# Mục 22: Testing — xUnit, mock, integration test

> Roadmap: [roadmap.sh/aspnet-core](https://roadmap.sh/aspnet-core) → Testing (xUnit, Moq / NSubstitute, WebApplicationFactory) · Kế hoạch TECH: buổi #50–53
>
> Phiên bản: .NET 10, `xunit.v3` 4.0.2, `xunit.runner.visualstudio` 4.0.1, `Microsoft.NET.Test.Sdk` 18.11.0 (`dotnet test` chạy bằng Microsoft.Testing.Platform — `global.json`), `Microsoft.Extensions.TimeProvider.Testing` 10.0.0; buổi 51: `NSubstitute` 6.2.0, `NSubstitute.Analyzers.CSharp` 1.0.17, `Microsoft.Extensions.Diagnostics.Testing` 10.11.0; buổi 52: `Microsoft.AspNetCore.Mvc.Testing` 10.0.15, `Testcontainers.PostgreSql` 4.17.0 (`postgres:18-alpine`); buổi 53: `Microsoft.Testing.Extensions.CodeCoverage` 18.12.0. Làm **trên repo [TicketHub](https://github.com/Duon0402/TicketHub)**: `tests/TicketHub.Booking.Tests` (unit), `tests/TicketHub.Api.Tests` (integration).
>
> Tra nhanh: [CHEATSHEET.md](CHEATSHEET.md)

---

## 1. Mục tiêu bài học (Why & What)

- **Vấn đề giải quyết**:
  - *(Buổi 50)* Biết unit test là gì, khác integration test thế nào, phần nào của TicketHub hợp để unit test.
  - *(Buổi 50)* Dựng project xUnit v3 trên **.NET 10** (Microsoft.Testing.Platform), chạy bằng `dotnet test`.
  - *(Buổi 50)* Viết test theo **Arrange – Act – Assert**: `[Fact]`, `[Theory]`, các `Assert` hay dùng, test async.
  - *(Buổi 50)* Thay phụ thuộc bằng **bản giả viết tay** (fake) và đồng hồ giả `FakeTimeProvider` → test nhanh, độc lập, kết quả luôn như nhau.
  - *(Buổi 51)* Dùng thư viện mock (**NSubstitute**) tạo bản giả cho interface lúc chạy: cấu hình giá trị trả về (stub), kiểm lời gọi (mock).
  - *(Buổi 51)* Phân biệt **kiểm trạng thái** (state) và **kiểm tương tác** (interaction) — khi nào nên dùng `Received` / `DidNotReceive`.
  - *(Buổi 51)* Kiểm log bằng `FakeLogger` (vì `LogXxx` là extension method, mock không chặn được).
  - *(Buổi 51)* Biết Moq viết tương đương ra sao và chọn thư viện nào; biết các bẫy: giá trị mặc định khi chưa cấu hình, so khớp tham số, mock quá tay.
  - *(Buổi 52)* Dựng app thật trong test bằng `WebApplicationFactory<Program>`; gọi endpoint bằng `HttpClient`, kiểm status code + JSON.
  - *(Buổi 52)* Database thật, dùng xong bỏ: **Testcontainers** (PostgreSQL trong Docker), chạy migration của từng module.
  - *(Buổi 52)* Thay phần không có trong test: JWT của Identity → **TestAuthHandler**; Redis → bộ nhớ (`ConfigureTestServices`).
  - *(Buổi 52)* Chia sẻ một app + một container cho nhiều class test (**collection fixture**), giữ test độc lập bằng dữ liệu riêng.
  - *(Buổi 52)* Kiểm thứ unit test (#50–51) không bắt được: auth / phân quyền, `ValidationFilter`, JSON, **xmin chống bán quá trên PostgreSQL**.
  - *(Buổi 53)* Đo **code coverage** bằng `dotnet test --coverage` (Microsoft.Testing.Platform), đọc báo cáo Cobertura.
  - *(Buổi 53)* Phủ các endpoint chính bằng integration test; thay **cổng thanh toán bên ngoài** bằng bản giả cấu hình theo từng đơn.
  - *(Buổi 53)* Biết coverage nói gì và **không** nói gì: dòng đã chạy ≠ đã kiểm đúng; không đuổi 100%.

- **Vị trí trong lộ trình**:
  - Dựa trên mục 10 (DI — thay phụ thuộc qua interface), mục 13 (Clean Architecture — Domain / Application test được không cần hạ tầng), mục 14 (TicketHub: Booking, Payment, `xmin`), mục 20 (`ValidationFilter`), mục 21 (job nhả vé).
  - Sau mục này: mọi tính năng mới của TicketHub viết kèm test; microservices (#54+) cần thêm contract test giữa các service; CI (#75–76) chạy `dotnet test` (cần Docker cho Testcontainers).

---

## 2. Bản chất kỹ thuật & Cơ chế bên dưới (Under the Hood)

### A. Unit test và các loại test khác (buổi 50)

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

### B. xUnit v3 — cú pháp (buổi 50)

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

### C. xUnit v3 trên .NET 10: Microsoft.Testing.Platform (buổi 50)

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

### D. Viết test tốt (buổi 50)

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

### E. Bản giả (test double) (buổi 50)

| Loại | Là gì | TicketHub |
|---|---|---|
| Dummy | Truyền cho đủ tham số, không dùng | `FakePaymentModule` trong test giữ vé |
| Stub | Trả giá trị cấu hình sẵn | `FakeEventsModule` (trả hạng vé đã đăng ký) |
| **Fake** | Cài đặt đơn giản chạy được thật | `FakeBookingStore` (Dictionary thay database) |
| Spy | Ghi lại đã được gọi thế nào | `SaveChangesCount`, `FakePaymentModule.Calls` |
| Mock | Thư viện tạo, cài kỳ vọng + kiểm lời gọi | Buổi #51 (NSubstitute / Moq) |

Viết tay: rõ ràng, không thư viện, nhưng mỗi interface một class, interface đổi là sửa fake. **Giới hạn**: `FakeBookingStore` không có transaction, không `xmin` → **không** bắt được bán quá khi hai người giữ cùng lúc (#110) — việc của integration test với PostgreSQL thật.

### F. Thư viện mock làm gì (buổi 51)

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

### G. Stub và mock — kiểm trạng thái hay kiểm tương tác (buổi 51)

- **Kiểm trạng thái** (state): gọi xong, xem kết quả trả về và object thật đổi thế nào (`order.Status == Confirmed`, `inventory.Sold == 2`). Ưu tiên cách này — không phụ thuộc code làm **bằng cách nào**.
- **Kiểm tương tác** (interaction): xem có gọi phụ thuộc không, mấy lần, tham số gì. Dùng khi **lời gọi chính là kết quả** cần có: trừ tiền (`IPaymentModule.PayAsync`), lưu (`SaveChangesAsync`), gửi mail — và nhất là **không được gọi** (đơn hết hạn thì không trừ tiền).
- Không kiểm những lời gọi "đọc" nội bộ (`GetOrderAsync` được gọi 1 lần) — đổi cách cài đặt là test vỡ dù hành vi vẫn đúng (**over-specification**).
- Không mock **entity / domain** (`Order`, `TicketInventory`) — dùng object thật; chỉ giả **ranh giới** (store, module khác, đồng hồ).

### H. NSubstitute và Moq (buổi 51)

| | NSubstitute 6.2.0 | Moq 4.21.0 |
|---|---|---|
| Tạo | `var p = Substitute.For<IPaymentModule>();` | `var p = new Mock<IPaymentModule>();` truyền `p.Object` |
| Stub | `p.PayAsync(id, Arg.Any<decimal>(), Arg.Any<CancellationToken>()).Returns(PaymentOutcome.Failed);` | `p.Setup(x => x.PayAsync(id, It.IsAny<decimal>(), It.IsAny<CancellationToken>())).ReturnsAsync(PaymentOutcome.Failed);` |
| Kiểm gọi | `p.Received(1).PayAsync(...)` | `p.Verify(x => x.PayAsync(...), Times.Once)` |
| Giấy phép | BSD-3 | BSD-3 |

Cùng sức mạnh; NSubstitute gọn hơn (không `.Object`, không lambda). Moq: tháng 8/2023 bản 4.20.0 nhúng **SponsorLink** (lúc build đọc email trong git config, băm rồi gửi đi) → cộng đồng phản đối, gỡ ở bản sau; nhiều team chuyển sang NSubstitute. Bài này dùng NSubstitute + `NSubstitute.Analyzers.CSharp` 1.0.17 (cảnh báo dùng sai lúc build).

### I. Log: `FakeLogger` thay vì mock `ILogger` (buổi 51)

`logger.LogCritical(...)` là **extension method** (static) → NSubstitute không chặn được; thứ thực sự được gọi là `ILogger.Log<TState>(...)` với state nội bộ, rất khó so khớp. `Microsoft.Extensions.Diagnostics.Testing` 10.11.0 có `FakeLogger<T>`: ghi lại mọi dòng log.

```csharp
var logger = new FakeLogger<PaymentSucceededHandler>();
// ... chạy handler ...
var log = Assert.Single(logger.Collector.GetSnapshot());
Assert.Equal(LogLevel.Critical, log.Level);
Assert.Contains("needs refund", log.Message);   // Message = câu đã điền tham số
```

Kiểm log khi log **là hành vi cần có** (Critical "cần hoàn tiền" để người vận hành xử lý); không kiểm từng dòng Information.

### J. Integration test và `WebApplicationFactory` (buổi 52)

Unit test (#50–51) thay mọi phụ thuộc bằng bản giả → không thấy lỗi ở **chỗ ghép**: route, middleware, auth, filter, JSON, EF / SQL, ràng buộc DB, transaction. Integration test chạy **nguyên app** với hạ tầng thật.

`WebApplicationFactory<Program>` (package `Microsoft.AspNetCore.Mvc.Testing`):
- Chạy `Program.cs` thật nhưng thay Kestrel bằng **TestServer** (trong bộ nhớ, không mở cổng mạng).
- `CreateClient()` → `HttpClient` gửi request thẳng vào pipeline: middleware → auth → endpoint filter → handler → EF → PostgreSQL.
- Môi trường mặc định **Development** → đọc `appsettings.Development.json`, có endpoint dev (`/api/dev/organizers/me`).
- .NET 10: `Program` của top-level statements đã được sinh `public partial class Program` sẵn (đã thử: không cần tự thêm).

```csharp
public class TicketHubApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:TicketHub", _postgres.GetConnectionString()); // ghi đè cấu hình
        builder.ConfigureTestServices(services => { /* thay service thật — chạy SAU Program.cs */ });
    }
}
```

### K. Database thật cho test: Testcontainers (buổi 52)

| Cách | Ưu | Nhược |
|---|---|---|
| EF InMemory / SQLite | Nhanh, không cần Docker | **Không phải PostgreSQL**: không `xmin`, không `numeric(12,2)`, SQL khác → lọt lỗi thật |
| DB chung trên máy dev (`tickethub`) | Có sẵn | Test ghi bẩn dữ liệu thật, phụ thuộc trạng thái máy, CI không có |
| **Testcontainers** | PostgreSQL **đúng phiên bản** production, mỗi lần chạy một DB trắng, CI chạy được | Cần Docker; lần đầu chậm (tải image, khởi động) |

```csharp
private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();

public async ValueTask InitializeAsync()
{
    await _postgres.StartAsync();               // container mới, cổng ngẫu nhiên
    using var scope = Services.CreateScope();   // app dựng lần đầu
    await scope.ServiceProvider.GetRequiredService<EventsDbContext>().Database.MigrateAsync(); // + Booking, Payment
}
```

Testcontainers chạy kèm container **Ryuk** (`testcontainers/ryuk`): tiến trình test chết giữa chừng thì Ryuk vẫn xóa container → không để rác.

### L. Thay phần hạ tầng không có trong test — `ConfigureTestServices` (buổi 52)

| Thật (Program.cs) | Trong test | Vì sao |
|---|---|---|
| JWT do Identity cấp (`Authority` = 7026) | `TestAuthHandler`: header `X-Test-User: <sub>` → đã đăng nhập, có scope `tickethub.api` | Không chạy Identity, không cần token thật; muốn đóng vai ai thì đặt header |
| Redis (`IDistributedCache`, SignalR backplane) | `AddDistributedMemoryCache()`, `DefaultHubLifetimeManager<>` | Một instance, không cần container Redis |
| PostgreSQL `tickethub` | Container Testcontainers | Như mục K |
| Job nền `ExpiredOrderReleaseJob` (#46) | Gỡ khỏi danh sách hosted service | Chạy ngay khi app khởi động — **trước** khi `InitializeAsync` migrate → log lỗi `42P01: relation "booking.orders" does not exist` (đã gặp); test không cần job chạy ngầm |

Phần **cần kiểm** thì để thật: route, `ValidationFilter`, policy `organizer` (đọc bảng `events.organizers`), EF, `xmin`. Thay càng nhiều thì càng giống unit test.

Phân quyền vẫn là code thật: không header → handler trả `NoResult` → **401**; có header nhưng chưa là ban tổ chức → `OrganizerRequirementHandler` không `Succeed` → **403**.

### M. Chia sẻ app giữa các test — collection fixture (buổi 52)

- Dựng app + container tốn vài giây → **một lần** cho mọi class: `[CollectionDefinition] ... : ICollectionFixture<TicketHubApiFactory>`, class test gắn `[Collection(ApiCollection.Name)]`, nhận factory qua constructor.
- Test trong cùng collection chạy **tuần tự**; class khác collection mới chạy song song.
- Dùng chung DB → test **không được dựa vào DB trống**: mỗi test tạo người dùng / sự kiện **mới** (`Scenarios.NewUser`, `CreateOnSaleTicketTypeAsync`), chỉ kiểm dữ liệu của mình. Cách khác: xóa sạch DB giữa các test (thư viện Respawn).
- Chuẩn bị dữ liệu **qua API** (như người dùng thật) — chỉ đọc thẳng DB khi API không cho xem (vd. `Reserved` của tồn kho): `factory.Services.CreateScope()` → `BookingDbContext`.

### N. Kim tự tháp test (buổi 52)

Nhiều **unit** (mili giây, logic) → vừa phải **integration** (giây, chỗ ghép + hạ tầng) → ít **end-to-end** (UI / nhiều service thật, chậm, dễ vỡ). Integration test không thay unit test: 14 unit test TicketHub ≈ 1 giây; 7 integration test ≈ 10 giây + Docker.

### O. Code coverage (buổi 53)

- **Line coverage**: % dòng code được chạy ít nhất một lần khi chạy test. **Branch coverage**: % nhánh (`if` đúng / sai, `switch`, `??`) được đi qua — chặt hơn.
- .NET 10 + Microsoft.Testing.Platform: thêm package `Microsoft.Testing.Extensions.CodeCoverage` (18.12.0) vào **mỗi** project test, rồi:

```bash
dotnet test --coverage --coverage-output-format cobertura --results-directory ./coverage
```

- Mỗi project test ra một file `*.cobertura.xml` → **gộp** theo file nguồn + số dòng (dòng được unit test **hoặc** integration test chạy đều tính). Xem đẹp: `dotnet tool install -g dotnet-reportgenerator-globaltool` → `reportgenerator -reports:coverage/*.xml -targetdir:coverage/html`.
- Bỏ khỏi phép tính phần không phải logic: migration (sinh tự động), file trong `obj/`.

### P. Coverage không đo chất lượng test (buổi 53)

- Coverage chỉ biết dòng **đã chạy**, không biết test có **kiểm đúng** không: test `Many_customers…` buổi #52 lúc kiểm `inventory.Quantity == 1` vẫn phủ đủ dòng của luồng giữ vé — nhưng không bắt được bán quá.
- Kiểm chất lượng: **cố ý làm hỏng code** xem test có đỏ không (mutation testing — tự làm tay, hoặc công cụ Stryker.NET). Buổi này: đổi `StatusCode >= 500` thành `>= 503` trong `PaymentService` → test 502 fail ngay (`Expected: ServiceUnavailable, Actual: OK`).
- Không đuổi 100%: phần còn lại thường là code ghép hạ tầng (OpenAPI, SignalR hub, vòng lặp job nền, HttpClient tới cổng thật) — chi phí test cao, lợi ích thấp. Mục tiêu hợp lý: **logic nghiệp vụ + endpoint chính phủ cao**, con số tổng ~70–80%.

### Q. Bản giả cho dịch vụ bên ngoài trong integration test (buổi 53)

- Cổng thanh toán là **hệ thống của người khác** (qua mạng) → không gọi thật trong test; thay `IPaymentGateway` bằng `FakePaymentGateway` (singleton).
- Dùng chung một app cho mọi test → bản giả **không được có một "chế độ" chung** (test A đặt "từ chối", test B chạy sau bị ảnh hưởng). Cấu hình **theo khóa riêng của test**: idempotency key `order-{id}` → mỗi đơn một kết quả, mặc định thành công.
- Ranh giới: thay **đúng chỗ ra ngoài hệ thống** (HTTP tới cổng); giữ thật `PaymentService`, bảng `payment.payments`, event trong process, handler Booking → test phủ cả chuỗi.

---

## 3. Code & Kịch Bản Thực Hành (Code & Verify)

### A. Project test đầu tiên — TicketHub (buổi 50)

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

### B. Mock phụ thuộc — TicketHub (buổi 51)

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

### C. Integration test — TicketHub (buổi 52)

**Đã làm sẵn:**
- `tests/TicketHub.Api.Tests` (thêm vào `TicketHub.slnx`): `Microsoft.AspNetCore.Mvc.Testing` 10.0.15, `Testcontainers.PostgreSql` 4.17.0, xunit.v3 4.0.2; tham chiếu project `TicketHub.Api`.
- `Infrastructure/TicketHubApiFactory.cs`: container `postgres:18-alpine`, ghi đè connection string, migration 3 module (kèm **chốt an toàn**: connection string phải là của container), thay auth + Redis; `CreateClientFor(sub)`; `ApiCollection`.
- `Infrastructure/TestAuthHandler.cs`, `Infrastructure/Scenarios.cs` (`NewUser`, `CreateOnSaleTicketTypeAsync` — tạo + đăng bán sự kiện qua API).
- `EventsEndpointsTests`: **2 test mẫu** — `Health_check_reaches_database`, `Published_event_is_visible_to_anonymous_users`.
- 5 test khung có `Assert.Skip("TODO buổi #52")`.

**Cần:** Docker Desktop đang chạy (không cần bật `tickethub-db` / `tickethub-redis` — test tự tạo container riêng).

**Bạn viết** (`TODO buổi #52`):
1. `Create_event_without_login_returns_401`
2. `Create_event_when_not_organizer_returns_403`
3. `Create_event_with_empty_title_returns_400_with_error_for_title` — đọc body bằng `JsonDocument`
4. `Hold_tickets_returns_201_and_only_owner_can_read_order` — header `Location`, IDOR → 404
5. `Many_customers_holding_the_last_ticket_at_once_sell_only_one` — `Task.WhenAll`, đọc DB qua `factory.Services`

Chạy: `dotnet test` (gốc TicketHub — chạy cả unit lẫn integration) hoặc `dotnet test tests/TicketHub.Api.Tests`.

**Đoán trước khi chạy:**
1. Chưa viết gì, chạy `dotnet test` ở gốc TicketHub → `total / succeeded / skipped`? Build có cảnh báo gì?
2. Lần chạy đầu tiên mất bao lâu, các lần sau thì sao? Thời gian đi đâu?
3. Test 5: hạng vé còn 1, 10 khách cùng giữ → mấy `201`? 9 người còn lại nhận `400` ("Only 0 tickets left") hay `409`? Vì sao? Test này viết bằng `FakeBookingStore` (#50) có ra `409` được không?
4. Đổi sang mỗi class tự có factory (`IClassFixture<TicketHubApiFactory>`) thay vì `[Collection]` dùng chung → chạy ra sao?
5. Quên dòng `builder.UseSetting("ConnectionStrings:TicketHub", ...)` → app nối vào đâu? Chốt an toàn trong `MigrateAsync` bảo vệ được tới đâu?
6. Xóa đoạn `AddAuthentication(TestAuthHandler...)` trong `ConfigureTestServices` → test mẫu nào fail, lỗi gì?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. `total: 21, succeeded: 16, skipped: 5` (đã thử) — 14 unit test + 2 test mẫu integration. Build: `warning CS9113: Parameter 'factory' is unread` ở `OrdersEndpointsTests` (cả hai test đều đang Skip, chưa dùng factory) — hết khi bạn viết test. Sau khi xong: `total 21, succeeded 21`.
2. Lần đầu ≈ 25 giây (đã thử: tải image `testcontainers/ryuk`, khởi động PostgreSQL, chạy migration 3 module, dựng app); các lần sau cả 7 test ≈ 10 giây — phần lớn là khởi động container, mỗi test chỉ vài chục–vài trăm mili giây.
3. **Đúng một `201`, chín `409`** (đã thử 4 lần: `201,409,409,…` — vị trí `201` đổi mỗi lần). Mười request gần như cùng lúc **cùng đọc** `Available = 1` → cùng `Reserve` trong bộ nhớ → người lưu đầu tiên thắng; 9 người sau `UPDATE … WHERE xmin = <cũ>` không khớp dòng nào → `DbUpdateConcurrencyException` → `DomainExceptionHandler` trả **409**. `400` chỉ xảy ra với người đọc **sau** khi người thắng đã lưu. `FakeBookingStore` không có `xmin` / transaction → **không bao giờ ra 409** — đúng bẫy 4.E buổi #50.
4. Class thứ hai dựng factory thứ hai → **fail** (đã thử): `The entry point exited without ever building an IHost`, lỗi gốc `System.InvalidOperationException: The logger is already frozen.` — `Log.Logger = …CreateBootstrapLogger()` trong Program.cs là biến **static** dùng chung cả tiến trình, chỉ "đóng băng" được một lần; `catch (Exception)` của Program.cs nuốt lỗi → factory chỉ thấy Program kết thúc mà không dựng host. Dùng **một** factory chung (collection fixture) — vừa nhanh vừa tránh lỗi này.
5. *(Suy luận — không chạy thử vì sẽ nối vào DB thật.)* Connection string lấy từ `appsettings.Development.json` → database **`tickethub` thật**. Chốt an toàn ném lỗi trước `MigrateAsync` → không tạo bảng / không chạy test trên DB thật; **nhưng** Program.cs đã chạy trước đó (Hangfire `AddOrUpdate` ghi job định kỳ vào schema `hangfire`) → chốt chỉ chặn phần sau. Lớp bảo vệ chính là dòng ghi đè; chốt là lưới cuối.
6. `Published_event_is_visible_to_anonymous_users` fail (đã thử): `HttpRequestException: Response status code does not indicate success: 401 (Unauthorized)` ở bước `/api/dev/organizers/me` — scheme mặc định lại là JWT, header `X-Test-User` bị bỏ qua. `Health_check_reaches_database` vẫn pass (không cần đăng nhập).

</details>

### D. Phủ endpoint chính — TicketHub (buổi 53)

**Claude đã làm:**
- `Microsoft.Testing.Extensions.CodeCoverage` 18.12.0 vào 2 project test; `Microsoft.Extensions.TimeProvider.Testing` 10.0.0 vào `TicketHub.Api.Tests`.
- `Infrastructure/FakePaymentGateway.cs` (`RespondWith(orderId, status)`, `TimeOut(orderId)`, `Succeed(orderId)`, `CallsFor(orderId)`), đăng ký trong `TicketHubApiFactory`.
- `Scenarios` tách nhỏ: `CreateOrganizerAsync`, `CreateDraftEventAsync`, `AddTicketTypeAsync`, `PublishAsync`, `HoldAsync`, `NewEvent`, `UniqueTitle`.
- 23 test mới (4 file):

| File | Test |
|---|---|
| `PublicEventsEndpointsTests` | danh sách ẩn bản nháp; lọc `maxPrice` + `sort=price`; phân trang; `sort` lạ → 400; bản nháp chỉ chủ xem được (người khác / khách 404); id không có → 404 |
| `OrganizerEventsEndpointsTests` | "sự kiện của tôi" chỉ của mình; sửa bản nháp (204 + đọc lại); sửa sự kiện người khác → 404; hạng vé `quantity 0` → 400; đăng bán khi chưa có hạng vé → 400 + `detail`; sửa sự kiện đã đăng bán → 400; hủy hai lần → 400; Idempotency-Key gửi lại → cùng id, một sự kiện; cùng key khác body → 422 |
| `PaymentEndpointsTests` | thành công → Confirmed, `Sold 2`; trả hai lần → cổng bị gọi 1 lần; 402 → PaymentFailed + nhả vé; 502 → 503, đơn Pending, vé vẫn giữ; timeout → 503 rồi thử lại thành công (cổng bị gọi 2 lần); trả đơn người khác → 404, không gọi cổng |
| `ExpiredOrderReleaserTests` | đơn quá hạn → Expired + trả vé; đơn chưa hết hạn → giữ nguyên (đồng hồ giả, DbContext thật) |

**Kết quả (đã thử):**

| | Trước (#52) | Sau (#53) |
|---|---|---|
| Số test | 21 (14 unit + 7 integration) | **44** (14 unit + 30 integration) |
| Line coverage (không tính migration) | 942 / 1523 = **61,9%** | 1195 / 1523 = **78,5%** |
| Thời gian `dotnet test` | ≈ 12 giây | ≈ 15 giây |

| Project | Trước | Sau |
|---|---|---|
| TicketHub.Api | 63,9% | 77,8% |
| Events.Application | 64,8% | 95,1% |
| Events.Infrastructure | 59,6% | 88,7% |
| Payment | 45,5% | 62,1% |
| Booking.Infrastructure | 36,9% | 58,9% |

Còn thấp, **cố ý không đuổi**: `HttpPaymentGateway` 0% (đã thay bằng bản giả — kiểm thủ công ở #41), vòng lặp `ExpiredOrderReleaseJob` 0% (đã gỡ; logic một lượt nằm ở `ExpiredOrderReleaser` — đã phủ), `DailySalesReportJob`, `OpenApiExtensions`, `EventsHub`, `DevEndpoints`.

**Câu đoán:**
1. Trước buổi này coverage tổng đã là bao nhiêu? Tầng Service (Application + `PaymentService`) đã đạt 50% chưa? Phần nào thấp nhất, vì sao?
2. Test `Create_with_same_idempotency_key_returns_the_first_event` gọi `Scenarios.NewEvent()` **hai lần** (mỗi request một lần) thay vì tạo body một lần → kết quả?
3. `FakePaymentGateway` có một property chung `Mode = Decline` (thay vì cấu hình theo đơn) → chuyện gì xảy ra với các test thanh toán khác?
4. Đổi `StatusCode >= 500` thành `>= 503` trong `PaymentService` → test nào đỏ, báo gì? Coverage có đổi không?
5. `ExpiredOrderReleaserTests` kiểm `ReleaseBatchAsync(...) == 1` thay vì `>= 1` → có ổn định không?

<details>
<summary>Kết quả</summary>

1. Tổng **61,9%** (đã thử); tầng Service: Booking.Application 88,9%, Events.Application 64,8% (đạt), nhưng **`PaymentService` 12,5%** (chưa đạt). Thấp nhất: `IdempotencyFilter` 9%, `PaymentService` 12,5%, `EventQueries` 22%, job nhả vé 0% — chưa có test nào gửi `Idempotency-Key`, gọi `/pay`, lọc danh sách; job đã bị gỡ khỏi app test ở #52.
2. *(Suy luận từ code `IdempotencyFilter`.)* Lần hai nhận **422** thay vì 201: `NewEvent()` lấy `DateTime.UtcNow` → `StartsAt` khác vài micro giây → fingerprint body khác → filter coi là "cùng key, khác body". (Đây cũng là hành vi đúng của API — client gửi lại phải gửi **đúng** body cũ.)
3. *(Suy luận.)* Test chạy tuần tự trong collection nhưng dùng **chung một app** → test đặt `Decline` làm hỏng mọi test thanh toán chạy sau nó (kết quả phụ thuộc thứ tự). Cấu hình theo khóa riêng (`order-{id}`) thì không ảnh hưởng nhau.
4. `Pay_when_gateway_fails_with_5xx_returns_503_and_keeps_order_pending` fail (đã thử): `Expected: ServiceUnavailable, Actual: OK` — 502 bị coi là thất bại rõ ràng → đơn PaymentFailed, **nhả vé dù có thể tiền đã bị trừ**. Coverage **gần như không đổi** — cùng các dòng vẫn chạy; chỉ test có Assert đúng mới phát hiện.
5. *(Suy luận.)* Không ổn định: DB dùng chung, các test trước để lại đơn Pending (vd. test giữ vé #52) → lượt nhả ở "11 phút sau" nhả cả chúng → số trả về > 1 tùy thứ tự chạy. Kiểm theo **đơn của mình** (Expired, `Reserved 0`).

</details>

---

## 4. Bẫy thường gặp & Best Practices (Gotchas)

### A. Test trống / chỉ gọi mà không Assert (buổi 50)

Luôn pass → báo cáo "xanh" mà không bảo vệ gì. Mỗi test có Assert kiểm kết quả; khung chưa xong dùng `Assert.Skip`.

### B. Phụ thuộc giờ thật, dữ liệu ngẫu nhiên, thứ tự chạy (buổi 50)

`DateTime.UtcNow`, dữ liệu dùng chung giữa test (field `static`, DB chung) → test lúc pass lúc fail ("flaky"). `TimeProvider` + `FakeTimeProvider`; mỗi test tự dựng dữ liệu (constructor).

### C. `Assert.Throws` với kiểu cha / không kiểm thông báo (buổi 50)

`Throws<Exception>` fail vì cần đúng kiểu; chỉ kiểm "có ném" thì sai lỗi khác vẫn pass → `Throws<DomainException>` + kiểm `Message` (vd. `"Only 1 tickets left"`).

### D. Test async sai (buổi 50)

`async void`, quên `await` `ThrowsAsync` → v3 chặn bằng analyzer (error). Không bỏ qua cảnh báo `xUnit1051` (truyền `TestContext.Current.CancellationToken`).

### E. Tưởng unit test bắt được mọi lỗi (buổi 50)

Fake không có transaction / `xmin` / SQL thật → bán quá khi đồng thời, sai cấu hình EF, sai migration đều lọt. Unit test cho logic; integration test (#52) cho phần ghép với hạ tầng.

### F. `dotnet test` trên .NET 10 không chạy (buổi 50)

Thiếu `global.json` (Microsoft.Testing.Platform) → lỗi VSTest; tự tạo project thiếu `<Using Include="Xunit" />` → `'Fact' could not be found`. Dùng `dotnet new xunit` hoặc chép cấu hình từ project mẫu.

### G. Quên cấu hình, test vẫn pass (buổi 51)

Substitute chưa cấu hình trả mặc định (`null`, `0`, enum đầu tiên) → test có thể pass vì mặc định trùng giá trị mong đợi (`PaymentOutcome.Succeeded`). Stub giá trị **khác mặc định**, hoặc kiểm thêm `Received`.

### H. Tham số không khớp → stub "không chạy" (buổi 51)

Stub với giá trị cụ thể (token, số tiền, id) mà lời gọi thật khác một chút → trả mặc định, lỗi lại hiện ở chỗ khác (`null` → "không có đơn"). Tham số không quan trọng dùng `Arg.Any<T>()`; `decimal` / id quan trọng thì so đúng giá trị khi **kiểm** (`Received`).

### I. Mock thứ không chặn được (buổi 51)

Extension method (`ILogger.LogXxx`), method `static`, member không `virtual` của class → NSubstitute không chặn, cấu hình / kiểm "không ăn" (`NS1001`). Mock **interface**; log dùng `FakeLogger`; bật `NSubstitute.Analyzers.CSharp`.

### J. `Received()` không kèm lời gọi (buổi 51)

`_store.Received(1);` đứng một mình không kiểm gì (`NS5000`) — phải gọi member ngay sau: `_store.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>())`.

### K. Mock quá tay (over-mocking / over-specification) (buổi 51)

Mock cả entity, kiểm mọi lời gọi đọc (`GetOrderAsync` 1 lần, `GetInventoriesAsync` với đúng list) → test chép lại code, đổi cài đặt là vỡ dù hành vi đúng. Kiểm **kết quả + tác dụng ra ngoài** (trừ tiền, lưu, log Critical); entity dùng thật; "don't mock what you don't own" — đừng mock `DbContext` / `HttpClient`, bọc sau interface của mình.

### L. Mock pass, chương trình thật vẫn sai (buổi 51)

Mock đúng **bằng** những gì mình cấu hình: stub `PayAsync` trả `Failed` không có nghĩa `PaymentService` thật trả `Failed` khi cổng 402, cũng không chạy handler. Unit test cho logic từng class; integration test (#52) cho chuỗi thật.

### M. Test chạy trên database thật / database dùng chung (buổi 52)

Quên ghi đè connection string → test ghi vào DB dev (hoặc production nếu chạy nhầm cấu hình). Ghi đè bằng `UseSetting` + chốt kiểm connection string trước khi migrate; tốt nhất DB dùng xong bỏ (Testcontainers).

### N. Thay hạ tầng bằng thứ "giống giống" (buổi 52)

EF InMemory / SQLite thay PostgreSQL → không `xmin`, không kiểu cột, không ràng buộc, SQL khác → test xanh mà production lỗi. Chỉ thay thứ **không cần kiểm** (auth bên ngoài, cache); DB dùng đúng loại + phiên bản.

### O. Test phụ thuộc nhau qua dữ liệu chung (buổi 52)

Test A tạo sự kiện, test B đếm "có 1 sự kiện" → chạy riêng pass, chạy chung fail (hoặc theo thứ tự). Mỗi test tạo dữ liệu **riêng** (id / người dùng mới) và chỉ kiểm dữ liệu của mình, hoặc reset DB giữa các test (Respawn).

### P. Mỗi class một factory (buổi 52)

Chậm (mỗi class một container + một app) và với Serilog bootstrap logger thì **lỗi** "The logger is already frozen" (mục 3.C đoán 4). Dùng collection fixture; muốn factory riêng thì bỏ `CreateBootstrapLogger` hoặc cấu hình Serilog không static.

### Q. Chỉ kiểm status code (buổi 52)

`201` nhưng body sai / không lưu gì vẫn pass. Kiểm thêm body (`ReadFromJsonAsync<T>`), header (`Location`), và tác dụng thật (GET lại, đọc DB khi cần).

### R. Quên Docker / chạy test integration ở mọi nơi (buổi 52)

Docker tắt → Testcontainers báo lỗi ngay ở `StartAsync`, cả collection fail. `dotnet test` ở gốc giờ cần Docker; chỉ chạy unit test thì `dotnet test tests/TicketHub.Booking.Tests`.

### S. Đuổi con số coverage (buổi 53)

Viết test chỉ để "chạy qua dòng" (gọi mà không Assert, test getter / DTO / cấu hình) → con số đẹp, không bảo vệ gì. Ưu tiên logic nghiệp vụ + luồng chính; phần ghép hạ tầng để mức thấp là chấp nhận được.

### T. Coverage cao = test tốt (buổi 53)

Coverage không thấy Assert sai (`Quantity` thay vì `Reserved`). Thỉnh thoảng cố ý làm hỏng code để thử test (mutation testing).

### U. Bản giả dùng chung có trạng thái chung (buổi 53)

Một app cho mọi test → bản giả singleton với "chế độ" toàn cục làm test phụ thuộc thứ tự. Cấu hình theo khóa riêng của từng test (id đơn, người dùng).

### V. Kiểm số lượng trên dữ liệu dùng chung (buổi 53)

`== 1`, "danh sách có 3 phần tử", "job nhả 1 đơn" → đúng khi chạy riêng, sai khi chạy chung. Lọc theo dữ liệu của mình (từ khóa riêng `?q=`, id vừa tạo) rồi mới đếm.

---

## 5. Câu hỏi tự vấn kiểm tra (Self-Check Q&A)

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

**Câu hỏi 7 (buổi 52): `WebApplicationFactory` làm gì? Integration test bắt được loại lỗi nào mà unit test #50–51 không bắt được — kể ví dụ trên TicketHub?**

- **Trả lời**:
  - **`WebApplicationFactory<Program>`**: chạy `Program.cs` thật (mọi đăng ký DI, middleware, endpoint) nhưng thay Kestrel bằng **TestServer** trong bộ nhớ — **không mở cổng, không đi qua mạng**. Môi trường mặc định **Development**. `CreateClient()` → `HttpClient` gửi request thẳng vào pipeline: middleware → xác thực / phân quyền → endpoint filter → handler → EF → database. `ConfigureWebHost` cho ghi đè cấu hình (`UseSetting`) và thay service (`ConfigureTestServices`).
  - **Bắt được lỗi ở chỗ ghép** — mỗi phần đúng riêng nhưng ghép sai: route / HTTP method, xác thực + policy, filter, JSON (tên field, camelCase), mapping EF / SQL / migration, ràng buộc và concurrency của DB, thứ tự khởi động.
  - **Ví dụ trên TicketHub (gặp ngay trong buổi này)**:
    - Sai route / method → **405**: `POST /api/events` (chỉ có GET), `PUT /api/organizer/events` (thiếu `{id}`), `/api/events/{id}/orders` (không tồn tại) — unit test gọi thẳng `BookingService` không bao giờ thấy.
    - Phân quyền: không đăng nhập → **401**, đăng nhập nhưng không phải ban tổ chức → **403** (policy `organizer` đọc bảng `events.organizers` thật).
    - `ValidationFilter`: body sai → **400**, key `"title"` camelCase + `errorCodes` (bug #44 không quay lại được).
    - **`xmin` chống bán quá**: 10 người tranh 1 vé → 1 × `201`, 9 × `409`, `Reserved = 1` — `FakeBookingStore` không có `xmin` nên không thể kiểm.
    - Thứ tự khởi động: job nền chạy trước migration → `42P01 relation "booking.orders" does not exist`.
  - *Nhận xét:* đúng cơ chế (`Program` thật, TestServer thay Kestrel, Development, `CreateClient` đi thẳng vào pipeline). Sửa: TestServer **không** đi qua mạng — integration test không bắt lỗi mạng. Thiếu ví dụ cụ thể trên TicketHub; chính 3 lỗi 405 và lỗi `Quantity`/`Reserved` trong buổi là ví dụ tốt.

**Câu hỏi 8 (buổi 52): Vì sao dùng Testcontainers thay vì EF InMemory / SQLite hay database `tickethub` trên máy? Đổi lại phải chịu gì?**

- **Trả lời**:
  - **EF InMemory / SQLite**: nhanh, không cần Docker, nhưng **không phải PostgreSQL** → không có `xmin` (test 10 người tranh 1 vé sẽ không ra `409`, bán quá cũng không lộ), không `numeric(12,2)`, SQL / ràng buộc / transaction khác (InMemory không có transaction, không kiểm khóa ngoại) → test xanh mà production lỗi. Migration của Npgsql cũng không chạy được trên chúng.
  - **DB `tickethub` trên máy dev**: có sẵn, nhưng test **ghi bẩn dữ liệu thật** (đơn, sự kiện rác), kết quả phụ thuộc trạng thái DB lúc chạy (dữ liệu cũ, migration đã chạy chưa), máy khác / CI không có DB đó; xóa dữ liệu sau test thì dễ xóa nhầm.
  - **Testcontainers**: PostgreSQL **đúng image production** (`postgres:18-alpine`), **mỗi lần chạy một DB trắng** (cổng ngẫu nhiên, chạy migration từ đầu → kiểm luôn migration), xong thì xóa (Ryuk dọn kể cả khi tiến trình test chết), CI có Docker là chạy được, không đụng DB `tickethub`.
  - **Đổi lại**: cần **Docker** đang chạy (tắt → `DockerUnavailableException`, cả collection fail — đã gặp); **chậm hơn** unit test: lần đầu ≈ 25 giây (tải image, khởi động, migration), sau ≈ 10 giây cho 7 test so với ≈ 1 giây cho 14 unit test → chạy ít thường xuyên hơn, số lượng ít hơn (kim tự tháp test).
  - *Nhận xét:* đúng ưu điểm chính (đúng phiên bản PostgreSQL production) và cái giá (cần Docker, chậm). Thiếu: vì sao **không** dùng InMemory / SQLite (không `xmin`, SQL / ràng buộc khác → lọt lỗi thật) và DB dev (bẩn dữ liệu thật, phụ thuộc trạng thái, CI không có); thêm ý mỗi lần một DB trắng + kiểm luôn migration. "Chậm" không chỉ lần đầu — mỗi lần chạy đều tốn ~10 giây khởi động container.

**Câu hỏi 9 (buổi 52): Trong test thay những gì của app (`ConfigureTestServices`), giữ thật những gì, vì sao? Làm sao để các test dùng chung một database mà vẫn độc lập?**

- **Trả lời**:
  - **Thay** (thứ nằm ngoài app hoặc không phải đối tượng cần kiểm):
    - JWT của Identity → `TestAuthHandler` (header `X-Test-User`): không chạy Identity, không cần token thật, đóng vai ai cũng được.
    - Redis (`IDistributedCache`, SignalR backplane) → bộ nhớ / `DefaultHubLifetimeManager`: test chỉ có một instance, không cần container Redis.
    - Job nền `ExpiredOrderReleaseJob` → gỡ: chạy trước migration gây lỗi, và chạy ngầm làm kết quả khó đoán.
    - PostgreSQL **không bị thay bằng bản giả** — vẫn là PostgreSQL thật, chỉ **đổi chỗ** (connection string → container, `UseSetting`).
  - **Giữ thật** (chính là thứ cần kiểm): route + HTTP method, middleware, **policy phân quyền** (`organizer` đọc bảng thật), `ValidationFilter`, JSON, service, EF + migration, PostgreSQL + `xmin`. Thay càng nhiều thì test càng giống unit test và càng ít bắt được lỗi ghép.
  - **Dùng chung DB mà vẫn độc lập**:
    - Một factory + một container cho mọi class (**collection fixture**) — test trong collection chạy tuần tự.
    - Mỗi test **tự tạo dữ liệu riêng**: người dùng mới (`Scenarios.NewUser` → sub có Guid), sự kiện / hạng vé mới (`CreateOnSaleTicketTypeAsync`) — không dùng sub cố định như `"customer"`.
    - Chỉ **kiểm dữ liệu của mình** (theo id vừa tạo), không đếm "cả bảng có N dòng" → test khác thêm dữ liệu không ảnh hưởng, chạy thứ tự nào cũng được.
    - Cách khác: xóa sạch DB giữa các test (thư viện **Respawn**) — chắc hơn nhưng chậm hơn và không chạy song song được.
  - *Nhận xét:* đúng các thứ bị thay (JWT, Redis, job nền) và lý do của JWT / Redis. Sửa: PostgreSQL **không** bị thay bằng đồ giả — vẫn thật, chỉ trỏ sang container. Thiếu: những gì **giữ thật** và vì sao, và vế "dùng chung DB mà vẫn độc lập" (dữ liệu riêng mỗi test, chỉ kiểm dữ liệu của mình, Respawn).

**Câu hỏi 10 (buổi 53): Line coverage và branch coverage khác nhau thế nào? Coverage 78% của TicketHub nói lên điều gì và KHÔNG nói lên điều gì?**

- **Trả lời** *(Claude trả lời theo yêu cầu)*:
  - **Line coverage**: % dòng được chạy ít nhất một lần. **Branch coverage**: % nhánh được đi qua — mỗi `if` có hai nhánh đúng / sai, `switch` mỗi `case`, `??` / `?.` hai nhánh. Một dòng `if (a && b)` chạy rồi là đủ line, nhưng branch đòi cả trường hợp `a` sai, `b` sai → chặt hơn, lộ nhánh lỗi chưa test (vd. `PaymentService`: 5xx → Unknown và 4xx → Failed là hai nhánh của cùng một `if`).
  - **78% nói lên**: gần 4/5 dòng code đã được **chạy** bởi ít nhất một test; phần **chưa** chạy chắc chắn chưa được kiểm (rủi ro biết trước — ở TicketHub là cổng HTTP thật, vòng lặp job, OpenAPI, hub). Theo dõi theo thời gian: con số tụt khi thêm code mà không thêm test.
  - **78% KHÔNG nói lên**: test có **kiểm đúng** không (Assert sai `Quantity` thay vì `Reserved` vẫn tính là phủ); nhánh nào chưa đi (line ≠ branch); lỗi ở chỗ không có trong code (thiếu validation, thiếu trường hợp nghiệp vụ); hành vi khi chạy thật (nhiều instance, mạng, tải). Muốn biết chất lượng test: cố ý làm hỏng code (mutation testing) — đổi `>= 500` → `>= 503` thì test 502 đỏ.

**Câu hỏi 11 (buổi 53): Vì sao không cố đạt 100%? Phần nào của TicketHub chấp nhận để coverage thấp, phần nào phải cao?**

- **Trả lời** *(Claude trả lời theo yêu cầu)*:
  - **Không đuổi 100%**: 20% cuối thường là code ghép hạ tầng — test đắt (cần cổng thật, timer, trình duyệt), dễ vỡ, ít khi chứa logic sai; đuổi con số dẫn tới test "chạy qua dòng" không Assert → con số đẹp mà không bảo vệ gì. Thời gian đó nên dành cho test trường hợp nghiệp vụ khó (bán quá, thanh toán không rõ kết quả).
  - **Chấp nhận thấp**: `HttpPaymentGateway` (đã thay bằng bản giả; kiểm thủ công với FakeGateway ở #41), vòng lặp `ExpiredOrderReleaseJob` (chỉ là timer — logic một lượt nằm ở `ExpiredOrderReleaser`, đã phủ), `OpenApiExtensions`, `EventsHub` / SignalR, `DevEndpoints` (chỉ Development), `Program.cs` phần cấu hình.
  - **Phải cao**: Domain (`Order`, `TicketInventory`, `Event` — luật nghiệp vụ), Application / Service (`BookingService`, `OrganizerEventService`, `PaymentService`, handler thanh toán — tiền và vé), validator, endpoint chính + phân quyền (401 / 403 / 404 IDOR), concurrency (`xmin`). Sai ở đây là mất tiền / bán quá / lộ dữ liệu.

**Câu hỏi 12 (buổi 53): `FakePaymentGateway` thay ở đâu trong chuỗi thanh toán, giữ thật những gì? Vì sao cấu hình theo từng đơn chứ không một chế độ chung?**

- **Trả lời** *(Claude trả lời theo yêu cầu)*:
  - **Thay đúng một chỗ**: `IPaymentGateway` — lời gọi HTTP ra **hệ thống bên ngoài** (cổng thanh toán, FakeGateway 5118). Đăng ký lại trong `ConfigureTestServices` (`RemoveAll<IPaymentGateway>` + singleton `FakePaymentGateway`).
  - **Giữ thật toàn bộ phần còn lại của chuỗi**: endpoint `/pay` + phân quyền → `BookingService.PayAsync` (kiểm chủ đơn, hết hạn, đã trả) → `PaymentService` (key `order-{id}`, tra payment cũ, phân loại 4xx / 5xx / timeout, lưu bảng `payment.payments` với UNIQUE) → event trong process → `PaymentSucceededHandler` / `PaymentFailedHandler` → đơn + tồn kho trên PostgreSQL. Nhờ vậy test thấy được điều unit test #51 (mock `IPaymentModule`) không thấy: trả xong đơn thật sự Confirmed, `Sold` tăng, 402 thì vé được nhả, 502 thì vé vẫn giữ.
  - **Theo từng đơn, không một chế độ chung**: mọi test dùng **chung một app** → bản giả là singleton. Một property chung (`Mode = Decline`) do test A đặt sẽ còn nguyên khi test B chạy → B nhận kết quả sai, pass / fail tùy thứ tự chạy (và hỏng hẳn nếu sau này chạy song song). Cấu hình theo idempotency key `order-{id}` — khóa chỉ test đó biết — thì mỗi test tự quyết kết quả cho đơn của mình, mặc định thành công; đếm số lần gọi (`CallsFor`) cũng theo đơn → kiểm được "trả hai lần, cổng bị gọi một lần".

---

## 6. Các buổi trong mục

- [x] **Buổi 50:** xUnit: unit test đầu tiên cho Service layer *(mục 2.A–E, 3.A, 4.A–F · làm trên TicketHub)*
- [x] **Buổi 51:** Moq hoặc NSubstitute: mock Repository khi test *(mục 2.F–I, 3.B, 4.G–L · làm trên TicketHub)*
- [x] **Buổi 52:** WebApplicationFactory: integration test cho endpoint *(mục 2.J–N, 3.C, 4.M–R · làm trên TicketHub)*
- [x] **Buổi 53:** PROJECT: viết test cho toàn bộ endpoint chính, nâng độ bao phủ *(mục 2.O–Q, 3.D, 4.S–V · làm trên TicketHub)*
