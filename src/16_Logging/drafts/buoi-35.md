# Nháp buổi 35: Serilog — structured logging ra console và file

> Kế hoạch TECH: buổi #35 (🟡 Nên học) · Kết quả cần có: **log có định dạng JSON và ghi được ra file**.
>
> Làm trên TicketHub (`D:\MyData\MyProjects\TicketHub`). Mọi kết quả trong bài đã chạy thử trước trên một project nháp cùng phiên bản package.

---

## 1. Mục tiêu (→ README mục 1)

- Hiểu **structured logging** khác log chữ thường thế nào, và vì sao nó tìm / lọc được.
- Phân biệt `ILogger<T>` (abstraction của .NET, code app dùng) với Serilog (thư viện cắm vào phía sau).
- Viết **message template** đúng: `{EventId}`, `{@Order}` — không nội suy chuỗi `$"..."`.
- Cấu hình Serilog bằng `appsettings.json`: level tối thiểu, override theo namespace, ghi **Console** (cho người đọc) và **File JSON** theo ngày (cho máy đọc).
- Bắt được lỗi lúc khởi động bằng **bootstrap logger**.
- Nền cho buổi #36 (enricher, correlation id) và #37 (log toàn bộ endpoint, exception có ngữ cảnh).

---

## 2. Bản chất (→ README mục 2.A–F)

### A. Log chữ và structured log

Log chữ thường là một **chuỗi đã ghép sẵn**:

```
[11:18:19 INF] Published event 7 by u-42
```

Muốn tìm "mọi log của sự kiện 7" phải dò chuỗi (regex) — dễ trượt khi câu chữ đổi.

**Structured log** giữ riêng hai thứ: **mẫu câu** (message template) và **các giá trị** (property):

```json
{"@t":"2026-11-11T04:18:19.42Z","@mt":"Published event {EventId} by {UserId}","EventId":7,"UserId":"u-42"}
```

→ Hệ thống gom log (Seq, Elasticsearch / Kibana — mục 15) lọc được `EventId = 7`, đếm theo `UserId`, nhóm theo `@mt` ("câu log này xuất hiện bao nhiêu lần") mà không cần regex.

### B. `ILogger<T>` và Serilog — ai làm gì

| | Là gì | Ai dùng |
|---|---|---|
| `ILogger<T>` (`Microsoft.Extensions.Logging.Abstractions`) | **Interface** ghi log của .NET | Code app: service, endpoint, handler |
| Serilog | **Thư viện thực hiện**: lọc level, định dạng, ghi ra đâu (sink) | Chỉ `Program.cs` + `appsettings.json` biết đến |

`AddSerilog(...)` thay phần xử lý phía sau của `ILogger<T>` bằng Serilog → code app **không đổi một dòng**, không `using Serilog` ở đâu ngoài `Program.cs`.

Clean Architecture (mục 13): tầng Application chỉ tham chiếu package `Microsoft.Extensions.Logging.Abstractions` (interface), **không** tham chiếu Serilog. Đổi Serilog sang NLog = sửa `Program.cs`.

### C. Message template — viết thế nào

```csharp
logger.LogInformation("Published event {EventId} by {UserId}", id, sub);   // ✅ template + giá trị
logger.LogInformation($"Published event {id} by {sub}");                     // ❌ nội suy chuỗi
```

| Viết | Trong file JSON | Ghi chú |
|---|---|---|
| `"... {EventId}", id` | `"EventId": 7` | Giá trị điền theo **thứ tự**, không theo tên biến |
| `$"... {id}"` | Không có property nào, `@mt` là chuỗi đã ghép | Mỗi giá trị khác nhau tạo một `@mt` khác → không nhóm được; vẫn tốn công ghép chuỗi kể cả khi level bị tắt |
| `"... {Order}", order` | `"Order": "{ Id = 7, Total = 250000, Seats = System.String[] }"` | Object → gọi `ToString()` |
| `"... {@Order}", order` | `"Order": {"Id":7,"Total":250000,"Seats":["A1","A2"]}` | `@` = **destructure**: tách object thành các field |

Tên trong `{}` viết PascalCase, **cố định** (`EventId` ở mọi chỗ) để lọc chung được. Chỉ `@` object nhỏ, không chứa dữ liệu nhạy cảm (mật khẩu, token).

### D. Level và lọc

Thứ tự: `Verbose` < `Debug` < `Information` < `Warning` < `Error` < `Fatal`. `MinimumLevel` = mức thấp nhất được ghi.

```json
"MinimumLevel": {
  "Default": "Information",
  "Override": { "Microsoft.AspNetCore": "Warning" }
}
```

`Override` theo **namespace** của nơi ghi log (`SourceContext`): code TicketHub ghi từ `Information`, còn framework ASP.NET Core chỉ từ `Warning` (bớt ồn).

Dùng Serilog thì section `"Logging": { "LogLevel": ... }` mặc định của .NET **hết tác dụng** — Serilog đọc section `"Serilog"` của nó (đã thử: `Logging:LogLevel:Default = Warning` nhưng log `Information` vẫn ra).

### E. Sink — ghi ra đâu

**Sink** = nơi log đi tới. Một log ghi ra nhiều sink cùng lúc:

| Sink | Định dạng | Cho ai |
|---|---|---|
| Console | Chữ: `[11:18:19 INF] Published event 7 by u-42` | Người đọc khi dev |
| File | **JSON mỗi dòng một log** (`CompactJsonFormatter`) | Máy đọc: công cụ gom log, `grep`, `jq` |

Các field của `CompactJsonFormatter`:

| Field | Ý nghĩa |
|---|---|
| `@t` | Thời điểm, **UTC** |
| `@mt` | Message template (chưa điền giá trị) |
| `@l` | Level — **không có** nghĩa là `Information` (bỏ cho gọn) |
| `@x` | Exception (stack trace) nếu có |
| `@tr`, `@sp` | Trace id, span id — ASP.NET Core tự gắn cho mỗi request (dùng ở #36) |
| còn lại | Property: `EventId`, `SourceContext` (class ghi log), `RequestPath`… |

Muốn có thêm câu đã điền giá trị (`@m`) → `RenderedCompactJsonFormatter`.

File theo ngày: `"path": "logs/log-.json", "rollingInterval": "Day"` → `logs/log-20261111.json`, qua ngày tạo file mới; mặc định giữ **31 file** gần nhất (`retainedFileCountLimit`).

**Đường dẫn tương đối tính theo thư mục đang đứng (working directory)**, không theo thư mục project (đã thử: chạy file `.exe` từ thư mục khác → `logs/` sinh ở thư mục đó). `dotnet run --project` đặt working directory = thư mục project → `src/TicketHub.Api/logs/`.

### F. Bootstrap logger — log được cả lỗi lúc khởi động

Serilog cấu hình bằng `appsettings.json` → chỉ dựng được **sau khi** đọc cấu hình. Lỗi xảy ra trước đó (thiếu connection string, `ValidateOnBuild` hỏng) thì không có logger nào ghi.

Hai giai đoạn:

```csharp
Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();          // 1. logger tạm, chỉ Console

try
{
    var builder = WebApplication.CreateBuilder(args);
    builder.Services.AddSerilog((services, lc) => lc
        .ReadFrom.Configuration(builder.Configuration)   // 2. logger thật theo appsettings
        .ReadFrom.Services(services));
    // ...
    app.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, "Host terminated unexpectedly");
}
finally
{
    Log.CloseAndFlush();               // đẩy nốt log còn trong bộ đệm trước khi thoát
}
```

Lỗi lúc khởi động chỉ ra **Console** (logger tạm), không vào file — sink File chưa được dựng.

---

## 3. Thực hành (→ README mục 3.A)

### A. Serilog cho TicketHub — console chữ, file JSON

**Đã làm sẵn:**
- Package `Serilog.AspNetCore` 10.0.0 trong `TicketHub.Api`.
- Package `Microsoft.Extensions.Logging.Abstractions` 10.0.14 trong `TicketHub.Events.Application` (chỉ interface, không Serilog).
- `TODO (buổi #35)` ở 3 chỗ: `Program.cs`, `appsettings.json`, `OrganizerEventService.cs`.
- `logs/` đã nằm trong `.gitignore` của TicketHub.

**Bạn viết:** bước 1–3.

**Bước 1 — `appsettings.json`.** Thay section `"Logging"` bằng `"Serilog"`:
- `MinimumLevel`: `Default` = `Information`; `Override`: `Microsoft.AspNetCore` = `Warning`.
- `WriteTo` là **mảng** 2 sink:
  - `{ "Name": "Console" }`
  - `{ "Name": "File", "Args": { "path": ..., "rollingInterval": ..., "formatter": ... } }` — file `logs/log-.clef` theo ngày (đuôi `.clef`, không dùng `.json` — bẫy 4.G); formatter ghi bằng tên đầy đủ kèm assembly: `"Serilog.Formatting.Compact.CompactJsonFormatter, Serilog.Formatting.Compact"`.

Trong `appsettings.Development.json`: section `"Logging"` ở đó cũng bỏ; muốn xem câu SQL của EF thì thêm `"Serilog": { "MinimumLevel": { "Override": { "Microsoft.EntityFrameworkCore.Database.Command": "Information" } } }` — **chỉ** override level, không khai báo lại `WriteTo` (bẫy 4.D).

**Bước 2 — `Program.cs`.** Theo mục 2.F: bootstrap logger → `try` bọc từ `CreateBuilder` tới `app.Run()` → `AddSerilog(...)` đọc cấu hình → `catch` ghi `Log.Fatal` → `finally` `Log.CloseAndFlush()`. Cần `using Serilog;`.

**Bước 3 — `OrganizerEventService`.** Inject `ILogger<OrganizerEventService>`; sau khi publish / hủy **thành công** (sau `SaveChangesAsync`), ghi một log `Information` bằng message template có `TicketEventId` và `OrganizerId` (không đặt `EventId` — bẫy 4.I) (giá trị `organizerSub`).

**Bước 4 — chạy và xem.** Cần `tickethub-db`, `tickethub-redis`, Identity đang chạy (như buổi #33).

```
cd /d D:\MyData\MyProjects\TicketHub
dotnet run --project src/TicketHub.Api
```

Lấy token, tạo một sự kiện nháp rồi publish bằng `TicketHub.Api.http` (như buổi #49). Xem:
- Console: dòng log publish dạng chữ.
- File: `src/TicketHub.Api/logs/log-<ngày>.clef` — tìm dòng có `TicketEventId`.

**Bước 5 — thử nội suy.** Tạm đổi log ở bước 3 sang `$"..."`, chạy lại, publish một sự kiện khác, so 2 dòng trong file JSON (câu đoán 2). Đổi lại như cũ.

**Bước 6 — lỗi lúc khởi động.** Tạm đổi tên key `"Redis"` trong `appsettings.Development.json` thành `"RedisX"`, chạy (câu đoán 4). Đổi lại.

**Đoán trước khi chạy:**
1. Sau khi dùng Serilog, nếu vẫn để `"Logging": { "LogLevel": { "Default": "Warning" } }` thì log `Information` của bạn còn ra không?
2. Bước 5: dòng JSON của log nội suy `$"..."` có property `EventId` không? `@mt` trông thế nào?
3. Ghi `"Order {Order}"` và `"Order {@Order}"` với cùng một object `new { Id = 7, Seats = new[] { "A1" } }` — mỗi cái ra gì trong JSON?
4. Bước 6: log `Fatal` xuất hiện ở Console, ở file, hay cả hai?
5. Dòng log `Information` trong file JSON có field `@l` không?
6. `dotnet run --project src/TicketHub.Api` chạy từ thư mục gốc repo — thư mục `logs/` sinh ra ở đâu?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. **Còn ra** — Serilog không đọc `Logging:LogLevel`; level do `Serilog:MinimumLevel` quyết định.
2. **Không** — chỉ có `@mt` là chuỗi đã ghép sẵn (`"Interpolated: published event 7 by u-42"`), không property `EventId` / `UserId` → không lọc được theo `EventId`.
3. `{Order}` → `"Order": "{ Id = 7, ... Seats = System.String[] }"` (chuỗi từ `ToString()`); `{@Order}` → `"Order": {"Id":7,"Seats":["A1"]}` (object JSON thật).
4. **Chỉ Console** — `[.. FTL] Host terminated unexpectedly` + stack trace; file không có (lúc đó mới có bootstrap logger, sink File chưa dựng; thư mục `logs/` không được tạo nếu chưa có).
5. **Không** — `CompactJsonFormatter` bỏ `@l` khi là `Information`; `Warning` trở lên mới có `"@l":"Warning"`.
6. `src/TicketHub.Api/logs/` — `dotnet run` đặt working directory là thư mục project; chạy `.exe` từ thư mục khác thì `logs/` sinh ở thư mục đó.

</details>

---

## 4. Bẫy thường gặp (→ README mục 4.A–I)

### A. Nội suy chuỗi trong log

- **Vấn đề**: `logger.LogInformation($"Published event {id}")` → mất property, mỗi giá trị một `@mt` khác, ghép chuỗi cả khi level đang tắt.
- **Best Practice**: luôn message template hằng + tham số; bật analyzer `CA2254` (template phải là hằng) để IDE nhắc.

### B. Sửa `Logging:LogLevel` mà log không đổi

- **Vấn đề**: đã chuyển sang Serilog nhưng vẫn chỉnh section `"Logging"` → không tác dụng.
- **Best Practice**: xóa section `"Logging"` cho khỏi nhầm; level đặt ở `Serilog:MinimumLevel` (+ `Override`).

### C. Đường dẫn file log tương đối

- **Vấn đề**: `"path": "logs/log-.json"` tính theo working directory → chạy dạng service / IIS thì log có thể rơi vào thư mục hệ thống hoặc không có quyền ghi.
- **Best Practice**: production đặt đường dẫn tuyệt đối qua cấu hình theo môi trường; container thì ghi Console (stdout), để hạ tầng gom log.

### D. Khai báo lại `WriteTo` ở `appsettings.Development.json`

- **Vấn đề**: cấu hình .NET gộp **mảng theo vị trí**, không thay thế → `"WriteTo": [ { "Name": "Console" } ]` ở Development chỉ đè phần tử 0, sink File ở vị trí 1 vẫn còn (đã thử). Muốn bỏ sink mà không được, hoặc sinh ra cấu hình lai khó hiểu.
- **Best Practice**: file môi trường chỉ override `MinimumLevel`; cần khác sink thì dùng `WriteTo` dạng object có tên (`"WriteTo": { "ConsoleSink": {...} }`) để đè theo khóa.

### E. Không có bootstrap logger / quên `CloseAndFlush`

- **Vấn đề**: app chết lúc khởi động mà không log nào ghi lại lý do; thoát mà không flush có thể mất những log cuối (sink có bộ đệm).
- **Best Practice**: hai giai đoạn (mục 2.F), `try / catch Log.Fatal / finally Log.CloseAndFlush()`.

### F. `AddSerilog()` không tham số, bootstrap logger không sink (buổi 35, gặp khi làm bài)

- **Vấn đề**: `new LoggerConfiguration().CreateBootstrapLogger()` không có `WriteTo` → `Log.Fatal` không ra đâu; `AddSerilog()` không tham số dùng luôn `Log.Logger` (logger rỗng đó) → section `"Serilog"` không bao giờ được đọc. App chạy bình thường nhưng **không một dòng log nào**, không báo lỗi (đã thử).
- **Best Practice**: bootstrap có `.WriteTo.Console()`; `AddSerilog((services, lc) => lc.ReadFrom.Configuration(builder.Configuration).ReadFrom.Services(services))`. Chạy app xong nhìn Console ngay — không thấy `Now listening on` là logger chưa ổn.

### G. File log `.json` nằm trong thư mục project bị chép vào `bin/` (buổi 35, gặp khi chạy)

- **Vấn đề**: Web SDK coi mọi `**/*.json` trong project là Content (như `appsettings.json`) → mỗi lần build, `logs/log-*.json` bị **chép sang `bin/.../logs/`** (và vào gói publish). Thấy log "ở trong bin" thật ra là bản chép cũ, không phải nơi app đang ghi.
- **Best Practice**: đặt đuôi `.clef` (Compact Log Event Format) thay `.json`, hoặc ghi ra ngoài thư mục project, hoặc `<Content Remove="logs/**" />` trong `.csproj`.

### H. Hai process ghi cùng một file log (buổi 35, gặp khi chạy)

- **Vấn đề**: file đang bị process khác giữ → Serilog không ghi chung mà mở file mới `log-20261111_001.json` → log một ngày nằm rải ở nhiều file.
- **Best Practice**: mỗi instance một đường dẫn riêng; hoặc `"shared": true` (chậm hơn); production nhiều instance thì ghi Console / gửi thẳng tới hệ gom log thay vì file chung.

### I. Tên property trùng `EventId` của framework

- **Vấn đề**: `ILogger` của .NET có khái niệm **EventId** riêng (mã loại log) và Serilog ghi nó ra property `EventId`: log của Kestrel có `"EventId":{"Id":14,"Name":"ListeningOnAddress"}`. Log của mình cũng tên `EventId` (id sự kiện TicketHub) → lọc `EventId` trộn hai nghĩa.
- **Best Practice**: với domain có chữ "Event", đặt tên rõ nghĩa hơn (vd. `TicketEventId`) — tên property là "API" của log, chọn một lần rồi giữ cố định.

---

## 5. Câu hỏi tự kiểm tra (→ README mục 5, câu 1–3)

**Câu hỏi 1 (buổi 35): Structured logging là gì, khác log chữ thường ở đâu? Vì sao không nên dùng `$"..."` trong `LogInformation`?**

- **Trả lời**: Mỗi log lưu **riêng** mẫu câu (`@mt`) và các giá trị thành property (`"TicketEventId": "..."`, `"OrganizerId": "..."`), thay vì một chuỗi đã ghép. → Công cụ gom log (Seq, Elasticsearch / Kibana) lọc / đếm theo field (`TicketEventId = X`, organizer nào publish nhiều nhất), nhóm theo `@mt` — không cần regex, đổi câu chữ không trượt. `$"..."` ghép chuỗi **trước khi** gọi logger → Serilog chỉ nhận chuỗi thành phẩm: mất property, mỗi giá trị một `@mt` khác (không nhóm được), vẫn tốn công ghép kể cả khi level đang tắt.

**Câu hỏi 2 (buổi 35): `ILogger<T>` và Serilog quan hệ thế nào? Tầng Application nên tham chiếu package nào, vì sao?**

- **Trả lời**: `ILogger<T>` là **interface** của .NET — code chỉ gọi `LogInformation`, không biết log đi đâu. Serilog là **phần thực hiện** phía sau (lọc level, định dạng, sink), nối vào bằng `AddSerilog(...)` ở `Program.cs` — ngoài `Program.cs` + `appsettings.json` không file nào `using Serilog` (giống `IDistributedCache` / Redis ở #32). Application tham chiếu **`Microsoft.Extensions.Logging.Abstractions`**, **không** Serilog: quy tắc phụ thuộc Clean Architecture (tầng trong chỉ biết interface), đổi sang NLog / OpenTelemetry chỉ sửa `Program.cs`, test service truyền `NullLogger<T>.Instance`.
  - *Lưu ý:* Serilog không "format lại" `ILogger` mà **thay** phần xử lý phía sau interface đó.

**Câu hỏi 3 (buổi 35): Vì sao cần bootstrap logger và `Log.CloseAndFlush()`? Lỗi thiếu connection string lúc khởi động sẽ được ghi ở đâu?**

- **Trả lời**: Serilog thật dựng từ `appsettings.json` → phải đọc xong cấu hình. Lỗi xảy ra **trước** đó (thiếu connection string, `ValidateOnBuild` hỏng) không có logger nào ghi → bootstrap logger tạm (chỉ Console) tạo ngay dòng đầu để `catch` ghi được `Log.Fatal`. Lỗi thiếu connection string → **chỉ Console** (bước 6: `[FTL] Application terminated unexpectedly`), không vào file vì sink File thuộc logger thật chưa dựng. `CloseAndFlush` trong `finally`: một số sink gom log vào **bộ đệm** (file có buffer, gửi qua mạng tới Seq / Elasticsearch) → thoát ngay thì mất những log cuối — thường chính là log `Fatal`; flush đẩy hết rồi đóng sink.
