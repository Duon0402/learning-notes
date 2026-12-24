# Mục 24: Containerization — Docker cho ASP.NET Core

> Roadmap: [roadmap.sh/aspnet-core](https://roadmap.sh/aspnet-core) → Microservices · Containerization · Kế hoạch TECH: buổi #57–59
>
> Phiên bản: .NET 10 (SDK 10.0.404), Docker Desktop 29.7, Docker Compose v5.3.1. Toàn bộ thực hành **trên repo [TicketHub](https://github.com/Duon0402/TicketHub)**: `Dockerfile` (#57), `compose.yaml` (#58–59). Mục 12 đã học image / container / volume / network — mục này là **tự làm image** và **dựng cả hệ thống**.
>
> Tra nhanh: [CHEATSHEET.md](CHEATSHEET.md)

---

## 1. Mục tiêu bài học (Why & What)

- **Vấn đề giải quyết**:
  - *(Buổi 57)* Viết được **Dockerfile** cho một app ASP.NET Core nhiều project; hiểu mỗi lệnh tạo ra gì (layer) và vì sao **thứ tự lệnh** quyết định tốc độ build lại.
  - *(Buổi 57)* Dùng **multi-stage build**: build bằng image SDK, chạy bằng image runtime → image nhỏ, không chứa SDK / source.
  - *(Buổi 57)* Chọn **image nền** (Debian / Alpine / Chiseled) theo kích thước và cái mất đi (múi giờ, ICU, shell).
  - *(Buổi 57)* Biết những khác biệt khi app chạy trong container: môi trường **Production**, cấu hình qua **biến môi trường**, cổng **8080**, user **không phải root**, `localhost` là chính container.
  - *(Buổi 58)* Viết `compose.yaml` dựng **cả hệ thống** (Postgres, Redis, API) bằng một lệnh; hiểu compose tạo gì (network, volume, container) và đặt tên ra sao.
  - *(Buổi 58)* Gọi nhau bằng **tên service** trong network của compose; dùng lại **volume có sẵn** (`external`) để không mất dữ liệu.
  - *(Buổi 58)* Phân biệt **"container đang chạy"** và **"app sẵn sàng"**: `depends_on`, `healthcheck`, `restart` và vai trò của **exit code**.
  - *(Buổi 59)* Dựng **cả hệ thống** bằng `docker compose up`: thêm Seq, tự chạy **migration** trước API (EF Core migration bundle), máy mới không cần cài `dotnet-ef`.
  - *(Buổi 59)* Tách **cấu hình** khỏi **secret**: `.env` + `${...}` cho giá trị thay đổi theo máy, cấu hình dùng chung bằng YAML anchor, mật khẩu / connection string bằng **Docker secrets** (file, không phải biến môi trường).
  - *(Buổi 59)* API trong container **xác thực token** của Identity chạy trên máy: phân biệt **issuer** (ghi trong token) và **địa chỉ lấy metadata** (mạng nhìn thấy).

- **Vị trí trong lộ trình**:
  - Dựa trên mục 12 (Docker cơ bản: image, container, volume, network, `host.docker.internal`), mục 14 / TicketHub (modular monolith, 3 DbContext, Hangfire, Serilog + Seq), mục 16 (log có cấu trúc), mục 23 (microservices — container là đơn vị deploy).
  - Sau mục này: ôn OAuth2 / OIDC trên Identity (#60–61), tách Notification thành service (#62), gRPC (#63), RabbitMQ (#64–65), YARP (#66), resilience (#67); Kubernetes dùng lại image và khái niệm healthcheck / secret ở đây.

---

## 2. Bản chất kỹ thuật & Cơ chế bên dưới (Under the Hood)

### A. Dockerfile và `docker build` (buổi 57)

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

### B. Layer và cache — thứ tự lệnh là tốc độ build (buổi 57)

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

### C. Multi-stage build — build một nơi, chạy một nơi (buổi 57)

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

### D. Image .NET chính thức — chọn loại và biến thể (buổi 57)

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

### E. App trong container khác app chạy `dotnet run` ở đâu (buổi 57)

| | `dotnet run` trên máy | Container từ image `aspnet` |
|---|---|---|
| Môi trường | `Development` (launchSettings.json) | **`Production`** (không có launchSettings) |
| Cấu hình đọc | `appsettings.json` + `appsettings.Development.json` | Chỉ `appsettings.json` + **biến môi trường** |
| Cổng | 5200 (launchSettings) | **8080** (image đặt `ASPNETCORE_HTTP_PORTS=8080`) |
| User | Bạn | `app` (uid **1654**, biến `$APP_UID`) — nếu Dockerfile có `USER $APP_UID` |
| `localhost` | Máy bạn | **Chính container** — máy host là `host.docker.internal` (mục 12) |

- Biến môi trường ghi đè cấu hình, **`__`** (hai gạch dưới) thay cho dấu `:` của cấp lồng nhau: `ConnectionStrings__TicketHub` = `ConnectionStrings:TicketHub`.
- TicketHub để connection string, `PaymentGateway`, `Identity` **chỉ** trong `appsettings.Development.json` → container thiếu hết, phải truyền bằng `-e`. Đúng ý đồ: secret / địa chỉ thật không nằm trong image; biến môi trường và secret có hệ thống hơn để dành #59.

### F. Đọc kích thước image (Docker Desktop mới) (buổi 57)

Docker Desktop bản mới dùng **containerd image store** — `docker image ls` có hai cột:

- **CONTENT SIZE**: dữ liệu đã **nén** — lượng tải về khi `docker pull`.
- **DISK USAGE**: tổng dung lượng chiếm trên đĩa (bản nén + bản giải nén).

Buổi này lấy **DISK USAGE** làm "kích thước image" (con số khắt khe nhất): kết quả cần **< 250MB** ở cột này.

### G. User không phải root (buổi 57)

Từ .NET 8, image chính thức có sẵn user `app` (uid 1654, biến `APP_UID`). `USER $APP_UID` → app chạy không có quyền root: lỡ bị chiếm quyền điều khiển cũng không sửa được hệ thống trong container. Cái giá: những thư mục do `COPY` / `WORKDIR` tạo thuộc **root**, user `app` **không ghi được** — muốn app ghi file (log, upload) thì phải tạo thư mục và `chown` trước dòng `USER`.

### H. Docker Compose — khai báo thay vì gõ lệnh (buổi 58)

Đến #57, dựng TicketHub cần 3 lệnh `docker run` dài (DB, Redis, API) + nhớ thứ tự + nhớ cờ `-e`, `-p`, `-v`. Compose gom tất cả vào **một file YAML** mô tả *trạng thái mong muốn*; `docker compose up` tự tạo cho khớp:

| | `docker run` từng cái | Docker Compose |
|---|---|---|
| Cấu hình | Nằm trong lệnh (dễ gõ sai, khó chia sẻ) | Nằm trong `compose.yaml`, commit cùng code |
| Network | Tự tạo bằng `docker network create` | Tự tạo network riêng cho project |
| Thứ tự khởi động | Tự nhớ | `depends_on` |
| Sửa cấu hình | Xóa container, gõ lại lệnh | Sửa file, `up -d` lại — chỉ container **thay đổi** được tạo lại |
| Dọn | `docker rm` từng cái | `docker compose down` |

- **Project name** = tên thư mục chứa file, viết thường (`TicketHub` → `tickethub`). Mọi thứ compose tạo đều mang tiền tố này: container `tickethub-db-1`, network `tickethub_default`, volume `tickethub_pgdata`, image build ra `tickethub-api`.
- Tên file chuẩn hiện nay là `compose.yaml`. Khóa `version: "3.8"` ở đầu file là **lỗi thời** — Compose v2+ bỏ qua và in cảnh báo `the attribute version is obsolete`.

### I. Cấu trúc `compose.yaml` (buổi 58)

```yaml
services:                 # mỗi service = một (hoặc nhiều) container cùng cấu hình
  db:
    image: postgres:18-alpine          # dùng image có sẵn
    environment:                       # = -e
      POSTGRES_PASSWORD: postgres
    ports:                             # = -p  "host:container"
      - "5432:5432"
    volumes:                           # = -v  "volume:đường-dẫn-trong-container"
      - pgdata:/var/lib/postgresql
  api:
    build: .                           # build từ Dockerfile ở thư mục này (thay cho image:)
    depends_on: [db]                   # khởi động sau db
    restart: on-failure                # chính sách khởi động lại
volumes:                  # khai báo named volume dùng ở trên
  pgdata:
```

Thụt lề bằng **dấu cách** (không tab), mỗi cấp 2 dấu cách; danh sách bắt đầu bằng `- `.

### J. Network của compose — gọi nhau bằng tên service (buổi 58)

`up` tạo network `tickethub_default` và cho mọi service vào đó. Docker có DNS nội bộ: **tên service** (`db`, `redis`, `api`) phân giải ra IP của container (cùng cơ chế "network tự tạo" ở mục 12.F).

| Ai gọi | Gọi DB bằng | Cổng |
|---|---|---|
| Container `api` (cùng compose) | `db` | **5432** — cổng *trong* container, không cần `ports` |
| `dotnet run` / DBeaver trên máy | `localhost` | 5432 — cổng *host*, phải có `ports: "5432:5432"` |
| Container `api` nếu ghi `localhost` | **chính nó** → không có Postgres → lỗi | — |

`ports` chỉ để **máy host** vào được; service trong cùng compose nói chuyện với nhau không cần.

### K. Volume — compose tự tạo hay dùng cái có sẵn (buổi 58)

- Khai báo `volumes: { pgdata: }` → compose tạo volume **mới** tên `<project>_pgdata` (`tickethub_pgdata`) — rỗng, Postgres khởi tạo database mới.
- Dữ liệu TicketHub đang nằm trong volume `tickethub-pgdata` (tạo bằng `docker run -v` ở mục 14). Muốn dùng lại:

```yaml
volumes:
  pgdata:
    name: tickethub-pgdata   # tên thật, không thêm tiền tố
    external: true           # có sẵn bên ngoài compose: không tạo, không xóa
```

| Lệnh | Container + network | Volume compose tạo | Volume `external` |
|---|---|---|---|
| `docker compose stop` | Dừng, giữ lại | Giữ | Giữ |
| `docker compose down` | **Xóa** | Giữ | Giữ |
| `docker compose down -v` | Xóa | **Xóa** | **Giữ** (compose không sở hữu) |

### L. "Container đang chạy" ≠ "app sẵn sàng" — `depends_on` và `healthcheck` (buổi 58)

- `depends_on: [db]` chỉ đảm bảo container `db` được **start trước** — không chờ Postgres **nhận kết nối** (Postgres lần đầu còn phải khởi tạo dữ liệu).
- `docker compose ps` ghi `Up` nghĩa là **process còn sống**, không phải app chạy đúng (đã thử: API treo 1 phút vì không kết nối được DB mà vẫn `Up`).
- **Healthcheck**: lệnh Docker chạy định kỳ *bên trong* container; exit 0 = khỏe. Trạng thái: `starting` → `healthy` / `unhealthy` (hiện trong `ps`: `Up 30 seconds (healthy)`).

```yaml
  db:
    healthcheck:
      test: ["CMD-SHELL", "pg_isready -U postgres -d tickethub"]
      interval: 5s      # bao lâu chạy một lần
      timeout: 3s       # quá thời gian = lần đó thất bại
      retries: 10       # thất bại liên tiếp bao nhiêu lần thì unhealthy
  api:
    depends_on:
      db:
        condition: service_healthy   # chờ db healthy rồi mới start api
```

`pg_isready` có sẵn trong image Postgres, `redis-cli` có sẵn trong image Redis, image `aspnet:10.0-alpine` có `wget` (busybox) → API tự kiểm `/health` của mình.

### M. `restart` — khởi động lại dựa vào exit code (buổi 58)

| Giá trị | Khởi động lại khi |
|---|---|
| `no` (mặc định) | Không bao giờ |
| `on-failure` | Process thoát với exit code **khác 0** |
| `unless-stopped` | Mọi lần thoát, trừ khi bạn chủ động `stop` |
| `always` | Mọi lần thoát |

- Docker chỉ nhìn **exit code**: app "sập" mà trả 0 → `on-failure` coi là tắt bình thường, **không** bật lại. TicketHub đang đúng như vậy (#57 bẫy F: `catch` ghi `Log.Fatal` rồi kết thúc êm).
- Khởi động lại có giãn cách tăng dần (đã thử: 9 lần trong 30 giây đầu).
- Docker (không dùng Swarm / Kubernetes) **không** khởi động lại container `unhealthy` — healthcheck chỉ để *báo* và cho `depends_on` chờ.

### N. Lệnh compose hay dùng (buổi 58)

| Lệnh | Làm gì |
|---|---|
| `docker compose up -d` | Tạo / cập nhật và chạy nền tất cả service |
| `docker compose up -d --build` | Build lại image (service có `build:`) rồi chạy |
| `docker compose up -d db redis` | Chỉ dựng một vài service |
| `docker compose ps` | Trạng thái, kèm `(healthy)` |
| `docker compose logs -f api` | Theo dõi log một service |
| `docker compose exec db psql -U postgres -d tickethub` | Chạy lệnh trong container đang chạy |
| `docker compose stop` / `start` | Dừng / chạy lại, giữ container |
| `docker compose down` | Xóa container + network |

### O. Ghi đè phần tử trong mảng cấu hình bằng biến môi trường (buổi 59)

`appsettings.json` khai báo Serilog `WriteTo` là **mảng**: `[0]` Console, `[1]` File, `[2]` Seq (`http://localhost:5341`). Biến môi trường dùng **chỉ số** làm một cấp:

```
Serilog__WriteTo__2__Args__serverUrl=http://seq:5341   →   Serilog:WriteTo:2:Args:serverUrl
```

Chỉ ghi đè đúng một giá trị, các phần tử khác giữ nguyên. Cái giá: phụ thuộc **thứ tự** trong mảng — ai chèn sink mới lên trước Seq thì `2` trỏ sang sink khác mà không báo lỗi.

### P. Migration trong container — EF Core migration bundle (buổi 59)

Đến #58, bảng do bạn tạo bằng `dotnet ef database update` trên máy (cần SDK + `dotnet-ef` + source). Máy mới chạy `compose up` → DB trống → API lỗi `relation ... does not exist`. Cách làm trong container:

| Cách | Ưu | Nhược |
|---|---|---|
| `Database.Migrate()` khi API khởi động | Một dòng code | Nhiều instance cùng migrate một lúc; API cần quyền sửa schema |
| Image SDK chạy `dotnet ef database update` | Quen thuộc | Image ~1,3GB chứa source + SDK |
| **Migration bundle** (`dotnet ef migrations bundle`) | Một file chạy được, chạy **một lần** trước API, không cần SDK | Mỗi DbContext một bundle; build lâu hơn |

- Bundle = file thực thi chứa sẵn migration + code app; chạy là áp dụng migration còn thiếu, **chạy lại an toàn** (đã áp dụng thì bỏ qua — đã thử: lần hai vẫn `Done.`).
- Bundle **chạy `Program.cs` của Api** để lấy cấu hình `DbContext` (giống `dotnet ef` trên máy) → cần đủ cấu hình như API, thiếu thì `Unable to create a 'DbContext'` (đã thử).
- Compose: service `migrate` chạy xong thì **thoát** (`Exited (0)`); API chờ bằng `condition: service_completed_successfully`.

```mermaid
flowchart LR
    db["db: healthy"] --> migrate["migrate: chạy 3 bundle"]
    migrate -- "exit 0" --> api["api: start"]
    redis["redis: healthy"] --> api
    seq["seq: started"] --> api
```

### Q. `.env` và `${...}` — cấu hình thay đổi theo máy (buổi 59)

- File `.env` cạnh `compose.yaml` được compose **tự đọc**; `${API_PORT}` trong `compose.yaml` thay bằng giá trị trong `.env` (hoặc biến môi trường của shell — shell thắng `.env`).
- Giá trị mặc định / bắt buộc: `${API_PORT:-5280}` (không có → 5280), `${DB_PASSWORD:?thiếu DB_PASSWORD}` (không có → dừng, báo lỗi).
- Xem file sau khi thay biến: `docker compose config`.
- `.env` của **compose** (thay biến lúc đọc file) khác `env_file:` của **service** (nạp biến môi trường vào container). TicketHub `.gitignore` đã có `.env` → commit file mẫu `.env.example`.

### R. Cấu hình dùng chung — YAML anchor (buổi 59)

`api` và `migrate` cần cùng bộ biến (connection string, PaymentGateway, Identity). Chép hai lần → sửa một chỗ quên chỗ kia. YAML có **anchor** (`&ten`) và **alias** (`*ten`); compose cho phép khóa gốc bắt đầu bằng `x-` để chứa phần dùng chung:

```yaml
x-app-env: &app-env            # khai báo một lần
  PaymentGateway__BaseUrl: http://host.docker.internal:5118
services:
  migrate:
    environment: *app-env      # dùng nguyên
  api:
    environment:
      <<: *app-env             # gộp vào, rồi thêm / ghi đè
      Serilog__WriteTo__2__Args__serverUrl: http://seq:5341
```

### S. Biến môi trường không phải chỗ cho secret — Docker secrets (buổi 59)

| | Biến môi trường | Docker secret (file) |
|---|---|---|
| Ai đọc được | `docker inspect`, `docker compose config`, mọi process con, log lỗi in env | Chỉ process trong container đọc file `/run/secrets/<tên>` |
| Trong compose | `environment:` (giá trị nằm trong file / lệnh) | `secrets:` trỏ tới file ngoài repo |
| App đọc | Tự động (`IConfiguration`) | Image Postgres: `POSTGRES_PASSWORD_FILE`; ASP.NET Core: `AddKeyPerFile("/run/secrets")` |

- `AddKeyPerFile` (có sẵn trong shared framework của ASP.NET Core — project web **không cần** cài package `Microsoft.Extensions.Configuration.KeyPerFile`, cài thêm trên .NET 10 bị cảnh báo NU1510): **tên file là key**, nội dung file là value, `__` trong tên file = `:` → file `ConnectionStrings__TicketHub` = `ConnectionStrings:TicketHub`. Thêm **sau** các nguồn mặc định → thắng biến môi trường.
- Compose (không dùng Swarm) gắn secret bằng bind mount file từ máy → secret vẫn là file **thường** trên máy bạn; giá trị là: không nằm trong repo, không lộ qua `inspect`, đổi chỗ lưu (vault, Kubernetes secret) mà app không đổi code.
- `POSTGRES_PASSWORD_FILE` chỉ dùng lúc **khởi tạo** database (volume rỗng) — volume `tickethub-pgdata` đã có thì mật khẩu cũ vẫn giữ (mục 12, bẫy D).

### T. Issuer ≠ địa chỉ lấy metadata — API trong container nối Identity trên máy (buổi 59)

JwtBearer kiểm token bằng **metadata** của Identity: tải `/.well-known/openid-configuration` → lấy `issuer` và `jwks_uri` → tải khóa ký → so chữ ký + `iss` trong token.

| | Giá trị | Ai cần |
|---|---|---|
| **Issuer** (`Identity:Authority`) | `https://localhost:7026/` — Identity cấu hình cứng, ghi vào mọi token | Phải **khớp** `iss` trong token |
| **Metadata** (`Identity:MetadataAddress`) | `https://host.docker.internal:7026/.well-known/openid-configuration` | Địa chỉ container **gọi được** |

- Mặc định metadata = `Authority + /.well-known/...` → container gọi `localhost:7026` = chính nó → không tải được.
- Gọi qua `host.docker.internal` (tới được cả dịch vụ chỉ nghe ở `127.0.0.1` trên máy — đã thử): discovery vẫn trả `issuer: https://localhost:7026/` (khớp token), còn `jwks_uri` tự theo địa chỉ đã gọi → `https://host.docker.internal:7026/.well-known/jwks`.
- Còn chứng chỉ: chứng chỉ dev của Identity cấp cho `localhost`, container **không tin** → `certificate verify failed`. Chạy local thì cho phép bỏ qua kiểm chứng chỉ **qua một cờ cấu hình chỉ bật trong compose của máy dev**; Identity thật có chứng chỉ hợp lệ thì không bật.

### U. "Một lệnh" cần gì sẵn trên máy (buổi 59)

`docker compose up -d --build` dựng mọi thứ **trong** compose. Bên ngoài còn: volume `tickethub-pgdata` (`external` → máy mới `docker volume create tickethub-pgdata` một lần), các file `secrets/` (không có trong repo — chép từ mẫu), Identity và FakeGateway đang chạy (chỉ cần cho endpoint đăng nhập / thanh toán). Đó là cái giá của việc giữ dữ liệu an toàn (`down -v` không xóa được) và giữ secret ngoài repo.

---

## 3. Code & Kịch Bản Thực Hành (Code & Verify)

### A. Viết Dockerfile cho TicketHub — từng bước (buổi 57)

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

### B. Thấy cache làm việc (buổi 57)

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

### C. Thiếu `.dockerignore` thì sao (buổi 57)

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

### D. Viết `compose.yaml` cho TicketHub — từng bước (buổi 58)

**Đã tạo sẵn** trên repo TicketHub (chưa commit): `compose.yaml` có service `db`, `redis` (image, biến môi trường, cổng, volume) và chỗ bạn viết đánh dấu `TODO (bước N)`.

Mọi lệnh chạy ở **thư mục gốc TicketHub**. Lệnh dưới đây chạy được ở cả cmd và PowerShell.

**Bước 0 — dừng container cũ.** `tickethub-db`, `tickethub-redis` (tạo bằng `docker run`) đang giữ cổng 5432, 6379 và volume `tickethub-pgdata`:

```cmd
docker stop tickethub-db tickethub-redis
```

> **Không bao giờ** chạy hai Postgres trên cùng một volume. Đã thử trên volume nháp: Postgres thứ hai vẫn khởi động bình thường trên thư mục dữ liệu mà Postgres thứ nhất đang dùng, còn chạy "khôi phục" (`redo starts at ...`) — hai process cùng ghi một thư mục dữ liệu là cách nhanh nhất để hỏng database. Lần này trùng cổng 5432 tình cờ chặn được (`Bind for 0.0.0.0:5432 failed: port is already allocated` → container mới không start), nhưng đừng dựa vào may mắn đó.

**Bước 1 — Postgres + Redis, xem chuyện volume.** Chưa sửa gì, chạy luôn hai service có sẵn:

```cmd
docker compose up -d db redis
docker volume ls
docker compose exec db psql -U postgres -d tickethub -c "select count(*) from events.events"
```

> **Đoán 1:** `docker volume ls` có thêm volume nào? Câu `select` trả về số sự kiện của bạn không?

<details>
<summary>Đã thử</summary>

- Có thêm volume **`tickethub_pgdata`** (tiền tố tên project + `_`) — compose tạo mới vì khai báo `pgdata:` không nói gì thêm.
- Volume mới **rỗng** → Postgres tạo database `tickethub` trống → `ERROR: relation "events.events" does not exist`. Nếu chạy API lúc này: `relation "booking.orders" does not exist` (đã thử).
- Dữ liệu thật vẫn nằm yên trong `tickethub-pgdata` — chỉ là compose không dùng nó.
- Khi làm còn thấy thêm một volume tên là chuỗi mã (`b033b8e4...`): **volume ẩn danh** của Redis — image `redis` khai báo `VOLUME /data`, container không gắn gì vào `/data` thì Docker tự tạo volume không tên. Các volume tên mã khác trong `docker volume ls` phần lớn cũng sinh ra như vậy từ các container cũ. Redis của TicketHub chỉ là cache nên không cần giữ.
</details>

Sửa (TODO bước 1): khai báo `pgdata` dùng volume có sẵn (mục 2.K: `name` + `external: true`). Dọn volume rỗng vừa tạo rồi chạy lại:

```cmd
docker compose down
docker volume rm tickethub_pgdata
docker compose up -d db redis
docker compose exec db psql -U postgres -d tickethub -c "select count(*) from events.events"
```

→ phải ra số sự kiện của bạn. `dotnet run` (cổng 5200) lúc này vẫn chạy được như cũ vì `db`, `redis` mở cổng 5432, 6379 ra máy.

**Bước 2 — service `api`.** Viết service `api` (TODO bước 2): `build: .`, `ports: "5280:8080"`, `environment` gồm 5 biến như lệnh `docker run` ở #57, `depends_on: [db, redis]`. Cố tình chép connection string **y như `appsettings.Development.json`** (`Host=localhost;...`, `localhost:6379`) để thấy chuyện gì xảy ra:

```cmd
docker compose up -d --build
docker compose ps
curl http://localhost:5280/health
```

Đợi khoảng 1–2 phút rồi `docker compose ps -a` lần nữa.

> **Đoán 2:** Lần `ps` đầu, `api` ở trạng thái gì? `curl` trả gì? Sau 1–2 phút thì sao, exit code bao nhiêu?

<details>
<summary>Đã thử</summary>

- Lần đầu: `api` **`Up`**, nhưng `curl` không nhận được gì (kết nối bị đóng) — app chưa mở cổng, còn kẹt ở bước khởi tạo Hangfire (thử kết nối DB đi thử lại).
- Khoảng **1 phút** sau: `Exited (0)`. Log:

```
[06:49:56 FTL] () Application terminated unexpectedly
Npgsql.NpgsqlException (0x80004005): Failed to connect to 127.0.0.1:5432
 ---> System.Net.Sockets.SocketException (111): Connection refused
```

`localhost` trong container `api` là chính nó (mục 2.J). Và một lần nữa: **sập nhưng exit code 0**.
</details>

**Bước 3 — `restart` và exit code.** Thêm `restart: on-failure` cho `api` (TODO bước 3), giữ nguyên `localhost`, chạy lại `docker compose up -d`, đợi 1–2 phút.

> **Đoán 3:** Lần này `api` có được khởi động lại không?

<details>
<summary>Đã thử</summary>

**Không.** `on-failure` chỉ bật lại khi exit code ≠ 0; app trả 0 → Docker coi là tắt bình thường (đã thử: `restarts=0`).

Sửa trong `src/TicketHub.Api/Program.cs`, khối `catch` cuối file:

```csharp
catch (Exception ex)
{
    Log.Fatal(ex, "Application terminated unexpectedly");
    Environment.ExitCode = 1;   // để Docker / Kubernetes biết là lỗi → restart: on-failure bật lại
}
```

`up -d --build` lại → `docker compose ps` thấy `api` **`Restarting (1)`**; đã thử: 9 lần khởi động lại trong 30 giây đầu (giãn cách tăng dần).

Vì sao không `return 1;`? `Program.cs` dùng top-level statements: có một `return 1` thì **mọi** nhánh phải trả giá trị → `error CS0161: not all code paths return a value` (đã thử). `Environment.ExitCode = 1` không đổi kiểu trả về.
</details>

Giờ sửa connection string cho đúng: `Host=db;...` và `redis:6379`. `PaymentGateway__BaseUrl` vẫn là `http://host.docker.internal:5118` (FakeGateway chạy trên máy, không nằm trong compose). `up -d --build` → `curl http://localhost:5280/health` → `Healthy`, `curl http://localhost:5280/api/events` → sự kiện của bạn.

**Bước 4 — healthcheck.** Viết healthcheck cho `db`, `redis`, `api` và đổi `depends_on` của `api` sang `condition: service_healthy` (TODO bước 4, mẫu ở mục 2.L). Healthcheck của `api`:

```yaml
    healthcheck:
      test: ["CMD-SHELL", "wget -qO- http://localhost:8080/health || exit 1"]
      interval: 10s
      timeout: 3s
      retries: 5
      start_period: 20s   # 20 giây đầu thất bại không tính — app .NET cần thời gian khởi động
```

```cmd
docker compose down
docker compose up -d
docker compose ps
```

> **Đoán 4:** Output của `up` khác lần trước ở chỗ nào? `ps` hiện gì?

<details>
<summary>Đã thử</summary>

Bản thử đặt tên project `lab58` — trên máy bạn sẽ là `tickethub-db-1`, `tickethub-api-1`…

```
 Container lab58-db-1 Started
 Container lab58-db-1 Waiting
 Container lab58-redis-1 Waiting
 Container lab58-db-1 Healthy
 Container lab58-redis-1 Healthy
 Container lab58-api-1 Started
```

- Compose **chờ** (`Waiting`) db và redis `Healthy` rồi mới start `api`.
- `ps`: cả ba `Up ... (healthy)`. `api` ở `(health: starting)` trong khoảng đầu.
- `localhost:8080` trong healthcheck của `api` là đúng — lệnh chạy **trong** container `api`, hỏi chính nó.
</details>

**Kết quả buổi:** `docker compose up -d` dựng đủ 3 service, `docker compose ps` ba dòng `(healthy)`.

> Khi làm (30/11/2026): ba dòng `(healthy)`; `db`, `redis` `Healthy` sau 6,1 giây rồi `api` mới start; `/api/events` trả 2 sự kiện công khai (bảng `events.events` có 6 — endpoint khách chỉ trả `Published`). `curl /health` ngay sau `up` (không healthcheck) báo `Empty reply` — app chưa mở cổng; vài giây sau → `Healthy`.

### E. Khi DB chết giữa chừng (buổi 58)

Đang chạy cả ba, dừng riêng DB, đợi khoảng 1 phút:

```cmd
docker compose stop db
docker compose ps -a
```

> **Đoán 5:** `api` ở trạng thái gì? Docker có khởi động lại `api` không? `docker compose start db` thì sao?

<details>
<summary>Đã thử</summary>

- `api`: **`Up (unhealthy)`**, `curl /health` treo tới khi hết giờ (health check chờ kết nối DB), `RestartCount = 0` — Docker **không** khởi động lại container unhealthy (mục 2.M).
- `docker compose start db` → khoảng 25 giây sau `api` tự về `(healthy)`, `/health` → `Healthy`: Npgsql mở kết nối mới khi DB sống lại, không cần khởi động lại app.
</details>

### F. `down` có mất dữ liệu không (buổi 58)

```cmd
docker compose down -v
docker volume ls
docker compose up -d
docker compose exec db psql -U postgres -d tickethub -c "select count(*) from events.events"
```

> **Đoán 6:** `down -v` "xóa volume" — dữ liệu sự kiện của bạn còn không?

<details>
<summary>Đã thử</summary>

**Còn.** `-v` chỉ xóa volume do compose **tạo** ra; volume `external` compose không sở hữu nên không đụng tới (đã thử: tạo bảng đánh dấu, `down -v`, `up` → bảng vẫn còn). Nếu bước 1 không khai báo `external`, `down -v` sẽ xóa `tickethub_pgdata` cùng mọi dữ liệu trong đó.
</details>

### G. Từng bước (buổi 59)

**Đã tạo sẵn** trên TicketHub (chưa commit):
- `Dockerfile`: thêm 2 stage `migrations-build` + `migrate` (3 bundle, comment NOTE giải thích) — không cần sửa.
- `compose.yaml`: chỗ viết đánh dấu `TODO (bước N)`.
- `Program.cs`, `Auth/AuthExtensions.cs`: mỗi file một `TODO`.

Lệnh chạy ở thư mục gốc TicketHub (cmd hoặc PowerShell).

**Bước 0 — dừng Seq cũ.** `tickethub-seq` (tạo bằng `docker run`) đang giữ cổng 8081, 5341: `docker stop tickethub-seq`. Dữ liệu log cũ của nó nằm trong volume ẩn danh — không mang sang được, không sao.

**Bước 1 — Seq trong compose.** Thêm service `seq` (TODO bước 1): `image: datalust/seq:latest`, `environment` `ACCEPT_EULA: "Y"` và `SEQ_FIRSTRUN_NOAUTHENTICATION: "true"`, volume `seqdata:/data`, `ports` `"8081:80"` và `"5341:5341"` (để `dotnet run` trên máy vẫn gửi log được); khai báo volume `seqdata` ở cuối file. Chưa thêm biến Serilog cho `api`.

```cmd
docker compose up -d
```

Mở http://localhost:8081, gọi vài lần `curl http://localhost:5280/api/events`.

> **Đoán 1:** Log của API trong container có hiện trên Seq không?

<details>
<summary>Đã thử</summary>

**Không.** Sink Seq của `api` gửi tới `http://localhost:5341` — `localhost` là chính container `api` → không có Seq → sink lỗi **im lặng** (giống sink File ở #57). Log vẫn ra console (`docker compose logs api`).

Sửa (TODO bước 1 trong `environment` của `api`):

```yaml
      Serilog__WriteTo__2__Args__serverUrl: http://seq:5341
```

`up -d` lại → log hiện trên Seq (đã thử: truy vấn API của Seq thấy log `Application = TicketHub`, `MachineName` là id container). Chỉ số `2` = phần tử thứ ba của mảng `WriteTo` (mục 2.O).
</details>

**Bước 2 — service `migrate`.** Thêm service `migrate` (TODO bước 2):

```yaml
  migrate:
    build:
      context: .
      target: migrate
    environment:            # tạm chép y environment của api (bước 4 sẽ gom lại)
      ...
    depends_on:
      db:
        condition: service_healthy
```

và trong `depends_on` của `api`: `migrate: { condition: service_completed_successfully }`. **Chưa** sửa gì ở `build` của `api`.

```cmd
docker compose up -d --build
docker compose ps -a
```

> **Đoán 2:** Build lần này có gì lạ? `api` chạy gì — API hay migration?

<details>
<summary>Đã thử</summary>

- Build lâu hơn hẳn (đã thử: ~100 giây cho stage migration — cài `dotnet-ef`, build 3 bundle).
- `api` chạy **migration**, không phải API: `build` không ghi `target` thì Docker build **stage cuối cùng** của Dockerfile — giờ là `migrate` (đã thử: image build không `--target` có `Entrypoint ["sh","-c","./events && ./booking && ./payment"]`). Kết quả còn tùy `environment` của `api`:
  - Không có biến Serilog (bản thử): chạy migration xong thoát `0` → `restart: on-failure` không bật lại → `api` `Exited (0)`.
  - **Có** biến `Serilog__WriteTo__2__...` (khi làm, 01/12/2026): bundle gặp lỗi Serilog trong file đơn (Đoán 4) → exit 1 → `api` **`Restarting (1)`** mãi; `docker compose logs api` thấy `published as single-file` thay vì log của API.
- Sửa: `build` của `api` thêm `target: final`. Thêm stage vào Dockerfile thì mọi chỗ build phải ghi rõ `target`.
</details>

Sửa xong, `up -d --build` → `ps -a`:

```
tickethub-migrate-1   Exited (0)
tickethub-api-1       Up ... (healthy)
```

`docker compose logs migrate` → ba dòng `Done.` (DB của bạn đã đủ bảng nên không có gì để áp dụng). `migrate` **thoát là đúng** — nó là việc chạy một lần.

**Bước 3 — `.env`.** Tạo file `.env` cạnh `compose.yaml`:

```
API_PORT=5280
```

Đổi `ports` của `api` thành `"${API_PORT:-5280}:8080"` (TODO bước 3). Thử: `docker compose config` (xem dòng `published`), đổi `API_PORT=5281`, `up -d`, `curl http://localhost:5281/health`; xong trả về 5280.

> **Đoán 3:** `git status` có hiện file `.env` không?

<details>
<summary>Đã thử</summary>

Không — `.gitignore` của TicketHub đã có dòng `.env` (mẫu `dotnet new gitignore`). Muốn người khác biết cần biến gì thì commit file mẫu `.env.example` (cùng nội dung, giá trị mẫu).
</details>

**Bước 4 — gom cấu hình dùng chung.** Thêm `x-app-env: &app-env` ở đầu file (TODO bước 4) chứa các biến chung của `api` và `migrate`; `migrate` dùng `environment: *app-env`; `api` dùng `<<: *app-env` rồi thêm biến Serilog. `docker compose config` để thấy kết quả sau khi gộp.

> **Đoán 4:** Nếu để luôn biến `Serilog__WriteTo__2__Args__serverUrl` trong `x-app-env` (cả `migrate` dùng) thì sao?

<details>
<summary>Đã thử</summary>

`migrate` **lỗi**, `api` không start (`service "migrate" didn't complete successfully: exit 1`):

```
System.InvalidOperationException: No Serilog:Using configuration section is defined and no Serilog assemblies were found.
This is most likely because the application is published as single-file.
```

Bundle là **một file** và không mang `appsettings.json` → section `Serilog` chỉ có đúng một giá trị từ biến môi trường → Serilog đi tìm sink trong assembly, không tìm được trong file đơn. Không có biến đó thì `Program.cs` không có section Serilog nào, bỏ qua. → Cấu hình chung chỉ để thứ **cả hai** cần.
</details>

**Bước 5 — secrets.**

1. Tạo thư mục `secrets/` với hai file (**không** xuống dòng cuối file):
   - `secrets/postgres_password.txt`: `postgres`
   - `secrets/tickethub_connection.txt`: `Host=db;Port=5432;Database=tickethub;Username=postgres;Password=postgres`
2. `git status` → thấy `secrets/` → thêm dòng `secrets/` vào `.gitignore` → `git status` lại.
3. `compose.yaml` (TODO bước 5): khai báo ở cuối file

   ```yaml
   secrets:
     postgres_password:
       file: ./secrets/postgres_password.txt
     tickethub_connection:
       file: ./secrets/tickethub_connection.txt
   ```

   `db`: thay `POSTGRES_PASSWORD` bằng `POSTGRES_PASSWORD_FILE: /run/secrets/postgres_password`, thêm `secrets: [postgres_password]`. `api` và `migrate`: bỏ `ConnectionStrings__TicketHub` khỏi environment, thêm

   ```yaml
       secrets:
         - source: tickethub_connection
           target: ConnectionStrings__TicketHub   # tên file trong /run/secrets = key cấu hình
   ```
4. `Program.cs` (TODO bước 5), ngay sau `CreateBuilder`: `builder.Configuration.AddKeyPerFile("/run/secrets", optional: true);` — không cần cài package (có sẵn trong ASP.NET Core). `optional: true` → chạy `dotnet run` trên Windows (không có thư mục đó) vẫn bình thường.

Trước khi `up`, xem biến môi trường của `api` **hiện tại** (bản #58):

```cmd
docker inspect tickethub-api-1 --format "{{range .Config.Env}}{{println .}}{{end}}"
```

rồi `docker compose up -d --build` và chạy lại lệnh `inspect`.

> **Đoán 5:** Hai lần `inspect` khác nhau chỗ nào?

<details>
<summary>Đã thử</summary>

- Trước: có dòng `ConnectionStrings__TicketHub=Host=db;...;Password=postgres` — ai chạy được `docker inspect` là đọc được mật khẩu.
- Sau: **không** còn dòng nào chứa mật khẩu (đã thử: `grep -ci password` → 0). Connection string nằm trong file `/run/secrets/ConnectionStrings__TicketHub` bên trong container; `/health` vẫn `Healthy`, `migrate` vẫn `Done.` (bundle chạy `Program.cs` nên cũng đọc được secret qua `AddKeyPerFile`).
- `docker compose config` cũng chỉ in **đường dẫn** file secret, không in nội dung.
</details>

**Bước 6 — xác thực qua Identity.** Bật Identity (profile `https`, cổng 7026). Lấy token: `.\scripts\get-test-token.ps1` (PowerShell; token chép vào clipboard). Gọi endpoint cần đăng nhập:

```powershell
$t = Get-Clipboard
curl.exe -s -o NUL -w "%{http_code}`n" -H "Authorization: Bearer $t" http://localhost:5280/api/orders/00000000-0000-0000-0000-000000000001
```

Code (TODO bước 6 trong `AuthExtensions.cs`), sau `NameClaimType`:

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

Thêm vào environment của `api` **trước tiên chỉ** `Identity__MetadataAddress: https://host.docker.internal:7026/.well-known/openid-configuration`, `up -d --build`, gọi lại.

> **Đoán 6:** Trước khi sửa (chỉ `Authority`) và sau khi thêm `MetadataAddress` — mỗi lần gọi có token trả mã gì? Lỗi trong log nói gì?

<details>
<summary>Đã thử</summary>

| Cấu hình | Có token | Không token |
|---|---|---|
| Chỉ `Authority` | **401** | 401 |
| + `MetadataAddress` | **401** | 401 |
| + `AcceptAnyServerCertificate: "true"` | **404** — đã xác thực, đơn không tồn tại | 401 |

Cả hai lần 401 log (bật `Serilog__MinimumLevel__Override__Microsoft.AspNetCore: Information` mới thấy) đều là:

```
Bearer was not authenticated. Failure message: IDX10204: Unable to validate issuer.
validationParameters.ValidIssuer is null or whitespace AND validationParameters.ValidIssuers is null or empty.
```

Thông báo nói về **issuer** nhưng nguyên nhân thật là **không tải được metadata** (lần 1: `localhost` là container; lần 2: chứng chỉ không tin được) → JwtBearer không có issuer để so. Thấy IDX10204 khi chạy container → kiểm tra metadata tải được chưa trước.

Thêm `Identity__AcceptAnyServerCertificate: "true"` → 404.
</details>

**Bước 7 — một lệnh.**

```cmd
docker compose down
docker compose up -d --build
docker compose ps -a
```

**Kết quả buổi:** một lệnh `up` dựng `db`, `redis`, `seq` → `migrate` (Exited 0) → `api` (healthy); `/health` → `Healthy`, `/api/events` có dữ liệu, log trên Seq, gọi bằng token → 404 (đã xác thực).

> Khi làm (01/12/2026): đạt — `migrate` `Exited (0)`, `api` / `db` / `redis` `(healthy)`, Seq nhận 40 log của TicketHub, token → 404. Gặp thêm: khai báo `seqdata` là `external` khi volume chưa có → `external volume "tickethub-seqdata" not found` (volume log để compose tự tạo); `ports: - ${API_PORT:-5280}` thiếu `:8080` → mở nhầm cổng trong container ra cổng ngẫu nhiên; `depends_on: migrate: condition: service_healthy` → sai (migrate không bao giờ healthy); `curl -w "%{http_code}`n"` trong PowerShell 5.1 làm tách tham số → thêm hai dòng `000` (bỏ `` `n ``).

<details>
<summary>Đã thử (trên volume nháp rỗng, image đã build)</summary>

```
 Container lab59-db-1 Healthy
 Container lab59-migrate-1 Started
 Container lab59-redis-1 Healthy
 Container lab59-migrate-1 Exited
 Container lab59-api-1 Started
```

6 giây cho lệnh `up`; DB **rỗng** → `migrate` tạo đủ bảng 3 schema (events 4, booking 4, payment 2) → `api` healthy, `/api/events` 200.
</details>

### H. Bản `compose.yaml` hoàn chỉnh (tham khảo sau khi làm) (buổi 59)

<details>
<summary>Lời giải</summary>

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

`{ ... }` và `[ ... ]` là cách viết YAML trên một dòng — tương đương dạng nhiều dòng.
</details>

---

## 4. Bẫy thường gặp & Best Practices (Gotchas)

### A. Không có `.dockerignore` (buổi 57)
`bin/`, `obj/` của máy Windows lọt vào image → lỗi `MSB4018` khó hiểu (đường dẫn `C:\...` trong Linux), context to, build chậm; `.git/` lọt vào còn có thể mang theo lịch sử có secret. → Luôn tạo `.dockerignore` cùng lúc với Dockerfile. Trên repo thật khi làm: context **52,83MB** khi thiếu, **12kB** khi có.

### B. `COPY . .` trước `restore` (buổi 57)
Mất cache restore: sửa một dòng code cũng tải lại toàn bộ package. → Chép `.csproj` → `restore` → chép code → `publish --no-restore`. Thêm project mới phải thêm dòng `COPY .csproj` tương ứng — quên thì `restore` bỏ qua project đó, đến `publish --no-restore` mới gãy: `error NETSDK1004: Assets file '.../TicketHub.Notification/obj/project.assets.json' not found` (đã thử bằng cách bỏ dòng của Notification).

### C. Image nhỏ thiếu thứ app cần (buổi 57)
Alpine / Chiseled không có `tzdata`, ICU: `FindSystemTimeZoneById` ném `TimeZoneNotFoundException`, văn hóa `vi-VN` không có. Lỗi chỉ lộ **khi chạy**, build vẫn xanh. → Đổi image nền thì chạy thử app (và test) trong container, không chỉ build.

### D. Ghi file khi chạy bằng user không phải root (buổi 57)
Thư mục do `COPY` / `WORKDIR` tạo thuộc root → app không ghi được; Serilog File lỗi **im lặng**. → `mkdir` + `chown $APP_UID` trước `USER`, hoặc (tốt hơn) log ra console / Seq, dữ liệu cần giữ để ở volume.

### E. Quên container là Production và `localhost` là chính nó (buổi 57)
App sập vì thiếu cấu hình chỉ có trong `appsettings.Development.json`; gọi DB / Redis bằng `localhost` thì chạm vào chính container. → Truyền cấu hình bằng `-e` (dấu `__`), máy host là `host.docker.internal`, container khác dùng tên service (#58).

### F. App nuốt exception khi khởi động → exit code 0 (buổi 57)
`try / catch` quanh `app.Run()` ghi `Log.Fatal` rồi thoát bình thường → Docker thấy exit code 0, `restart: on-failure` không bật lại. → Trong `catch` trả mã lỗi (`return 1;` hoặc `Environment.ExitCode = 1`) — sửa ở #58 khi dựng compose.

### G. Chạy bằng image SDK / tag `latest` (buổi 57)
Image SDK to gấp ~4 lần (1,3GB so với 342MB), có compiler và NuGet trong môi trường chạy. `latest` đổi phiên bản lúc nào không biết → build hôm nay khác hôm qua. → Multi-stage với final là `aspnet`, tag ghi rõ (`10.0`, `10.0-alpine`).

### H. Viết `.dockerignore` như `.gitignore` (buổi 57)
`logs/`, `*.user` chỉ khớp ở **gốc** context → `src/TicketHub.Api/logs`, `TicketHub.Api.csproj.user` vẫn lọt. → Mẫu cho mọi cấp phải có `**/` (`**/logs/`, `**/*.user`). Kiểm tra nhanh: Dockerfile tạm `FROM alpine` + `COPY . /ctx` + `RUN find /ctx -type f` để xem thật sự gửi đi những gì.

### I. Dấu `\` nối dòng đặt giữa dòng (buổi 57)
`RUN dotnet publish x.csproj \ -c Release \ -o /app` (một dòng) → `\ ` thành "dấu cách thật" dính vào tham số sau → `error MSB1008: Only one project can be specified`. `\` chỉ nối dòng khi là **ký tự cuối dòng**. Tương tự ở terminal: PowerShell nối dòng bằng `` ` ``, cmd bằng `^`.

### J. Dòng `Cannot load library libgssapi_krb5.so.2` lúc khởi động (buổi 57)
Npgsql mặc định thử mã hóa GSS (Kerberos) khi mở kết nối; image `aspnet` không có thư viện `libgssapi_krb5` → in dòng này rồi bỏ qua, app vẫn chạy bình thường (đã thử: `Healthy`). Không dùng Kerberos thì thêm `GSS Encryption Mode=Disable` vào connection string → dòng này biến mất (đã thử trên bản alpine).

### K. Quên `external` → database rỗng (buổi 58)
Khai báo `pgdata:` trơn → compose tạo `tickethub_pgdata` mới, app chạy trên DB trống (`relation ... does not exist`) — tưởng mất dữ liệu. → Volume có sẵn phải có `name:` + `external: true`.

### L. Hai Postgres trên cùng một volume (buổi 58)
Container cũ (`docker run`) và container compose cùng gắn `tickethub-pgdata` → Postgres thứ hai vẫn khởi động (đã thử), hai process cùng ghi một thư mục dữ liệu. → Dừng (hoặc xóa) container cũ trước khi `up`; mỗi volume dữ liệu chỉ một container dùng.

### M. Dùng `localhost` để gọi service khác (buổi 58)
`localhost` trong container là chính nó → API treo ~1 phút rồi sập. → Trong compose gọi bằng **tên service** (`db`, `redis`); `localhost` chỉ đúng khi tự hỏi mình (healthcheck).

### N. `depends_on` trơn tưởng là "chờ sẵn sàng" (buổi 58)
Chỉ chờ container start; `Up` không có nghĩa app chạy được. → `healthcheck` + `condition: service_healthy`; xem trạng thái thật bằng `ps` (healthy) và `logs`, không chỉ `Up`.

### O. App sập trả exit code 0 (buổi 58)
`restart: on-failure` không bật lại. → `Environment.ExitCode = 1` trong `catch` (không phải `return 1;` — lỗi CS0161 với top-level statements).

### P. Tưởng Docker tự khởi động lại container `unhealthy` (buổi 58)
Docker thường chỉ **báo** unhealthy; tự thay container khi unhealthy là việc của Kubernetes / Swarm. → App nên tự phục hồi kết nối (TicketHub làm được); `restart` chỉ giúp khi process **thoát**.

### Q. `down -v` thói quen (buổi 58)
Xóa sạch mọi volume compose tạo, kể cả database. → Dữ liệu cần giữ để ở volume `external`; `down -v` chỉ dùng khi chắc chắn muốn làm lại từ đầu.

### R. YAML: kiểu dữ liệu và thụt lề (gặp khi làm) (buổi 58)
- `depends_on: db, redis` là **một chuỗi**, không phải danh sách → `services.api.depends_on must be a array`. Viết `- db` / `- redis` hoặc `[db, redis]`.
- `healthcheck:` thụt 2 dấu cách (ngang `api:`) → YAML hiểu là **service mới** tên `healthcheck` → `services.healthcheck additional properties 'test', ... not allowed`. Thuộc tính của service phải thụt 4, con của nó thụt 6.
- Kiểm tra file trước khi chạy: `docker compose config -q` (không in gì = hợp lệ; chỉ đọc file, không tạo gì).

### S. Thêm stage vào Dockerfile, quên `target` (buổi 59)
Không ghi `target` → Docker build **stage cuối**. Thêm stage `migrate` sau `final` → `api` âm thầm thành image migration (chạy xong thoát 0). → Có nhiều stage cuối cùng thì mọi chỗ build ghi `target`.

### T. Bundle build cho sai hệ điều hành (buổi 59)
Image SDK là Debian (glibc), image chạy là Alpine (musl). Bundle không ghi `-r linux-musl-x64` → `sh: ./events: not found` dù `ls` thấy file (thiếu trình nạp của glibc, không phải thiếu file). `--self-contained` chạy được nhưng mỗi bundle mang cả runtime → image 630MB thay vì 352MB.

### U. Bundle cần đủ cấu hình của `Program.cs` (buổi 59)
Bundle chạy `Program.cs` để dựng `DbContext` → thiếu `PaymentGateway` / `Identity` thì `Unable to create a 'DbContext'`. Ngược lại, cấu hình **thừa** cũng có thể hỏng (Serilog trong file đơn — Đoán 4). → `migrate` nhận đúng bộ cấu hình chung, không nhận phần riêng của `api`.

### V. Chỉ số mảng trong biến môi trường (buổi 59)
`Serilog__WriteTo__2__...` gắn với **vị trí** trong `appsettings.json`. Thêm / bớt sink phía trước → ghi đè nhầm sink, không lỗi. → Ghi chú cạnh mảng trong `appsettings.json`, hoặc đặt cấu hình sink ở dạng object có tên.

### W. Secret trong biến môi trường / trong repo (buổi 59)
`environment:` có mật khẩu → lộ qua `docker inspect`, `docker compose config`, log in env; file `.env` / `secrets/` quên `.gitignore` → lộ lên git (lịch sử git giữ mãi). → Secret ở file ngoài repo, `.gitignore` trước khi tạo file, commit file `*.example`.

### X. IDX10204 "Unable to validate issuer" khi chạy container (buổi 59)
Nghe như sai issuer nhưng thường là **không tải được metadata** (`localhost`, chứng chỉ, mạng). → Kiểm tra từ trong container: `wget -qO- https://host.docker.internal:7026/.well-known/openid-configuration`.

### Y. Bỏ qua kiểm chứng chỉ ở nơi không phải máy dev (buổi 59)
`DangerousAcceptAnyServerCertificateValidator` cho phép bất kỳ ai giả làm Identity → ký token giả vẫn qua. → Chỉ bật bằng cờ cấu hình **chỉ có trong compose của máy dev**; Identity thật (chứng chỉ hợp lệ) không bao giờ bật.

---

## 5. Câu hỏi tự vấn kiểm tra (Self-Check Q&A)

**Câu hỏi 1:** Multi-stage build giải quyết vấn đề gì? Vì sao Dockerfile chép các file `.csproj` và chạy `restore` **trước** khi chép code?

- **Trả lời**:
  - Image SDK có compiler, NuGet, MSBuild — cần để build nhưng thừa khi chạy. Multi-stage: một Dockerfile nhiều `FROM`, stage sau chỉ nhặt kết quả của stage trước bằng `COPY --from`; image cuối chỉ gồm stage cuối → nhỏ (ít tải, ít lưu), ít bề mặt tấn công (không SDK, không **source code**), build lặp lại được trên mọi máy không cần cài .NET SDK.
  - Chép `.csproj` + `restore` trước là vì **cache**: `restore` chậm (tải package) và chỉ phụ thuộc `.csproj`; Docker dùng lại cache tới lệnh đầu tiên thay đổi → sửa `.cs` chỉ chạy lại từ `COPY src/` trở xuống, `restore` CACHED (thấy ở 3.B: 16 giây). Viết `COPY . .` rồi `restore` → sửa một dòng code cũng tải lại toàn bộ package. Quy tắc: **ít đổi lên trên, hay đổi xuống dưới**.
  - *Nhận xét:* ý multi-stage đúng và đủ. Ý thứ hai trả lời lần đầu là "cần những thứ này mới chạy được code" — đúng nhưng không phải lý do *tách riêng*; lý do là cache (đã bổ sung).

**Câu hỏi 2:** Image build xanh, chạy `dotnet run` trên máy vẫn ổn, nhưng container sập hoặc chạy sai. Kể ít nhất 4 khác biệt giữa hai môi trường mà buổi này gặp, và cách xử lý từng cái.

- **Trả lời**:

  | Khác biệt | Hậu quả | Xử lý |
  |---|---|---|
  | Môi trường **Production** (không có launchSettings) | Không đọc `appsettings.Development.json` → thiếu connection string, app sập; `/swagger` 404 | Truyền cấu hình bằng `-e ConnectionStrings__TicketHub=...` (`__` thay `:`); Swagger tắt là chủ ý |
  | User **không phải root** (`USER $APP_UID`) | `/app` thuộc root → Serilog không tạo được `logs/`, lỗi im lặng | `RUN mkdir logs && chown $APP_UID logs` trước `USER` |
  | Image nhỏ **thiếu tzdata** (Alpine / Chiseled) | `FindSystemTimeZoneById` ném lỗi → sập lúc khởi động | `RUN apk add --no-cache tzdata` |
  | **`localhost`** là chính container | Gọi DB / Redis / Identity bằng `localhost` không tới máy host | `host.docker.internal` (container khác: tên service — #58) |
  | Cổng **8080** thay vì 5200 | Gọi nhầm cổng | `-p 5280:8080` |

  - *Nhận xét:* nêu được 3 ý (Swagger / Production, connection string, file log) — đạt 3/4. Hai chỗ chưa chính xác: container **vẫn đọc** `appsettings.json`, chỉ không đọc `appsettings.Development.json`; với log phải tạo **thư mục** và **`chown`** (nguyên nhân là user không phải root), tạo thư mục không thôi vẫn thuộc root. Thiếu múi giờ (chính lỗi làm sập ở bước 5), `localhost`, cổng 8080.

**Câu hỏi 3:** `aspnet:10.0`, `10.0-alpine`, `10.0-noble-chiseled` — bạn chọn cái nào cho TicketHub, đánh đổi là gì?

- **Trả lời**:
  - Chọn **`10.0-alpine`**: 205MB (đạt < 250MB), có shell (`docker exec ... sh` để xem file, quyền — đã dùng ở bước 6), cài thêm gói được bằng `apk`.
  - Đánh đổi: không có **tzdata** (phải `apk add tzdata`), không có **ICU** (chế độ invariant — không định dạng theo `vi-VN`; TicketHub không dùng nên không sao), thư viện C là **musl** chứ không phải glibc (thư viện native viết cho glibc có thể không chạy).
  - `aspnet:10.0`: đủ mọi thứ, ít bất ngờ nhất nhưng 367MB — không đạt. `noble-chiseled`: 211MB, ít lỗ hổng nhất, nhưng **không có shell** → không `docker exec sh` để gỡ lỗi được, thêm múi giờ phải `COPY --from=build /usr/share/zoneinfo`. Hợp cho production khi đã ổn định.
  - *Nhận xét:* chọn hợp lý, nhưng đánh đổi mới nêu một ý (múi giờ). Thiếu ICU / musl, và chưa so với hai lựa chọn còn lại (vì sao không chọn `aspnet:10.0`, vì sao không chọn chiseled).

**Câu hỏi 4:** Trong compose, container `api` gọi Postgres bằng địa chỉ nào, còn `dotnet run` trên máy gọi bằng địa chỉ nào? `ports: "5432:5432"` dùng cho ai?

- **Trả lời**:
  - Container `api` gọi bằng **tên service** `db`, cổng **5432 trong container** — cùng network của compose, DNS của Docker phân giải `db` ra IP container; không cần `ports`.
  - `dotnet run` trên máy gọi `localhost:5432` — cổng **trên máy host**, chỉ có khi khai báo `ports: "5432:5432"`.
  - `ports` chỉ để **máy host** (dotnet run, DBeaver) vào được container. Không ai trên máy cần vào DB thì bỏ `ports` của `db` → DB không lộ ra ngoài.
  - *Nhận xét:* đúng và đủ hai ý chính. Có thể nói thêm: `ports` sinh ra chỉ cho máy host, bỏ đi thì an toàn hơn.

**Câu hỏi 5:** `depends_on`, `healthcheck`, `restart: on-failure` — mỗi cái giải quyết vấn đề gì, và vì sao TicketHub phải sửa `Program.cs` thì `restart: on-failure` mới có tác dụng?

- **Trả lời**:
  - `depends_on`: thứ tự **start** — `db` start trước `api`. Trơn thì chỉ chờ container start, **không** chờ Postgres nhận kết nối; `Up` ≠ app sẵn sàng.
  - `healthcheck`: lệnh Docker chạy định kỳ trong container, exit 0 = khỏe. Dùng để (1) ghép với `condition: service_healthy` → compose **chờ** db / redis khỏe rồi mới start api (dòng `Healthy` sau 6,1 giây); (2) thấy trạng thái thật trong `ps`. Docker **không** khởi động lại container `unhealthy` (thí nghiệm E).
  - `restart: on-failure`: khởi động lại khi process **thoát với exit code ≠ 0** — Docker chỉ biết con số đó.
  - TicketHub: `catch` ghi `Log.Fatal` rồi để chương trình kết thúc êm → exit **0** → Docker coi là tắt bình thường (`restarts=0`). Thêm `Environment.ExitCode = 1` → `restarts=1`. Không dùng `return 1;` vì top-level statements bắt mọi nhánh trả giá trị (CS0161).
  - Chốt: **`depends_on` + `healthcheck` lo thứ tự lúc khởi động; `restart` lo khi process chết; `unhealthy` Docker chỉ báo.**
  - *Nhận xét:* từng ý đúng, nhưng thiếu chỗ chúng nối với nhau: `depends_on` trơn không chờ "sẵn sàng", healthcheck mới làm được điều đó qua `condition: service_healthy`; healthcheck không tự khởi động lại; "lỗi" với `restart` nghĩa là exit code ≠ 0.

**Câu hỏi 6:** Làm sao để `compose.yaml` dùng lại dữ liệu Postgres đang có mà không mất? `docker compose down` và `down -v` khác nhau thế nào với volume đó?

- **Trả lời**:
  - Khai báo volume với `name: tickethub-pgdata` + `external: true` → compose dùng volume có sẵn thay vì tạo `tickethub_pgdata` mới (rỗng).
  - `down`: xóa container + network, giữ mọi volume. `down -v`: xóa thêm volume compose **tạo ra**; volume `external` compose không sở hữu nên vẫn giữ (thí nghiệm F: vẫn 6 sự kiện).
  - *Nhận xét:* đúng. Đoán 6 lúc làm là "mất" — đúng với volume compose tạo, nhưng quên rằng mình đã khai báo `external`.

**Câu hỏi 7:** Vì sao chạy migration bằng một service `migrate` riêng (bundle) thay vì gọi `Database.Migrate()` trong `Program.cs` của API? Compose làm sao để API chỉ start sau khi migration xong?

- **Trả lời**:
  - Bundle = file chạy được chứa sẵn migration + code app; chạy là áp dụng migration còn thiếu, chạy lại an toàn.
  - Tách riêng thay vì `Database.Migrate()` trong API: (1) scale API nhiều instance thì tất cả cùng migrate một lúc — `migrate` chạy **một lần** trước tất cả; (2) API không cần giữ quyền sửa schema suốt lúc chạy; (3) migration hỏng → `migrate` `Exited (1)`, API không khởi động trên schema dở dang; (4) không cần SDK / source trong image chạy.
  - API chờ bằng `depends_on: migrate: condition: service_completed_successfully` — chờ `migrate` **thoát với exit 0** (không dùng `service_healthy` được vì `migrate` thoát, không bao giờ healthy); `migrate` lỗi → API không start (`dependency migrate failed to start`).
  - *Nhận xét:* đúng ý bundle và `depends_on` (nhưng chưa nói rõ điều kiện `service_completed_successfully`). Thiếu vế chính của câu hỏi: vì sao tách riêng thay vì `Database.Migrate()`.

**Câu hỏi 8:** Mật khẩu DB nên để ở `environment`, `.env` hay Docker secret? Mỗi cách lộ ở đâu? `AddKeyPerFile` đọc secret thế nào?

- **Trả lời**:

  | Cách | Lộ ở đâu |
  |---|---|
  | `environment:` trong `compose.yaml` | Trong file đã commit → **git**; `docker inspect`, `docker compose config` |
  | `.env` + `${...}` | Không lên git (`.gitignore`), nhưng vẫn thành **biến môi trường** → `docker inspect`, process con, log lỗi in env |
  | Docker secret | Chỉ là file `/run/secrets/<tên>` trong container; `inspect` / `config` chỉ thấy **đường dẫn** |

  - Chọn **Docker secret**. Compose không Swarm gắn secret từ file thường trên máy — giá trị là: không lên repo, không lộ qua `inspect`, đổi chỗ lưu (vault, Kubernetes secret) app không đổi code.
  - `AddKeyPerFile("/run/secrets", optional: true)`: mỗi file là một key, **tên file = key** (`__` = `:`), **nội dung = value**; thêm sau biến môi trường nên thắng. Có sẵn trong ASP.NET Core, không cần package.
  - *Nhận xét:* chọn đúng, giải thích `AddKeyPerFile` đúng. Bỏ qua vế "mỗi cách lộ ở đâu" — cũng là lý do để chọn secret.

**Câu hỏi 9:** API trong container nhận token do Identity trên máy cấp. `Identity:Authority` và `Identity:MetadataAddress` khác nhau thế nào, vì sao cần cả hai? Vì sao lỗi lại là IDX10204?

- **Trả lời**:
  - `Authority` = issuer Identity cấu hình cứng, ghi vào mọi token → phải **khớp `iss`**. `MetadataAddress` = địa chỉ **container gọi được** để tải discovery + khóa ký (`https://host.docker.internal:7026/.well-known/openid-configuration`).
  - Cần cả hai: chỉ `Authority` → metadata mặc định ở `localhost:7026` = chính container → không tải được; đổi `Authority` sang `host.docker.internal` → không khớp `iss = https://localhost:7026/`. Tách **giá trị để so** và **địa chỉ để gọi**. Thêm `AcceptAnyServerCertificate` vì chứng chỉ dev (cấp cho `localhost`, chỉ Windows tin) không hợp lệ từ container — chỉ bật ở máy dev.
  - IDX10204: không tải được metadata → JwtBearer không có issuer để so → báo "issuer null". Nghe như sai issuer, gốc rễ là không gọi được Identity (`localhost` / chứng chỉ) → kiểm tra tải metadata từ trong container trước.
  - *Nhận xét:* đúng hai định nghĩa. Thiếu "vì sao cần cả hai" (đổi `Authority` thì sai `iss`) và lý do của IDX10204. Đoán 6 lúc làm là "404" sau khi thêm `MetadataAddress` — quên chứng chỉ (vẫn 401, `certificate verify failed`).

---

## 6. Các buổi trong mục

- [x] **Buổi 57:** ⭐ Viết Dockerfile multi-stage cho ASP.NET Core *(mục 2.A–G, 3.A–C, 4.A–J · image TicketHub alpine 205MB)*
- [x] **Buổi 58:** ⭐ docker-compose: API cùng database và Redis *(mục 2.H–N, 3.D–F, 4.K–R)*
- [x] **Buổi 59:** ⭐ PROJECT: chạy toàn hệ thống bằng docker-compose, xử lý biến môi trường và secrets *(mục 2.O–U, 3.G–H, 4.S–Y)*
