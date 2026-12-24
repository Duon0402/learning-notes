# Mục 21: Task Scheduling — BackgroundService và Hangfire

> Roadmap: [roadmap.sh/aspnet-core](https://roadmap.sh/aspnet-core) → Task Scheduling (Background Service, Hangfire) · Kế hoạch TECH: buổi #46–47 (giữa hai buổi học #110 — luồng đặt vé, mục 14)
>
> Phiên bản: .NET 10 (`Microsoft.Extensions.Hosting.Abstractions` 10.0.0); buổi 47: `Hangfire.AspNetCore` / `Hangfire.Core` 1.8.25, `Hangfire.PostgreSql` 1.21.1 (LGPL v3), `Newtonsoft.Json` 13.0.4 (ghi đè bản 11.0.1 có lỗ hổng). Làm **trên repo [TicketHub](https://github.com/Duon0402/TicketHub)**: job nhả vé hết hạn (`ExpiredOrderReleaseJob`), báo cáo doanh số hằng ngày (`DailySalesReportJob`, dashboard `/hangfire`).
>
> Tra nhanh: [CHEATSHEET.md](CHEATSHEET.md)

---

## 1. Mục tiêu bài học (Why & What)

- **Vấn đề giải quyết**:
  - *(Buổi 46)* Hiểu `IHostedService` / `BackgroundService`: sống cùng app, bắt đầu / dừng theo app, chạy trên .NET 10 thế nào.
  - *(Buổi 46)* Viết job định kỳ đúng cách: `PeriodicTimer`, **scope mới mỗi lượt** (DbContext), bắt lỗi từng lượt, dừng êm theo `stoppingToken`.
  - *(Buổi 46)* Thiết kế job "dọn dữ liệu hết hạn": theo lô, có index, idempotent, an toàn khi **nhiều instance** cùng chạy.
  - *(Buổi 46)* Biết khi nào `BackgroundService` là đủ, khi nào cần Hangfire / Quartz / CronJob (nối #47).
  - *(Buổi 47)* Biết khi nào `BackgroundService` (#46) không đủ và Hangfire giải quyết gì: job **lưu trong DB**, thử lại, lịch cron, chạy một lần dù nhiều instance, dashboard.
  - *(Buổi 47)* Cài Hangfire với PostgreSQL, mở dashboard, đăng ký **recurring job** theo cron + múi giờ.
  - *(Buổi 47)* Hiểu job được lưu thế nào (tham số thành JSON), chạy lại khi lỗi / khi server chết ra sao → viết job idempotent.

- **Vị trí trong lộ trình**:
  - Dựa trên mục 10 (DI, lifetime — captive dependency), mục 7 (EF Core, `xmin`), mục 16 (logging), mục 14 (TicketHub: Booking, US-03).
  - Sau mục này: Outbox (#68) — một worker nền đọc bảng outbox và gửi event; consumer RabbitMQ (#64–65) cũng là hosted service; Kubernetes CronJob (#73) cho job tách khỏi API.

---

## 2. Bản chất kỹ thuật & Cơ chế bên dưới (Under the Hood)

### A. Hosted service là gì (buổi 46)

```csharp
public interface IHostedService
{
    Task StartAsync(CancellationToken cancellationToken);   // app khởi động
    Task StopAsync(CancellationToken cancellationToken);    // app tắt
}

public abstract class BackgroundService : IHostedService   // lớp tiện: chỉ cần viết ExecuteAsync
{
    protected abstract Task ExecuteAsync(CancellationToken stoppingToken);
}

builder.Services.AddHostedService<ExpiredOrderReleaseJob>();   // đăng ký — Singleton
```

| | `IHostedService` | `BackgroundService` |
|---|---|---|
| Viết gì | `StartAsync` + `StopAsync` | `ExecuteAsync` (vòng lặp) |
| Hợp với | Việc làm **một lần** lúc khởi động / tắt (warm cache, đăng ký consumer) | Việc **chạy liên tục / định kỳ** (dọn dữ liệu, đọc hàng đợi) |

Dùng cho: dọn dữ liệu hết hạn, đọc hàng đợi (Outbox #68, consumer RabbitMQ), làm mới cache, gửi email trong nền. **Không** dùng cho: việc phải chắc chắn chạy dù app sập giữa chừng / cần lịch phức tạp / cần xem lịch sử chạy → Hangfire / Quartz (#47).

### B. Vòng đời trên .NET 10 (buổi 46)

```mermaid
sequenceDiagram
    participant H as Host
    participant J as BackgroundService
    participant K as Kestrel
    H->>J: StartAsync
    J-->>H: trả về ngay, ExecuteAsync chạy nền
    H->>K: bắt đầu nhận request
    Note over J: vòng lặp: mỗi Interval một lượt
    H->>J: StopAsync khi app tắt
    J->>J: stoppingToken bị hủy, thoát vòng lặp
```

- **.NET 10**: `ExecuteAsync` chạy **trọn trên thread nền** — kể cả phần đồng bộ trước `await` đầu tiên. Đã thử: `Thread.Sleep(8000)` đầu `ExecuteAsync` → app vẫn mở cổng sau ~3 giây, `Now listening` in ra **trong lúc** job còn ngủ. (Bản cũ: phần đồng bộ đó chặn khởi động.)
- **Exception thoát khỏi `ExecuteAsync` → dừng cả app** (đã thử):
  ```
  [ERR] BackgroundService failed  System.InvalidOperationException: LAB: boom in job
  [FTL] The HostOptions.BackgroundServiceExceptionBehavior is configured to StopHost. A BackgroundService has thrown an unhandled exception, and the IHost instance is stopping.
  [INF] Application is shutting down...
  ```
  `HostOptions.BackgroundServiceExceptionBehavior = Ignore` thì app sống nhưng **job chết lặng lẽ** → cách đúng là bắt lỗi trong từng lượt.
- App tắt → `stoppingToken` bị hủy; host chờ các service dừng trong `HostOptions.ShutdownTimeout` (mặc định 30 giây) rồi bỏ.

### C. DI: job là Singleton, DbContext là Scoped (buổi 46)

`AddHostedService` đăng ký **Singleton** (sống suốt app). Tiêm thẳng `BookingDbContext` (Scoped) → Development (ValidateScopes) báo lỗi lúc khởi động, app **không lên** (đã thử):

```
Cannot consume scoped service 'TicketHub.Booking.Infrastructure.Persistence.BookingDbContext' from singleton 'Microsoft.Extensions.Hosting.IHostedService'.
```

(Production không kiểm tra → DbContext sống mãi, change tracker phình, không thread-safe — captive dependency, mục 10.) Cách đúng: tiêm `IServiceScopeFactory`, **mỗi lượt một scope**:

```csharp
using var scope = scopeFactory.CreateScope();
var releaser = scope.ServiceProvider.GetRequiredService<ExpiredOrderReleaser>();   // DbContext mới, sạch
await releaser.ReleaseBatchAsync(settings.BatchSize, stoppingToken);
```

### D. Chạy định kỳ: `PeriodicTimer` (buổi 46)

```csharp
using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
do
{
    try { /* một lượt */ }
    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
    catch (Exception ex) { logger.LogError(ex, "..."); }        // lỗi một lượt không giết job
}
while (await timer.WaitForNextTickAsync(stoppingToken));
```

| Cách | Đặc điểm |
|---|---|
| `PeriodicTimer` | Async, nhịp đều (không cộng dồn thời gian xử lý), lượt sau không chồng lượt trước, hủy bằng token |
| `await Task.Delay(interval, token)` | Đơn giản; nhịp trôi dần (chu kỳ thực = interval + thời gian xử lý) |
| `System.Threading.Timer` | Callback có thể **chồng nhau** nếu một lượt chạy lâu hơn chu kỳ |

`do ... while` → lượt đầu chạy **ngay khi khởi động**; `while (await timer...)` → chờ hết chu kỳ đầu mới chạy.

### E. Thiết kế job dọn dữ liệu hết hạn (buổi 46)

- **Truy vấn có index**: `WHERE status = 'Pending' AND expires_at <= now ORDER BY expires_at LIMIT 100` — index `(status, expires_at)` có sẵn trong `OrderConfiguration`.
- **Theo lô** (`BatchSize`): transaction nhỏ, khóa ít; còn thì lượt sau làm tiếp.
- **Idempotent**: `order.Expire(now)` chỉ chạy với đơn `Pending` đã quá hạn (domain chặn) → chạy lại không hỏng dữ liệu.
- **Một `SaveChanges` cho cả lượt**: EF bọc trong transaction → đơn `Expired` và vé trả về cùng thành công hoặc cùng hủy.
- **Thời gian**: `TimeProvider` (test được); US-03 "trong vòng 1 phút" → chu kỳ 30 giây.
- Giao diện không chờ job: đơn có `expires_at` đã qua thì hiển thị "hết hạn" ngay cả khi job chưa chạy (design.md US-04).

### F. Nhiều instance cùng chạy job (buổi 46)

Mỗi instance có một bản job → **cùng lúc quét cùng một nhóm đơn**. Đã thử 2 instance (5290, 5291), 40 đơn quá hạn:

| Instance | Kết quả |
|---|---|
| 5290 | `Released 40 expired orders` |
| 5291 | `DbUpdateConcurrencyException: The database operation was expected to affect 1 row(s), but actually affected 0 row(s)` → cả lượt rollback, log lỗi, chờ lượt sau |
| DB cuối | 40 `Expired`, `reserved = 0` — không nhả hai lần |

Nhờ `TicketInventory.Version` (cột `xmin`, optimistic concurrency): bản ghi đã bị instance kia sửa → `UPDATE ... WHERE xmin = <cũ>` không khớp dòng nào. Không có token này thì instance chậm hơn ghi đè `reserved` bằng giá trị tính từ dữ liệu cũ (lost update) nếu giữa chừng có người giữ vé mới.

| Cách tránh làm trùng | Ghi chú |
|---|---|
| Optimistic concurrency (đang có) | Đúng dữ liệu, nhưng tốn công làm rồi bỏ |
| `SELECT ... FOR UPDATE SKIP LOCKED` | Mỗi instance lấy một phần khác nhau, không đụng nhau |
| Chỉ một instance chạy job (cấu hình bật / tắt, hoặc một worker riêng) | Đơn giản; instance đó chết thì job dừng |
| Distributed lock (Redis, PostgreSQL advisory lock) | Một instance giữ khóa mỗi lượt |
| Hangfire / Quartz cluster (#47) | Thư viện lo khóa, lịch, thử lại, dashboard |

### G. Vì sao cần Hangfire (buổi 47)

| Nhu cầu | `BackgroundService` (#46) | Hangfire |
|---|---|---|
| App deploy / sập giữa chừng | Lượt đó mất | Job nằm trong DB, chạy lại |
| Lỗi | Tự `try / catch`, chờ lượt sau | **Tự thử lại**, thời gian chờ tăng dần (đã thử) |
| Lịch "23:00 mỗi ngày giờ VN" | Tự tính | **Cron + `TimeZone`** |
| Nhiều instance | Tự lo (`xmin`, lock) | Mỗi lần hẹn chỉ chạy **một lần** (đã thử 2 server) |
| Xem đã chạy chưa, lỗi gì | Đọc log | **Dashboard** + lịch sử trạng thái |
| Hẹn chạy một lần sau N giờ | Mất khi khởi động lại | `BackgroundJob.Schedule` |
| Chu kỳ dưới 1 phút | ✅ | ❌ cron nhỏ nhất 1 phút |

→ Job nhả vé #46 (30 giây, mất một lượt không sao) **giữ** `BackgroundService`; báo cáo cuối ngày (lịch theo giờ VN, cần biết đã chạy chưa) dùng Hangfire.

### H. Các thành phần (buổi 47)

```mermaid
flowchart LR
    C["Client: Enqueue, Schedule, AddOrUpdate"] --> S[("PostgreSQL schema hangfire")]
    SV["Hangfire Server: worker trong app"] -- "lấy job, khóa" --> S
    SV --> J["Job: DailySalesReportJob.RunAsync"]
    D["Dashboard /hangfire"] -- "đọc trạng thái" --> S
```

- **Storage**: lần đầu chạy tự cài **12 bảng** trong schema `hangfire` (`job`, `state`, `jobqueue`, `jobparameter`, `hash`, `set`, `lock`, `server`, ... — đã thử). Log: `Start installing Hangfire SQL objects... / Hangfire SQL objects installed.`
- **Server** (`AddHangfireServer`): một hosted service; worker hỏi hàng đợi định kỳ (`QueuePollInterval` mặc định **15 giây** với PostgreSQL), lấy job, chạy.
- **Client**: `IBackgroundJobClient` (job một lần), `IRecurringJobManager` (job định kỳ) — ghi vào storage, có thể ở app khác server.
- **Dashboard**: trang web đọc storage — job đang chờ / chạy / lỗi / thành công, recurring job, nút "Trigger now".

### I. Các loại job (buổi 47)

```csharp
// Fire-and-forget: chạy càng sớm càng tốt
jobs.Enqueue<EmailSender>(s => s.SendOrderConfirmedAsync(orderId, CancellationToken.None));

// Delayed: chạy sau một khoảng
jobs.Schedule<ReminderJob>(j => j.RemindAsync(orderId), TimeSpan.FromHours(24));

// Recurring: theo cron; AddOrUpdate nhiều lần (mỗi lần khởi động) không tạo trùng, chỉ cập nhật
recurring.AddOrUpdate<DailySalesReportJob>(
    "daily-sales-report",
    job => job.RunAsync(CancellationToken.None),
    "0 23 * * *",
    new RecurringJobOptions { TimeZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh") });

// Continuation: chạy sau khi job khác thành công
jobs.ContinueJobWith<Notifier>(parentJobId, n => n.NotifyAsync(orderId));

recurring.Trigger("daily-sales-report");   // chạy ngay; bản 1.8 có thêm TriggerJob(id) trả về id job vừa tạo (RecurringJob.Trigger static đã Obsolete)
```

Cron 5 trường `phút giờ ngày tháng thứ`: `0 23 * * *` = 23:00 mỗi ngày; `*/15 * * * *` = mỗi 15 phút; `Cron.Daily(23)` cũng được. **Không đặt `TimeZone`** → hiểu theo **UTC** → 23:00 UTC = **6:00 sáng** hôm sau ở VN. Đã thử: `NextExecution` = 16:00 UTC = 23:00 giờ VN.

### J. Job được lưu thế nào (buổi 47)

Hangfire lưu **biểu thức gọi method** chứ không lưu code (đã thử, cột `hangfire.job.invocationdata`):

```json
{"Type": "LabJobs, HfLab", "Method": "Ok",
 "Arguments": "[\"{\"Id\":7,\"Title\":\"Concert\",\"Total\":1600000.0}\",null]",
 "ParameterTypes": "[\"Order, HfLab\",\"System.Threading.CancellationToken, mscorlib\"]"}
```

- Tham số bị **serialize thành JSON** lúc enqueue → truyền **id** (`orderId`), không truyền entity / object lớn: dữ liệu bị chụp lại cũ, DB phình, đổi class là không đọc lại được.
- `CancellationToken.None` lúc đăng ký → lúc chạy Hangfire **thay bằng token thật** (hủy khi server tắt — đã thử `CanBeCanceled = True`).
- Class job tạo qua **DI, một scope mỗi lần chạy** → tiêm `DbContext` thoải mái (khác #46 phải tự `CreateScope`). Class **không cần** tham chiếu Hangfire.
- Đổi tên / tham số method khi còn job cũ trong hàng đợi → job cũ lỗi lúc chạy → đổi có kế hoạch.

### K. Lỗi, thử lại, server chết (buổi 47)

| Tình huống | Hangfire (đã thử) |
|---|---|
| Job ném exception | `Failed → Scheduled → Enqueued` lại; chờ tăng dần (25 giây, 20 giây, 101 giây...), mặc định **10 lần**; app **không** dừng (khác #46) |
| `[AutomaticRetry(Attempts = 2)]` | 3 lần chạy (1 + 2 thử lại) rồi dừng ở `Failed`, xem / bấm chạy lại trên dashboard |
| Tắt cứng server khi job đang chạy | Job kẹt `Processing`; server khác **chưa** lấy lại sau 1 phút — chờ `InvisibilityTimeout` (mặc định **30 phút** với PostgreSQL) mới chạy lại |
| 2 server, recurring mỗi phút | Mỗi phút chạy **đúng một lần** (`08:52 s1, 08:53 s2, 08:54 s2`) |

→ Hangfire đảm bảo **ít nhất một lần** (at-least-once): job có thể chạy lại (thử lại, server chết) → job phải **idempotent**. `[DisableConcurrentExecution(timeoutInSeconds)]` chặn hai lần chạy cùng lúc của cùng một job.

### L. Bảo mật, license, lỗ hổng (buổi 47)

- Dashboard mặc định **chỉ cho request từ chính máy chạy app** (`LocalRequestsOnlyAuthorizationFilter`) → production phải tự viết `IDashboardAuthorizationFilter` (kiểm role admin) hoặc không mở; TicketHub chỉ mở ở Development.
- License: Hangfire core **LGPL v3** (dùng làm thư viện trong app thương mại được), có bản **Hangfire Pro** trả phí (batch, Redis storage...); `Hangfire.PostgreSql` LGPL v3 (cộng đồng).
- `Hangfire.Core` 1.8.25 kéo theo **`Newtonsoft.Json` 11.0.1** bị cảnh báo lỗ hổng mức cao (NU1903, đã thấy khi build) → thêm `PackageReference Newtonsoft.Json 13.0.4` để ghi đè.

### M. Chọn công cụ chạy nền (buổi 47)

| Công cụ | Hợp với |
|---|---|
| `BackgroundService` | Vòng lặp nhanh trong app, mất một lượt không sao (nhả vé 30 giây, consumer hàng đợi) |
| **Hangfire** | Job cần lưu, thử lại, cron, dashboard; dễ cài (dùng DB sẵn có) |
| Quartz.NET | Lịch phức tạp (lịch ngày lễ, misfire policy), không cần dashboard sẵn |
| Kubernetes CronJob | Job tách khỏi API thành chương trình riêng (#73) |
| Message broker (#64–65) | Việc phát sinh từ sự kiện, nhiều service xử lý |

---

## 3. Code & Kịch Bản Thực Hành (Code & Verify)

### A. Job nhả vé hết hạn — TicketHub (buổi 46)

**Đã làm sẵn:**
- Package `Microsoft.Extensions.Hosting.Abstractions` / `Options.ConfigurationExtensions` 10.0.0 cho `TicketHub.Booking.Infrastructure`.
- `Booking.Infrastructure/Jobs/ExpiredOrderReleaseOptions.cs` (`Interval` 30 giây, `BatchSize` 100, section `Booking:ExpiredOrderRelease`).
- Khung `ExpiredOrderReleaser` (Scoped: DbContext + `TimeProvider`) và `ExpiredOrderReleaseJob` (`BackgroundService`: `IServiceScopeFactory`, options, logger).
- `BookingModule`: options, `AddScoped<ExpiredOrderReleaser>()`; `AddBookingModule(connectionString, configuration)`.
- Endpoint dev (Development, không cần token), chưa có use case giữ vé (làm ở #110, ngay sau buổi này) nên tạo thẳng đơn — **đã bỏ ở #110**, giờ thử job bằng đơn giữ vé thật (`POST /api/orders`) rồi chờ quá hạn:
  - `POST /api/dev/booking/orders?count=3&expiresInSeconds=-60` — `count` đơn × 2 vé của một hạng vé giả (100 vé); `expiresInSeconds` âm = đã quá hạn.
  - `GET /api/dev/booking` — tồn kho (`quantity / reserved / available`) + số đơn theo trạng thái.
  - `DELETE /api/dev/booking` — xóa dữ liệu dev.

**Bạn viết** (`TODO (buổi #46)`):
1. `ExpiredOrderReleaser.ReleaseBatchAsync`: truy vấn đơn quá hạn (Include items, theo lô) → nạp tồn kho → `Expire` + `Release` → `SaveChanges` → log, trả số đơn.
2. `ExpiredOrderReleaseJob.ExecuteAsync`: `PeriodicTimer` + `do / while`, mỗi lượt một scope, `try / catch` từng lượt.
3. `BookingModule`: `services.AddHostedService<ExpiredOrderReleaseJob>()`.

Chạy thử: TicketHub (5200) → `POST .../orders?count=3&expiresInSeconds=-60` và `POST .../orders?count=2&expiresInSeconds=300` → gọi `GET /api/dev/booking` vài lần, xem log `Released ...`. Muốn nhanh: `appsettings.Development.json` thêm `"Booking": { "ExpiredOrderRelease": { "Interval": "00:00:10" } }`.

**Đoán trước khi chạy:**
1. Nếu job tiêm thẳng `BookingDbContext` vào constructor (thay cho `IServiceScopeFactory`) thì chuyện gì xảy ra lúc chạy TicketHub ở Development?
2. Tạo 3 đơn đã quá hạn + 2 đơn còn hạn 5 phút (mỗi đơn 2 vé) khi TicketHub đang chạy, chu kỳ 30 giây. Sau tối đa bao lâu thì đơn quá hạn thành `Expired`? `reserved` từ bao nhiêu thành bao nhiêu? 2 đơn còn hạn ra sao?
3. Bỏ `try / catch` trong vòng lặp; một lượt ném exception (vd. DB tạm mất kết nối). Job và app ra sao?
4. Trong `ExecuteAsync`, trước `await` đầu tiên có một đoạn đồng bộ chạy 8 giây (vd. `Thread.Sleep`). App có mở cổng / nhận request trong 8 giây đó không (.NET 10)?
5. Chạy **2 instance** TicketHub cùng lúc, cùng DB, có 40 đơn quá hạn. Mỗi instance làm gì? Có đơn nào bị nhả hai lần, `reserved` có bị âm / sai không?
6. Viết `while (await timer.WaitForNextTickAsync(...)) { ... }` thay cho `do { ... } while (...)`: lượt đầu chạy khi nào?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. App **không khởi động**: `Some services are not able to be constructed ... Cannot consume scoped service 'TicketHub.Booking.Infrastructure.Persistence.BookingDbContext' from singleton 'Microsoft.Extensions.Hosting.IHostedService'` (Development bật ValidateScopes / ValidateOnBuild). Production không kiểm tra → một DbContext dùng mãi (captive dependency).
2. Chậm nhất **một chu kỳ** (≤ 30 giây; đã thử với chu kỳ 10 giây: 8 giây sau khi tạo) → `Released 3 expired orders`; `reserved` **10 → 4** (6 vé của 3 đơn trả về), `available` 90 → 96; 2 đơn còn hạn vẫn `Pending`.
3. Exception thoát `ExecuteAsync` → `BackgroundService failed` → `BackgroundServiceExceptionBehavior is configured to StopHost` → **cả app tắt** (`Application is shutting down...`), cổng đóng. Có `try / catch` từng lượt → log `Expired order release failed, retrying next tick`, lượt sau chạy tiếp.
4. **Có** — .NET 10 chạy cả `ExecuteAsync` trên thread nền: cổng mở sau ~3 giây, `Now listening` in ra trong lúc job còn ngủ (đã thử). Các bản .NET cũ: phần đồng bộ này chặn khởi động.
5. Cả hai cùng quét được 40 đơn. Một instance `Released 40 expired orders`; instance kia `DbUpdateConcurrencyException` (xmin của tồn kho đã đổi) → rollback cả lượt, log lỗi, lượt sau không còn gì. DB cuối: 40 `Expired`, `reserved = 0` — **không** nhả hai lần (đã thử). Đúng dữ liệu nhưng làm thừa công → `SKIP LOCKED` / một instance chạy job / distributed lock / Hangfire.
6. Lượt đầu chạy **sau một chu kỳ** (30 giây sau khi app lên) — đơn đã quá hạn từ trước khi app khởi động phải chờ thêm. `do / while` chạy ngay.

</details>

### B. Báo cáo doanh số hằng ngày — TicketHub (buổi 47)

**Đã làm sẵn:**
- Package `Hangfire.AspNetCore` 1.8.25, `Hangfire.PostgreSql` 1.21.1, `Newtonsoft.Json` 13.0.4 (ghi đè bản lỗi) cho `TicketHub.Api`.
- `Booking.Infrastructure/Jobs/DailySalesReportJob.cs`: khung job (tính "hôm nay" giờ VN → khoảng UTC); đăng ký `AddScoped<DailySalesReportJob>()` trong `BookingModule`.
- `Program.cs`: biến `hangfireConnectionString` (mặc định chung DB TicketHub, `ConnectionStrings:Hangfire` để tách), chỗ TODO cho cấu hình / dashboard / đăng ký recurring.

**Bạn viết** (`TODO (buổi #47)`):
1. `Program.cs`: `AddHangfire(... UsePostgreSqlStorage ...)` + `AddHangfireServer()`.
2. `Program.cs`: `UseHangfireDashboard("/hangfire")` (Development) + `IRecurringJobManager.AddOrUpdate<DailySalesReportJob>(...)` cron `0 23 * * *`, `TimeZone` giờ VN.
3. `DailySalesReportJob.RunAsync`: đơn `Confirmed` trong ngày → nhóm theo hạng vé → log từng dòng + dòng tổng.

Chạy thử: TicketHub (5200) → mở `http://localhost:5200/hangfire` → tab **Recurring Jobs** (lịch, lần chạy tới) → **Trigger now** → tab **Jobs / Succeeded** + log `Sales ...`. Muốn có số liệu: giữ vé + thanh toán (FakeGateway `ok`) như buổi #110.

**Đoán trước khi chạy:**
1. Chạy TicketHub lần đầu sau khi thêm Hangfire, DB đang không có gì của Hangfire → chuyện gì xảy ra trong DB, log in gì?
2. Nếu **không** đặt `TimeZone` cho cron `0 23 * * *` thì báo cáo chạy lúc mấy giờ Việt Nam? Đặt `Asia/Ho_Chi_Minh` thì `NextExecution` (UTC) là mấy giờ?
3. Hôm nay có 2 đơn đã thanh toán (VIP 2 vé + Thường 3 vé; VIP 1 vé — VIP 500.000, Thường 200.000) và 1 đơn đang `Pending` (Thường 4 vé). Báo cáo in gì?
4. Job ném exception (vd. DB tạm lỗi). Job ra sao, có thử lại không, sau bao lâu? App có bị tắt như ở #46 không?
5. Chạy **2 instance** TicketHub cùng DB. Đến 23:00, báo cáo chạy mấy lần?
6. Tắt cứng app khi job đang chạy dở. Job có tự chạy lại không, khi nào? Điều đó đòi hỏi gì ở job?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. Hangfire tự tạo schema `hangfire` với **12 bảng**; log `Start installing Hangfire SQL objects...` → `Hangfire SQL objects installed.` → `Starting Hangfire Server using job storage: 'PostgreSQL Server: Host: localhost, DB: ..., Schema: hangfire'`.
2. Không đặt → **6:00 sáng** hôm sau (23:00 UTC = UTC+7 → 06:00). Đặt giờ VN → `NextExecution` = **16:00 UTC** (= 23:00 giờ VN; đã thử: `TimeZoneId = Asia/Ho_Chi_Minh`).
3. `VIP 3 tickets, 1500000 VND`, `Thuong 3 tickets, 600000 VND`, `total 6 tickets, 2100000 VND` — đơn `Pending` **không** tính (đã thử).
4. `Failed` → `Scheduled` → chạy lại, chờ tăng dần (đã thử: 25 giây, 20 giây, 101 giây...), mặc định tối đa **10 lần**; **app không tắt** — Hangfire bắt exception của job (khác `BackgroundService` #46: exception thoát `ExecuteAsync` → StopHost). Hết lượt → nằm ở tab Failed, bấm Requeue trên dashboard.
5. **Một lần** — Hangfire khóa trong storage (đã thử 2 server, recurring mỗi phút: mỗi phút đúng 1 lần, lúc ở server này lúc ở server kia).
6. Job kẹt `Processing`; chạy lại sau **`InvisibilityTimeout` = 30 phút** (đã thử: sau 1 phút server khác vẫn chưa lấy). Job có thể chạy **hơn một lần** → phải **idempotent** (báo cáo chỉ đọc + log nên chạy lại vô hại; job gửi email phải kiểm tra "đã gửi chưa").

</details>

---

## 4. Bẫy thường gặp & Best Practices (Gotchas)

### A. Tiêm DbContext / service Scoped vào hosted service (buổi 46)

Captive dependency: Development báo lỗi lúc khởi động; Production chạy được nhưng một DbContext dùng mãi (change tracker phình, dữ liệu cũ, không thread-safe). Tiêm `IServiceScopeFactory`, scope mới mỗi lượt.

### B. Để exception thoát khỏi `ExecuteAsync` (buổi 46)

Mặc định **tắt cả app** (StopHost); đặt `Ignore` thì job chết lặng lẽ. `try / catch` quanh từng lượt, log lỗi, chạy tiếp.

### C. Bỏ qua `stoppingToken` (buổi 46)

Vòng lặp `while (true)` + `Task.Delay(interval)` không truyền token → app tắt phải chờ hết `ShutdownTimeout` rồi bị cắt ngang giữa lượt. Truyền token cho timer / DB; bắt `OperationCanceledException` khi đang tắt.

### D. Một lượt xử lý "tất cả" (buổi 46)

Quét toàn bảng, nạp hết đơn → transaction lớn, khóa lâu, hết RAM khi dữ liệu nhiều. Theo lô + `ORDER BY` + index phù hợp.

### E. Quên nhiều instance (buổi 46)

Local một instance chạy đúng; production 2–3 instance → làm trùng, tranh chấp, gửi email hai lần. Thiết kế idempotent + concurrency token / `SKIP LOCKED` / lock / chỉ một nơi chạy job.

### F. Dùng `BackgroundService` cho việc "bắt buộc phải chạy" (buổi 46)

Job nằm trong process: app deploy / sập giữa lượt thì lượt đó mất, không có lịch sử, không thử lại có kiểm soát, không xem được trạng thái. Việc quan trọng / có lịch phức tạp → Hangfire / Quartz (#47), hoặc hàng đợi.

### G. Quên `TimeZone` cho recurring job (buổi 47)

Cron hiểu theo UTC → "23:00" chạy lúc 6:00 sáng VN, báo cáo sai ngày. Luôn đặt `RecurringJobOptions.TimeZone`.

### H. Truyền entity / object lớn làm tham số job (buổi 47)

Bị serialize thành JSON vào DB lúc enqueue → dữ liệu cũ khi job chạy, DB phình, đổi class là không đọc lại được. Truyền id, job tự đọc dữ liệu mới.

### I. Job không idempotent (buổi 47)

Hangfire chạy **ít nhất một lần**: thử lại sau lỗi, chạy lại sau khi server chết (30 phút) → gửi email hai lần, cộng tiền hai lần. Kiểm tra "đã làm chưa", dùng khóa duy nhất.

### J. Mở dashboard công khai (buổi 47)

Dashboard cho xem tham số job (có thể chứa dữ liệu khách), xóa / chạy lại job. Production: `IDashboardAuthorizationFilter` hoặc không mở.

### K. Bỏ qua cảnh báo lỗ hổng của gói phụ thuộc (buổi 47)

`Hangfire.Core` kéo `Newtonsoft.Json` 11.0.1 (NU1903). Ghi đè bằng `PackageReference` bản mới; `dotnet list package --vulnerable --include-transitive` để soát.

### L. Đổi tên / tham số method job khi còn job cũ (buổi 47)

Job cũ lưu tên method + kiểu tham số → không tìm thấy lúc chạy → Failed. Giữ method cũ tới khi hàng đợi hết, hoặc xử lý job cũ trước khi đổi.

---

## 5. Câu hỏi tự vấn kiểm tra (Self-Check Q&A)

**Câu hỏi 1 (buổi 46): `IHostedService` và `BackgroundService` khác nhau thế nào? Hosted service sống ra sao cùng app (bắt đầu, dừng, .NET 10)? Vì sao job phải dùng `IServiceScopeFactory` thay vì tiêm DbContext?**

- **Trả lời**:
  - **`IHostedService`**: interface hai method `StartAsync` (gọi một lần khi app khởi động) và `StopAsync` (khi app tắt) → hợp việc làm một lần lúc khởi động / dọn lúc tắt. **`BackgroundService`**: lớp trừu tượng **cài đặt sẵn** `IHostedService`, chỉ cần viết `ExecuteAsync(stoppingToken)` — nơi đặt vòng lặp chạy liên tục / định kỳ. Cả hai đăng ký bằng `AddHostedService<T>()` → **Singleton**.
  - **Vòng đời**: host gọi `StartAsync` của mọi hosted service rồi mới mở Kestrel; .NET 10 chạy **trọn** `ExecuteAsync` trên thread nền (phần đồng bộ trước `await` không chặn khởi động — đã thử); app tắt → `stoppingToken` bị hủy, host chờ trong `ShutdownTimeout` (mặc định 30 giây); exception thoát `ExecuteAsync` → mặc định **StopHost** (tắt cả app — đã thử).
  - **`IServiceScopeFactory`**: job Singleton sống suốt app, `DbContext` là Scoped → tiêm thẳng là captive dependency: một DbContext dùng mãi (change tracker phình dần, đọc dữ liệu cũ đã track, không thread-safe); Development (ValidateScopes) chặn ngay lúc khởi động: `Cannot consume scoped service ... from singleton` (đã thử). Mỗi lượt `CreateScope()` → DbContext mới, dispose cuối lượt.
  - *Nhận xét:* ý chính đúng (một lần lúc khởi động / chạy liên tục; scope để không giữ chung DbContext). Thiếu: `BackgroundService` **là** một `IHostedService` (cài đặt sẵn, viết `ExecuteAsync`), cả hai là Singleton; vòng đời (`stoppingToken`, .NET 10 chạy nền, exception → StopHost); hậu quả cụ thể của DbContext dùng chung và lỗi lúc khởi động ở Development.

**Câu hỏi 2 (buổi 46): Exception trong `ExecuteAsync` dẫn tới gì? Viết một job định kỳ "chắc chắn" cần những gì (timer, lỗi, hủy, theo lô, idempotent)?**

- **Trả lời**:
  - **Exception thoát `ExecuteAsync`**: log `BackgroundService failed` → `BackgroundServiceExceptionBehavior` mặc định **StopHost** → **cả app tắt** (API chết theo job). Đặt `Ignore` thì app sống nhưng job chết lặng lẽ, không ai biết vé không còn được nhả.
  - **Job định kỳ "chắc chắn"**:
    - **Chu kỳ** phù hợp yêu cầu (US-03 "trong 1 phút" → 30 giây), `PeriodicTimer` (nhịp đều, các lượt không chồng nhau), `do / while` để chạy ngay khi khởi động.
    - **`try / catch` quanh từng lượt**: lỗi một lượt → `LogError(ex, ...)` rồi chạy tiếp, **không** `throw`.
    - **Dừng êm**: truyền `stoppingToken` cho timer và DB; `catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)` → `break`, không log lỗi giả.
    - **Scope mới mỗi lượt** (DbContext sạch).
    - **Truy vấn có index** (`status, expires_at`), **theo lô** (`Take(batchSize)` + `OrderBy`), nạp dữ liệu liên quan một lần (tránh N+1).
    - **Một `SaveChanges` cho cả lượt** → một transaction.
    - **Idempotent**: chạy lại / chạy trùng không hỏng dữ liệu (domain `Expire` chỉ nhận đơn `Pending` đã quá hạn; xmin chặn ghi đè).
    - **Dữ liệu hỏng không làm kẹt job**: bỏ qua riêng bản ghi đó + log, không ném cả lô.
    - `TimeProvider` (test được), log có cấu trúc (số đơn đã nhả, đơn bị bỏ qua).
  - *Nhận xét:* ý 1 đúng. Ý 2 nêu đúng chu kỳ, index, theo lô, idempotent, một `SaveChanges`; thiếu hai ý quan trọng nhất của buổi: **`try / catch` từng lượt không throw** (chính lỗi ở bước 2) và **dừng êm theo `stoppingToken`**; thiếu scope mỗi lượt và xử lý dữ liệu hỏng.

**Câu hỏi 3 (buổi 46): Chạy nhiều instance thì job nền gặp vấn đề gì, TicketHub đang được bảo vệ nhờ đâu, có những cách nào khác? Khi nào `BackgroundService` không đủ và cần Hangfire / Quartz?**

- **Trả lời**:
  - **Vấn đề**: mỗi instance có một bản job (hosted service nằm trong process) → các instance **cùng lúc** quét **cùng** nhóm đơn; không tự chia việc. Hậu quả có thể: làm trùng (nhả hai lần, gửi email hai lần), ghi đè lẫn nhau, tốn tài nguyên.
  - **TicketHub được bảo vệ nhờ**: `TicketInventory.Version` (cột `xmin`, optimistic concurrency) + **một `SaveChanges` / một transaction** cho cả lượt: instance chậm hơn bị `DbUpdateConcurrencyException` → cả lượt rollback (kể cả trạng thái đơn) → không nhả hai lần (đã thử: 40 `Expired`, `reserved = 0`); cộng domain `Expire` chỉ nhận đơn `Pending`.
  - **Cách khác**: `SELECT ... FOR UPDATE SKIP LOCKED` (mỗi instance khóa và lấy phần khác nhau — chia việc thật); chỉ một instance / worker riêng chạy job (đơn giản, nhưng instance đó chết thì job dừng); distributed lock (Redis, PostgreSQL advisory lock); Hangfire / Quartz cluster.
  - **Khi nào `BackgroundService` không đủ**: job nằm trong process → app deploy / sập giữa lượt thì lượt đó mất; không lưu lịch / trạng thái, không **lịch sử chạy** và **dashboard**; không **thử lại** có kiểm soát; lịch phức tạp (cron "2 giờ sáng mỗi ngày"); job một lần đặt trước (gửi email nhắc sau 1 ngày); điều phối nhiều instance. → Hangfire (lưu job trong DB, dashboard, retry, recurring cron, khóa phân tán — #47) / Quartz.NET; hoặc Kubernetes CronJob cho việc chạy theo lịch tách khỏi API.
  - *Nhận xét:* phần vấn đề, cơ chế bảo vệ (xmin) và các cách khác đúng, đủ. Thiếu: vai trò của **transaction** (cả lượt rollback, không chỉ dòng tồn kho) và lý do cụ thể **khi nào** cần Hangfire / Quartz — mới nêu tên.

**Câu hỏi 4 (buổi 47): Hangfire khác `BackgroundService` ở những điểm nào? Vì sao TicketHub vẫn để job nhả vé #46 là `BackgroundService` còn báo cáo doanh số dùng Hangfire?**

- **Trả lời**:
  - **`BackgroundService`**: sống trong process — sập / deploy giữa lượt thì lượt đó mất; lỗi thì tự `try / catch` chờ lượt sau; lịch phải tự tính; nhiều instance phải tự chống trùng (`xmin`, lock); muốn biết đã chạy chưa phải đọc log; hẹn "chạy sau N giờ" mất khi khởi động lại; **chu kỳ dưới 1 phút được**.
  - **Hangfire**: job **lưu trong DB**, server chết thì chạy lại; lỗi → **tự thử lại**, chờ tăng dần (mặc định 10 lần); lịch **cron + `TimeZone`**; nhiều server → mỗi lần hẹn chạy **một lần** (khóa trong storage); **dashboard** + lịch sử trạng thái (`Enqueued → Processing → Succeeded / Failed`); job một lần đặt trước (`Schedule`); cron nhỏ nhất **1 phút**.
  - **Job nhả vé #46 giữ `BackgroundService`**: chạy mỗi **30 giây** (cron Hangfire không xuống dưới 1 phút — US-03 "trong vòng 1 phút"); mất một lượt không sao (30 giây sau quét lại); không cần lịch sử; dữ liệu đã an toàn khi nhiều instance (`xmin` + một transaction); nhẹ, không phụ thuộc thư viện / storage.
  - **Báo cáo doanh số dùng Hangfire**: lịch theo giờ VN (23:00, `TimeZone`), 2–3 instance vẫn chỉ một báo cáo, cần biết đã chạy / lỗi (dashboard), thử lại khi DB tạm lỗi, bấm "Trigger now" khi cần chạy tay.
  - *Nhận xét:* phần so sánh đúng và đủ. Thiếu vế thứ hai của câu hỏi: **vì sao** mỗi job chọn công cụ đó — chu kỳ 30 giây dưới mức cron 1 phút, mất một lượt vô hại với #46; còn báo cáo cần lịch theo múi giờ, chạy đúng một lần, xem lịch sử.

**Câu hỏi 5 (buổi 47): Hangfire gồm những thành phần nào, job được lưu thế nào? Vì sao nên truyền id thay vì object làm tham số job? Recurring job "23:00 giờ VN" khai báo thế nào?**

- **Trả lời**:
  - **Thành phần**: **storage** (PostgreSQL schema `hangfire`, 12 bảng — job, trạng thái, hàng đợi, lock, recurring); **client** (`IBackgroundJobClient`, `IRecurringJobManager` — ghi job vào storage); **server** (`AddHangfireServer`, hosted service với các worker — hỏi hàng đợi mỗi 15 giây, lấy job, chạy); **dashboard** (`/hangfire` — đọc storage, xem / chạy lại job).
  - **Job được lưu**: không lưu code mà lưu **lời gọi method** — tên class, tên method, kiểu tham số và **giá trị tham số serialize thành JSON** (`hangfire.job.invocationdata`, đã thử). Lúc chạy server tạo class qua DI (scope mới), deserialize tham số, gọi method; `CancellationToken` thay bằng token thật.
  - **Truyền id, không truyền object**: object bị chụp thành JSON lúc enqueue → job chạy sau (vài giây tới vài giờ) dùng dữ liệu **cũ**; object lớn làm DB phình; đổi class (thêm / đổi tên property) là JSON cũ không đọc lại được; dữ liệu nhạy cảm nằm trong DB / dashboard. Truyền `orderId` → job tự đọc dữ liệu mới nhất.
  - **Recurring 23:00 giờ VN**: `IRecurringJobManager.AddOrUpdate<DailySalesReportJob>("daily-sales-report", job => job.RunAsync(CancellationToken.None), "0 23 * * *", new RecurringJobOptions { TimeZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh") })` — id cố định (gọi mỗi lần khởi động chỉ cập nhật, không tạo trùng), cron 5 trường, **TimeZone** (không đặt → UTC → 6:00 sáng VN).
  - *Nhận xét:* nêu đúng tên bốn thành phần nhưng chưa nói vai trò; chưa trả lời ba ý còn lại (job lưu thế nào, vì sao truyền id, khai báo recurring theo giờ VN).

**Câu hỏi 6 (buổi 47): Hangfire xử lý job lỗi, server chết, nhiều server ra sao? "Ít nhất một lần" đòi hỏi gì ở job? Mở dashboard ở production cần gì?**

- **Trả lời**:
  - **Job lỗi**: `Failed → Scheduled → Enqueued` lại, chờ tăng dần (đã thử 25 giây, 20 giây, 101 giây...), mặc định **10 lần**, chỉnh bằng `[AutomaticRetry(Attempts = n)]`; hết lượt nằm ở tab Failed, Requeue bằng tay. App **không** tắt (khác #46).
  - **Server chết giữa chừng**: job kẹt `Processing`; server khác chỉ lấy lại sau **`InvisibilityTimeout`** (mặc định 30 phút với PostgreSQL — đã thử: sau 1 phút chưa ai lấy). Tắt êm thì job được trả về hàng đợi.
  - **Nhiều server**: dùng chung storage; job một lần chỉ một worker lấy được; recurring mỗi lần hẹn chạy **một lần** (đã thử 2 server, mỗi phút đúng 1 lần). `[DisableConcurrentExecution]` chặn hai lần chạy cùng lúc của cùng job.
  - **"Ít nhất một lần"** (at-least-once): job có thể chạy **hơn một lần** (thử lại sau khi đã làm được một phần, chạy lại sau khi server chết) → job phải **idempotent**: báo cáo chỉ đọc + log nên vô hại; gửi email / trừ tiền phải kiểm tra "đã làm chưa" (bảng log, khóa duy nhất, idempotency key).
  - **Dashboard ở production**: mặc định chỉ cho request từ chính máy chạy app (`LocalRequestsOnlyAuthorizationFilter`) → phải tự viết `IDashboardAuthorizationFilter` (đăng nhập + role admin) hoặc không mở; dashboard lộ tham số job và cho xóa / chạy lại job. TicketHub chỉ mở ở Development.
  - *Nhận xét:* mới nêu được ý thử lại với thời gian chờ tăng dần. Chưa trả lời: server chết (kẹt tới `InvisibilityTimeout` 30 phút), nhiều server (chạy một lần), at-least-once → idempotent, bảo vệ dashboard.

---

## 6. Các buổi trong mục

- [x] **Buổi 46:** IHostedService và BackgroundService *(mục 2.A–F, 3.A, 4.A–F · làm trên TicketHub)*
- [x] **Buổi 47:** Hangfire: cài đặt, dashboard và recurring job *(mục 2.G–M, 3.B, 4.G–L · làm trên TicketHub)*
