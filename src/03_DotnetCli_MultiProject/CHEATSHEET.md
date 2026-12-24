# .NET CLI và Solution đa project — Sổ tay tra cứu (Mục 03)

> **Dùng khi:** cần tra lệnh `dotnet` (new, sln, reference, package, build, test, publish), cấu trúc `.csproj` / file cấu hình cấp repo, chế độ publish, pipeline CI; ôn phỏng vấn.
> **Phiên bản:** .NET SDK 10 (`net10.0` trong `Core.csproj`, `Api.csproj`, `Tests.csproj`) · xUnit 2.9.3 · Microsoft.NET.Test.Sdk 17.14.1 · Microsoft.AspNetCore.OpenApi 10.0.12. Lệnh chạy được trên PowerShell và bash.
> **Bài học đầy đủ:** [README.md](README.md) · **Code:** `src/03_DotnetCli_MultiProject/` — `Core/OrderService.cs`, `Api/Program.cs`, `Tests/OrderServiceTests.cs`.

## Mục lục

- [0. Tra nhanh](#0-tra-nhanh)
- **Khái niệm**
  - [1. SDK, runtime và cú pháp CLI](#1-sdk-runtime-và-cú-pháp-cli)
  - [2. Template, project, solution](#2-template-project-solution)
  - [3. Hướng phụ thuộc giữa các project](#3-hướng-phụ-thuộc-giữa-các-project)
  - [4. Reference và package](#4-reference-và-package)
  - [5. File csproj](#5-file-csproj)
  - [6. File cấu hình cấp repo](#6-file-cấu-hình-cấp-repo)
  - [7. Restore, build, run](#7-restore-build-run)
  - [8. Test và exit code](#8-test-và-exit-code)
  - [9. Publish: framework-dependent, self-contained, AOT](#9-publish-framework-dependent-self-contained-aot)
  - [10. dotnet tools và lệnh tiện ích](#10-dotnet-tools-và-lệnh-tiện-ích)
- **Thực hành**
  - [11. Dựng solution 3 tầng từ đầu](#11-dựng-solution-3-tầng-từ-đầu)
  - [12. Code của mục: Core, Api, Tests](#12-code-của-mục-core-api-tests)
  - [13. Pipeline CI](#13-pipeline-ci)
- **Tra cứu**
  - [14. So sánh nhanh: chọn cái nào](#14-so-sánh-nhanh-chọn-cái-nào)
  - [15. Bẫy hay gặp](#15-bẫy-hay-gặp)
  - [16. Câu hỏi phỏng vấn](#16-câu-hỏi-phỏng-vấn)
  - [17. Nguồn](#17-nguồn)

---

## 0. Tra nhanh

| Cần làm gì | Lệnh / cú pháp | Xem |
|---|---|---|
| Xem SDK / runtime đã cài | `dotnet --list-sdks`, `dotnet --list-runtimes`, `dotnet --info` | [1](#1-sdk-runtime-và-cú-pháp-cli) |
| Tạo project từ template | `dotnet new webapi -o src/Shop.Api` | [2](#2-template-project-solution) |
| Tạo solution, thêm project | `dotnet new sln -n Shop` → `dotnet sln add <path>` | [2](#2-template-project-solution) |
| Đổi `.sln` sang `.slnx` | `dotnet sln Shop.sln migrate` | [2](#2-template-project-solution) |
| Thêm project reference | `dotnet reference add src/Shop.Core --project src/Shop.Api` (cũ: `dotnet add reference`) | [4](#4-reference-và-package) |
| Thêm NuGet package | `dotnet package add Serilog --version 4.2.0` (cũ: `dotnet add package`) | [4](#4-reference-và-package) |
| Tìm package có lỗ hổng | `dotnet package list --vulnerable --include-transitive` | [4](#4-reference-và-package) |
| Property chung cho mọi project | `Directory.Build.props` | [6](#6-file-cấu-hình-cấp-repo) |
| Version package một chỗ | `Directory.Packages.props` (CPM) | [6](#6-file-cấu-hình-cấp-repo) |
| Ghim version SDK | `global.json` | [6](#6-file-cấu-hình-cấp-repo) |
| Chạy app, truyền tham số | `dotnet run --project src/Shop.Api -- --seed true` | [7](#7-restore-build-run) |
| Chạy một nhóm test | `dotnet test --filter "FullyQualifiedName~OrderService"` | [8](#8-test-và-exit-code) |
| Publish để deploy | `dotnet publish src/Shop.Api -o ./publish` (mặc định Release) | [9](#9-publish-framework-dependent-self-contained-aot) |
| Chạy trên máy không cài .NET | `dotnet publish -r linux-x64 --self-contained` | [9](#9-publish-framework-dependent-self-contained-aot) |
| Cùng version tool cho cả team | `dotnet new tool-manifest` → `dotnet tool install dotnet-ef` → `dotnet tool restore` | [10](#10-dotnet-tools-và-lệnh-tiện-ích) |
| CI không restore / build lặp | `restore` → `build --no-restore` → `test --no-build` (cùng `-c`) | [13](#13-pipeline-ci) |
| Lỗi build lạ sau khi đổi package / TFM | Xóa `bin/` `obj/`, build lại | [7](#7-restore-build-run) |

---

## 1. SDK, runtime và cú pháp CLI

**Là gì**

| | SDK | Runtime |
|---|---|---|
| Chứa | Compiler, MSBuild, NuGet, CLI, template + runtime | Chỉ thứ cần để **chạy** app |
| Cài ở | Máy dev, CI agent, Docker stage build | Server, Docker stage chạy |
| Loại runtime | — | `Microsoft.NETCore.App` (console), `Microsoft.AspNetCore.App` (web) |

**Cú pháp** — `dotnet <lệnh> [đối tượng] [tùy chọn]`. Từ SDK 10, lệnh quản lý có dạng **danh từ trước** (`dotnet package add`, `dotnet reference add`); dạng cũ (`dotnet add package`) vẫn dùng được.

```powershell
dotnet --version          # SDK đang dùng (chịu ảnh hưởng global.json)
dotnet --list-sdks        # các SDK đã cài
dotnet --list-runtimes    # các runtime đã cài
dotnet --info             # tổng hợp, kèm RID máy hiện tại
```

| Việc | Lệnh |
|---|---|
| Trợ giúp | `dotnet <lệnh> --help` |
| Tạo từ template | `dotnet new <template>` |
| Quản lý solution | `dotnet sln ...` |
| Thêm package | `dotnet package add <tên>` / `dotnet add package <tên>` |
| Thêm project reference | `dotnet reference add <path>` / `dotnet add reference <path>` |
| Vòng đời build | `restore` → `build` → `test` / `run` → `publish` / `pack` |

**Sơ đồ: từ mã nguồn đến artifact**

```mermaid
flowchart LR
    R["dotnet restore: tải package, ghi obj/project.assets.json"] --> B["dotnet build: Roslyn compile ra bin/Debug/net10.0"]
    B --> T["dotnet test: chạy test, trả exit code"]
    B --> RN["dotnet run: build rồi chạy"]
    T --> P["dotnet publish: gom app + dependency ra thư mục deploy"]
    T --> K["dotnet pack: đóng gói .nupkg"]
```

→ README [2.A](README.md#a-vòng-đời-lệnh-net-cli--cơ-chế-thực-thi-bên-dưới)

## 2. Template, project, solution

**Là gì**
- `dotnet new <template>`: .NET Template Engine đọc template (`classlib`, `webapi`, `xunit`…) để sinh thư mục, code khởi điểm, `.csproj` / file solution. **Không** tự thêm project vào solution.
- **Project** (`.csproj`) = đơn vị compile, ra một assembly. **Solution** chỉ là **danh sách project** để build / mở cùng nhau; không ảnh hưởng cách mỗi project compile.
- `dotnet sln add <path>`: ghi project vào file solution để MSBuild / IDE quản lý cả cây.

**Template hay dùng**

| Template | Tạo ra |
|---|---|
| `console` | App console |
| `classlib` | Class library (`.dll`) |
| `webapi` | ASP.NET Core Web API (Minimal API; `--use-controllers` để dùng controller) |
| `web` | ASP.NET Core rỗng |
| `worker` | Background service |
| `xunit` / `nunit` / `mstest` | Project test |
| `sln` | Solution (SDK 10 mặc định tạo `.slnx`) |
| `gitignore`, `editorconfig`, `globaljson`, `buildprops`, `packagesprops`, `tool-manifest` | File cấu hình |

```powershell
dotnet new list                     # liệt kê template
dotnet new webapi -o src/Shop.Api   # -o: thư mục, tên project lấy theo thư mục
dotnet new console -n Demo -f net10.0
```

**`.sln` và `.slnx`**

| | `.sln` | `.slnx` |
|---|---|---|
| Định dạng | Text riêng, có GUID mỗi project, khó đọc / merge | XML gọn, dễ merge |
| Hỗ trợ | Mọi phiên bản | SDK 9.0.200+, VS 2022 17.13+; mặc định từ SDK 10 |
| Chuyển đổi | `dotnet sln Shop.sln migrate` → tạo `.slnx` | |

```xml
<Solution>
  <Folder Name="/src/">
    <Project Path="src/Shop.Api/Shop.Api.csproj" />
    <Project Path="src/Shop.Core/Shop.Core.csproj" />
  </Folder>
  <Folder Name="/tests/">
    <Project Path="tests/Shop.Core.Tests/Shop.Core.Tests.csproj" />
  </Folder>
</Solution>
```

**Lưu ý**
- Quên `dotnet sln add` → `dotnet build` ở cấp solution không build project đó.
- **Solution folder** chỉ là nhóm logic trong file solution, **không phải** thư mục thật. `dotnet sln add` tự tạo folder theo đường dẫn; `--solution-folder <tên>` để đặt tên khác, `--in-root` để không tạo folder.

→ README [2.A](README.md#a-vòng-đời-lệnh-net-cli--cơ-chế-thực-thi-bên-dưới), [4.A](README.md#a-quản-lý-solution-và-project-reference)

## 3. Hướng phụ thuộc giữa các project

**Là gì** — Reference **một chiều**: tầng ngoài phụ thuộc tầng lõi.

| Project | Chứa | Reference |
|---|---|---|
| `Core` (classlib) | Entity, interface, business logic thuần | Không reference project nào trong solution |
| `Api` (webapi) | Endpoint / controller, middleware, đăng ký DI | `Core` |
| `Tests` (xunit) | Unit test logic nghiệp vụ | `Core` (chỉ reference `Api` khi viết integration test) |

**Sơ đồ**

```mermaid
flowchart LR
    Api["Shop.Api: endpoint, DI, middleware"] --> Core["Shop.Core: entity, interface, business logic"]
    Tests["Shop.Core.Tests: unit test"] --> Core
    IT["Shop.Api.Tests: integration test"] -.-> Api
```

**Lưu ý**
- MSBuild dựng **build dependency graph** từ `<ProjectReference>`: build `Core` trước, `Api` / `Tests` sau. MSBuild **cấm reference vòng** (`Core` → `Api` → `Core`).
- `Core` cần `ILogger<T>` → thêm package `Microsoft.Extensions.Logging.Abstractions`, **không** kéo cả `Microsoft.AspNetCore.App` vào.

→ README [2.C](README.md#c-quy-tắc-ranh-giới-phụ-thuộc-một-chiều-dependency-inversion-rule), [5.B](README.md#b-architecture--dependency-management)

## 4. Reference và package

**Ba loại reference**

| Loại | Thẻ trong `.csproj` | Lệnh |
|---|---|---|
| Project reference | `<ProjectReference Include="..\Core\Core.csproj" />` | `dotnet reference add <path>` |
| Package (NuGet) | `<PackageReference Include="Serilog" Version="4.2.0" />` | `dotnet package add Serilog --version 4.2.0` |
| Framework reference | `<FrameworkReference Include="Microsoft.AspNetCore.App" />` | Sửa tay (library cần API ASP.NET Core) |

**Cú pháp**

```powershell
dotnet package add Microsoft.EntityFrameworkCore --project src/Shop.Api
dotnet package remove Serilog
dotnet package list                                   # package của project / solution
dotnet package list --outdated                        # có bản mới hơn
dotnet package list --vulnerable --include-transitive # lỗ hổng, kể cả package bắc cầu
dotnet reference list --project src/Shop.Api
dotnet reference remove ../Shop.Core/Shop.Core.csproj --project src/Shop.Api
```

**Transitive dependency (bắc cầu)** — A reference B thì A **thấy được** cả package mà B khai báo bằng `PackageReference` (và project B reference tiếp). Version chọn theo luật "lowest applicable version" và "direct dependency wins".

```mermaid
flowchart LR
    A["Shop.Api"] --> B["Shop.Core"]
    B --> P1["Newtonsoft.Json 13.0.3"]
    P1 -.->|"bắc cầu: Api dùng được"| A
```

**Thuộc tính PackageReference**

| Thuộc tính | Ý nghĩa | Dùng khi |
|---|---|---|
| `Version="4.2.0"` | Bản tối thiểu (`[4.2.0, )`) | Mặc định |
| `Version="[4.2.0]"` | Đúng bản này | Hiếm khi cần |
| `PrivateAssets="all"` | Không truyền bắc cầu sang project khác | Analyzer, source generator, tool build-time (StyleCop, `Microsoft.EntityFrameworkCore.Design`) |
| `IncludeAssets` / `ExcludeAssets` | Chọn phần dùng của package | Tinh chỉnh |

```xml
<PackageReference Include="StyleCop.Analyzers" Version="1.1.118">
  <PrivateAssets>all</PrivateAssets>
  <IncludeAssets>runtime; build; native; contentfiles; analyzers</IncludeAssets>
</PackageReference>
```

**Semantic Versioning** — `MAJOR.MINOR.PATCH` (vd. `10.0.1`): MAJOR = phá tương thích, MINOR = thêm tính năng tương thích, PATCH = sửa lỗi. Hậu tố `-preview.1`, `-rc.2` là bản thử. Package .NET chính thức đi theo version .NET (EF Core 10 cho .NET 10).

**Lưu ý** — Package bắc cầu có lỗ hổng (NU1902 / NU1903): thêm `PackageReference` trực tiếp với bản đã vá (hoặc nâng package cha).

## 5. File csproj

**Là gì** — SDK-style project: mọi `*.cs` trong thư mục **tự được include**, không liệt kê file. Thuộc tính `Sdk` quyết định loại project.

| `Sdk` | Dùng cho |
|---|---|
| `Microsoft.NET.Sdk` | Console, classlib, test |
| `Microsoft.NET.Sdk.Web` | ASP.NET Core (tự có `Microsoft.AspNetCore.App`) |
| `Microsoft.NET.Sdk.Worker` | Worker service |

**Ví dụ** (`Api/Api.csproj` của mục)

```xml
<Project Sdk="Microsoft.NET.Sdk.Web">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.AspNetCore.OpenApi" Version="10.0.12" />
  </ItemGroup>
  <ItemGroup>
    <ProjectReference Include="..\Core\Core.csproj" />
  </ItemGroup>
</Project>
```

**Property hay dùng**

| Property | Ý nghĩa |
|---|---|
| `TargetFramework` | Framework đích: `net10.0`, `netstandard2.0` |
| `TargetFrameworks` | Nhiều đích: `net8.0;net10.0` (chú ý có **s**) |
| `OutputType` | `Exe` / `Library` |
| `Nullable` | `enable` → bật nullable reference types |
| `ImplicitUsings` | `enable` → tự sinh `global using` (file `obj/Debug/net10.0/<Tên>.GlobalUsings.g.cs`) |
| `TreatWarningsAsErrors` | Warning thành error (CI) |
| `LangVersion` | Phiên bản C# (mặc định theo TFM, ít khi đổi) |
| `AssemblyName` / `RootNamespace` | Tên `.dll` / namespace gốc |
| `Version` | Version assembly / package |
| `IsPackable` | `false` cho project test / app không pack |
| `InvariantGlobalization` | Bỏ phụ thuộc ICU (image Docker nhỏ) |
| `UserSecretsId` | Gắn user secrets (dev) |

**Item hay dùng**

```xml
<ItemGroup>
  <Using Include="Xunit" />                                  <!-- thêm global using -->
  <InternalsVisibleTo Include="Shop.Core.Tests" />           <!-- test thấy member internal -->
  <None Include="data\seed.json" CopyToOutputDirectory="PreserveNewest" />
  <Compile Remove="Legacy\**" />                             <!-- loại file khỏi compile -->
</ItemGroup>
```

**Multi-targeting và điều kiện**

```xml
<PropertyGroup>
  <TargetFrameworks>net8.0;net10.0</TargetFrameworks>
</PropertyGroup>
<ItemGroup Condition="'$(TargetFramework)' == 'net8.0'">
  <PackageReference Include="System.Text.Json" Version="8.0.5" />
</ItemGroup>
```

```csharp
#if NET10_0_OR_GREATER
    // API chỉ có trên .NET 10
#endif
```

**Lưu ý** — Multi-target build ra mỗi TFM một thư mục: `bin/Debug/net8.0/`, `bin/Debug/net10.0/`.

## 6. File cấu hình cấp repo

**Bảng tổng hợp**

| File | Đặt ở | Tác dụng |
|---|---|---|
| `Directory.Build.props` | Gốc repo / thư mục cha | Property chung cho mọi project bên dưới |
| `Directory.Build.targets` | Như trên | Target / item chạy **sau** nội dung project |
| `Directory.Packages.props` | Gốc repo | Central Package Management: version package tập trung |
| `global.json` | Gốc repo | Ghim version SDK |
| `NuGet.config` | Gốc repo | Nguồn package (feed nội bộ), mapping |
| `.editorconfig` | Gốc repo | Style code, severity của analyzer rule |
| `dotnet-tools.json` | `.config/` hoặc gốc repo (CLI tìm cả hai chỗ) | Danh sách local tool |
| `Properties/launchSettings.json` | Trong project | Profile chạy **local** (`dotnet run` / IDE): port, `ASPNETCORE_ENVIRONMENT`. Không dùng khi deploy |
| `appsettings.json` + `appsettings.{Env}.json` | Trong project | Cấu hình runtime, được publish theo app |

**Directory.Build.props** — MSBuild tìm **ngược lên** từ thư mục project, dùng file **gần nhất** và **dừng lại** (không tự gộp file ở cha). Muốn kế thừa thì import cha tường minh.

```xml
<Project>
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  </PropertyGroup>
</Project>
```

```xml
<!-- src/Shop.Api/Directory.Build.props: muốn thêm vào thiết lập của gốc -->
<Project>
  <Import Project="$([MSBuild]::GetPathOfFileAbove('Directory.Build.props', '$(MSBuildThisFileDirectory)../'))" />
  <PropertyGroup>
    <InvariantGlobalization>true</InvariantGlobalization>
  </PropertyGroup>
</Project>
```

```mermaid
flowchart BT
    P["src/Shop.Api/Shop.Api.csproj"] -->|"tìm ngược lên"| D1["src/Shop.Api/Directory.Build.props: gần nhất, dùng file này"]
    D1 -.->|"chỉ khi Import tường minh"| D0["Directory.Build.props ở gốc repo"]
```

**Central Package Management (CPM)** — version khai báo một chỗ trong `Directory.Packages.props`; `.csproj` chỉ ghi tên package, **không ghi `Version`**.

```xml
<!-- Directory.Packages.props -->
<Project>
  <PropertyGroup>
    <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
  </PropertyGroup>
  <ItemGroup>
    <PackageVersion Include="Serilog.AspNetCore" Version="9.0.0" />
    <PackageVersion Include="xunit" Version="2.9.3" />
  </ItemGroup>
</Project>
```

```xml
<!-- Shop.Api.csproj -->
<PackageReference Include="Serilog.AspNetCore" />
```

**global.json**

```json
{
  "sdk": {
    "version": "10.0.401",
    "rollForward": "latestFeature"
  }
}
```

**launchSettings.json và môi trường**

```json
{
  "profiles": {
    "http": {
      "commandName": "Project",
      "applicationUrl": "http://localhost:5080",
      "environmentVariables": { "ASPNETCORE_ENVIRONMENT": "Development" }
    }
  }
}
```

```powershell
dotnet run --launch-profile http
$env:ASPNETCORE_ENVIRONMENT = "Staging"; dotnet run --no-launch-profile
```

**Lưu ý**
- CPM: quên `PackageVersion` → lỗi **NU1010**; ghi `Version` trong `.csproj` khi đã bật CPM → lỗi **NU1008**; cần khác version cho 1 project → `VersionOverride="..."`.
- `global.json` ghim SDK để cả team và CI build giống nhau; `rollForward: latestFeature` cho phép bản feature / patch mới hơn cùng major.minor.
- Server / container không đọc `launchSettings.json` → đặt `ASPNETCORE_ENVIRONMENT` bằng biến môi trường thật.

## 7. Restore, build, run

**Là gì**
- `dotnet restore`: tải package, ghi `obj/project.assets.json`.
- `dotnet build`: tự restore nếu cần, Roslyn compile C# sang **IL** trong `.dll` ở `bin/Debug/netX.0/`, kèm `.pdb` (ánh xạ IL ↔ dòng code để debug).
- `dotnet run`: build (ngầm) rồi chạy. Lệnh tự gọi lệnh trước: `run` → `build` → `restore`; `test` / `publish` cũng tự build + restore.

| Lệnh | Tác dụng | Cờ hay dùng |
|---|---|---|
| `dotnet restore` | Tải package, tạo `obj/project.assets.json` | `--locked-mode` |
| `dotnet build` | Restore (ngầm) + compile ra `bin/` | `-c Release`, `--no-restore`, `-warnaserror` |
| `dotnet run` | Build (ngầm) + chạy | `--project`, `--launch-profile`, `--no-build`, `-- <args app>` |
| `dotnet watch` | Chạy và tự reload khi sửa code (hot reload) | `dotnet watch run` |
| `dotnet clean` | Xóa output build | `-c Release` |

```powershell
dotnet build Shop.slnx -c Release
dotnet run --project src/Shop.Api -- --seed true   # sau "--" là tham số cho app
```

**bin và obj**

| | `obj/` | `bin/` |
|---|---|---|
| Chứa | File trung gian: `project.assets.json`, `.g.cs` sinh ra, cache build | Output cuối: `.dll`, `.pdb`, `.deps.json`, `.runtimeconfig.json`, dependency |
| Đường dẫn | `obj/Debug/net10.0/` | `bin/Debug/net10.0/` |
| Commit git | Không | Không |

**Debug và Release**

| | Debug | Release |
|---|---|---|
| Tối ưu compiler | Tắt | Bật |
| Symbol `DEBUG` | Có (`#if DEBUG`) | Không |
| Debug | Dễ, biến không bị tối ưu mất | Khó hơn |
| Mặc định cho | `build`, `run`, `test` | `publish`, `pack` (từ .NET 8) |

**Lưu ý** — Lỗi build "lạ" (cache hỏng, đổi TFM / package) → xóa `bin/` và `obj/` rồi build lại. Chỉ chạy `restore` riêng trong CI để cache.

→ README [2.A](README.md#a-vòng-đời-lệnh-net-cli--cơ-chế-thực-thi-bên-dưới)

## 8. Test và exit code

**Là gì** — `dotnet test` build project test, chạy test runner tìm method `[Fact]` / `[Theory]`, rồi trả **exit code**: `0` = tất cả pass; khác `0` = có test fail / lỗi → CI dừng pipeline.

**Cú pháp xUnit**

```csharp
public class OrderServiceTests
{
    [Fact]
    public void Total_SumsItemPrices()
    {
        var service = new OrderService();
        var total = service.Total([10m, 20m]);
        Assert.Equal(30m, total);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(5, true)]
    public void IsValidQuantity_Works(int qty, bool expected)
        => Assert.Equal(expected, OrderService.IsValidQuantity(qty));

    [Fact]
    public void Create_EmptyCustomer_Throws()
        => Assert.Throws<ArgumentException>(() => new OrderService().Create(""));
}
```

| xUnit | Ý nghĩa |
|---|---|
| `[Fact]` | Test không tham số |
| `[Theory]` + `[InlineData]` / `[MemberData]` | Test chạy nhiều bộ dữ liệu |
| Constructor / `IDisposable` | Setup / teardown cho **mỗi** test (xUnit tạo instance class mới cho mỗi test) |
| `IClassFixture<T>` | Dùng chung fixture trong một class |
| `[Fact(Skip = "lý do")]` | Bỏ qua test |

**Chạy test**

```powershell
dotnet test                                        # cả solution
dotnet test tests/Shop.Core.Tests
dotnet test --filter "FullyQualifiedName~OrderService"   # lọc theo tên
dotnet test --filter "Category=Integration"        # lọc theo [Trait("Category","Integration")]
dotnet test --no-build -c Release                  # dùng artifact đã build
dotnet test --collect:"XPlat Code Coverage"        # coverage (coverlet.collector)
dotnet test --logger trx                           # file kết quả cho CI
```

- Mặc định `dotnet test` dùng VSTest. Từ .NET 10 có thể chuyển sang Microsoft.Testing.Platform (MTP) bằng `global.json`: `"test": { "runner": "Microsoft.Testing.Platform" }`.

**Loại test**

| Loại | Phạm vi | Công cụ |
|---|---|---|
| Unit test | 1 class / method, mock phụ thuộc | xUnit + NSubstitute / Moq |
| Integration test | Nhiều thành phần, DB thật / container | `WebApplicationFactory`, Testcontainers |
| End-to-end | Cả hệ thống qua UI / HTTP | Playwright |

**Lưu ý** — Cấu trúc test: **Arrange – Act – Assert**. Tên: `Method_Scenario_Expected`.

→ README [2.A](README.md#a-vòng-đời-lệnh-net-cli--cơ-chế-thực-thi-bên-dưới)

## 9. Publish: framework-dependent, self-contained, AOT

**Là gì** — `dotnet publish` gom app đã compile + dependency + cấu hình vào một thư mục sẵn sàng deploy (server hoặc Docker).

**Cú pháp**

```powershell
dotnet publish src/Shop.Api -o ./publish                                    # framework-dependent (Release)
dotnet publish src/Shop.Api -r linux-x64 --self-contained -o ./publish     # self-contained
dotnet publish src/Shop.Api -r win-x64 --self-contained -p:PublishSingleFile=true
dotnet publish src/Shop.Api -r linux-x64 -p:PublishAot=true                # Native AOT
```

| Chế độ | Cần .NET trên server | Kích thước | Ghi chú |
|---|---|---|---|
| Framework-dependent (mặc định) | Có (runtime đúng loại) | Nhỏ | Hợp Docker image `aspnet` |
| Self-contained (`--self-contained -r RID`) | Không | Lớn (kèm cả runtime, cỡ vài chục tới hơn trăm MB) | Máy đích không cài .NET |
| Single file (`PublishSingleFile`) | Tùy chế độ trên | 1 file chạy | Dễ copy, khởi động có thể chậm hơn chút |
| Trimmed (`PublishTrimmed`) | Không (chỉ áp dụng self-contained) | Nhỏ hơn | ILLink cắt code không dùng; có thể cắt mất code dùng qua reflection |
| ReadyToRun (`PublishReadyToRun`) | Tùy | Lớn hơn | Biên dịch trước một phần, khởi động nhanh hơn |
| Native AOT (`PublishAot`) | Không | Nhỏ, mã máy | Khởi động rất nhanh; hạn chế reflection, phải trim-safe |

**Ví dụ: output của publish**

```text
publish/
├── Shop.Api.dll                 (code app)
├── Shop.Api.deps.json           (danh sách dependency)
├── Shop.Api.runtimeconfig.json  (runtime cần dùng)
├── Microsoft.AspNetCore.OpenApi.dll
├── appsettings.json
└── appsettings.Development.json
```

```powershell
dotnet ./publish/Shop.Api.dll          # chạy app framework-dependent
```

**Ví dụ: publish trong Docker (multi-stage)**

```dockerfile
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN dotnet restore src/Shop.Api/Shop.Api.csproj
RUN dotnet publish src/Shop.Api/Shop.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
ENTRYPOINT ["dotnet", "Shop.Api.dll"]
```

**Pack thành NuGet package**

```powershell
dotnet pack src/Shop.Core -o ./nupkgs -p:Version=1.2.0
dotnet nuget push ./nupkgs/Shop.Core.1.2.0.nupkg --source <feed> --api-key <key>
```

**Lưu ý**
- **RID** (Runtime Identifier): `win-x64`, `linux-x64`, `linux-musl-x64` (Alpine), `osx-arm64`. Cần cho self-contained / Native AOT / single file; framework-dependent chỉ cần khi muốn artifact riêng cho một nền tảng.
- Server chỉ cần **chạy** app ASP.NET Core framework-dependent → cài **ASP.NET Core Runtime** (không cần SDK).
- Image `mcr.microsoft.com/dotnet/aspnet` đã có runtime → publish self-contained vào đó chỉ làm image to.

→ README [2.B](README.md#b-cơ-chế-đóng-gói-triển-khai-framework-dependent-vs-self-contained), [4.B](README.md#b-tối-ưu-hóa-quá-trình-publish-và-docker), [5.A](README.md#a-net-cli--runtime-deployment)

## 10. dotnet tools và lệnh tiện ích

**Global tool và local tool**

| | Global tool | Local tool |
|---|---|---|
| Cài | `dotnet tool install -g dotnet-ef` | `dotnet tool install dotnet-ef` (cần manifest) |
| Lưu ở | Thư mục user, dùng mọi nơi | Ghi vào `dotnet-tools.json` trong repo |
| Version | Mỗi máy một kiểu | Cả team giống nhau, commit vào git |
| Khôi phục | Cài lại tay | `dotnet tool restore` |
| Gọi | `dotnet-ef` / `dotnet ef` | `dotnet ef` (hoặc `dotnet tool run dotnet-ef`) |

```powershell
dotnet new tool-manifest              # tạo dotnet-tools.json
dotnet tool install dotnet-ef         # thêm tool vào manifest
dotnet tool restore                   # clone repo về: cài đủ tool
dotnet tool list                      # tool local; -g cho global
dotnet tool update dotnet-ef
```

**Lệnh tiện ích**

| Lệnh | Tác dụng |
|---|---|
| `dotnet format` | Format code + sửa theo `.editorconfig` (`--verify-no-changes` cho CI) |
| `dotnet user-secrets init` / `set "Key" "value"` | Lưu secret dev ngoài repo |
| `dotnet dev-certs https --trust` | Tin cậy cert HTTPS dev |
| `dotnet ef migrations add Init` | EF Core migration (tool `dotnet-ef`) |
| `dotnet nuget locals all --clear` | Xóa cache NuGet |
| `dotnet workload list` | Workload (MAUI, Aspire…) |

---

## 11. Dựng solution 3 tầng từ đầu

```powershell
dotnet new sln -n Shop
dotnet new classlib -o src/Shop.Core
dotnet new webapi -o src/Shop.Api
dotnet new xunit -o tests/Shop.Core.Tests

dotnet sln add src/Shop.Core src/Shop.Api tests/Shop.Core.Tests
dotnet reference add src/Shop.Core --project src/Shop.Api
dotnet reference add src/Shop.Core --project tests/Shop.Core.Tests

dotnet sln list
dotnet build
dotnet test
```

Cấu trúc thư mục kết quả:

```text
Shop/
├── Shop.slnx
├── Directory.Build.props        (tùy chọn)
├── src/
│   ├── Shop.Core/Shop.Core.csproj
│   └── Shop.Api/Shop.Api.csproj
└── tests/
    └── Shop.Core.Tests/Shop.Core.Tests.csproj
```

## 12. Code của mục: Core, Api, Tests

Thư mục `src/03_DotnetCli_MultiProject/` có 3 project (`Core`, `Api`, `Tests`), **không có file solution** → build / test theo từng project.

```powershell
dotnet test src/03_DotnetCli_MultiProject/Tests      # build Core rồi Tests, chạy 3 test
dotnet run --project src/03_DotnetCli_MultiProject/Api
```

| Project | Nội dung |
|---|---|
| `Core/OrderService.cs` | `Order { Id, TotalAmount, IsVipCustomer }`, `IOrderService`, `OrderService.CalculateFinalAmount`: VIP giảm 10%, `TotalAmount <= 0` → `ArgumentException` |
| `Api/Program.cs` | `AddScoped<IOrderService, OrderService>()`; `GET /` → chuỗi trạng thái; `POST /api/orders/calculate` → `200` kèm `OriginalAmount`, `IsVip`, `FinalAmount`, lỗi → `400 { Error }` |
| `Tests/OrderServiceTests.cs` | 3 `[Fact]` theo Arrange – Act – Assert |

| Test | Đầu vào | Kỳ vọng |
|---|---|---|
| `CalculateFinalAmount_VipCustomer_ShouldDiscount10Percent` | `1000m`, VIP | `900m` |
| `CalculateFinalAmount_NormalCustomer_ShouldNotDiscount` | `1000m`, thường | `1000m` |
| `CalculateFinalAmount_ZeroOrNegativeAmount_ShouldThrowArgumentException` | `-50m` | `ArgumentException` |

**Lưu ý** — Code chặn `TotalAmount <= 0`, khớp tên test `ZeroOrNegative` và thông báo "phải lớn hơn 0" (bản đầu chỉ chặn `< 0` nên đơn `0` lọt qua).

→ README [3](README.md#3-code-thực-hành--kiểm-chứng-code--verify)

## 13. Pipeline CI

**Thứ tự chuẩn** — restore một lần, các bước sau bỏ restore / build lặp lại.

```powershell
dotnet restore
dotnet build --no-restore -c Release
dotnet test --no-build -c Release
dotnet publish src/Shop.Api --no-build -c Release -o ./publish
```

```mermaid
flowchart LR
    C["Checkout"] --> R["restore"]
    R --> B["build --no-restore"]
    B --> F["format --verify-no-changes"]
    F --> T["test --no-build"]
    T -->|"exit code 0"| P["publish --no-build"]
    T -->|"exit code khác 0"| X["Dừng pipeline"]
    P --> D["Docker build, deploy"]
```

**Ví dụ GitHub Actions**

```yaml
name: ci
on: [push, pull_request]
jobs:
  build:
    runs-on: ubuntu-latest
    steps:
      - uses: actions/checkout@v4
      - uses: actions/setup-dotnet@v4
        with:
          global-json-file: global.json
      - run: dotnet restore
      - run: dotnet build --no-restore -c Release
      - run: dotnet test --no-build -c Release
```

**Lưu ý**
- `--no-build` ở `test` / `publish` phải cùng `-c` với lúc build, nếu không sẽ không tìm thấy output.
- `--no-build` không thay được `--no-restore` trong mọi trường hợp: project test phải đã được restore và build trước đó.

→ README [4.C](README.md#c-tối-ưu-hóa-pipeline-cicd)

---

## 14. So sánh nhanh: chọn cái nào

| Cặp | Khác biệt cốt lõi |
|---|---|
| SDK vs Runtime | Để build vs chỉ để chạy |
| `.sln` vs `.slnx` | Định dạng cũ có GUID vs XML gọn (mặc định SDK 10) |
| `package add` vs `reference add` | Package NuGet vs project trong cùng solution |
| `run` vs `publish` | Build + chạy ở dev vs tạo artifact để deploy |
| `build` vs `publish` | Output dev trong `bin/` vs thư mục deploy đầy đủ |
| `bin/` vs `obj/` | Output cuối vs file trung gian |
| Debug vs Release | Không tối ưu, dễ debug vs tối ưu, để deploy |
| Framework-dependent vs Self-contained | Cần runtime trên máy đích, nhỏ vs kèm runtime, lớn |
| Self-contained vs Native AOT | Kèm runtime + JIT vs mã máy sẵn, không JIT |
| `TargetFramework` vs `TargetFrameworks` | Một đích vs nhiều đích |
| `Directory.Build.props` vs `.targets` | Import trước vs sau nội dung project |
| `Directory.Build.props` vs `Directory.Packages.props` | Property chung vs version package chung |
| Global tool vs local tool | Theo máy vs theo repo (manifest) |
| `launchSettings.json` vs `appsettings.json` | Chỉ chạy local vs cấu hình đi theo app khi deploy |
| `--no-restore` vs `--no-build` | Bỏ bước restore vs bỏ bước build |

## 15. Bẫy hay gặp

| Triệu chứng | Nguyên nhân | Cách sửa | README |
|---|---|---|---|
| `dotnet build` ở solution bỏ qua project mới | Quên `dotnet sln add` (`dotnet new` chỉ tạo trên đĩa) | Thêm vào solution ngay sau khi tạo | [4.A](README.md#a-quản-lý-solution-và-project-reference) |
| Lỗi reference vòng, `Core` dính chặt tầng ngoài | `Core` reference `Api` / `Tests` | `Api`, `Tests` phụ thuộc `Core`, không ngược lại | [4.A](README.md#a-quản-lý-solution-và-project-reference) |
| Image Docker to vô ích | Publish self-contained trên image `aspnet` đã có runtime | Framework-dependent | [4.B](README.md#b-tối-ưu-hóa-quá-trình-publish-và-docker) |
| Lỗi runtime ở bản publish, code chạy ở dev | `PublishTrimmed` cắt mất code dùng qua reflection / serialization | Xử lý trim warning, test kỹ artifact Release | [4.B](README.md#b-tối-ưu-hóa-quá-trình-publish-và-docker) |
| CI chậm | Restore / build lặp ở mỗi bước | `--no-restore`, `--no-build` | [4.C](README.md#c-tối-ưu-hóa-pipeline-cicd) |
| `test --no-build` không tìm thấy assembly | Build `-c Release`, test mặc định Debug | Cùng `-c` ở mọi bước | [4.C](README.md#c-tối-ưu-hóa-pipeline-cicd) |
| `Core` kéo cả ASP.NET Core chỉ để log | Thêm `Microsoft.AspNetCore.App` vào `Core` | `Microsoft.Extensions.Logging.Abstractions` | [5.B](README.md#b-architecture--dependency-management) |
| Property ở `Directory.Build.props` gốc không có hiệu lực | Có file gần hơn, MSBuild dừng ở đó | `Import` tường minh file cha | — |
| Lỗi NU1008 | Ghi `Version` trong `.csproj` khi bật CPM | Chỉ ghi ở `Directory.Packages.props` (hoặc `VersionOverride`) | — |
| Analyzer lan sang mọi project | Thiếu `PrivateAssets="all"` | Thêm `PrivateAssets` | — |
| Cảnh báo NU1902 / NU1903 | Package bắc cầu có lỗ hổng | `--vulnerable --include-transitive`, thêm reference trực tiếp bản vá | — |
| Server chạy sai môi trường | Dựa vào `launchSettings.json` (không deploy) | `ASPNETCORE_ENVIRONMENT` bằng biến môi trường | — |
| Repo phình, conflict file build | Commit `bin/` `obj/` | `dotnet new gitignore` | — |
| Lỗi build lạ sau khi đổi package / TFM | Cache trong `obj/` | Xóa `bin/` `obj/`, build lại | — |
| Build khác nhau giữa các máy | Mỗi người một version SDK / tool | `global.json` + local tool manifest | — |
| Secret lộ trên git | Secret trong `appsettings.json` | `dotnet user-secrets` cho dev, biến môi trường / secret store cho server | — |

## 16. Câu hỏi phỏng vấn

1. **SDK và Runtime khác nhau thế nào? Server chạy Web API cần cài gì?** SDK để build (compiler, MSBuild, NuGet, CLI) và kèm runtime; runtime chỉ để chạy. Web API framework-dependent → ASP.NET Core Runtime. Docker: build bằng image `sdk`, chạy bằng `aspnet`. → [1](#1-sdk-runtime-và-cú-pháp-cli)
2. **Solution và project khác nhau thế nào? `.sln` khác `.slnx`?** Project là đơn vị compile ra một assembly; solution chỉ là danh sách project. `.sln` định dạng cũ có GUID; `.slnx` XML gọn, mặc định từ SDK 10. → [2](#2-template-project-solution)
3. **Chia solution nhiều project thế nào? Hướng reference?** `Core` (entity, interface, logic), `Api` (endpoint, DI), `Tests`. Một chiều: tầng ngoài → `Core`; MSBuild cấm vòng. → [3](#3-hướng-phụ-thuộc-giữa-các-project)
4. **`Core` cần `ILogger` thì thêm gì?** `Microsoft.Extensions.Logging.Abstractions`, không kéo `Microsoft.AspNetCore.App` vào tầng nghiệp vụ. → [3](#3-hướng-phụ-thuộc-giữa-các-project)
5. **MSBuild biết build project nào trước bằng cách nào?** Dựng dependency graph từ `<ProjectReference>`: project không phụ thuộc ai build trước (`Core` → `Api`). → [3](#3-hướng-phụ-thuộc-giữa-các-project)
6. **Project, package, framework reference? Transitive dependency?** Project trong solution / package NuGet / cả shared framework. A reference B thì thấy luôn package của B; lỗ hổng bắc cầu → reference trực tiếp bản vá. → [4](#4-reference-và-package)
7. **`PrivateAssets="all"` dùng khi nào?** Package chỉ cần lúc build (analyzer, source generator, `EntityFrameworkCore.Design`), không lan sang project tham chiếu. → [4](#4-reference-và-package)
8. **`Directory.Build.props` và CPM để làm gì?** Property chung cho mọi project (chỉ file gần nhất có hiệu lực); CPM gom version package vào `Directory.Packages.props`. → [6](#6-file-cấu-hình-cấp-repo)
9. **Máy bạn build được, CI build khác. Kiểm tra gì?** Version SDK (`global.json`), version tool (local manifest), version package (CPM), cache `obj/`. → [6](#6-file-cấu-hình-cấp-repo)
10. **`dotnet restore` làm gì? `bin/` khác `obj/`?** Tải package, ghi `obj/project.assets.json`. `obj/` file trung gian, `bin/` output cuối; không commit cả hai. → [7](#7-restore-build-run)
11. **`build`, `run`, `publish` khác nhau? Debug khác Release?** Compile ra `bin/` / build + chạy / gom ra thư mục deploy. Debug tắt tối ưu; Release bật. `publish`, `pack` mặc định Release từ .NET 8. → [7](#7-restore-build-run)
12. **`dotnet test` báo fail cho CI bằng cách nào?** Exit code: `0` tất cả pass, khác `0` có test fail → pipeline dừng. → [8](#8-test-và-exit-code)
13. **`[Fact]` khác `[Theory]`? Unit khác integration test?** `Fact` không tham số; `Theory` + `InlineData` chạy nhiều bộ dữ liệu. Unit: 1 class, mock phụ thuộc; integration: nhiều thành phần, DB thật / container. → [8](#8-test-và-exit-code)
14. **Framework-dependent, self-contained, Native AOT?** Cần runtime, nhỏ / kèm runtime, lớn, chạy máy không cài .NET / mã máy sẵn, không JIT, hạn chế reflection. → [9](#9-publish-framework-dependent-self-contained-aot)
15. **Khi nào cần `-r` (RID)?** Self-contained, Native AOT, single file; framework-dependent chỉ khi muốn artifact riêng một nền tảng. → [9](#9-publish-framework-dependent-self-contained-aot)
16. **`launchSettings.json` khác `appsettings.json`? Secret dev lưu đâu?** `launchSettings` chỉ chạy local; `appsettings` đi theo app. Secret dev → `dotnet user-secrets`; server → biến môi trường / secret store. → [6](#6-file-cấu-hình-cấp-repo), [10](#10-dotnet-tools-và-lệnh-tiện-ích)
17. **Global tool khác local tool?** Global theo máy; local ghi `dotnet-tools.json`, commit, `dotnet tool restore` — cả team cùng version. → [10](#10-dotnet-tools-và-lệnh-tiện-ích)
18. **Pipeline CI cho .NET? Bẫy?** `restore` → `build --no-restore -c Release` → `test --no-build -c Release` → `publish --no-build`. Bẫy: `--no-build` khác `-c` → không tìm thấy assembly. → [13](#13-pipeline-ci)

## 17. Nguồn

- .NET CLI overview: https://learn.microsoft.com/en-us/dotnet/core/tools/
- `dotnet new` / templates: https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-new · `dotnet sln`: https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-sln
- `dotnet build`, `test`, `publish`: https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-build · https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-test · https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-publish
- Publish overview (framework-dependent, self-contained, single file): https://learn.microsoft.com/en-us/dotnet/core/deploying/
- Trimming: https://learn.microsoft.com/en-us/dotnet/core/deploying/trimming/trim-self-contained · Native AOT: https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/
- Runtime Identifier (RID) catalog: https://learn.microsoft.com/en-us/dotnet/core/rid-catalog
- Customize your build (`Directory.Build.props`): https://learn.microsoft.com/en-us/visualstudio/msbuild/customize-by-directory
- Central Package Management: https://learn.microsoft.com/en-us/nuget/consume-packages/central-package-management
- PackageReference (`PrivateAssets`, version range): https://learn.microsoft.com/en-us/nuget/consume-packages/package-references-in-project-files
- `global.json`: https://learn.microsoft.com/en-us/dotnet/core/tools/global-json
- .NET tools (global / local): https://learn.microsoft.com/en-us/dotnet/core/tools/global-tools
- What's new in .NET 10 SDK (lệnh noun-first, `.slnx`): https://learn.microsoft.com/en-us/dotnet/core/whats-new/dotnet-10/sdk
- xUnit: https://xunit.net/docs/getting-started/v2/getting-started
