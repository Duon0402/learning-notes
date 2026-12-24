# Containerization — Docker cho ASP.NET Core — Sổ tay tra cứu (Mục 24)

> **Dùng khi:** cần viết / sửa Dockerfile cho app .NET, dựng cả hệ thống bằng `compose.yaml`, tra lệnh docker / compose, gỡ lỗi container (không kết nối được, sập, 401), ôn phỏng vấn.
> **Phiên bản:** .NET 10 (SDK 10.0.404) · Docker Engine 29.7 (qua Docker Desktop) · Docker Compose v5.3.1 · image `aspnet:10.0-alpine`, `postgres:18-alpine`, `redis:8-alpine`, `dotnet-ef` 10.0.14.
> **Bài học đầy đủ + số đo thật:** [README.md](README.md) · **Code thật:** TicketHub — `Dockerfile` (stage `build`, `final`, `migrations-build`, `migrate`), `compose.yaml`, `.dockerignore`, `.env.example`, `src/TicketHub.Api/Auth/AuthExtensions.cs` · Docker cơ bản (image, container, volume, network): [mục 12](../12_Docker/CHEATSHEET.md).

## Mục lục

- [0. Tra nhanh](#0-tra-nhanh)
- **Khái niệm**
  - [1. Image, container, layer](#1-image-container-layer)
  - [2. Dockerfile: các lệnh cơ bản](#2-dockerfile-các-lệnh-cơ-bản)
  - [3. Build context và .dockerignore](#3-build-context-và-dockerignore)
  - [4. Layer cache: thứ tự lệnh là tốc độ build](#4-layer-cache-thứ-tự-lệnh-là-tốc-độ-build)
  - [5. Multi-stage build](#5-multi-stage-build)
  - [6. Image .NET: loại và biến thể](#6-image-net-loại-và-biến-thể)
  - [7. App trong container khác dotnet run ở đâu](#7-app-trong-container-khác-dotnet-run-ở-đâu)
  - [8. Process số 1, tín hiệu và exit code](#8-process-số-1-tín-hiệu-và-exit-code)
  - [9. Docker Compose: cấu trúc và tên](#9-docker-compose-cấu-trúc-và-tên)
  - [10. Network: gọi nhau bằng tên service](#10-network-gọi-nhau-bằng-tên-service)
  - [11. Volume: compose tạo hay external](#11-volume-compose-tạo-hay-external)
  - [12. depends_on, healthcheck, restart](#12-depends_on-healthcheck-restart)
  - [13. Cấu hình: biến môi trường, .env, anchor, ghi đè mảng](#13-cấu-hình-biến-môi-trường-env-anchor-ghi-đè-mảng)
  - [14. Secrets](#14-secrets)
  - [15. Migration trong container: EF Core bundle](#15-migration-trong-container-ef-core-bundle)
  - [16. Issuer khác địa chỉ metadata: gọi Identity trên máy từ container](#16-issuer-khác-địa-chỉ-metadata-gọi-identity-trên-máy-từ-container)
- **Thực hành**
  - [17. Dockerfile mẫu (TicketHub)](#17-dockerfile-mẫu-tickethub)
  - [18. compose.yaml mẫu (TicketHub, buổi 59)](#18-composeyaml-mẫu-tickethub-buổi-59)
  - [19. Một lệnh trên máy mới và kết quả đo](#19-một-lệnh-trên-máy-mới-và-kết-quả-đo)
- **Tra cứu**
  - [20. Lệnh Dockerfile (đầy đủ)](#20-lệnh-dockerfile-đầy-đủ)
  - [21. Lệnh docker CLI](#21-lệnh-docker-cli)
  - [22. Lệnh docker compose](#22-lệnh-docker-compose)
  - [23. Khóa compose.yaml hay dùng và mặc định](#23-khóa-composeyaml-hay-dùng-và-mặc-định)
  - [24. Bảng chọn nhanh](#24-bảng-chọn-nhanh)
  - [25. Bẫy hay gặp](#25-bẫy-hay-gặp)
  - [26. Câu hỏi phỏng vấn](#26-câu-hỏi-phỏng-vấn)
  - [27. Nguồn](#27-nguồn)

---

## 0. Tra nhanh

| Cần làm gì | Lệnh / API / cú pháp | Xem |
|---|---|---|
| Build image | `docker build -t tickethub-api .` (`--progress=plain` để thấy từng bước) | [21](#21-lệnh-docker-cli) |
| Build một stage cụ thể | `docker build --target migrate .` / compose `build: { context: ., target: final }` | [5](#5-multi-stage-build) |
| Restore được cache khi sửa code | `COPY *.csproj` → `RUN dotnet restore` → `COPY src/` → `publish --no-restore` | [4](#4-layer-cache-thứ-tự-lệnh-là-tốc-độ-build) |
| Loại `bin/`, `obj/` ở mọi cấp khỏi context | `.dockerignore`: `**/bin/`, `**/obj/` | [3](#3-build-context-và-dockerignore) |
| Image .NET nhỏ (< 250MB) | Final `aspnet:10.0-alpine` + `RUN apk add --no-cache tzdata` | [6](#6-image-net-loại-và-biến-thể) |
| Chạy app không phải root | `USER $APP_UID` (uid 1654) | [7](#7-app-trong-container-khác-dotnet-run-ở-đâu) |
| App cần ghi thư mục | `RUN mkdir logs && chown $APP_UID logs` **trước** `USER` | [7](#7-app-trong-container-khác-dotnet-run-ở-đâu) |
| Truyền cấu hình lồng nhau | `-e ConnectionStrings__TicketHub=...` (`__` = `:`) | [13](#13-cấu-hình-biến-môi-trường-env-anchor-ghi-đè-mảng) |
| Container gọi dịch vụ trên máy host | `host.docker.internal:<cổng>` | [10](#10-network-gọi-nhau-bằng-tên-service) |
| Container gọi container cùng compose | Tên service: `db:5432`, `redis:6379` | [10](#10-network-gọi-nhau-bằng-tên-service) |
| Dùng lại volume có sẵn | `volumes: { pgdata: { name: tickethub-pgdata, external: true } }` | [11](#11-volume-compose-tạo-hay-external) |
| Chờ DB sẵn sàng rồi mới start API | `healthcheck` + `depends_on: { db: { condition: service_healthy } }` | [12](#12-depends_on-healthcheck-restart) |
| Chờ job migration chạy xong | `condition: service_completed_successfully` | [15](#15-migration-trong-container-ef-core-bundle) |
| App sập phải trả mã lỗi | `catch { Log.Fatal(...); Environment.ExitCode = 1; }` | [8](#8-process-số-1-tín-hiệu-và-exit-code) |
| Biến theo máy, có mặc định | `.env` + `"${API_PORT:-5280}:8080"` | [13](#13-cấu-hình-biến-môi-trường-env-anchor-ghi-đè-mảng) |
| Xem compose sau khi thay biến / kiểm tra cú pháp | `docker compose config` / `docker compose config -q` | [22](#22-lệnh-docker-compose) |
| Mật khẩu không lộ qua `docker inspect` | Compose `secrets:` + `AddKeyPerFile("/run/secrets", optional: true)` | [14](#14-secrets) |
| JwtBearer trong container tải metadata qua địa chỉ khác issuer | `options.MetadataAddress = "https://host.docker.internal:7026/.well-known/openid-configuration"` | [16](#16-issuer-khác-địa-chỉ-metadata-gọi-identity-trên-máy-từ-container) |
| Xem exit code của container | `docker inspect <tên> --format '{{.State.ExitCode}}'` | [21](#21-lệnh-docker-cli) |

---

## 1. Image, container, layer

**Là gì**
- **Image**: khuôn **chỉ đọc**, gồm nhiều **layer** xếp chồng (layer của image nền + layer mỗi lệnh Dockerfile thêm vào).
- **Container**: một instance đang chạy của image, thêm **một lớp ghi** riêng; xóa container là mất lớp ghi đó (dữ liệu cần giữ → volume).
- Container **dùng chung kernel** của máy host, chỉ cô lập process / file / mạng (namespaces, cgroups) → nhẹ, start trong giây. Máy ảo có hệ điều hành riêng → nặng hơn nhiều.

**Lưu ý** — Trên Windows, Docker Desktop chạy container Linux trong một máy ảo Linux nhẹ (WSL 2); image `aspnet:10.0-alpine` là image Linux.

→ Chi tiết image / container / volume / network: [mục 12](../12_Docker/CHEATSHEET.md)

## 2. Dockerfile: các lệnh cơ bản

**Là gì** — Dockerfile là **công thức** tạo image, chạy từ trên xuống. `docker build -t ten .` (1) gửi thư mục `.` (build context) cho Docker engine, (2) chạy từng lệnh, mỗi lệnh thay đổi file tạo một **layer**.

| Lệnh | Làm gì | Ví dụ |
|---|---|---|
| `FROM ... AS ten` | Image nền; `AS` đặt tên stage | `FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build` |
| `WORKDIR` | Thư mục làm việc (tự tạo nếu chưa có) | `WORKDIR /src` |
| `COPY` | Chép từ context, hoặc từ stage khác (`--from`) | `COPY --from=build /app .` |
| `RUN` | Chạy lệnh **lúc build**, kết quả thành layer | `RUN apk add --no-cache tzdata` |
| `ENV` | Biến môi trường (có cả lúc build và lúc chạy) | `ENV PATH="$PATH:/root/.dotnet/tools"` |
| `USER` | User chạy các lệnh sau và chạy app | `USER $APP_UID` |
| `EXPOSE` | Chỉ là **ghi chú** cổng — không mở cổng ra host (vẫn cần `-p`) | `EXPOSE 8080` |
| `ENTRYPOINT` | Lệnh chạy **lúc start container** | `ENTRYPOINT ["dotnet", "TicketHub.Api.dll"]` |

Bảng đầy đủ (`CMD`, `ARG`, `ADD`, `HEALTHCHECK`…): [20](#20-lệnh-dockerfile-đầy-đủ).

**Lưu ý**
- `RUN` chạy **một lần lúc build**; `ENTRYPOINT` chạy **mỗi lần start container**.
- `ENTRYPOINT` viết dạng **mảng JSON** (exec form) → xem [8](#8-process-số-1-tín-hiệu-và-exit-code).
- `\` nối dòng chỉ khi là **ký tự cuối dòng**. `\ ` giữa dòng → tham số dính dấu cách → `error MSB1008: Only one project can be specified`. Terminal: PowerShell nối dòng bằng `` ` ``, cmd bằng `^`.

→ README [2.A](README.md#a-dockerfile-và-docker-build-buổi-57)

## 3. Build context và .dockerignore

**Là gì** — `docker build -t ten .`: dấu `.` là **build context** — thư mục gửi cho Docker; chỉ file trong context mới `COPY` được, Docker tìm `Dockerfile` ở đó. `.dockerignore` loại file khỏi context.

**Cú pháp** (`.dockerignore` của TicketHub)

```
**/bin/
**/obj/
**/logs/
**/TestResults/
**/*.user
.git/
.vs/
tests/
docs/
```

**Ví dụ** (đo thật)

| | Context gửi đi | Kết quả |
|---|---|---|
| Có `.dockerignore` | 19,5kB (thư mục thử) · 12kB (repo thật) | Build xanh |
| Thiếu `.dockerignore` | 48MB (thư mục thử) · 52,83MB (repo thật) | `publish` lỗi `MSB4018 ... Unable to find fallback package folder 'C:\Program Files (x86)\...'` |

**Lưu ý**
- **Khác `.gitignore`**: mẫu so **tính từ gốc context** — `logs/` chỉ loại `./logs`, không loại `src/TicketHub.Api/logs`. Mọi cấp phải viết `**/logs/`.
- Thiếu `.dockerignore`: `COPY src/ src/` chép `obj/` build trên Windows đè lên `obj/` vừa restore trên Linux; `project.assets.json` chứa đường dẫn Windows → `publish --no-restore` gãy. `.git/` lọt vào còn có thể mang lịch sử có secret.
- Kiểm tra context thật sự gửi gì: Dockerfile tạm `FROM alpine` + `COPY . /ctx` + `RUN find /ctx -type f`.

→ README [3.A bước 1](README.md#a-viết-dockerfile-cho-tickethub--từng-bước-buổi-57), [3.C](README.md#c-thiếu-dockerignore-thì-sao-buổi-57), [4.H](README.md#h-viết-dockerignore-như-gitignore-buổi-57)

## 4. Layer cache: thứ tự lệnh là tốc độ build

**Là gì** — Build lại: Docker đi từ trên xuống, lệnh nào **giống lần trước và input không đổi** (với `COPY`: nội dung file) thì dùng lại layer cũ (`CACHED`). Gặp lệnh **đầu tiên** thay đổi → lệnh đó và **mọi lệnh sau** chạy lại. → **Ít đổi lên trên, hay đổi xuống dưới.**

**Cú pháp**

```dockerfile
COPY src/TicketHub.Api/TicketHub.Api.csproj src/TicketHub.Api/   # mọi .csproj, giữ cấu trúc thư mục (ProjectReference ..\..)
RUN dotnet restore src/TicketHub.Api/TicketHub.Api.csproj        # chỉ phụ thuộc .csproj → CACHED khi sửa code
COPY src/ src/                                                     # code đổi → từ đây chạy lại
RUN dotnet publish src/TicketHub.Api/TicketHub.Api.csproj -c Release -o /app --no-restore
```

**Ví dụ** (đo thật, `docker build --progress=plain`)

| Sửa gì | Chạy lại từ | TicketHub |
|---|---|---|
| File `.cs` | `COPY src/` (restore, `apk add tzdata` vẫn CACHED) | 16 giây (lần đầu 40 giây) |
| File `.csproj` | `COPY` file đó → `restore` và mọi bước sau | Tải lại package |

**Lưu ý**
- `COPY . .` rồi mới `restore` → sửa một dòng `.cs` cũng tải lại toàn bộ package.
- Thêm project mới mà quên dòng `COPY .csproj` → `restore` bỏ qua project đó → `publish --no-restore` lỗi `NETSDK1004: Assets file '.../obj/project.assets.json' not found`.

→ README [2.B](README.md#b-layer-và-cache--thứ-tự-lệnh-là-tốc-độ-build-buổi-57), [3.B](README.md#b-thấy-cache-làm-việc-buổi-57)

## 5. Multi-stage build

**Là gì** — Một Dockerfile nhiều `FROM`; stage sau chỉ nhặt kết quả của stage trước bằng `COPY --from=<stage>`. Image cuối = **stage cuối** trong file (hoặc stage chọn bằng `--target` / `build.target`). SDK, source, `obj/` ở lại stage build.

**Sơ đồ**

```mermaid
flowchart LR
    subgraph build["Stage build: sdk:10.0"]
        A["COPY .csproj"] --> B["dotnet restore"]
        B --> C["COPY src"]
        C --> D["dotnet publish -o /app"]
    end
    subgraph final["Stage final: aspnet:10.0-alpine"]
        E["COPY --from=build /app"] --> F["ENTRYPOINT dotnet TicketHub.Api.dll"]
    end
    D -- "chỉ thư mục /app" --> E
```

**Ví dụ** (đo thật, cột DISK USAGE)

| TicketHub | DISK USAGE | CONTENT SIZE |
|---|---|---|
| Một stage từ `sdk:10.0` | 2,12GB | 662MB |
| Multi-stage, final `aspnet:10.0` | 367MB | 105MB |
| Multi-stage, final `aspnet:10.0-alpine` + tzdata | **205MB** | — |

**Lưu ý**
- Lợi ích: image nhỏ (ít tải, ít lưu), **ít bề mặt tấn công** (không compiler, không source), build như nhau trên mọi máy (không cần cài SDK).
- Thêm stage **sau** `final` (như `migrate`) → build không ghi `target` sẽ ra stage cuối → mọi chỗ build phải ghi `target`.

→ README [2.C](README.md#c-multi-stage-build--build-một-nơi-chạy-một-nơi-buổi-57)

## 6. Image .NET: loại và biến thể

**Là gì** — Image chính thức ở `mcr.microsoft.com/dotnet/<loại>:<tag>`.

| Image | Có | Dùng cho |
|---|---|---|
| `dotnet/sdk` | SDK + runtime | Stage **build** |
| `dotnet/aspnet` | ASP.NET Core runtime + .NET runtime | **Web app** (TicketHub) |
| `dotnet/runtime` | .NET runtime | Console / worker |
| `dotnet/runtime-deps` | Chỉ thư viện hệ điều hành | App **self-contained** (đã gói runtime) |

**Ví dụ** (đo thật, DISK USAGE)

| Tag `aspnet:` | Nền | DISK USAGE | Shell | tzdata | ICU |
|---|---|---|---|---|---|
| `10.0` | Ubuntu 24.04 | 342MB | Có | Có | Có |
| `10.0-alpine` | Alpine (musl) | 178MB | Có (`sh`, `apk`) | **Không** | Không (invariant) |
| `10.0-noble-chiseled` | Ubuntu tối giản | 182MB | **Không** | **Không** | Không (invariant) |
| `10.0-noble-chiseled-extra` | Ubuntu tối giản | 239MB | Không | Có | Có |

| Final TicketHub | Kết quả (đo thật) |
|---|---|
| `alpine` trơn | 203MB, **sập** `TimeZoneNotFoundException: 'Asia/Ho_Chi_Minh'` |
| `alpine` + `RUN apk add --no-cache tzdata` | **205MB**, chạy được (tzdata ~2MB) |
| `noble-chiseled` trơn | Sập y hệt (thiếu tzdata) |
| `noble-chiseled` + `COPY --from=build /usr/share/zoneinfo /usr/share/zoneinfo` | 211MB, chạy được |
| `noble-chiseled-extra` | 263MB, quá 250MB |

**Lưu ý**
- **Chiseled** = Ubuntu "đẽo" chỉ còn thư viện app cần: không shell, không package manager, mặc định non-root → nhỏ, ít lỗ hổng, nhưng **không `docker exec sh`** để gỡ lỗi.
- Image không ICU đặt `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=true`: không định dạng số / ngày theo `vi-VN`.
- Alpine dùng **musl**, không phải glibc: thư viện native / file thực thi build cho glibc có thể không chạy (bundle phải `-r linux-musl-x64` — [15](#15-migration-trong-container-ef-core-bundle)).
- Tag ghi ít nhất tới phiên bản chính (`10.0`, `10.0-alpine`), **không** `latest`.
- `RUN apk add` phải đứng **trước** `USER $APP_UID` (cài gói cần root).
- Đọc kích thước (Docker Desktop mới, containerd image store): **CONTENT SIZE** = dữ liệu nén, lượng tải khi `pull`; **DISK USAGE** = chiếm trên đĩa (nén + giải nén). Bài này lấy DISK USAGE.

→ README [2.D](README.md#d-image-net-chính-thức--chọn-loại-và-biến-thể-buổi-57), [2.F](README.md#f-đọc-kích-thước-image-docker-desktop-mới-buổi-57), [3.A bước 5](README.md#a-viết-dockerfile-cho-tickethub--từng-bước-buổi-57)

## 7. App trong container khác dotnet run ở đâu

**Là gì**

| | `dotnet run` trên máy | Container từ image `aspnet` |
|---|---|---|
| Môi trường | `Development` (launchSettings.json) | **`Production`** (không có launchSettings) |
| Cấu hình đọc | `appsettings.json` + `appsettings.Development.json` | `appsettings.json` + **biến môi trường** |
| Cổng | 5200 (launchSettings) | **8080** (image đặt `ASPNETCORE_HTTP_PORTS=8080`) |
| User | Bạn | `app`, uid **1654** (`$APP_UID`) — khi Dockerfile có `USER $APP_UID` |
| `localhost` | Máy bạn | **Chính container** → máy host là `host.docker.internal` |

**Ví dụ** (đo thật)
- `docker run` không `-e` → `InvalidOperationException: Connection string 'TicketHub' is missing`, exit code **0**.
- Truyền `-e` đủ cấu hình → `/` 200, `/health` `Healthy`, `/api/events` 200, **`/swagger` 404** (Swagger chỉ map khi `IsDevelopment()` — đúng ý đồ).
- User `app` không tạo được `/app/logs` → sink File của Serilog **lỗi im lặng** (`ls: /app/logs: No such file or directory`); sửa `mkdir logs && chown $APP_UID logs` trước `USER` → có `log-<ngày>.clef`.

**Lưu ý**
- Từ .NET 8, image chính thức có sẵn user `app` (uid 1654) và biến `APP_UID`. Non-root: bị chiếm quyền cũng không sửa được hệ thống trong container. Cái giá: thư mục do `COPY` / `WORKDIR` tạo thuộc **root**.
- Trong container log nên ra **console** (`docker logs`) hoặc Seq; file trong container mất khi xóa container.
- Dòng `Cannot load library libgssapi_krb5.so.2` lúc khởi động: Npgsql thử GSS (Kerberos), image không có thư viện → chỉ là thông báo, app vẫn `Healthy`. Tắt bằng `GSS Encryption Mode=Disable` trong connection string.

→ README [2.E](README.md#e-app-trong-container-khác-app-chạy-dotnet-run-ở-đâu-buổi-57), [2.G](README.md#g-user-không-phải-root-buổi-57), [3.A bước 4, 6](README.md#a-viết-dockerfile-cho-tickethub--từng-bước-buổi-57)

## 8. Process số 1, tín hiệu và exit code

**Là gì**
- `ENTRYPOINT ["dotnet", "x.dll"]` (exec form): `dotnet` là **process số 1** (PID 1), nhận thẳng `SIGTERM` của `docker stop` → app tắt êm (đo thật: exit code 0).
- `ENTRYPOINT dotnet x.dll` (shell form): chạy qua `/bin/sh -c`, tín hiệu đến shell chứ không đến app.
- `docker stop` gửi `SIGTERM` (mặc định, đổi bằng `STOPSIGNAL`), chờ hết thời gian ân hạn (mặc định 10 giây) rồi `SIGKILL`.
- Docker / compose chỉ nhìn **exit code**: 0 = tắt bình thường, khác 0 = lỗi → quyết định `restart: on-failure`.

**Ví dụ** (đo thật) — `Program.cs` bọc `app.Run()` trong `try / catch` ghi `Log.Fatal` rồi kết thúc êm → app sập nhưng **`Exited (0)`** → `on-failure` **không** bật lại (`restarts=0`).

**Cú pháp**

```csharp
catch (Exception ex)
{
    Log.Fatal(ex, "Application terminated unexpectedly");
    Environment.ExitCode = 1;   // Docker / Kubernetes biết là lỗi → restart: on-failure bật lại
}
```

Sau khi sửa: `Restarting (1)`, 9 lần khởi động lại trong 30 giây đầu (giãn cách tăng dần).

**Lưu ý** — Không dùng `return 1;`: top-level statements có một `return` giá trị thì mọi nhánh phải trả → `error CS0161: not all code paths return a value`.

→ README [2.A](README.md#a-dockerfile-và-docker-build-buổi-57), [3.D bước 3](README.md#d-viết-composeyaml-cho-tickethub--từng-bước-buổi-58), [4.F](README.md#f-app-nuốt-exception-khi-khởi-động--exit-code-0-buổi-57)

## 9. Docker Compose: cấu trúc và tên

**Là gì** — Một file YAML mô tả **trạng thái mong muốn** của cả hệ thống; `docker compose up` tạo / cập nhật cho khớp, chỉ tạo lại container có cấu hình **thay đổi**.

| | `docker run` từng cái | Docker Compose |
|---|---|---|
| Cấu hình | Trong lệnh (dễ gõ sai, khó chia sẻ) | Trong `compose.yaml`, commit cùng code |
| Network | Tự `docker network create` | Tự tạo network riêng cho project |
| Thứ tự khởi động | Tự nhớ | `depends_on` |
| Sửa cấu hình | Xóa container, gõ lại | Sửa file, `up -d` lại |
| Dọn | `docker rm` từng cái | `docker compose down` |

**Cú pháp**

```yaml
services:                 # mỗi service = một (hoặc nhiều) container cùng cấu hình
  db:
    image: postgres:18-alpine          # image có sẵn
    environment:                       # = -e
      POSTGRES_DB: tickethub
    ports:                             # = -p  "host:container"
      - "5432:5432"
    volumes:                           # = -v  "volume:đường-dẫn-trong-container"
      - pgdata:/var/lib/postgresql
  api:
    build: { context: ., target: final }   # build từ Dockerfile thay cho image:
    depends_on: [db]
    restart: on-failure
volumes:                  # khai báo named volume
  pgdata:
```

**Lưu ý**
- **Project name** = tên thư mục viết thường (`TicketHub` → `tickethub`) → container `tickethub-db-1`, network `tickethub_default`, volume `tickethub_pgdata`, image `tickethub-api`. Đổi bằng `-p <tên>` hoặc khóa `name:`.
- Tên file chuẩn `compose.yaml`; khóa `version:` **lỗi thời** — bị bỏ qua, cảnh báo `the attribute version is obsolete`.
- YAML: thụt bằng **dấu cách**, không tab; `depends_on: db, redis` là **một chuỗi** (phải `[db, redis]` hoặc `- db`); thụt sai → thành service mới. Kiểm tra: `docker compose config -q`.
- `{ ... }` và `[ ... ]` là cách viết YAML một dòng, tương đương dạng nhiều dòng.

→ README [2.H](README.md#h-docker-compose--khai-báo-thay-vì-gõ-lệnh-buổi-58), [2.I](README.md#i-cấu-trúc-composeyaml-buổi-58), [4.R](README.md#r-yaml-kiểu-dữ-liệu-và-thụt-lề-gặp-khi-làm-buổi-58)

## 10. Network: gọi nhau bằng tên service

**Là gì** — `up` tạo network `<project>_default`, cho mọi service vào; DNS nội bộ của Docker phân giải **tên service** ra IP container.

| Ai gọi Postgres | Địa chỉ | Cần `ports`? |
|---|---|---|
| Container `api` cùng compose | `db:5432` (cổng **trong** container) | Không |
| `dotnet run`, DBeaver trên máy | `localhost:5432` (cổng **host**) | Có (`"5432:5432"`) |
| Container `api` ghi `localhost` | **Chính nó** → không có Postgres → lỗi | — |
| Container gọi dịch vụ chạy trên máy (Identity, FakeGateway) | `host.docker.internal:<cổng>` | — (tới được cả dịch vụ chỉ nghe `127.0.0.1` — đã thử) |

**Ví dụ** (đo thật) — `api` dùng `Host=localhost` như `appsettings.Development.json` → `Up` nhưng `curl` không nhận gì; ~1 phút sau `Exited (0)`, log `Failed to connect to 127.0.0.1:5432 ... Connection refused`.

**Lưu ý**
- `ports` chỉ để **máy host** vào được; service trong cùng compose không cần. Không ai trên máy cần vào DB → bỏ `ports` của `db` (an toàn hơn).
- `localhost` trong container chỉ đúng khi tự hỏi mình (healthcheck `http://localhost:8080/health`).

→ README [2.J](README.md#j-network-của-compose--gọi-nhau-bằng-tên-service-buổi-58), [4.M](README.md#m-dùng-localhost-để-gọi-service-khác-buổi-58)

## 11. Volume: compose tạo hay external

**Là gì** — Khai báo `pgdata:` trơn → compose tạo volume **mới** `<project>_pgdata`, rỗng. Dùng lại volume có sẵn thì khai `name` + `external`.

**Cú pháp**

```yaml
volumes:
  pgdata:
    name: tickethub-pgdata   # tên thật, không thêm tiền tố project
    external: true           # có sẵn: compose không tạo, không xóa
  seqdata:                   # compose tạo và sở hữu
```

| Lệnh | Container + network | Volume compose tạo | Volume `external` |
|---|---|---|---|
| `docker compose stop` | Dừng, giữ | Giữ | Giữ |
| `docker compose down` | **Xóa** | Giữ | Giữ |
| `docker compose down -v` | Xóa | **Xóa** | **Giữ** (compose không sở hữu) |

**Ví dụ** (đo thật)
- Quên `external` → có thêm volume `tickethub_pgdata` rỗng → `relation "events.events" does not exist`; dữ liệu thật vẫn nằm yên trong `tickethub-pgdata`.
- `down -v` với `pgdata` external → `up` lại, dữ liệu **còn** (bảng đánh dấu vẫn còn).
- `external` mà volume chưa có → `external volume "tickethub-seqdata" not found`.

**Lưu ý**
- **Không bao giờ** chạy hai Postgres trên cùng một volume (container `docker run` cũ + compose): Postgres thứ hai vẫn khởi động (đã thử, còn chạy "khôi phục" `redo starts at ...`) → hai process cùng ghi một thư mục dữ liệu. Dừng container cũ trước `up`.
- Image khai báo `VOLUME` (Redis: `/data`) mà container không gắn gì → Docker tự tạo **volume ẩn danh** (tên là chuỗi mã).
- `POSTGRES_PASSWORD(_FILE)` chỉ dùng lúc **khởi tạo** volume rỗng; volume đã có thì mật khẩu cũ vẫn giữ.

→ README [2.K](README.md#k-volume--compose-tự-tạo-hay-dùng-cái-có-sẵn-buổi-58), [3.F](README.md#f-down-có-mất-dữ-liệu-không-buổi-58), [4.K](README.md#k-quên-external--database-rỗng-buổi-58), [4.L](README.md#l-hai-postgres-trên-cùng-một-volume-buổi-58)

## 12. depends_on, healthcheck, restart

**Là gì** — "Container đang chạy" (`Up`) ≠ "app sẵn sàng".

| | Giải quyết | Ghi chú |
|---|---|---|
| `depends_on: [db]` | Thứ tự **start** | Không chờ Postgres nhận kết nối |
| `healthcheck` | Biết app khỏe thật | Lệnh chạy định kỳ **trong** container, exit 0 = khỏe; trạng thái `starting` → `healthy` / `unhealthy` |
| `condition: service_healthy` | Chờ dependency khỏe | Dependency phải có healthcheck |
| `condition: service_completed_successfully` | Chờ job chạy xong với exit 0 | Service chạy một lần (`migrate`) |
| `condition: service_started` | Như `depends_on` trơn | `seq` |
| `restart: on-failure` | Bật lại khi process **thoát với exit ≠ 0** | Không phản ứng với `unhealthy` |

**Cú pháp**

```yaml
  db:
    healthcheck:
      test: ["CMD-SHELL", "pg_isready -U postgres -d tickethub"]   # redis: ["CMD", "redis-cli", "ping"]
      interval: 5s      # bao lâu chạy một lần (mặc định 30s)
      timeout: 3s       # quá = lần đó thất bại (mặc định 30s)
      retries: 10       # thất bại liên tiếp bao nhiêu lần thì unhealthy (mặc định 3)
  api:
    healthcheck:
      test: ["CMD-SHELL", "wget -qO- http://localhost:8080/health || exit 1"]   # alpine có wget (busybox)
      interval: 10s
      timeout: 3s
      retries: 5
      start_period: 20s # thất bại trong 20 giây đầu không tính (mặc định 0s)
    depends_on:
      db:
        condition: service_healthy
```

| `restart` | Khởi động lại khi |
|---|---|
| `no` (mặc định) | Không bao giờ |
| `on-failure[:N]` | Exit code **khác 0** (tối đa N lần nếu ghi) |
| `unless-stopped` | Mọi lần thoát, trừ khi bạn chủ động `stop` |
| `always` | Mọi lần thoát |

**Sơ đồ**

```mermaid
flowchart LR
    db["db: healthy"] --> migrate["migrate: exit 0"]
    migrate -- "service_completed_successfully" --> api["api: start → healthy"]
    redis["redis: healthy"] --> api
    seq["seq: started"] --> api
```

**Ví dụ** (đo thật)
- Có healthcheck: output `up` hiện `Waiting` → `db`, `redis` `Healthy` sau **6,1 giây** → `api` `Started`; `ps` ba dòng `(healthy)`, `api` `(health: starting)` lúc đầu.
- Không healthcheck: `curl /health` ngay sau `up` → `Empty reply` (app chưa mở cổng).
- `docker compose stop db` → `api` **`Up (unhealthy)`**, `RestartCount = 0`; `start db` → ~25 giây sau `api` tự về `(healthy)` (Npgsql mở kết nối mới).

**Lưu ý**
- Docker (không Swarm / Kubernetes) **không** khởi động lại container `unhealthy` — healthcheck chỉ để **báo** và cho `depends_on` chờ.
- `pg_isready` có sẵn trong image Postgres, `redis-cli` trong image Redis.
- `migrate` không bao giờ `healthy` (nó thoát) → dùng `service_healthy` với nó là sai.

→ README [2.L](README.md#l-container-đang-chạy--app-sẵn-sàng--depends_on-và-healthcheck-buổi-58), [2.M](README.md#m-restart--khởi-động-lại-dựa-vào-exit-code-buổi-58), [3.D bước 4](README.md#d-viết-composeyaml-cho-tickethub--từng-bước-buổi-58), [3.E](README.md#e-khi-db-chết-giữa-chừng-buổi-58)

## 13. Cấu hình: biến môi trường, .env, anchor, ghi đè mảng

**Biến môi trường** — ghi đè `appsettings.json`; **`__`** thay `:` của cấp lồng nhau: `ConnectionStrings__TicketHub` = `ConnectionStrings:TicketHub`.

**Ghi đè phần tử mảng** bằng chỉ số: `Serilog:WriteTo` = `[0]` Console, `[1]` File, `[2]` Seq →

```
Serilog__WriteTo__2__Args__serverUrl=http://seq:5341   →   Serilog:WriteTo:2:Args:serverUrl
```

Chỉ đổi đúng một giá trị; cái giá là phụ thuộc **thứ tự** — chèn sink mới lên trước Seq thì `2` trỏ sang sink khác, không báo lỗi.

**`.env`** cạnh `compose.yaml` — compose **tự đọc** để thay `${...}` (biến của shell thắng `.env`).

```yaml
ports: ["${API_PORT:-5280}:8080"]              # :-  không có / rỗng → 5280
password: ${DB_PASSWORD:?thiếu DB_PASSWORD}    # :?  không có → dừng, báo lỗi
```

| | Tác dụng |
|---|---|
| `.env` (của compose) | Thay biến **lúc đọc** `compose.yaml` |
| `env_file:` (của service) | Nạp biến môi trường **vào container** |

`.gitignore` có `.env` → commit `.env.example`. Xem kết quả sau khi thay: `docker compose config`.

**YAML anchor** — viết một lần, dùng nhiều nơi; compose bỏ qua khóa gốc bắt đầu bằng `x-`:

```yaml
x-app-env: &app-env                 # khai báo
  ConnectionStrings__Redis: redis:6379
  PaymentGateway__BaseUrl: http://host.docker.internal:5118
services:
  migrate:
    environment: *app-env           # dùng nguyên
  api:
    environment:
      <<: *app-env                  # gộp rồi thêm / ghi đè
      Serilog__WriteTo__2__Args__serverUrl: http://seq:5341
```

**Ví dụ** (đo thật)
- Seq trong compose nhưng `api` còn gửi `http://localhost:5341` → log không lên Seq, sink lỗi **im lặng**; thêm biến `serverUrl` → Seq nhận log (`MachineName` = id container).
- Biến Serilog đặt trong `x-app-env` (cả `migrate` dùng) → `migrate` exit 1: `No Serilog:Using configuration section is defined ... published as single-file` → `api` không start. Cấu hình chung chỉ chứa thứ **cả hai** cần.

→ README [2.O](README.md#o-ghi-đè-phần-tử-trong-mảng-cấu-hình-bằng-biến-môi-trường-buổi-59), [2.Q](README.md#q-env-và---cấu-hình-thay-đổi-theo-máy-buổi-59), [2.R](README.md#r-cấu-hình-dùng-chung--yaml-anchor-buổi-59), [3.G bước 1, 3, 4](README.md#g-từng-bước-buổi-59)

## 14. Secrets

**Là gì** — Biến môi trường không phải chỗ cho mật khẩu. Compose `secrets:` gắn file vào `/run/secrets/<tên>` trong container.

| Cách | Lộ ở đâu |
|---|---|
| `environment:` trong `compose.yaml` | Git (file đã commit), `docker inspect`, `docker compose config` |
| `.env` + `${...}` | Không lên git, nhưng vẫn thành biến môi trường → `inspect`, process con, log lỗi in env |
| **Docker secret** | Chỉ là file `/run/secrets/<tên>` trong container; `inspect` / `config` chỉ thấy **đường dẫn** |

**Cú pháp**

```yaml
services:
  db:
    environment:
      POSTGRES_PASSWORD_FILE: /run/secrets/postgres_password   # image Postgres đọc mật khẩu từ file
    secrets: [postgres_password]
  api:
    secrets:
      - source: tickethub_connection
        target: ConnectionStrings__TicketHub    # tên file trong /run/secrets = key cấu hình
secrets:
  postgres_password: { file: ./secrets/postgres_password.txt }       # secrets/ trong .gitignore
  tickethub_connection: { file: ./secrets/tickethub_connection.txt }
```

```csharp
// Ngay sau CreateBuilder. Thêm sau các nguồn mặc định → thắng biến môi trường.
// optional: true → dotnet run trên Windows (không có /run/secrets) vẫn chạy.
builder.Configuration.AddKeyPerFile("/run/secrets", optional: true);
```

**Ví dụ** (đo thật) — trước: `docker inspect tickethub-api-1` có dòng `ConnectionStrings__TicketHub=...Password=<mật-khẩu>`; sau: không còn dòng nào chứa mật khẩu (`grep -ci password` → 0), `/health` vẫn `Healthy`, `migrate` vẫn `Done.`.

**Lưu ý**
- `AddKeyPerFile`: **tên file = key**, **nội dung = value**, `__` trong tên file = `:`. Provider nằm trong shared framework ASP.NET Core; thêm `PackageReference` riêng (`Microsoft.Extensions.Configuration.KeyPerFile`) thì .NET 10 cảnh báo `NU1510`.
- File secret **không** xuống dòng cuối file (ký tự xuống dòng thành một phần giá trị).
- Compose không dùng Swarm: secret là bind mount từ file **thường** trên máy → giá trị là không lên repo, không lộ qua `inspect`, đổi chỗ lưu (vault, Kubernetes Secret) mà app không đổi code.
- Thêm `secrets/` vào `.gitignore` **trước** khi tạo file (lịch sử git giữ mãi).

→ README [2.S](README.md#s-biến-môi-trường-không-phải-chỗ-cho-secret--docker-secrets-buổi-59), [3.G bước 5](README.md#g-từng-bước-buổi-59), [4.W](README.md#w-secret-trong-biến-môi-trường--trong-repo-buổi-59)

## 15. Migration trong container: EF Core bundle

**Là gì** — Máy mới `compose up` → DB trống → API lỗi `relation ... does not exist`. Cần chạy migration trong container, không cần SDK / `dotnet-ef` trên máy.

| Cách | Ưu | Nhược |
|---|---|---|
| `Database.Migrate()` lúc API khởi động | Một dòng code | Nhiều instance cùng migrate; API giữ quyền sửa schema |
| Image SDK chạy `dotnet ef database update` | Quen thuộc | Image ~1,3GB, chứa source + SDK |
| **Migration bundle** + service `migrate` | Một file chạy được, chạy **một lần** trước API, không cần SDK | Mỗi DbContext một bundle; build lâu hơn |

**Cú pháp**

```dockerfile
FROM build AS migrations-build
RUN dotnet tool install --global dotnet-ef --version 10.0.14
ENV PATH="$PATH:/root/.dotnet/tools"
RUN dotnet ef migrations bundle -p src/Modules/Events/TicketHub.Events.Infrastructure -s src/TicketHub.Api \
        -c EventsDbContext -r linux-musl-x64 -o /bundles/events
# ... booking, payment (nối bằng &&)

FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine AS migrate
WORKDIR /bundles
COPY --from=migrations-build /bundles .
USER $APP_UID
ENTRYPOINT ["sh", "-c", "./events && ./booking && ./payment"]
```

```yaml
  migrate:
    build: { context: ., target: migrate }
    depends_on: { db: { condition: service_healthy } }
  api:
    build: { context: ., target: final }          # bắt buộc: stage cuối file là migrate
    depends_on: { migrate: { condition: service_completed_successfully } }
```

**Ví dụ** (đo thật)
- Build stage migration ~100 giây. `migrate` → `Exited (0)`, log ba dòng `Done.`; chạy lại vẫn `Done.` (đã áp dụng thì bỏ qua).
- DB rỗng → `migrate` tạo đủ bảng 3 schema (events 4, booking 4, payment 2) → `api` healthy.
- `api` quên `target` → build stage cuối = `migrate` → `api` chạy migration (image có `Entrypoint ["sh","-c","./events && ./booking && ./payment"]`).

**Lưu ý**
- `-r linux-musl-x64` bắt buộc khi chạy trên Alpine (SDK là glibc): thiếu → `sh: ./events: not found` dù `ls` thấy file. `--self-contained` cũng chạy nhưng image 630MB thay vì 352MB.
- Bundle **chạy `Program.cs` của Api** để dựng `DbContext` → cần đủ cấu hình như API (thiếu → `Unable to create a 'DbContext'`), nhưng cấu hình thừa cũng hỏng (Serilog trong file đơn — [13](#13-cấu-hình-biến-môi-trường-env-anchor-ghi-đè-mảng)).
- Migration hỏng → `migrate` exit 1 → API không start trên schema dở dang (`service "migrate" didn't complete successfully: exit 1`).

→ README [2.P](README.md#p-migration-trong-container--ef-core-migration-bundle-buổi-59), [3.G bước 2](README.md#g-từng-bước-buổi-59), [4.S](README.md#s-thêm-stage-vào-dockerfile-quên-target-buổi-59), [4.T](README.md#t-bundle-build-cho-sai-hệ-điều-hành-buổi-59), [4.U](README.md#u-bundle-cần-đủ-cấu-hình-của-programcs-buổi-59)

## 16. Issuer khác địa chỉ metadata: gọi Identity trên máy từ container

**Là gì** — JwtBearer tải `/.well-known/openid-configuration` → lấy `issuer` và `jwks_uri` → tải khóa ký → so chữ ký + `iss` trong token. Mặc định metadata = `Authority + /.well-known/...`.

| | Giá trị | Vai trò |
|---|---|---|
| `Identity:Authority` | `https://localhost:7026/` | **Issuer** — phải khớp `iss` trong token |
| `Identity:MetadataAddress` | `https://host.docker.internal:7026/.well-known/openid-configuration` | Địa chỉ container **gọi được** |
| `Identity:AcceptAnyServerCertificate` | `"true"` — **chỉ máy dev** | Chứng chỉ dev (cấp cho `localhost`) không hợp lệ từ container |

**Cú pháp** (`AuthExtensions.cs`)

```csharp
var metadataAddress = configuration["Identity:MetadataAddress"];
if (!string.IsNullOrEmpty(metadataAddress))
{
    options.MetadataAddress = metadataAddress;
}

// CHỈ cho máy dev: chứng chỉ dev của Identity không hợp lệ khi gọi từ container
if (configuration.GetValue<bool>("Identity:AcceptAnyServerCertificate"))
{
    options.BackchannelHttpHandler = new HttpClientHandler
    {
        ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
    };
}
```

**Sơ đồ**

```mermaid
sequenceDiagram
    participant C as Client
    participant A as api (container)
    participant I as Identity (máy host :7026)
    C->>A: GET /api/orders/{id} + Bearer token (iss = https://localhost:7026/)
    A->>I: GET https://host.docker.internal:7026/.well-known/openid-configuration
    I-->>A: issuer = https://localhost:7026/, jwks_uri = https://host.docker.internal:7026/.well-known/jwks
    A->>I: GET jwks_uri
    I-->>A: khóa ký
    A->>A: kiểm chữ ký + iss + aud
    A-->>C: 404 (đã xác thực, đơn không tồn tại)
```

**Ví dụ** (đo thật)

| Cấu hình | Có token | Không token |
|---|---|---|
| Chỉ `Authority` | 401 | 401 |
| + `MetadataAddress` | 401 | 401 |
| + `AcceptAnyServerCertificate: "true"` | **404** — đã xác thực | 401 |

Hai lần 401 đều log `IDX10204: Unable to validate issuer. validationParameters.ValidIssuer is null or whitespace ...` (bật `Serilog__MinimumLevel__Override__Microsoft.AspNetCore: Information` mới thấy). Lần 1: `localhost` là container; lần 2: `certificate verify failed`.

**Lưu ý**
- IDX10204 nghe như sai issuer nhưng gốc thường là **không tải được metadata** → kiểm tra từ trong container: `wget -qO- https://host.docker.internal:7026/.well-known/openid-configuration`.
- Đổi `Authority` sang `host.docker.internal` thì không khớp `iss = https://localhost:7026/` → phải tách **giá trị để so** (Authority) và **địa chỉ để gọi** (MetadataAddress).
- `DangerousAcceptAnyServerCertificateValidator` ngoài máy dev = ai cũng giả làm Identity được → chỉ bật qua cờ **chỉ có trong compose máy dev**.

→ README [2.T](README.md#t-issuer--địa-chỉ-lấy-metadata--api-trong-container-nối-identity-trên-máy-buổi-59), [3.G bước 6](README.md#g-từng-bước-buổi-59), [4.X](README.md#x-idx10204-unable-to-validate-issuer-khi-chạy-container-buổi-59), [4.Y](README.md#y-bỏ-qua-kiểm-chứng-chỉ-ở-nơi-không-phải-máy-dev-buổi-59)

---

## 17. Dockerfile mẫu (TicketHub)

```dockerfile
# syntax=docker/dockerfile:1
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/TicketHub.Api/TicketHub.Api.csproj src/TicketHub.Api/
# ... một dòng COPY cho mỗi .csproj (giữ cấu trúc thư mục)
RUN dotnet restore ./src/TicketHub.Api/TicketHub.Api.csproj
COPY src/ ./src/
RUN dotnet publish ./src/TicketHub.Api/TicketHub.Api.csproj \
    -c Release \
    -o /app \
    --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine AS final
RUN apk add --no-cache tzdata            # Alpine không có múi giờ; trước USER (cần root)
WORKDIR /app
COPY --from=build /app .
RUN mkdir logs && chown $APP_UID logs    # user app ghi được logs/
USER $APP_UID
ENTRYPOINT ["dotnet", "TicketHub.Api.dll"]

# + stage migrations-build / migrate — mục 15
```

## 18. compose.yaml mẫu (TicketHub, buổi 59)

Bản lời giải buổi 59. Repo hiện tại đã thêm Notification, RabbitMQ, Kafka, gateway (các mục sau).

```yaml
x-app-env: &app-env
  ConnectionStrings__Redis: redis:6379
  PaymentGateway__BaseUrl: http://host.docker.internal:5118
  Identity__Authority: https://localhost:7026/
  Identity__Audience: tickethub-api
  Identity__MetadataAddress: https://host.docker.internal:7026/.well-known/openid-configuration
  Identity__AcceptAnyServerCertificate: "true"   # chỉ máy dev

services:
  db:
    image: postgres:18-alpine
    environment:
      POSTGRES_PASSWORD_FILE: /run/secrets/postgres_password
      POSTGRES_DB: tickethub
    secrets: [postgres_password]
    ports: ["5432:5432"]
    volumes: [pgdata:/var/lib/postgresql]
    healthcheck: { test: ["CMD-SHELL", "pg_isready -U postgres -d tickethub"], interval: 5s, timeout: 3s, retries: 10 }

  redis:
    image: redis:8-alpine
    ports: ["6379:6379"]
    healthcheck: { test: ["CMD", "redis-cli", "ping"], interval: 5s, timeout: 3s, retries: 10 }

  seq:
    image: datalust/seq:latest
    environment:
      ACCEPT_EULA: "Y"
      SEQ_FIRSTRUN_NOAUTHENTICATION: "true"
    ports: ["8081:80", "5341:5341"]
    volumes: [seqdata:/data]

  migrate:
    build: { context: ., target: migrate }
    environment: *app-env
    secrets:
      - source: tickethub_connection
        target: ConnectionStrings__TicketHub
    depends_on:
      db: { condition: service_healthy }

  api:
    build: { context: ., target: final }
    ports: ["${API_PORT:-5280}:8080"]
    environment:
      <<: *app-env
      Serilog__WriteTo__2__Args__serverUrl: http://seq:5341
    secrets:
      - source: tickethub_connection
        target: ConnectionStrings__TicketHub
    depends_on:
      migrate: { condition: service_completed_successfully }
      redis: { condition: service_healthy }
      seq: { condition: service_started }
    restart: on-failure
    healthcheck:
      test: ["CMD-SHELL", "wget -qO- http://localhost:8080/health || exit 1"]
      interval: 10s
      timeout: 3s
      retries: 5
      start_period: 20s

secrets:
  postgres_password: { file: ./secrets/postgres_password.txt }
  tickethub_connection: { file: ./secrets/tickethub_connection.txt }

volumes:
  pgdata: { name: tickethub-pgdata, external: true }
  seqdata:
```

→ README [3.H](README.md#h-bản-composeyaml-hoàn-chỉnh-tham-khảo-sau-khi-làm-buổi-59)

## 19. Một lệnh trên máy mới và kết quả đo

**Chuẩn bị một lần** (thứ nằm ngoài compose):
1. `docker volume create tickethub-pgdata` (volume `external`).
2. Chép `.env.example` → `.env`.
3. Tạo các file trong `secrets/` theo mẫu (không có trong repo, không xuống dòng cuối file).
4. Identity (7026) và FakeGateway (5118) chạy trên máy — chỉ cần cho đăng nhập / thanh toán.

```cmd
docker compose up -d --build
docker compose ps -a
```

| Buổi | Kết quả đo thật |
|---|---|
| 57 | Image `tickethub-api` **205MB** (alpine + tzdata), `/health` 200, file log thuộc user `app` |
| 58 | Ba dòng `(healthy)`; `db`, `redis` `Healthy` sau 6,1 giây rồi `api` mới start; `/api/events` trả 2 sự kiện `Published` (bảng có 6) |
| 59 | `migrate` `Exited (0)`, `api` / `db` / `redis` `(healthy)`, Seq nhận 40 log, gọi bằng token → 404 (đã xác thực); trên volume rỗng lệnh `up` mất 6 giây |

**Gặp khi làm (buổi 59):** `ports: - ${API_PORT:-5280}` thiếu `:8080` → mở nhầm cổng ra cổng ngẫu nhiên; `depends_on: migrate: condition: service_healthy` → sai; `curl -w "%{http_code}`n"` trong PowerShell 5.1 tách tham số → thêm dòng `000`.

→ README [2.U](README.md#u-một-lệnh-cần-gì-sẵn-trên-máy-buổi-59), [3.G bước 7](README.md#g-từng-bước-buổi-59)

---

## 20. Lệnh Dockerfile (đầy đủ)

| Lệnh | Làm gì | Ghi chú |
|---|---|---|
| `FROM <image> [AS ten]` | Image nền, bắt đầu stage | Nhiều `FROM` = multi-stage |
| `ARG ten[=mặc định]` | Biến **lúc build** (`--build-arg ten=...`) | Không nằm trong image lúc chạy; `ARG` trước `FROM` đầu tiên phải khai lại trong stage mới dùng được |
| `ENV ten=giá-trị` | Biến môi trường build + chạy | Lưu trong image, `docker inspect` thấy → không để secret |
| `WORKDIR /path` | Thư mục làm việc, tự tạo | Thư mục tạo ra thuộc root |
| `COPY [--from=stage] nguồn đích` | Chép từ context / stage / image khác | `--chown=` để đổi chủ |
| `ADD nguồn đích` | Như `COPY` + nhận URL, Git, tự giải nén tar cục bộ | Dùng `COPY` trừ khi cần tính năng thêm |
| `RUN lệnh` | Chạy lúc build, kết quả thành layer | Gộp lệnh bằng `&&` để ít layer |
| `USER uid` | User cho lệnh sau và lúc chạy | `$APP_UID` (1654) trong image .NET 8+ |
| `EXPOSE 8080` | Ghi chú cổng | Không mở cổng ra host |
| `ENTRYPOINT ["exe", "arg"]` | Chương trình chạy khi start | Exec form → PID 1 nhận tín hiệu |
| `CMD ["arg"]` | Lệnh / tham số **mặc định** | Có `ENTRYPOINT` exec form → `CMD` là tham số nối sau; `docker run image <x>` thay `CMD` |
| `HEALTHCHECK CMD lệnh` | Healthcheck trong image | Mặc định `--interval=30s --timeout=30s --start-period=0s --start-interval=5s --retries=3` |
| `VOLUME /data` | Điểm gắn volume | Không gắn gì → volume ẩn danh |
| `LABEL k=v` | Metadata | |
| `STOPSIGNAL SIGTERM` | Tín hiệu `docker stop` gửi | Mặc định `SIGTERM` |
| `SHELL ["sh", "-c"]` | Shell cho shell form | |
| `# syntax=docker/dockerfile:1` | Dòng đầu: chọn frontend BuildKit | |

## 21. Lệnh docker CLI

| Lệnh | Làm gì |
|---|---|
| `docker build -t ten .` | Build image từ context `.` |
| `docker build --progress=plain -t ten .` | Thấy từng bước, dòng `CACHED` |
| `docker build --target migrate -t ten .` | Build tới stage chỉ định |
| `docker build --no-cache -t ten .` | Bỏ qua cache |
| `docker image ls ten` | Kích thước (CONTENT SIZE / DISK USAGE) |
| `docker run --rm --name x -p 5280:8080 -e K=V ten` | Chạy, map cổng host:container, biến môi trường, xóa khi dừng |
| `docker run -d ...` | Chạy nền |
| `docker ps -a` | Container kể cả đã thoát |
| `docker logs -f x` | Log (stdout / stderr) |
| `docker exec -it x sh` | Vào shell (alpine có `sh`; chiseled không) |
| `docker exec x sh -c "id; ls -la /app/logs"` | Chạy lệnh một lần |
| `docker inspect x --format '{{.State.ExitCode}}'` | Exit code |
| `docker inspect x --format "{{range .Config.Env}}{{println .}}{{end}}"` | Biến môi trường (lộ secret nếu để ở đây) |
| `docker stop x` | `SIGTERM`, hết ân hạn (mặc định 10 giây) → `SIGKILL` |
| `docker volume ls` / `create` / `rm` | Quản lý volume |
| `docker system df` | Dung lượng image / container / volume / cache |
| `docker image prune` / `docker builder prune` | Dọn image lơ lửng / build cache |

## 22. Lệnh docker compose

| Lệnh | Làm gì |
|---|---|
| `docker compose up -d` | Tạo / cập nhật, chạy nền tất cả service |
| `docker compose up -d --build` | Build lại image (service có `build:`) rồi chạy |
| `docker compose up -d db redis` | Chỉ vài service |
| `docker compose ps` / `ps -a` | Trạng thái, `(healthy)`; `-a` kể cả đã thoát (`Exited (0)`) |
| `docker compose logs -f api` | Theo dõi log một service |
| `docker compose exec db psql -U postgres -d tickethub` | Chạy lệnh trong container đang chạy |
| `docker compose config` | File sau khi thay biến, gộp anchor (secret chỉ hiện đường dẫn) |
| `docker compose config -q` | Chỉ kiểm tra hợp lệ (không in gì = OK) |
| `docker compose stop` / `start` | Dừng / chạy lại, giữ container |
| `docker compose restart api` | Khởi động lại một service |
| `docker compose down` | Xóa container + network, giữ volume |
| `docker compose down -v` | Xóa thêm volume compose tạo (không đụng `external`) |
| `docker compose -p ten ...` | Đặt project name khác tên thư mục |
| `docker compose -f compose.yaml -f compose.override.yaml up` | Ghép nhiều file (`compose.override.yaml` được đọc tự động nếu có) |

## 23. Khóa compose.yaml hay dùng và mặc định

| Khóa | Ý nghĩa | Mặc định / ghi chú |
|---|---|---|
| `name:` (gốc) | Project name | Tên thư mục viết thường |
| `image:` | Image có sẵn | |
| `build: { context, dockerfile, target }` | Build từ Dockerfile | Không `target` → stage cuối |
| `ports: ["host:container"]` | Mở cổng ra host | Không cần cho gọi trong network |
| `environment:` | Biến môi trường | Lộ qua `inspect` |
| `env_file:` | Nạp biến từ file vào container | Khác `.env` của compose |
| `volumes:` | Gắn volume / bind mount | |
| `depends_on:` + `condition` | Thứ tự start / chờ | `service_started` · `service_healthy` · `service_completed_successfully` |
| `healthcheck: { test, interval, timeout, retries, start_period }` | Kiểm tra sức khỏe | 30s · 30s · 3 · 0s (như Dockerfile) |
| `restart:` | Chính sách khởi động lại | `no` |
| `secrets:` (service) | Gắn secret vào `/run/secrets/<target>` | Ngắn: `[ten]`; dài: `source` + `target` |
| `secrets:` (gốc) | Khai báo secret | `file: ./secrets/x.txt` |
| `volumes:` (gốc) | Khai báo volume | `name` + `external: true` để dùng cái có sẵn |
| `networks:` (gốc) | Khai báo / cấu hình network | Mặc định `<project>_default` |
| `x-...` (gốc) | Khối dùng chung cho anchor | Compose bỏ qua |
| `stop_grace_period:` | Thời gian chờ sau `SIGTERM` | 10s |
| `profiles:` | Chỉ chạy service khi bật profile | |
| `version:` | — | **Lỗi thời**, bỏ đi |

## 24. Bảng chọn nhanh

**Chỗ để cấu hình**

| Loại giá trị | Để ở |
|---|---|
| Không đổi giữa các máy, không bí mật | `appsettings.json` trong image |
| Đổi theo máy (cổng, URL) | `.env` + `${VAR:-mặc định}` |
| Dùng chung nhiều service | `x-...` + anchor |
| Mật khẩu, connection string | Docker secret + `AddKeyPerFile` (production: vault / Kubernetes Secret) |

**Chọn image final**

| Cần | Chọn |
|---|---|
| Ít bất ngờ nhất, không quan tâm kích thước | `aspnet:10.0` |
| Nhỏ, vẫn có shell để gỡ lỗi | `aspnet:10.0-alpine` (+ tzdata, invariant, musl) — TicketHub |
| Nhỏ, ít lỗ hổng nhất, production đã ổn định | `aspnet:10.0-noble-chiseled` (+ copy zoneinfo nếu cần) |
| Cần múi giờ + ICU mà không shell | `aspnet:10.0-noble-chiseled-extra` |

## 25. Bẫy hay gặp

| Triệu chứng | Nguyên nhân | Cách sửa | README |
|---|---|---|---|
| `MSB4018 ... Unable to find fallback package folder 'C:\...'`; context to | Thiếu `.dockerignore` → `obj/` Windows đè lên | `.dockerignore` với `**/bin/`, `**/obj/` | [4.A](README.md#a-không-có-dockerignore-buổi-57) |
| Sửa một dòng `.cs` là tải lại toàn bộ package | `COPY . .` trước `restore` | `.csproj` → `restore` → code → `publish --no-restore` | [4.B](README.md#b-copy---trước-restore-buổi-57) |
| `NETSDK1004: Assets file ... not found` | Project mới thiếu dòng `COPY .csproj` | Thêm dòng `COPY` cho project đó | [4.B](README.md#b-copy---trước-restore-buổi-57) |
| `TimeZoneNotFoundException`, build vẫn xanh | Alpine / Chiseled không có tzdata | `apk add --no-cache tzdata` / copy zoneinfo; chạy thử sau khi đổi nền | [4.C](README.md#c-image-nhỏ-thiếu-thứ-app-cần-buổi-57) |
| Không có file log, không báo lỗi | User non-root không ghi được thư mục của root | `mkdir` + `chown $APP_UID` trước `USER`; hoặc log ra console | [4.D](README.md#d-ghi-file-khi-chạy-bằng-user-không-phải-root-buổi-57) |
| `Connection string 'TicketHub' is missing`; `/swagger` 404 | Container là `Production` | Truyền `-e` / `environment` (`__`) | [4.E](README.md#e-quên-container-là-production-và-localhost-là-chính-nó-buổi-57) |
| Sập nhưng `Exited (0)`, `restarts=0` | `catch` nuốt exception | `Environment.ExitCode = 1` | [4.F](README.md#f-app-nuốt-exception-khi-khởi-động--exit-code-0-buổi-57), [4.O](README.md#o-app-sập-trả-exit-code-0-buổi-58) |
| Image > 1GB; build hôm nay khác hôm qua | Chạy bằng image SDK / tag `latest` | Multi-stage, final `aspnet`, tag ghi rõ | [4.G](README.md#g-chạy-bằng-image-sdk--tag-latest-buổi-57) |
| `logs/`, `*.user` ở thư mục con vẫn lọt vào image | Viết `.dockerignore` như `.gitignore` | `**/logs/`, `**/*.user` | [4.H](README.md#h-viết-dockerignore-như-gitignore-buổi-57) |
| `MSB1008: Only one project can be specified` | `\` đặt giữa dòng | `\` là ký tự cuối dòng | [4.I](README.md#i-dấu--nối-dòng-đặt-giữa-dòng-buổi-57) |
| `Cannot load library libgssapi_krb5.so.2` | Npgsql thử GSS, image không có thư viện | Bỏ qua, hoặc `GSS Encryption Mode=Disable` | [4.J](README.md#j-dòng-cannot-load-library-libgssapi_krb5so2-lúc-khởi-động-buổi-57) |
| DB rỗng, `relation ... does not exist` | Quên `external` → compose tạo volume mới | `name` + `external: true` | [4.K](README.md#k-quên-external--database-rỗng-buổi-58) |
| Postgres thứ hai vẫn start trên volume đang dùng | Container cũ và compose cùng gắn volume | Dừng container cũ trước `up` | [4.L](README.md#l-hai-postgres-trên-cùng-một-volume-buổi-58) |
| `Failed to connect to 127.0.0.1:5432`, API treo ~1 phút | `localhost` trong container là chính nó | Tên service (`db`), `host.docker.internal` | [4.M](README.md#m-dùng-localhost-để-gọi-service-khác-buổi-58) |
| `Up` nhưng `Empty reply from server` | `depends_on` trơn không chờ sẵn sàng | `healthcheck` + `service_healthy` | [4.N](README.md#n-depends_on-trơn-tưởng-là-chờ-sẵn-sàng-buổi-58) |
| `Up (unhealthy)` mãi, không restart | Docker không thay container unhealthy | App tự phục hồi kết nối; Kubernetes / Swarm mới thay | [4.P](README.md#p-tưởng-docker-tự-khởi-động-lại-container-unhealthy-buổi-58) |
| Mất database sau `down -v` | Volume do compose tạo | Dữ liệu quý → volume `external` | [4.Q](README.md#q-down--v-thói-quen-buổi-58) |
| `must be a array`; `services.healthcheck additional properties ... not allowed` | YAML sai kiểu / thụt lề | `[db, redis]`; thụt đúng; `docker compose config -q` | [4.R](README.md#r-yaml-kiểu-dữ-liệu-và-thụt-lề-gặp-khi-làm-buổi-58) |
| API chạy migration rồi thoát / `Restarting` | Thêm stage, `api` quên `target` | `target: final` | [4.S](README.md#s-thêm-stage-vào-dockerfile-quên-target-buổi-59) |
| `sh: ./events: not found` dù có file | Bundle build cho glibc, chạy trên musl | `-r linux-musl-x64` | [4.T](README.md#t-bundle-build-cho-sai-hệ-điều-hành-buổi-59) |
| `Unable to create a 'DbContext'`; `No Serilog:Using ... single-file` | Bundle thiếu / thừa cấu hình | `migrate` nhận đúng bộ cấu hình chung | [4.U](README.md#u-bundle-cần-đủ-cấu-hình-của-programcs-buổi-59) |
| Ghi đè nhầm sink, không lỗi | Chỉ số mảng trong biến môi trường | Ghi chú thứ tự mảng / sink dạng object có tên | [4.V](README.md#v-chỉ-số-mảng-trong-biến-môi-trường-buổi-59) |
| Mật khẩu thấy trong `docker inspect` / git | Secret trong `environment` / repo | Docker secret, `.gitignore` trước khi tạo file | [4.W](README.md#w-secret-trong-biến-môi-trường--trong-repo-buổi-59) |
| 401 `IDX10204: Unable to validate issuer` dù token đúng | Không tải được metadata (`localhost`, chứng chỉ) | `MetadataAddress` qua `host.docker.internal`; kiểm bằng `wget` từ container | [4.X](README.md#x-idx10204-unable-to-validate-issuer-khi-chạy-container-buổi-59) |
| Token giả vẫn qua | Bỏ kiểm chứng chỉ ngoài máy dev | Cờ chỉ có trong compose máy dev | [4.Y](README.md#y-bỏ-qua-kiểm-chứng-chỉ-ở-nơi-không-phải-máy-dev-buổi-59) |
| `external volume "..." not found` | Khai `external` cho volume chưa tạo | `docker volume create` trước, hoặc để compose tự tạo | [3.G](README.md#g-từng-bước-buổi-59) |

## 26. Câu hỏi phỏng vấn

1. **Image và container khác nhau thế nào? Container khác máy ảo ở đâu?** Image là khuôn chỉ đọc nhiều layer; container là instance đang chạy + một lớp ghi. Container dùng chung kernel host, chỉ cô lập process / file / mạng → nhẹ, start nhanh; VM có OS riêng. → [1](#1-image-container-layer)
2. **`RUN`, `CMD`, `ENTRYPOINT` khác nhau thế nào?** `RUN` chạy lúc build, thành layer. `ENTRYPOINT` là chương trình chạy khi start. `CMD` là lệnh / tham số mặc định, bị thay bởi `docker run image <x>`; có `ENTRYPOINT` exec form thì `CMD` là tham số nối sau. → [20](#20-lệnh-dockerfile-đầy-đủ)
3. **Vì sao `ENTRYPOINT` nên viết dạng mảng JSON?** App là PID 1, nhận `SIGTERM` của `docker stop` → tắt êm; dạng chuỗi chạy qua `sh -c`, tín hiệu đến shell, hết 10 giây bị `SIGKILL`. → [8](#8-process-số-1-tín-hiệu-và-exit-code)
4. **`COPY` và `ADD`? `ARG` và `ENV`?** `ADD` thêm URL / Git / tự giải nén tar — mặc định dùng `COPY`. `ARG` chỉ lúc build; `ENV` còn trong image lúc chạy (và `inspect` thấy). → [20](#20-lệnh-dockerfile-đầy-đủ)
5. **`EXPOSE 8080` có mở cổng ra máy không?** Không, chỉ là ghi chú; cần `-p 5280:8080` / `ports:`. → [2](#2-dockerfile-các-lệnh-cơ-bản)
6. **Layer cache hoạt động thế nào? Viết Dockerfile .NET sao cho build nhanh?** Lệnh đầu tiên thay đổi và mọi lệnh sau chạy lại. `COPY .csproj` → `restore` → `COPY src/` → `publish --no-restore`; TicketHub sửa `.cs` build lại 16 giây thay vì 40. → [4](#4-layer-cache-thứ-tự-lệnh-là-tốc-độ-build)
7. **Multi-stage build là gì? Lợi ích?** Nhiều `FROM`, stage cuối chỉ `COPY --from=build` kết quả publish → nhỏ, không SDK / source, ít bề mặt tấn công. TicketHub 2,12GB → 205MB. → [5](#5-multi-stage-build)
8. **Giảm kích thước image .NET thế nào?** Multi-stage; final `aspnet` (không `sdk`); biến thể alpine / chiseled; `.dockerignore`; gộp `RUN`. Đổi lại phải chạy thử: thiếu tzdata / ICU, musl. → [6](#6-image-net-loại-và-biến-thể)
9. **`sdk`, `aspnet`, `runtime`, `runtime-deps` dùng khi nào? Alpine / chiseled có bẫy gì?** Build / web / console / self-contained. Alpine, chiseled thiếu tzdata, ICU → `TimeZoneNotFoundException` lúc chạy; chiseled không shell. → [6](#6-image-net-loại-và-biến-thể)
10. **Vì sao chạy container bằng user không phải root?** Bị chiếm quyền cũng không sửa được hệ thống trong container. Image .NET 8+ có `$APP_UID` (1654); thư mục cần ghi phải `chown` trước `USER`. → [7](#7-app-trong-container-khác-dotnet-run-ở-đâu)
11. **`.dockerignore` để làm gì?** Loại file khỏi build context (`**/bin/`, `**/obj/`, `.git/`); thiếu thì context to (52,83MB so với 12kB) và `obj/` Windows làm hỏng publish. Mẫu tính từ gốc context. → [3](#3-build-context-và-dockerignore)
12. **App `dotnet run` ổn, vào container lỗi kết nối DB. Kiểm tra gì?** `localhost` là chính container → tên service / `host.docker.internal`; môi trường `Production` → truyền connection string qua `ConnectionStrings__TicketHub`; cổng 8080. → [7](#7-app-trong-container-khác-dotnet-run-ở-đâu), [10](#10-network-gọi-nhau-bằng-tên-service)
13. **Trong compose các container gọi nhau thế nào? `ports` để làm gì?** DNS nội bộ phân giải tên service (`db:5432`); `ports` chỉ cho máy host vào. → [10](#10-network-gọi-nhau-bằng-tên-service)
14. **Giữ dữ liệu thế nào? `down` và `down -v` khác gì?** Volume. `down` giữ volume; `down -v` xóa volume compose tạo, không đụng `external`. → [11](#11-volume-compose-tạo-hay-external)
15. **`depends_on` có đảm bảo DB sẵn sàng không?** Không — chỉ thứ tự start. Cần `healthcheck` + `condition: service_healthy`; job một lần dùng `service_completed_successfully`. → [12](#12-depends_on-healthcheck-restart)
16. **Container `unhealthy` thì Docker có tự restart không?** Không; `restart: on-failure` chỉ khi process thoát với exit ≠ 0. Bẫy: `catch` nuốt exception → exit 0 → sửa `Environment.ExitCode = 1`. Thay container unhealthy là việc của Kubernetes / Swarm. → [12](#12-depends_on-healthcheck-restart), [8](#8-process-số-1-tín-hiệu-và-exit-code)
17. **Chạy EF Core migration khi deploy bằng container?** Không `Database.Migrate()` lúc khởi động (nhiều instance, API giữ quyền schema). Migration bundle trong service `migrate`, API chờ `service_completed_successfully`; Alpine cần `-r linux-musl-x64`. → [15](#15-migration-trong-container-ef-core-bundle)
18. **Quản lý secret trong Docker?** `environment` lộ qua git / `inspect`; `.env` vẫn là biến môi trường; Docker secret là file `/run/secrets/<tên>`, ASP.NET Core đọc bằng `AddKeyPerFile`. Production: Key Vault / Kubernetes Secret. → [14](#14-secrets)
19. **`.env` khác `env_file` thế nào?** `.env` thay `${...}` lúc compose đọc file; `env_file:` nạp biến vào container. → [13](#13-cấu-hình-biến-môi-trường-env-anchor-ghi-đè-mảng)
20. **API trong container báo 401 IDX10204 dù token đúng?** Thường không tải được metadata. Giữ `Authority` khớp `iss`, thêm `MetadataAddress` qua `host.docker.internal`, bỏ kiểm chứng chỉ chỉ ở máy dev. → [16](#16-issuer-khác-địa-chỉ-metadata-gọi-identity-trên-máy-từ-container)

## 27. Nguồn

- Dockerfile reference: https://docs.docker.com/reference/dockerfile/
- Build context và `.dockerignore`: https://docs.docker.com/build/concepts/context/
- Build cache: https://docs.docker.com/build/cache/ · Multi-stage: https://docs.docker.com/build/building/multi-stage/
- Docker CLI: https://docs.docker.com/reference/cli/docker/
- Compose file reference (services, healthcheck, depends_on, restart, secrets, volumes): https://docs.docker.com/reference/compose-file/ · Biến và `.env`: https://docs.docker.com/compose/how-tos/environment-variables/ · Secrets: https://docs.docker.com/compose/how-tos/use-secrets/ · Startup order: https://docs.docker.com/compose/how-tos/startup-order/
- .NET container images: https://learn.microsoft.com/dotnet/core/docker/container-images · Non-root, cổng 8080: https://learn.microsoft.com/dotnet/core/compatibility/containers/8.0/aspnet-port
- ASP.NET Core trong Docker: https://learn.microsoft.com/aspnet/core/host-and-deploy/docker/
- Configuration (biến môi trường `__`, Key-per-file): https://learn.microsoft.com/aspnet/core/fundamentals/configuration/
- EF Core migration bundle: https://learn.microsoft.com/ef/core/managing-schemas/migrations/applying#bundles
- Image .NET trên MCR / Docker Hub: https://hub.docker.com/r/microsoft/dotnet-aspnet
