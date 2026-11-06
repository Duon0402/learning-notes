# Nháp buổi 28: Refactor theo Service + Repository, Scrutor auto-registration

> Kế hoạch TECH: buổi #28 · Kết quả cần có: **TodoApi tách Controller → Service → Repository, đăng ký DI tự động bằng Scrutor**.
>
> File nháp — khi xong mục 10 sẽ gộp vào [README.md](../README.md) theo vị trí ghi ở từng phần, rồi xóa thư mục `drafts/`.
>
> Buổi này Claude viết code (thoả thuận buổi 26–28); bạn đoán kết quả và trả lời câu hỏi. Cài đặt theo quan điểm đã chốt ở buổi 27: repository riêng theo nghiệp vụ, không generic, không có `Save()`.

---

## 1. Mục tiêu (→ README mục 1)

- Cài đặt thiết kế buổi 27: Controller → Service → Repository, `IUnitOfWork` lưu một lần ở cuối nghiệp vụ.
- Đăng ký DI tự động bằng **Scrutor** thay cho từng dòng `AddScoped` — và biết các bẫy của việc quét assembly.

---

## 2. Bản chất kỹ thuật (→ README mục 2.K–M)

### K. Ba tầng sau khi refactor

```
TodosController ──► ITodoService ──► ITodoRepository ──► AppDbContext.Todos
  (HTTP)              (nghiệp vụ)  └─► IUnitOfWork ─────► AppDbContext.SaveChangesAsync()
```

| Tầng | Biết gì | Không biết gì |
|---|---|---|
| Controller | HTTP: route, status code, `IActionResult` | EF, SQL |
| Service | Nghiệp vụ: "category còn todo thì không xóa", `todo.Id = 0` | `AppDbContext`, LINQ của EF |
| Repository | Cách lấy / ghi dữ liệu bằng EF: `AsNoTracking`, `FindAsync`, projection, `ExecuteDeleteAsync` | HTTP, quy tắc nghiệp vụ |

- Repository **chỉ đánh dấu** thay đổi (`Add`, `Remove`, sửa entity đang tracking); **service** gọi `IUnitOfWork.SaveChangesAsync()` một lần.
- `UnitOfWork` chỉ bọc `AppDbContext.SaveChangesAsync()`. Vì `AppDbContext` Scoped nên repository và `UnitOfWork` trong một request dùng **cùng một** context (buổi 27).
- Đã thử: `repo.Add(todo)` mà không `SaveChanges` → database **0 dòng**, `todo.Id` vẫn `0`.
- Ngoại lệ: `ExecuteDeleteAsync` / `ExecuteUpdateAsync` chạy SQL **ngay**, không qua Change Tracker → nằm **ngoài** Unit of Work (đã thử: xóa xong không `SaveChanges`, todo vẫn mất). Dùng được cho thao tác đơn lẻ (`DELETE /todos/{id}`), nhưng không rollback cùng các thay đổi khác.

Tách tracking / không tracking bằng **tên method**: `GetByIdAsync` (AsNoTracking, để đọc) và `FindForUpdateAsync` (tracking, để sửa rồi lưu).

### L. Scrutor: quét assembly để đăng ký

Trước (buổi 26) — mỗi class một dòng, thêm class mới phải nhớ sửa:

```csharp
services.AddScoped<ITodoService, TodoService>();
services.AddScoped<ICategoryService, CategoryService>();
// + 3 dòng repository, UnitOfWork...
```

Sau — [Extensions/ServiceCollectionExtensions.cs](../TodoApi/Extensions/ServiceCollectionExtensions.cs), package `Scrutor` 7.0.0:

```csharp
services.Scan(scan => scan
    .FromAssemblyOf<TodoService>()                       // 1. Quét assembly nào
    .AddClasses(classes => classes.InNamespaces(          // 2. Lấy class nào
        typeof(TodoService).Namespace!,
        typeof(TodoRepository).Namespace!))
    .AsImplementedInterfaces()                           // 3. Đăng ký dưới service type nào
    .WithScopedLifetime());                              // 4. Lifetime
```

Kết quả (đã in `IServiceCollection`): đúng 5 đăng ký `ICategoryService → CategoryService`, `ITodoService → TodoService`, `ICategoryRepository`, `ITodoRepository`, `IUnitOfWork` — tất cả Scoped.

| Bước | Lựa chọn hay gặp |
|---|---|
| Nguồn | `FromAssemblyOf<T>()`, `FromAssemblies(...)`, `FromApplicationDependencies()` |
| Lọc class | `InNamespaces(...)`, `Where(t => t.Name.EndsWith("Service"))`, `AssignableTo<IMarker>()` |
| Service type | `AsImplementedInterfaces()` · `AsMatchingInterface()` (chỉ `IFoo` cho `Foo`) · `AsSelf()` · `AsSelfWithInterfaces()` |
| Trùng đăng ký | `UsingRegistrationStrategy(Append / Skip / Replace / Throw)` — mặc định Append |
| Lifetime | `WithScopedLifetime()` / `WithTransientLifetime()` / `WithSingletonLifetime()` |

### M. Scrutor chỉ là đăng ký tay viết gọn

- Scrutor chỉ **thêm `ServiceDescriptor`** vào `IServiceCollection` lúc khởi động — runtime vẫn là container mặc định của ASP.NET Core, không chậm thêm khi resolve.
- `ValidateOnBuild` (Development) vẫn bắt lỗi thiếu đăng ký: đã thử chỉ quét namespace `Services` (quên `Repositories`) → `builder.Build()` ném `AggregateException: ... Unable to resolve service for type 'TodoApi.Repositories.ICategoryRepository' while attempting to activate 'TodoApi.Services.CategoryService'`.
- Đổi lại: nhìn file đăng ký **không còn thấy danh sách** service — phải hiểu quy ước (namespace / hậu tố tên) mới biết class nào được đăng ký.

---

## 3. Thực hành (→ README mục 3.D)

> Claude viết code; thí nghiệm Scrutor chạy trên bản sao `TodoApi` (in `IServiceCollection` sau từng kiểu `Scan`).

Thay đổi trong [TodoApi/](../TodoApi/):

| File | Thay đổi |
|---|---|
| `Repositories/ITodoRepository.cs`, `TodoRepository.cs` | Mới — `GetAllAsync`, `GetByIdAsync`, `FindForUpdateAsync`, `Add`, `DeleteByIdAsync` |
| `Repositories/ICategoryRepository.cs`, `CategoryRepository.cs` | Mới — `GetAllAsync`, `GetSummaryAsync`, `FindAsync`, `HasTodosAsync`, `Add`, `Remove` |
| `Repositories/IUnitOfWork.cs`, `UnitOfWork.cs` | Mới — `SaveChangesAsync()` bọc `AppDbContext` |
| `Services/TodoService.cs`, `CategoryService.cs` | Bỏ `AppDbContext`, nhận repository + `IUnitOfWork` |
| `Extensions/ServiceCollectionExtensions.cs` | `AddScoped` từng dòng → `services.Scan(...)` |
| `TodoApi.csproj` | Thêm `Scrutor` 7.0.0 |

Controller và `ITodoService` / `ICategoryService` **không đổi một dòng** — tách tầng đúng thì sửa tầng dưới không lan lên trên. Đã chạy lại: Todo 200 / 201 / 204 / 404, PUT id không tồn tại 404; Category POST 201, DELETE còn todo 409, rỗng 204, không tồn tại 404; summary 200.

`DevController` (seed dữ liệu khi học) vẫn dùng thẳng `AppDbContext` — công cụ dev, không đáng thêm tầng.

**Đoán:**
1. Bỏ bộ lọc `InNamespaces`, chỉ còn `.AddClasses().AsImplementedInterfaces()` — ngoài 5 service / repository, còn class nào của project bị đăng ký?
2. `Program.cs` đã có `AddScoped<ITodoService, TodoService>()` rồi gọi thêm `Scan(...)`. Có bao nhiêu đăng ký `ITodoService`?
3. Class `ClockAndId : IClock, IIdGen`, quét bằng `AsImplementedInterfaces().WithScopedLifetime()`. Trong **một scope**, resolve `IClock` và `IIdGen` — cùng instance không?
4. Quên quét namespace `Repositories`. Lỗi xuất hiện lúc nào: lúc build, lúc khởi động, hay lúc gọi API?
5. `todoRepo.DeleteByIdAsync(id)` (bên trong `ExecuteDeleteAsync`) mà service **không** gọi `SaveChangesAsync()`. Todo còn trong database không?

<details>
<summary>Kết quả (đã chạy)</summary>

1. `AppDbContext` bị đăng ký **7 lần** dưới các interface nó implement: `IDisposable`, `IAsyncDisposable`, `IInfrastructure<IServiceProvider>`, `IDbContextDependencies`, `IDbSetCache`, `IDbContextPoolable`, `IResettableService`. Controller không bị đăng ký (`ControllerBase` không implement interface nào). → Luôn lọc (namespace / hậu tố / interface đánh dấu).
2. **2** — mặc định `RegistrationStrategy.Append`; resolve `ITodoService` lấy cái cuối, `IEnumerable<ITodoService>` nhận cả hai. `UsingRegistrationStrategy(RegistrationStrategy.Skip)` → còn 1.
3. **Không** (`False`) — `AsImplementedInterfaces` tạo một đăng ký riêng cho mỗi interface → 2 instance. Muốn chung một instance: `AsSelfWithInterfaces()` → `True`.
4. **Lúc khởi động** (`builder.Build()`) ở Development — `ValidateOnBuild` kiểm tra `CategoryService` cần `ICategoryRepository` mà không có. Production không validate → lỗi 500 lúc gọi API (buổi 25).
5. **Không còn** — `ExecuteDeleteAsync` chạy `DELETE` ngay, không chờ `SaveChanges` → nằm ngoài Unit of Work.

</details>

---

## 4. Bẫy thường gặp (→ README mục 4.O–R)

### O. Quét không lọc

- **Vấn đề**: `.AddClasses().AsImplementedInterfaces()` đăng ký mọi class có interface: `AppDbContext` thành `IDisposable`, `IAsyncDisposable`... (đã thử: 7 đăng ký thừa); class tiện ích, class của test... cũng vào container.
- **Best Practice**: lọc bằng namespace (`InNamespaces`), hậu tố tên (`Where(t => t.Name.EndsWith("Service"))`) hoặc interface đánh dấu (`AssignableTo<IScopedService>()`).

### P. Vừa đăng ký tay vừa quét

- **Vấn đề**: mặc định Append → đăng ký trùng (đã thử: 2 đăng ký `ITodoService`). Lifetime khác nhau giữa hai đăng ký thì cái cuối thắng — rất khó đoán.
- **Best Practice**: một nguồn đăng ký cho mỗi service; nếu cần đăng ký tay riêng (factory, lifetime khác) thì đặt **trước** `Scan` và dùng `UsingRegistrationStrategy(RegistrationStrategy.Skip)`.

### Q. Một class nhiều interface với `AsImplementedInterfaces`

- **Vấn đề**: mỗi interface một đăng ký → cùng scope (thậm chí Singleton) vẫn ra 2 instance (đã thử: `ReferenceEquals` = `False`). State trong class bị tách đôi.
- **Best Practice**: dùng `AsSelfWithInterfaces()` khi class cần là một instance cho mọi interface; `AsMatchingInterface()` khi chỉ muốn `IFoo` cho `Foo`.

### R. `ExecuteDeleteAsync` / `ExecuteUpdateAsync` trong repository

- **Vấn đề**: chạy SQL ngay, không qua Change Tracker → không nằm trong Unit of Work; nghiệp vụ lỗi ở bước sau thì phần đã xóa / sửa **không rollback** (đã thử: không `SaveChanges` mà todo vẫn mất).
- **Best Practice**: chỉ dùng cho thao tác đơn lẻ; cần nhiều bước cùng thành công / thất bại thì `Remove` + `SaveChanges`, hoặc bọc `BeginTransactionAsync()`. Ghi chú rõ ở interface repository (như `ITodoRepository.DeleteByIdAsync`).

---

## 5. Câu hỏi tự kiểm tra (→ README mục 5, câu 10–12)

**Câu hỏi 10: Sau khi refactor, Controller, Service, Repository mỗi tầng làm gì? Ai gọi `SaveChanges`?**

- **Trả lời**:
  - Controller: HTTP (route, nhận request, trả status code). Service: nghiệp vụ, không biết EF. Repository: lấy / ghi dữ liệu bằng EF, method đặt tên theo ý định.
  - Repository chỉ đánh dấu thay đổi; service gọi `IUnitOfWork.SaveChangesAsync()` một lần cuối nghiệp vụ — một transaction cho mọi repository vì cùng `AppDbContext` Scoped.

**Câu hỏi 11: Scrutor làm gì? Được và mất gì so với `AddScoped` từng dòng?**

- **Trả lời**:
  - Quét assembly lúc khởi động, lọc class, tự thêm đăng ký (`AsImplementedInterfaces`, lifetime). Runtime vẫn là container mặc định.
  - Được: thêm service mới không phải sửa file đăng ký, không quên đăng ký. Mất: không nhìn thấy danh sách đăng ký; quét không lọc thì đăng ký thừa (vd. `AppDbContext` thành `IDisposable`); đăng ký tay + quét thì trùng.

**Câu hỏi 12: Class `A : IX, IY` đăng ký bằng `AsImplementedInterfaces().WithScopedLifetime()`. Trong một request, `IX` và `IY` có cùng instance không? Muốn cùng thì làm sao?**

- **Trả lời**:
  - Không — mỗi interface một đăng ký riêng → 2 instance.
  - Dùng `AsSelfWithInterfaces()`: đăng ký `A` một lần, các interface trỏ về cùng instance đó.
