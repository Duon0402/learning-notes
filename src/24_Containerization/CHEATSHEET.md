# Containerization — Docker cho ASP.NET Core — Sổ tay tra cứu (Mục 24)

> Ôn nhanh: lý thuyết ngắn, cú pháp, ví dụ, sơ đồ. Bài học chi tiết và kết quả đo: [README.md](README.md). Code thật: repo `D:\MyData\MyProjects\TicketHub` (`Dockerfile`, `compose.yaml`, `.env.example`).
>
> Phiên bản: .NET 10, Docker Desktop 29.7, Docker Compose v5.3.1. Docker cơ bản (image, container, volume, network): [mục 12](../12_Docker/CHEATSHEET.md).

## Mục lục

- [1. Dockerfile: các lệnh cơ bản](#1-dockerfile-các-lệnh-cơ-bản)
- [2. Build context và .dockerignore](#2-build-context-và-dockerignore)
- [3. Layer và cache](#3-layer-và-cache)
- [4. Multi-stage build](#4-multi-stage-build)
- [5. Image .NET: loại và biến thể](#5-image-net-loại-và-biến-thể)
- [6. App trong container khác dotnet run ở đâu](#6-app-trong-container-khác-dotnet-run-ở-đâu)
- [7. Dockerfile mẫu (TicketHub)](#7-dockerfile-mẫu-tickethub)
- [8. Docker Compose: cấu trúc và tên](#8-docker-compose-cấu-trúc-và-tên)
- [9. Network: gọi nhau bằng tên service](#9-network-gọi-nhau-bằng-tên-service)
- [10. Volume: compose tạo hay external](#10-volume-compose-tạo-hay-external)
- [11. depends_on, healthcheck, restart](#11-depends_on-healthcheck-restart)
- [12. Lệnh compose hay dùng](#12-lệnh-compose-hay-dùng)
- [13. Migration trong container: EF Core bundle](#13-migration-trong-container-ef-core-bundle)
- [14. Cấu hình: .env, anchor, ghi đè mảng](#14-cấu-hình-env-anchor-ghi-đè-mảng)
- [15. Secrets](#15-secrets)
- [16. Gọi Identity trên máy từ container](#16-gọi-identity-trên-máy-từ-container)
- [17. compose.yaml mẫu (TicketHub)](#17-composeyaml-mẫu-tickethub)
- [18. Bẫy hay gặp](#18-bẫy-hay-gặp)
- [19. Câu hỏi phỏng vấn hay gặp](#19-câu-hỏi-phỏng-vấn-hay-gặp)

---

## 1. Dockerfile: các lệnh cơ bản

Dockerfile = công thức tạo image, chạy từ trên xuống; mỗi lệnh thay đổi file tạo một **layer**.

| Lệnh | Làm gì | Ví dụ |
|---|---|---|
| `FROM ... AS ten` | Image nền; `AS` đặt tên stage | `FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build` |
| `WORKDIR` | `cd` (tự tạo thư mục) | `WORKDIR /src` |
| `COPY` | Chép từ context, hoặc từ stage khác (`--from`) | `COPY --from=build /app .` |
| `RUN` | Chạy lệnh **lúc build** | `RUN apk add --no-cache tzdata` |
| `ENV` | Biến môi trường (build + chạy) | `ENV PATH="$PATH:/root/.dotnet/tools"` |
| `USER` | User chạy app | `USER $APP_UID` |
| `EXPOSE` | Chỉ là ghi chú cổng — vẫn cần `-p` | `EXPOSE 8080` |
| `ENTRYPOINT` | Lệnh chạy **lúc start container** | `ENTRYPOINT ["dotnet", "TicketHub.Api.dll"]` |

- `ENTRYPOINT` dạng **mảng JSON**: app là process số 1, nhận tín hiệu `docker stop` → tắt êm. Dạng chuỗi chạy qua `/bin/sh -c`.
- Nối dòng bằng `\` **ở cuối dòng**. `\ ` giữa dòng → tham số dính dấu cách → `MSB1008: Only one project can be specified`.

## 2. Build context và .dockerignore

`docker build -t ten .` — dấu `.` là **build context**: thư mục gửi cho Docker, chỉ file trong đó mới `COPY` được, Docker tìm `Dockerfile` ở đó.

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

- Khác `.gitignore`: mẫu so **từ gốc context** — `logs/` chỉ loại `./logs`; mọi cấp phải `**/logs/`.
- Thiếu `.dockerignore`: `obj/` build trên Windows đè lên `obj/` restore trên Linux → `MSB4018 ... Unable to find fallback package folder 'C:\...'`. Context TicketHub: 52,83MB khi thiếu, 12kB khi có.

## 3. Layer và cache

Build lại: lệnh giống lần trước + input không đổi → `CACHED`. Gặp lệnh **đầu tiên** thay đổi → nó và mọi lệnh sau chạy lại. → **Ít đổi lên trên, hay đổi xuống dưới.**

```dockerfile
COPY src/TicketHub.Api/TicketHub.Api.csproj src/TicketHub.Api/   # mọi .csproj, giữ cấu trúc thư mục
RUN dotnet restore src/TicketHub.Api/TicketHub.Api.csproj        # chỉ phụ thuộc .csproj → CACHED khi sửa code
COPY src/ src/                                                     # code đổi → từ đây chạy lại
RUN dotnet publish src/TicketHub.Api/TicketHub.Api.csproj -c Release -o /app --no-restore
```

| Sửa gì | Chạy lại từ | TicketHub đo được |
|---|---|---|
| File `.cs` | `COPY src/` | 16–17 giây (lần đầu 40 giây) |
| File `.csproj` | `COPY` file đó → `restore` | Tải lại package |

Thêm project mới mà quên dòng `COPY .csproj` → `restore` bỏ qua → `publish` lỗi `NETSDK1004: Assets file ... not found`.

## 4. Multi-stage build

Nhiều `FROM` trong một file; stage sau chỉ nhặt kết quả bằng `COPY --from`. Image cuối = **stage cuối** (hoặc stage chọn bằng `--target`). SDK, source, `obj/` ở lại stage build.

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

| TicketHub | DISK USAGE |
|---|---|
| Một stage từ `sdk:10.0` | 2,12GB |
| Multi-stage, final `aspnet:10.0` | 367MB |
| Multi-stage, final `aspnet:10.0-alpine` + tzdata | **205MB** |

Lợi ích: nhỏ, không có compiler / source trong image (ít bề mặt tấn công), build như nhau trên mọi máy.

## 5. Image .NET: loại và biến thể

| Image | Có | Dùng cho |
|---|---|---|
| `dotnet/sdk` | SDK + runtime | Stage build |
| `dotnet/aspnet` | ASP.NET Core runtime | Web app |
| `dotnet/runtime` | .NET runtime | Console / worker |
| `dotnet/runtime-deps` | Thư viện hệ điều hành | App self-contained |

| Tag `aspnet:` | Nền | DISK USAGE | Shell | tzdata | ICU |
|---|---|---|---|---|---|
| `10.0` | Ubuntu 24.04 | 342MB | Có | Có | Có |
| `10.0-alpine` | Alpine (musl) | 178MB | Có (`apk`) | **Không** | Không |
| `10.0-noble-chiseled` | Ubuntu tối giản | 182MB | **Không** | **Không** | Không |
| `10.0-noble-chiseled-extra` | Ubuntu tối giản | 239MB | Không | Có | Có |

- Thiếu tzdata → `FindSystemTimeZoneById("Asia/Ho_Chi_Minh")` ném `TimeZoneNotFoundException`. Sửa: Alpine `RUN apk add --no-cache tzdata`; Chiseled `COPY --from=build /usr/share/zoneinfo /usr/share/zoneinfo`.
- Thiếu ICU → image tự đặt `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=true`: không định dạng theo `vi-VN`.
- Đọc kích thước (containerd image store): **DISK USAGE** = trên đĩa (nén + giải nén), **CONTENT SIZE** = lượng tải về.

## 6. App trong container khác dotnet run ở đâu

| | `dotnet run` | Container `aspnet` |
|---|---|---|
| Môi trường | `Development` (launchSettings) | **`Production`** |
| Cấu hình | `appsettings.json` + `.Development.json` | `appsettings.json` + **biến môi trường** |
| Cổng | 5200 | **8080** (`ASPNETCORE_HTTP_PORTS`) |
| User | Bạn | `app`, uid 1654 (`$APP_UID`) |
| `localhost` | Máy bạn | **Chính container** → máy host: `host.docker.internal` |

- Biến môi trường: `__` thay `:` → `ConnectionStrings__TicketHub`.
- User không phải root không ghi được thư mục do `COPY` / `WORKDIR` tạo → `RUN mkdir logs && chown $APP_UID logs` **trước** `USER`.
- `catch` nuốt exception khi khởi động → exit **0** → `restart: on-failure` không bật lại. Sửa: `Environment.ExitCode = 1;` (`return 1;` trong top-level → `CS0161`).

## 7. Dockerfile mẫu (TicketHub)

```dockerfile
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/TicketHub.Api/TicketHub.Api.csproj src/TicketHub.Api/
# ... một dòng COPY cho mỗi .csproj
RUN dotnet restore src/TicketHub.Api/TicketHub.Api.csproj
COPY src/ src/
RUN dotnet publish src/TicketHub.Api/TicketHub.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine AS final
RUN apk add --no-cache tzdata
WORKDIR /app
COPY --from=build /app .
RUN mkdir logs && chown $APP_UID logs
USER $APP_UID
ENTRYPOINT ["dotnet", "TicketHub.Api.dll"]

# + stage migrations-build / migrate — mục 13
```

## 8. Docker Compose: cấu trúc và tên

Một file YAML mô tả cả hệ thống; `docker compose up` tạo cho khớp, chỉ tạo lại container có cấu hình **thay đổi**.

```yaml
services:
  db:
    image: postgres:18-alpine        # image có sẵn
    environment: { POSTGRES_DB: tickethub }
    ports: ["5432:5432"]             # "máy:container"
    volumes: [pgdata:/var/lib/postgresql]
  api:
    build: { context: ., target: final }   # build từ Dockerfile
    depends_on: [db]
volumes:
  pgdata:
```

- **Project name** = tên thư mục viết thường (`tickethub`) → container `tickethub-db-1`, network `tickethub_default`, volume `tickethub_pgdata`, image `tickethub-api`.
- Tên file `compose.yaml`; khóa `version:` đã lỗi thời (bị bỏ qua, có cảnh báo).
- YAML: thụt lề bằng dấu cách; `depends_on: db, redis` là **chuỗi** (phải `[db, redis]` hoặc `- db`); thụt sai → thành service mới. Kiểm tra: `docker compose config -q`.

## 9. Network: gọi nhau bằng tên service

Compose tạo network riêng, DNS phân giải **tên service** ra IP container.

| Ai gọi Postgres | Địa chỉ | Cần `ports`? |
|---|---|---|
| Container `api` cùng compose | `db:5432` | Không |
| `dotnet run`, DBeaver trên máy | `localhost:5432` | Có (`"5432:5432"`) |
| Container gọi dịch vụ chạy trên máy (Identity, FakeGateway) | `host.docker.internal:<cổng>` | — (tới được cả dịch vụ chỉ nghe `127.0.0.1`) |

## 10. Volume: compose tạo hay external

```yaml
volumes:
  pgdata:
    name: tickethub-pgdata   # tên thật, không thêm tiền tố project
    external: true           # có sẵn: compose không tạo, không xóa
  seqdata:                   # compose tạo và sở hữu
```

| Lệnh | Container + network | Volume compose tạo | Volume external |
|---|---|---|---|
| `stop` | Giữ | Giữ | Giữ |
| `down` | Xóa | Giữ | Giữ |
| `down -v` | Xóa | **Xóa** | Giữ |

- Quên `external` → compose tạo `tickethub_pgdata` **rỗng** → app chạy trên DB trống.
- `external` mà volume chưa có → `external volume "..." not found`.
- **Không** chạy hai Postgres trên cùng volume (container cũ + compose) — Postgres thứ hai vẫn khởi động (đã thử) → hỏng dữ liệu.
- Image khai báo `VOLUME` (Redis: `/data`) mà không gắn → Docker tạo **volume ẩn danh** (tên là chuỗi mã).

## 11. depends_on, healthcheck, restart

```mermaid
flowchart LR
    db["db: healthy"] --> migrate["migrate: exit 0"]
    migrate --> api["api: start → healthy"]
    redis["redis: healthy"] --> api
    seq["seq: started"] --> api
```

| | Giải quyết | Ghi chú |
|---|---|---|
| `depends_on: [db]` | Thứ tự **start** | Không chờ "sẵn sàng"; `Up` ≠ app chạy được |
| `healthcheck` | Biết app khỏe thật | Lệnh chạy định kỳ trong container, exit 0 = khỏe |
| `condition: service_healthy` | Chờ dependency khỏe | Cần healthcheck |
| `condition: service_completed_successfully` | Chờ job chạy xong exit 0 | Cho service chạy một lần (`migrate`) |
| `restart: on-failure` | Bật lại khi process **thoát với exit ≠ 0** | Không phản ứng với `unhealthy` |

```yaml
    healthcheck:
      test: ["CMD-SHELL", "pg_isready -U postgres -d tickethub"]   # redis: ["CMD", "redis-cli", "ping"]
      interval: 5s
      timeout: 3s
      retries: 10
      start_period: 20s   # api: thất bại trong 20 giây đầu không tính
```

API kiểm chính nó: `wget -qO- http://localhost:8080/health || exit 1` (image Alpine có `wget`). DB chết giữa chừng → `api` `Up (unhealthy)`, Docker không bật lại; DB lên lại → Npgsql tự kết nối, `api` về `healthy`.

## 12. Lệnh compose hay dùng

| Lệnh | Làm gì |
|---|---|
| `docker compose up -d` | Tạo / cập nhật, chạy nền |
| `docker compose up -d --build` | Build lại image rồi chạy |
| `docker compose up -d db redis` | Chỉ vài service |
| `docker compose ps -a` | Trạng thái (kể cả đã thoát), `(healthy)` |
| `docker compose logs -f api` | Theo dõi log |
| `docker compose exec db psql -U postgres -d tickethub` | Chạy lệnh trong container |
| `docker compose config` | File sau khi thay biến / gộp anchor; `-q` = chỉ kiểm tra |
| `docker compose stop` / `start` / `down` / `down -v` | Xem mục 10 |

## 13. Migration trong container: EF Core bundle

| Cách | Nhược |
|---|---|
| `Database.Migrate()` lúc API khởi động | Nhiều instance cùng migrate; API giữ quyền sửa schema |
| Image SDK chạy `dotnet ef database update` | Image 1,3GB, có source |
| **Migration bundle** + service `migrate` | Mỗi DbContext một bundle, build lâu |

```dockerfile
FROM build AS migrations-build
RUN dotnet tool install --global dotnet-ef --version 10.0.14
ENV PATH="$PATH:/root/.dotnet/tools"
RUN dotnet ef migrations bundle -p src/Modules/Events/TicketHub.Events.Infrastructure -s src/TicketHub.Api \
        -c EventsDbContext -r linux-musl-x64 -o /bundles/events
# ... booking, payment

FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine AS migrate
WORKDIR /bundles
COPY --from=migrations-build /bundles .
USER $APP_UID
ENTRYPOINT ["sh", "-c", "./events && ./booking && ./payment"]
```

- `-r linux-musl-x64` bắt buộc khi chạy trên Alpine — thiếu → `sh: ./events: not found`. Bỏ `--self-contained` → dùng runtime của image (352MB thay vì 630MB).
- Bundle **chạy `Program.cs`** để dựng `DbContext` → cần đủ cấu hình như API; chạy lại an toàn (`Done.`).
- Stage `migrate` nằm cuối file → service build API phải ghi `target: final`, không thì API thành image migration.

## 14. Cấu hình: .env, anchor, ghi đè mảng

**`.env`** cạnh `compose.yaml` — compose tự đọc để thay `${...}` (biến của shell thắng `.env`). Commit `.env.example`, không commit `.env`.

```yaml
ports: ["${API_PORT:-5280}:8080"]       # :- giá trị mặc định
password: ${DB_PASSWORD:?thiếu DB_PASSWORD}   # :? bắt buộc, thiếu thì dừng
```

**Anchor** — viết một lần, dùng nhiều nơi (khóa gốc `x-...` compose bỏ qua):

```yaml
x-app-env: &app-env
  ConnectionStrings__Redis: redis:6379
services:
  migrate:
    environment: *app-env
  api:
    environment:
      <<: *app-env                                       # gộp rồi thêm
      Serilog__WriteTo__2__Args__serverUrl: http://seq:5341
```

**Ghi đè phần tử mảng** bằng chỉ số: `Serilog:WriteTo` = `[0]` Console, `[1]` File, `[2]` Seq → `Serilog__WriteTo__2__Args__serverUrl`. Phụ thuộc thứ tự trong mảng. Không đưa biến Serilog cho `migrate`: bundle là file đơn, không có `appsettings.json` → `No Serilog:Using configuration section ... published as single-file`.

## 15. Secrets

| Cách | Lộ ở đâu |
|---|---|
| `environment:` trong compose | Git, `docker inspect`, `docker compose config` |
| `.env` + `${...}` | Không lên git, nhưng vẫn là biến môi trường → `inspect`, process con, log |
| **Docker secret** | File `/run/secrets/<tên>` trong container; `inspect` / `config` chỉ thấy đường dẫn |

```yaml
services:
  db:
    environment:
      POSTGRES_PASSWORD_FILE: /run/secrets/postgres_password   # chỉ dùng khi khởi tạo DB lần đầu
    secrets: [postgres_password]
  api:
    secrets:
      - source: tickethub_connection
        target: ConnectionStrings__TicketHub    # tên file = key cấu hình
secrets:
  postgres_password: { file: ./secrets/postgres_password.txt }       # secrets/ trong .gitignore
  tickethub_connection: { file: ./secrets/tickethub_connection.txt }
```

```csharp
// Có sẵn trong ASP.NET Core (cài package → cảnh báo NU1510). Thêm sau biến môi trường → thắng.
builder.Configuration.AddKeyPerFile("/run/secrets", optional: true);
```

Compose không dùng Swarm: secret là file thường trên máy, gắn vào container — giá trị là không lên repo, không lộ qua `inspect`, đổi chỗ lưu không đổi code.

## 16. Gọi Identity trên máy từ container

| | Giá trị | Vai trò |
|---|---|---|
| `Identity:Authority` | `https://localhost:7026/` | Issuer — phải khớp `iss` trong token |
| `Identity:MetadataAddress` | `https://host.docker.internal:7026/.well-known/openid-configuration` | Địa chỉ container gọi được |
| `Identity:AcceptAnyServerCertificate` | `"true"` — **chỉ máy dev** | Chứng chỉ dev (cấp cho `localhost`) không hợp lệ từ container |

```csharp
options.Authority = configuration["Identity:Authority"];
var metadataAddress = configuration["Identity:MetadataAddress"];
if (!string.IsNullOrEmpty(metadataAddress)) options.MetadataAddress = metadataAddress;
if (configuration.GetValue<bool>("Identity:AcceptAnyServerCertificate"))
    options.BackchannelHttpHandler = new HttpClientHandler
    {
        ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
    };
```

| Cấu hình | Có token |
|---|---|
| Chỉ `Authority` | 401 |
| + `MetadataAddress` | 401 (`certificate verify failed`) |
| + `AcceptAnyServerCertificate` | 404 — đã xác thực |

- Discovery gọi qua `host.docker.internal` vẫn trả `issuer: https://localhost:7026/`; `jwks_uri` theo địa chỉ đã gọi.
- 401 kèm `IDX10204: Unable to validate issuer` = thường là **không tải được metadata**, không phải sai issuer. Kiểm tra: `wget -qO- https://host.docker.internal:7026/.well-known/openid-configuration` từ trong container.

## 17. compose.yaml mẫu (TicketHub)

```yaml
x-app-env: &app-env
  ConnectionStrings__Redis: redis:6379
  PaymentGateway__BaseUrl: http://host.docker.internal:5118
  Identity__Authority: https://localhost:7026/
  Identity__Audience: tickethub-api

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
    environment: { ACCEPT_EULA: "Y", SEQ_FIRSTRUN_NOAUTHENTICATION: "true" }
    ports: ["8081:80", "5341:5341"]
    volumes: [seqdata:/data]
  migrate:
    build: { context: ., target: migrate }
    environment: *app-env
    secrets: [{ source: tickethub_connection, target: ConnectionStrings__TicketHub }]
    depends_on: { db: { condition: service_healthy } }
  api:
    build: { context: ., target: final }
    ports: ["${API_PORT:-5280}:8080"]
    environment:
      <<: *app-env
      Serilog__WriteTo__2__Args__serverUrl: http://seq:5341
      Identity__MetadataAddress: https://host.docker.internal:7026/.well-known/openid-configuration
      Identity__AcceptAnyServerCertificate: "true"
    secrets: [{ source: tickethub_connection, target: ConnectionStrings__TicketHub }]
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
  seqdata: { name: tickethub-seqdata }
```

Máy mới, một lần: `docker volume create tickethub-pgdata`, chép `.env.example` → `.env`, tạo 2 file trong `secrets/`. Sau đó: `docker compose up -d --build`.

## 18. Bẫy hay gặp

| Bẫy | Dấu hiệu | Cách tránh | README |
|---|---|---|---|
| Thiếu / sai `.dockerignore` | `MSB4018 ... 'C:\...'`; file lọt vào image | `**/bin/`, `**/obj/`… mẫu tính từ gốc context | 4.A, 4.H |
| `COPY . .` trước `restore` | Sửa code là tải lại package | `.csproj` → `restore` → code | 4.B |
| Image nhỏ thiếu tzdata | `TimeZoneNotFoundException` khi chạy, build vẫn xanh | `apk add tzdata`; chạy thử sau khi đổi nền | 4.C |
| Ghi file bằng user không phải root | Không có file log, không báo lỗi | `mkdir` + `chown $APP_UID` trước `USER` | 4.D |
| Quên Production / `localhost` | `Connection string ... is missing`; `Failed to connect to 127.0.0.1` | `-e` / environment; tên service, `host.docker.internal` | 4.E, 4.M |
| Sập nhưng exit 0 | `Exited (0)`, `restarts=0` | `Environment.ExitCode = 1` | 4.F, 4.O |
| `\` giữa dòng | `MSB1008` | `\` là ký tự cuối dòng | 4.I |
| `libgssapi_krb5.so.2` lúc khởi động | Chỉ là thông báo, app vẫn chạy | `GSS Encryption Mode=Disable` nếu muốn tắt | 4.J |
| Quên `external` | DB rỗng, `relation ... does not exist` | `name` + `external: true` | 4.K |
| Hai Postgres một volume | Postgres thứ hai vẫn start | Dừng container cũ trước `up` | 4.L |
| `depends_on` trơn | `Up` nhưng `Empty reply from server` | `healthcheck` + `service_healthy` | 4.N |
| Tưởng Docker bật lại `unhealthy` | `Up (unhealthy)` mãi | App tự hồi phục kết nối; K8s mới thay container | 4.P |
| `down -v` theo thói quen | Mất DB compose tạo | Dữ liệu quý → volume external | 4.Q |
| YAML sai kiểu / thụt lề | `must be a array`; `services.healthcheck ... not allowed` | `docker compose config -q` | 4.R |
| Thêm stage, quên `target` | API chạy migration | `target: final` | 4.S |
| Bundle sai RID | `sh: ./events: not found` | `-r linux-musl-x64` | 4.T |
| Bundle thiếu / thừa cấu hình | `Unable to create a 'DbContext'`; lỗi Serilog single-file | Đúng bộ cấu hình chung | 4.U |
| Chỉ số mảng trong biến môi trường | Ghi đè nhầm sink, không lỗi | Ghi chú thứ tự mảng | 4.V |
| Secret trong env / repo | Lộ qua `inspect`, git | Docker secret, `.gitignore` trước | 4.W |
| IDX10204 trong container | 401 dù token đúng | Kiểm tra tải metadata từ container | 4.X |
| Bỏ qua chứng chỉ ngoài máy dev | Token giả vẫn qua | Cờ chỉ có trong compose của máy dev | 4.Y |

## 19. Câu hỏi phỏng vấn hay gặp

**Câu 1: Image và container khác nhau thế nào? Container khác máy ảo ở đâu?**
Image là khuôn chỉ đọc gồm nhiều layer; container là một instance đang chạy của image (thêm một lớp ghi). Container dùng chung kernel của máy host, chỉ cô lập process / file / mạng → nhẹ, start trong giây; máy ảo có hệ điều hành riêng → nặng hơn nhiều. → xem [mục 1](#1-dockerfile-các-lệnh-cơ-bản)

**Câu 2: `RUN`, `CMD`, `ENTRYPOINT` khác nhau thế nào?**
- `RUN` chạy **lúc build**, kết quả thành layer.
- `ENTRYPOINT` là lệnh chạy **lúc start container**.
- `CMD` là lệnh / tham số mặc định, bị ghi đè khi `docker run image <lệnh khác>`.
- Nên viết dạng mảng JSON: app là process số 1, nhận tín hiệu `docker stop` → tắt êm. → xem [mục 1](#1-dockerfile-các-lệnh-cơ-bản)

**Câu 3: `EXPOSE 8080` có mở cổng ra máy không?**
Không. `EXPOSE` chỉ là ghi chú. Muốn gọi từ máy phải map cổng: `-p 5280:8080` hoặc `ports:` trong compose. → xem [mục 1](#1-dockerfile-các-lệnh-cơ-bản)

**Câu 4: Layer cache hoạt động thế nào? Viết Dockerfile .NET sao cho build nhanh?**
Gặp lệnh **đầu tiên** thay đổi thì lệnh đó và mọi lệnh sau chạy lại. Nên: `COPY` các `.csproj` → `dotnet restore` → `COPY src/` → `publish --no-restore`. Sửa `.cs` thì restore vẫn `CACHED`; TicketHub build lại 16–17 giây thay vì 40 giây. → xem [mục 3](#3-layer-và-cache)

**Câu 5: Multi-stage build là gì? Lợi ích?**
Nhiều `FROM` trong một file; stage build dùng image `sdk`, stage cuối dùng `aspnet` và chỉ `COPY --from=build` thư mục publish. Image nhỏ, không có SDK / source (ít bề mặt tấn công). TicketHub: 2,12GB → 205MB. → xem [mục 4](#4-multi-stage-build)

**Câu 6: Các image .NET `sdk`, `aspnet`, `runtime`, `runtime-deps` dùng khi nào? Alpine / chiseled có bẫy gì?**
- `sdk` để build, `aspnet` cho web app, `runtime` cho console / worker, `runtime-deps` cho app self-contained.
- Alpine / chiseled nhỏ nhưng thiếu tzdata, ICU → `TimeZoneNotFoundException` lúc chạy dù build xanh. Chiseled còn không có shell. → xem [mục 5](#5-image-net-loại-và-biến-thể)

**Câu 7: `.dockerignore` để làm gì?**
Loại file khỏi build context: `**/bin/`, `**/obj/`, `.git/`. Thiếu nó: context to (TicketHub 52,83MB → 12kB), và `obj/` build trên Windows đè lên restore trên Linux → lỗi `MSB4018`. Mẫu tính từ gốc context, khác `.gitignore`. → xem [mục 2](#2-build-context-và-dockerignore)

**Câu 8: App chạy `dotnet run` ổn nhưng vào container thì lỗi kết nối DB. Bạn kiểm tra gì?**
- `localhost` trong container là **chính container** → dùng tên service (`db:5432`) hoặc `host.docker.internal`.
- Môi trường mặc định là `Production` → không đọc `appsettings.Development.json`, phải truyền connection string qua biến môi trường (`ConnectionStrings__TicketHub`).
- Cổng app là 8080, user không phải root. → xem [mục 6](#6-app-trong-container-khác-dotnet-run-ở-đâu) và [mục 9](#9-network-gọi-nhau-bằng-tên-service)

**Câu 9: Trong compose, các container gọi nhau thế nào?**
Compose tạo network riêng, DNS phân giải **tên service** ra IP container: `api` gọi `db:5432`, không cần `ports`. `ports` chỉ cần khi gọi từ máy host. → xem [mục 9](#9-network-gọi-nhau-bằng-tên-service)

**Câu 10: Dữ liệu trong container mất khi xóa container. Giữ dữ liệu thế nào?**
Dùng volume. `docker compose down` giữ volume, `down -v` xóa volume do compose tạo. Dữ liệu quý → volume `external: true` (compose không tạo, không xóa); TicketHub dùng `tickethub-pgdata` external. → xem [mục 10](#10-volume-compose-tạo-hay-external)

**Câu 11: `depends_on` có đảm bảo DB sẵn sàng trước khi API chạy không?**
Không — chỉ đảm bảo thứ tự **start**. Cần `healthcheck` cho DB (`pg_isready`) và `condition: service_healthy`. Job chạy một lần (migrate) dùng `service_completed_successfully`. → xem [mục 11](#11-depends_on-healthcheck-restart)

**Câu 12: Container `unhealthy` thì Docker có tự restart không?**
Không. `restart: on-failure` chỉ bật lại khi process **thoát** với exit ≠ 0. Bẫy: `catch` nuốt exception lúc khởi động → exit 0 → không restart; sửa bằng `Environment.ExitCode = 1`. Thay container `unhealthy` là việc của orchestrator như Kubernetes. → xem [mục 11](#11-depends_on-healthcheck-restart) và [mục 6](#6-app-trong-container-khác-dotnet-run-ở-đâu)

**Câu 13: Chạy EF Core migration khi deploy bằng container thế nào?**
- `Database.Migrate()` lúc khởi động: nhiều instance cùng migrate, API giữ quyền sửa schema → không nên.
- TicketHub dùng **migration bundle** trong service `migrate` riêng, chạy xong exit 0 rồi API mới start. Trên Alpine phải build bundle với `-r linux-musl-x64`. → xem [mục 13](#13-migration-trong-container-ef-core-bundle)

**Câu 14: Quản lý secret (mật khẩu DB) trong Docker thế nào?**
- `environment:` trong compose → lộ qua git, `docker inspect`.
- `.env` không lên git nhưng vẫn là biến môi trường → lộ qua `inspect`.
- Docker secret: file `/run/secrets/<tên>`, `inspect` chỉ thấy đường dẫn; ASP.NET Core đọc bằng `AddKeyPerFile("/run/secrets")`. Production thật thường dùng Key Vault / secret của orchestrator. → xem [mục 15](#15-secrets)

**Câu 15: API trong container báo 401 `IDX10204: Unable to validate issuer` dù token đúng. Bạn xử lý thế nào?**
Thường là container **không tải được metadata** của Identity, không phải sai issuer. Kiểm tra bằng `wget` URL discovery từ trong container. TicketHub: giữ `Authority` = `https://localhost:7026/` (khớp `iss`), thêm `MetadataAddress` qua `host.docker.internal`, bỏ qua chứng chỉ dev **chỉ trên máy dev**. → xem [mục 16](#16-gọi-identity-trên-máy-từ-container)
