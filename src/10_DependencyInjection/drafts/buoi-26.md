# Nháp buổi 26: Tách Service layer, đăng ký DI cho toàn bộ project

> Kế hoạch TECH: buổi #26 · Kết quả cần có: **Controller chỉ còn gọi Service, không còn logic nghiệp vụ**.
>
> File nháp — khi xong mục 10 sẽ gộp vào [README.md](../README.md) theo vị trí ghi ở từng phần, rồi xóa thư mục `drafts/`.
>
> Project: `src/10_DependencyInjection/TodoApi` — chép từ API mục 09 (Todo + Category, EF Core + SQLite), buổi 26–28 refactor dần trên project này.

---

## 1. Mục tiêu (→ README mục 1)

- Tách **Service layer**: controller chỉ lo HTTP, nghiệp vụ và truy cập dữ liệu nằm trong service.
- Biết cách service báo "không tìm thấy / vi phạm quy tắc" cho controller **mà không dính tới HTTP**.
- Đăng ký DI cho cả project gọn trong một extension method, chọn đúng lifetime.

---

## 2. Bản chất kỹ thuật (→ README mục 2.D–F)

### D. Vì sao tách Service layer

Trước khi tách, `CategoriesController.Delete` làm tất cả: tìm category, kiểm tra quy tắc "còn todo thì không xóa", xóa, lưu, rồi chọn status code. Sau khi tách:

| | Controller | Service |
|---|---|---|
| Lo việc | **HTTP**: route, model binding, validate request, chọn status code (200 / 201 / 204 / 404 / 409) | **Nghiệp vụ**: quy tắc, truy vấn, ghi dữ liệu |
| Phụ thuộc | Interface của service (`ITodoService`) | `AppDbContext` (sau này: Repository) |
| Biết về HTTP? | Có | **Không** — không `IActionResult`, không `HttpContext`, không status code |

Lợi ích:
- **Dùng lại**: cùng một `TodoService` gọi được từ Controller, Minimal API, `BackgroundService`, message consumer (track Microservices).
- **Test được**: unit test service không cần dựng web server; controller test được bằng service giả (mock) — buổi 50–51.
- **Một chỗ cho quy tắc**: quy tắc "còn todo thì không xóa" nằm trong `CategoryService`, ai gọi xóa cũng phải qua nó.
- Controller chỉ phụ thuộc **interface** → đổi cách cài đặt (EF Core → Dapper, thêm cache) không phải sửa controller.

### E. Service báo kết quả cho controller thế nào

Service không được trả `NotFound()` / `Conflict()` (đó là HTTP). Các cách hay dùng:

| Cách | Ví dụ | Hợp khi |
|---|---|---|
| `null` / `bool` | `GetByIdAsync` → `null`; `UpdateAsync` → `false` = không tồn tại | Chỉ có 2 khả năng — đơn giản nhất |
| **enum kết quả** | `DeleteCategoryResult { Deleted, NotFound, HasTodos }` | Vài khả năng rõ ràng; controller `switch` sang status code |
| Exception tự định nghĩa + xử lý tập trung | `throw new NotFoundException(...)` → middleware / `IExceptionHandler` đổi thành 404 | Nhiều tầng gọi lồng nhau; code chính gọn — nhưng dùng exception cho luồng bình thường thì tốn và khó theo dõi |
| Result pattern | `Result<T>` mang `IsSuccess`, `Error` (tự viết hoặc thư viện) | Project lớn muốn thống nhất một kiểu trả lỗi |

Bài này dùng `null` / `bool` / enum — đủ rõ, không thêm thư viện.

```csharp
// Controller: chỉ "dịch" kết quả nghiệp vụ sang HTTP
var result = await _categoryService.DeleteAsync(id);
return result switch
{
    DeleteCategoryResult.NotFound => NotFound(),
    DeleteCategoryResult.HasTodos => Conflict(new { message = "..." }),
    _ => NoContent()
};
```

### F. Đăng ký DI cho cả project

```csharp
public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddApplicationServices(this IServiceCollection services)
    {
        services.AddScoped<ITodoService, TodoService>();
        services.AddScoped<ICategoryService, CategoryService>();
        return services;   // trả về để gọi nối tiếp được
    }
}

// Program.cs
builder.Services.AddApplicationServices();
```

- **Lifetime**: service dùng `AppDbContext` (Scoped) → service cũng **Scoped** (buổi 25: Singleton giữ Scoped là captive dependency).
- **Controller không phải service đăng ký trong DI** — MVC tự tạo controller mỗi request và lấy tham số constructor từ DI. Vì vậy `ValidateOnBuild` **không kiểm tra** constructor của controller: quên đăng ký `ITodoService` thì app vẫn khởi động, chỉ lỗi khi gọi endpoint (đã thử).
- Extension method: `Program.cs` gọn, mỗi tầng / module có hàm `AddXxx()` riêng — cách các thư viện vẫn làm (`AddControllers()`, `AddDbContext()`...). Buổi 28 thay danh sách đăng ký tay bằng Scrutor (quét assembly).

---

## 3. Thực hành (→ README mục 3.B)

> Buổi 26–28: phần này đã làm nhiều ở công việc → **Claude viết code**, bạn đọc thay đổi và trả lời câu hỏi. Các bước dưới đây mô tả việc đã làm.

**Đã tạo sẵn:**
- Mục 10 giờ có 2 project: `LifetimeLab/` (lab buổi 25, đã chuyển vào đây) và **`TodoApi/`** (chép từ mục 09, namespace `TodoApi`, cổng **5088**). Bỏ phần Dapper / bench — mục 09 vẫn giữ.
- `TodoApi` ở trạng thái **trước khi tách**: `TodosController`, `CategoriesController` dùng thẳng `AppDbContext`. `CategoriesController` có thêm `GET` danh sách, `POST` tạo category và quy tắc **xóa category còn todo → 409 Conflict**.
- `Services/ITodoService.cs`, `ICategoryService.cs` (kèm enum `DeleteCategoryResult`): interface đã viết sẵn, chú thích ý nghĩa giá trị trả về.
- `Services/TodoService.cs`, `CategoryService.cs`: constructor nhận `AppDbContext`, các method `TODO`.
- `Extensions/ServiceCollectionExtensions.cs`: `AddApplicationServices()` rỗng, `TODO`.
- `TodoApi.http`: request cho categories (tạo, xóa 404 / 409 / 204, seed); `postman/TodoApi.postman_collection.json`: 9 request Todo.

**Bước 0 — tạo database.** Đứng ở thư mục gốc `learning-notes`:

```powershell
dotnet ef database update --project src/10_DependencyInjection/TodoApi
```

**Bước 1 — viết service (tự viết).** Chuyển logic từ hai controller sang `TodoService`, `CategoryService` — giữ nguyên cách query của mục 09, chỉ đổi kiểu trả về theo interface. Quy tắc "còn todo thì không xóa" trả `DeleteCategoryResult.HasTodos`.

**Bước 2 — controller chỉ gọi service (tự viết).** Hai controller nhận `ITodoService` / `ICategoryService` thay cho `AppDbContext`; mỗi action: gọi service → đổi kết quả thành status code (mục 2.E). Xong bước này, controller **không còn** `using Microsoft.EntityFrameworkCore` hay `TodoApi.Data`.

**Bước 3 — đăng ký (tự viết).** Điền `AddApplicationServices()`, gọi trong `Program.cs` ở chỗ `TODO (bước 3)`.

**Bước 4 — test.** Chạy profile `http` (cổng 5088). Postman: import collection, chạy 9 request Todo — phải xanh như trước khi refactor. File `.http`: seed → tạo category rỗng → xóa category có todo (409) → xóa category rỗng (204) → xóa id không tồn tại (404).

`DevController` (seed) vẫn dùng thẳng `AppDbContext` — công cụ dev, không phải nghiệp vụ, để nguyên.

**Đoán trước khi chạy:**
1. Làm xong bước 1–2 nhưng **quên bước 3**: app có khởi động không? Lỗi gì, lúc nào?
2. Đăng ký `AddSingleton<ITodoService, TodoService>()`: chuyện gì xảy ra (Development)?
3. Hai service phụ thuộc lẫn nhau qua constructor (A cần B, B cần A): chuyện gì xảy ra?
4. Vì sao `CategoryService.DeleteAsync` trả enum mà không trả `bool` như `TodoService.DeleteAsync`?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. App **vẫn khởi động** (controller không được `ValidateOnBuild` kiểm tra). Gọi `/api/todos` → **500**: `Unable to resolve service for type 'TodoApi.Services.ITodoService' while attempting to activate 'TodoApi.Controllers.TodosController'.`
2. App **không khởi động**: `Cannot consume scoped service 'TodoApi.Data.AppDbContext' from singleton 'TodoApi.Services.ITodoService'.` — captive dependency của buổi 25.
3. App không khởi động (Development): `A circular dependency was detected for the service of type '...A'.` — container không thể tạo A khi chưa có B và ngược lại.
4. Xóa category có **3 kết quả** (xóa được / không tồn tại / còn todo) → controller cần phân biệt để trả 204 / 404 / 409; `bool` chỉ chứa được 2.

</details>

---

## 4. Bẫy thường gặp (→ README mục 4.G–J)

### G. Service biết về HTTP

- **Vấn đề**: service trả `IActionResult`, nhận `HttpContext`, hay ném exception mang status code → service chỉ dùng được từ controller (không từ background job, consumer, Minimal API), unit test phải dựng HTTP.
- **Best Practice**: service trả kiểu nghiệp vụ (`TodoItem?`, `bool`, enum, `Result<T>`); controller là nơi duy nhất đổi kết quả sang status code.

### H. Quên đăng ký service — app vẫn khởi động

- **Vấn đề**: controller không nằm trong DI container nên `ValidateOnBuild` không kiểm tra constructor của nó → thiếu đăng ký chỉ lộ ra khi gọi đúng endpoint đó (500, đã thử). Endpoint ít dùng có thể lọt lên production.
- **Best Practice**: gom đăng ký vào `AddApplicationServices()` để dễ rà; có integration test gọi qua mọi endpoint (buổi 52); buổi 28 dùng Scrutor để không phải nhớ đăng ký tay.

### I. Đăng ký service dùng `DbContext` là Singleton

- **Vấn đề**: `AddSingleton<ITodoService, TodoService>()` trong khi `TodoService` nhận `AppDbContext` → captive dependency (Development: app không khởi động, đã thử; Production: một `DbContext` cho mọi request).
- **Best Practice**: lifetime của service ≤ lifetime của thứ nó phụ thuộc — dùng `DbContext` thì Scoped.

### J. Service phụ thuộc vòng tròn

- **Vấn đề**: `TodoService` cần `CategoryService` và `CategoryService` cần `TodoService` → `A circular dependency was detected` (đã thử). Thường là dấu hiệu chia trách nhiệm chưa rõ.
- **Best Practice**: tách phần dùng chung ra service thứ ba mà cả hai cùng phụ thuộc; hoặc để một bên gọi thẳng dữ liệu nó cần thay vì gọi service kia.

---

## 5. Câu hỏi tự kiểm tra (→ README mục 5, câu 4–6)

**Câu hỏi 4: Vì sao tách Service layer? Controller làm gì, service làm gì?**

- **Trả lời**:
  - Controller chỉ lo HTTP: nhận request, validate, gọi service, đổi kết quả sang status code. Service lo nghiệp vụ và truy cập dữ liệu, không biết gì về HTTP.
  - Lợi ích: dùng lại service ở nơi khác (Minimal API, background job, consumer), unit test service / mock service khi test controller, quy tắc nghiệp vụ nằm một chỗ, đổi cách cài đặt không phải sửa controller.

**Câu hỏi 5: Service báo "không tìm thấy" hay "vi phạm quy tắc" cho controller thế nào mà không dính tới HTTP?**

- **Trả lời**:
  - Trả kiểu nghiệp vụ: `null` / `bool` khi chỉ có 2 khả năng, enum kết quả khi có nhiều khả năng, hoặc Result pattern; controller `switch` sang 404 / 409...
  - Hoặc ném exception tự định nghĩa (`NotFoundException`) rồi xử lý tập trung bằng middleware / `IExceptionHandler` — gọn nhưng dùng exception cho luồng bình thường thì tốn và khó theo dõi.

**Câu hỏi 6: Service dùng `DbContext` đăng ký lifetime gì? Đăng ký cho cả project thế nào cho gọn?**

- **Trả lời**:
  - Scoped — `DbContext` là Scoped, service sống lâu hơn (Singleton) sẽ giữ nó thành captive dependency.
  - Gom các dòng `AddScoped<IXxxService, XxxService>()` vào một extension method `AddApplicationServices(this IServiceCollection)`, `Program.cs` chỉ gọi một dòng. Project lớn dùng Scrutor quét assembly để tự đăng ký.
