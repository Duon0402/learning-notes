# Task Scheduling — Sổ tay tra cứu (Mục 21)

> **Dùng khi:** cần viết job nền / job định kỳ trong ASP.NET Core, chọn giữa `BackgroundService`, Hangfire, Quartz.NET, tra cron / cấu hình Hangfire, ôn phỏng vấn.
> **Phiên bản:** .NET 10 (`Microsoft.Extensions.Hosting.Abstractions` 10.0.0) · `Hangfire.AspNetCore` / `Hangfire.Core` 1.8.25 · `Hangfire.PostgreSql` 1.21.1 (LGPL v3) · `Newtonsoft.Json` 13.0.4 (ghi đè bản 11.0.1 có lỗ hổng).
> **Bài học đầy đủ + số đo thật:** [README.md](README.md) · **Code thật:** TicketHub — `Booking.Infrastructure/Jobs/` (`ExpiredOrderReleaseJob`, `ExpiredOrderReleaser`, `ExpiredOrderReleaseOptions`, `DailySalesReportJob`), `BookingModule`, `TicketHub.Api/Program.cs` (Hangfire, dashboard `/hangfire`).

## Mục lục

- [0. Tra nhanh](#0-tra-nhanh)
- **Khái niệm**
  - [1. IHostedService và BackgroundService](#1-ihostedservice-và-backgroundservice)
  - [2. Vòng đời trên .NET 10 và HostOptions](#2-vòng-đời-trên-net-10-và-hostoptions)
  - [3. DI: job là Singleton, scope mỗi lượt](#3-di-job-là-singleton-scope-mỗi-lượt)
  - [4. Chạy định kỳ: PeriodicTimer](#4-chạy-định-kỳ-periodictimer)
  - [5. Thiết kế job dọn dữ liệu hết hạn](#5-thiết-kế-job-dọn-dữ-liệu-hết-hạn)
  - [6. Nhiều instance cùng chạy job](#6-nhiều-instance-cùng-chạy-job)
  - [7. Hàng đợi nền trong process (Channel)](#7-hàng-đợi-nền-trong-process-channel)
  - [8. Hangfire: thành phần và cách lưu job](#8-hangfire-thành-phần-và-cách-lưu-job)
  - [9. Các loại job Hangfire, cron, múi giờ](#9-các-loại-job-hangfire-cron-múi-giờ)
  - [10. Lỗi, thử lại, server chết, at-least-once](#10-lỗi-thử-lại-server-chết-at-least-once)
  - [11. Quartz.NET](#11-quartznet)
- **Thực hành**
  - [12. TicketHub: job nhả vé hết hạn](#12-tickethub-job-nhả-vé-hết-hạn)
  - [13. Cài Hangfire với PostgreSQL](#13-cài-hangfire-với-postgresql)
  - [14. TicketHub: báo cáo doanh số hằng ngày](#14-tickethub-báo-cáo-doanh-số-hằng-ngày)
  - [15. Dashboard và bảo mật](#15-dashboard-và-bảo-mật)
- **Tra cứu**
  - [16. Chọn công cụ chạy nền](#16-chọn-công-cụ-chạy-nền)
  - [17. Bảng cấu hình và mặc định](#17-bảng-cấu-hình-và-mặc-định)
  - [18. Bẫy hay gặp](#18-bẫy-hay-gặp)
  - [19. Câu hỏi phỏng vấn](#19-câu-hỏi-phỏng-vấn)
  - [20. Nguồn](#20-nguồn)

---

## 0. Tra nhanh

| Cần làm gì | Lệnh / API / cú pháp | Xem |
|---|---|---|
| Việc chạy suốt đời app | `class X : BackgroundService` + `AddHostedService<X>()` | [1](#1-ihostedservice-và-backgroundservice) |
| Việc một lần lúc khởi động / tắt | `IHostedService.StartAsync` / `StopAsync` | [1](#1-ihostedservice-và-backgroundservice) |
| Dùng `DbContext` trong job nền | Tiêm `IServiceScopeFactory`, `CreateScope()` mỗi lượt | [3](#3-di-job-là-singleton-scope-mỗi-lượt) |
| Chạy mỗi 30 giây, chạy ngay lượt đầu | `PeriodicTimer` + `do { … } while (await timer.WaitForNextTickAsync(ct))` | [4](#4-chạy-định-kỳ-periodictimer) |
| Lỗi một lượt không giết app | `try / catch` quanh từng lượt, log, không `throw` | [2](#2-vòng-đời-trên-net-10-và-hostoptions) |
| Tắt app êm | Truyền `stoppingToken` cho timer / DB; `catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }` | [4](#4-chạy-định-kỳ-periodictimer) |
| Nhiều instance không làm trùng | `xmin` / `FOR UPDATE SKIP LOCKED` / distributed lock / Hangfire | [6](#6-nhiều-instance-cùng-chạy-job) |
| Đẩy việc từ request sang nền (trong process) | `Channel<T>` + `BackgroundService` đọc | [7](#7-hàng-đợi-nền-trong-process-channel) |
| Cài Hangfire + PostgreSQL | `AddHangfire(c => c.UsePostgreSqlStorage(…))` + `AddHangfireServer()` | [13](#13-cài-hangfire-với-postgresql) |
| Job chạy ngay / sau N giờ / sau job khác | `Enqueue` / `Schedule` / `ContinueJobWith` | [9](#9-các-loại-job-hangfire-cron-múi-giờ) |
| Job 23:00 mỗi ngày giờ VN | `AddOrUpdate<T>("id", j => …, "0 23 * * *", new RecurringJobOptions { TimeZone = … })` | [9](#9-các-loại-job-hangfire-cron-múi-giờ) |
| Chạy recurring job ngay | `recurring.Trigger("id")` hoặc `TriggerJob("id")` (trả id job, có từ 1.8) / nút **Trigger now** | [9](#9-các-loại-job-hangfire-cron-múi-giờ) |
| Đổi số lần thử lại | `[AutomaticRetry(Attempts = 2)]` | [10](#10-lỗi-thử-lại-server-chết-at-least-once) |
| Chặn hai lần chạy cùng lúc | `[DisableConcurrentExecution(timeoutInSeconds)]` | [10](#10-lỗi-thử-lại-server-chết-at-least-once) |
| Bảo vệ dashboard ở production | `DashboardOptions.Authorization = [new MyFilter()]` | [15](#15-dashboard-và-bảo-mật) |
| Soát lỗ hổng gói kéo theo | `dotnet list package --vulnerable --include-transitive` | [13](#13-cài-hangfire-với-postgresql) |

---

## 1. IHostedService và BackgroundService

**Là gì** — Hosted service là đối tượng **sống cùng app**: host gọi `StartAsync` khi khởi động, `StopAsync` khi tắt. `BackgroundService` là lớp trừu tượng **cài sẵn** `IHostedService`, mình chỉ viết `ExecuteAsync` (vòng lặp). Đăng ký bằng `AddHostedService<T>()` → **Singleton**.

**Cú pháp**

```csharp
public interface IHostedService
{
    Task StartAsync(CancellationToken cancellationToken);   // app khởi động
    Task StopAsync(CancellationToken cancellationToken);    // app tắt
}

public abstract class BackgroundService : IHostedService      // cài sẵn Start / Stop
{
    protected abstract Task ExecuteAsync(CancellationToken stoppingToken);
}

builder.Services.AddHostedService<ExpiredOrderReleaseJob>();   // Singleton
```

| | `IHostedService` | `BackgroundService` |
|---|---|---|
| Viết | `StartAsync` + `StopAsync` | `ExecuteAsync` (vòng lặp) |
| Hợp với | Việc **một lần** lúc khởi động / tắt (warm cache, đăng ký consumer) | Việc **liên tục / định kỳ** (dọn dữ liệu, đọc hàng đợi) |

**Ví dụ dùng** — dọn dữ liệu hết hạn, consumer hàng đợi (RabbitMQ #64–65), worker Outbox (#68), làm mới cache, gửi email trong nền.

**Lưu ý**
- **Không** dùng cho việc phải chắc chắn chạy dù app sập giữa chừng, cần lịch phức tạp, cần xem lịch sử chạy → Hangfire / Quartz ([16](#16-chọn-công-cụ-chạy-nền)).
- .NET 8 thêm `IHostedLifecycleService` (`StartingAsync`, `StartedAsync`, `StoppingAsync`, `StoppedAsync`) khi cần móc vào thời điểm cụ thể của vòng đời.
- Ngoài web app: template **Worker Service** (`dotnet new worker`) chạy hosted service trong process riêng (console / Windows Service / systemd / container).

→ README [2.A](README.md#a-hosted-service-là-gì-buổi-46)

## 2. Vòng đời trên .NET 10 và HostOptions

**Là gì** — Host gọi `StartAsync` của mọi hosted service rồi mới mở Kestrel; `BackgroundService.StartAsync` trả về ngay, `ExecuteAsync` chạy nền. App tắt → `stoppingToken` bị hủy, host chờ trong `ShutdownTimeout`.

**Sơ đồ**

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

**Ví dụ** (đã thử)

| Tình huống | Kết quả |
|---|---|
| `Thread.Sleep(8000)` trước `await` đầu tiên | .NET 10 chạy **trọn** `ExecuteAsync` trên thread nền → cổng mở sau ~3 giây, `Now listening` in ra **trong lúc** job còn ngủ. Bản .NET cũ: phần đồng bộ này chặn khởi động |
| Exception thoát `ExecuteAsync` | `BackgroundService failed` → `The HostOptions.BackgroundServiceExceptionBehavior is configured to StopHost…` → `Application is shutting down...` — **cả app tắt** |
| App tắt | `stoppingToken` hủy; host chờ `ShutdownTimeout` (mặc định 30 giây) rồi bỏ |

**Cú pháp**

```csharp
builder.Services.Configure<HostOptions>(o =>
{
    o.BackgroundServiceExceptionBehavior = BackgroundServiceExceptionBehavior.Ignore;   // app sống, job chết lặng lẽ — không nên
    o.ShutdownTimeout = TimeSpan.FromSeconds(30);
});
```

**Lưu ý**
- `StopHost` là mặc định từ .NET 6 (trước đó exception bị nuốt). Cách đúng: `try / catch` **trong từng lượt**, không đổi sang `Ignore`.
- Cần chạy gì đó đồng bộ, chặn khởi động trên .NET 10 → đặt trong constructor, override `StartAsync` (làm trước `base.StartAsync`), hoặc `IHostedLifecycleService`.
- `HostOptions.ServicesStartConcurrently` / `ServicesStopConcurrently` (.NET 8, mặc định `false`): khởi động / dừng các hosted service song song.

→ README [2.B](README.md#b-vòng-đời-trên-net-10-buổi-46)

## 3. DI: job là Singleton, scope mỗi lượt

**Là gì** — `AddHostedService` = Singleton, `DbContext` = Scoped → tiêm thẳng là **captive dependency** (mục 10). Development (ValidateScopes / ValidateOnBuild) chặn ngay lúc khởi động, app **không lên** (đã thử):

```text
Cannot consume scoped service 'TicketHub.Booking.Infrastructure.Persistence.BookingDbContext' from singleton 'Microsoft.Extensions.Hosting.IHostedService'.
```

Production không kiểm tra → một DbContext dùng mãi: change tracker phình, đọc dữ liệu cũ đã track, không thread-safe.

**Cú pháp**

```csharp
public class ExpiredOrderReleaseJob(IServiceScopeFactory scopeFactory, ...) : BackgroundService
{
    // mỗi lượt:
    using var scope = scopeFactory.CreateScope();
    var releaser = scope.ServiceProvider.GetRequiredService<ExpiredOrderReleaser>();   // DbContext mới, sạch
    await releaser.ReleaseBatchAsync(settings.BatchSize, stoppingToken);
}
```

**Lưu ý** — Hangfire tự tạo class job qua DI, **một scope mỗi lần chạy** → tiêm `DbContext` thẳng được ([8](#8-hangfire-thành-phần-và-cách-lưu-job)).

→ README [2.C](README.md#c-di-job-là-singleton-dbcontext-là-scoped-buổi-46)

## 4. Chạy định kỳ: PeriodicTimer

**Là gì** — `PeriodicTimer` (.NET 6) là timer async: `await WaitForNextTickAsync(ct)` chờ tới nhịp kế tiếp; lượt sau không chồng lượt trước, hủy bằng token.

**Cú pháp**

```csharp
protected override async Task ExecuteAsync(CancellationToken stoppingToken)
{
    using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
    do                                                       // chạy ngay lượt đầu
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var releaser = scope.ServiceProvider.GetRequiredService<ExpiredOrderReleaser>();
            await releaser.ReleaseBatchAsync(100, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            break;                                           // app tắt — không phải lỗi
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Expired order release failed, retrying next tick");   // KHÔNG throw
        }
    }
    while (await timer.WaitForNextTickAsync(stoppingToken));
}
```

| Cách | Đặc điểm |
|---|---|
| `PeriodicTimer` | Async, nhịp đều (không cộng dồn thời gian xử lý), lượt sau không chồng lượt trước, hủy bằng token |
| `await Task.Delay(interval, token)` | Đơn giản; nhịp trôi dần (chu kỳ thực = interval + thời gian xử lý) |
| `System.Threading.Timer` | Callback có thể **chồng nhau** nếu một lượt chạy lâu hơn chu kỳ |

| Vòng lặp | Lượt đầu |
|---|---|
| `do { … } while (await timer.WaitForNextTickAsync(ct))` | Chạy **ngay** khi khởi động |
| `while (await timer.WaitForNextTickAsync(ct)) { … }` | Chờ hết **một chu kỳ** (đơn đã quá hạn trước khi app lên phải chờ thêm) |

**Lưu ý**
- Một lượt chạy lâu hơn chu kỳ → các tick lỡ **không dồn lại**; lần chờ kế trả về ngay một lần rồi tiếp tục nhịp đều.
- Chỉ một lời gọi `WaitForNextTickAsync` được chờ tại một thời điểm. `Period` đổi được lúc chạy (.NET 8).
- Dùng `TimeProvider` để test được (`new PeriodicTimer(period, timeProvider)` từ .NET 8).

→ README [2.D](README.md#d-chạy-định-kỳ-periodictimer-buổi-46)

## 5. Thiết kế job dọn dữ liệu hết hạn

**Là gì** — Một lượt job "chắc chắn": truy vấn có index, theo lô, idempotent, một transaction.

**Cú pháp** (`ExpiredOrderReleaser.ReleaseBatchAsync`)

```csharp
var orders = await db.Orders.Include(o => o.Items)
    .Where(o => o.Status == OrderStatus.Pending && o.ExpiresAt <= now)   // index (status, expires_at)
    .OrderBy(o => o.ExpiresAt).Take(batchSize)                           // theo lô
    .ToListAsync(ct);
var inventories = await db.TicketInventory.Where(t => ids.Contains(t.TicketTypeId)).ToDictionaryAsync(t => t.TicketTypeId, ct);   // tránh N+1
foreach (var order in orders)
{
    // thiếu tồn kho → LogError + continue (không ném cả lô — job sẽ kẹt mãi ở đơn hỏng)
    order.Expire(now);
    foreach (var item in order.Items) inventories[item.TicketTypeId].Release(item.Quantity);
}
await db.SaveChangesAsync(ct);                                           // một transaction
```

| Nguyên tắc | Lý do |
|---|---|
| Truy vấn có index `(status, expires_at)` | `WHERE status = 'Pending' AND expires_at <= now ORDER BY expires_at LIMIT 100` không quét bảng |
| Theo lô (`BatchSize` 100) | Transaction nhỏ, khóa ít; còn thì lượt sau làm tiếp |
| Idempotent | `order.Expire(now)` chỉ nhận đơn `Pending` đã quá hạn → chạy lại không hỏng |
| Một `SaveChanges` cho cả lượt | Đơn `Expired` và vé trả về cùng thành công hoặc cùng hủy |
| Bản ghi hỏng → log + bỏ qua | Không kẹt cả job ở một bản ghi |
| `TimeProvider` | Test được thời gian |
| Chu kỳ theo yêu cầu | US-03 "trong vòng 1 phút" → 30 giây |

**Ví dụ** (đã thử, chu kỳ 10 giây): 3 đơn quá hạn + 2 đơn còn hạn 5 phút, mỗi đơn 2 vé → 8 giây sau `Released 3 expired orders`; `reserved` **10 → 4**, `available` 90 → 96; 2 đơn còn hạn vẫn `Pending`.

**Lưu ý** — Giao diện không chờ job: đơn có `expires_at` đã qua thì hiển thị "hết hạn" ngay cả khi job chưa chạy.

→ README [2.E](README.md#e-thiết-kế-job-dọn-dữ-liệu-hết-hạn-buổi-46)

## 6. Nhiều instance cùng chạy job

**Là gì** — Hosted service nằm trong process → mỗi instance một bản job → **cùng lúc quét cùng nhóm dữ liệu**, không tự chia việc.

**Ví dụ** (đã thử: 2 instance 5290 / 5291, 40 đơn quá hạn)

| Instance | Kết quả |
|---|---|
| 5290 | `Released 40 expired orders` |
| 5291 | `DbUpdateConcurrencyException: … expected to affect 1 row(s), but actually affected 0 row(s)` → rollback cả lượt, log lỗi, chờ lượt sau |
| DB cuối | 40 `Expired`, `reserved = 0` — **không** nhả hai lần |

Nhờ `TicketInventory.Version` (cột `xmin`, optimistic concurrency) + một transaction: `UPDATE … WHERE xmin = <cũ>` không khớp dòng nào → cả lượt rollback. Không có token này → lost update (instance chậm ghi đè `reserved` bằng giá trị tính từ dữ liệu cũ).

| Cách tránh làm trùng | Ghi chú |
|---|---|
| Optimistic concurrency (`xmin`) + một transaction (đang có) | Đúng dữ liệu, nhưng làm rồi bỏ |
| `SELECT … FOR UPDATE SKIP LOCKED` | Mỗi instance khóa và lấy phần khác nhau — chia việc thật |
| Chỉ một instance / worker riêng chạy job | Đơn giản; instance đó chết thì job dừng |
| Distributed lock (Redis, `pg_advisory_lock`) | Một instance giữ khóa mỗi lượt |
| Hangfire / Quartz cluster | Thư viện lo khóa, lịch, thử lại, dashboard |

```sql
-- SKIP LOCKED (minh họa, chưa chạy trong bài): trong một transaction
SELECT * FROM booking.orders
WHERE status = 'Pending' AND expires_at <= now()
ORDER BY expires_at
LIMIT 100
FOR UPDATE SKIP LOCKED;
```

→ README [2.F](README.md#f-nhiều-instance-cùng-chạy-job-buổi-46)

## 7. Hàng đợi nền trong process (Channel)

**Là gì** — Mẫu "queued background tasks" của tài liệu Microsoft: request ghi việc vào `Channel<T>`, một `BackgroundService` đọc ra xử lý → request trả về nhanh. *(Không có trong bài lab; bổ sung vì hay hỏi.)*

**Cú pháp**

```csharp
builder.Services.AddSingleton(Channel.CreateBounded<int>(new BoundedChannelOptions(100) { FullMode = BoundedChannelFullMode.Wait }));
builder.Services.AddHostedService<EmailWorker>();

// endpoint
await channel.Writer.WriteAsync(orderId, ct);

// worker
protected override async Task ExecuteAsync(CancellationToken stoppingToken)
{
    await foreach (var orderId in channel.Reader.ReadAllAsync(stoppingToken))
    {
        try { /* scope mới, xử lý */ }
        catch (Exception ex) { logger.LogError(ex, "Send email failed for {OrderId}", orderId); }
    }
}
```

**Lưu ý** — Hàng đợi nằm trong RAM: app tắt / sập là **mất** việc chưa xử lý. Việc không được mất → Hangfire (lưu DB) hoặc message broker. Dùng bounded channel để không phình RAM.

## 8. Hangfire: thành phần và cách lưu job

**Là gì** — Thư viện job nền **lưu job trong storage** (SQL Server, PostgreSQL, Redis…): thử lại tự động, cron, chạy một lần dù nhiều server, dashboard.

**Sơ đồ**

```mermaid
flowchart LR
    C["Client: Enqueue, Schedule, AddOrUpdate"] --> S[("PostgreSQL schema hangfire - 12 bảng")]
    SV["Server: worker trong app"] -- "lấy job, khóa" --> S
    SV --> J["Job: DailySalesReportJob.RunAsync"]
    D["Dashboard /hangfire"] -- "đọc trạng thái" --> S
```

| Thành phần | Vai trò |
|---|---|
| **Storage** | Lần đầu tự cài **12 bảng** trong schema `hangfire` (`job`, `state`, `jobqueue`, `jobparameter`, `hash`, `set`, `lock`, `server`…) — đã thử |
| **Server** (`AddHangfireServer`) | Một hosted service; worker hỏi hàng đợi (`QueuePollInterval` 15 giây với PostgreSQL), lấy job, chạy |
| **Client** | `IBackgroundJobClient` (job một lần), `IRecurringJobManager` (định kỳ) — ghi vào storage, có thể ở app khác server |
| **Dashboard** | Trang web đọc storage: job chờ / chạy / lỗi / thành công, recurring, **Trigger now** |

**Job được lưu thế nào** — lưu **lời gọi method** (class, method, kiểu tham số, **giá trị tham số dạng JSON**), không lưu code (đã thử, cột `hangfire.job.invocationdata`):

```json
{"Type": "LabJobs, HfLab", "Method": "Ok",
 "Arguments": "[\"{\"Id\":7,\"Title\":\"Concert\",\"Total\":1600000.0}\",null]",
 "ParameterTypes": "[\"Order, HfLab\",\"System.Threading.CancellationToken, mscorlib\"]"}
```

| Điểm | Hệ quả |
|---|---|
| Tham số serialize lúc enqueue | Truyền **id**, không truyền entity (dữ liệu cũ, DB phình, đổi class là vỡ, lộ dữ liệu) |
| Class tạo qua DI, **một scope mỗi lần chạy** | Tiêm `DbContext` được; class không cần tham chiếu Hangfire |
| `CancellationToken.None` lúc đăng ký | Lúc chạy thay bằng token thật, hủy khi server tắt (đã thử `CanBeCanceled = True`) |
| Đổi tên / tham số method khi còn job cũ | Job cũ lỗi lúc chạy → đổi có kế hoạch |

→ README [2.G](README.md#g-vì-sao-cần-hangfire-buổi-47), [2.H](README.md#h-các-thành-phần-buổi-47), [2.J](README.md#j-job-được-lưu-thế-nào-buổi-47)

## 9. Các loại job Hangfire, cron, múi giờ

**Cú pháp**

```csharp
// Fire-and-forget: chạy càng sớm càng tốt
jobs.Enqueue<EmailSender>(s => s.SendOrderConfirmedAsync(orderId, CancellationToken.None));

// Delayed: chạy sau một khoảng
jobs.Schedule<ReminderJob>(j => j.RemindAsync(orderId), TimeSpan.FromHours(24));

// Continuation: chạy sau khi job cha thành công
jobs.ContinueJobWith<Notifier>(parentJobId, n => n.NotifyAsync(orderId));

// Recurring: id cố định → gọi mỗi lần khởi động chỉ cập nhật, không tạo trùng
recurring.AddOrUpdate<DailySalesReportJob>(
    "daily-sales-report",
    job => job.RunAsync(CancellationToken.None),
    "0 23 * * *",
    new RecurringJobOptions { TimeZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh") });
recurring.Trigger("daily-sales-report");          // chạy ngay, không đổi lịch kế tiếp
recurring.RemoveIfExists("daily-sales-report");   // không ném lỗi nếu không có
```

| Cron (`phút giờ ngày tháng thứ`) | Nghĩa |
|---|---|
| `0 23 * * *` | 23:00 mỗi ngày |
| `*/15 * * * *` | Mỗi 15 phút |
| `0 9 * * 1` | 9:00 thứ Hai |
| `0 0 1 * *` | 0:00 ngày 1 mỗi tháng |
| `Cron.Daily(23)`, `Cron.Hourly()`, `Cron.Minutely()` | Hàm có sẵn |

**Ví dụ** (đã thử) — Không đặt `TimeZone` → cron hiểu theo **UTC** → `0 23 * * *` chạy lúc **6:00 sáng** hôm sau ở VN. Đặt `Asia/Ho_Chi_Minh` → `NextExecution` = **16:00 UTC** (= 23:00 giờ VN).

**Lưu ý**
- Server kiểm tra recurring job theo **phút** → chu kỳ nhỏ nhất 1 phút; dưới 1 phút dùng `BackgroundService`.
- 1.8: tham số `timeZone` / `queue` tùy chọn kiểu cũ đã deprecated → dùng `RecurringJobOptions` và overload có `queue` tường minh; method không truyền id recurring đã obsolete.
- `TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh")` dùng id IANA, chạy được trên Windows từ .NET 6 (ICU).

→ README [2.I](README.md#i-các-loại-job-buổi-47)

## 10. Lỗi, thử lại, server chết, at-least-once

**Ví dụ** (đã thử)

| Tình huống | Hangfire |
|---|---|
| Job ném exception | `Failed → Scheduled → Enqueued` lại; chờ tăng dần (25 giây, 20 giây, 101 giây…), mặc định **10 lần**; **app không tắt** (khác `BackgroundService`) |
| `[AutomaticRetry(Attempts = 2)]` | 3 lần chạy (1 + 2 thử lại) rồi dừng ở `Failed`; Requeue trên dashboard |
| Tắt cứng server khi job đang chạy | Kẹt `Processing`; sau 1 phút server khác **chưa** lấy — chờ `InvisibilityTimeout` (**30 phút** với PostgreSQL) mới chạy lại |
| 2 server, recurring mỗi phút | Mỗi phút **đúng một lần** (`08:52 s1, 08:53 s2, 08:54 s2`) |

**Sơ đồ**

```mermaid
stateDiagram-v2
    [*] --> Enqueued
    Enqueued --> Processing
    Processing --> Succeeded
    Processing --> Failed
    Failed --> Scheduled: còn lượt thử lại
    Scheduled --> Enqueued: hết thời gian chờ
    Failed --> [*]: hết lượt
    Succeeded --> [*]
```

**Lưu ý**
- Thời gian chờ thử lại có thành phần ngẫu nhiên → lần sau có thể ngắn hơn lần trước (25 → 20 giây ở trên).
- Hangfire đảm bảo **ít nhất một lần** (at-least-once) → job phải **idempotent**: báo cáo chỉ đọc + log thì chạy lại vô hại; gửi email / trừ tiền phải kiểm "đã làm chưa" (bảng log, khóa duy nhất, idempotency key).
- `[DisableConcurrentExecution(timeoutInSeconds)]` chặn hai lần chạy **cùng lúc** của cùng job (khóa phân tán trong storage).
- Tắt êm server → job đang chạy nhận token hủy và được trả về hàng đợi.

→ README [2.K](README.md#k-lỗi-thử-lại-server-chết-buổi-47)

## 11. Quartz.NET

**Là gì** — Thư viện lập lịch (Apache 2.0): **job** (`IJob`), **trigger** (cron / simple), **scheduler**; job store trong RAM hoặc DB (ADO.NET, có clustering). *(Không làm lab; bổ sung để so sánh.)*

**Cú pháp**

```csharp
builder.Services.AddQuartz(q =>
{
    var key = new JobKey("daily-sales-report");
    q.AddJob<DailySalesReportQuartzJob>(o => o.WithIdentity(key));
    q.AddTrigger(t => t.ForJob(key)
        .WithCronSchedule("0 0 23 * * ?", x => x.InTimeZone(TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh"))));
});
builder.Services.AddQuartzHostedService(o => o.WaitForJobsToComplete = true);

[DisallowConcurrentExecution]
public class DailySalesReportQuartzJob : IJob
{
    public Task Execute(IJobExecutionContext context) => Task.CompletedTask;
}
```

| | Hangfire | Quartz.NET |
|---|---|---|
| Mạnh ở | Job "fire-and-forget" lưu DB, retry sẵn, **dashboard sẵn** | Lịch phức tạp (calendar ngày lễ, misfire policy), cron có **giây** |
| Cron | 5 trường (phút) | 6–7 trường (giây … năm), `?` cho ngày / thứ |
| Retry tự động | Có (`AutomaticRetry`) | Không có sẵn, tự làm |
| License | LGPL v3 (core), Pro trả phí | Apache 2.0 |

**Lưu ý** — Cron Quartz khác cron Unix: trường đầu là **giây**, `0 0 23 * * ?` = 23:00 mỗi ngày.

---

## 12. TicketHub: job nhả vé hết hạn

**Là gì** — `ExpiredOrderReleaseJob` (`BackgroundService`) mỗi 30 giây nhả vé của đơn `Pending` quá hạn; logic một lượt ở `ExpiredOrderReleaser` (Scoped: DbContext + `TimeProvider`).

| File | Nội dung |
|---|---|
| `Booking.Infrastructure/Jobs/ExpiredOrderReleaseOptions.cs` | `Interval` 30 giây, `BatchSize` 100, section `Booking:ExpiredOrderRelease` |
| `ExpiredOrderReleaser` | Truy vấn theo lô → `Expire` + `Release` → một `SaveChanges` |
| `ExpiredOrderReleaseJob` | `PeriodicTimer` + `do / while`, scope mỗi lượt, `try / catch` từng lượt |
| `BookingModule` | `AddScoped<ExpiredOrderReleaser>()`, `AddHostedService<ExpiredOrderReleaseJob>()` |

```json
// appsettings.Development.json — chạy nhanh khi thử
"Booking": { "ExpiredOrderRelease": { "Interval": "00:00:10" } }
```

**Kết quả đo** — xem [5](#5-thiết-kế-job-dọn-dữ-liệu-hết-hạn) (3 đơn quá hạn, `reserved` 10 → 4) và [6](#6-nhiều-instance-cùng-chạy-job) (2 instance, 40 đơn).

**Lưu ý** — Endpoint dev `POST /api/dev/booking/orders` dùng trong buổi 46 **đã bỏ ở #110**; giờ thử bằng đơn giữ vé thật (`POST /api/orders`) rồi chờ quá hạn.

→ README [3.A](README.md#a-job-nhả-vé-hết-hạn--tickethub-buổi-46)

## 13. Cài Hangfire với PostgreSQL

**Cú pháp**

```bash
dotnet add package Hangfire.AspNetCore --version 1.8.25
dotnet add package Hangfire.PostgreSql --version 1.21.1
dotnet add package Newtonsoft.Json --version 13.0.4      # Hangfire.Core kéo 11.0.1 có lỗ hổng (NU1903)
dotnet list package --vulnerable --include-transitive    # soát gói kéo theo
```

```csharp
builder.Services.AddHangfire(config => config
    .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
    .UseSimpleAssemblyNameTypeSerializer()
    .UseRecommendedSerializerSettings()
    .UsePostgreSqlStorage(options => options.UseNpgsqlConnection(hangfireConnectionString)));
builder.Services.AddHangfireServer();                    // worker — một hosted service

if (app.Environment.IsDevelopment())
{
    app.UseHangfireDashboard("/hangfire");
}
```

**Ví dụ** — lần đầu chạy (đã thử):

```text
Start installing Hangfire SQL objects...
Hangfire SQL objects installed.
Starting Hangfire Server using job storage: 'PostgreSQL Server: Host: localhost, DB: tickethub, Schema: hangfire'
    Queue poll interval: 00:00:15.   Invisibility timeout: 00:30:00.   Worker count: 20
```

**Lưu ý**
- `hangfireConnectionString` mặc định chung DB TicketHub; đặt `ConnectionStrings:Hangfire` để tách DB.
- Worker count mặc định `Math.Min(Environment.ProcessorCount * 5, 20)` → đổi bằng `AddHangfireServer(o => o.WorkerCount = …)`.

→ README [3.B](README.md#b-báo-cáo-doanh-số-hằng-ngày--tickethub-buổi-47), [2.L](README.md#l-bảo-mật-license-lỗ-hổng-buổi-47)

## 14. TicketHub: báo cáo doanh số hằng ngày

**Là gì** — `DailySalesReportJob` (Scoped, đăng ký trong `BookingModule`) chạy 23:00 giờ VN: đơn `Confirmed` trong ngày → nhóm theo hạng vé → log từng dòng + dòng tổng.

**Cú pháp**

```csharp
public class DailySalesReportJob(BookingDbContext db, TimeProvider time, ILogger<DailySalesReportJob> logger)
{
    public async Task RunAsync(CancellationToken ct)
    {
        // "hôm nay" giờ VN → [fromUtc, toUtc)
        var lines = await db.Orders.AsNoTracking()
            .Where(o => o.Status == OrderStatus.Confirmed && o.CreatedAt >= fromUtc && o.CreatedAt < toUtc)
            .SelectMany(o => o.Items)
            .GroupBy(i => new { i.TicketTypeId, i.TicketTypeName })
            .Select(g => new { g.Key.TicketTypeName, Tickets = g.Sum(i => i.Quantity), Revenue = g.Sum(i => i.UnitPrice * i.Quantity) })
            .ToListAsync(ct);
        // log từng dòng + tổng
    }
}
```

**Ví dụ** (đã thử)

| Dữ liệu | Báo cáo |
|---|---|
| Đơn đã trả: VIP 2 + Thường 3; VIP 1 · Đơn `Pending`: Thường 4 (VIP 500.000, Thường 200.000) | `VIP 3 tickets, 1500000 VND` · `Thuong 3 tickets, 600000 VND` · `total 6 tickets, 2100000 VND` — `Pending` **không** tính |

**Lưu ý** — Khoảng ngày nửa mở `[from, to)`, không `<=` (đơn lúc 0:00 bị tính hai ngày). Thử: `/hangfire` → **Recurring Jobs** → **Trigger now** → **Jobs / Succeeded** + log `Sales ...`.

→ README [3.B](README.md#b-báo-cáo-doanh-số-hằng-ngày--tickethub-buổi-47)

## 15. Dashboard và bảo mật

**Là gì** — Dashboard mặc định chỉ cho request **từ chính máy chạy app** (`LocalRequestsOnlyAuthorizationFilter`). Dashboard lộ tham số job (có thể chứa dữ liệu khách), cho xóa / chạy lại job → production phải tự kiểm quyền hoặc không mở. TicketHub chỉ mở ở Development.

**Cú pháp**

```csharp
public class AdminDashboardFilter : IDashboardAuthorizationFilter
{
    public bool Authorize(DashboardContext context)
    {
        var http = context.GetHttpContext();
        return http.User.Identity?.IsAuthenticated == true && http.User.IsInRole("admin");
    }
}

app.UseHangfireDashboard("/hangfire", new DashboardOptions { Authorization = [new AdminDashboardFilter()] });
```

| Tab | Xem gì |
|---|---|
| Jobs | Enqueued / Scheduled / Processing / Succeeded / Failed |
| Retries | Job đang chờ thử lại |
| Recurring Jobs | Cron, múi giờ, lần chạy tới / trước, **Trigger now** |
| Servers | Server đang sống, số worker |

**Lưu ý** — Cách khác: `app.MapHangfireDashboard("/hangfire").RequireAuthorization("AdminPolicy")` dùng policy ASP.NET Core (vẫn nên đặt `Authorization = []` để bỏ filter local mặc định).

→ README [2.L](README.md#l-bảo-mật-license-lỗ-hổng-buổi-47)

---

## 16. Chọn công cụ chạy nền

**Sơ đồ**

```mermaid
flowchart TD
    A["Việc chạy nền"] --> B{"Chu kỳ dưới 1 phút / vòng lặp liên tục?"}
    B -- "Có" --> BS["BackgroundService"]
    B -- "Không" --> C{"Cần lưu, thử lại, cron, dashboard, chạy 1 lần dù nhiều instance?"}
    C -- "Có" --> HF["Hangfire / Quartz"]
    C -- "Không, mất một lượt không sao" --> BS
    A --> D{"Phát sinh từ sự kiện giữa service?"}
    D -- "Có" --> MQ["Message broker"]
```

| Nhu cầu | `BackgroundService` | Hangfire |
|---|---|---|
| App deploy / sập giữa chừng | Lượt đó mất | Job nằm trong DB, chạy lại |
| Lỗi | Tự `try / catch`, chờ lượt sau | **Tự thử lại**, chờ tăng dần |
| Lịch "23:00 mỗi ngày giờ VN" | Tự tính | **Cron + `TimeZone`** |
| Nhiều instance | Tự lo (`xmin`, lock) | Mỗi lần hẹn chạy **một lần** |
| Xem đã chạy chưa, lỗi gì | Đọc log | **Dashboard** + lịch sử trạng thái |
| Hẹn chạy một lần sau N giờ | Mất khi khởi động lại | `BackgroundJob.Schedule` |
| Chu kỳ dưới 1 phút | Có | Không (nhỏ nhất 1 phút) |
| Phụ thuộc | Không | Thư viện + storage |

| Công cụ | Hợp với | TicketHub |
|---|---|---|
| `BackgroundService` | Vòng lặp nhanh trong app, mất một lượt không sao | Nhả vé hết hạn mỗi 30 giây |
| `Channel<T>` + `BackgroundService` | Việc nhỏ đẩy từ request, mất khi sập chấp nhận được | — |
| **Hangfire** | Job cần lưu, thử lại, cron, dashboard; dùng DB sẵn có | Báo cáo doanh số 23:00 giờ VN |
| Quartz.NET | Lịch phức tạp (ngày lễ, misfire policy), cron giây | — |
| Kubernetes CronJob | Job tách khỏi API thành chương trình riêng | #73 |
| Message broker | Việc phát sinh từ sự kiện, nhiều service xử lý | Email khi đơn `Confirmed` (#64–65) |

→ README [2.G](README.md#g-vì-sao-cần-hangfire-buổi-47), [2.M](README.md#m-chọn-công-cụ-chạy-nền-buổi-47)

## 17. Bảng cấu hình và mặc định

**Host (`HostOptions`)**

| Cấu hình | Mặc định | Ghi chú |
|---|---|---|
| `BackgroundServiceExceptionBehavior` | `StopHost` (từ .NET 6) | `Ignore` → job chết lặng lẽ |
| `ShutdownTimeout` | 30 giây (từ .NET 6) | Thời gian chờ các hosted service dừng |
| `ServicesStartConcurrently` / `ServicesStopConcurrently` | `false` (.NET 8+) | Khởi động / dừng song song |

**Hangfire**

| Cấu hình | Mặc định | Ghi chú |
|---|---|---|
| `AutomaticRetry.Attempts` | 10 | `[AutomaticRetry(Attempts = n)]` trên method / class hoặc filter toàn cục |
| `BackgroundJobServerOptions.WorkerCount` | `Math.Min(ProcessorCount * 5, 20)` | Lab: 20 |
| `QueuePollInterval` (PostgreSQL) | 15 giây (log lab) | Độ trễ tối đa trước khi worker thấy job mới |
| `InvisibilityTimeout` (PostgreSQL) | 30 phút (log lab) | Job kẹt `Processing` khi server chết chờ ngần này |
| `RecurringJobOptions.TimeZone` | UTC | Luôn đặt giờ VN cho lịch theo giờ địa phương |
| `DashboardOptions.Authorization` | `LocalRequestsOnlyAuthorizationFilter` | Production tự viết filter |
| Cron nhỏ nhất | 1 phút | Server kiểm tra recurring theo phút |

**TicketHub**

| Cấu hình | Giá trị |
|---|---|
| `Booking:ExpiredOrderRelease:Interval` | 30 giây |
| `Booking:ExpiredOrderRelease:BatchSize` | 100 |
| Recurring `daily-sales-report` | `0 23 * * *`, `Asia/Ho_Chi_Minh` |

## 18. Bẫy hay gặp

| Triệu chứng | Nguyên nhân | Cách sửa | README |
|---|---|---|---|
| Dev: `Cannot consume scoped service … from singleton` / Prod: DbContext phình, dữ liệu cũ | Tiêm `DbContext` vào hosted service | `IServiceScopeFactory`, scope mỗi lượt | [4.A](README.md#a-tiêm-dbcontext--service-scoped-vào-hosted-service-buổi-46) |
| Cả app tắt (`StopHost`) | Exception thoát `ExecuteAsync` / `throw` trong `catch` | `try / catch` từng lượt, log, không throw | [4.B](README.md#b-để-exception-thoát-khỏi-executeasync-buổi-46) |
| Tắt app chậm, job bị cắt giữa lượt | Bỏ qua `stoppingToken` | Truyền token cho timer / DB, `break` khi hủy | [4.C](README.md#c-bỏ-qua-stoppingtoken-buổi-46) |
| Transaction lớn, khóa lâu, hết RAM | Xử lý "tất cả" một lượt | Theo lô + `OrderBy` + index | [4.D](README.md#d-một-lượt-xử-lý-tất-cả-buổi-46) |
| Job kẹt mãi ở một bản ghi | Ném lỗi cho cả lô vì một bản ghi hỏng | Bỏ qua riêng bản ghi + log | [5](#5-thiết-kế-job-dọn-dữ-liệu-hết-hạn) |
| Làm trùng, email hai lần, `DbUpdateConcurrencyException` | Quên nhiều instance | Idempotent + `xmin` / `SKIP LOCKED` / lock / một nơi chạy | [4.E](README.md#e-quên-nhiều-instance-buổi-46) |
| Đơn quá hạn chờ thêm một chu kỳ sau khi app lên | `while (await timer…)` thay `do / while` | `do { … } while (…)` | [4](#4-chạy-định-kỳ-periodictimer) |
| Mất lượt khi deploy, không có lịch sử | `BackgroundService` cho việc bắt buộc | Hangfire / Quartz / hàng đợi | [4.F](README.md#f-dùng-backgroundservice-cho-việc-bắt-buộc-phải-chạy-buổi-46) |
| Báo cáo "23:00" chạy lúc 6:00 sáng | Quên `TimeZone` (cron theo UTC) | `RecurringJobOptions.TimeZone` | [4.G](README.md#g-quên-timezone-cho-recurring-job-buổi-47) |
| Job dùng dữ liệu cũ, DB phình | Truyền entity / object làm tham số | Truyền id | [4.H](README.md#h-truyền-entity--object-lớn-làm-tham-số-job-buổi-47) |
| Email / trừ tiền hai lần | Job không idempotent (at-least-once) | Kiểm "đã làm chưa", khóa duy nhất | [4.I](README.md#i-job-không-idempotent-buổi-47) |
| Người lạ xem / xóa / chạy lại job | Dashboard công khai | `IDashboardAuthorizationFilter` hoặc không mở | [4.J](README.md#j-mở-dashboard-công-khai-buổi-47) |
| Cảnh báo NU1903 khi build | `Hangfire.Core` kéo `Newtonsoft.Json` 11.0.1 | `PackageReference` 13.0.4, soát `--vulnerable --include-transitive` | [4.K](README.md#k-bỏ-qua-cảnh-báo-lỗ-hổng-của-gói-phụ-thuộc-buổi-47) |
| Job cũ trong hàng đợi `Failed` sau deploy | Đổi tên / tham số method job | Giữ method cũ tới khi hàng đợi hết | [4.L](README.md#l-đổi-tên--tham-số-method-job-khi-còn-job-cũ-buổi-47) |
| Doanh số sai, đơn tính hai ngày | Tính cả `Pending`, khoảng ngày `<=` | Chỉ `Confirmed`, `[from, to)` | [14](#14-tickethub-báo-cáo-doanh-số-hằng-ngày) |
| Job kẹt `Processing` rất lâu sau khi server chết | Chờ `InvisibilityTimeout` 30 phút | Tắt êm; chấp nhận hoặc chỉnh timeout; job idempotent | [2.K](README.md#k-lỗi-thử-lại-server-chết-buổi-47) |
| Việc trong `Channel` mất khi app restart | Hàng đợi nằm trong RAM | Việc quan trọng → Hangfire / broker | [7](#7-hàng-đợi-nền-trong-process-channel) |

## 19. Câu hỏi phỏng vấn

1. **`IHostedService` và `BackgroundService` khác nhau thế nào?** `IHostedService` có `StartAsync` / `StopAsync` — việc một lần lúc khởi động / tắt. `BackgroundService` cài sẵn hai hàm đó, mình chỉ viết `ExecuteAsync` — việc liên tục / định kỳ. Đăng ký `AddHostedService<T>()`. → [1](#1-ihostedservice-và-backgroundservice)
2. **Hosted service có lifetime gì? Tiêm `DbContext` được không?** Singleton; `DbContext` Scoped → captive dependency (Dev báo lỗi lúc khởi động). Tiêm `IServiceScopeFactory`, `CreateScope()` mỗi lượt. → [3](#3-di-job-là-singleton-scope-mỗi-lượt)
3. **Exception thoát `ExecuteAsync` thì sao?** Từ .NET 6 mặc định `StopHost` → cả app tắt (đã thử). `Ignore` thì job chết lặng lẽ. Đúng: `try / catch` từng lượt. → [2](#2-vòng-đời-trên-net-10-và-hostoptions)
4. **.NET 10 thay đổi gì ở `BackgroundService`?** Toàn bộ `ExecuteAsync` chạy trên thread nền; trước đây phần đồng bộ trước `await` đầu chạy trên luồng khởi động và chặn các service khác (đã thử: `Thread.Sleep(8000)` không chặn cổng). → [2](#2-vòng-đời-trên-net-10-và-hostoptions)
5. **Viết job định kỳ chắc chắn cần gì?** `PeriodicTimer` + `do / while`, scope mỗi lượt, `try / catch` không throw, tôn trọng `stoppingToken`, theo lô + index, một transaction, idempotent, bỏ qua bản ghi hỏng. → [4](#4-chạy-định-kỳ-periodictimer), [5](#5-thiết-kế-job-dọn-dữ-liệu-hết-hạn)
6. **`PeriodicTimer`, `Task.Delay`, `System.Threading.Timer` khác nhau?** `PeriodicTimer` async, nhịp đều, không chồng lượt; `Task.Delay` nhịp trôi (interval + xử lý); `Timer` callback có thể chồng nhau. → [4](#4-chạy-định-kỳ-periodictimer)
7. **Vì sao phải tôn trọng `stoppingToken`?** App tắt → token hủy, host chỉ chờ `ShutdownTimeout` (30 giây); bỏ qua → tắt chậm và job bị cắt ngang giữa lượt. → [2](#2-vòng-đời-trên-net-10-và-hostoptions)
8. **Chạy 2 instance thì job nền gặp gì? Xử lý thế nào?** Mỗi instance một bản job, cùng quét cùng dữ liệu. Lab: một bên nhả 40 đơn, bên kia `DbUpdateConcurrencyException` (`xmin`) và rollback. Cách: concurrency token + transaction, `SKIP LOCKED`, distributed lock, một worker riêng, Hangfire. → [6](#6-nhiều-instance-cùng-chạy-job)
9. **Làm sao trả response ngay rồi xử lý việc nặng sau?** `Channel<T>` + `BackgroundService` (mất khi sập) hoặc Hangfire `Enqueue` / message broker (bền). → [7](#7-hàng-đợi-nền-trong-process-channel)
10. **Hangfire là gì, khác `BackgroundService` ở đâu?** Lưu job trong storage, retry tự động, cron + múi giờ, chạy một lần dù nhiều server, dashboard; đổi lại phụ thuộc thư viện / storage và cron nhỏ nhất 1 phút. → [8](#8-hangfire-thành-phần-và-cách-lưu-job), [16](#16-chọn-công-cụ-chạy-nền)
11. **Các loại job Hangfire?** Fire-and-forget `Enqueue`, delayed `Schedule`, continuation `ContinueJobWith`, recurring `AddOrUpdate` (id cố định, khởi động lại chỉ cập nhật). → [9](#9-các-loại-job-hangfire-cron-múi-giờ)
12. **Cron `0 23 * * *` mà chạy lúc 6:00 sáng — vì sao?** Không đặt `TimeZone` → UTC; 23:00 UTC = 6:00 VN. Sửa bằng `RecurringJobOptions.TimeZone`. → [9](#9-các-loại-job-hangfire-cron-múi-giờ)
13. **Vì sao tham số job Hangfire nên là id?** Tham số serialize thành JSON lúc enqueue → entity bị chụp cũ, DB phình, đổi class là vỡ, lộ dữ liệu. → [8](#8-hangfire-thành-phần-và-cách-lưu-job)
14. **Job Hangfire lỗi hoặc server chết thì sao? Vì sao phải idempotent?** Lỗi → retry chờ tăng dần, mặc định 10 lần, app không tắt; server chết → kẹt `Processing` tới `InvisibilityTimeout` (30 phút) rồi chạy lại → at-least-once → idempotent. → [10](#10-lỗi-thử-lại-server-chết-at-least-once)
15. **Nhiều server Hangfire thì recurring chạy mấy lần? Chặn chạy song song thế nào?** Mỗi lần hẹn một lần (khóa trong storage, đã thử 2 server); `[DisableConcurrentExecution]` chặn hai lần chạy cùng lúc của một job. → [10](#10-lỗi-thử-lại-server-chết-at-least-once)
16. **Bảo vệ Hangfire Dashboard ở production?** Mặc định chỉ local; tự viết `IDashboardAuthorizationFilter` (đăng nhập + role) hoặc `RequireAuthorization`, hoặc không mở. → [15](#15-dashboard-và-bảo-mật)
17. **Hangfire và Quartz.NET khác nhau?** Hangfire: retry + dashboard sẵn, cron 5 trường, LGPL / Pro. Quartz: lịch phức tạp, misfire, cron có giây, clustering ADO.NET, Apache 2.0, không dashboard / retry sẵn. → [11](#11-quartznet)
18. **Khi nào dùng `BackgroundService`, Hangfire / Quartz, message broker, K8s CronJob?** Vòng lặp / dưới 1 phút / mất lượt không sao → `BackgroundService`; cần lưu, retry, cron, dashboard → Hangfire / Quartz; việc từ sự kiện giữa service → broker; job tách khỏi API → CronJob. → [16](#16-chọn-công-cụ-chạy-nền)
19. **License Hangfire?** Core LGPL v3 — dùng làm thư viện trong app thương mại được; Hangfire Pro trả phí (batch, Redis storage…); `Hangfire.PostgreSql` LGPL v3 (cộng đồng). → [15](#15-dashboard-và-bảo-mật)

## 20. Nguồn

- Background tasks with hosted services in ASP.NET Core: https://learn.microsoft.com/en-us/aspnet/core/fundamentals/host/hosted-services
- Worker Services in .NET: https://learn.microsoft.com/en-us/dotnet/core/extensions/workers
- Breaking change .NET 10 — BackgroundService runs all of ExecuteAsync as a Task: https://learn.microsoft.com/en-us/dotnet/core/compatibility/extensions/10.0/backgroundservice-executeasync-task
- Breaking change .NET 6 — unhandled exceptions from BackgroundService: https://learn.microsoft.com/en-us/dotnet/core/compatibility/core-libraries/6.0/hosting-exception-handling
- `HostOptions`: https://learn.microsoft.com/en-us/dotnet/api/microsoft.extensions.hosting.hostoptions · `PeriodicTimer`: https://learn.microsoft.com/en-us/dotnet/api/system.threading.periodictimer
- Hangfire documentation: https://docs.hangfire.io/ · recurring jobs: https://docs.hangfire.io/en/latest/background-methods/performing-recurrent-tasks.html · dashboard authorization: https://docs.hangfire.io/en/latest/configuration/using-dashboard.html
- Hangfire 1.8.0 release notes: https://www.hangfire.io/blog/2023/04/28/hangfire-1.8.0.html · license: https://www.hangfire.io/licensing.html
- Hangfire.PostgreSql: https://github.com/hangfire-postgres/Hangfire.PostgreSql
- Quartz.NET: https://www.quartz-scheduler.net/documentation/
