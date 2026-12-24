# Mục 12: Docker cơ bản — image, container, volume, network

> Roadmap: [roadmap.sh/aspnet-core](https://roadmap.sh/aspnet-core) → Containerization · Kế hoạch TECH: buổi #31
>
> Phiên bản: Docker Engine 29.7.2 qua Docker Desktop (Windows, engine Linux qua WSL 2), image `postgres:18-alpine` (PostgreSQL 18.6), Npgsql 10.0.3. Dockerfile là buổi #57, docker compose là #58 — mục này chỉ **dùng** image có sẵn bằng lệnh `docker`.
>
> Project: [PgConnect/](PgConnect/) — console .NET kết nối PostgreSQL chạy trong container.
>
> Tra nhanh: [CHEATSHEET.md](CHEATSHEET.md)

---

## 1. Mục tiêu bài học (Why & What)

- **Vấn đề giải quyết**:
  - Hiểu Docker giải quyết vấn đề gì, và **image / container / volume / network** là gì — đủ để tự đọc một lệnh `docker run` dài và biết từng phần làm gì.
  - Chạy PostgreSQL bằng một lệnh thay vì cài vào máy; vào trong container chạy SQL; xem log.
  - Biết dữ liệu nằm ở đâu: vì sao `docker rm` làm mất database, và volume giữ lại thế nào.
  - Kết nối tới container từ **app trên máy host** (qua cổng) và từ **container khác** (qua tên trong network) — nền cho Redis (#32), docker compose (#58) và Kubernetes (#73, #109).

- **Vị trí trong lộ trình**:
  - Trước đó: database dùng SQLite (một file) — mục này chuyển sang database dạng server chạy trong container.
  - Sau mục này: khối project TicketHub (#79 → #45 → #48 → #49, database chạy bằng Docker), Redis bằng Docker (#32–33), Dockerfile (#57), docker compose (#58), Kubernetes (#73, #109).

---

## 2. Bản chất kỹ thuật & Cơ chế bên dưới (Under the Hood)

### A. Docker giải quyết vấn đề gì

Không có Docker, muốn dùng PostgreSQL phải: tải bộ cài đúng phiên bản → cài vào Windows → cấu hình service, user, cổng → máy đồng nghiệp làm lại từ đầu, dễ lệch phiên bản ("máy em chạy được").

Docker đóng gói **phần mềm + mọi thứ nó cần** (thư viện, file cấu hình, hệ điều hành rút gọn) thành một **image**. Máy nào có Docker chỉ cần một lệnh là chạy y hệt nhau, xóa đi không để lại rác trong Windows.

**Container khác máy ảo (VM):**

```
Máy ảo                                   Container
┌─────────┐ ┌─────────┐                  ┌─────────┐ ┌─────────┐
│  App A  │ │  App B  │                  │  App A  │ │  App B  │
│ Hệ điều │ │ Hệ điều │                  │ thư viện│ │ thư viện│
│ hành đủ │ │ hành đủ │                  └────┬────┘ └────┬────┘
└────┬────┘ └────┬────┘                  ─────┴───────────┴─────
   Hypervisor (ảo hóa phần cứng)            Docker engine
     Máy thật                               Kernel Linux DÙNG CHUNG
```

- VM giả lập cả phần cứng, mỗi VM chạy một hệ điều hành đầy đủ → nặng (GB), khởi động theo phút.
- Container chỉ là **process được cô lập** (thấy file, mạng, process riêng) nhưng **dùng chung kernel** của máy → nhẹ (MB), khởi động theo giây (đo: Postgres sẵn sàng sau ~2–3 giây).
- Image Postgres là image **Linux**. Trên Windows, Docker Desktop chạy một máy Linux nhỏ trong **WSL 2** để có kernel Linux — vì vậy phải mở Docker Desktop trước khi gõ lệnh (chưa mở → `failed to connect to the docker API at npipe:////./pipe/dockerDesktopLinuxEngine`).

→ bước 0

### B. Image — khuôn đóng gói sẵn

Image là **khuôn chỉ đọc**: hệ điều hành rút gọn + phần mềm + cấu hình mặc định. Image không chạy; container mới chạy.

**Tên image:** `postgres:18-alpine`

| Phần | Ý nghĩa |
|---|---|
| `postgres` | Repository trên **registry** (mặc định Docker Hub; đầy đủ là `docker.io/library/postgres`) |
| `18-alpine` | **Tag** — phiên bản: PostgreSQL 18, nền Alpine Linux (bản rút gọn, nhỏ hơn bản Debian) |
| Không ghi tag | Mặc định là `latest` — mỗi lần pull có thể ra phiên bản khác → luôn ghi tag cụ thể |

**Layer:** image gồm nhiều **lớp** xếp chồng, mỗi lớp là một bước tạo image (cài gói, copy file, đặt biến môi trường). Hai image dùng chung lớp nền thì chỉ tải và lưu một lần. `docker image history` liệt kê các lớp.

**Cấu hình có sẵn trong image** (xem bằng `docker image inspect`) — đo được với `postgres:18-alpine`:

| Mục | Giá trị | Nghĩa |
|---|---|---|
| `Cmd` / `Entrypoint` | `docker-entrypoint.sh postgres` | Lệnh chạy khi container khởi động |
| `ExposedPorts` | `5432/tcp` | Cổng phần mềm lắng nghe **bên trong** container — chỉ để ghi chú, không tự mở ra máy host |
| `Volumes` | `/var/lib/postgresql` | Thư mục image khai báo là "dữ liệu" (mục E) |
| `Env` | `PGDATA=/var/lib/postgresql/18/docker` | Postgres 18 lưu dữ liệu trong thư mục con theo phiên bản |

→ bước 1

### C. Container — một lần chạy của image

Container = image + **một lớp ghi được** (writable layer) riêng + một process đang chạy. Một image tạo được **nhiều** container độc lập (giống class và object).

```
          image postgres:18-alpine (chỉ đọc, dùng chung)
             │                       │
   ┌─────────┴────────┐    ┌─────────┴────────┐
   │ lớp ghi riêng     │    │ lớp ghi riêng     │
   │ container lab31-pg│    │ container lab31-pg2│
   └──────────────────┘    └──────────────────┘
```

**Vòng đời:**

```
docker run ──► Up (đang chạy) ──docker stop──► Exited ──docker start──► Up
                                                  │
                                              docker rm ──► mất hẳn (kể cả lớp ghi)
```

- `stop` chỉ dừng process — lớp ghi và volume **còn nguyên**, `start` lại là chạy tiếp.
- `rm` xóa container và lớp ghi của nó. Container còn chạy thì cần `rm -f`.
- Process chính kết thúc (lỗi cấu hình…) thì container chuyển `Exited` ngay — đọc `docker logs` để biết vì sao.

**Cấu hình container bằng biến môi trường** (`-e`): image Postgres đọc `POSTGRES_PASSWORD` (bắt buộc), `POSTGRES_USER` (mặc định `postgres`), `POSTGRES_DB` (mặc định trùng user) **khi khởi tạo database lần đầu**.

**Các lệnh hay dùng:**

| Lệnh | Làm gì |
|---|---|
| `docker run -d --name X -e K=V -p H:C image` | Tạo + chạy container: `-d` chạy nền, `--name` đặt tên (không thì Docker tự đặt tên ngẫu nhiên) |
| `docker ps` / `docker ps -a` | Container đang chạy / tất cả (kể cả `Exited`) |
| `docker logs X` (`-f` để theo dõi) | Xem output của process chính |
| `docker exec -it X <lệnh>` | Chạy thêm một lệnh **bên trong** container đang chạy (vd. `psql`, `sh`) |
| `docker stop X` / `docker start X` / `docker rm -f X` | Dừng / chạy lại / xóa |

→ bước 2, 3

### D. Port mapping — mở cổng ra máy host

Mỗi container có **mạng riêng**: Postgres trong container lắng nghe cổng 5432 **của container**, máy host không thấy. `-p <cổng host>:<cổng container>` nối hai bên:

```
App .NET trên Windows ──► localhost:5432 ──(-p 5432:5432)──► container lab31-pg :5432
                         localhost:5433 ──(-p 5433:5432)──► container lab31-pg2 :5432
```

- Vế trái là cổng **máy host** (phải còn trống), vế phải là cổng **trong container** (do phần mềm quyết định).
- Hai container cùng lắng nghe 5432 bên trong vẫn chạy song song được, chỉ cần map ra hai cổng host khác nhau.
- Hai container cùng xin một cổng host → container thứ hai lỗi `Bind for 0.0.0.0:5432 failed: port is already allocated`.
- `EXPOSE` / `ExposedPorts` trong image **không** tự mở cổng; không có `-p` thì máy host không kết nối được.

→ bước 3, 4

### E. Volume — dữ liệu sống lâu hơn container

Dữ liệu ghi vào lớp ghi của container **mất khi `docker rm`**. Database cần thư mục dữ liệu nằm **ngoài** container → volume: thư mục do Docker quản lý, gắn (mount) vào một đường dẫn trong container.

| Loại | Cách tạo | Đặc điểm |
|---|---|---|
| **Volume vô danh** | Tự sinh khi image khai báo `VOLUME` mà mình không `-v` | Tên là chuỗi hash; container mới **không** dùng lại → dữ liệu coi như mất; `docker rm` (không `-v`) để lại volume mồ côi |
| **Named volume** | `-v lab31-pgdata:/var/lib/postgresql` | Có tên → container mới gắn lại đúng volume, dữ liệu còn nguyên. Dùng cho database |
| Bind mount | `-v D:\thu-muc:/duong-dan` | Gắn thẳng thư mục Windows — tiện sửa file cấu hình, chậm và rắc rối quyền khi làm thư mục dữ liệu database |

**Hai điều riêng của image Postgres (đã thử):**
- **Postgres 18 đổi chỗ mount**: gắn vào `/var/lib/postgresql` (dữ liệu nằm trong `18/docker`). Hướng dẫn cũ (≤ 17) ghi `/var/lib/postgresql/data` → với 18 container dừng ngay, log báo `in 18+, these Docker images are configured to store database data in a format which is compatible with "pg_ctlcluster"`.
- **Khởi tạo chỉ chạy khi volume rỗng**: `POSTGRES_PASSWORD`, `POSTGRES_USER`, `POSTGRES_DB` chỉ có tác dụng **lần đầu**. Volume đã có dữ liệu thì đổi mật khẩu ở `-e` không có tác dụng — mật khẩu cũ vẫn dùng.

→ bước 5, 6

### F. Network — container gọi nhau

| Ai gọi | Gọi bằng gì | Cổng |
|---|---|---|
| App trên **máy host** | `localhost` | Cổng **host** (vế trái của `-p`) |
| **Container khác** cùng user-defined network | **Tên container** (`lab31-pg`) | Cổng **trong container** (5432), không cần `-p` |
| Container gọi `localhost` | Chính nó, **không** phải máy host | — |

- Container mới mặc định vào network `bridge` — ở network này **không** gọi được nhau bằng tên (đã thử: `could not translate host name "lab31-pg"`).
- Tự tạo network (`docker network create lab31-net`) → Docker có **DNS nội bộ**: tên container thành hostname. Đây chính là cách API và database gọi nhau trong docker compose (#58) và trong Kubernetes (Service, #73).
- Máy host **không** phân giải được tên container (đã thử từ .NET: `No such host is known`).

→ bước 7

---

## 3. Code & Kịch Bản Thực Hành (Code & Verify)

### A. Chạy PostgreSQL bằng Docker và kết nối từ .NET — `PgConnect`

**Đã tạo sẵn:**
- Thư mục mục mới `src/12_Docker/`, project console [PgConnect/](PgConnect/) (Npgsql 10.0.3), đã thêm vào `learning-notes.slnx`. `Program.cs` có `TODO (bước 4)`.
- Mọi tên dùng tiền tố `lab31-` để dọn dễ. Máy đang có container khác (`local-fl5-admin-bff`) — **không** đụng tới, lệnh dọn ở bước 8 chỉ xóa đúng tên `lab31-`.

Mọi lệnh viết **một dòng** — chạy được ở cả PowerShell lẫn Command Prompt (cmd). Muốn xuống dòng thì ký tự nối dòng khác nhau: PowerShell dùng backtick `` ` ``, cmd dùng `^` — nhầm là lỗi `invalid reference format`.

**Bước 0 — Docker đã chạy chưa (mục A).** Mở Docker Desktop, đợi trạng thái "Engine running", rồi:

```powershell
docker version
docker ps
```

Thấy cả `Client` lẫn `Server` → sẵn sàng.

**Bước 1 — tải và soi image (mục B).**

```powershell
docker pull postgres:18-alpine
docker image ls postgres
docker image history postgres:18-alpine
docker image inspect postgres:18-alpine --format "{{json .Config.Env}} {{json .Config.ExposedPorts}} {{json .Config.Volumes}}"
```

Quan sát: các lớp trong `history` (lớp `VOLUME`, `EXPOSE`, `ENV PGDATA`…), đối chiếu bảng cấu hình ở mục B.

**Bước 2 — chạy thiếu mật khẩu (mục C).**

```powershell
docker run --name lab31-nopass postgres:18-alpine
docker ps -a
docker rm lab31-nopass
```

Quan sát: lệnh trả về ngay, `ps -a` thấy `Exited (1)`. Đọc lỗi in ra để biết thiếu gì.

**Bước 3 — chạy đúng, vào trong container (mục C, D).**

```powershell
docker run -d --name lab31-pg -e POSTGRES_PASSWORD=Passw0rd! -p 5432:5432 postgres:18-alpine
docker ps
docker logs lab31-pg
docker exec -it lab31-pg psql -U postgres
```

Trong `psql`:

```sql
create table notes (id serial primary key, body text);
insert into notes (body) values ('hello docker');
select * from notes;
\q
```

Quan sát: cột `PORTS` của `docker ps` (`0.0.0.0:5432->5432/tcp`), dòng cuối log `database system is ready to accept connections`.

**Bước 4 — kết nối từ app .NET trên máy host (mục D, tự viết).** Làm 2 `TODO (bước 4)` trong [PgConnect/Program.cs](PgConnect/Program.cs), rồi:

```powershell
dotnet run --project src/12_Docker/PgConnect
```

In ra `PostgreSQL 18.6 on x86_64-pc-linux-musl…` là đạt **kết quả của buổi**. Thử đổi `Port` sang 5433 xem lỗi gì.

**Bước 5 — vòng đời và dữ liệu không có volume (mục C, E).**

```powershell
docker stop lab31-pg
docker start lab31-pg
docker exec lab31-pg psql -U postgres -c "select * from notes"

docker inspect lab31-pg --format "{{range .Mounts}}{{.Type}} {{.Name}} -> {{.Destination}}{{end}}"
docker rm -f lab31-pg
docker run -d --name lab31-pg -e POSTGRES_PASSWORD=Passw0rd! -p 5432:5432 postgres:18-alpine
docker exec lab31-pg psql -U postgres -c "select * from notes"
docker volume ls
```

Quan sát: sau `stop`/`start` dữ liệu ra sao; sau `rm` + `run` lại thì sao; `volume ls` có những volume nào, so với tên volume `inspect` in ra lúc trước.

Dọn trước bước 6: `docker rm -f -v lab31-pg` rồi `docker volume prune -f` (xóa volume **vô danh** không còn container nào dùng; named volume không bị xóa).

**Bước 6 — named volume (mục E).**

```powershell
docker run -d --name lab31-pg -e POSTGRES_PASSWORD=Passw0rd! -p 5432:5432 -v lab31-pgdata:/var/lib/postgresql postgres:18-alpine
docker exec lab31-pg psql -U postgres -c "create table notes (id serial primary key, body text); insert into notes (body) values ('survives rm');"

docker rm -f lab31-pg
docker run -d --name lab31-pg -e POSTGRES_PASSWORD=KhacMatKhau -p 5432:5432 -v lab31-pgdata:/var/lib/postgresql postgres:18-alpine
docker exec lab31-pg psql -U postgres -c "select * from notes"
```

Rồi sửa `PgConnect` cho đếm số dòng bảng `notes`, chạy lại với mật khẩu `Passw0rd!` và với `KhacMatKhau`. Thử thêm (container lỗi rồi xóa đi):

```powershell
docker run --name lab31-oldpath -e POSTGRES_PASSWORD=x -v lab31-old:/var/lib/postgresql/data postgres:18-alpine
docker rm lab31-oldpath; docker volume rm lab31-old
```

**Bước 7 — container gọi container (mục F).**

```powershell
# 1. Network mặc định: gọi bằng tên
docker run --rm -e PGPASSWORD=Passw0rd! postgres:18-alpine psql -h lab31-pg -U postgres -c "select 1"

# 2. Tạo network, nối lab31-pg vào, gọi lại bằng tên
docker network create lab31-net
docker network connect lab31-net lab31-pg
docker run --rm --network lab31-net -e PGPASSWORD=Passw0rd! postgres:18-alpine psql -h lab31-pg -U postgres -c "select * from notes"
docker network inspect lab31-net
```

`--rm` = container tự xóa khi lệnh xong — tiện cho container chạy một lần. Đổi thử `Host=lab31-pg` trong `PgConnect` xem máy host có gọi bằng tên được không.

**Bước 8 — dọn dẹp.**

```powershell
docker rm -f lab31-pg
docker volume rm lab31-pgdata
docker network rm lab31-net
docker ps -a; docker volume ls
```

Giữ image `postgres:18-alpine` (dùng lại ở #32, #48) hoặc xóa bằng `docker image rm postgres:18-alpine`.

**Đoán trước khi chạy:**
1. Bước 2: chạy Postgres **không** có `POSTGRES_PASSWORD` thì chuyện gì xảy ra?
2. Bước 5: sau `stop` → `start`, bảng `notes` còn không? Sau `rm -f` → `run` lại (không `-v`) thì sao?
3. Bước 5: sau `rm -f` (không `-v`), `docker volume ls` còn volume cũ không?
4. Bước 6: `rm` rồi `run` lại với **cùng** named volume nhưng `POSTGRES_PASSWORD=KhacMatKhau`. Dữ liệu còn không? Đăng nhập bằng mật khẩu nào?
5. Bước 6: Postgres 18 mà gắn volume vào `/var/lib/postgresql/data` (như hướng dẫn cũ) thì sao?
6. Bước 7: gọi `psql -h lab31-pg` từ container khác ở network mặc định thì sao? Ở `lab31-net` thì sao? App trên máy host dùng `Host=lab31-pg` thì sao?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. Container **dừng ngay**, `Exited (1)`, lỗi `Database is uninitialized and superuser password is not specified. You must specify POSTGRES_PASSWORD to a non-empty value…`.
2. `stop`/`start`: **còn** (`hello docker`) — lớp ghi và volume không bị đụng. `rm` + `run` lại: **mất** — `ERROR: relation "notes" does not exist`. Container mới nhận volume vô danh **mới, rỗng**.
3. **Còn** — volume vô danh của container cũ thành volume mồ côi (`docker volume ls` vẫn liệt kê tên hash; container `lab31-nopass` ở bước 2 cũng để lại một cái). Chỉ `rm -v` hoặc `docker volume prune` mới xóa.
4. Dữ liệu **còn** (`survives rm`). Mật khẩu **cũ** `Passw0rd!` vẫn đúng; `KhacMatKhau` báo `password authentication failed for user "postgres"` — volume đã có dữ liệu nên bước khởi tạo bị bỏ qua.
5. Container dừng ngay (`Exited (1)`): `Error: in 18+, these Docker images are configured to store database data in a format which is compatible with "pg_ctlcluster"…`, kèm gợi ý gắn vào `/var/lib/postgresql`.
6. Network mặc định: `could not translate host name "lab31-pg" to address`. `lab31-net`: **được**, trả `survives rm`, IP dạng `172.19.0.x`, cổng 5432. Máy host: `No such host is known` — tên container chỉ có nghĩa **trong** network của Docker; host phải dùng `localhost` + cổng map.

</details>

---

## 4. Bẫy thường gặp & Best Practices (Gotchas)

### A. Chạy database không gắn named volume

- **Vấn đề**: chạy `postgres` không `-v` → dữ liệu nằm trong volume vô danh; xóa container để chạy lại (đổi cấu hình, lên phiên bản) là "mất" database (đã thử).
- **Best Practice**: database luôn `-v <tên>:<thư mục dữ liệu>`. Coi container là đồ dùng một lần, dữ liệu nằm ở volume.

### B. Volume mồ côi tích tụ

- **Vấn đề**: `docker rm` không kèm `-v` để lại volume vô danh — chạy thử nhiều lần là đầy ổ đĩa (đã thử: container lỗi ở bước 2 cũng để lại một volume).
- **Best Practice**: container thử nghiệm dùng `--rm` hoặc `rm -v`; định kỳ `docker volume ls` / `docker system df`, dọn bằng `docker volume prune` (chỉ xóa volume vô danh không ai dùng).

### C. Postgres 18 đổi đường dẫn dữ liệu

- **Vấn đề**: copy lệnh từ hướng dẫn cũ `-v data:/var/lib/postgresql/data` → container 18 không chạy (đã thử). Ngược lại, nâng image 17 → 18 trên volume cũ cũng không tự chuyển dữ liệu.
- **Best Practice**: đọc trang image trên Docker Hub đúng phiên bản; với 18+ gắn `/var/lib/postgresql`. Lên major version phải `pg_upgrade` hoặc dump / restore.

### D. Đổi `POSTGRES_PASSWORD` mà mật khẩu không đổi

- **Vấn đề**: biến `POSTGRES_*` chỉ dùng khi khởi tạo volume rỗng → sửa `-e` trên volume cũ không có tác dụng, app báo sai mật khẩu mà không hiểu vì sao (đã thử).
- **Best Practice**: đổi mật khẩu bằng SQL (`ALTER USER postgres PASSWORD '...'`), hoặc xóa volume để khởi tạo lại khi dữ liệu không quan trọng.

### E. Nhầm `localhost` và tên container

- **Vấn đề**: app trên host dùng `Host=lab31-pg` → `No such host is known`; container A dùng `localhost:5432` để gọi container B → gọi vào chính A; dùng tên ở network mặc định → `could not translate host name` (đã thử).
- **Best Practice**: host → `localhost:<cổng host>`; container → `<tên container>:<cổng trong container>` và cùng **user-defined network**.

### F. Trùng cổng trên máy host

- **Vấn đề**: đã có Postgres cài sẵn trên Windows hoặc container khác giữ cổng 5432 → `Bind for 0.0.0.0:5432 failed: port is already allocated` (đã thử).
- **Best Practice**: map sang cổng khác (`-p 5433:5432`) và sửa `Port` trong connection string; bên trong container vẫn là 5432.

### G. Dùng tag `latest` và để mật khẩu thật trong lệnh

- **Vấn đề**: `postgres` không tag = `latest` → mỗi lần pull có thể lên major mới (vd. 17 → 18, đổi đường dẫn như bẫy C). Mật khẩu viết trong lệnh nằm trong lịch sử shell và `docker inspect`.
- **Best Practice**: luôn ghi tag cụ thể (`18-alpine`). Mật khẩu kiểu `Passw0rd!` chỉ cho máy dev; secret thật học ở #59.

### H. Nối dòng sai shell (gặp khi làm bài)

- **Vấn đề**: copy lệnh xuống dòng bằng backtick `` ` `` (PowerShell) vào Command Prompt → backtick bị hiểu là tên image: `invalid reference format`, dòng sau báo `'-v' is not recognized`. Copy luôn cả dấu nhắc `C:\Users\...>` hoặc dòng kết quả → `is not recognized as an internal or external command`.
- **Best Practice**: viết lệnh một dòng; cần xuống dòng thì PowerShell dùng `` ` ``, cmd dùng `^`, bash dùng `\`. Chỉ copy phần lệnh (từ `docker` trở đi).

---

## 5. Câu hỏi tự vấn kiểm tra (Self-Check Q&A)

**Câu hỏi 1: Image và container khác nhau thế nào? Một image chạy được mấy container? Container khác máy ảo ở đâu?**

- **Trả lời**:
  - Image là **khuôn chỉ đọc** (hệ điều hành rút gọn + phần mềm + cấu hình mặc định), không chạy. Container = image + **lớp ghi riêng** + process đang chạy. Giống class và object: một image tạo được **nhiều** container độc lập.
  - Máy ảo giả lập phần cứng, mỗi VM một hệ điều hành đầy đủ → GB, khởi động theo phút. Container là process được cô lập nhưng **dùng chung kernel** máy → MB, khởi động theo giây. Trên Windows, Docker Desktop chạy một máy Linux nhỏ trong WSL 2 để có kernel Linux.

**Câu hỏi 2: Vì sao database chạy trong container cần named volume? `docker stop` và `docker rm` khác nhau thế nào với dữ liệu?**

- **Trả lời**:
  - Lớp ghi mất khi `rm`; volume vô danh thì container mới không tìm lại được. Named volume nằm ngoài vòng đời container → `run` lại với `-v <cùng tên>:<đường dẫn>` là thấy dữ liệu cũ. Container là đồ dùng một lần, dữ liệu sống ở volume.
  - `stop`: dừng process, lớp ghi và volume còn nguyên, `start` chạy tiếp. `rm`: xóa container + lớp ghi; volume **không** bị xóa (named gắn lại được, vô danh thành mồ côi) — chỉ `rm -v` xóa kèm volume vô danh.

**Câu hỏi 3: Postgres chạy trong container `db`, map `-p 5433:5432`, nằm trong network `app-net`. App trên máy host và một container API trong `app-net` kết nối bằng host / port nào? Vì sao khác nhau?**

- **Trả lời**:
  - App trên host: `Host=localhost;Port=5433` — đi qua "cửa" `-p` mở trên máy host (vế trái); host không hiểu tên `db`.
  - Container API: `Host=db;Port=5432` — cùng network tự tạo có DNS nội bộ, gọi thẳng bằng tên, dùng cổng thật trong container (vế phải); `-p` không liên quan.
  - `-p` là cửa cho máy host, network tự tạo là đường nội bộ giữa các container. Trong container, `localhost` là **chính nó**, không phải máy host.

---

## 6. Các buổi trong mục

- [x] **Buổi 31:** Docker cơ bản: image, container, volume, network *(mục 2.A–F, 3.A, 4.A–H)*
