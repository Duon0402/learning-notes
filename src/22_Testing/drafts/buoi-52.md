# Nháp buổi 52: WebApplicationFactory — integration test cho endpoint

> Kế hoạch TECH: buổi #52 (🔴 Bắt buộc) · Kết quả cần có: **Có 3 integration test cho endpoint chính** (buổi này: 2 mẫu + 5 bạn viết).
>
> Làm **trên TicketHub**: project mới `tests/TicketHub.Api.Tests` — chạy nguyên app (Program.cs) trong bộ nhớ, gọi HTTP thật, database là PostgreSQL thật trong container riêng (**Testcontainers**). Kết quả "đã thử" chạy trên bản nháp TicketHub có lời giải.

---

## 1. Mục tiêu (→ README mục 1)

- Dựng app thật trong test bằng `WebApplicationFactory<Program>`; gọi endpoint bằng `HttpClient`, kiểm status code + JSON.
- Database thật, dùng xong bỏ: **Testcontainers** (PostgreSQL trong Docker), chạy migration của từng module.
- Thay phần không có trong test: JWT của Identity → **TestAuthHandler**; Redis → bộ nhớ (`ConfigureTestServices`).
- Chia sẻ một app + một container cho nhiều class test (**collection fixture**), giữ test độc lập bằng dữ liệu riêng.
- Kiểm thứ unit test (#50–51) không bắt được: auth / phân quyền, `ValidationFilter`, JSON, **xmin chống bán quá trên PostgreSQL**.

---

## 2. Bản chất (→ README mục 2.J–N)

### J. Integration test và `WebApplicationFactory`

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

### K. Database thật cho test: Testcontainers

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

### L. Thay phần hạ tầng không có trong test — `ConfigureTestServices`

| Thật (Program.cs) | Trong test | Vì sao |
|---|---|---|
| JWT do Identity cấp (`Authority` = 7026) | `TestAuthHandler`: header `X-Test-User: <sub>` → đã đăng nhập, có scope `tickethub.api` | Không chạy Identity, không cần token thật; muốn đóng vai ai thì đặt header |
| Redis (`IDistributedCache`, SignalR backplane) | `AddDistributedMemoryCache()`, `DefaultHubLifetimeManager<>` | Một instance, không cần container Redis |
| PostgreSQL `tickethub` | Container Testcontainers | Như mục K |
| Job nền `ExpiredOrderReleaseJob` (#46) | Gỡ khỏi danh sách hosted service | Chạy ngay khi app khởi động — **trước** khi `InitializeAsync` migrate → log lỗi `42P01: relation "booking.orders" does not exist` (đã gặp); test không cần job chạy ngầm |

Phần **cần kiểm** thì để thật: route, `ValidationFilter`, policy `organizer` (đọc bảng `events.organizers`), EF, `xmin`. Thay càng nhiều thì càng giống unit test.

Phân quyền vẫn là code thật: không header → handler trả `NoResult` → **401**; có header nhưng chưa là ban tổ chức → `OrganizerRequirementHandler` không `Succeed` → **403**.

### M. Chia sẻ app giữa các test — collection fixture

- Dựng app + container tốn vài giây → **một lần** cho mọi class: `[CollectionDefinition] ... : ICollectionFixture<TicketHubApiFactory>`, class test gắn `[Collection(ApiCollection.Name)]`, nhận factory qua constructor.
- Test trong cùng collection chạy **tuần tự**; class khác collection mới chạy song song.
- Dùng chung DB → test **không được dựa vào DB trống**: mỗi test tạo người dùng / sự kiện **mới** (`Scenarios.NewUser`, `CreateOnSaleTicketTypeAsync`), chỉ kiểm dữ liệu của mình. Cách khác: xóa sạch DB giữa các test (thư viện Respawn).
- Chuẩn bị dữ liệu **qua API** (như người dùng thật) — chỉ đọc thẳng DB khi API không cho xem (vd. `Reserved` của tồn kho): `factory.Services.CreateScope()` → `BookingDbContext`.

### N. Kim tự tháp test

Nhiều **unit** (mili giây, logic) → vừa phải **integration** (giây, chỗ ghép + hạ tầng) → ít **end-to-end** (UI / nhiều service thật, chậm, dễ vỡ). Integration test không thay unit test: 14 unit test TicketHub ≈ 1 giây; 7 integration test ≈ 10 giây + Docker.

---

## 3. Thực hành (→ README mục 3.C)

### C. Integration test — TicketHub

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

---

## 4. Bẫy thường gặp (→ README mục 4.M–R)

### M. Test chạy trên database thật / database dùng chung

Quên ghi đè connection string → test ghi vào DB dev (hoặc production nếu chạy nhầm cấu hình). Ghi đè bằng `UseSetting` + chốt kiểm connection string trước khi migrate; tốt nhất DB dùng xong bỏ (Testcontainers).

### N. Thay hạ tầng bằng thứ "giống giống"

EF InMemory / SQLite thay PostgreSQL → không `xmin`, không kiểu cột, không ràng buộc, SQL khác → test xanh mà production lỗi. Chỉ thay thứ **không cần kiểm** (auth bên ngoài, cache); DB dùng đúng loại + phiên bản.

### O. Test phụ thuộc nhau qua dữ liệu chung

Test A tạo sự kiện, test B đếm "có 1 sự kiện" → chạy riêng pass, chạy chung fail (hoặc theo thứ tự). Mỗi test tạo dữ liệu **riêng** (id / người dùng mới) và chỉ kiểm dữ liệu của mình, hoặc reset DB giữa các test (Respawn).

### P. Mỗi class một factory

Chậm (mỗi class một container + một app) và với Serilog bootstrap logger thì **lỗi** "The logger is already frozen" (mục 3.C đoán 4). Dùng collection fixture; muốn factory riêng thì bỏ `CreateBootstrapLogger` hoặc cấu hình Serilog không static.

### Q. Chỉ kiểm status code

`201` nhưng body sai / không lưu gì vẫn pass. Kiểm thêm body (`ReadFromJsonAsync<T>`), header (`Location`), và tác dụng thật (GET lại, đọc DB khi cần).

### R. Quên Docker / chạy test integration ở mọi nơi

Docker tắt → Testcontainers báo lỗi ngay ở `StartAsync`, cả collection fail. `dotnet test` ở gốc giờ cần Docker; chỉ chạy unit test thì `dotnet test tests/TicketHub.Booking.Tests`.

---

## 5. Câu hỏi tự kiểm tra (→ README mục 5, câu 7–9)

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
