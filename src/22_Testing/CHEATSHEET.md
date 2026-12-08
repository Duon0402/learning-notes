# Testing — xUnit, mock, integration test — Sổ tay tra cứu (Mục 22)

> Ôn nhanh: lý thuyết ngắn, cú pháp, ví dụ, sơ đồ. Bài học chi tiết và thực hành: [README.md](README.md). Code thật: repo `D:\MyData\MyProjects\TicketHub` (`tests/TicketHub.Booking.Tests`, `tests/TicketHub.Api.Tests`).
>
> Phiên bản: .NET 10, `xunit.v3` 4.0.2, `NSubstitute` 6.2.0, `Microsoft.AspNetCore.Mvc.Testing` 10.0.15, `Testcontainers.PostgreSql` 4.17.0, `Microsoft.Testing.Extensions.CodeCoverage` 18.12.0.

## Mục lục

- [1. Các loại test](#1-các-loại-test)
- [2. xUnit v3 trên .NET 10](#2-xunit-v3-trên-net-10)
- [3. Viết một test tốt](#3-viết-một-test-tốt)
- [4. Bản giả (test double)](#4-bản-giả-test-double)
- [5. NSubstitute](#5-nsubstitute)
- [6. Kiểm trạng thái hay kiểm tương tác](#6-kiểm-trạng-thái-hay-kiểm-tương-tác)
- [7. Integration test: WebApplicationFactory](#7-integration-test-webapplicationfactory)
- [8. Database thật: Testcontainers](#8-database-thật-testcontainers)
- [9. Thay hạ tầng: ConfigureTestServices](#9-thay-hạ-tầng-configuretestservices)
- [10. Dùng chung app, test vẫn độc lập](#10-dùng-chung-app-test-vẫn-độc-lập)
- [11. Code coverage](#11-code-coverage)
- [12. Bẫy hay gặp](#12-bẫy-hay-gặp)
- [13. Câu hỏi phỏng vấn hay gặp](#13-câu-hỏi-phỏng-vấn-hay-gặp)

---

## 1. Các loại test

| | Unit | Integration | End-to-end |
|---|---|---|---|
| Kiểm | Một class / method, logic | Nhiều phần ghép + hạ tầng thật (DB, pipeline HTTP) | Cả hệ thống qua UI / nhiều service |
| Phụ thuộc | Bản giả | Thật (chỉ thay thứ bên ngoài) | Thật hết |
| Tốc độ | Mili giây | Giây | Phút |
| Bắt được | Sai logic nghiệp vụ | Sai route, auth, filter, JSON, SQL, migration, concurrency | Sai luồng người dùng |
| Số lượng | Nhiều nhất | Vừa | Ít |

```mermaid
flowchart TD
    E2E["End-to-end: ít, chậm, dễ vỡ"] --> INT["Integration: vừa, giây, chỗ ghép + hạ tầng"]
    INT --> UNIT["Unit: nhiều, mili giây, logic"]
```

TicketHub: unit cho Domain (`Order`, `TicketInventory`) + Application (`BookingService`, handler thanh toán); integration cho endpoint, phân quyền, `ValidationFilter`, EF + `xmin`.

## 2. xUnit v3 trên .NET 10

```xml
<!-- tests/X.Tests/X.Tests.csproj -->
<PropertyGroup>
  <TargetFramework>net10.0</TargetFramework>
  <OutputType>Exe</OutputType>   <!-- xUnit v3: project test là chương trình chạy được -->
</PropertyGroup>
<ItemGroup>
  <PackageReference Include="xunit.v3" Version="4.0.2" />
  <PackageReference Include="xunit.runner.visualstudio" Version="4.0.1" />
  <PackageReference Include="Microsoft.NET.Test.Sdk" Version="18.11.0" />
</ItemGroup>
<ItemGroup>
  <Using Include="Xunit" />      <!-- thiếu → 'Fact' could not be found -->
</ItemGroup>
```

```json
// global.json ở gốc solution — thiếu thì .NET 10 SDK báo "Testing with VSTest target is no longer supported"
{ "test": { "runner": "Microsoft.Testing.Platform" } }
```

```bash
dotnet test                                                    # cả solution
dotnet test tests/TicketHub.Booking.Tests                      # một project (unit — không cần Docker)
dotnet test -- --filter-class "*PaymentEndpointsTests"         # sau "--" là tham số của Microsoft.Testing.Platform
dotnet test -- --filter-method "*Hold_tickets*"
```

## 3. Viết một test tốt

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

| Cú pháp | Ghi chú |
|---|---|
| `Assert.Equal(expected, actual)` | Thứ tự: mong đợi trước |
| `Assert.Single(list)` / `Assert.Single(list, x => ...)` | Trả về phần tử duy nhất |
| `Assert.Throws<T>` / `ThrowsAsync<T>` | Đúng **kiểu** T (lớp con → fail); `ThrowsAny<T>` nhận lớp con |
| `Assert.Skip("TODO")` | Test chưa xong hiện **skipped**, không "pass giả" |
| `TestContext.Current.CancellationToken` | Truyền vào mọi lời gọi async (analyzer xUnit1051) |
| `IAsyncLifetime` | `InitializeAsync` / `DisposeAsync` cho chuẩn bị bất đồng bộ |

Analyzer xUnit v3 chặn lúc build: `async void` (xUnit1049), quên `await Assert.ThrowsAsync` (xUnit2021).

## 4. Bản giả (test double)

| Loại | Là gì | TicketHub |
|---|---|---|
| Dummy | Truyền cho đủ tham số | `FakePaymentModule` trong test giữ vé |
| Stub | Trả giá trị cấu hình sẵn | `FakeEventsModule` |
| Fake | Cài đặt đơn giản chạy được thật | `FakeBookingStore` (Dictionary thay DB), `FakeTimeProvider`, `FakeLogger` |
| Spy | Ghi lại đã được gọi thế nào | `SaveChangesCount`, `FakePaymentGateway.CallsFor` |
| Mock | Thư viện tạo, cấu hình + kiểm lời gọi | NSubstitute |

```csharp
var time = new FakeTimeProvider(new DateTimeOffset(2027, 1, 10, 3, 0, 0, TimeSpan.Zero));
time.Advance(TimeSpan.FromHours(2));   // tua đồng hồ — chỉ tiến, không lùi
```

Code dùng `TimeProvider` (không `DateTime.UtcNow`) mới test được "đã hết hạn", "đã diễn ra".

Fake **không có** transaction, `xmin`, SQL thật → không bắt được bán quá khi đồng thời — việc của integration test.

## 5. NSubstitute

```csharp
var payments = Substitute.For<IPaymentModule>();

payments.PayAsync(orderId, Arg.Any<decimal>(), Arg.Any<CancellationToken>())
    .Returns(PaymentOutcome.Failed);                         // Task<T> tự bọc

await payments.Received(1).PayAsync(orderId, 1_000_000, Arg.Any<CancellationToken>());
await payments.DidNotReceive().PayAsync(Arg.Any<Guid>(), Arg.Any<decimal>(), Arg.Any<CancellationToken>());
```

| NSubstitute | Moq |
|---|---|
| `Substitute.For<IX>()` | `new Mock<IX>()` … `mock.Object` |
| `x.M(Arg.Any<int>()).Returns(v)` | `mock.Setup(x => x.M(It.IsAny<int>())).ReturnsAsync(v)` |
| `x.Received(1).M(...)` | `mock.Verify(x => x.M(...), Times.Once)` |
| `Arg.Is<T>(v => ...)` | `It.Is<T>(v => ...)` |

- **Chưa cấu hình** → giá trị mặc định: class `null`, số / enum `0` (`PaymentOutcome.Succeeded`!), `string` `""`, interface → substitute lồng.
- Chỉ chặn được **interface** và member **`virtual`**; extension / `static` → không (`NS1001`). Bật `NSubstitute.Analyzers.CSharp`.
- Moq 4.20.0 (8/2023) từng nhúng SponsorLink (đọc email git lúc build) → nhiều team chuyển NSubstitute.

## 6. Kiểm trạng thái hay kiểm tương tác

```mermaid
flowchart TD
    Q{"Có kết quả / trạng thái để nhìn?"} -->|Có| S["Kiểm trạng thái: kết quả trả về, order.Status, inventory.Sold"]
    Q -->|Không - lời gọi chính là kết quả| I["Kiểm tương tác: Received / DidNotReceive (trừ tiền, lưu, gửi mail)"]
```

- Ưu tiên **trạng thái**; tương tác cho tác dụng ra ngoài — nhất là **không được gọi** (đơn hết hạn không trừ tiền).
- Không kiểm lời gọi đọc (`GetOrderAsync` 1 lần), không mock entity → tránh test vỡ khi đổi cài đặt (over-specification).

**Log**: `LogCritical(...)` là extension method → mock không kiểm được. Dùng `FakeLogger<T>` (`Microsoft.Extensions.Diagnostics.Testing`):

```csharp
var logger = new FakeLogger<PaymentSucceededHandler>();
// ... chạy handler ...
var log = Assert.Single(logger.Collector.GetSnapshot());
Assert.Equal(LogLevel.Critical, log.Level);
Assert.Contains("needs refund", log.Message);
```

## 7. Integration test: WebApplicationFactory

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

```csharp
public class TicketHubApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:TicketHub", _postgres.GetConnectionString());
        builder.ConfigureTestServices(services => { /* thay service — chạy SAU Program.cs */ });
    }
}
```

- Chạy `Program.cs` thật, Kestrel → **TestServer** (trong bộ nhớ, không mạng). Môi trường mặc định **Development**.
- .NET 10 tự sinh `public partial class Program` cho top-level statements.
- Kiểm: status code **+** body (`ReadFromJsonAsync<T>`, `JsonDocument` cho Problem Details) **+** header (`Location`) **+** tác dụng thật (GET lại / đọc DB).

```csharp
using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
Assert.True(body.RootElement.GetProperty("errors").TryGetProperty("title", out _));
```

## 8. Database thật: Testcontainers

| Cách | Vấn đề |
|---|---|
| EF InMemory / SQLite | Không phải PostgreSQL: không `xmin`, SQL / kiểu cột / ràng buộc khác → test xanh, production lỗi |
| DB dev `tickethub` | Ghi bẩn dữ liệu thật, phụ thuộc trạng thái máy, CI không có |
| **Testcontainers** | Đúng image production, mỗi lần một DB trắng, chạy migration từ đầu; **cần Docker**, chậm hơn |

```csharp
private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();

public async ValueTask InitializeAsync()
{
    await _postgres.StartAsync();
    using var scope = Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<EventsDbContext>();
    if (db.Database.GetConnectionString() != _postgres.GetConnectionString())
        throw new InvalidOperationException("Not the test database");   // chốt an toàn
    await db.Database.MigrateAsync();                                  // + Booking, Payment
}
```

Container **Ryuk** xóa container kể cả khi tiến trình test chết. Docker tắt → `DockerUnavailableException`.

## 9. Thay hạ tầng: ConfigureTestServices

| Thật | Trong test | Vì sao |
|---|---|---|
| JWT của Identity | `TestAuthHandler`: header `X-Test-User` → đăng nhập, scope `tickethub.api` | Không chạy Identity; đóng vai ai cũng được |
| Redis cache + SignalR backplane | `AddDistributedMemoryCache`, `DefaultHubLifetimeManager<>` | Một instance |
| Job nền nhả vé | Gỡ khỏi hosted service | Chạy trước migration → `42P01 relation does not exist` |
| Cổng thanh toán HTTP | `FakePaymentGateway` (singleton, cấu hình **theo đơn**) | Hệ thống bên ngoài |
| PostgreSQL | **Giữ thật** — chỉ đổi connection string | Cần kiểm SQL, `xmin` |

```csharp
services.AddAuthentication(TestAuthHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, null);
services.RemoveAll<IPaymentGateway>();
services.AddSingleton<FakePaymentGateway>();
services.AddSingleton<IPaymentGateway>(sp => sp.GetRequiredService<FakePaymentGateway>());
```

Giữ thật: route + method, middleware, policy phân quyền, `ValidationFilter`, service, EF, migration. Không header → 401; có header nhưng không là ban tổ chức → 403.

## 10. Dùng chung app, test vẫn độc lập

```csharp
[CollectionDefinition(Name)]
public class ApiCollection : ICollectionFixture<TicketHubApiFactory> { public const string Name = "api"; }

[Collection(ApiCollection.Name)]                       // mọi class: CHUNG một factory, chạy tuần tự
public class OrdersEndpointsTests(TicketHubApiFactory factory) { }
```

- Một factory = một app + một container. Mỗi class một factory (`IClassFixture`) → chậm và với Serilog bootstrap logger: `The logger is already frozen` → `The entry point exited without ever building an IHost`.
- Mỗi test tự tạo dữ liệu **mới**: `Scenarios.NewUser("customer")` (sub có Guid), sự kiện mới, từ khóa riêng `?q=<guid>`.
- Chỉ kiểm dữ liệu **của mình** — không đếm cả bảng, không `== 1` cho thứ cả DB dùng chung.
- Bản giả singleton cấu hình **theo khóa riêng** (idempotency key `order-{id}`), không "chế độ" chung.
- Chuẩn bị dữ liệu qua API; đọc thẳng DB khi API không cho xem: `factory.Services.CreateScope()` → `BookingDbContext`.

**10 người tranh 1 vé** (đã thử): một `201`, chín `409` (`xmin` → `DbUpdateConcurrencyException`), `Reserved = 1`.

## 11. Code coverage

```bash
# Package Microsoft.Testing.Extensions.CodeCoverage trong MỖI project test
dotnet test --coverage --coverage-output-format cobertura --results-directory ./coverage
reportgenerator -reports:coverage/*.xml -targetdir:coverage/html    # dotnet-reportgenerator-globaltool
```

- **Line**: % dòng đã chạy. **Branch**: % nhánh (`if` đúng / sai, `switch`) — chặt hơn.
- Gộp báo cáo các project test; bỏ migration, `obj/`.
- TicketHub: 61,9% → **78,5%** (44 test); tầng Service: Booking.Application 88,9%, Events.Application 95,1%.
- Coverage = dòng **đã chạy**, không phải **đã kiểm đúng**. Thử chất lượng: cố ý làm hỏng code (`>= 500` → `>= 503`) → test phải đỏ (mutation testing, Stryker.NET).
- Không đuổi 100%: phần ghép hạ tầng (OpenAPI, hub, vòng lặp job, HttpClient tới cổng thật) để thấp; logic nghiệp vụ + endpoint chính phải cao.

## 12. Bẫy hay gặp

| Bẫy | Hậu quả | Cách đúng |
|---|---|---|
| Test không Assert / Assert sai chỗ (`Quantity` thay vì `Reserved`) | Xanh mà không bảo vệ gì | Assert đúng tác dụng; thử làm hỏng code |
| Hai Act trong một test | Không biết hành động nào sai | Một Act, phần trước là Arrange |
| Quên xóa `Assert.Skip` | Test không bao giờ chạy | Kiểm `skipped` trong kết quả |
| `DateTime.UtcNow`, dữ liệu dùng chung | Lúc pass lúc fail | `TimeProvider`, dữ liệu riêng mỗi test |
| Mock chưa cấu hình trả mặc định | Pass nhờ `Succeeded = 0` | Stub giá trị khác mặc định |
| Stub với token cụ thể | Không khớp → `null` → lỗi chỗ khác | `Arg.Any<CancellationToken>()` |
| Mock `ILogger` | Fail + `NS1001` / `NS5000` | `FakeLogger` |
| Sai route / method (`PUT` thay `POST`) | 405 | Đọc `*Endpoints.cs`; integration test bắt được |
| Sub cố định `"customer"` | Phụ thuộc test khác | `Scenarios.NewUser(...)` |
| Quên ghi đè connection string | Chạy trên DB thật | `UseSetting` + chốt kiểm trước migrate |
| EF InMemory thay PostgreSQL | Lọt lỗi `xmin`, SQL | Testcontainers |
| Đuổi coverage 100% | Test rác | Phủ logic + luồng chính |

## 13. Câu hỏi phỏng vấn hay gặp

**Câu 1: Unit test, integration test, end-to-end test khác nhau thế nào?**
- Unit: một class / method, phụ thuộc là bản giả, chạy mili giây, bắt sai logic.
- Integration: nhiều phần ghép + hạ tầng thật (DB, pipeline HTTP), chạy giây, bắt sai route, auth, SQL, migration.
- E2E: cả hệ thống, chậm, dễ vỡ → ít nhất. Hình kim tự tháp: unit nhiều nhất. → xem [mục 1](#1-các-loại-test)

**Câu 2: Mock, stub, fake khác nhau thế nào?**
- Stub: trả giá trị cấu hình sẵn. Fake: cài đặt đơn giản chạy được thật (Dictionary thay DB).
- Spy: ghi lại đã được gọi thế nào. Mock: thư viện tạo, vừa cấu hình vừa kiểm lời gọi.
- Trong TicketHub: `FakeBookingStore` là fake, `FakeEventsModule` là stub, NSubstitute là mock. → xem [mục 4](#4-bản-giả-test-double)

**Câu 3: Một test tốt trông thế nào?**
- Cấu trúc Arrange – Act – Assert, đúng **một** Act.
- Tên nói rõ hành động + điều kiện + kết quả: `Hold_when_event_is_not_on_sale_throws_and_saves_nothing`.
- Độc lập, lặp lại được (không `DateTime.UtcNow`, không dữ liệu dùng chung), assert đúng tác dụng. → xem [mục 3](#3-viết-một-test-tốt)

**Câu 4: `[Fact]` và `[Theory]` khác nhau thế nào?**
`[Fact]` là một test không tham số. `[Theory]` + `[InlineData]` chạy cùng code với nhiều bộ dữ liệu, mỗi bộ là một test riêng → hợp kiểm giá trị biên (0, 5). → xem [mục 3](#3-viết-một-test-tốt)

**Câu 5: Code dùng `DateTime.UtcNow` thì test "đơn đã hết hạn" thế nào?**
Không test ổn định được vì giờ thật thay đổi. Inject `TimeProvider`, trong test dùng `FakeTimeProvider` và `Advance(...)` để tua đồng hồ. → xem [mục 4](#4-bản-giả-test-double)

**Câu 6: Khi nào kiểm trạng thái, khi nào kiểm tương tác (`Received`)?**
- Ưu tiên trạng thái: kết quả trả về, `order.Status`, `inventory.Sold`.
- Kiểm tương tác khi chính lời gọi là kết quả và đi ra ngoài: trừ tiền, gửi mail — nhất là "**không** được gọi" (`DidNotReceive`).
- Không verify lời gọi đọc → test vỡ mỗi khi đổi cài đặt (over-specification). → xem [mục 6](#6-kiểm-trạng-thái-hay-kiểm-tương-tác)

**Câu 7: Mock được những gì? Vì sao không mock `ILogger.LogError` được?**
NSubstitute / Moq chỉ chặn được interface và member `virtual`. `LogError`, `LogCritical` là extension method (static) → mock không thấy. Dùng `FakeLogger<T>` rồi đọc `Collector.GetSnapshot()`. → xem [mục 6](#6-kiểm-trạng-thái-hay-kiểm-tương-tác)

**Câu 8: Mock chưa cấu hình thì trả gì? Bẫy ở đâu?**
Trả giá trị mặc định: class `null`, số / enum `0`, `string` `""`. Trong TicketHub `PaymentOutcome.Succeeded = 0` → test "thanh toán thất bại" có thể pass nhờ mặc định. Cách đúng: stub giá trị khác mặc định, dùng `Arg.Any<CancellationToken>()`. → xem [mục 5](#5-nsubstitute)

**Câu 9: `WebApplicationFactory` làm gì?**
Chạy `Program.cs` thật nhưng thay Kestrel bằng `TestServer` trong bộ nhớ, cho `HttpClient` gọi vào. Request đi qua middleware, auth, filter, endpoint, service, EF thật. Kiểm status + body + header + tác dụng thật (GET lại / đọc DB). → xem [mục 7](#7-integration-test-webapplicationfactory)

**Câu 10: Vì sao không dùng EF InMemory / SQLite cho integration test?**
Không phải PostgreSQL: khác SQL, kiểu cột, ràng buộc, không có `xmin` → test xanh, production lỗi. Dùng Testcontainers: đúng image production, mỗi lần một DB trắng, chạy migration thật; đổi lại cần Docker và chậm hơn. → xem [mục 8](#8-database-thật-testcontainers)

**Câu 11: Integration test thì thay gì, giữ gì?**
- Thay thứ bên ngoài: JWT của Identity → `TestAuthHandler`, cổng thanh toán → `FakePaymentGateway`, Redis → memory cache, job nền → gỡ.
- Giữ thật: route, middleware, policy, filter, EF, PostgreSQL.
- Dùng `ConfigureTestServices` — chạy **sau** `Program.cs` nên ghi đè được đăng ký thật. → xem [mục 9](#9-thay-hạ-tầng-configuretestservices)

**Câu 12: Test lúc pass lúc fail (flaky) thì bạn tìm nguyên nhân ở đâu?**
- Giờ thật, random, thứ tự chạy.
- Dữ liệu dùng chung giữa test: đếm cả bảng, user cố định `"customer"`.
- Bản giả singleton có "chế độ" chung bị test khác đổi.
- Cách sửa: mỗi test tự tạo dữ liệu mới (`Scenarios.NewUser`), chỉ kiểm dữ liệu của mình, cấu hình bản giả theo khóa riêng. → xem [mục 10](#10-dùng-chung-app-test-vẫn-độc-lập)

**Câu 13: Test xử lý đồng thời (hai người mua vé cuối) thế nào?**
Unit test với fake không bắt được vì không có transaction, `xmin`. Phải integration test với DB thật, bắn song song. Trong TicketHub: 10 người tranh 1 vé → một `201`, chín `409` (`DbUpdateConcurrencyException`), `Reserved = 1`. → xem [mục 10](#10-dùng-chung-app-test-vẫn-độc-lập)

**Câu 14: Coverage bao nhiêu là đủ? Coverage cao có nghĩa test tốt không?**
- Coverage chỉ nói dòng **đã chạy**, không nói **đã kiểm đúng** — test không assert vẫn tăng coverage.
- Branch coverage chặt hơn line coverage.
- Không đuổi 100%: logic nghiệp vụ và endpoint chính phải cao, phần ghép hạ tầng để thấp. TicketHub: 61,9% → 78,5%.
- Kiểm chất lượng test: cố ý làm hỏng code → test phải đỏ (mutation testing, Stryker.NET). → xem [mục 11](#11-code-coverage)
