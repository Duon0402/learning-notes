# Docker — Sổ tay tra cứu (Mục 12)

> **Dùng khi:** cần nhớ lại image / container / volume / network, tra lệnh `docker` / `docker compose`, viết Dockerfile cho ASP.NET Core, ôn phỏng vấn.
> **Phiên bản:** Docker 29.7.2 qua Docker Desktop (Windows, engine Linux qua WSL 2) · image `postgres:18-alpine` (PostgreSQL 18.6) · Npgsql 10.0.3 · .NET 10 (`mcr.microsoft.com/dotnet/sdk:10.0`, `aspnet:10.0`) · Docker Compose v2 (`docker compose`, không gạch nối).
> **Bài học đầy đủ + số đo thật:** [README.md](README.md) · **Code thật:** [PgConnect/](PgConnect/) (console .NET kết nối Postgres trong container). Dockerfile học kỹ ở buổi #57, compose ở #58.
>
> Lệnh viết **một dòng** — chạy được ở cả PowerShell lẫn cmd. Xuống dòng: PowerShell `` ` ``, cmd `^`, bash `\`. Mật khẩu trong ví dụ là chỗ giữ `<mật-khẩu>` — tự điền giá trị dev.

## Mục lục

- [0. Tra nhanh](#0-tra-nhanh)
- **Khái niệm**
  - [1. Docker giải quyết gì, container và máy ảo](#1-docker-giải-quyết-gì-container-và-máy-ảo)
  - [2. Kiến trúc và thuật ngữ](#2-kiến-trúc-và-thuật-ngữ)
  - [3. Image: tên, tag, layer](#3-image-tên-tag-layer)
  - [4. Container: vòng đời, lớp ghi, tín hiệu dừng](#4-container-vòng-đời-lớp-ghi-tín-hiệu-dừng)
  - [5. Port mapping](#5-port-mapping)
  - [6. Biến môi trường và cấu hình](#6-biến-môi-trường-và-cấu-hình)
  - [7. Volume và bind mount](#7-volume-và-bind-mount)
  - [8. Network](#8-network)
- **Thực hành**
  - [9. Lab: PostgreSQL trong container, kết nối từ .NET](#9-lab-postgresql-trong-container-kết-nối-từ-net)
  - [10. Dockerfile](#10-dockerfile)
  - [11. Docker Compose](#11-docker-compose)
  - [12. Dọn dẹp](#12-dọn-dẹp)
- **Tra cứu**
  - [13. Lệnh image và container](#13-lệnh-image-và-container)
  - [14. Cờ docker run, restart policy, healthcheck](#14-cờ-docker-run-restart-policy-healthcheck)
  - [15. Chọn cái nào](#15-chọn-cái-nào)
  - [16. Xử lý sự cố](#16-xử-lý-sự-cố)
  - [17. Bẫy hay gặp](#17-bẫy-hay-gặp)
  - [18. Câu hỏi phỏng vấn](#18-câu-hỏi-phỏng-vấn)
  - [19. Nguồn](#19-nguồn)

---

## 0. Tra nhanh

| Cần làm gì | Lệnh / cú pháp | Xem |
|---|---|---|
| Chạy Postgres giữ được dữ liệu | `docker run -d --name pg -e POSTGRES_PASSWORD=<mật-khẩu> -p 5432:5432 -v pgdata:/var/lib/postgresql postgres:18-alpine` | [9](#9-lab-postgresql-trong-container-kết-nối-từ-net) |
| Container chạy `-d` rồi biến mất | `docker ps -a` → `docker logs X` | [16](#16-xử-lý-sự-cố) |
| Mở shell / chạy lệnh trong container | `docker exec -it X sh` · `docker exec X psql -U postgres -c "select 1"` | [13](#13-lệnh-image-và-container) |
| Cổng host đã bị chiếm | `-p 5433:5432` + sửa `Port` trong connection string | [5](#5-port-mapping) |
| Hai container gọi nhau bằng tên | `docker network create net` + `--network net`, gọi `<tên>:<cổng trong container>` | [8](#8-network) |
| Container gọi app trên máy host | `host.docker.internal:<cổng>` (Docker Desktop) | [8](#8-network) |
| Xem image khai báo gì (Cmd, cổng, volume, env) | `docker image inspect img --format "{{json .Config}}"` | [3](#3-image-tên-tag-layer) |
| Map ASP.NET Core .NET 8+ | `-p 5000:8080` (cổng trong container là 8080) | [10](#10-dockerfile) |
| Build image nhỏ cho .NET | Multi-stage `sdk` → `aspnet` | [10](#10-dockerfile) |
| Tự khởi động lại khi lỗi | `--restart unless-stopped` | [14](#14-cờ-docker-run-restart-policy-healthcheck) |
| API chờ DB sẵn sàng (compose) | `depends_on: db: condition: service_healthy` + `healthcheck` | [11](#11-docker-compose) |
| Bật / tắt cả cụm | `docker compose up -d` · `docker compose down` (giữ volume) | [11](#11-docker-compose) |
| Xem dung lượng, dọn rác | `docker system df` · `docker system prune` | [12](#12-dọn-dẹp) |

---

## 1. Docker giải quyết gì, container và máy ảo

**Là gì** — Docker đóng gói **phần mềm + mọi thứ nó cần** (thư viện, runtime, cấu hình, OS rút gọn) thành **image**; máy nào có Docker cũng chạy y hệt → hết "máy em chạy được", cài / xóa database bằng một lệnh, không để rác trên Windows.

| | Máy ảo (VM) | Container |
|---|---|---|
| Ảo hóa | Phần cứng (hypervisor) | Process được cô lập (namespace, cgroup) |
| Hệ điều hành | Mỗi VM một OS đầy đủ | **Dùng chung kernel** máy host |
| Kích thước | GB | MB |
| Khởi động | Phút | Giây (đo: Postgres sẵn sàng ~2–3 giây) |
| Cô lập | Mạnh hơn | Yếu hơn (chung kernel) |

**Sơ đồ**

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

**Lưu ý** — Image Linux cần kernel Linux → trên Windows, Docker Desktop chạy một máy Linux nhỏ trong **WSL 2**. Chưa mở Docker Desktop → `failed to connect to the docker API at npipe:////./pipe/dockerDesktopLinuxEngine`.

→ README [2.A](README.md#a-docker-giải-quyết-vấn-đề-gì)

## 2. Kiến trúc và thuật ngữ

**Là gì** — CLI `docker` gửi lệnh qua API tới **Docker Engine** (daemon `dockerd`); engine giao cho **containerd** quản lý vòng đời, **runc** tạo process cô lập. Image và runtime theo chuẩn **OCI** → image build bằng Docker chạy được trên Podman, Kubernetes (containerd).

| Khái niệm | Là gì |
|---|---|
| **Image** | Khuôn **chỉ đọc** gồm nhiều layer. Không chạy |
| **Container** | Image + **lớp ghi riêng** + process đang chạy. Một image → nhiều container (như class → object) |
| **Layer** | Một lớp thay đổi file system; mỗi lệnh `RUN` / `COPY` / `ADD` tạo một lớp. Lớp giống nhau dùng chung, chỉ tải / lưu một lần |
| **Registry** | Kho image: Docker Hub (mặc định), GitHub Container Registry, Azure ACR, AWS ECR… |
| **Repository / tag** | `postgres` là repository, `18-alpine` là tag (phiên bản) |
| **Dockerfile** | File công thức để **build** image |
| **Volume** | Thư mục do Docker quản lý, mount vào container — sống lâu hơn container |
| **Network** | Mạng ảo nối container; network tự tạo có DNS nội bộ |
| **Namespace** | Kernel cho mỗi container "thế giới riêng": process (PID), mạng, mount, hostname, user |
| **cgroup** | Kernel giới hạn tài nguyên: CPU, RAM (`--memory`, `--cpus`) |
| **Union FS (overlay2)** | Xếp chồng các layer chỉ đọc + một lớp ghi; sửa file của image = copy lên lớp ghi rồi sửa (**copy-on-write**) |

**Sơ đồ**

```mermaid
flowchart LR
    DF["Dockerfile"] -- "docker build" --> IMG["Image - chỉ đọc"]
    IMG -- "docker push" --> REG[("Registry - Docker Hub")]
    REG -- "docker pull" --> IMG2["Image trên máy khác"]
    IMG2 -- "docker run" --> C1["Container 1"]
    IMG2 -- "docker run" --> C2["Container 2"]
```

## 3. Image: tên, tag, layer

**Là gì** — Image là khuôn chỉ đọc: OS rút gọn + phần mềm + cấu hình mặc định. Image không chạy; container mới chạy.

**Cú pháp — tên đầy đủ**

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

**Ví dụ — cấu hình có sẵn trong image** (đo thật với `postgres:18-alpine`)

```powershell
docker image inspect postgres:18-alpine --format "{{json .Config.Env}} {{json .Config.ExposedPorts}} {{json .Config.Volumes}}"
```

| Mục | Giá trị | Nghĩa |
|---|---|---|
| `Entrypoint` / `Cmd` | `docker-entrypoint.sh` / `postgres` | Lệnh chạy khi container khởi động |
| `ExposedPorts` | `5432/tcp` | Cổng phần mềm nghe **bên trong** container — chỉ ghi chú, không tự mở ra host |
| `Volumes` | `/var/lib/postgresql` | Thư mục image khai báo là "dữ liệu" |
| `Env` | `PGDATA=/var/lib/postgresql/18/docker` | Postgres 18 lưu dữ liệu trong thư mục con theo phiên bản |

**Layer và cache khi build**

```mermaid
flowchart TB
    L4["Layer 4: COPY publish output - đổi mỗi lần sửa code"]
    L3["Layer 3: RUN dotnet restore - chỉ đổi khi csproj đổi"]
    L2["Layer 2: COPY csproj"]
    L1["Layer 1: base image aspnet hoặc sdk - dùng chung"]
    L4 --> L3 --> L2 --> L1
```

**Lưu ý**
- Mỗi lệnh tạo layer được **cache**; một layer đổi → **mọi layer phía sau** build lại → đặt thứ **ít đổi lên trên** (copy `.csproj` + `restore`), thứ hay đổi (copy code) xuống dưới.
- Container chạy thêm một **lớp ghi** mỏng phía trên; xóa container là mất lớp này.
- `docker image history <img>` liệt kê các lớp và lệnh tạo ra chúng (thấy cả `ENV` / `ARG` → không đưa secret vào).
- Image "dangling" = `<none>:<none>`, sinh ra khi build lại cùng tag.

→ README [2.B](README.md#b-image--khuôn-đóng-gói-sẵn)

## 4. Container: vòng đời, lớp ghi, tín hiệu dừng

**Là gì** — Container = image + **một lớp ghi được** riêng + một process chính. Process chính kết thúc → container `Exited`.

```text
          image postgres:18-alpine (chỉ đọc, dùng chung)
             │                       │
   ┌─────────┴────────┐    ┌─────────┴─────────┐
   │ lớp ghi riêng     │    │ lớp ghi riêng      │
   │ container lab31-pg│    │ container lab31-pg2│
   └──────────────────┘    └───────────────────┘
```

**Sơ đồ — vòng đời**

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

**Tín hiệu dừng và exit code**
- `docker stop` gửi `SIGTERM` (hoặc `STOPSIGNAL` của image), chờ **10 giây** (`-t` để đổi) rồi `SIGKILL`. `docker kill` gửi `SIGKILL` ngay.
- Chỉ **PID 1** nhận tín hiệu từ `docker stop` → dùng exec form `["dotnet", "Api.dll"]`; shell form chạy qua `/bin/sh -c`, app không nhận `SIGTERM`, bị kill sau 10 giây.

| Exit code | Nghĩa thường gặp |
|---|---|
| 0 | Process tự kết thúc bình thường |
| 1 | App lỗi (vd. Postgres thiếu `POSTGRES_PASSWORD`, đo thật: `Exited (1)`) |
| 125 / 126 / 127 | Lỗi của chính `docker run` / lệnh không chạy được / không tìm thấy lệnh |
| 137 | 128 + 9 = bị `SIGKILL` (hết 10 giây chờ, `docker kill`, hoặc hết RAM — OOM) |
| 143 | 128 + 15 = dừng bằng `SIGTERM` |

**Lưu ý** — Cấu hình container bằng `-e` lúc `run`; muốn đổi cấu hình thì `rm` rồi `run` lại → dữ liệu phải nằm ở volume (mục 7).

→ README [2.C](README.md#c-container--một-lần-chạy-của-image)

## 5. Port mapping

**Là gì** — Container có mạng riêng; app trong container nghe cổng **của container**. `-p <cổng host>:<cổng container>` mở cửa cho máy host.

**Sơ đồ**

```mermaid
flowchart LR
    APP["App .NET trên Windows"] -- "localhost:5432" --> P1["-p 5432:5432"] --> C1["lab31-pg :5432"]
    APP -- "localhost:5433" --> P2["-p 5433:5432"] --> C2["lab31-pg2 :5432"]
```

**Cú pháp**

| Cú pháp | Nghĩa |
|---|---|
| `-p 5432:5432` | Host 5432 → container 5432, mọi interface (`0.0.0.0`) |
| `-p 127.0.0.1:5432:5432` | Chỉ máy mình truy cập được |
| `-p 5000:8080` | Host 5000 → ASP.NET Core .NET 8+ trong container (8080) |
| `-P` | Map mọi cổng `EXPOSE` ra cổng host ngẫu nhiên |

**Ví dụ (đo thật)** — `docker ps` cột `PORTS`: `0.0.0.0:5432->5432/tcp`. Container thứ hai xin cùng cổng host → `Bind for 0.0.0.0:5432 failed: port is already allocated`.

**Lưu ý**
- Vế trái (host) phải còn trống; vế phải do phần mềm trong container quyết định.
- Hai container cùng nghe 5432 bên trong vẫn chạy song song, chỉ cần khác cổng host.
- `EXPOSE` / `ExposedPorts` **không** mở cổng; không `-p` thì host không gọi được.
- `-p` chỉ cần cho thứ **máy host** gọi vào; container gọi nhau qua network không cần `-p`.

→ README [2.D](README.md#d-port-mapping--mở-cổng-ra-máy-host)

## 6. Biến môi trường và cấu hình

**Cú pháp**

```powershell
docker run -d -e ASPNETCORE_ENVIRONMENT=Development -e "ConnectionStrings__Default=Host=db;Port=5432;Username=postgres;Password=<mật-khẩu>" demo-api:1.0
docker run -d --env-file .env demo-api:1.0
docker exec demo printenv
```

**Lưu ý**
- ASP.NET Core đọc biến môi trường thành config: `__` (hai gạch dưới) = dấu `:` của cấp lồng. `ConnectionStrings__Default` ↔ `ConnectionStrings:Default`.
- Biến môi trường **ghi đè** `appsettings.json` → một image chạy được mọi môi trường (build một lần, cấu hình lúc chạy).
- Image Postgres: `POSTGRES_PASSWORD` (bắt buộc), `POSTGRES_USER` (mặc định `postgres`), `POSTGRES_DB` (mặc định trùng user) — chỉ có tác dụng **khi volume rỗng** (lần khởi tạo đầu).
- Secret trong `-e` lộ ở `docker inspect` và lịch sử shell → môi trường thật dùng secret manager (Docker secrets, Kubernetes Secret, Key Vault).

→ README [2.C](README.md#c-container--một-lần-chạy-của-image)

## 7. Volume và bind mount

**Là gì** — Dữ liệu ghi vào lớp ghi **mất khi `docker rm`**. Database cần thư mục dữ liệu nằm **ngoài** container → volume (Docker quản lý) hoặc bind mount (thư mục thật của host).

| Loại | Cú pháp | Nằm ở | Dùng cho |
|---|---|---|---|
| **Named volume** | `-v pgdata:/var/lib/postgresql` | Vùng Docker quản lý | Dữ liệu database — mặc định nên dùng |
| Volume vô danh | Tự sinh khi image có `VOLUME` mà không `-v` | Vùng Docker, tên hash | Gần như vô dụng: container mới không dùng lại; `rm` không `-v` để lại mồ côi |
| **Bind mount** | `-v D:\config:/app/config` hoặc `--mount type=bind,src=...,dst=...` | Thư mục thật trên host | File cấu hình, source code khi dev (hot reload) |
| tmpfs | `--tmpfs /tmp` | RAM | Dữ liệu tạm, nhạy cảm |

**Sơ đồ**

```mermaid
flowchart LR
    C["Container"] -- "/var/lib/postgresql" --> V[("Named volume pgdata - Docker quản lý")]
    C -- "/app/config" --> B["D:/config - thư mục host"]
    C -- "lớp ghi" --> W["mất khi docker rm"]
```

**Ví dụ (đo thật, lab bước 5–6)**

| Thao tác | Không `-v` | Có named volume `lab31-pgdata` |
|---|---|---|
| `stop` → `start` | Còn (`hello docker`) | Còn |
| `rm -f` → `run` lại | **Mất**: `ERROR: relation "notes" does not exist` (volume vô danh mới, rỗng) | **Còn** (`survives rm`) |
| `run` lại với `POSTGRES_PASSWORD` khác | — | Mật khẩu **cũ** vẫn đúng; mật khẩu mới báo `password authentication failed for user "postgres"` |
| `docker volume ls` sau `rm -f` | Volume vô danh cũ vẫn còn (mồ côi), kể cả của container lỗi ở bước 2 | — |

**Cú pháp — lệnh volume**

```powershell
docker volume ls
docker volume inspect lab31-pgdata
docker volume rm lab31-pgdata
docker volume prune -f        # xóa volume VÔ DANH không ai dùng
docker volume prune -a -f     # xóa CẢ named volume không ai dùng — cẩn thận
```

**Lưu ý**
- Postgres **18+** mount `/var/lib/postgresql` (≤ 17 là `/var/lib/postgresql/data`). Dùng đường cũ với 18 → container dừng ngay, log `in 18+, these Docker images are configured to store database data in a format which is compatible with "pg_ctlcluster"` (đo thật).
- Nâng image 17 → 18 trên volume cũ **không** tự chuyển dữ liệu → `pg_upgrade` hoặc dump / restore.
- `-v` vs `--mount`: cùng tác dụng; `--mount` viết rõ từng khóa (`type`, `src`, `dst`, `readonly`), `-v` với thư mục host chưa có thì tự tạo.

→ README [2.E](README.md#e-volume--dữ-liệu-sống-lâu-hơn-container)

## 8. Network

**Là gì** — Mỗi container có mạng riêng. Container cùng một **user-defined network** gọi nhau bằng **tên** nhờ DNS nội bộ của Docker; network `bridge` mặc định thì không.

| Ai gọi | Host | Cổng |
|---|---|---|
| App trên **máy host** | `localhost` | Cổng **host** (vế trái `-p`) |
| Container khác cùng **user-defined network** | **Tên container / tên service** | Cổng **trong container**, không cần `-p` |
| Container gọi `localhost` | Chính nó, **không** phải host | — |
| Container gọi app trên máy host (Docker Desktop) | `host.docker.internal` | Cổng app trên host |

**Sơ đồ**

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

**Driver**

| Driver | Đặc điểm |
|---|---|
| `bridge` mặc định | Container mới tự vào; **không** gọi nhau bằng tên |
| User-defined bridge | `docker network create`; có **DNS nội bộ** (tên container = hostname). Compose tự tạo loại này |
| `host` | Dùng thẳng mạng host, không cần `-p` (Linux; Docker Desktop hỗ trợ hạn chế) |
| `none` | Không mạng |
| `overlay` | Nối container trên nhiều máy (Swarm) |

**Cú pháp**

```powershell
docker network create lab31-net
docker network connect lab31-net lab31-pg
docker run --rm --network lab31-net -e PGPASSWORD=<mật-khẩu> postgres:18-alpine psql -h lab31-pg -U postgres -c "select 1"
docker network inspect lab31-net
docker network rm lab31-net
```

**Ví dụ (đo thật, bước 7)**

| Gọi `lab31-pg` từ | Kết quả |
|---|---|
| Container khác, network `bridge` mặc định | `could not translate host name "lab31-pg" to address` |
| Container khác trong `lab31-net` | **Được**, trả `survives rm`; IP dạng `172.19.0.x`, cổng 5432 |
| App .NET trên host, `Host=lab31-pg` | `No such host is known` — tên container chỉ có nghĩa **trong** network của Docker |

**Lưu ý** — Đây chính là cách API và DB gọi nhau trong compose (#58) và Kubernetes Service (#73).

→ README [2.F](README.md#f-network--container-gọi-nhau)

---

## 9. Lab: PostgreSQL trong container, kết nối từ .NET

**Là gì** — Lab buổi 31: chạy Postgres bằng một lệnh, vào `psql`, kết nối từ [PgConnect/](PgConnect/), thử vòng đời, volume, network. Mọi tên dùng tiền tố `lab31-` để dọn đúng phạm vi.

| Bước | Lệnh chính | Kết quả đo thật |
|---|---|---|
| 0. Docker chạy chưa | `docker version` | Thấy cả `Client` lẫn `Server` |
| 1. Soi image | `docker image history` / `inspect` | Bảng ở [mục 3](#3-image-tên-tag-layer) |
| 2. Thiếu mật khẩu | `docker run --name lab31-nopass postgres:18-alpine` | `Exited (1)`: `Database is uninitialized and superuser password is not specified. You must specify POSTGRES_PASSWORD to a non-empty value…` |
| 3. Chạy đúng | `docker run -d --name lab31-pg -e POSTGRES_PASSWORD=<mật-khẩu> -p 5432:5432 postgres:18-alpine` | `PORTS 0.0.0.0:5432->5432/tcp`; log `database system is ready to accept connections` |
| 4. Kết nối từ host | `dotnet run --project src/12_Docker/PgConnect` | `PostgreSQL 18.6 on x86_64-pc-linux-musl…` |
| 5. Vòng đời, không volume | `stop` / `start`, rồi `rm -f` + `run` | `stop`/`start` còn dữ liệu; `rm` + `run` mất (`relation "notes" does not exist`) |
| 6. Named volume | `-v lab31-pgdata:/var/lib/postgresql` | Dữ liệu sống qua `rm`; mật khẩu mới bị bỏ qua |
| 7. Network | `docker network create lab31-net` | Bảng ở [mục 8](#8-network) |
| 8. Dọn | `docker rm -f lab31-pg` · `docker volume rm lab31-pgdata` · `docker network rm lab31-net` | — |

**Cú pháp — kết nối Npgsql**

```csharp
await using var dataSource = NpgsqlDataSource.Create("Host=localhost;Port=5432;Username=postgres;Password=<mật-khẩu>");
await using var cmd = dataSource.CreateCommand("select version()");
Console.WriteLine(await cmd.ExecuteScalarAsync());
```

**Lưu ý** — Từ host: `Host=localhost;Port=<cổng host>`. Từ container khác trong cùng network: `Host=<tên container>;Port=5432`.

→ README [3.A](README.md#a-chạy-postgresql-bằng-docker-và-kết-nối-từ-net--pgconnect)

## 10. Dockerfile

**Là gì** — File công thức để `docker build` ra image. Mỗi lệnh chạy theo thứ tự, lệnh `RUN` / `COPY` / `ADD` tạo layer. Build mặc định dùng **BuildKit**.

**Cú pháp — các lệnh**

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
| `STOPSIGNAL` | Tín hiệu `docker stop` gửi (mặc định `SIGTERM`) | `STOPSIGNAL SIGINT` |
| `LABEL` | Metadata | `LABEL org.opencontainers.image.source=...` |

**CMD và ENTRYPOINT** (`docker run img abc`)

| Dockerfile | Lệnh chạy thật |
|---|---|
| `CMD ["dotnet", "Api.dll"]` | `abc` (CMD bị thay) |
| `ENTRYPOINT ["dotnet", "Api.dll"]` | `dotnet Api.dll abc` |
| `ENTRYPOINT ["dotnet", "Api.dll"]` + `CMD ["--urls", "http://+:8080"]` | `dotnet Api.dll abc` (không tham số: `dotnet Api.dll --urls http://+:8080`) |
| `ENTRYPOINT dotnet Api.dll` (shell form) | `/bin/sh -c "dotnet Api.dll"` — **bỏ qua** `CMD` và tham số `run`, app không là PID 1 |

Hay dùng: `ENTRYPOINT` = chương trình, `CMD` = tham số mặc định. Ghi đè entrypoint lúc chạy: `docker run --entrypoint sh img`.

**Ví dụ — multi-stage build cho ASP.NET Core** (đã build và chạy thử với `dotnet new web`)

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

**Điểm riêng của image .NET (8+)**

| Điều | Giá trị |
|---|---|
| Cổng mặc định trong container | **8080** (`ASPNETCORE_HTTP_PORTS=8080`), không phải 5000 / 80 |
| User | Image có sẵn user không phải root, `USER $APP_UID` để dùng |
| HTTPS | Thường **không** bật trong container; TLS kết thúc ở reverse proxy / ingress |
| Solution nhiều project | Copy **mọi** `.csproj` mà project API tham chiếu trước khi `restore` |
| Không cần Dockerfile | `dotnet publish -t:PublishContainer` (SDK tự build image) |

**.dockerignore** — loại file khỏi **build context** (thứ gửi cho engine khi `docker build`) → build nhanh hơn, không vô tình copy `bin/obj` của Windows hay secret vào image.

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

**Secret lúc build** — không `ARG` / `ENV` secret (nằm trong `docker image history`). BuildKit có secret mount, chỉ tồn tại trong lệnh `RUN` đó:

```dockerfile
RUN --mount=type=secret,id=nuget_token NUGET_TOKEN=$(cat /run/secrets/nuget_token) dotnet restore
```

```powershell
docker build --secret id=nuget_token,env=NUGET_TOKEN -t demo-api:1.0 .
```

**Lưu ý — thực hành tốt**
- Ghim tag image nền (`sdk:10.0`, không `latest`); cần tái lập tuyệt đối thì ghim digest.
- Thứ ít đổi lên trên để tận dụng cache; gộp lệnh `RUN` liên quan.
- Multi-stage: image cuối chỉ có runtime + output.
- Chạy bằng user không phải root.
- Không `COPY` secret, không `ENV PASSWORD=...` — truyền lúc chạy.
- Exec form cho `ENTRYPOINT` / `CMD`.
- Một container một process chính; log ra stdout / stderr (để `docker logs` thấy).

## 11. Docker Compose

**Là gì** — Khai báo **nhiều container** (service), network, volume trong một file YAML (`compose.yaml`) rồi bật / tắt cả cụm bằng một lệnh. Compose tự tạo network `<project>_default` (project = tên thư mục) → các service gọi nhau bằng **tên service**.

**Sơ đồ**

```mermaid
flowchart LR
    U["Trình duyệt"] -- "localhost:5200" --> API["api :8080"]
    API -- "db:5432" --> DB[("db - postgres:18-alpine")]
    API -- "redis:6379" --> R[("redis - redis:8-alpine")]
    DB --- V[("volume pgdata")]
```

**Ví dụ — compose.yaml** (đã kiểm bằng `docker compose config`)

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

File `.env` cùng thư mục (không commit) chứa `DB_PASSWORD=<mật-khẩu>` — Compose tự đọc để thay `${DB_PASSWORD}`.

**Cú pháp — khóa hay dùng**

| Khóa | Ý nghĩa |
|---|---|
| `build` / `image` | Build từ Dockerfile / dùng image có sẵn (có cả hai: build rồi đặt tên đó) |
| `ports` | Như `-p` — chỉ cần cho thứ máy host gọi vào |
| `environment` / `env_file` | Như `-e` / `--env-file` |
| `volumes` | Như `-v`; named volume khai báo ở `volumes:` cấp gốc (`external: true` = dùng volume có sẵn, compose không tạo / xóa) |
| `depends_on` | Thứ tự khởi động; `condition`: `service_started` / `service_healthy` / `service_completed_successfully` |
| `healthcheck` | Lệnh kiểm tra sẵn sàng (như `HEALTHCHECK`) |
| `restart` | `no` (mặc định), `always`, `on-failure`, `unless-stopped` |

**Lệnh compose**

| Lệnh | Làm gì |
|---|---|
| `docker compose up -d` | Tạo + chạy cả cụm, chạy nền |
| `docker compose up -d --build` | Build lại image rồi chạy |
| `docker compose up -d db redis` | Chỉ bật vài service |
| `docker compose ps` | Trạng thái các service |
| `docker compose logs -f api` | Theo dõi log một service |
| `docker compose exec db psql -U postgres` | Chạy lệnh trong service |
| `docker compose stop` / `start` | Dừng / chạy lại, giữ container |
| `docker compose down` | Xóa container + network (volume **còn**) |
| `docker compose down -v` | Xóa luôn **volume** — mất dữ liệu |
| `docker compose config` | In file đã gộp biến — kiểm tra cú pháp |
| `docker compose pull` | Kéo image mới |

**Lưu ý**
- Tên file mặc định: `compose.yaml` (ưu tiên), vẫn nhận `docker-compose.yml`.
- Khóa `version:` ở đầu file đã **lỗi thời** — Compose v2 bỏ qua (kèm cảnh báo).
- `depends_on` không có `condition` chỉ chờ container **chạy**, không chờ DB **sẵn sàng** → app vẫn nên có retry.

## 12. Dọn dẹp

| Lệnh | Xóa gì |
|---|---|
| `docker container prune` | Container đã dừng |
| `docker image prune` | Image dangling (`<none>`) |
| `docker image prune -a` | Mọi image không container nào dùng |
| `docker volume prune` | Volume **vô danh** không ai dùng |
| `docker volume prune -a` | Mọi volume không ai dùng, kể cả named |
| `docker network prune` | Network không ai dùng |
| `docker builder prune` | Build cache |
| `docker system prune` | Container dừng + network thừa + image dangling + build cache không dùng. **Không** đụng volume |
| `docker system prune -a --volumes` | Thêm mọi image không dùng + volume **vô danh** không dùng — mạnh, cẩn thận (named volume vẫn còn) |
| `docker system df` | Xem dung lượng đang dùng (image, container, volume, cache) |

Dọn đúng phạm vi khi máy có container khác (lab dùng tiền tố `lab31-`):

```powershell
docker rm -f lab31-pg
docker volume rm lab31-pgdata
docker network rm lab31-net
```

---

## 13. Lệnh image và container

**Image**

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

**Container**

| Lệnh | Làm gì |
|---|---|
| `docker ps` / `docker ps -a` | Đang chạy / tất cả (kể cả `Exited`) |
| `docker logs X` / `-f` / `--tail 50` | Output process chính / theo dõi / 50 dòng cuối |
| `docker exec -it X sh` | Mở shell **bên trong** container đang chạy |
| `docker exec X psql -U postgres -c "select 1"` | Chạy một lệnh rồi thoát |
| `docker stop X` / `start X` / `restart X` | Dừng / chạy lại / khởi động lại |
| `docker rm X` / `rm -f X` / `rm -f -v X` | Xóa / xóa khi đang chạy / xóa kèm volume vô danh |
| `docker inspect X` | Toàn bộ cấu hình (JSON): IP, mount, env, exit code |
| `docker stats` | CPU / RAM từng container, thời gian thực |
| `docker top X` | Process bên trong container |
| `docker cp X:/app/log.txt .` | Copy file ra / vào container |
| `docker port X` | Cổng đã map |

```powershell
docker inspect lab31-pg --format "{{range .Mounts}}{{.Type}} {{.Name}} -> {{.Destination}}{{end}}"
docker inspect lab31-pg --format "{{.State.Status}} {{.State.ExitCode}}"
```

## 14. Cờ docker run, restart policy, healthcheck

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
| `--rm` | Tự xóa container (kèm volume vô danh) khi process kết thúc — chạy một lần |
| `-it` | Tương tác (`-i` giữ stdin, `-t` cấp terminal) |
| `--restart unless-stopped` | Tự khởi động lại (bảng dưới) |
| `--memory 512m --cpus 1` | Giới hạn tài nguyên (cgroup) |
| `--entrypoint sh` | Ghi đè `ENTRYPOINT` |

```powershell
docker run -d --name lab31-pg -e POSTGRES_PASSWORD=<mật-khẩu> -p 5432:5432 -v lab31-pgdata:/var/lib/postgresql postgres:18-alpine
docker run --rm -it alpine:3.22 sh
```

**Restart policy**

| `--restart` | Khởi động lại khi |
|---|---|
| `no` (mặc định) | Không bao giờ |
| `on-failure[:N]` | Thoát với exit code ≠ 0 (tối đa N lần) |
| `always` | Luôn luôn; dừng tay bằng `docker stop` thì chờ tới khi daemon khởi động lại mới chạy lại |
| `unless-stopped` | Như `always`, nhưng đã `docker stop` tay thì **không** tự chạy lại kể cả khi daemon khởi động lại |

**Healthcheck** (Dockerfile `HEALTHCHECK` hoặc compose `healthcheck`)

| Tùy chọn | Mặc định |
|---|---|
| `--interval` | 30s |
| `--timeout` | 30s |
| `--start-period` | 0s |
| `--start-interval` | 5s |
| `--retries` | 3 |

Trạng thái: `starting` → `healthy` / `unhealthy` (thấy ở `docker ps`). Lệnh trả 0 = khỏe, 1 = không khỏe. Docker **không** tự khởi động lại container `unhealthy` — chỉ báo trạng thái (Compose `service_healthy`, orchestrator mới dùng).

## 15. Chọn cái nào

| So sánh | Khác nhau |
|---|---|
| `RUN` vs `CMD` | `RUN` chạy lúc **build** (cài gói), tạo layer; `CMD` chạy lúc **container khởi động** |
| `CMD` vs `ENTRYPOINT` | `docker run img abc`: thay `CMD` bằng `abc`; với `ENTRYPOINT` thì `abc` thành tham số. `ENTRYPOINT` = chương trình, `CMD` = tham số mặc định |
| Exec form vs shell form | `["dotnet", "Api.dll"]` chạy trực tiếp là PID 1, nhận `SIGTERM` → tắt êm. `dotnet Api.dll` chạy qua `/bin/sh -c` → ưu tiên exec form |
| `ARG` vs `ENV` | `ARG` chỉ sống lúc build; `ENV` còn trong container. Không đưa secret vào cả hai (nằm trong history) |
| `COPY` vs `ADD` | `ADD` có thêm phép "ma thuật" (giải nén, URL) → dùng `COPY` cho rõ |
| `docker run` / `start` / `exec` | `run` **tạo mới** từ image rồi chạy; `start` chạy lại container **đã có** (`Exited`); `exec` chạy **thêm** một lệnh trong container **đang chạy** |
| `stop` vs `kill` vs `rm -f` | `stop`: `SIGTERM`, chờ 10 giây, `SIGKILL`; `kill`: `SIGKILL` ngay; `rm -f`: kill rồi xóa |
| `EXPOSE` vs `-p` | `EXPOSE` chỉ ghi chú; `-p` mới mở cổng ra host |

**Named volume vs bind mount**

| | Named volume | Bind mount |
|---|---|---|
| Ai quản lý | Docker | Mình |
| Sống qua `docker rm` | Có | Có (là thư mục thật) |
| Hiệu năng trên Windows | Tốt (nằm trong WSL 2) | Chậm hơn khi trỏ ổ Windows |
| Quyền file | Ít rắc rối | Hay rắc rối (UID, quyền Linux vs Windows) |
| Sửa file từ host | Khó | Dễ |
| Dùng cho | Dữ liệu database | File cấu hình, source code khi dev |

**Base image**

| Tag | Khi nào |
|---|---|
| Debian / Ubuntu (`18`, `10.0`, `10.0-noble`) | Mặc định, đủ công cụ, tương thích rộng |
| Alpine (`18-alpine`) | Nhỏ hơn; dùng musl libc thay glibc (đo thật: `x86_64-pc-linux-musl`) |
| Chiseled (`10.0-noble-chiseled`) | .NET tối giản, không shell, không package manager → ít bề mặt tấn công, khó debug bằng `exec sh` |

## 16. Xử lý sự cố

| Triệu chứng | Nguyên nhân hay gặp | Kiểm tra / sửa |
|---|---|---|
| `failed to connect to the docker API` | Docker Desktop chưa chạy | Mở Docker Desktop, chờ "Engine running", `docker version` |
| `run -d` in ID nhưng `ps` không thấy | Process chính thoát ngay | `docker ps -a` (thấy `Exited (1)`) → `docker logs X` |
| `port is already allocated` | Cổng host đã bị chiếm | `-p 5433:5432`, sửa `Port`; `netstat -ano \| findstr 5432` |
| `No such host is known` | Host gọi bằng tên container | Host dùng `localhost:<cổng host>` |
| `could not translate host name` | Hai container ở network `bridge` mặc định | Cùng một user-defined network / Compose |
| `Connection refused` từ container khác | Gọi `localhost` trong container, hoặc dùng cổng host | `<tên service>:<cổng trong container>` |
| App trong container không nghe ngoài | App bind `127.0.0.1` trong container | ASP.NET Core image nghe `8080` mọi interface; map `-p x:8080` |
| `password authentication failed` sau khi đổi `-e` | Volume đã khởi tạo, `POSTGRES_*` bị bỏ qua | `ALTER USER ... PASSWORD`, hoặc xóa volume |
| `invalid reference format` | Nối dòng sai shell, tên image viết hoa / có khoảng trắng | Viết một dòng; tên image chữ thường |
| `Exited (137)` | Bị `SIGKILL`: hết RAM (OOM) hoặc không tắt kịp sau `SIGTERM` | `docker inspect X --format "{{.State.OOMKilled}}"`, tăng `--memory`, dùng exec form |
| Build chậm, image to | Thiếu `.dockerignore`, copy code trước `restore`, không multi-stage | [Mục 10](#10-dockerfile) |
| Ổ đĩa đầy | Image / volume / build cache tích tụ | `docker system df` → `prune` |

Lệnh soi chung: `docker logs X` → `docker inspect X` → `docker exec -it X sh` → `docker stats`.

## 17. Bẫy hay gặp

| Triệu chứng | Nguyên nhân | Cách sửa | README |
|---|---|---|---|
| `rm` để chạy lại là mất database | Không gắn named volume | Luôn `-v <tên>:<thư mục dữ liệu>` | [4.A](README.md#a-chạy-database-không-gắn-named-volume) |
| Ổ đĩa đầy volume tên hash | `rm` không `-v` để lại volume vô danh | `--rm` / `rm -v`, `docker volume prune` | [4.B](README.md#b-volume-mồ-côi-tích-tụ) |
| Postgres 18 dừng ngay, log nhắc `pg_ctlcluster` | Mount `/var/lib/postgresql/data` theo hướng dẫn cũ | 18+ dùng `/var/lib/postgresql`; lên major thì `pg_upgrade` / dump | [4.C](README.md#c-postgres-18-đổi-đường-dẫn-dữ-liệu) |
| Đổi `POSTGRES_PASSWORD` mà vẫn sai mật khẩu | Volume đã có dữ liệu, khởi tạo bị bỏ qua | `ALTER USER postgres PASSWORD '...'` hoặc xóa volume | [4.D](README.md#d-đổi-postgres_password-mà-mật-khẩu-không-đổi) |
| `No such host is known` / `could not translate host name` / gọi vào chính mình | Nhầm `localhost` và tên container, hoặc ở network mặc định | Host: `localhost:<cổng host>`; container: `<tên>:<cổng trong>` cùng user-defined network | [4.E](README.md#e-nhầm-localhost-và-tên-container) |
| `port is already allocated` | Trùng cổng host | `-p 5433:5432`, sửa `Port` | [4.F](README.md#f-trùng-cổng-trên-máy-host) |
| Pull lên major mới bất ngờ; mật khẩu lộ ở `docker inspect` | Tag `latest`, mật khẩu trong lệnh | Ghi tag cụ thể; secret quản lý riêng | [4.G](README.md#g-dùng-tag-latest-và-để-mật-khẩu-thật-trong-lệnh) |
| `invalid reference format`, `'-v' is not recognized` | Nối dòng sai shell (backtick trong cmd) | Viết một dòng, chỉ copy phần lệnh | [4.H](README.md#h-nối-dòng-sai-shell-gặp-khi-làm-bài) |
| ASP.NET Core trong container không vào được | `-p 5000:80` / `-p 5000:5000` với image .NET 8+ | Cổng trong container là **8080** | — |
| Sửa một dòng code là restore lại từ đầu | Copy cả code trước `restore` | Copy `.csproj` + `restore` trước, code sau | — |
| Build context to, `bin/obj` Windows lọt vào image | Thiếu `.dockerignore` | Thêm `.dockerignore` | — |
| Secret nằm trong `docker image history` | `ENV` / `ARG` secret trong Dockerfile | Truyền lúc chạy; lúc build dùng `RUN --mount=type=secret` | — |
| API lỗi kết nối DB lúc khởi động | `depends_on` chỉ chờ container chạy | `condition: service_healthy` + healthcheck, app có retry | — |
| Mất dữ liệu sau `compose down` | Dùng `down -v` | Chỉ `-v` khi muốn làm lại từ đầu | — |
| App bị kill sau 10 giây khi `stop` | Shell form `ENTRYPOINT` → không nhận `SIGTERM` | Exec form `["dotnet", "Api.dll"]` | — |

## 18. Câu hỏi phỏng vấn

1. **Docker giải quyết vấn đề gì?** Đóng gói app cùng runtime, thư viện, cấu hình, OS rút gọn thành image; máy nào có Docker cũng chạy y hệt → hết "máy em chạy được"; dựng / xóa database trong một lệnh. → [1](#1-docker-giải-quyết-gì-container-và-máy-ảo)
2. **Image và container khác nhau thế nào?** Image là khuôn **chỉ đọc** nhiều layer, không chạy. Container = image + lớp ghi riêng + process. Một image → nhiều container (class → object); xóa container mất lớp ghi. → [2](#2-kiến-trúc-và-thuật-ngữ)
3. **Container khác máy ảo thế nào?** VM ảo hóa phần cứng, mỗi VM một OS → GB, phút, cô lập mạnh. Container là process cô lập bằng namespace / cgroup, **chung kernel** → MB, giây, cô lập yếu hơn. Windows chạy image Linux nhờ WSL 2. → [1](#1-docker-giải-quyết-gì-container-và-máy-ảo)
4. **Namespace, cgroup, union filesystem là gì?** Namespace cô lập tầm nhìn (PID, mạng, mount); cgroup giới hạn CPU / RAM; union FS (overlay2) xếp layer chỉ đọc + lớp ghi, copy-on-write. → [2](#2-kiến-trúc-và-thuật-ngữ)
5. **Layer là gì? Vì sao Dockerfile .NET copy `.csproj` và `restore` trước khi copy code?** Mỗi `RUN` / `COPY` / `ADD` là một layer được cache; layer đổi thì mọi layer sau build lại. Restore trước → sửa code vẫn dùng cache restore. → [3](#3-image-tên-tag-layer)
6. **Multi-stage build là gì, lợi ích?** Stage SDK để publish, stage cuối chỉ copy output sang image `aspnet` → nhỏ, không SDK / source, ít bề mặt tấn công. → [10](#10-dockerfile)
7. **`CMD` và `ENTRYPOINT` khác nhau? `RUN` khác `CMD`?** `RUN` chạy lúc build. `CMD` bị tham số `docker run` thay; `ENTRYPOINT` nhận tham số nối thêm. Dùng exec form để app là PID 1 nhận `SIGTERM`; shell form `ENTRYPOINT` bỏ qua `CMD`. → [10](#10-dockerfile)
8. **`EXPOSE` có mở cổng không? ASP.NET Core trong container gọi không được thì kiểm tra gì?** Không, chỉ ghi chú; phải `-p`. Image .NET 8+ nghe **8080** → `-p 5000:8080`; rồi `docker ps -a`, `docker logs`. → [5](#5-port-mapping)
9. **Volume và bind mount khác nhau? Dữ liệu database để đâu?** Named volume do Docker quản lý, sống qua `rm`, ít rắc rối quyền → database. Bind mount là thư mục host → cấu hình, source khi dev. → [7](#7-volume-và-bind-mount)
10. **`docker stop` và `docker rm` khác nhau với dữ liệu?** `stop` giữ lớp ghi và volume; `rm` xóa lớp ghi, volume named còn, vô danh thành mồ côi (chỉ `rm -v` xóa). → [4](#4-container-vòng-đời-lớp-ghi-tín-hiệu-dừng)
11. **Đổi `POSTGRES_PASSWORD` rồi chạy lại vẫn sai mật khẩu, vì sao?** `POSTGRES_*` chỉ dùng khi volume rỗng; sửa bằng `ALTER USER` hoặc xóa volume. → [6](#6-biến-môi-trường-và-cấu-hình)
12. **Hai container gọi nhau thế nào? Vì sao API gọi `localhost:5432` không vào DB?** Trong container `localhost` là chính nó. Cùng user-defined network, gọi `db:5432` (tên + cổng trong container); network `bridge` mặc định không có DNS theo tên. Host thì `localhost:<cổng host>`. → [8](#8-network)
13. **Docker Compose dùng làm gì?** Khai báo nhiều service, network, volume trong `compose.yaml`; `up -d` / `down`; tự tạo network để gọi bằng tên service; `down -v` xóa cả volume. → [11](#11-docker-compose)
14. **`depends_on` có đảm bảo DB sẵn sàng?** Không, chỉ chờ container chạy. Dùng `condition: service_healthy` + `healthcheck` (`pg_isready`), app vẫn retry. → [11](#11-docker-compose)
15. **Restart policy có những loại nào?** `no` (mặc định), `on-failure[:N]`, `always`, `unless-stopped` (không chạy lại nếu đã stop tay). → [14](#14-cờ-docker-run-restart-policy-healthcheck)
16. **Healthcheck hoạt động thế nào?** Lệnh chạy định kỳ (mặc định 30 giây, 3 lần thất bại → `unhealthy`); Docker chỉ báo trạng thái, không tự restart — Compose / orchestrator dùng nó. → [14](#14-cờ-docker-run-restart-policy-healthcheck)
17. **Truyền secret vào container thế nào cho an toàn?** Không `ENV` / `ARG` / `COPY` secret vào image; truyền lúc chạy (`.env` không commit), lúc build dùng `--mount=type=secret`; production dùng secret manager vì `-e` lộ ở `docker inspect`. → [6](#6-biến-môi-trường-và-cấu-hình), [10](#10-dockerfile)
18. **Container chạy `-d` rồi biến mất, debug thế nào?** `docker ps -a` thấy `Exited (code)` → `docker logs`, `docker inspect` (env, mount, exit code, `OOMKilled`); còn chạy thì `exec -it sh`, `stats`. 137 = bị `SIGKILL` / OOM. → [16](#16-xử-lý-sự-cố)
19. **Kể vài thực hành tốt khi viết Dockerfile.** Ghim tag; ít đổi lên trên; multi-stage; user không root (`USER $APP_UID`); `.dockerignore`; không secret trong image; exec form; một process, log ra stdout. → [10](#10-dockerfile)
20. **Tag `latest` có vấn đề gì?** Không phải "bản mới nhất ổn định" mà là tag mặc định; mỗi lần pull có thể lên major mới (vd. Postgres 17 → 18 đổi đường dẫn dữ liệu). Ghi tag cụ thể hoặc digest. → [3](#3-image-tên-tag-layer)

## 19. Nguồn

- Docker overview, kiến trúc: https://docs.docker.com/get-started/docker-overview/
- Dockerfile reference (CMD / ENTRYPOINT, HEALTHCHECK, STOPSIGNAL): https://docs.docker.com/reference/dockerfile/
- Multi-stage build: https://docs.docker.com/build/building/multi-stage/ · Build secrets: https://docs.docker.com/build/building/secrets/ · Build cache: https://docs.docker.com/build/cache/
- `docker run` (restart policy, cờ): https://docs.docker.com/reference/cli/docker/container/run/ · Start containers automatically: https://docs.docker.com/engine/containers/start-containers-automatically/
- Volumes: https://docs.docker.com/engine/storage/volumes/ · Bind mounts: https://docs.docker.com/engine/storage/bind-mounts/
- Networking: https://docs.docker.com/engine/network/ · Bridge driver: https://docs.docker.com/engine/network/drivers/bridge/
- Prune: https://docs.docker.com/engine/manage-resources/pruning/ · `docker system prune`: https://docs.docker.com/reference/cli/docker/system/prune/
- Compose file reference: https://docs.docker.com/reference/compose-file/ · Startup order (`depends_on`): https://docs.docker.com/compose/how-tos/startup-order/
- Image Postgres chính thức (biến `POSTGRES_*`, đường dẫn 18+): https://hub.docker.com/_/postgres
- .NET container images (cổng 8080, `APP_UID`): https://learn.microsoft.com/dotnet/core/docker/container-images · Containerize với `dotnet publish`: https://learn.microsoft.com/dotnet/core/containers/sdk-publish
- Biến môi trường trong cấu hình ASP.NET Core (`__`): https://learn.microsoft.com/aspnet/core/fundamentals/configuration/
