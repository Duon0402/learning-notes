# Nháp buổi 25: Scoped, Transient, Singleton và lỗi captive dependency

> Kế hoạch TECH: buổi #25 · Kết quả cần có: **note kèm ví dụ code gây lỗi và cách sửa**.
>
> File nháp — khi xong mục 10 sẽ gộp vào [README.md](../README.md) theo vị trí ghi ở từng phần, rồi xóa thư mục `drafts/`.
>
> Phiên bản: .NET 10, DI container có sẵn của ASP.NET Core (`Microsoft.Extensions.DependencyInjection`).

---

## 1. Mục tiêu (→ README mục 1)

- Phân biệt 3 lifetime **Transient / Scoped / Singleton** bằng thí nghiệm, không học thuộc.
- Hiểu **captive dependency**: vì sao Development báo lỗi mà Production im lặng, và lỗi nào **không môi trường nào báo**.
- Biết cách đúng để service sống lâu (Singleton, `BackgroundService`) dùng service Scoped như `DbContext`.

---

## 2. Bản chất kỹ thuật (→ README mục 2.A–C)

### A. 3 lifetime

DI container giữ hai loại "kho" instance:
- **Root provider**: sống cả đời app — nơi giữ Singleton.
- **Scope**: ASP.NET Core tạo **một scope cho mỗi request** (`HttpContext.RequestServices`), hết request thì dispose — nơi giữ Scoped.

| Lifetime | Đăng ký | Tạo instance mới khi | Ví dụ hay gặp |
|---|---|---|---|
| **Transient** | `AddTransient<I, T>()` | **Mỗi lần** được inject / resolve | Service nhẹ, không giữ state (mapper, validator) |
| **Scoped** | `AddScoped<I, T>()` | Mỗi **scope** (mỗi request) — trong một request dùng chung | `DbContext`, service nghiệp vụ, unit of work |
| **Singleton** | `AddSingleton<I, T>()` | **Một lần** cho cả app | Cache, config, `HttpClient` handler, `ILogger<T>` |

Kết quả thí nghiệm `/lifetimes` (đã chạy — mỗi ô là Guid của instance, viết tắt):

| | Request 1: endpoint / reporter | Request 2: endpoint / reporter |
|---|---|---|
| Transient | `9ec9…` / `d4c1…` — **khác nhau** | `7882…` / `7942…` — khác nhau |
| Scoped | `9d44…` / `9d44…` — **giống nhau** | `8767…` / `8767…` — giống nhau, **khác request 1** |
| Singleton | `99a0…` / `99a0…` | `99a0…` / `99a0…` — **mãi một instance** |

Container cũng lo **dispose**: instance `IDisposable` được dispose khi scope tạo ra nó kết thúc (Scoped / Transient → hết request; Singleton → app tắt).

### B. Captive dependency

**Quy tắc:** một service chỉ nên phụ thuộc vào service sống **lâu bằng hoặc lâu hơn** nó: Singleton → chỉ Singleton; Scoped → Scoped, Singleton; Transient → gì cũng được.

Vi phạm → service sống ngắn bị **"bắt giữ"** (captive) bên trong service sống lâu: nó được tạo một lần lúc tạo Singleton rồi sống theo Singleton.

| Tình huống (đã thử) | Development | Production |
|---|---|---|
| Singleton nhận **Scoped** qua constructor | App **không khởi động**: `Cannot consume scoped service 'IScopedOperation' from singleton 'StatsCache'` | **Không lỗi** — mọi request dùng chung một instance Scoped |
| `BackgroundService` nhận Scoped qua constructor | Không khởi động: `... from singleton 'Microsoft.Extensions.Hosting.IHostedService'` | Không lỗi — mọi vòng lặp cùng một instance |
| Lấy Scoped từ root: `app.Services.GetRequiredService<IScopedOperation>()` | `Cannot resolve scoped service 'IScopedOperation' from root provider.` | Không lỗi — instance đó sống như Singleton |
| Singleton nhận **Transient** qua constructor | **Không lỗi** | **Không lỗi** — Transient bị giữ mãi, cả hai môi trường |

Vì sao hai môi trường khác nhau: `CreateBuilder` bật **`ValidateScopes`** (kiểm tra Scoped bị lấy từ root / bị Singleton giữ) và **`ValidateOnBuild`** (kiểm tra cả cây phụ thuộc lúc `Build()`) **chỉ khi Development** — vì kiểm tra tốn chi phí. Bật ở mọi môi trường:

```csharp
builder.Host.UseDefaultServiceProvider(options =>
{
    options.ValidateScopes = true;
    options.ValidateOnBuild = true;
});
```

(Đã thử: bật xong, Production cũng không khởi động khi có captive Scoped.) **Transient trong Singleton không bị kiểm tra nào bắt** — phải tự để ý.

Hậu quả thật của captive dependency với `DbContext`: một context dùng chung cho mọi request → lỗi khi chạy song song (`A second operation was started on this context instance...`), Change Tracker phình, dữ liệu cũ.

### C. Cách sửa

| Cách | Khi nào |
|---|---|
| **Hạ lifetime** service phụ thuộc xuống Scoped | Service đó không thật sự cần sống cả đời app |
| **`IServiceScopeFactory`**: tự tạo scope, lấy service từ scope, dispose scope khi xong | Singleton / `BackgroundService` thật sự cần sống lâu nhưng mỗi lần làm việc cần service Scoped |
| `IDbContextFactory<T>` (`AddDbContextFactory`) | Riêng cho EF Core: tự tạo `DbContext` khi cần |

```csharp
public class SomeSingleton
{
    private readonly IServiceScopeFactory _scopeFactory;   // IServiceScopeFactory là Singleton → inject an toàn

    public SomeSingleton(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public async Task DoWorkAsync()
    {
        await using var scope = _scopeFactory.CreateAsyncScope();   // giống một "request" riêng
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        // ... dùng db; hết khối using → scope dispose → db dispose
    }
}
```

Code chạy lúc khởi động (seed dữ liệu, migrate) trong `Program.cs` cũng vậy: `using var scope = app.Services.CreateScope();` rồi lấy service từ `scope.ServiceProvider`, **không** lấy thẳng từ `app.Services`.

---

## 3. Thực hành (→ README mục 3.A)

**Đã tạo sẵn:**
- Project `src/10_DependencyInjection/LifetimeLab` (`DependencyInjectionLab`, .NET 10), đã thêm vào solution.
- `Services/Operation.cs`: class `Operation` mang `OperationId` (Guid), 3 interface `ITransientOperation` / `IScopedOperation` / `ISingletonOperation`.
- `Services/OperationReporter.cs`: nơi inject thứ hai trong cùng request.
- `Services/StatsCache.cs`: service sẽ là Singleton nhưng nhận `IScopedOperation` — **cố ý gây captive dependency**.
- `Workers/ReportWorker.cs`: `BackgroundService` chạy mỗi 3 giây, phần lấy service đang `TODO`.
- `Program.cs`: endpoint `/lifetimes`, `/cache` sẵn; các `TODO (bước N)` cho phần đăng ký. Request mẫu trong `DependencyInjectionLab.http`.

**Bước 1 — đăng ký 3 lifetime (tự viết).** Trong `Program.cs`: `Operation` qua 3 interface với 3 lifetime, `OperationReporter` Scoped. Chạy app, gọi `/lifetimes` **hai lần**.

**Bước 2 — gây captive dependency.** Đăng ký `StatsCache` là **Singleton**.
1. Chạy bình thường (Development) — app có lên không?
2. Chạy giả lập Production (PowerShell, đứng ở thư mục gốc `learning-notes`):
   ```powershell
   $env:ASPNETCORE_ENVIRONMENT = "Production"
   dotnet run --project src/10_DependencyInjection/LifetimeLab --no-launch-profile --urls http://localhost:5246
   ```
   Gọi `/cache` hai lần. (Xong thì `Remove-Item Env:ASPNETCORE_ENVIRONMENT` hoặc mở terminal mới.)

> Phải có `--no-launch-profile`: không có thì `dotnet run` lấy profile trong `launchSettings.json`, profile đó đặt `ASPNETCORE_ENVIRONMENT=Development` **ghi đè** biến bạn vừa set (bẫy 4.E).

**Bước 3 — sửa `StatsCache` (tự viết).** Nhận `IServiceScopeFactory` thay vì `IScopedOperation`; mỗi lần `GetOperationId()` tạo scope mới, lấy `IScopedOperation` từ scope (mục 2.C). Chạy lại Production, gọi `/cache` hai lần.

**Bước 4 — background job dùng service Scoped (tự viết).** Trong `ReportWorker`: inject `IServiceScopeFactory`, mỗi vòng lặp tạo scope, lấy `IScopedOperation`, log `OperationId`. Đăng ký `AddHostedService<ReportWorker>()`. Xem console vài vòng.

**Bước 5 — bật kiểm tra ở mọi môi trường (tự viết).** Thêm `UseDefaultServiceProvider` (mục 2.B). Tạm trả `StatsCache` về nhận `IScopedOperation` (hoặc thêm một Singleton nhận Scoped), chạy Production như bước 2.

**Đoán trước khi chạy:**
1. Bước 1: trong **một** request, 2 Guid của Transient giống hay khác? Scoped? Giữa **hai** request thì sao?
2. Bước 2.1: app báo lỗi lúc **khởi động** hay lúc **gọi `/cache`**? Lỗi gì?
3. Bước 2.2 (Production): gọi `/cache` hai lần, hai Guid giống hay khác? Có lỗi không?
4. Đổi `StatsCache` nhận `ITransientOperation` thay vì `IScopedOperation`, chạy Development — có lỗi không?
5. Bước 4: nếu `ReportWorker` nhận thẳng `IScopedOperation` qua constructor thì sao?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. Transient: **khác** nhau ngay trong một request (mỗi lần inject một instance). Scoped: **giống** nhau trong một request, **khác** giữa hai request. Singleton: giống nhau mãi.
2. Lúc **khởi động** — `ValidateOnBuild` kiểm tra cả cây phụ thuộc trong `Build()`: `Cannot consume scoped service 'IScopedOperation' from singleton 'StatsCache'`. App không lên.
3. **Giống nhau**, không lỗi — `IScopedOperation` bị giữ trong Singleton, mọi request dùng chung. Sau bước 3 thì mỗi lần một Guid mới.
4. **Không lỗi** ở cả Development lẫn Production — Transient bị giữ mãi nhưng không kiểm tra nào bắt (bẫy 4.B).
5. Development: app không khởi động — `Cannot consume scoped service 'IScopedOperation' from singleton 'Microsoft.Extensions.Hosting.IHostedService'`. Production: chạy, nhưng mọi vòng lặp cùng một Guid.

</details>

---

## 4. Bẫy thường gặp (→ README mục 4.A–F)

### A. Singleton (hoặc `BackgroundService`) nhận service Scoped qua constructor

- **Vấn đề**: Development báo lỗi ngay, nhưng Production **im lặng** — instance Scoped (thường là `DbContext`) bị mọi request / mọi vòng lặp dùng chung → lỗi chạy song song, dữ liệu cũ, rò bộ nhớ. Bug chỉ lộ ra khi có tải thật.
- **Best Practice**: Singleton / hosted service dùng `IServiceScopeFactory` tạo scope cho mỗi lần làm việc; bật `ValidateScopes` + `ValidateOnBuild` ở mọi môi trường để lỗi lộ sớm.

### B. Singleton nhận service Transient

- **Vấn đề**: không môi trường nào báo lỗi (đã thử), nhưng Transient chỉ được tạo một lần và sống mãi trong Singleton. Nếu Transient đó giữ state hoặc lại phụ thuộc vào thứ không thread-safe → lỗi khó tìm.
- **Best Practice**: khi đăng ký Singleton, đọc constructor của nó — mọi phụ thuộc phải là Singleton thật sự an toàn khi dùng chung.

### C. Lấy service Scoped thẳng từ `app.Services`

- **Vấn đề**: code seed / migrate lúc khởi động viết `app.Services.GetRequiredService<AppDbContext>()` → Development: `Cannot resolve scoped service ... from root provider`; Production: chạy được nhưng `DbContext` đó nằm ở root, sống như Singleton và chỉ được dispose khi app tắt.
- **Best Practice**: `using var scope = app.Services.CreateScope();` rồi `scope.ServiceProvider.GetRequiredService<AppDbContext>()`.

### D. Resolve Transient `IDisposable` từ root

- **Vấn đề**: container giữ tham chiếu tới mọi instance `IDisposable` nó tạo để dispose sau. Lấy từ root thì "sau" là **lúc app tắt** (đã thử: resolve 1000 lần từ `app.Services` → `created = 1000`, `disposed = 0`) → rò bộ nhớ. Lấy trong request thì dispose ngay khi hết request.
- **Best Practice**: chỉ resolve trong scope (request, hoặc scope tự tạo); service cần tạo nhiều instance tạm thì dùng factory và tự dispose.

### E. Thử Production bằng `dotnet run` nhưng vẫn chạy Development (gặp khi soạn bài)

- **Vấn đề**: `$env:ASPNETCORE_ENVIRONMENT = "Production"` rồi `dotnet run` → log vẫn `Hosting environment: Development`, vì profile trong `launchSettings.json` ghi đè biến môi trường. Kết luận sai "Production cũng báo lỗi".
- **Best Practice**: `dotnet run --no-launch-profile`, hoặc `--launch-profile` một profile Production; luôn đọc dòng `Hosting environment:` trong log để chắc.

### F. Tạo scope trong constructor của Singleton (gặp khi làm bài)

- **Vấn đề**: "sửa" captive bằng cách inject `IServiceScopeFactory` nhưng gọi `CreateScope().ServiceProvider.GetRequiredService<IScopedOperation>()` **trong constructor** rồi lưu vào field → constructor của Singleton chạy một lần → vẫn một instance Scoped dùng mãi (Production: mọi request cùng Guid). Tệ hơn: constructor giờ chỉ còn `IServiceScopeFactory` nên **`ValidateOnBuild` không còn bắt được** — lỗi bị giấu đi. Scope cũng không bao giờ được dispose.
- **Best Practice**: field chỉ giữ **factory**; tạo scope **bên trong method**, mỗi lần làm việc một scope, bọc `using` để dispose.

---

## 5. Câu hỏi tự kiểm tra (→ README mục 5, câu 1–3)

**Câu hỏi 1: Transient, Scoped, Singleton khác nhau thế nào? Cho ví dụ mỗi loại.**

- **Trả lời**:
  - Transient: mỗi lần inject một instance mới — service nhẹ, không state (validator, mapper).
  - Scoped: một instance cho mỗi scope (mỗi request), dùng chung trong request — `DbContext`, service nghiệp vụ.
  - Singleton: một instance cả đời app — cache, config, `ILogger<T>`; phải thread-safe vì mọi request dùng chung.

**Câu hỏi 2: Captive dependency là gì? Vì sao Development báo lỗi mà Production thì không?**

- **Trả lời**:
  - Service sống lâu (Singleton) giữ một service sống ngắn hơn (Scoped / Transient) qua constructor → service sống ngắn bị kéo dài thành Singleton, vd. một `DbContext` dùng chung cho mọi request.
  - `ValidateScopes` / `ValidateOnBuild` chỉ bật mặc định ở Development (vì tốn chi phí) → Production không kiểm tra, lỗi âm thầm. Bật ở mọi môi trường bằng `UseDefaultServiceProvider`. Transient trong Singleton thì không kiểm tra nào bắt.

**Câu hỏi 3: `BackgroundService` (hoặc một Singleton) cần dùng `DbContext` thì làm thế nào?**

- **Trả lời**:
  - Không inject `DbContext` qua constructor. Inject `IServiceScopeFactory`, mỗi lần làm việc `CreateAsyncScope()`, lấy `DbContext` từ `scope.ServiceProvider`, xong thì dispose scope — mỗi lần chạy như một request riêng.
  - Riêng EF Core có thể dùng `IDbContextFactory<T>` để tự tạo và dispose context.
