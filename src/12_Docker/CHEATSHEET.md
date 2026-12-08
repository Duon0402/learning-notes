# Docker — Sổ tay tra cứu (Mục 12)

> Ôn nhanh: lý thuyết ngắn, cú pháp, ví dụ, sơ đồ. Bài học chi tiết và thực hành: [README.md](README.md).
>
> Phiên bản: Docker Desktop 29 (Windows, engine Linux qua WSL 2), Docker Compose v2 (`docker compose`, không gạch nối), .NET 10 (`mcr.microsoft.com/dotnet/sdk:10.0`, `aspnet:10.0`), `postgres:18-alpine`, `redis:8-alpine`.
>
> Lệnh viết **một dòng** — chạy được ở cả PowerShell lẫn cmd. Xuống dòng: PowerShell `` ` ``, cmd `^`, bash `\`.

## Mục lục

- [1. Khái niệm](#1-khái-niệm)
- [2. Image](#2-image)
- [3. Dockerfile](#3-dockerfile)
- [4. Container](#4-container)
- [5. Port mapping](#5-port-mapping)
- [6. Biến môi trường và cấu hình](#6-biến-môi-trường-và-cấu-hình)
- [7. Lưu trữ: volume và bind mount](#7-lưu-trữ-volume-và-bind-mount)
- [8. Network](#8-network)
- [9. Docker Compose](#9-docker-compose)
- [10. Dọn dẹp](#10-dọn-dẹp)
- [11. Xử lý sự cố](#11-xử-lý-sự-cố)
- [12. Bẫy hay gặp](#12-bẫy-hay-gặp)
- [13. Câu hỏi phỏng vấn hay gặp](#13-câu-hỏi-phỏng-vấn-hay-gặp)

---

## 1. Khái niệm

### 1.1 Docker giải quyết gì
Đóng gói **phần mềm + mọi thứ nó cần** (thư viện, runtime, cấu hình, OS rút gọn) thành **image**; máy nào có Docker cũng chạy y hệt → hết "máy em chạy được", cài / xóa database trong một lệnh, không để rác.

### 1.2 Thuật ngữ

| Khái niệm | Là gì |
|---|---|
| **Image** | Khuôn **chỉ đọc** gồm nhiều layer. Không chạy |
| **Container** | Image + **lớp ghi riêng** + process đang chạy. Một image → nhiều container (như class → object) |
| **Layer** | Một lớp thay đổi file system, mỗi lệnh `RUN` / `COPY` / `ADD` tạo một lớp. Lớp giống nhau dùng chung, chỉ tải / lưu một lần |
| **Registry** | Kho image: Docker Hub (mặc định), GitHub Container Registry, Azure ACR, AWS ECR… |
| **Repository / tag** | `postgres` là repository, `18-alpine` là tag (phiên bản) |
| **Dockerfile** | File công thức để **build** image |
| **Volume** | Thư mục do Docker quản lý, mount vào container — sống lâu hơn container |
| **Network** | Mạng ảo nối container; network tự tạo có DNS nội bộ |
| **Docker Engine** | Daemon chạy container; CLI `docker` gửi lệnh tới nó qua API |

```mermaid
flowchart LR
    DF["Dockerfile"] -- "docker build" --> IMG["Image - chỉ đọc"]
    IMG -- "docker push" --> REG[("Registry - Docker Hub")]
    REG -- "docker pull" --> IMG2["Image trên máy khác"]
    IMG2 -- "docker run" --> C1["Container 1"]
    IMG2 -- "docker run" --> C2["Container 2"]
```

### 1.3 Container vs máy ảo

| | Máy ảo (VM) | Container |
|---|---|---|
| Ảo hóa | Phần cứng (hypervisor) | Process được cô lập (namespace, cgroup) |
| Hệ điều hành | Mỗi VM một OS đầy đủ | **Dùng chung kernel** máy host |
| Kích thước | GB | MB |
| Khởi động | Phút | Giây (Postgres sẵn sàng ~2–3 s) |
| Cô lập | Mạnh hơn | Yếu hơn (chung kernel) |

```mermaid
flowchart TB
    subgraph VM["Máy ảo"]
        A1["App A + OS đầy đủ"]
        B1["App B + OS đầy đủ"]
        H1["Hypervisor"]
        A1 --> H1
        B1 --> H1
    end
    subgraph CT["Container"]
        A2["App A + thư viện"]
        B2["App B + thư viện"]
        E2["Docker Engine - kernel Linux dùng chung"]
        A2 --> E2
        B2 --> E2
    end
```

Trên Windows: image Linux cần kernel Linux → Docker Desktop chạy một máy Linux nhỏ trong **WSL 2**. Chưa mở Docker Desktop → `failed to connect to the docker API at npipe:////./pipe/dockerDesktopLinuxEngine`.

---

## 2. Image

### 2.1 Tên image đầy đủ

```text
docker.io/library/postgres:18-alpine
└registry┘└namespace┘└repo──┘└tag─────┘
ghcr.io/me/tickethub-api:1.0.3
```

| Phần | Mặc định nếu bỏ |
|---|---|
| Registry | `docker.io` (Docker Hub) |
| Namespace | `library` (image chính thức) |
| Tag | `latest` — mỗi lần pull có thể ra bản khác → **luôn ghi tag** |
| `@sha256:...` (digest) | Ghim chính xác một bản build, không đổi được |

Tag hay gặp: `18` (bản Debian), `18-alpine` (Alpine, nhỏ hơn), `10.0-noble` (.NET trên Ubuntu 24.04), `-chiseled` (.NET tối giản, không shell).

### 2.2 Lệnh image

| Lệnh | Làm gì |
|---|---|
| `docker pull postgres:18-alpine` | Tải image |
| `docker image ls` (`docker images`) | Liệt kê |
| `docker image history postgres:18-alpine` | Các layer và lệnh tạo ra chúng |
| `docker image inspect postgres:18-alpine` | Cấu hình: `Env`, `Cmd`, `ExposedPorts`, `Volumes` |
| `docker build -t tickethub-api:1.0 .` | Build từ Dockerfile, `.` là **build context** |
| `docker tag tickethub-api:1.0 ghcr.io/me/tickethub-api:1.0` | Đặt thêm tên (không copy dữ liệu) |
| `docker login ghcr.io` / `docker push ghcr.io/me/tickethub-api:1.0` | Đẩy lên registry |
| `docker image rm postgres:18-alpine` (`docker rmi`) | Xóa image (không container nào dùng) |
| `docker image prune` | Xóa image "dangling" (`<none>:<none>`) |

```powershell
docker image inspect postgres:18-alpine --format "{{json .Config.Env}} {{json .Config.ExposedPorts}} {{json .Config.Volumes}}"
```

### 2.3 Layer và cache khi build

```mermaid
flowchart TB
    L4["Layer 4: COPY publish output - đổi mỗi lần sửa code"]
    L3["Layer 3: RUN dotnet restore - chỉ đổi khi csproj đổi"]
    L2["Layer 2: COPY csproj"]
    L1["Layer 1: base image aspnet hoặc sdk - dùng chung"]
    L4 --> L3 --> L2 --> L1
```

- Mỗi lệnh tạo layer được **cache**; một layer đổi → **mọi layer phía sau** build lại.
- Vì vậy đặt thứ **ít đổi lên trên** (copy `.csproj` + `restore`), thứ hay đổi (copy code) xuống dưới.
- Container chạy thêm một **lớp ghi** mỏng phía trên; xóa container là mất lớp này.

---

## 3. Dockerfile

### 3.1 Các lệnh

| Lệnh | Làm gì | Ví dụ |
|---|---|---|
| `FROM` | Image nền; `AS name` đặt tên stage | `FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build` |
| `WORKDIR` | Thư mục làm việc (tự tạo) | `WORKDIR /src` |
| `COPY` | Copy file từ build context (hoặc stage khác) vào image | `COPY --from=build /app/publish .` |
| `ADD` | Như `COPY` + giải nén tar, tải URL — **ưu tiên `COPY`** | `ADD app.tar.gz /opt/` |
| `RUN` | Chạy lệnh **lúc build**, tạo layer | `RUN dotnet restore` |
| `CMD` | Lệnh / tham số mặc định **lúc chạy**, bị ghi đè bởi tham số `docker run` | `CMD ["dotnet", "Api.dll"]` |
| `ENTRYPOINT` | Lệnh chính lúc chạy, tham số `docker run` được **nối thêm** | `ENTRYPOINT ["dotnet", "Api.dll"]` |
| `ENV` | Biến môi trường (build + chạy) | `ENV ASPNETCORE_ENVIRONMENT=Production` |
| `ARG` | Biến **chỉ lúc build**, truyền bằng `--build-arg` | `ARG BUILD_CONFIGURATION=Release` |
| `EXPOSE` | **Ghi chú** cổng app lắng nghe — không mở cổng | `EXPOSE 8080` |
| `USER` | User chạy các lệnh sau và process chính | `USER $APP_UID` |
| `VOLUME` | Khai báo thư mục dữ liệu (tạo volume vô danh nếu không `-v`) | `VOLUME /var/lib/postgresql` |
| `HEALTHCHECK` | Lệnh kiểm tra sức khỏe container | `HEALTHCHECK CMD curl -f http://localhost:8080/health \|\| exit 1` |
| `LABEL` | Metadata | `LABEL org.opencontainers.image.source=...` |

| So sánh | Khác nhau |
|---|---|
| `RUN` vs `CMD` | `RUN` chạy lúc **build** (cài gói); `CMD` chạy lúc **container khởi động** |
| `CMD` vs `ENTRYPOINT` | `docker run img abc`: thay `CMD` bằng `abc`; với `ENTRYPOINT` thì `abc` thành tham số. Hay dùng: `ENTRYPOINT` = chương trình, `CMD` = tham số mặc định |
| Exec form vs shell form | `["dotnet", "Api.dll"]` chạy trực tiếp, nhận được `SIGTERM` → tắt êm. `dotnet Api.dll` chạy qua `/bin/sh -c` → ưu tiên exec form |
| `ARG` vs `ENV` | `ARG` chỉ sống lúc build; `ENV` còn trong container. Không đưa secret vào cả hai (nằm trong history) |
| `COPY` vs `ADD` | `ADD` có thêm phép "ma thuật" (giải nén, URL) → dùng `COPY` cho rõ |

### 3.2 Multi-stage build cho ASP.NET Core
Stage `build` dùng image **SDK** (to, có compiler) để publish; stage cuối chỉ copy output sang image **aspnet** (runtime, nhỏ) → image chạy không chứa SDK, source code.

```mermaid
flowchart LR
    subgraph S1["Stage build - sdk:10.0"]
        C["COPY csproj"] --> R["dotnet restore"] --> CO["COPY code"] --> P["dotnet publish"]
    end
    subgraph S2["Stage final - aspnet:10.0"]
        F["COPY --from=build /app/publish"] --> E["ENTRYPOINT dotnet Api.dll"]
    end
    P --> F
```

**Ví dụ** (đã build và chạy thử với `dotnet new web`):
```dockerfile
# ---------- Stage 1: build ----------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy csproj trước, restore riêng → layer restore được cache khi chỉ sửa code
COPY src/Demo.Api/Demo.Api.csproj src/Demo.Api/
RUN dotnet restore src/Demo.Api/Demo.Api.csproj

COPY . .
RUN dotnet publish src/Demo.Api/Demo.Api.csproj -c Release -o /app/publish --no-restore

# ---------- Stage 2: runtime ----------
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Demo.Api.dll"]
```

```powershell
docker build -t demo-api:1.0 .
docker run -d --name demo -p 5000:8080 demo-api:1.0
curl http://localhost:5000
```

Điểm riêng của image .NET (8+):

| Điều | Giá trị |
|---|---|
| Cổng mặc định trong container | **8080** (`ASPNETCORE_HTTP_PORTS=8080`), không phải 5000 / 80 |
| User | Image có sẵn user không phải root, `USER $APP_UID` để dùng |
| HTTPS | Thường **không** bật trong container; TLS kết thúc ở reverse proxy / ingress |
| Solution nhiều project | Copy **mọi** `.csproj` mà project API tham chiếu trước khi `restore` |
| Không cần Dockerfile | `dotnet publish -t:PublishContainer` (SDK tự build image) |

### 3.3 .dockerignore
Loại file khỏi **build context** (thứ gửi cho engine khi `docker build`) → build nhanh hơn, không vô tình copy `bin/obj` của Windows hay secret vào image.

```text
**/bin/
**/obj/
**/.vs/
**/.vscode/
**/*.user
**/node_modules/
.git/
Dockerfile*
**/compose*.yaml
**/appsettings.Development.json
*.md
```

### 3.4 Thực hành tốt khi viết Dockerfile
- Ghim tag image nền (`sdk:10.0`, không `latest`).
- Thứ ít đổi lên trên để tận dụng cache; gộp lệnh `RUN` liên quan.
- Multi-stage: image cuối chỉ có runtime + output.
- Chạy bằng user không phải root.
- Không `COPY` secret, không `ENV PASSWORD=...` — truyền lúc chạy.
- Một container một process chính; log ra stdout / stderr (để `docker logs` thấy).

---

## 4. Container

### 4.1 `docker run` và các cờ

**Cú pháp**
```text
docker run [cờ] <image>[:tag] [lệnh ghi đè CMD]
```

| Cờ | Ý nghĩa |
|---|---|
| `-d` | Chạy nền (detached), in ra ID |
| `--name X` | Đặt tên (không thì Docker đặt tên ngẫu nhiên) |
| `-p 5432:5432` | Map cổng host:container |
| `-e K=V` / `--env-file .env` | Biến môi trường |
| `-v tên:/đường/dẫn` | Gắn volume / bind mount |
| `--network net` | Vào network |
| `--rm` | Tự xóa container khi process kết thúc — chạy một lần |
| `-it` | Tương tác (`-i` giữ stdin, `-t` cấp terminal) |
| `--restart unless-stopped` | Tự khởi động lại khi lỗi / khi Docker khởi động |
| `--memory 512m --cpus 1` | Giới hạn tài nguyên |

**Ví dụ**
```powershell
docker run -d --name lab31-pg -e POSTGRES_PASSWORD=Passw0rd! -p 5432:5432 -v lab31-pgdata:/var/lib/postgresql postgres:18-alpine
docker run --rm -it alpine:3.22 sh
```

### 4.2 Vòng đời

```mermaid
stateDiagram-v2
    [*] --> Created: docker create
    [*] --> Running: docker run
    Created --> Running: docker start
    Running --> Exited: docker stop hoặc process kết thúc
    Exited --> Running: docker start
    Running --> Paused: docker pause
    Paused --> Running: docker unpause
    Exited --> [*]: docker rm
    Running --> [*]: docker rm -f
```

| Thao tác | Lớp ghi | Volume |
|---|---|---|
| `stop` → `start` | Còn | Còn |
| `rm` | **Mất** | Named còn; vô danh thành mồ côi |
| `rm -v` | Mất | Volume **vô danh** bị xóa theo |

`docker stop` gửi `SIGTERM`, chờ 10 giây rồi `SIGKILL`. `docker kill` gửi `SIGKILL` ngay.

### 4.3 Lệnh quản lý

| Lệnh | Làm gì |
|---|---|
| `docker ps` / `docker ps -a` | Đang chạy / tất cả (kể cả `Exited`) |
| `docker logs X` / `-f` / `--tail 50` | Output process chính / theo dõi / 50 dòng cuối |
| `docker exec -it X sh` | Mở shell **bên trong** container đang chạy |
| `docker exec X psql -U postgres -c "select 1"` | Chạy một lệnh rồi thoát |
| `docker stop X` / `start X` / `restart X` | Dừng / chạy lại / khởi động lại |
| `docker rm X` / `rm -f X` | Xóa (đang chạy cần `-f`) |
| `docker inspect X` | Toàn bộ cấu hình (JSON): IP, mount, env |
| `docker stats` | CPU / RAM từng container, thời gian thực |
| `docker top X` | Process bên trong container |
| `docker cp X:/app/log.txt .` | Copy file ra / vào container |
| `docker port X` | Cổng đã map |

```powershell
docker inspect lab31-pg --format "{{range .Mounts}}{{.Type}} {{.Name}} -> {{.Destination}}{{end}}"
docker inspect lab31-pg --format "{{.State.Status}} {{.State.ExitCode}}"
```

| `run` vs `start` vs `exec` | |
|---|---|
| `docker run` | **Tạo mới** container từ image rồi chạy |
| `docker start` | Chạy lại container **đã có** (đang `Exited`) |
| `docker exec` | Chạy **thêm** một lệnh trong container **đang chạy** |

---

## 5. Port mapping

Container có mạng riêng; app trong container lắng nghe cổng **của container**. `-p <cổng host>:<cổng container>` mở cửa cho máy host.

```mermaid
flowchart LR
    APP["App .NET trên Windows"] -- "localhost:5432" --> P1["-p 5432:5432"] --> C1["lab31-pg :5432"]
    APP -- "localhost:5433" --> P2["-p 5433:5432"] --> C2["lab31-pg2 :5432"]
```

| Cú pháp | Nghĩa |
|---|---|
| `-p 5432:5432` | Host 5432 → container 5432, mọi interface |
| `-p 127.0.0.1:5432:5432` | Chỉ máy mình truy cập được |
| `-p 5000:8080` | Host 5000 → ASP.NET Core trong container (8080) |
| `-P` | Map mọi cổng `EXPOSE` ra cổng host ngẫu nhiên |

- Vế trái phải còn trống; trùng → `Bind for 0.0.0.0:5432 failed: port is already allocated`.
- Hai container cùng 5432 bên trong vẫn chạy song song, chỉ cần khác cổng host.
- `EXPOSE` không mở cổng; không `-p` thì host không gọi được.

---

## 6. Biến môi trường và cấu hình

```powershell
docker run -d -e ASPNETCORE_ENVIRONMENT=Development -e "ConnectionStrings__Default=Host=db;Port=5432;Username=postgres;Password=Passw0rd!" demo-api:1.0
docker run -d --env-file .env demo-api:1.0
docker exec demo printenv
```

- ASP.NET Core đọc biến môi trường thành config: `__` (hai gạch dưới) = dấu `:` của cấp lồng. `ConnectionStrings__Default` ↔ `ConnectionStrings:Default`.
- Thứ tự ưu tiên mặc định: biến môi trường **ghi đè** `appsettings.json` → cùng một image chạy được mọi môi trường.
- Image Postgres: `POSTGRES_PASSWORD` (bắt buộc), `POSTGRES_USER` (mặc định `postgres`), `POSTGRES_DB` (mặc định trùng user) — chỉ có tác dụng **khi volume rỗng**.
- Secret trong `-e` lộ ở `docker inspect` và lịch sử shell → môi trường thật dùng secret manager (Docker secrets, Kubernetes Secret, Key Vault).

---

## 7. Lưu trữ: volume và bind mount

### 7.1 So sánh

| Loại | Cú pháp | Nằm ở | Dùng cho |
|---|---|---|---|
| **Named volume** | `-v pgdata:/var/lib/postgresql` | Vùng Docker quản lý | Dữ liệu database — mặc định nên dùng |
| Volume vô danh | Tự sinh khi image có `VOLUME` mà không `-v` | Vùng Docker, tên hash | Gần như vô dụng: container mới không dùng lại |
| **Bind mount** | `-v D:\config:/app/config` hoặc `--mount type=bind,src=...,dst=...` | Thư mục thật trên máy host | File cấu hình, source code khi dev (hot reload) |
| tmpfs | `--tmpfs /tmp` | RAM | Dữ liệu tạm, nhạy cảm |

```mermaid
flowchart LR
    C["Container"] -- "/var/lib/postgresql" --> V[("Named volume pgdata - Docker quản lý")]
    C -- "/app/config" --> B["D:/config - thư mục host"]
    C -- "lớp ghi" --> W["mất khi docker rm"]
```

| | Named volume | Bind mount |
|---|---|---|
| Ai quản lý | Docker | Mình |
| Sống qua `docker rm` | Có | Có (là thư mục thật) |
| Hiệu năng trên Windows | Tốt (nằm trong WSL 2) | Chậm hơn khi trỏ ổ Windows |
| Quyền file | Ít rắc rối | Hay rắc rối (UID, quyền Linux vs Windows) |
| Sửa file từ host | Khó | Dễ |

### 7.2 Lệnh volume
```powershell
docker volume ls
docker volume inspect lab31-pgdata
docker volume rm lab31-pgdata
docker volume prune -f        # xóa volume vô danh không ai dùng
docker volume prune -a -f     # xóa CẢ named volume không ai dùng — cẩn thận
```

### 7.3 Dữ liệu sống tới đâu

| Thao tác | Không `-v` | Có named volume |
|---|---|---|
| `stop` → `start` | Còn | Còn |
| `rm` → `run` lại | **Mất** (volume vô danh mới, rỗng) | **Còn**, mật khẩu **cũ** vẫn dùng |

Postgres **18+** mount `/var/lib/postgresql` (≤ 17 là `/var/lib/postgresql/data`; dùng đường cũ với 18 → container dừng ngay).

---

## 8. Network

### 8.1 Ai gọi ai bằng gì

| Ai gọi | Host | Cổng |
|---|---|---|
| App trên **máy host** | `localhost` | Cổng **host** (vế trái `-p`) |
| Container khác cùng **user-defined network** | **Tên container / tên service** | Cổng **trong container**, không cần `-p` |
| Container gọi `localhost` | Chính nó, **không** phải host | — |
| Container gọi app trên máy host (Docker Desktop) | `host.docker.internal` | Cổng app trên host |

```mermaid
flowchart LR
    subgraph H["Máy host"]
        APP["App .NET"]
    end
    subgraph N["Network app-net"]
        API["container api"]
        DB["container db :5432"]
    end
    APP -- "localhost:5433 qua -p 5433:5432" --> DB
    API -- "db:5432 qua DNS nội bộ" --> DB
```

### 8.2 Driver

| Driver | Đặc điểm |
|---|---|
| `bridge` mặc định | Container mới tự vào; **không** gọi nhau bằng tên |
| User-defined bridge | `docker network create`; có **DNS nội bộ** (tên container = hostname). Compose tự tạo loại này |
| `host` | Dùng thẳng mạng host, không cần `-p` (Linux) |
| `none` | Không mạng |

```powershell
docker network create lab31-net
docker network connect lab31-net lab31-pg
docker run --rm --network lab31-net -e PGPASSWORD=Passw0rd! postgres:18-alpine psql -h lab31-pg -U postgres -c "select 1"
docker network inspect lab31-net
docker network rm lab31-net
```

---

## 9. Docker Compose

### 9.1 Là gì
Khai báo **nhiều container** (service), network, volume trong một file YAML (`compose.yaml`) rồi bật / tắt cả cụm bằng một lệnh. Compose tự tạo network riêng cho project → các service gọi nhau bằng **tên service**.

```mermaid
flowchart LR
    U["Trình duyệt"] -- "localhost:5200" --> API["api :8080"]
    API -- "db:5432" --> DB[("db - postgres:18-alpine")]
    API -- "redis:6379" --> R[("redis - redis:8-alpine")]
    DB --- V[("volume pgdata")]
```

### 9.2 Ví dụ compose.yaml
(đã kiểm bằng `docker compose config`)
```yaml
services:
  api:
    build: .
    image: tickethub-api:dev
    ports:
      - "5200:8080"
    environment:
      ASPNETCORE_ENVIRONMENT: Development
      ConnectionStrings__Default: "Host=db;Port=5432;Database=tickethub;Username=postgres;Password=${DB_PASSWORD}"
      ConnectionStrings__Redis: "redis:6379"
    depends_on:
      db:
        condition: service_healthy
      redis:
        condition: service_started

  db:
    image: postgres:18-alpine
    environment:
      POSTGRES_PASSWORD: ${DB_PASSWORD}
      POSTGRES_DB: tickethub
    ports:
      - "5432:5432"
    volumes:
      - pgdata:/var/lib/postgresql
    healthcheck:
      test: ["CMD-SHELL", "pg_isready -U postgres"]
      interval: 5s
      timeout: 3s
      retries: 10

  redis:
    image: redis:8-alpine
    ports:
      - "6379:6379"

volumes:
  pgdata:
```

`.env` cùng thư mục (không commit): `DB_PASSWORD=Passw0rd!` — Compose tự đọc để thay `${DB_PASSWORD}`.

| Khóa | Ý nghĩa |
|---|---|
| `build` / `image` | Build từ Dockerfile / dùng image có sẵn (có cả hai: build rồi đặt tên đó) |
| `ports` | Như `-p` — chỉ cần cho thứ máy host gọi vào |
| `environment` / `env_file` | Như `-e` / `--env-file` |
| `volumes` | Như `-v`; named volume khai báo ở `volumes:` cấp gốc |
| `depends_on` | Thứ tự khởi động; `condition: service_healthy` chờ healthcheck đạt |
| `healthcheck` | Lệnh kiểm tra sẵn sàng |
| `restart` | `unless-stopped`, `always`, `on-failure` |

- Khóa `version:` ở đầu file đã **lỗi thời** — Compose v2 bỏ qua.
- `depends_on` không có `condition` chỉ chờ container **chạy**, không chờ DB **sẵn sàng** → app vẫn nên có retry.

### 9.3 Lệnh compose

| Lệnh | Làm gì |
|---|---|
| `docker compose up -d` | Tạo + chạy cả cụm, chạy nền |
| `docker compose up -d --build` | Build lại image rồi chạy |
| `docker compose ps` | Trạng thái các service |
| `docker compose logs -f api` | Theo dõi log một service |
| `docker compose exec db psql -U postgres` | Chạy lệnh trong service |
| `docker compose stop` / `start` | Dừng / chạy lại, giữ container |
| `docker compose down` | Xóa container + network (volume **còn**) |
| `docker compose down -v` | Xóa luôn **volume** — mất dữ liệu |
| `docker compose config` | In file đã gộp biến — kiểm tra cú pháp |
| `docker compose pull` | Kéo image mới |

---

## 10. Dọn dẹp

| Lệnh | Xóa gì |
|---|---|
| `docker container prune` | Container đã dừng |
| `docker image prune` | Image dangling (`<none>`) |
| `docker image prune -a` | Mọi image không container nào dùng |
| `docker volume prune` | Volume vô danh không ai dùng |
| `docker network prune` | Network không ai dùng |
| `docker builder prune` | Build cache |
| `docker system prune` | Container dừng + network thừa + image dangling + build cache |
| `docker system prune -a --volumes` | Gần như mọi thứ không chạy — **mạnh nhất, cẩn thận** |
| `docker system df` | Xem dung lượng đang dùng (image, container, volume, cache) |

Dọn đúng phạm vi khi máy có container khác (README dùng tiền tố `lab31-`):
```powershell
docker rm -f lab31-pg
docker volume rm lab31-pgdata
docker network rm lab31-net
```

---

## 11. Xử lý sự cố

| Triệu chứng | Nguyên nhân hay gặp | Kiểm tra / sửa |
|---|---|---|
| `failed to connect to the docker API` | Docker Desktop chưa chạy | Mở Docker Desktop, chờ "Engine running", `docker version` |
| `run -d` in ID nhưng `ps` không thấy | Process chính thoát ngay | `docker ps -a` (thấy `Exited (1)`) → `docker logs X` |
| `port is already allocated` | Cổng host đã bị chiếm | `-p 5433:5432`, sửa `Port`; `netstat -ano \| findstr 5432` |
| `No such host is known` | Host gọi bằng tên container | Host dùng `localhost:<cổng host>` |
| `could not translate host name` | Hai container ở network `bridge` mặc định | Cùng một user-defined network / Compose |
| `Connection refused` từ container khác | Gọi `localhost` trong container, hoặc dùng cổng host | `<tên service>:<cổng trong container>` |
| App trong container không nghe ngoài | App bind `127.0.0.1` trong container | ASP.NET Core image lắng nghe `8080` mọi interface; map `-p x:8080` |
| `password authentication failed` sau khi đổi `-e` | Volume đã khởi tạo, `POSTGRES_*` bị bỏ qua | `ALTER USER ... PASSWORD`, hoặc xóa volume |
| `invalid reference format` | Nối dòng sai shell, tên image viết hoa / có khoảng trắng | Viết một dòng; tên image chữ thường |
| Build chậm, image to | Thiếu `.dockerignore`, copy code trước `restore`, không multi-stage | Mục 3.2, 3.3 |
| Ổ đĩa đầy | Image / volume / build cache tích tụ | `docker system df` → `prune` |

Lệnh soi chung: `docker logs X` → `docker inspect X` → `docker exec -it X sh` → `docker stats`.

---

## 12. Bẫy hay gặp

- **Database không named volume** — `rm` để chạy lại là mất dữ liệu → luôn `-v <tên>:<thư mục dữ liệu>` ([README 4.A](README.md))
- **Volume mồ côi tích tụ** — `rm` không `-v` để lại volume vô danh → `--rm` / `rm -v`, `docker volume prune` ([README 4.B](README.md))
- **Postgres 18 đổi đường dẫn** — mount `/var/lib/postgresql/data` → container dừng ngay → 18+ dùng `/var/lib/postgresql` ([README 4.C](README.md))
- **Đổi `POSTGRES_PASSWORD` không có tác dụng** — volume đã có dữ liệu → `ALTER USER postgres PASSWORD '...'` hoặc xóa volume ([README 4.D](README.md))
- **Nhầm `localhost` và tên container** — host dùng tên / container dùng `localhost` → host: `localhost:<cổng host>`, container: `<tên>:<cổng trong>` cùng user-defined network ([README 4.E](README.md))
- **Trùng cổng host** — `port is already allocated` → `-p 5433:5432`, sửa `Port` ([README 4.F](README.md))
- **Tag `latest`, mật khẩu trong lệnh** — pull lên major mới; mật khẩu lộ trong `docker inspect` → ghi tag cụ thể, secret quản lý riêng ([README 4.G](README.md))
- **Nối dòng sai shell** — backtick trong cmd → `invalid reference format` → viết một dòng, chỉ copy phần lệnh ([README 4.H](README.md))
- **Map nhầm cổng ASP.NET Core** — `-p 5000:80` hoặc `-p 5000:5000` với image .NET 8+ → không vào được → cổng trong container là **8080**
- **Copy cả code trước `restore`** — sửa một dòng code là restore lại từ đầu → copy `.csproj` + `restore` trước, code sau
- **Thiếu `.dockerignore`** — `bin/obj` của Windows lọt vào image, build context to, có thể lộ secret → thêm `.dockerignore`
- **Secret trong Dockerfile** — `ENV`/`ARG` nằm vĩnh viễn trong `docker image history` → truyền lúc chạy
- **`depends_on` tưởng là chờ DB sẵn sàng** — chỉ chờ container khởi động → `condition: service_healthy` + healthcheck, app có retry
- **`docker compose down -v` nhầm** — xóa luôn volume database → chỉ dùng `-v` khi muốn làm lại từ đầu
- **Shell form `ENTRYPOINT`** — app không nhận `SIGTERM`, bị kill sau 10 giây → exec form `["dotnet", "Api.dll"]`

---

## 13. Câu hỏi phỏng vấn hay gặp

**Câu 1: Docker giải quyết vấn đề gì?**
Đóng gói app cùng mọi thứ nó cần (runtime, thư viện, cấu hình, OS rút gọn) thành image; máy nào có Docker cũng chạy y hệt → hết "máy em chạy được". Dựng / xóa database, Redis trong một lệnh, không để rác trên máy. → xem [mục 1](#1-khái-niệm)

**Câu 2: Image và container khác nhau thế nào?**
Image là khuôn **chỉ đọc** gồm nhiều layer, không chạy. Container = image + lớp ghi riêng + process đang chạy. Một image tạo được nhiều container, giống class → object. Xóa container là mất lớp ghi. → xem [mục 1](#1-khái-niệm)

**Câu 3: Container khác máy ảo thế nào?**
VM ảo hóa phần cứng, mỗi VM một OS đầy đủ → GB, khởi động phút, cô lập mạnh. Container là process được cô lập bằng namespace / cgroup, **dùng chung kernel** host → MB, khởi động giây, cô lập yếu hơn.
Trên Windows, image Linux chạy nhờ Docker Desktop dựng một máy Linux nhỏ trong WSL 2. → xem [mục 1](#1-khái-niệm)

**Câu 4: Layer là gì? Vì sao trong Dockerfile .NET phải copy `.csproj` và `restore` trước khi copy code?**
Mỗi `RUN` / `COPY` / `ADD` tạo một layer được cache; một layer đổi thì **mọi layer phía sau** build lại. Copy `.csproj` + `dotnet restore` trước → khi chỉ sửa code, layer restore vẫn dùng cache, build nhanh hơn nhiều. Copy cả code trước thì sửa một dòng là restore lại từ đầu. → xem [mục 2](#2-image)

**Câu 5: Multi-stage build là gì, lợi ích?**
Stage `build` dùng image SDK (to, có compiler) để `dotnet publish`; stage cuối chỉ `COPY --from=build` output sang image `aspnet` (runtime). Image chạy nhỏ hơn, không chứa SDK và source code → ít bề mặt tấn công hơn. → xem [mục 3](#3-dockerfile)

**Câu 6: `CMD` và `ENTRYPOINT` khác nhau thế nào? `RUN` khác `CMD` thế nào?**
`RUN` chạy lúc **build** (cài gói), tạo layer. `CMD` / `ENTRYPOINT` chạy lúc **container khởi động**.
`docker run img abc`: `CMD` bị thay bằng `abc`; với `ENTRYPOINT` thì `abc` được nối thành tham số. Hay dùng `ENTRYPOINT` = chương trình, `CMD` = tham số mặc định. Nên dùng exec form `["dotnet", "Api.dll"]` để app nhận `SIGTERM` và tắt êm. → xem [mục 3](#3-dockerfile)

**Câu 7: `EXPOSE` có mở cổng không? Chạy ASP.NET Core trong container mà gọi từ máy không được thì kiểm tra gì?**
Không, `EXPOSE` chỉ là ghi chú. Phải `-p <cổng host>:<cổng container>`.
Image .NET 8+ lắng nghe cổng **8080**, không phải 80 / 5000 → map `-p 5000:8080`. Kiểm tra thêm: `docker ps -a` xem container có `Exited` không, rồi `docker logs`. → xem [mục 5](#5-port-mapping)

**Câu 8: Volume và bind mount khác nhau thế nào? Dữ liệu database nên để đâu?**
Named volume do Docker quản lý, sống qua `docker rm`, ít rắc rối quyền file → dùng cho dữ liệu database. Bind mount trỏ thư mục thật trên host, sửa từ host dễ → dùng cho file cấu hình, source code khi dev.
Không gắn volume thì `rm` rồi `run` lại là mất dữ liệu. → xem [mục 7](#7-lưu-trữ-volume-và-bind-mount)

**Câu 9: Đổi `POSTGRES_PASSWORD` rồi chạy lại container nhưng vẫn báo sai mật khẩu, vì sao?**
Các biến `POSTGRES_*` chỉ có tác dụng **khi volume rỗng** (lần khởi tạo đầu). Volume đã có dữ liệu → mật khẩu cũ vẫn dùng. Sửa bằng `ALTER USER postgres PASSWORD '...'` hoặc xóa volume để khởi tạo lại. → xem [mục 6](#6-biến-môi-trường-và-cấu-hình)

**Câu 10: Hai container gọi nhau thế nào? Vì sao API trong container gọi `localhost:5432` không vào được DB?**
Trong container, `localhost` là **chính container đó**, không phải host. Hai container phải cùng một user-defined network (Compose tự tạo) và gọi bằng **tên service / tên container** với cổng **trong container**: `db:5432`. Network `bridge` mặc định không có DNS theo tên.
App trên máy host thì gọi `localhost:<cổng host>`. → xem [mục 8](#8-network)

**Câu 11: Docker Compose dùng để làm gì?**
Khai báo nhiều service, network, volume trong một file `compose.yaml`, bật / tắt cả cụm bằng `docker compose up -d` / `down`. Compose tự tạo network riêng nên các service gọi nhau bằng tên service. `down` giữ volume, `down -v` xóa luôn volume (mất dữ liệu). → xem [mục 9](#9-docker-compose)

**Câu 12: `depends_on` có đảm bảo DB sẵn sàng trước khi API chạy không?**
Không. `depends_on` không có `condition` chỉ chờ container **khởi động**, Postgres có thể chưa nhận kết nối. Dùng `condition: service_healthy` + `healthcheck` (`pg_isready`), và app vẫn nên có retry khi kết nối DB. → xem [mục 9](#9-docker-compose)

**Câu 13: Secret (mật khẩu, connection string) truyền vào container thế nào cho an toàn?**
Không `ENV` / `ARG` secret trong Dockerfile (nằm vĩnh viễn trong `docker image history`), không `COPY` file secret vào image. Truyền lúc chạy bằng biến môi trường (`ConnectionStrings__Default`), `.env` không commit; môi trường thật dùng secret manager (Docker secrets, Kubernetes Secret, Key Vault) vì `-e` vẫn lộ ở `docker inspect`. → xem [mục 6](#6-biến-môi-trường-và-cấu-hình)

**Câu 14: Container chạy `-d` rồi biến mất, bạn debug thế nào?**
`docker ps -a` → thấy `Exited (1)` nghĩa là process chính thoát. Xem `docker logs X`, `docker inspect X` (env, mount, exit code). Container còn chạy thì `docker exec -it X sh` vào xem, `docker stats` xem CPU / RAM. → xem [mục 11](#11-xử-lý-sự-cố)

**Câu 15: Kể vài thực hành tốt khi viết Dockerfile.**
Ghim tag image nền (không `latest`); thứ ít đổi lên trên để tận dụng cache; multi-stage; chạy bằng user không phải root (`USER $APP_UID`); có `.dockerignore` (loại `bin/obj`, `.git`, secret); không đưa secret vào image; một container một process chính, log ra stdout. → xem [mục 3](#3-dockerfile)
