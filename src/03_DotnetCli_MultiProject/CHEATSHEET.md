# .NET CLI và Solution đa project — Sổ tay tra cứu (Mục 03)

> Ôn nhanh: lý thuyết ngắn, cú pháp, ví dụ, sơ đồ. Bài học chi tiết và thực hành: [README.md](README.md).
>
> Phiên bản tham chiếu: .NET SDK 10. Lệnh chạy được trên PowerShell và bash.

## Mục lục
- [1. Tổng quan SDK và CLI](#1-tổng-quan-sdk-và-cli)
- [2. Tạo project và solution](#2-tạo-project-và-solution)
- [3. Reference và package](#3-reference-và-package)
- [4. File csproj](#4-file-csproj)
- [5. File cấu hình cấp repo](#5-file-cấu-hình-cấp-repo)
- [6. Restore, build, run](#6-restore-build-run)
- [7. Test](#7-test)
- [8. Publish và triển khai](#8-publish-và-triển-khai)
- [9. dotnet tools và lệnh tiện ích](#9-dotnet-tools-và-lệnh-tiện-ích)
- [10. Pipeline CI](#10-pipeline-ci)
- [11. So sánh nhanh](#11-so-sánh-nhanh)
- [12. Bẫy hay gặp](#12-bẫy-hay-gặp)
- [13. Câu hỏi phỏng vấn hay gặp](#13-câu-hỏi-phỏng-vấn-hay-gặp)

---

## 1. Tổng quan SDK và CLI

### 1.1 SDK vs Runtime
| | SDK | Runtime |
| :--- | :--- | :--- |
| Chứa | Compiler, MSBuild, NuGet, CLI, template + runtime | Chỉ thứ cần để **chạy** app |
| Cài ở | Máy dev, CI agent, Docker stage build | Server, Docker stage chạy |
| Loại runtime | — | `Microsoft.NETCore.App` (console), `Microsoft.AspNetCore.App` (web) |

```powershell
dotnet --version          # SDK đang dùng (chịu ảnh hưởng global.json)
dotnet --list-sdks        # các SDK đã cài
dotnet --list-runtimes    # các runtime đã cài
dotnet --info             # tổng hợp, kèm RID máy hiện tại
```

### 1.2 Cú pháp lệnh
`dotnet <lệnh> [đối tượng] [tùy chọn]`. Từ SDK 10, các lệnh quản lý có dạng **danh từ trước** (`dotnet package add`, `dotnet reference add`); dạng cũ (`dotnet add package`) vẫn dùng được.

| Việc | Lệnh |
| :--- | :--- |
| Trợ giúp | `dotnet <lệnh> --help` |
| Tạo từ template | `dotnet new <template>` |
| Quản lý solution | `dotnet sln ...` |
| Thêm package | `dotnet package add <tên>` / `dotnet add package <tên>` |
| Thêm project reference | `dotnet reference add <path>` / `dotnet add reference <path>` |
| Vòng đời build | `restore` → `build` → `test` / `run` → `publish` / `pack` |

### 1.3 Từ mã nguồn đến artifact
```mermaid
flowchart LR
    R["dotnet restore: tải package, ghi obj/project.assets.json"] --> B["dotnet build: Roslyn compile ra bin/Debug/net10.0"]
    B --> T["dotnet test: chạy test, trả exit code"]
    B --> RN["dotnet run: build rồi chạy"]
    T --> P["dotnet publish: gom app + dependency ra thư mục deploy"]
    T --> K["dotnet pack: đóng gói .nupkg"]
```

---

## 2. Tạo project và solution

### 2.1 Template hay dùng
| Template | Tạo ra |
| :--- | :--- |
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

### 2.2 Solution: `.sln` vs `.slnx`
Solution chỉ là **danh sách project** để build/mở cùng nhau; không ảnh hưởng tới cách mỗi project compile.

| | `.sln` | `.slnx` |
| :--- | :--- | :--- |
| Định dạng | Text riêng, có GUID, khó đọc | XML gọn, dễ merge |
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
- **Solution folder** chỉ là nhóm logic trong file solution, **không phải** thư mục thật. `dotnet sln add` tự tạo folder theo đường dẫn; `--solution-folder <tên>` để đặt tên khác, `--in-root` để không tạo folder.

### 2.3 Dựng solution 3 tầng từ đầu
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

### 2.4 Hướng phụ thuộc
Reference một chiều: tầng ngoài phụ thuộc tầng lõi. `Core` không reference `Api`/`Tests`; MSBuild **cấm reference vòng**.
```mermaid
flowchart LR
    Api["Shop.Api: endpoint, DI, middleware"] --> Core["Shop.Core: entity, interface, business logic"]
    Tests["Shop.Core.Tests: unit test"] --> Core
    IT["Shop.Api.Tests: integration test"] -.-> Api
```
- `Core` cần `ILogger<T>` → thêm package `Microsoft.Extensions.Logging.Abstractions`, không kéo cả ASP.NET Core vào.
- MSBuild dựa trên graph này để build theo thứ tự: `Core` trước, `Api`/`Tests` sau.

---

## 3. Reference và package

### 3.1 Ba loại reference
| Loại | Thẻ trong `.csproj` | Lệnh |
| :--- | :--- | :--- |
| Project reference | `<ProjectReference Include="..\Core\Core.csproj" />` | `dotnet reference add <path>` |
| Package (NuGet) | `<PackageReference Include="Serilog" Version="4.2.0" />` | `dotnet package add Serilog --version 4.2.0` |
| Framework reference | `<FrameworkReference Include="Microsoft.AspNetCore.App" />` | Sửa tay (library cần API ASP.NET Core) |

```powershell
dotnet package add Microsoft.EntityFrameworkCore --project src/Shop.Api
dotnet package remove Serilog
dotnet package list                                   # package của project/solution
dotnet package list --outdated                        # có bản mới hơn
dotnet package list --vulnerable --include-transitive # lỗ hổng, kể cả package bắc cầu
dotnet reference list --project src/Shop.Api
dotnet reference remove ../Shop.Core/Shop.Core.csproj --project src/Shop.Api
```

### 3.2 Transitive dependency (bắc cầu)
Nếu A reference B, A **thấy được** cả package mà B khai báo bằng `PackageReference` (và project B reference tiếp). Version được chọn theo luật "lowest applicable version" và "direct dependency wins".
```mermaid
flowchart LR
    A["Shop.Api"] --> B["Shop.Core"]
    B --> P1["Newtonsoft.Json 13.0.3"]
    P1 -.->|"bắc cầu: Api dùng được"| A
```
- Package bắc cầu có lỗ hổng (NU1902/NU1903): thêm `PackageReference` trực tiếp với bản đã vá (hoặc nâng package cha).

### 3.3 PackageReference attributes
| Thuộc tính | Ý nghĩa | Dùng khi |
| :--- | :--- | :--- |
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

### 3.4 Semantic Versioning
`MAJOR.MINOR.PATCH` (vd. `10.0.1`): MAJOR = phá tương thích, MINOR = thêm tính năng tương thích, PATCH = sửa lỗi. Hậu tố `-preview.1`, `-rc.2` là bản thử. Package .NET chính thức đi theo version .NET (EF Core 10 cho .NET 10).

---

## 4. File csproj

### 4.1 SDK-style project
`.csproj` hiện đại ngắn: mọi `*.cs` trong thư mục **tự được include**, không liệt kê file. Thuộc tính `Sdk` quyết định loại project.

| `Sdk` | Dùng cho |
| :--- | :--- |
| `Microsoft.NET.Sdk` | Console, classlib, test |
| `Microsoft.NET.Sdk.Web` | ASP.NET Core (tự có `Microsoft.AspNetCore.App`) |
| `Microsoft.NET.Sdk.Worker` | Worker service |

```xml
<Project Sdk="Microsoft.NET.Sdk.Web">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <RootNamespace>Shop.Api</RootNamespace>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.AspNetCore.OpenApi" Version="10.0.12" />
  </ItemGroup>
  <ItemGroup>
    <ProjectReference Include="..\Shop.Core\Shop.Core.csproj" />
  </ItemGroup>
</Project>
```

### 4.2 Property hay dùng
| Property | Ý nghĩa |
| :--- | :--- |
| `TargetFramework` | Framework đích: `net10.0`, `netstandard2.0` |
| `TargetFrameworks` | Nhiều đích: `net8.0;net10.0` (chú ý có **s**) |
| `OutputType` | `Exe` / `Library` |
| `Nullable` | `enable` → bật nullable reference types |
| `ImplicitUsings` | `enable` → tự sinh `global using` (file `obj/Debug/net10.0/<Tên>.GlobalUsings.g.cs`) |
| `TreatWarningsAsErrors` | Warning thành error (CI) |
| `LangVersion` | Phiên bản C# (mặc định theo TFM, ít khi đổi) |
| `AssemblyName` / `RootNamespace` | Tên `.dll` / namespace gốc |
| `Version` | Version assembly/package |
| `IsPackable` | `false` cho project test/app không pack |
| `InvariantGlobalization` | Bỏ phụ thuộc ICU (image Docker nhỏ) |
| `UserSecretsId` | Gắn user secrets (dev) |

### 4.3 Item hay dùng
```xml
<ItemGroup>
  <Using Include="Xunit" />                                  <!-- thêm global using -->
  <InternalsVisibleTo Include="Shop.Core.Tests" />           <!-- test thấy member internal -->
  <None Include="data\seed.json" CopyToOutputDirectory="PreserveNewest" />
  <Compile Remove="Legacy\**" />                             <!-- loại file khỏi compile -->
</ItemGroup>
```

### 4.4 Multi-targeting và điều kiện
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
- Build ra mỗi TFM một thư mục: `bin/Debug/net8.0/`, `bin/Debug/net10.0/`.

---

## 5. File cấu hình cấp repo

### 5.1 Bảng tổng hợp
| File | Đặt ở | Tác dụng |
| :--- | :--- | :--- |
| `Directory.Build.props` | Gốc repo / thư mục cha | Property chung cho mọi project bên dưới |
| `Directory.Build.targets` | Như trên | Target/item chạy **sau** nội dung project |
| `Directory.Packages.props` | Gốc repo | Central Package Management: version package tập trung |
| `global.json` | Gốc repo | Ghim version SDK |
| `NuGet.config` | Gốc repo | Nguồn package (feed nội bộ), mapping |
| `.editorconfig` | Gốc repo | Style code, severity của analyzer rule |
| `dotnet-tools.json` | Gốc repo (bản cũ: `.config/`) | Danh sách local tool |
| `Properties/launchSettings.json` | Trong project | Profile chạy **local** (`dotnet run`/IDE): port, `ASPNETCORE_ENVIRONMENT`. Không dùng khi deploy |
| `appsettings.json` + `appsettings.{Env}.json` | Trong project | Cấu hình runtime, được publish theo app |

### 5.2 Directory.Build.props
MSBuild tìm **ngược lên** từ thư mục project, dùng file `Directory.Build.props` **gần nhất** và **dừng lại** (không tự gộp file ở cha). Muốn kế thừa thì import cha tường minh.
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

### 5.3 Central Package Management (CPM)
Version khai báo một chỗ trong `Directory.Packages.props`; `.csproj` chỉ ghi tên package, **không ghi `Version`**.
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
- Quên `PackageVersion` → lỗi **NU1010**. Ghi `Version` trong `.csproj` khi đã bật CPM → lỗi (NU1008). Cần khác version cho 1 project: `VersionOverride="..."`.

### 5.4 global.json
```json
{
  "sdk": {
    "version": "10.0.401",
    "rollForward": "latestFeature"
  }
}
```
- Ghim SDK để cả team và CI build giống nhau. `rollForward: latestFeature` cho phép dùng bản feature/patch mới hơn cùng major.minor.

### 5.5 launchSettings.json và môi trường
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
- Server/container không đọc file này → đặt môi trường bằng biến môi trường thật.

---

## 6. Restore, build, run

### 6.1 Lệnh và cờ hay dùng
| Lệnh | Tác dụng | Cờ hay dùng |
| :--- | :--- | :--- |
| `dotnet restore` | Tải package, tạo `obj/project.assets.json` | `--locked-mode` |
| `dotnet build` | Restore (ngầm) + compile ra `bin/` | `-c Release`, `--no-restore`, `-warnaserror` |
| `dotnet run` | Build (ngầm) + chạy | `--project`, `--launch-profile`, `--no-build`, `-- <args app>` |
| `dotnet watch` | Chạy và tự reload khi sửa code (hot reload) | `dotnet watch run` |
| `dotnet clean` | Xóa output build | `-c Release` |

```powershell
dotnet build Shop.slnx -c Release
dotnet run --project src/Shop.Api -- --seed true   # sau "--" là tham số cho app
```
- Lệnh tự gọi lệnh trước: `run` → `build` → `restore`; `test`/`publish` cũng tự build + restore. Chỉ chạy `restore` riêng trong CI để cache.

### 6.2 bin vs obj
| | `obj/` | `bin/` |
| :--- | :--- | :--- |
| Chứa | File trung gian: `project.assets.json`, `.g.cs` sinh ra, cache build | Output cuối: `.dll`, `.pdb`, `.deps.json`, `.runtimeconfig.json`, dependency |
| Đường dẫn | `obj/Debug/net10.0/` | `bin/Debug/net10.0/` |
| Commit git | Không | Không |

- Lỗi build "lạ" (cache hỏng, đổi TFM/package) → xóa `bin/` và `obj/` rồi build lại.

### 6.3 Debug vs Release
| | Debug | Release |
| :--- | :--- | :--- |
| Tối ưu compiler | Tắt | Bật |
| Symbol `DEBUG` | Có (`#if DEBUG`) | Không |
| Debug | Dễ, biến không bị tối ưu mất | Khó hơn |
| Mặc định cho | `build`, `run`, `test` | `publish`, `pack` (từ .NET 8) |

---

## 7. Test

### 7.1 Project test xUnit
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
| :--- | :--- |
| `[Fact]` | Test không tham số |
| `[Theory]` + `[InlineData]` / `[MemberData]` | Test chạy nhiều bộ dữ liệu |
| Constructor / `IDisposable` | Setup / teardown cho **mỗi** test |
| `IClassFixture<T>` | Dùng chung fixture trong một class |
| `[Fact(Skip = "lý do")]` | Bỏ qua test |

- Cấu trúc test: **Arrange – Act – Assert**. Tên: `Method_Scenario_Expected`.

### 7.2 Chạy test
```powershell
dotnet test                                        # cả solution
dotnet test tests/Shop.Core.Tests
dotnet test --filter "FullyQualifiedName~OrderService"   # lọc theo tên
dotnet test --filter "Category=Integration"        # lọc theo [Trait("Category","Integration")]
dotnet test --no-build -c Release                  # dùng artifact đã build
dotnet test --collect:"XPlat Code Coverage"        # coverage (coverlet.collector)
dotnet test --logger trx                           # file kết quả cho CI
```
- **Exit code**: `0` = tất cả pass; khác `0` = có test fail/lỗi → CI dừng pipeline.

### 7.3 Loại test
| Loại | Phạm vi | Công cụ |
| :--- | :--- | :--- |
| Unit test | 1 class/method, mock phụ thuộc | xUnit + NSubstitute/Moq |
| Integration test | Nhiều thành phần, DB thật/container | `WebApplicationFactory`, Testcontainers |
| End-to-end | Cả hệ thống qua UI/HTTP | Playwright |

---

## 8. Publish và triển khai

### 8.1 Các chế độ publish
```powershell
dotnet publish src/Shop.Api -o ./publish                                    # framework-dependent (Release)
dotnet publish src/Shop.Api -r linux-x64 --self-contained -o ./publish     # self-contained
dotnet publish src/Shop.Api -r win-x64 --self-contained -p:PublishSingleFile=true
dotnet publish src/Shop.Api -r linux-x64 -p:PublishAot=true                # Native AOT
```
| Chế độ | Cần .NET trên server | Kích thước | Ghi chú |
| :--- | :--- | :--- | :--- |
| Framework-dependent (mặc định) | Có (runtime đúng loại) | Nhỏ | Hợp Docker image `aspnet` |
| Self-contained (`--self-contained -r RID`) | Không | Lớn (~70–150 MB) | Máy đích không cài .NET |
| Single file (`PublishSingleFile`) | Tùy chế độ trên | 1 file chạy | Dễ copy, khởi động có thể chậm hơn chút |
| Trimmed (`PublishTrimmed`) | Không (self-contained) | Nhỏ hơn | Có thể cắt mất code dùng qua reflection |
| ReadyToRun (`PublishReadyToRun`) | Tùy | Lớn hơn | Biên dịch trước một phần, khởi động nhanh hơn |
| Native AOT (`PublishAot`) | Không | Nhỏ, mã máy | Khởi động rất nhanh; hạn chế reflection, phải trim-safe |

- **RID** (Runtime Identifier): `win-x64`, `linux-x64`, `linux-musl-x64` (Alpine), `osx-arm64`. Cần cho self-contained / AOT / single file.
- Server chỉ cần **chạy** app ASP.NET Core framework-dependent → cài **ASP.NET Core Runtime** (không cần SDK).

### 8.2 Output của publish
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

### 8.3 Publish trong Docker (multi-stage)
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

### 8.4 Pack thành NuGet package
```powershell
dotnet pack src/Shop.Core -o ./nupkgs -p:Version=1.2.0
dotnet nuget push ./nupkgs/Shop.Core.1.2.0.nupkg --source <feed> --api-key <key>
```

---

## 9. dotnet tools và lệnh tiện ích

### 9.1 Global tool vs local tool
| | Global tool | Local tool |
| :--- | :--- | :--- |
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

### 9.2 Lệnh tiện ích
| Lệnh | Tác dụng |
| :--- | :--- |
| `dotnet format` | Format code + sửa theo `.editorconfig` (`--verify-no-changes` cho CI) |
| `dotnet user-secrets init` / `set "Key" "value"` | Lưu secret dev ngoài repo |
| `dotnet dev-certs https --trust` | Tin cậy cert HTTPS dev |
| `dotnet ef migrations add Init` | EF Core migration (tool `dotnet-ef`) |
| `dotnet nuget locals all --clear` | Xóa cache NuGet |
| `dotnet workload list` | Workload (MAUI, Aspire…) |

---

## 10. Pipeline CI

### 10.1 Thứ tự chuẩn
Restore một lần, các bước sau bỏ restore/build lặp lại.
```powershell
dotnet restore
dotnet build --no-restore -c Release
dotnet test --no-build -c Release
dotnet publish src/Shop.Api --no-build -c Release -o ./publish
```
- `--no-build` ở `test`/`publish` phải cùng `-c` với lúc build, nếu không sẽ không tìm thấy output.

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

### 10.2 Ví dụ GitHub Actions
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

---

## 11. So sánh nhanh

| Cặp | Khác biệt cốt lõi |
| :--- | :--- |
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

---

## 12. Bẫy hay gặp
- **Quên `dotnet sln add`** — `dotnet new` chỉ tạo project trên đĩa, `dotnet build` ở solution không build nó → thêm vào solution ngay sau khi tạo ([README 4](README.md#4-bẫy-thường-gặp--best-practices-gotchas)).
- **Reference sai chiều / vòng** — `Core` reference `Api` → coupling, lỗi circular → `Api`/`Tests` phụ thuộc `Core`, không ngược lại ([README 4](README.md#4-bẫy-thường-gặp--best-practices-gotchas)).
- **Self-contained khi đã dùng image `aspnet`** — image to vô ích vì runtime đã có sẵn → framework-dependent ([README 4](README.md#4-bẫy-thường-gặp--best-practices-gotchas)).
- **Bật `PublishTrimmed` không kiểm thử** — code dùng reflection/serialization bị cắt mất, lỗi lúc runtime → xử lý trim warning, test kỹ bản publish ([README 4](README.md#4-bẫy-thường-gặp--best-practices-gotchas)).
- **Restore/build lặp trong CI** — tốn thời gian → `--no-restore`, `--no-build` ([README 4](README.md#4-bẫy-thường-gặp--best-practices-gotchas)).
- **`--no-build` khác configuration** — build `-c Release` rồi `test --no-build` (Debug) → không tìm thấy assembly → dùng cùng `-c`.
- **Kéo `Microsoft.AspNetCore.App` vào `Core`** chỉ để có `ILogger` → dùng `Microsoft.Extensions.Logging.Abstractions`.
- **Nghĩ `Directory.Build.props` ở cha tự gộp** — chỉ file gần nhất có hiệu lực → `Import` tường minh file cha.
- **Ghi `Version` trong `.csproj` khi bật CPM** — lỗi build → chỉ ghi ở `Directory.Packages.props` (hoặc `VersionOverride`).
- **Analyzer không `PrivateAssets="all"`** — package analyzer lan sang mọi project tham chiếu → thêm `PrivateAssets`.
- **Bỏ qua cảnh báo lỗ hổng package bắc cầu** — chạy `dotnet package list --vulnerable --include-transitive`, thêm reference trực tiếp bản vá.
- **Dựa vào `launchSettings.json` trên server** — không được đọc khi deploy → đặt `ASPNETCORE_ENVIRONMENT` bằng biến môi trường.
- **Commit `bin/` `obj/`** — dùng `dotnet new gitignore`.
- **Lỗi build lạ sau khi đổi package/TFM** — cache trong `obj/` → xóa `bin/` `obj/`, build lại.
- **Mỗi người một version SDK / tool** — build khác nhau giữa máy → `global.json` + local tool manifest.
- **Secret trong `appsettings.json`** commit lên git → `dotnet user-secrets` cho dev, biến môi trường / secret store cho server.

---

## 13. Câu hỏi phỏng vấn hay gặp

**Câu 1: .NET SDK và .NET Runtime khác nhau thế nào? Server chạy Web API cần cài gì?**
- SDK: để build (compiler, MSBuild, NuGet, CLI, template) và có kèm runtime. Cài ở máy dev, CI, Docker stage build.
- Runtime: chỉ để chạy app. Web API framework-dependent → cài ASP.NET Core Runtime (`Microsoft.AspNetCore.App`), không cần SDK.
- Docker: build bằng image `sdk`, chạy bằng image `aspnet`. → xem [mục 1](#1-tổng-quan-sdk-và-cli)

**Câu 2: Solution và project khác nhau thế nào? `.sln` khác `.slnx` ra sao?**
- Project (`.csproj`) là đơn vị compile, ra một assembly.
- Solution chỉ là danh sách project để build/mở cùng nhau, không ảnh hưởng cách mỗi project compile. Solution folder chỉ là nhóm logic, không phải thư mục thật.
- `.sln`: định dạng cũ có GUID, khó merge. `.slnx`: XML gọn, mặc định từ SDK 10. → xem [mục 2](#2-tạo-project-và-solution)

**Câu 3: Bạn chia solution nhiều project thế nào? Hướng reference ra sao?**
- Ví dụ: `Shop.Core` (entity, interface, business logic), `Shop.Api` (endpoint, DI), `Shop.Core.Tests`.
- Reference một chiều: tầng ngoài phụ thuộc tầng lõi. `Core` không reference `Api`; MSBuild cấm reference vòng.
- `Core` cần `ILogger<T>` → thêm `Microsoft.Extensions.Logging.Abstractions`, không kéo cả ASP.NET Core vào. → xem [mục 2](#2-tạo-project-và-solution)

**Câu 4: Project reference, package reference, framework reference khác nhau thế nào? Transitive dependency là gì?**
- Project reference: project trong cùng solution. Package reference: package NuGet. Framework reference: cả shared framework (vd. `Microsoft.AspNetCore.App` cho library cần API ASP.NET Core).
- Transitive: A reference B thì A thấy luôn package mà B khai báo.
- Package bắc cầu có lỗ hổng → thêm `PackageReference` trực tiếp bản đã vá; kiểm tra bằng `dotnet package list --vulnerable --include-transitive`. → xem [mục 3](#3-reference-và-package)

**Câu 5: `PrivateAssets="all"` dùng khi nào?**
- Khi package chỉ cần lúc build, không được lan sang project tham chiếu: analyzer (StyleCop), source generator, `Microsoft.EntityFrameworkCore.Design`.
- Thiếu nó → analyzer lan sang mọi project tham chiếu. → xem [mục 3](#3-reference-và-package)

**Câu 6: `Directory.Build.props` và Central Package Management dùng để làm gì?**
- `Directory.Build.props`: property chung (`TargetFramework`, `Nullable`, `TreatWarningsAsErrors`) cho mọi project bên dưới. MSBuild chỉ dùng file gần nhất, không tự gộp file cha → muốn kế thừa phải `Import`.
- CPM (`Directory.Packages.props`): version package khai báo một chỗ, `.csproj` chỉ ghi tên. Ghi `Version` trong `.csproj` khi bật CPM → lỗi; cần khác version thì `VersionOverride`. → xem [mục 5](#5-file-cấu-hình-cấp-repo)

**Câu 7: Máy bạn build được, máy đồng nghiệp hoặc CI build ra khác. Bạn kiểm tra gì?**
- Version SDK khác nhau → ghim bằng `global.json`.
- Tool khác version → local tool manifest (`dotnet-tools.json`) + `dotnet tool restore`.
- Version package lệch → CPM. Lỗi lạ do cache sau khi đổi package/TFM → xóa `bin/` `obj/` rồi build lại. → xem [mục 5](#5-file-cấu-hình-cấp-repo)

**Câu 8: `bin/` và `obj/` khác nhau thế nào? Có commit lên git không?**
- `obj/`: file trung gian (`project.assets.json`, file `.g.cs` sinh ra, cache build).
- `bin/`: output cuối (`.dll`, `.pdb`, `.deps.json`, `.runtimeconfig.json`).
- Không commit cả hai; dùng `dotnet new gitignore`. → xem [mục 6](#6-restore-build-run)

**Câu 9: `dotnet build`, `dotnet run`, `dotnet publish` khác nhau thế nào? Debug khác Release ra sao?**
- `build`: restore + compile ra `bin/`. `run`: build + chạy (dev). `publish`: gom app + dependency ra thư mục deploy.
- Debug: tắt tối ưu, có symbol `DEBUG`, dễ debug. Release: bật tối ưu, để deploy.
- Mặc định `build`/`run`/`test` là Debug; `publish`/`pack` là Release (từ .NET 8). → xem [mục 6](#6-restore-build-run)

**Câu 10: Framework-dependent, self-contained, Native AOT khác nhau thế nào?**
- Framework-dependent (mặc định): cần runtime trên máy đích, nhỏ, hợp image `aspnet`.
- Self-contained (`--self-contained -r linux-x64`): kèm runtime, không cần cài .NET, lớn (~70–150 MB).
- Native AOT: mã máy sẵn, không JIT, khởi động rất nhanh; đổi lại hạn chế reflection, phải trim-safe.
- Bẫy: self-contained trong image `aspnet` → image to vô ích. → xem [mục 8](#8-publish-và-triển-khai)

**Câu 11: `launchSettings.json` và `appsettings.json` khác nhau thế nào? Trên server đặt môi trường ở đâu?**
- `launchSettings.json`: chỉ dùng khi chạy local (`dotnet run`/IDE): port, `ASPNETCORE_ENVIRONMENT`. Không đi theo app khi deploy.
- `appsettings.json` + `appsettings.{Env}.json`: cấu hình runtime, được publish theo app.
- Server/container → đặt `ASPNETCORE_ENVIRONMENT` bằng biến môi trường thật. → xem [mục 5](#5-file-cấu-hình-cấp-repo)

**Câu 12: Connection string, API key ở dev lưu ở đâu? Có để trong `appsettings.json` không?**
- Không commit secret vào `appsettings.json`.
- Dev: `dotnet user-secrets` (lưu ngoài repo). Server: biến môi trường hoặc secret store. → xem [mục 9](#9-dotnet-tools-và-lệnh-tiện-ích)

**Câu 13: Global tool và local tool khác nhau thế nào?**
- Global (`-g`): cài theo máy, mỗi máy một version.
- Local: ghi vào `dotnet-tools.json` trong repo, commit lên git, cả team cùng version; clone về chạy `dotnet tool restore`. Ví dụ `dotnet-ef`. → xem [mục 9](#9-dotnet-tools-và-lệnh-tiện-ích)

**Câu 14: Pipeline CI cho .NET gồm những bước gì? Bẫy hay gặp?**
- `restore` → `build --no-restore -c Release` → (`format --verify-no-changes`) → `test --no-build -c Release` → `publish --no-build`.
- `dotnet test` trả exit code khác 0 khi có test fail → pipeline dừng.
- Bẫy: build `-c Release` rồi `test --no-build` không ghi `-c` (Debug) → không tìm thấy assembly. → xem [mục 10](#10-pipeline-ci)

**Câu 15: Unit test và integration test khác nhau thế nào? `[Fact]` khác `[Theory]` ra sao?**
- Unit test: 1 class/method, mock phụ thuộc (xUnit + NSubstitute/Moq). Integration test: nhiều thành phần, DB thật/container (`WebApplicationFactory`, Testcontainers).
- `[Fact]`: test không tham số. `[Theory]` + `[InlineData]`: chạy một test với nhiều bộ dữ liệu.
- Cấu trúc Arrange – Act – Assert, tên `Method_Scenario_Expected`. → xem [mục 7](#7-test)
