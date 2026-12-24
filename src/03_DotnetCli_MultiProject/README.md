# Mục 3: .NET CLI & Cấu Trúc Solution Đa Dự Án (Core, Api, Tests)

> Roadmap: [roadmap.sh/aspnet-core](https://roadmap.sh/aspnet-core) → Learn the Basics of C# (.NET CLI) · Kế hoạch TECH: buổi #3
>
> Tra nhanh: [CHEATSHEET.md](CHEATSHEET.md)

## 1. Mục tiêu bài học (Why & What)
- **Vấn đề giải quyết**: 
  - Làm chủ toàn diện các thao tác dòng lệnh .NET CLI (`dotnet new`, `sln`, `add reference`, `build`, `test`, `publish`) trực tiếp từ terminal mà không cần phụ thuộc vào giao diện Visual Studio.
  - Thiết lập kiến trúc đa dự án với 3 project độc lập (`Core`, `Api`, `Tests`), phân định ranh giới trách nhiệm (Separation of Concerns), áp dụng quy tắc phụ thuộc một chiều và loại bỏ hoàn toàn lỗi tham chiếu vòng (Circular Dependency).
  - Hiểu rõ cơ chế đóng gói phần mềm và kiểm soát exit code của unit tests để phục vụ tự động hóa quy trình CI/CD.
- **Vị trí trong lộ trình (aspnet-core.pdf)**: 
  - Nằm ở nhánh nền tảng đầu tiên (*.NET CLI & C# Basics*) [15].
  - Là điều kiện tiên quyết trước khi bước vào các tầng Dependency Injection, Entity Framework Core và Microservices. Toàn bộ các pipeline tự động hóa (GitHub Actions, GitLab CI, Docker build) trong doanh nghiệp đều biên dịch, test và đóng gói ứng dụng qua các câu lệnh CLI này.

---

## 2. Bản chất kỹ thuật & Cơ chế bên dưới (Under the Hood)

### A. Vòng đời lệnh .NET CLI & Cơ chế thực thi bên dưới
- **`dotnet new <template>`**: Vận hành dựa trên .NET Template Engine. Đọc metadata từ các template định sẵn (như `classlib`, `webapi`, `xunit`) để sinh cấu trúc thư mục, mã khởi điểm và các file cấu hình `.csproj`, `.sln`.
- **`dotnet sln add <path>`**: Ghi đường dẫn tương đối của project vào file solution, giúp MSBuild nhận diện và quản lý toàn bộ cây dự án. Định dạng `.sln` cũ ghi kèm Project GUID; `.slnx` (XML, repo này dùng `learning-notes.slnx`) chỉ ghi đường dẫn.
- **`dotnet add reference <path>`**: Chèn trực tiếp thẻ `<ProjectReference Include="..." />` vào file `.csproj`. Thiết lập **Build Dependency Graph** để MSBuild tự động xác định thứ tự biên dịch từ tầng độc lập lên tầng phụ thuộc (`Core` biên dịch trước `Api`).
- **`dotnet build`**:
  - Tự động chạy ngầm `dotnet restore` nếu phát hiện có package mới hoặc thiếu `project.assets.json`.
  - Kích hoạt **Roslyn Compiler** biên dịch mã nguồn C# sang mã trung gian **CIL (Common Intermediate Language)** lưu dưới dạng file `.dll` tại `bin/Debug/netX.0/`.
  - Sinh file `.pdb` (Program Database) chứa bảng ánh xạ dòng code C# với bytecode để hỗ trợ debug.
- **`dotnet test`**: Khởi chạy VSTest Runner. Quét toàn bộ metadata assembly để tìm kiếm các phương thức được đánh dấu thuộc tính `[Fact]` hoặc `[Theory]`. Thực thi kiểm thử và trả về **Exit Code** hệ điều hành (Code `0`: toàn bộ test pass; Code khác `0`: có test fail, lập tức ngắt pipeline CI).
- **`dotnet publish`**: Thu gom toàn bộ file thực thi, dependencies bên thứ ba và cấu hình môi trường vào thư mục đích sẵn sàng triển khai lên server hoặc Docker.

### B. Cơ chế đóng gói triển khai: Framework-dependent vs. Self-contained
- **Framework-dependent (Mặc định)**:
  - Chỉ đóng gói mã nguồn C# đã compile và các file DLL của thư viện bên ngoài.
  - *Đặc điểm*: Artifact nhẹ (chỉ code của app và thư viện, thường vài MB), build nhanh; nhưng máy chủ đích bắt buộc phải cài sẵn .NET Runtime tương ứng.
- **Self-contained (`--self-contained -r <RID>`)**:
  - Đóng gói toàn bộ ứng dụng kèm theo **toàn bộ máy ảo .NET Runtime và thư viện hệ thống C++** dành riêng cho hệ điều hành mục tiêu (như `linux-x64`, `win-x64`).
  - *Đặc điểm*: Máy chủ đích không cần cài đặt .NET vẫn chạy được ứng dụng; tuy nhiên gói triển khai lớn hơn nhiều vì kèm cả runtime (thường từ vài chục tới hơn trăm MB tùy loại app; giảm được bằng `-p:PublishTrimmed=true`). Muốn biết con số thật thì publish thử và xem kích thước thư mục.
- **Các cờ tối ưu hóa quan trọng**:
  - `-c Release`: Tắt cờ Debug, bật tối ưu hóa mã biên dịch của Roslyn (JIT optimization, inlining).
  - `-p:PublishSingleFile=true`: Đóng gói toàn bộ assemblies và dependencies vào 1 file thực thi duy nhất.
  - `-p:PublishTrimmed=true`: Dùng IL Linker quét và cắt bỏ triệt để các class, method không bao giờ được gọi đến nhằm giảm dung lượng tối đa (hữu ích cho container/microservice).

### C. Quy tắc ranh giới phụ thuộc một chiều (Dependency Inversion Rule)
- **Tầng `Core` (Class Library)**: Trung tâm chứa Domain Entity, Interfaces và Business Logic thuần túy. Độc lập 100%, không được phép tham chiếu bất kỳ project nào khác trong solution.
- **Tầng `Api` (Web API)**: Tầng giao tiếp client, chứa Controllers/Endpoints, cấu hình Middlewares, và đăng ký Dependency Injection. Tham chiếu tới `Core`.
- **Tầng `Tests` (xUnit)**: Kiểm thử tự động. Tham chiếu tới `Core` để kiểm thử logic nghiệp vụ. Không tham chiếu `Api` (trừ khi viết Integration Test).
- **Quy tắc vàng**: Tuyệt đối không để `Core` tham chiếu ngược lại `Api` hoặc `Tests` để triệt tiêu lỗi biên dịch vòng (**Circular Dependency Error**).

---

## 3. Code thực hành & Kiểm chứng (Code & Verify)

### A. Tầng `Core`: Thiết kế Entity & Service nghiệp vụ

### B. Tầng `Api`: Đăng ký DI & Minimal API Endpoint

### C. Tầng `Tests`: Viết Unit Test kiểm thử logic nghiệp vụ

## 4. Bẫy thường gặp & Best Practices (Gotchas)

### A. Quản lý Solution và Project Reference
- **Bẫy quên cập nhật Solution (`.sln`)**:
  - `dotnet new` chỉ tạo project trên ổ cứng, không tự động thêm project vào solution.
  - Nếu quên chạy `dotnet sln add`, project có thể không được quản lý hoặc build thông qua solution.
  - **Best Practice**: Sau khi tạo project mới, luôn kiểm tra và thêm project vào solution bằng `dotnet sln add`.

- **Bẫy tham chiếu sai chiều (Circular Dependency)**:
  - Không để tầng `Core` tham chiếu ngược lại `Api` hoặc `Tests`.
  - Việc thiết lập dependency sai chiều khiến kiến trúc bị phụ thuộc chặt chẽ và có thể phát sinh lỗi tham chiếu vòng.
  - **Best Practice**: Duy trì dependency graph một chiều, từ tầng triển khai phụ thuộc vào tầng nghiệp vụ cốt lõi.

### B. Tối ưu hóa quá trình Publish và Docker
- **Bẫy lạm dụng Self-contained khi triển khai Docker**:
  - Các base image như `mcr.microsoft.com/dotnet/aspnet` đã tích hợp .NET Runtime tương ứng.
  - Publish Self-contained trong trường hợp này có thể khiến image tăng dung lượng không cần thiết.
  - **Best Practice**: Ưu tiên Framework-dependent khi sử dụng ASP.NET Core Runtime Image. Chỉ dùng Self-contained khi có yêu cầu triển khai đặc biệt.

- **Bẫy sử dụng PublishTrimmed không kiểm soát**:
  - IL Trimmer phân tích mã nguồn và loại bỏ các thành phần được xác định là không sử dụng.
  - Các thành phần được truy cập thông qua Reflection, Dynamic Loading hoặc một số cơ chế Serialization có thể bị loại bỏ ngoài ý muốn.
  - **Best Practice**: Chỉ bật `PublishTrimmed` khi đã kiểm thử đầy đủ trên artifact Release và xử lý các cảnh báo trimming.

### C. Tối ưu hóa Pipeline CI/CD
- **Bẫy Restore lặp lại không cần thiết**:
  - `dotnet build` mặc định có thể thực hiện Restore trước khi biên dịch.
  - Nếu pipeline đã chạy `dotnet restore`, việc Restore lại trong các bước tiếp theo có thể gây lãng phí thời gian.
  - **Best Practice**: Sử dụng `--no-restore` cho Build và `--no-build` cho Test khi đã có artifact build hợp lệ.

- **Lưu ý về thứ tự thực thi**:
  - `dotnet restore`: Khôi phục dependencies.
  - `dotnet build --no-restore`: Biên dịch solution/project mà không Restore lại.
  - `dotnet test --no-build`: Chạy test trên assembly đã build.
  - **Lưu ý**: `--no-build` không thay thế `--no-restore` trong mọi trường hợp; cần bảo đảm test project đã được restore và build trước đó.

---

## 5. Câu hỏi tự vấn kiểm tra (Self-Check Q&A)

### A. .NET CLI & Runtime Deployment

**Câu hỏi 1: Khi nào cần sử dụng cờ `-r` (Runtime Identifier), ví dụ `linux-x64`, `win-x64` trong lệnh `dotnet publish`?**

**Trả lời:**
- Khi cần publish dạng Self-contained để xác định Runtime tương ứng với hệ điều hành và kiến trúc CPU đích.
- Khi sử dụng Native AOT để biên dịch ứng dụng thành mã máy native cho nền tảng mục tiêu.
- Với Framework-dependent, có thể chỉ định RID khi cần tạo artifact dành riêng cho một nền tảng cụ thể, nhưng không phải lúc nào cũng bắt buộc.

**Câu hỏi 2: Phân biệt Framework-dependent và Self-contained khi triển khai ứng dụng .NET?**

**Trả lời:**
- **Framework-dependent**: Chỉ đóng gói ứng dụng và dependencies; máy chủ cần cài đặt .NET Runtime tương thích.
- **Self-contained**: Đóng gói ứng dụng kèm .NET Runtime; không yêu cầu máy chủ cài Runtime riêng.
- **Đánh đổi**: Framework-dependent có artifact nhẹ hơn, dễ tận dụng runtime image; Self-contained tăng tính độc lập nhưng làm tăng dung lượng triển khai.

### B. Architecture & Dependency Management

**Câu hỏi 3: Giả sử project `Core` cần ghi log bằng `ILogger`. Có nên cài package `Microsoft.AspNetCore.App` vào `Core` không?**

**Trả lời:**
Không nên.

- `Core` chỉ cần abstraction `ILogger<T>` để thực hiện logging.
- Có thể sử dụng package `Microsoft.Extensions.Logging.Abstractions`.
- Việc tham chiếu toàn bộ ASP.NET Core framework vào `Core` tạo coupling không cần thiết và làm giảm tính độc lập của tầng nghiệp vụ.

**Câu hỏi 4: Tại sao project `Core` không được tham chiếu ngược lại `Api`?**

**Trả lời:**
- `Core` chứa logic nghiệp vụ cốt lõi, cần độc lập với tầng giao tiếp.
- `Api` là tầng triển khai, chịu trách nhiệm tiếp nhận request và điều phối nghiệp vụ.
- Nếu `Core` tham chiếu `Api`, dependency direction bị đảo ngược, làm tăng coupling và gây khó khăn khi tái sử dụng hoặc kiểm thử logic nghiệp vụ.

**Câu hỏi 5: Tại sao project `Tests` chỉ tham chiếu `Core` mà không tham chiếu `Api`?**

**Trả lời:**
- Logic cần kiểm thử nằm ở `Core`; tham chiếu `Core` là đủ để gọi trực tiếp các class nghiệp vụ.
- Không kéo theo ASP.NET Core vào project test → build nhanh hơn, test không phụ thuộc web host.
- Khi cần kiểm thử cả pipeline HTTP mới thêm tham chiếu `Api` (integration test với `WebApplicationFactory`, mục 22).