# Nháp buổi 59: PROJECT — chạy toàn hệ thống bằng docker-compose, biến môi trường và secrets

> Kế hoạch TECH: buổi #59 (⭐ 🔴 Bắt buộc, PROJECT) · Kết quả cần có: **Toàn bộ project chạy được chỉ bằng 1 lệnh**.
>
> Làm **trên repo TicketHub**, nối tiếp `compose.yaml` của #58. "Toàn hệ thống" = Postgres, Redis, **Seq**, **migration**, API; Identity và FakeGateway vẫn chạy trên máy (đã chọn: Identity là project riêng, FakeGateway nằm ở learning-notes) — API trong container **nối ra** hai thứ đó. Mọi kết quả "đã thử" chạy trên bản sao TicketHub, project `lab59`, volume nháp (Docker Compose v5.3.1, 30/11/2026).

---

## 1. Mục tiêu (→ README mục 1)

- Dựng **cả hệ thống** bằng `docker compose up`: thêm Seq, tự chạy **migration** trước API (EF Core migration bundle), máy mới không cần cài `dotnet-ef`.
- Tách **cấu hình** khỏi **secret**: `.env` + `${...}` cho giá trị thay đổi theo máy, cấu hình dùng chung bằng YAML anchor, mật khẩu / connection string bằng **Docker secrets** (file, không phải biến môi trường).
- API trong container **xác thực token** của Identity chạy trên máy: phân biệt **issuer** (ghi trong token) và **địa chỉ lấy metadata** (mạng nhìn thấy).

---

## 2. Bản chất (→ README mục 2.O–U)

### O. Ghi đè phần tử trong mảng cấu hình bằng biến môi trường

`appsettings.json` khai báo Serilog `WriteTo` là **mảng**: `[0]` Console, `[1]` File, `[2]` Seq (`http://localhost:5341`). Biến môi trường dùng **chỉ số** làm một cấp:

```
Serilog__WriteTo__2__Args__serverUrl=http://seq:5341   →   Serilog:WriteTo:2:Args:serverUrl
```

Chỉ ghi đè đúng một giá trị, các phần tử khác giữ nguyên. Cái giá: phụ thuộc **thứ tự** trong mảng — ai chèn sink mới lên trước Seq thì `2` trỏ sang sink khác mà không báo lỗi.

### P. Migration trong container — EF Core migration bundle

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

### Q. `.env` và `${...}` — cấu hình thay đổi theo máy

- File `.env` cạnh `compose.yaml` được compose **tự đọc**; `${API_PORT}` trong `compose.yaml` thay bằng giá trị trong `.env` (hoặc biến môi trường của shell — shell thắng `.env`).
- Giá trị mặc định / bắt buộc: `${API_PORT:-5280}` (không có → 5280), `${DB_PASSWORD:?thiếu DB_PASSWORD}` (không có → dừng, báo lỗi).
- Xem file sau khi thay biến: `docker compose config`.
- `.env` của **compose** (thay biến lúc đọc file) khác `env_file:` của **service** (nạp biến môi trường vào container). TicketHub `.gitignore` đã có `.env` → commit file mẫu `.env.example`.

### R. Cấu hình dùng chung — YAML anchor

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

### S. Biến môi trường không phải chỗ cho secret — Docker secrets

| | Biến môi trường | Docker secret (file) |
|---|---|---|
| Ai đọc được | `docker inspect`, `docker compose config`, mọi process con, log lỗi in env | Chỉ process trong container đọc file `/run/secrets/<tên>` |
| Trong compose | `environment:` (giá trị nằm trong file / lệnh) | `secrets:` trỏ tới file ngoài repo |
| App đọc | Tự động (`IConfiguration`) | Image Postgres: `POSTGRES_PASSWORD_FILE`; ASP.NET Core: `AddKeyPerFile("/run/secrets")` |

- `AddKeyPerFile` (package `Microsoft.Extensions.Configuration.KeyPerFile`): **tên file là key**, nội dung file là value, `__` trong tên file = `:` → file `ConnectionStrings__TicketHub` = `ConnectionStrings:TicketHub`. Thêm **sau** các nguồn mặc định → thắng biến môi trường.
- Compose (không dùng Swarm) gắn secret bằng bind mount file từ máy → secret vẫn là file **thường** trên máy bạn; giá trị là: không nằm trong repo, không lộ qua `inspect`, đổi chỗ lưu (vault, Kubernetes secret) mà app không đổi code.
- `POSTGRES_PASSWORD_FILE` chỉ dùng lúc **khởi tạo** database (volume rỗng) — volume `tickethub-pgdata` đã có thì mật khẩu cũ vẫn giữ (mục 12, bẫy D).

### T. Issuer ≠ địa chỉ lấy metadata — API trong container nối Identity trên máy

JwtBearer kiểm token bằng **metadata** của Identity: tải `/.well-known/openid-configuration` → lấy `issuer` và `jwks_uri` → tải khóa ký → so chữ ký + `iss` trong token.

| | Giá trị | Ai cần |
|---|---|---|
| **Issuer** (`Identity:Authority`) | `https://localhost:7026/` — Identity cấu hình cứng, ghi vào mọi token | Phải **khớp** `iss` trong token |
| **Metadata** (`Identity:MetadataAddress`) | `https://host.docker.internal:7026/.well-known/openid-configuration` | Địa chỉ container **gọi được** |

- Mặc định metadata = `Authority + /.well-known/...` → container gọi `localhost:7026` = chính nó → không tải được.
- Gọi qua `host.docker.internal` (tới được cả dịch vụ chỉ nghe ở `127.0.0.1` trên máy — đã thử): discovery vẫn trả `issuer: https://localhost:7026/` (khớp token), còn `jwks_uri` tự theo địa chỉ đã gọi → `https://host.docker.internal:7026/.well-known/jwks`.
- Còn chứng chỉ: chứng chỉ dev của Identity cấp cho `localhost`, container **không tin** → `certificate verify failed`. Chạy local thì cho phép bỏ qua kiểm chứng chỉ **qua một cờ cấu hình chỉ bật trong compose của máy dev**; Identity thật có chứng chỉ hợp lệ thì không bật.

### U. "Một lệnh" cần gì sẵn trên máy

`docker compose up -d --build` dựng mọi thứ **trong** compose. Bên ngoài còn: volume `tickethub-pgdata` (`external` → máy mới `docker volume create tickethub-pgdata` một lần), các file `secrets/` (không có trong repo — chép từ mẫu), Identity và FakeGateway đang chạy (chỉ cần cho endpoint đăng nhập / thanh toán). Đó là cái giá của việc giữ dữ liệu an toàn (`down -v` không xóa được) và giữ secret ngoài repo.

---

## 3. Thực hành (→ README mục 3.G–H)

### G. Từng bước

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
4. `Program.cs` (TODO bước 5), ngay sau `CreateBuilder`: `builder.Configuration.AddKeyPerFile("/run/secrets", optional: true);` — cài package: `dotnet add src/TicketHub.Api package Microsoft.Extensions.Configuration.KeyPerFile --version 10.0.14`. `optional: true` → chạy `dotnet run` trên Windows (không có thư mục đó) vẫn bình thường.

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

### H. Bản `compose.yaml` hoàn chỉnh (tham khảo sau khi làm)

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

## 4. Bẫy thường gặp (→ README mục 4.S–Y)

### S. Thêm stage vào Dockerfile, quên `target`
Không ghi `target` → Docker build **stage cuối**. Thêm stage `migrate` sau `final` → `api` âm thầm thành image migration (chạy xong thoát 0). → Có nhiều stage cuối cùng thì mọi chỗ build ghi `target`.

### T. Bundle build cho sai hệ điều hành
Image SDK là Debian (glibc), image chạy là Alpine (musl). Bundle không ghi `-r linux-musl-x64` → `sh: ./events: not found` dù `ls` thấy file (thiếu trình nạp của glibc, không phải thiếu file). `--self-contained` chạy được nhưng mỗi bundle mang cả runtime → image 630MB thay vì 352MB.

### U. Bundle cần đủ cấu hình của `Program.cs`
Bundle chạy `Program.cs` để dựng `DbContext` → thiếu `PaymentGateway` / `Identity` thì `Unable to create a 'DbContext'`. Ngược lại, cấu hình **thừa** cũng có thể hỏng (Serilog trong file đơn — Đoán 4). → `migrate` nhận đúng bộ cấu hình chung, không nhận phần riêng của `api`.

### V. Chỉ số mảng trong biến môi trường
`Serilog__WriteTo__2__...` gắn với **vị trí** trong `appsettings.json`. Thêm / bớt sink phía trước → ghi đè nhầm sink, không lỗi. → Ghi chú cạnh mảng trong `appsettings.json`, hoặc đặt cấu hình sink ở dạng object có tên.

### W. Secret trong biến môi trường / trong repo
`environment:` có mật khẩu → lộ qua `docker inspect`, `docker compose config`, log in env; file `.env` / `secrets/` quên `.gitignore` → lộ lên git (lịch sử git giữ mãi). → Secret ở file ngoài repo, `.gitignore` trước khi tạo file, commit file `*.example`.

### X. IDX10204 "Unable to validate issuer" khi chạy container
Nghe như sai issuer nhưng thường là **không tải được metadata** (`localhost`, chứng chỉ, mạng). → Kiểm tra từ trong container: `wget -qO- https://host.docker.internal:7026/.well-known/openid-configuration`.

### Y. Bỏ qua kiểm chứng chỉ ở nơi không phải máy dev
`DangerousAcceptAnyServerCertificateValidator` cho phép bất kỳ ai giả làm Identity → ký token giả vẫn qua. → Chỉ bật bằng cờ cấu hình **chỉ có trong compose của máy dev**; Identity thật (chứng chỉ hợp lệ) không bao giờ bật.

---

## 5. Câu hỏi tự kiểm tra (→ README mục 5, câu 7–9)

**Câu hỏi 7:** Vì sao chạy migration bằng một service `migrate` riêng (bundle) thay vì gọi `Database.Migrate()` trong `Program.cs` của API? Compose làm sao để API chỉ start sau khi migration xong?

**Trả lời:**
- Bundle = file chạy được chứa sẵn migration + code app; chạy là áp dụng migration còn thiếu, chạy lại an toàn.
- Tách riêng thay vì `Database.Migrate()` trong API: (1) scale API nhiều instance thì tất cả cùng migrate một lúc — `migrate` chạy **một lần** trước tất cả; (2) API không cần giữ quyền sửa schema suốt lúc chạy; (3) migration hỏng → `migrate` `Exited (1)`, API không khởi động trên schema dở dang; (4) không cần SDK / source trong image chạy.
- API chờ bằng `depends_on: migrate: condition: service_completed_successfully` — chờ `migrate` **thoát với exit 0** (không dùng `service_healthy` được vì `migrate` thoát, không bao giờ healthy); `migrate` lỗi → API không start (`dependency migrate failed to start`).

> **Nhận xét:** đúng ý bundle và `depends_on` (nhưng chưa nói rõ điều kiện `service_completed_successfully`). Thiếu vế chính của câu hỏi: vì sao tách riêng thay vì `Database.Migrate()`.

**Câu hỏi 8:** Mật khẩu DB nên để ở `environment`, `.env` hay Docker secret? Mỗi cách lộ ở đâu? `AddKeyPerFile` đọc secret thế nào?

**Trả lời:**

| Cách | Lộ ở đâu |
|---|---|
| `environment:` trong `compose.yaml` | Trong file đã commit → **git**; `docker inspect`, `docker compose config` |
| `.env` + `${...}` | Không lên git (`.gitignore`), nhưng vẫn thành **biến môi trường** → `docker inspect`, process con, log lỗi in env |
| Docker secret | Chỉ là file `/run/secrets/<tên>` trong container; `inspect` / `config` chỉ thấy **đường dẫn** |

- Chọn **Docker secret**. Compose không Swarm gắn secret từ file thường trên máy — giá trị là: không lên repo, không lộ qua `inspect`, đổi chỗ lưu (vault, Kubernetes secret) app không đổi code.
- `AddKeyPerFile("/run/secrets", optional: true)`: mỗi file là một key, **tên file = key** (`__` = `:`), **nội dung = value**; thêm sau biến môi trường nên thắng. Có sẵn trong ASP.NET Core, không cần package.

> **Nhận xét:** chọn đúng, giải thích `AddKeyPerFile` đúng. Bỏ qua vế "mỗi cách lộ ở đâu" — cũng là lý do để chọn secret.

**Câu hỏi 9:** API trong container nhận token do Identity trên máy cấp. `Identity:Authority` và `Identity:MetadataAddress` khác nhau thế nào, vì sao cần cả hai? Vì sao lỗi lại là IDX10204?

**Trả lời:**
- `Authority` = issuer Identity cấu hình cứng, ghi vào mọi token → phải **khớp `iss`**. `MetadataAddress` = địa chỉ **container gọi được** để tải discovery + khóa ký (`https://host.docker.internal:7026/.well-known/openid-configuration`).
- Cần cả hai: chỉ `Authority` → metadata mặc định ở `localhost:7026` = chính container → không tải được; đổi `Authority` sang `host.docker.internal` → không khớp `iss = https://localhost:7026/`. Tách **giá trị để so** và **địa chỉ để gọi**. Thêm `AcceptAnyServerCertificate` vì chứng chỉ dev (cấp cho `localhost`, chỉ Windows tin) không hợp lệ từ container — chỉ bật ở máy dev.
- IDX10204: không tải được metadata → JwtBearer không có issuer để so → báo "issuer null". Nghe như sai issuer, gốc rễ là không gọi được Identity (`localhost` / chứng chỉ) → kiểm tra tải metadata từ trong container trước.

> **Nhận xét:** đúng hai định nghĩa. Thiếu "vì sao cần cả hai" (đổi `Authority` thì sai `iss`) và lý do của IDX10204. Đoán 6 lúc làm là "404" sau khi thêm `MetadataAddress` — quên chứng chỉ (vẫn 401, `certificate verify failed`).

---

## 6. Checklist (→ README mục 6)

- [x] **Buổi 59:** ⭐ PROJECT: chạy toàn hệ thống bằng docker-compose, xử lý biến môi trường và secrets
