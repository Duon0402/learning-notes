# Nháp buổi 58: docker-compose — API cùng database và Redis

> Kế hoạch TECH: buổi #58 (⭐ 🔴 Bắt buộc) · Kết quả cần có: **Lệnh docker-compose up dựng đủ 3 service**.
>
> Làm **trên repo TicketHub**: `compose.yaml` ở thư mục gốc, dùng `Dockerfile` của #57. Thay các lệnh `docker run` trong README TicketHub (mục 12) bằng một file. Mọi kết quả "đã thử" chạy trên một bản sao TicketHub với volume nháp (Docker Compose v5.3.1, ngày 30/11/2026) — **không** đụng `tickethub-pgdata` của bạn.

---

## 1. Mục tiêu (→ README mục 1)

- Viết `compose.yaml` dựng **cả hệ thống** (Postgres, Redis, API) bằng một lệnh; hiểu compose tạo gì (network, volume, container) và đặt tên ra sao.
- Gọi nhau bằng **tên service** trong network của compose; dùng lại **volume có sẵn** (`external`) để không mất dữ liệu.
- Phân biệt **"container đang chạy"** và **"app sẵn sàng"**: `depends_on`, `healthcheck`, `restart` và vai trò của **exit code**.

---

## 2. Bản chất (→ README mục 2.H–N)

### H. Docker Compose — khai báo thay vì gõ lệnh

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

### I. Cấu trúc `compose.yaml`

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

### J. Network của compose — gọi nhau bằng tên service

`up` tạo network `tickethub_default` và cho mọi service vào đó. Docker có DNS nội bộ: **tên service** (`db`, `redis`, `api`) phân giải ra IP của container (cùng cơ chế "network tự tạo" ở mục 12.F).

| Ai gọi | Gọi DB bằng | Cổng |
|---|---|---|
| Container `api` (cùng compose) | `db` | **5432** — cổng *trong* container, không cần `ports` |
| `dotnet run` / DBeaver trên máy | `localhost` | 5432 — cổng *host*, phải có `ports: "5432:5432"` |
| Container `api` nếu ghi `localhost` | **chính nó** → không có Postgres → lỗi | — |

`ports` chỉ để **máy host** vào được; service trong cùng compose nói chuyện với nhau không cần.

### K. Volume — compose tự tạo hay dùng cái có sẵn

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

### L. "Container đang chạy" ≠ "app sẵn sàng" — `depends_on` và `healthcheck`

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

### M. `restart` — khởi động lại dựa vào exit code

| Giá trị | Khởi động lại khi |
|---|---|
| `no` (mặc định) | Không bao giờ |
| `on-failure` | Process thoát với exit code **khác 0** |
| `unless-stopped` | Mọi lần thoát, trừ khi bạn chủ động `stop` |
| `always` | Mọi lần thoát |

- Docker chỉ nhìn **exit code**: app "sập" mà trả 0 → `on-failure` coi là tắt bình thường, **không** bật lại. TicketHub đang đúng như vậy (#57 bẫy F: `catch` ghi `Log.Fatal` rồi kết thúc êm).
- Khởi động lại có giãn cách tăng dần (đã thử: 9 lần trong 30 giây đầu).
- Docker (không dùng Swarm / Kubernetes) **không** khởi động lại container `unhealthy` — healthcheck chỉ để *báo* và cho `depends_on` chờ.

### N. Lệnh compose hay dùng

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

---

## 3. Thực hành (→ README mục 3.D–F)

### D. Viết `compose.yaml` cho TicketHub — từng bước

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

### E. Khi DB chết giữa chừng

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

### F. `down` có mất dữ liệu không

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

---

## 4. Bẫy thường gặp (→ README mục 4.K–R)

### K. Quên `external` → database rỗng
Khai báo `pgdata:` trơn → compose tạo `tickethub_pgdata` mới, app chạy trên DB trống (`relation ... does not exist`) — tưởng mất dữ liệu. → Volume có sẵn phải có `name:` + `external: true`.

### L. Hai Postgres trên cùng một volume
Container cũ (`docker run`) và container compose cùng gắn `tickethub-pgdata` → Postgres thứ hai vẫn khởi động (đã thử), hai process cùng ghi một thư mục dữ liệu. → Dừng (hoặc xóa) container cũ trước khi `up`; mỗi volume dữ liệu chỉ một container dùng.

### M. Dùng `localhost` để gọi service khác
`localhost` trong container là chính nó → API treo ~1 phút rồi sập. → Trong compose gọi bằng **tên service** (`db`, `redis`); `localhost` chỉ đúng khi tự hỏi mình (healthcheck).

### N. `depends_on` trơn tưởng là "chờ sẵn sàng"
Chỉ chờ container start; `Up` không có nghĩa app chạy được. → `healthcheck` + `condition: service_healthy`; xem trạng thái thật bằng `ps` (healthy) và `logs`, không chỉ `Up`.

### O. App sập trả exit code 0
`restart: on-failure` không bật lại. → `Environment.ExitCode = 1` trong `catch` (không phải `return 1;` — lỗi CS0161 với top-level statements).

### P. Tưởng Docker tự khởi động lại container `unhealthy`
Docker thường chỉ **báo** unhealthy; tự thay container khi unhealthy là việc của Kubernetes / Swarm. → App nên tự phục hồi kết nối (TicketHub làm được); `restart` chỉ giúp khi process **thoát**.

### Q. `down -v` thói quen
Xóa sạch mọi volume compose tạo, kể cả database. → Dữ liệu cần giữ để ở volume `external`; `down -v` chỉ dùng khi chắc chắn muốn làm lại từ đầu.

### R. YAML: kiểu dữ liệu và thụt lề (gặp khi làm)
- `depends_on: db, redis` là **một chuỗi**, không phải danh sách → `services.api.depends_on must be a array`. Viết `- db` / `- redis` hoặc `[db, redis]`.
- `healthcheck:` thụt 2 dấu cách (ngang `api:`) → YAML hiểu là **service mới** tên `healthcheck` → `services.healthcheck additional properties 'test', ... not allowed`. Thuộc tính của service phải thụt 4, con của nó thụt 6.
- Kiểm tra file trước khi chạy: `docker compose config -q` (không in gì = hợp lệ; chỉ đọc file, không tạo gì).

---

## 5. Câu hỏi tự kiểm tra (→ README mục 5, câu 4–6)

**Câu hỏi 4:** Trong compose, container `api` gọi Postgres bằng địa chỉ nào, còn `dotnet run` trên máy gọi bằng địa chỉ nào? `ports: "5432:5432"` dùng cho ai?

**Trả lời:**
- Container `api` gọi bằng **tên service** `db`, cổng **5432 trong container** — cùng network của compose, DNS của Docker phân giải `db` ra IP container; không cần `ports`.
- `dotnet run` trên máy gọi `localhost:5432` — cổng **trên máy host**, chỉ có khi khai báo `ports: "5432:5432"`.
- `ports` chỉ để **máy host** (dotnet run, DBeaver) vào được container. Không ai trên máy cần vào DB thì bỏ `ports` của `db` → DB không lộ ra ngoài.

> **Nhận xét:** đúng và đủ hai ý chính. Có thể nói thêm: `ports` sinh ra chỉ cho máy host, bỏ đi thì an toàn hơn.

**Câu hỏi 5:** `depends_on`, `healthcheck`, `restart: on-failure` — mỗi cái giải quyết vấn đề gì, và vì sao TicketHub phải sửa `Program.cs` thì `restart: on-failure` mới có tác dụng?

**Trả lời:**
- `depends_on`: thứ tự **start** — `db` start trước `api`. Trơn thì chỉ chờ container start, **không** chờ Postgres nhận kết nối; `Up` ≠ app sẵn sàng.
- `healthcheck`: lệnh Docker chạy định kỳ trong container, exit 0 = khỏe. Dùng để (1) ghép với `condition: service_healthy` → compose **chờ** db / redis khỏe rồi mới start api (dòng `Healthy` sau 6,1 giây); (2) thấy trạng thái thật trong `ps`. Docker **không** khởi động lại container `unhealthy` (thí nghiệm E).
- `restart: on-failure`: khởi động lại khi process **thoát với exit code ≠ 0** — Docker chỉ biết con số đó.
- TicketHub: `catch` ghi `Log.Fatal` rồi để chương trình kết thúc êm → exit **0** → Docker coi là tắt bình thường (`restarts=0`). Thêm `Environment.ExitCode = 1` → `restarts=1`. Không dùng `return 1;` vì top-level statements bắt mọi nhánh trả giá trị (CS0161).
- Chốt: **`depends_on` + `healthcheck` lo thứ tự lúc khởi động; `restart` lo khi process chết; `unhealthy` Docker chỉ báo.**

> **Nhận xét:** từng ý đúng, nhưng thiếu chỗ chúng nối với nhau: `depends_on` trơn không chờ "sẵn sàng", healthcheck mới làm được điều đó qua `condition: service_healthy`; healthcheck không tự khởi động lại; "lỗi" với `restart` nghĩa là exit code ≠ 0.

**Câu hỏi 6:** Làm sao để `compose.yaml` dùng lại dữ liệu Postgres đang có mà không mất? `docker compose down` và `down -v` khác nhau thế nào với volume đó?

**Trả lời:**
- Khai báo volume với `name: tickethub-pgdata` + `external: true` → compose dùng volume có sẵn thay vì tạo `tickethub_pgdata` mới (rỗng).
- `down`: xóa container + network, giữ mọi volume. `down -v`: xóa thêm volume compose **tạo ra**; volume `external` compose không sở hữu nên vẫn giữ (thí nghiệm F: vẫn 6 sự kiện).

> **Nhận xét:** đúng. Đoán 6 lúc làm là "mất" — đúng với volume compose tạo, nhưng quên rằng mình đã khai báo `external`.

---

## 6. Checklist (→ README mục 6)

- [x] **Buổi 58:** ⭐ docker-compose: API cùng database và Redis
