# Nháp buổi 57: Viết Dockerfile multi-stage cho ASP.NET Core

> Kế hoạch TECH: buổi #57 (⭐ 🔴 Bắt buộc) · Kết quả cần có: **Image build được, kích thước dưới 250MB**.
>
> Làm **trên repo TicketHub**: `Dockerfile` + `.dockerignore` ở thư mục gốc. Mục 12 đã học image / container / volume / network — buổi này là **tự làm image**. Mọi con số "đã thử" đo trên Docker Desktop 29.7, SDK 10.0.404, ngày 25/11/2026.

---

## 1. Mục tiêu (→ README mục 1)

- Viết được **Dockerfile** cho một app ASP.NET Core nhiều project; hiểu mỗi lệnh tạo ra gì (layer) và vì sao **thứ tự lệnh** quyết định tốc độ build lại.
- Dùng **multi-stage build**: build bằng image SDK, chạy bằng image runtime → image nhỏ, không chứa SDK / source.
- Chọn **image nền** (Debian / Alpine / Chiseled) theo kích thước và cái mất đi (múi giờ, ICU, shell).
- Biết những khác biệt khi app chạy trong container: môi trường **Production**, cấu hình qua **biến môi trường**, cổng **8080**, user **không phải root**, `localhost` là chính container.

---

## 2. Bản chất (→ README mục 2.A–G)

### A. Dockerfile và `docker build`

Dockerfile là **công thức** tạo image: mỗi dòng là một lệnh, chạy từ trên xuống. `docker build -t ten-image .` làm hai việc:

1. Gói thư mục `.` (**build context**) gửi cho Docker engine — chỉ những file trong context mới `COPY` được.
2. Chạy lần lượt các lệnh trong Dockerfile, mỗi lệnh thay đổi file tạo ra một **layer**.

| Lệnh | Làm gì | Ví dụ |
|---|---|---|
| `FROM` | Image nền để bắt đầu; `AS ten` đặt tên stage | `FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build` |
| `WORKDIR` | Thư mục làm việc (tự tạo nếu chưa có); các lệnh sau chạy ở đây | `WORKDIR /src` |
| `COPY` | Chép file từ context (hoặc từ stage khác với `--from`) vào image | `COPY src/ src/` |
| `RUN` | Chạy lệnh **lúc build**, kết quả thành layer | `RUN dotnet restore ...` |
| `ENV` | Đặt biến môi trường (có cả lúc build và lúc chạy) | `ENV TZ=Asia/Ho_Chi_Minh` |
| `USER` | User chạy các lệnh sau và chạy app | `USER $APP_UID` |
| `EXPOSE` | Chỉ là **ghi chú** cổng app nghe — không mở cổng ra host (vẫn cần `-p`) | `EXPOSE 8080` |
| `ENTRYPOINT` | Lệnh chạy khi **start container** | `ENTRYPOINT ["dotnet", "TicketHub.Api.dll"]` |

- `RUN` chạy lúc **build** (một lần, kết quả lưu trong image); `ENTRYPOINT` chạy lúc **docker run** (mỗi container một lần).
- `ENTRYPOINT` viết dạng **mảng JSON** (exec form): `dotnet` là process số 1 trong container, nhận trực tiếp tín hiệu `docker stop` → app tắt êm (đã thử: `docker stop` → exit code 0). Dạng chuỗi `ENTRYPOINT dotnet x.dll` chạy qua `/bin/sh -c`, tín hiệu đến shell chứ không đến app.

### B. Layer và cache — thứ tự lệnh là tốc độ build

- Mỗi lệnh = một layer, xếp chồng lên nhau. Image cuối = layer của image nền + các layer mình thêm.
- Build lại: Docker đi từ trên xuống, lệnh nào **giống lần trước và input không đổi** (với `COPY`: nội dung file chép vào) thì dùng lại layer cũ (`CACHED`). Gặp lệnh đầu tiên **khác** → lệnh đó và **mọi lệnh sau** chạy lại.
- Hệ quả cho .NET: `dotnet restore` (tải package) chậm nhưng chỉ phụ thuộc file **`.csproj`**; code `.cs` đổi liên tục. → Chép `.csproj` trước, `restore`, **rồi** mới chép code:

```dockerfile
COPY src/TicketHub.Api/TicketHub.Api.csproj src/TicketHub.Api/   # (… mọi .csproj)
RUN dotnet restore src/TicketHub.Api/TicketHub.Api.csproj        # chỉ chạy lại khi .csproj đổi
COPY src/ src/                                                     # code đổi → từ đây chạy lại
RUN dotnet publish ... --no-restore
```

Nếu viết `COPY . .` rồi mới `restore` → sửa một dòng `.cs` cũng tải lại toàn bộ package.

### C. Multi-stage build — build một nơi, chạy một nơi

Image SDK có compiler, NuGet, MSBuild… — cần để **build** nhưng thừa khi **chạy**. Multi-stage: một Dockerfile nhiều `FROM`; stage sau chỉ **nhặt kết quả** của stage trước bằng `COPY --from=build`. Image cuối **chỉ gồm stage cuối** — SDK, source, `obj/` ở lại stage build, không vào image.

```mermaid
flowchart LR
    subgraph build["Stage build: sdk:10.0"]
        A["COPY .csproj"] --> B["dotnet restore"]
        B --> C["COPY src"]
        C --> D["dotnet publish -o /app"]
    end
    subgraph final["Stage final: aspnet:10.0"]
        E["COPY --from=build /app"] --> F["ENTRYPOINT dotnet TicketHub.Api.dll"]
    end
    D -- "chỉ thư mục /app" --> E
```

Lợi ích: image nhỏ (ít tải, ít lưu), **ít bề mặt tấn công** (không có compiler, không có source code), build lặp lại được trên mọi máy (không cần cài .NET SDK).

### D. Image .NET chính thức — chọn loại và biến thể

Loại (cái gì có sẵn):

| Image | Có | Dùng cho |
|---|---|---|
| `dotnet/sdk` | SDK + runtime | Stage **build** |
| `dotnet/aspnet` | ASP.NET Core runtime + .NET runtime | Chạy **web app** (TicketHub) |
| `dotnet/runtime` | .NET runtime | Chạy console app / worker |
| `dotnet/runtime-deps` | Chỉ thư viện hệ điều hành | App **self-contained** (đã gói runtime) |

Biến thể (hệ điều hành bên dưới) — đo bằng cột **DISK USAGE** của `docker image ls`:

| Tag | Nền | Kích thước | Có shell | Múi giờ (tzdata) | ICU (văn hóa vi-VN…) |
|---|---|---|---|---|---|
| `aspnet:10.0` | Ubuntu 24.04 | **342MB** | Có | Có | Có |
| `aspnet:10.0-alpine` | Alpine | 178MB | Có (`sh`, `apk`) | **Không** | Không (chạy chế độ invariant) |
| `aspnet:10.0-noble-chiseled` | Ubuntu tối giản | 182MB | **Không** | **Không** | Không (invariant) |
| `aspnet:10.0-noble-chiseled-extra` | Ubuntu tối giản | 239MB | Không | Có | Có |

- **Chiseled** = Ubuntu bị "đẽo" chỉ còn thư viện app cần: không shell, không package manager, mặc định user không phải root → nhỏ và ít lỗ hổng nhất, nhưng **không `docker exec sh` vào xem được**.
- Image nhỏ đặt `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=true`: định dạng số / ngày theo văn hóa (`vi-VN`) không có — TicketHub không dùng nên không sao.
- Tag nên ghi **ít nhất tới phiên bản chính** (`10.0`), không dùng `latest`.

### E. App trong container khác app chạy `dotnet run` ở đâu

| | `dotnet run` trên máy | Container từ image `aspnet` |
|---|---|---|
| Môi trường | `Development` (launchSettings.json) | **`Production`** (không có launchSettings) |
| Cấu hình đọc | `appsettings.json` + `appsettings.Development.json` | Chỉ `appsettings.json` + **biến môi trường** |
| Cổng | 5200 (launchSettings) | **8080** (image đặt `ASPNETCORE_HTTP_PORTS=8080`) |
| User | Bạn | `app` (uid **1654**, biến `$APP_UID`) — nếu Dockerfile có `USER $APP_UID` |
| `localhost` | Máy bạn | **Chính container** — máy host là `host.docker.internal` (mục 12) |

- Biến môi trường ghi đè cấu hình, **`__`** (hai gạch dưới) thay cho dấu `:` của cấp lồng nhau: `ConnectionStrings__TicketHub` = `ConnectionStrings:TicketHub`.
- TicketHub để connection string, `PaymentGateway`, `Identity` **chỉ** trong `appsettings.Development.json` → container thiếu hết, phải truyền bằng `-e`. Đúng ý đồ: secret / địa chỉ thật không nằm trong image; biến môi trường và secret có hệ thống hơn để dành #59.

### F. Đọc kích thước image (Docker Desktop mới)

Docker Desktop bản mới dùng **containerd image store** — `docker image ls` có hai cột:

- **CONTENT SIZE**: dữ liệu đã **nén** — lượng tải về khi `docker pull`.
- **DISK USAGE**: tổng dung lượng chiếm trên đĩa (bản nén + bản giải nén).

Buổi này lấy **DISK USAGE** làm "kích thước image" (con số khắt khe nhất): kết quả cần **< 250MB** ở cột này.

### G. User không phải root

Từ .NET 8, image chính thức có sẵn user `app` (uid 1654, biến `APP_UID`). `USER $APP_UID` → app chạy không có quyền root: lỡ bị chiếm quyền điều khiển cũng không sửa được hệ thống trong container. Cái giá: những thư mục do `COPY` / `WORKDIR` tạo thuộc **root**, user `app` **không ghi được** — muốn app ghi file (log, upload) thì phải tạo thư mục và `chown` trước dòng `USER`.

---

## 3. Thực hành (→ README mục 3.A–C)

### A. Viết Dockerfile cho TicketHub — từng bước

**Đã tạo sẵn** trên repo TicketHub (chưa commit):
- `Dockerfile`: khung 2 stage; các dòng `COPY` 13 file `.csproj` đã viết sẵn (giữ nguyên đường dẫn thư mục để `ProjectReference` `..\..` vẫn đúng). Chỗ bạn viết: `TODO (bước N)`.
- `.dockerignore`: chỉ có comment, `TODO (bước 1)`.

Mọi lệnh chạy ở **thư mục gốc TicketHub** (PowerShell). Postgres và Redis của TicketHub đang chạy (`docker start tickethub-db tickethub-redis`).

**Bước 1 — `.dockerignore`.** Trông giống `.gitignore` nhưng **khác một điểm quan trọng**: mỗi mẫu so **tính từ gốc build context** — `logs/` chỉ loại `./logs`, không loại `src/TicketHub.Api/logs` (trong `.gitignore` thì `logs/` khớp mọi cấp). Muốn mọi cấp phải viết `**/`. Loại: `**/bin/`, `**/obj/`, `**/logs/`, `**/TestResults/`, `**/*.user`, `.git/`, `.vs/`, `tests/`, `docs/`.

> Khi làm: bản đầu viết `logs/`, `*.user`, `./vs`, `test/` → thử trên thư mục mẫu, lọt vào image cả `.vs/`, `src/Api/logs/`, `src/Api/x.csproj.user`, `tests/` (`./vs` thành thư mục `vs` — thiếu dấu chấm; `test/` sai tên thư mục).

**Bước 2 — stage build.** `FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build`, `WORKDIR /src`; giữ các dòng `COPY .csproj` có sẵn; `RUN dotnet restore src/TicketHub.Api/TicketHub.Api.csproj`; `COPY src/ src/`; `RUN dotnet publish src/TicketHub.Api/TicketHub.Api.csproj -c Release -o /app --no-restore`.

**Bước 3 — stage final, bản đầu với `aspnet:10.0`.** `FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final`, `WORKDIR /app`, `COPY --from=build /app .`, `USER $APP_UID`, `ENTRYPOINT ["dotnet", "TicketHub.Api.dll"]`. Bỏ qua TODO bước 5, 6. Build và đo:

```powershell
docker build -t tickethub-api .
docker image ls tickethub-api
```

> **Đoán 1:** Image này có dưới 250MB (cột DISK USAGE) không? Nếu chỉ dùng một stage `FROM sdk:10.0` rồi `COPY . .` + `publish` thì image khoảng bao nhiêu?

<details>
<summary>Đã thử</summary>

| Cách | DISK USAGE | CONTENT SIZE |
|---|---|---|
| Một stage từ `sdk:10.0` | **2,12GB** | 662MB |
| Multi-stage, final `aspnet:10.0` | **367MB** — chưa đạt | 105MB |

Multi-stage đã bỏ được ~1,7GB (SDK, source, obj) nhưng riêng image nền `aspnet:10.0` đã 342MB → với nền này **không bao giờ** dưới 250MB. Phải đổi nền (bước 5).
</details>

**Bước 4 — chạy container.** Thử chạy trơn trước:

```powershell
docker run --rm --name tickethub-api -p 5280:8080 tickethub-api
```

> **Đoán 2:** App có lên không? Nếu không, lỗi gì? Container kết thúc với exit code bao nhiêu (`docker run` không có `--rm` rồi `docker inspect tickethub-api --format '{{.State.ExitCode}}'`)?

<details>
<summary>Đã thử</summary>

```
[08:49:19 FTL] Application terminated unexpectedly
System.InvalidOperationException: Connection string 'TicketHub' is missing
```

- Container chạy môi trường **Production** → không đọc `appsettings.Development.json` → không có connection string (mục 2.E).
- Exit code **0** — vì `Program.cs` bắt exception bằng `catch` để ghi `Log.Fatal`, rồi chương trình kết thúc bình thường. Docker tưởng app "tắt đúng cách" → chính sách `restart: on-failure` (#58) sẽ **không** khởi động lại. Ghi nhớ cho #58–59.
</details>

Chạy lại, truyền cấu hình bằng biến môi trường (DB `tickethub` của bạn, trên máy host):

```powershell
docker run --rm --name tickethub-api -p 5280:8080 `
  -e ConnectionStrings__TicketHub="Host=host.docker.internal;Port=5432;Database=tickethub;Username=postgres;Password=postgres" `
  -e ConnectionStrings__Redis="host.docker.internal:6379" `
  -e PaymentGateway__BaseUrl="http://host.docker.internal:5118" `
  -e Identity__Authority="https://localhost:7026/" `
  -e Identity__Audience="tickethub-api" `
  tickethub-api
```

Thử ở terminal khác: `curl.exe http://localhost:5280/`, `/health`, `/api/events`, `/swagger`.

> **Đoán 3:** Bốn địa chỉ trên trả về gì? (`/swagger` mở được như khi `dotnet run` không?)

<details>
<summary>Đã thử</summary>

- `/` → `TicketHub API` (200); `/health` → `Healthy` (200); `/api/events` → danh sách sự kiện (200).
- `/swagger` → **404**: Swagger UI chỉ map khi `IsDevelopment()` — container là Production. Đúng ý đồ (không lộ bản đồ API ở production).
- `Identity__Authority` còn trỏ `localhost:7026` — trong container `localhost` là chính nó, nên endpoint cần đăng nhập sẽ không kiểm token được. Để dành #59 (chạy cả hệ thống).
</details>

**Bước 5 — đổi nền cho dưới 250MB.** Đổi stage final sang `mcr.microsoft.com/dotnet/aspnet:10.0-alpine`, build, chạy lại lệnh `docker run` có `-e`.

> **Đoán 4:** Image còn bao nhiêu? App chạy được không?

<details>
<summary>Đã thử</summary>

Image **203MB** — đạt kích thước. Nhưng app **sập ngay khi khởi động**:

```
System.TypeInitializationException: The type initializer for 'TicketHub.Booking.Infrastructure.Jobs.DailySalesReportJob' threw an exception.
 ---> System.TimeZoneNotFoundException: The time zone ID 'Asia/Ho_Chi_Minh' was not found on the local computer.
```

`DailySalesReportJob.VietnamTime` gọi `FindSystemTimeZoneById("Asia/Ho_Chi_Minh")`; trên Linux .NET đọc múi giờ từ `/usr/share/zoneinfo` — Alpine (và Chiseled) **không có** gói `tzdata` (mục 2.D). `noble-chiseled` cũng sập y hệt.

Sửa (TODO bước 5), thêm sau dòng `FROM ... alpine`:

```dockerfile
RUN apk add --no-cache tzdata
```

→ chạy được, image **205MB** (tzdata chỉ ~2MB). `RUN` này phải đứng **trước** `USER $APP_UID` (cài package cần root).

Cách khác nếu muốn Chiseled (không có shell, không `apk`): chép thư mục múi giờ từ stage build — `COPY --from=build /usr/share/zoneinfo /usr/share/zoneinfo` → 211MB, chạy được. `noble-chiseled-extra` có sẵn tzdata nhưng 263MB → không đạt.
</details>

**Bước 6 — log ra file.** Khi app đang chạy (bản alpine), xem thư mục log: `docker exec tickethub-api sh -c "id; ls -la /app/logs"`.

> **Đoán 5:** `appsettings.json` cấu hình Serilog ghi file `logs/log-.clef`. Trong container có file log không?

<details>
<summary>Đã thử</summary>

- Không có: `ls: /app/logs: No such file or directory`. App chạy bằng user `app` (uid 1654), `/app` thuộc root → Serilog không tạo được thư mục; sink File **lỗi im lặng** (không sập, không báo), log console vẫn có.
- Sửa (TODO bước 6), sau `COPY --from=build` và **trước** `USER`: `RUN mkdir logs && chown $APP_UID logs` → có `log-20261125.clef`.
- Thực tế trong container, log nên đi ra **console** (`docker logs`) hoặc Seq — file trong container mất khi xóa container. Giữ sink File ở đây chỉ để thấy chuyện quyền ghi.
</details>

### B. Thấy cache làm việc

Thêm một dòng comment cuối `src/TicketHub.Api/Program.cs`, build lại, xem output (thêm `--progress=plain` để thấy từng bước):

```powershell
docker build --progress=plain -t tickethub-api .
```

> **Đoán 6:** Những bước nào `CACHED`, bước nào chạy lại? Nếu thay vì sửa `.cs` bạn thêm một `PackageReference` vào `.csproj` thì sao?

<details>
<summary>Đã thử</summary>

- Sửa `.cs`: mọi `COPY .csproj` và **`dotnet restore` → CACHED**; chạy lại từ `COPY src/ src/` trở xuống (publish, `COPY --from`, `mkdir logs`). Build lại **16 giây** so với **40 giây** lần đầu. `apk add tzdata` cũng CACHED (nằm trước `COPY --from` trong stage final).
- Sửa `.csproj`: layer `COPY` của file đó đổi → `restore` và mọi bước sau chạy lại.

Xong nhớ xóa dòng comment vừa thêm.
</details>

### C. Thiếu `.dockerignore` thì sao

Tạm đổi tên `.dockerignore` (vd. `.dockerignore.bak`), build lại (thư mục `obj/` trên máy bạn đang có do `dotnet build`).

> **Đoán 7:** Build có lỗi không? Context gửi đi lớn cỡ nào?

<details>
<summary>Đã thử</summary>

Lỗi ở bước `publish`:

```
error MSB4018: The "ResolvePackageAssets" task failed unexpectedly.
error MSB4018: NuGet.Packaging.Core.PackagingException: Unable to find fallback package folder 'C:\Program Files (x86)\Microsoft Visual Studio\Shared\NuGetPackages'.
```

`COPY src/ src/` chép cả `obj/` **build trên Windows** đè lên `obj/` vừa restore trên Linux; file `project.assets.json` trong đó chứa đường dẫn Windows → `publish --no-restore` đọc phải và gãy. Context cũng phình (đo được 48MB khi có `bin/` + `obj/` của Api, so với 19,5kB khi có `.dockerignore`). Đổi tên lại `.dockerignore` ngay sau khi thử.
</details>

**Kết quả buổi:** `docker image ls tickethub-api` < 250MB ở cột DISK USAGE, container trả `Healthy` ở `/health`.

> Khi làm (30/11/2026): image `tickethub-api` **205MB** (alpine + tzdata), `/health` → 200, có file `logs/log-20261130.clef` thuộc user `app`.

---

## 4. Bẫy thường gặp (→ README mục 4.A–J)

### A. Không có `.dockerignore`
`bin/`, `obj/` của máy Windows lọt vào image → lỗi `MSB4018` khó hiểu (đường dẫn `C:\...` trong Linux), context to, build chậm; `.git/` lọt vào còn có thể mang theo lịch sử có secret. → Luôn tạo `.dockerignore` cùng lúc với Dockerfile. Trên repo thật khi làm: context **52,83MB** khi thiếu, **12kB** khi có.

### B. `COPY . .` trước `restore`
Mất cache restore: sửa một dòng code cũng tải lại toàn bộ package. → Chép `.csproj` → `restore` → chép code → `publish --no-restore`. Thêm project mới phải thêm dòng `COPY .csproj` tương ứng — quên thì `restore` bỏ qua project đó, đến `publish --no-restore` mới gãy: `error NETSDK1004: Assets file '.../TicketHub.Notification/obj/project.assets.json' not found` (đã thử bằng cách bỏ dòng của Notification).

### C. Image nhỏ thiếu thứ app cần
Alpine / Chiseled không có `tzdata`, ICU: `FindSystemTimeZoneById` ném `TimeZoneNotFoundException`, văn hóa `vi-VN` không có. Lỗi chỉ lộ **khi chạy**, build vẫn xanh. → Đổi image nền thì chạy thử app (và test) trong container, không chỉ build.

### D. Ghi file khi chạy bằng user không phải root
Thư mục do `COPY` / `WORKDIR` tạo thuộc root → app không ghi được; Serilog File lỗi **im lặng**. → `mkdir` + `chown $APP_UID` trước `USER`, hoặc (tốt hơn) log ra console / Seq, dữ liệu cần giữ để ở volume.

### E. Quên container là Production và `localhost` là chính nó
App sập vì thiếu cấu hình chỉ có trong `appsettings.Development.json`; gọi DB / Redis bằng `localhost` thì chạm vào chính container. → Truyền cấu hình bằng `-e` (dấu `__`), máy host là `host.docker.internal`, container khác dùng tên service (#58).

### F. App nuốt exception khi khởi động → exit code 0
`try / catch` quanh `app.Run()` ghi `Log.Fatal` rồi thoát bình thường → Docker thấy exit code 0, `restart: on-failure` không bật lại. → Trong `catch` trả mã lỗi (`return 1;` hoặc `Environment.ExitCode = 1`) — sửa ở #58 khi dựng compose.

### G. Chạy bằng image SDK / tag `latest`
Image SDK to gấp ~4 lần (1,3GB so với 342MB), có compiler và NuGet trong môi trường chạy. `latest` đổi phiên bản lúc nào không biết → build hôm nay khác hôm qua. → Multi-stage với final là `aspnet`, tag ghi rõ (`10.0`, `10.0-alpine`).

### H. Viết `.dockerignore` như `.gitignore`
`logs/`, `*.user` chỉ khớp ở **gốc** context → `src/TicketHub.Api/logs`, `TicketHub.Api.csproj.user` vẫn lọt. → Mẫu cho mọi cấp phải có `**/` (`**/logs/`, `**/*.user`). Kiểm tra nhanh: Dockerfile tạm `FROM alpine` + `COPY . /ctx` + `RUN find /ctx -type f` để xem thật sự gửi đi những gì.

### I. Dấu `\` nối dòng đặt giữa dòng
`RUN dotnet publish x.csproj \ -c Release \ -o /app` (một dòng) → `\ ` thành "dấu cách thật" dính vào tham số sau → `error MSB1008: Only one project can be specified`. `\` chỉ nối dòng khi là **ký tự cuối dòng**. Tương tự ở terminal: PowerShell nối dòng bằng `` ` ``, cmd bằng `^`.

### J. Dòng `Cannot load library libgssapi_krb5.so.2` lúc khởi động
Npgsql mặc định thử mã hóa GSS (Kerberos) khi mở kết nối; image `aspnet` không có thư viện `libgssapi_krb5` → in dòng này rồi bỏ qua, app vẫn chạy bình thường (đã thử: `Healthy`). Không dùng Kerberos thì thêm `GSS Encryption Mode=Disable` vào connection string → dòng này biến mất (đã thử trên bản alpine).

---

## 5. Câu hỏi tự kiểm tra (→ README mục 5, câu 1–3)

**Câu hỏi 1:** Multi-stage build giải quyết vấn đề gì? Vì sao Dockerfile chép các file `.csproj` và chạy `restore` **trước** khi chép code?

**Trả lời:**
- Image SDK có compiler, NuGet, MSBuild — cần để build nhưng thừa khi chạy. Multi-stage: một Dockerfile nhiều `FROM`, stage sau chỉ nhặt kết quả của stage trước bằng `COPY --from`; image cuối chỉ gồm stage cuối → nhỏ (ít tải, ít lưu), ít bề mặt tấn công (không SDK, không **source code**), build lặp lại được trên mọi máy không cần cài .NET SDK.
- Chép `.csproj` + `restore` trước là vì **cache**: `restore` chậm (tải package) và chỉ phụ thuộc `.csproj`; Docker dùng lại cache tới lệnh đầu tiên thay đổi → sửa `.cs` chỉ chạy lại từ `COPY src/` trở xuống, `restore` CACHED (thấy ở 3.B: 17 giây). Viết `COPY . .` rồi `restore` → sửa một dòng code cũng tải lại toàn bộ package. Quy tắc: **ít đổi lên trên, hay đổi xuống dưới**.

> **Nhận xét:** ý multi-stage đúng và đủ. Ý thứ hai trả lời lần đầu là "cần những thứ này mới chạy được code" — đúng nhưng không phải lý do *tách riêng*; lý do là cache (đã bổ sung).

**Câu hỏi 2:** Image build xanh, chạy `dotnet run` trên máy vẫn ổn, nhưng container sập hoặc chạy sai. Kể ít nhất 4 khác biệt giữa hai môi trường mà buổi này gặp, và cách xử lý từng cái.

**Trả lời:**

| Khác biệt | Hậu quả | Xử lý |
|---|---|---|
| Môi trường **Production** (không có launchSettings) | Không đọc `appsettings.Development.json` → thiếu connection string, app sập; `/swagger` 404 | Truyền cấu hình bằng `-e ConnectionStrings__TicketHub=...` (`__` thay `:`); Swagger tắt là chủ ý |
| User **không phải root** (`USER $APP_UID`) | `/app` thuộc root → Serilog không tạo được `logs/`, lỗi im lặng | `RUN mkdir logs && chown $APP_UID logs` trước `USER` |
| Image nhỏ **thiếu tzdata** (Alpine / Chiseled) | `FindSystemTimeZoneById` ném lỗi → sập lúc khởi động | `RUN apk add --no-cache tzdata` |
| **`localhost`** là chính container | Gọi DB / Redis / Identity bằng `localhost` không tới máy host | `host.docker.internal` (container khác: tên service — #58) |
| Cổng **8080** thay vì 5200 | Gọi nhầm cổng | `-p 5280:8080` |

> **Nhận xét:** nêu được 3 ý (Swagger / Production, connection string, file log) — đạt 3/4. Hai chỗ chưa chính xác: container **vẫn đọc** `appsettings.json`, chỉ không đọc `appsettings.Development.json`; với log phải tạo **thư mục** và **`chown`** (nguyên nhân là user không phải root), tạo thư mục không thôi vẫn thuộc root. Thiếu múi giờ (chính lỗi làm sập ở bước 5), `localhost`, cổng 8080.

**Câu hỏi 3:** `aspnet:10.0`, `10.0-alpine`, `10.0-noble-chiseled` — bạn chọn cái nào cho TicketHub, đánh đổi là gì?

**Trả lời:**
- Chọn **`10.0-alpine`**: 205MB (đạt < 250MB), có shell (`docker exec ... sh` để xem file, quyền — đã dùng ở bước 6), cài thêm gói được bằng `apk`.
- Đánh đổi: không có **tzdata** (phải `apk add tzdata`), không có **ICU** (chế độ invariant — không định dạng theo `vi-VN`; TicketHub không dùng nên không sao), thư viện C là **musl** chứ không phải glibc (thư viện native viết cho glibc có thể không chạy).
- `aspnet:10.0`: đủ mọi thứ, ít bất ngờ nhất nhưng 367MB — không đạt. `noble-chiseled`: 211MB, ít lỗ hổng nhất, nhưng **không có shell** → không `docker exec sh` để gỡ lỗi được, thêm múi giờ phải `COPY --from=build /usr/share/zoneinfo`. Hợp cho production khi đã ổn định.

> **Nhận xét:** chọn hợp lý, nhưng đánh đổi mới nêu một ý (múi giờ). Thiếu ICU / musl, và chưa so với hai lựa chọn còn lại (vì sao không chọn `aspnet:10.0`, vì sao không chọn chiseled).

---

## 6. Checklist (→ README mục 6)

- [x] **Buổi 57:** ⭐ Viết Dockerfile multi-stage cho ASP.NET Core
