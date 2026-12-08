# Task Scheduling — BackgroundService và Hangfire — Sổ tay tra cứu (Mục 21)

> Ôn nhanh: lý thuyết ngắn, cú pháp, ví dụ, sơ đồ. Bài học chi tiết và thực hành: [README.md](README.md). Code thật: repo `D:\MyData\MyProjects\TicketHub` (`Booking.Infrastructure/Jobs/`).
>
> Phiên bản: .NET 10, `Hangfire.AspNetCore` 1.8.25, `Hangfire.PostgreSql` 1.21.1, `Newtonsoft.Json` 13.0.4.

## Mục lục

- [1. Chạy nền trong ASP.NET Core](#1-chạy-nền-trong-aspnet-core)
- [2. Vòng đời trên .NET 10](#2-vòng-đời-trên-net-10)
- [3. DI: scope mỗi lượt](#3-di-scope-mỗi-lượt)
- [4. Job định kỳ chắc chắn](#4-job-định-kỳ-chắc-chắn)
- [5. Nhiều instance](#5-nhiều-instance)
- [6. Hangfire: cài đặt](#6-hangfire-cài-đặt)
- [7. Các loại job, cron, múi giờ](#7-các-loại-job-cron-múi-giờ)
- [8. Job được lưu và chạy thế nào](#8-job-được-lưu-và-chạy-thế-nào)
- [9. Lỗi, server chết, nhiều server](#9-lỗi-server-chết-nhiều-server)
- [10. Dashboard và bảo mật](#10-dashboard-và-bảo-mật)
- [11. Chọn công cụ](#11-chọn-công-cụ)
- [12. Bẫy hay gặp](#12-bẫy-hay-gặp)
- [13. Câu hỏi phỏng vấn hay gặp](#13-câu-hỏi-phỏng-vấn-hay-gặp)

---

## 1. Chạy nền trong ASP.NET Core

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
| Hợp với | Việc một lần lúc khởi động / tắt | Việc liên tục / định kỳ |

Dùng cho: dọn dữ liệu hết hạn, consumer hàng đợi, worker Outbox, làm mới cache.

---

## 2. Vòng đời trên .NET 10

```mermaid
sequenceDiagram
    participant H as Host
    participant J as BackgroundService
    participant K as Kestrel
    H->>J: StartAsync
    J-->>H: trả về ngay, ExecuteAsync chạy nền
    H->>K: nhận request
    Note over J: mỗi Interval một lượt
    H->>J: StopAsync khi tắt
    J->>J: stoppingToken hủy, thoát
```

| Tình huống (đã thử) | Kết quả |
|---|---|
| `Thread.Sleep(8000)` trước `await` đầu | .NET 10 chạy cả `ExecuteAsync` trên thread nền → app vẫn mở cổng sau ~3 giây |
| Exception thoát `ExecuteAsync` | `BackgroundService failed` → `BackgroundServiceExceptionBehavior is configured to StopHost` → **cả app tắt** |
| App tắt | `stoppingToken` hủy; host chờ `ShutdownTimeout` (mặc định 30 giây) |

```csharp
builder.Services.Configure<HostOptions>(o =>
{
    o.BackgroundServiceExceptionBehavior = BackgroundServiceExceptionBehavior.Ignore;   // app sống, job chết lặng lẽ — không nên
    o.ShutdownTimeout = TimeSpan.FromSeconds(30);
});
```

---

## 3. DI: scope mỗi lượt

`AddHostedService` = Singleton; `DbContext` = Scoped → tiêm thẳng là captive dependency. Development báo lúc khởi động:

```text
Cannot consume scoped service 'TicketHub.Booking.Infrastructure.Persistence.BookingDbContext' from singleton 'Microsoft.Extensions.Hosting.IHostedService'.
```

```csharp
public class ExpiredOrderReleaseJob(IServiceScopeFactory scopeFactory, ...) : BackgroundService
{
    // mỗi lượt:
    using var scope = scopeFactory.CreateScope();
    var releaser = scope.ServiceProvider.GetRequiredService<ExpiredOrderReleaser>();   // DbContext mới
}
```

---

## 4. Job định kỳ chắc chắn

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

Một lượt (`ReleaseBatchAsync`):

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

| Câu hỏi | Trả lời |
|---|---|
| Lỗi thì sao? | `try / catch` từng lượt; bỏ qua bản ghi hỏng + log |
| Tắt app thì sao? | `stoppingToken` cho timer và DB, `break` |
| Chạy lại / chạy trùng thì sao? | Idempotent (domain `Expire` chỉ nhận `Pending`), `xmin` |

| Timer | Đặc điểm |
|---|---|
| `PeriodicTimer` | Async, nhịp đều, lượt sau không chồng lượt trước |
| `Task.Delay(interval, token)` | Nhịp trôi dần (interval + thời gian xử lý) |
| `System.Threading.Timer` | Callback có thể chồng nhau |

---

## 5. Nhiều instance

Mỗi instance một bản job → cùng quét cùng nhóm đơn. Đã thử 2 instance, 40 đơn quá hạn:

| Instance | Kết quả |
|---|---|
| A | `Released 40 expired orders` |
| B | `DbUpdateConcurrencyException` (xmin) → rollback cả lượt |
| DB | 40 `Expired`, `reserved = 0` — không nhả hai lần |

| Cách tránh làm trùng | Ghi chú |
|---|---|
| Optimistic concurrency (`xmin`) + một transaction | Đúng dữ liệu, làm thừa công |
| `FOR UPDATE SKIP LOCKED` | Chia việc thật |
| Chỉ một instance / worker riêng chạy job | Đơn giản, có điểm chết |
| Distributed lock (Redis, `pg_advisory_lock`) | Một instance giữ khóa mỗi lượt |
| Hangfire | Thư viện lo khóa |

```sql
-- SKIP LOCKED (minh họa, chưa chạy trong bài): mỗi instance khóa và lấy phần khác nhau, trong một transaction
SELECT * FROM booking.orders
WHERE status = 'Pending' AND expires_at <= now()
ORDER BY expires_at
LIMIT 100
FOR UPDATE SKIP LOCKED;
```

---

## 6. Hangfire: cài đặt

```bash
dotnet add package Hangfire.AspNetCore --version 1.8.25
dotnet add package Hangfire.PostgreSql --version 1.21.1
dotnet add package Newtonsoft.Json --version 13.0.4      # Hangfire.Core kéo 11.0.1 có lỗ hổng (NU1903)
```

```csharp
builder.Services.AddHangfire(config => config
    .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
    .UseSimpleAssemblyNameTypeSerializer()
    .UseRecommendedSerializerSettings()
    .UsePostgreSqlStorage(options => options.UseNpgsqlConnection(connectionString)));
builder.Services.AddHangfireServer();                    // worker — một hosted service

app.UseHangfireDashboard("/hangfire");                   // Development
```

Lần đầu chạy (đã thử):

```text
Start installing Hangfire SQL objects...
Hangfire SQL objects installed.
Starting Hangfire Server using job storage: 'PostgreSQL Server: Host: localhost, DB: tickethub, Schema: hangfire'
    Queue poll interval: 00:00:15.   Invisibility timeout: 00:30:00.   Worker count: 20
```

```mermaid
flowchart LR
    C["Client: Enqueue, AddOrUpdate"] --> S[("schema hangfire - 12 bảng")]
    SV["Server: 20 worker"] -- "lấy job, khóa" --> S
    SV --> J["DailySalesReportJob.RunAsync"]
    D["Dashboard /hangfire"] -- "đọc" --> S
```

---

## 7. Các loại job, cron, múi giờ

```csharp
jobs.Enqueue<EmailSender>(s => s.SendAsync(orderId, CancellationToken.None));      // chạy ngay
jobs.Schedule<ReminderJob>(j => j.RemindAsync(orderId), TimeSpan.FromHours(24));   // chạy sau
jobs.ContinueJobWith<Notifier>(parentId, n => n.NotifyAsync(orderId));             // sau job khác

recurring.AddOrUpdate<DailySalesReportJob>(
    "daily-sales-report",                                    // id cố định → khởi động lại chỉ cập nhật
    job => job.RunAsync(CancellationToken.None),
    "0 23 * * *",
    new RecurringJobOptions { TimeZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh") });
recurring.Trigger("daily-sales-report");                    // chạy ngay (1.8: Trigger)
recurring.RemoveIfExists("daily-sales-report");
```

| Cron (`phút giờ ngày tháng thứ`) | Nghĩa |
|---|---|
| `0 23 * * *` | 23:00 mỗi ngày |
| `*/15 * * * *` | Mỗi 15 phút |
| `0 9 * * 1` | 9:00 thứ Hai |
| `0 0 1 * *` | 0:00 ngày 1 mỗi tháng |
| `Cron.Daily(23)`, `Cron.Minutely()` | Hàm có sẵn |

Không đặt `TimeZone` → UTC: `0 23 * * *` = **6:00 sáng VN**. Đặt giờ VN → `NextExecution` lưu **16:00 UTC** (đã thử). Nhỏ nhất **1 phút**.

---

## 8. Job được lưu và chạy thế nào

Lưu **lời gọi method**, tham số thành JSON (đã thử, `hangfire.job.invocationdata`):

```json
{"Type": "LabJobs, HfLab", "Method": "Ok",
 "Arguments": "[\"{\"Id\":7,\"Title\":\"Concert\",\"Total\":1600000.0}\",null]"}
```

| Điểm | Hệ quả |
|---|---|
| Tham số serialize lúc enqueue | Truyền **id**, không truyền entity (dữ liệu cũ, DB phình, đổi class là vỡ, lộ dữ liệu) |
| Class tạo qua DI, **một scope mỗi lần chạy** | Tiêm `DbContext` được; class không cần biết Hangfire |
| `CancellationToken.None` lúc đăng ký | Thay bằng token thật lúc chạy (`CanBeCanceled = True`) |
| Đổi tên / tham số method | Job cũ trong hàng đợi lỗi |

Ví dụ job (TicketHub):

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

| Dữ liệu (đã thử) | Báo cáo |
|---|---|
| Đơn đã trả: VIP 2 + Thường 3; VIP 1 · Đơn `Pending`: Thường 4 | VIP 3 vé 1.500.000 · Thường 3 vé 600.000 · tổng 6 vé 2.100.000 (Pending không tính) |

---

## 9. Lỗi, server chết, nhiều server

| Tình huống (đã thử) | Hangfire |
|---|---|
| Job ném exception | `Failed → Scheduled → Enqueued`, chờ tăng dần (25, 20, 101 giây...), mặc định 10 lần; **app không tắt** |
| `[AutomaticRetry(Attempts = 2)]` | 3 lần chạy rồi `Failed`; Requeue trên dashboard |
| Tắt cứng server khi đang chạy | Kẹt `Processing` tới `InvisibilityTimeout` (**30 phút**) rồi chạy lại |
| 2 server, recurring mỗi phút | Mỗi phút **đúng một lần** |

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

**At-least-once** → job **idempotent** (kiểm tra "đã làm chưa", khóa duy nhất). `[DisableConcurrentExecution(60)]` chặn hai lần chạy cùng lúc.

---

## 10. Dashboard và bảo mật

Mặc định chỉ request từ chính máy chạy app. Production:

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

License: Hangfire **LGPL v3** (dùng làm thư viện được), Hangfire Pro trả phí; `Hangfire.PostgreSql` LGPL v3.

---

## 11. Chọn công cụ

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

| Công cụ | TicketHub |
|---|---|
| `BackgroundService` | Nhả vé hết hạn mỗi 30 giây |
| Hangfire | Báo cáo doanh số 23:00 giờ VN |
| Quartz.NET | Lịch phức tạp (ngày lễ, misfire) |
| Kubernetes CronJob | Job tách thành chương trình riêng (#73) |
| Message broker | Gửi email khi đơn `Confirmed` (#64–65) |

---

## 12. Bẫy hay gặp

| Bẫy | Hậu quả | Cách đúng |
|---|---|---|
| Tiêm `DbContext` vào hosted service | Lỗi khởi động (Dev) / captive dependency (Prod) | `IServiceScopeFactory`, scope mỗi lượt |
| Exception thoát `ExecuteAsync` / `throw` trong `catch` | Tắt cả app | `catch` log, không throw |
| Bỏ qua `stoppingToken` | Tắt app phải chờ timeout, cắt ngang giữa lượt | Truyền token, `break` khi hủy |
| Xử lý "tất cả" một lượt | Transaction lớn, hết RAM | Theo lô + `OrderBy` + index |
| Ném lỗi cho cả lô vì một bản ghi hỏng | Job kẹt mãi ở bản ghi đó | Bỏ qua riêng bản ghi + log |
| Quên nhiều instance | Làm trùng, ghi đè | Idempotent + `xmin` / `SKIP LOCKED` / lock |
| `BackgroundService` cho việc bắt buộc | Mất lượt khi deploy, không lịch sử | Hangfire / hàng đợi |
| Quên `TimeZone` recurring | Báo cáo sai giờ (6:00 sáng) | `RecurringJobOptions.TimeZone` |
| Truyền entity làm tham số job | Dữ liệu cũ, DB phình, lộ dữ liệu | Truyền id |
| Job không idempotent | Email / tiền hai lần | Kiểm tra "đã làm chưa" |
| Dashboard công khai | Lộ dữ liệu, xóa / chạy lại job | `IDashboardAuthorizationFilter` |
| Bỏ qua NU1903 của gói phụ thuộc | Lỗ hổng `Newtonsoft.Json` 11.0.1 | Ghi đè bản mới, `--vulnerable --include-transitive` |
| Báo cáo tính cả đơn `Pending`, khoảng ngày `<=` | Doanh số sai, đơn tính hai ngày | Chỉ `Confirmed`, `[from, to)` |

---

## 13. Câu hỏi phỏng vấn hay gặp

**Câu 1: `IHostedService` và `BackgroundService` khác nhau thế nào?**
`IHostedService` có `StartAsync` / `StopAsync` — hợp việc một lần lúc khởi động / tắt. `BackgroundService` là lớp trừu tượng cài sẵn hai hàm đó, mình chỉ viết `ExecuteAsync` (vòng lặp) — hợp việc liên tục / định kỳ. Đăng ký bằng `AddHostedService<T>()`. → xem [mục 1](#1-chạy-nền-trong-aspnet-core)

**Câu 2: Hosted service có lifetime gì? Tiêm `DbContext` vào được không?**
`AddHostedService` đăng ký Singleton; `DbContext` là Scoped → tiêm thẳng là captive dependency (Development báo lỗi lúc khởi động "Cannot consume scoped service ... from singleton"). Đúng: tiêm `IServiceScopeFactory`, mỗi lượt `CreateScope()` rồi lấy service → `DbContext` mới mỗi lượt. → xem [mục 3](#3-di-scope-mỗi-lượt)

**Câu 3: Exception thoát khỏi `ExecuteAsync` thì chuyện gì xảy ra?**
Từ .NET 6, mặc định `BackgroundServiceExceptionBehavior.StopHost` → cả app tắt (đã thử). Đặt `Ignore` thì app sống nhưng job chết lặng lẽ — không nên. Đúng: `try / catch` từng lượt, log lỗi, không throw, lượt sau chạy tiếp. → xem [mục 2](#2-vòng-đời-trên-net-10)

**Câu 4: Viết một job định kỳ chắc chắn bằng `BackgroundService` cần chú ý gì?**
- `PeriodicTimer` + vòng `do ... while (await timer.WaitForNextTickAsync(stoppingToken))`.
- Scope mới mỗi lượt; `try / catch` từng lượt, không throw.
- Tôn trọng `stoppingToken`: bắt `OperationCanceledException` khi đang tắt thì `break`.
- Xử lý theo lô + `OrderBy` + index; bản ghi hỏng thì log rồi bỏ qua, không ném cả lô.
- Idempotent để chạy lại / chạy trùng không sao. → xem [mục 4](#4-job-định-kỳ-chắc-chắn)

**Câu 5: `PeriodicTimer`, `Task.Delay`, `System.Threading.Timer` khác nhau thế nào?**
`PeriodicTimer`: async, nhịp đều, lượt sau không chồng lượt trước. `Task.Delay` trong vòng lặp: nhịp trôi dần (interval + thời gian xử lý). `System.Threading.Timer`: callback có thể chồng nhau nếu lượt trước chưa xong. → xem [mục 4](#4-job-định-kỳ-chắc-chắn)

**Câu 6: Vì sao phải tôn trọng `stoppingToken`?**
App tắt → token bị hủy, host chỉ chờ `ShutdownTimeout` (mặc định 30 giây). Bỏ qua token → tắt app phải chờ hết timeout và job bị cắt ngang giữa lượt. Truyền token cho timer và truy vấn DB. → xem [mục 2](#2-vòng-đời-trên-net-10)

**Câu 7: Chạy 2 instance app thì job `BackgroundService` có vấn đề gì? Cách xử lý?**
Mỗi instance chạy một bản job → cùng quét cùng dữ liệu. Lab TicketHub 2 instance, 40 đơn quá hạn: A nhả 40 đơn, B gặp `DbUpdateConcurrencyException` (`xmin`) và rollback → dữ liệu đúng nhưng làm thừa công. Cách: optimistic concurrency + một transaction, `FOR UPDATE SKIP LOCKED` để chia việc, distributed lock (Redis, `pg_advisory_lock`), chỉ một worker chạy job, hoặc dùng Hangfire. → xem [mục 5](#5-nhiều-instance)

**Câu 8: Hangfire là gì? Khác `BackgroundService` ở đâu?**
Hangfire lưu job vào storage (TicketHub dùng PostgreSQL, schema `hangfire`), có worker, retry tự động, cron, dashboard, và chạy recurring job đúng một lần dù nhiều server. `BackgroundService` chỉ là vòng lặp trong bộ nhớ: deploy / crash là mất lượt, không có lịch sử. → xem [mục 6](#6-hangfire-cài-đặt)

**Câu 9: Các loại job trong Hangfire?**
Fire-and-forget `Enqueue` (chạy ngay), delayed `Schedule` (chạy sau một khoảng), continuation `ContinueJobWith` (sau job khác), recurring `AddOrUpdate` với cron và id cố định (khởi động lại chỉ cập nhật, không tạo trùng). → xem [mục 7](#7-các-loại-job-cron-múi-giờ)

**Câu 10: Recurring job đặt cron `0 23 * * *` nhưng chạy lúc 6:00 sáng. Vì sao?**
Không đặt `TimeZone` thì Hangfire hiểu cron theo UTC → 23:00 UTC = 6:00 sáng VN. Sửa: `new RecurringJobOptions { TimeZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh") }`. → xem [mục 7](#7-các-loại-job-cron-múi-giờ)

**Câu 11: Vì sao tham số job Hangfire nên là id, không phải entity?**
Hangfire lưu lời gọi method, tham số serialize thành JSON lúc enqueue. Truyền entity → lúc chạy là dữ liệu cũ, DB phình, đổi class là vỡ job cũ, lộ dữ liệu. Truyền id, job tự đọc dữ liệu mới trong scope DI của nó. → xem [mục 8](#8-job-được-lưu-và-chạy-thế-nào)

**Câu 12: Job Hangfire ném exception hoặc server chết giữa chừng thì sao? Vì sao job phải idempotent?**
Exception → tự retry với thời gian chờ tăng dần, mặc định 10 lần (`[AutomaticRetry(Attempts = ...)]` để đổi), app không tắt. Server chết khi đang `Processing` → job kẹt tới `InvisibilityTimeout` (30 phút) rồi chạy lại. Hangfire đảm bảo at-least-once → job có thể chạy hơn một lần → phải idempotent (kiểm "đã làm chưa", khóa duy nhất), nếu không sẽ gửi email / trừ tiền hai lần. → xem [mục 9](#9-lỗi-server-chết-nhiều-server)

**Câu 13: Bảo vệ Hangfire Dashboard ở production thế nào?**
Mặc định chỉ cho request từ chính máy chạy app. Production cài `IDashboardAuthorizationFilter` (vd. chỉ user đã đăng nhập có role `admin`) truyền vào `DashboardOptions.Authorization`. Dashboard công khai → lộ dữ liệu, người lạ xóa / chạy lại job. → xem [mục 10](#10-dashboard-và-bảo-mật)

**Câu 14: Khi nào dùng `BackgroundService`, Hangfire / Quartz, message broker?**
`BackgroundService`: vòng lặp liên tục / chu kỳ dưới 1 phút, mất một lượt không sao (TicketHub: nhả vé hết hạn mỗi 30 giây). Hangfire / Quartz: cần lưu, retry, cron, dashboard, chạy một lần dù nhiều instance (TicketHub: báo cáo doanh số 23:00 giờ VN); Quartz cho lịch phức tạp. Message broker: việc phát sinh từ sự kiện giữa các service (gửi email khi đơn `Confirmed`). → xem [mục 11](#11-chọn-công-cụ)
