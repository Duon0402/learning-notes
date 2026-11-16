# Nháp buổi 46: IHostedService và BackgroundService — job nền nhả vé hết hạn

> Kế hoạch TECH: buổi #46 (🟡 Nên học) · Kết quả cần có: **1 job chạy nền dọn dữ liệu hết hạn**.
>
> Làm **trên TicketHub**: US-03 — đơn `Pending` quá 10 phút → `Expired`, trả vé đang giữ về tồn kho, trong vòng 1 phút. Mọi kết quả "đã thử" chạy trên bản nháp của chính TicketHub với PostgreSQL thật (cổng 5290 / 5291).

---

## 1. Mục tiêu (→ README mục 1)

- Hiểu `IHostedService` / `BackgroundService`: sống cùng app, bắt đầu / dừng theo app, chạy trên .NET 10 thế nào.
- Viết job định kỳ đúng cách: `PeriodicTimer`, **scope mới mỗi lượt** (DbContext), bắt lỗi từng lượt, dừng êm theo `stoppingToken`.
- Thiết kế job "dọn dữ liệu hết hạn": theo lô, có index, idempotent, an toàn khi **nhiều instance** cùng chạy.
- Biết khi nào `BackgroundService` là đủ, khi nào cần Hangfire / Quartz / CronJob (nối #47).

---

## 2. Bản chất (→ README mục 2.A–F)

### A. Hosted service là gì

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

### B. Vòng đời trên .NET 10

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

### C. DI: job là Singleton, DbContext là Scoped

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

### D. Chạy định kỳ: `PeriodicTimer`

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

### E. Thiết kế job dọn dữ liệu hết hạn

- **Truy vấn có index**: `WHERE status = 'Pending' AND expires_at <= now ORDER BY expires_at LIMIT 100` — index `(status, expires_at)` có sẵn trong `OrderConfiguration`.
- **Theo lô** (`BatchSize`): transaction nhỏ, khóa ít; còn thì lượt sau làm tiếp.
- **Idempotent**: `order.Expire(now)` chỉ chạy với đơn `Pending` đã quá hạn (domain chặn) → chạy lại không hỏng dữ liệu.
- **Một `SaveChanges` cho cả lượt**: EF bọc trong transaction → đơn `Expired` và vé trả về cùng thành công hoặc cùng hủy.
- **Thời gian**: `TimeProvider` (test được); US-03 "trong vòng 1 phút" → chu kỳ 30 giây.
- Giao diện không chờ job: đơn có `expires_at` đã qua thì hiển thị "hết hạn" ngay cả khi job chưa chạy (design.md US-04).

### F. Nhiều instance cùng chạy job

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

---

## 3. Thực hành (→ README mục 3.A)

### A. Job nhả vé hết hạn — TicketHub

**Đã làm sẵn:**
- Package `Microsoft.Extensions.Hosting.Abstractions` / `Options.ConfigurationExtensions` 10.0.0 cho `TicketHub.Booking.Infrastructure`.
- `Booking.Infrastructure/Jobs/ExpiredOrderReleaseOptions.cs` (`Interval` 30 giây, `BatchSize` 100, section `Booking:ExpiredOrderRelease`).
- Khung `ExpiredOrderReleaser` (Scoped: DbContext + `TimeProvider`) và `ExpiredOrderReleaseJob` (`BackgroundService`: `IServiceScopeFactory`, options, logger).
- `BookingModule`: options, `AddScoped<ExpiredOrderReleaser>()`; `AddBookingModule(connectionString, configuration)`.
- Endpoint dev (Development, không cần token), chưa có use case giữ vé (làm ở #110, ngay sau buổi này) nên tạo thẳng đơn:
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

---

## 4. Bẫy thường gặp (→ README mục 4.A–F)

### A. Tiêm DbContext / service Scoped vào hosted service

Captive dependency: Development báo lỗi lúc khởi động; Production chạy được nhưng một DbContext dùng mãi (change tracker phình, dữ liệu cũ, không thread-safe). Tiêm `IServiceScopeFactory`, scope mới mỗi lượt.

### B. Để exception thoát khỏi `ExecuteAsync`

Mặc định **tắt cả app** (StopHost); đặt `Ignore` thì job chết lặng lẽ. `try / catch` quanh từng lượt, log lỗi, chạy tiếp.

### C. Bỏ qua `stoppingToken`

Vòng lặp `while (true)` + `Task.Delay(interval)` không truyền token → app tắt phải chờ hết `ShutdownTimeout` rồi bị cắt ngang giữa lượt. Truyền token cho timer / DB; bắt `OperationCanceledException` khi đang tắt.

### D. Một lượt xử lý "tất cả"

Quét toàn bảng, nạp hết đơn → transaction lớn, khóa lâu, hết RAM khi dữ liệu nhiều. Theo lô + `ORDER BY` + index phù hợp.

### E. Quên nhiều instance

Local một instance chạy đúng; production 2–3 instance → làm trùng, tranh chấp, gửi email hai lần. Thiết kế idempotent + concurrency token / `SKIP LOCKED` / lock / chỉ một nơi chạy job.

### F. Dùng `BackgroundService` cho việc "bắt buộc phải chạy"

Job nằm trong process: app deploy / sập giữa lượt thì lượt đó mất, không có lịch sử, không thử lại có kiểm soát, không xem được trạng thái. Việc quan trọng / có lịch phức tạp → Hangfire / Quartz (#47), hoặc hàng đợi.

---

## 5. Câu hỏi tự kiểm tra (→ README mục 5, câu 1–3)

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
