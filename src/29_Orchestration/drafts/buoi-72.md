# Nháp buổi 72: .NET Aspire — một lệnh chạy cả TicketHub khi dev

> Kế hoạch TECH: buổi #72 (⭐ ⚪ Tuỳ chọn, 90′) · Kết quả cần có: **Cả hệ thống chạy bằng 1 AppHost, xem được log / trace trên dashboard**.
>
> Làm trên **TicketHub**: thêm project **`TicketHub.AppHost`** (Aspire 13.6.5 — `Aspire.AppHost.Sdk`, `Aspire.Hosting.PostgreSQL` / `Redis` / `RabbitMQ` / `Seq` 13.6.5, `CommunityToolkit.Aspire.Hosting.MailPit` 13.6.1) mô tả cả hệ thống bằng C#: Postgres, Redis, RabbitMQ, Seq, Mailpit chạy container; TicketHub.Api, Notification, Gateway chạy **process trên máy** (`dotnet run`, debug được). Gateway tìm TicketHub bằng **service discovery** (`Microsoft.Extensions.ServiceDiscovery.Yarp` 10.11.1). Aspire 17 đã ra (03/12/2026) nhưng còn quá mới → dùng 13.6.5, cùng phiên bản image dashboard ở #71. Mọi kết quả "đã thử" chạy trên bản sao TicketHub (cổng 5391–5396), ngày 07/12/2026.

---

## 1. Mục tiêu (→ README mục 1)

- Hiểu Aspire là gì (**điều phối lúc dev**: AppHost + DCP + dashboard) và không phải gì (không thay compose / K8s ở production).
- Viết **AppHost**: khai báo resource (container, database, project), nối bằng `WithReference`, xếp thứ tự bằng `WaitFor`, cấu hình thêm bằng `WithEnvironment`.
- Hiểu Aspire **truyền cấu hình bằng biến môi trường** (`ConnectionStrings__…`, `services__…`, `OTEL_…`) — app không cần biết mình chạy dưới Aspire.
- **Service discovery**: Gateway gọi `http://tickethub-api` thay vì địa chỉ cứng.
- So sánh Aspire với `compose.yaml` đang có.

---

## 2. Bản chất (→ README mục 2)

### A. Aspire là gì

```mermaid
flowchart LR
    AH[TicketHub.AppHost<br/>AppHost.cs — mô tả hệ thống bằng C#] -->|mô hình resource| DCP[DCP<br/>trình điều phối của Aspire]
    DCP -->|docker run| C[Container<br/>Postgres · Redis · RabbitMQ · Seq · Mailpit]
    DCP -->|dotnet run| P[Process trên máy<br/>tickethub-api · notification · gateway]
    P -->|OTLP| D[Dashboard<br/>:17080 — resource, console log, trace, metrics]
    AH --> D
```

- **AppHost**: một project console (`Aspire.AppHost.Sdk`), `AppHost.cs` khai báo *resource* và quan hệ giữa chúng. `dotnet run` AppHost = chạy **cả hệ thống**.
- **DCP** (Developer Control Plane): tiến trình Aspire mang theo, tạo container, chạy project, dựng proxy cổng; AppHost dừng → DCP dọn container.
- **Dashboard**: cùng giao diện Aspire Dashboard ở #71 nhưng biết thêm *resource* (trạng thái, biến môi trường, console log từng process, nút dừng / chạy lại).
- Là công cụ **lúc dev**: thay "mở 5 terminal + `docker compose up db redis` + nhớ thứ tự". Production vẫn là image + compose / Kubernetes (#73, #109); Aspire có lệnh xuất ra compose / manifest nhưng bài này không dùng *(không thử)*.

### B. Resource và mô hình

```csharp
var builder = DistributedApplication.CreateBuilder(args);

var postgres = builder.AddPostgres("postgres").WithDataVolume("tickethub-aspire-pgdata");
var tickethubDb = postgres.AddDatabase("tickethub-db", "tickethub");   // tên resource, tên database thật
var redis = builder.AddRedis("Redis");
var rabbitMq = builder.AddRabbitMQ("RabbitMq").WithManagementPlugin();

builder.AddProject<Projects.TicketHub_Api>("tickethub-api")            // Projects.* sinh ra từ ProjectReference
    .WithReference(tickethubDb, connectionName: "TicketHub")
    .WithReference(redis)
    .WithReference(rabbitMq)
    .WaitFor(tickethubDb);

builder.Build().Run();
```

| API | Làm gì |
|---|---|
| `AddPostgres` / `AddRedis` / `AddRabbitMQ` / `AddSeq` / `AddMailPit` | Container hạ tầng, mật khẩu tự sinh |
| `AddDatabase("tên-resource", "tên-db")` | Database trong Postgres (Aspire tự `CREATE DATABASE`) |
| `AddProject<Projects.X>("tên")` | Chạy project .NET thành **process** trên máy (`dotnet run`) |
| `WithReference(r)` | Đưa **thông tin kết nối** của `r` vào biến môi trường của project |
| `WaitFor(r)` | Chỉ chạy project khi `r` đã **healthy** |
| `WithEnvironment("KEY", giá trị / endpoint)` | Biến môi trường tự đặt — cho config không theo quy ước của Aspire |
| `WithDataVolume("tên")` | Volume có tên → dữ liệu còn sau khi dừng AppHost |

- **Tên resource không phân biệt hoa thường và không được trùng** — database `Notification` + project `notification` → AppHost văng ngay khi khởi động (đã thử).

### C. `WithReference` = biến môi trường

Biến Aspire đặt cho `tickethub-api` (đã thử, mật khẩu che `***`):

```text
ConnectionStrings__TicketHub = Host=localhost;Port=57399;Username=postgres;Password=***;Database=tickethub
ConnectionStrings__Redis     = localhost:57396,password=***
ConnectionStrings__RabbitMq  = amqp://guest:***@localhost:57397
ASPNETCORE_URLS              = http://localhost:23691      ← cổng ngẫu nhiên, Aspire đứng proxy ở 5200
OTEL_EXPORTER_OTLP_ENDPOINT  = http://localhost:5396       ← dashboard của AppHost
OTEL_SERVICE_NAME            = tickethub-api
OTEL_METRIC_EXPORT_INTERVAL  = 1000                        ← metrics mỗi 1 giây (mặc định 60)
OTEL_BSP_SCHEDULE_DELAY      = 1000
OTEL_TRACES_SAMPLER          = always_on
```

- Key `ConnectionStrings__<tên>` → `GetConnectionString("<tên>")`. TicketHub đọc `TicketHub`, `Redis`, `RabbitMq` → đặt tên resource trùng, hoặc `connectionName:` khi tên resource phải khác.
- App **không biết** mình chạy dưới Aspire — vẫn chỉ đọc cấu hình. Biến môi trường đè `appsettings.Development.json` (`localhost:5432`…).
- Config không theo quy ước (Serilog sink Seq, SMTP của Notification) → `WithEnvironment` với **endpoint expression**: `seq.GetEndpoint("http")`, `mailpit.GetEndpoint("smtp").Property(EndpointProperty.Port)` — giá trị chỉ biết lúc chạy.

### D. Cổng và proxy

- Project giữ cổng trong `launchSettings.json` (Api 5200, Gateway 5270, Notification 5300 + 5301 đọc từ `Kestrel:Endpoints` của `appsettings.Development.json`): **DCP** nghe ở cổng đó rồi chuyển vào process chạy ở cổng ngẫu nhiên (`ASPNETCORE_URLS`).
- Container: cổng **ngẫu nhiên** trên máy (`127.0.0.1:57408->5432`) → không đụng `5432` / `6379` / `5672` của compose. Nhưng cổng **project** thì trùng: container `notification` của compose mở 5300 / 5301 → `docker compose stop` trước khi chạy AppHost *(suy luận)*.
- `WithReference(api)` cho Gateway → biến `services__tickethub-api__http__0` (địa chỉ http của TicketHub) → **service discovery** đổi `http://tickethub-api` thành địa chỉ đó.
- Profile: AppHost chạy profile `http` → mỗi project cũng chạy profile cùng tên trong `launchSettings.json` của nó *(theo tài liệu Aspire)*.

### E. Service discovery cho YARP

```csharp
// Gateway/Program.cs
builder.Services.AddServiceDiscovery();
builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"))
    .AddServiceDiscoveryDestinationResolver();   // Address "http://tickethub-api" → địa chỉ thật lúc chạy
```

```csharp
// AppHost
builder.AddProject<Projects.TicketHub_Gateway>("gateway")
    .WithReference(api)
    .WithEnvironment("ReverseProxy__Clusters__tickethub__Destinations__api__Address", "http://tickethub-api")
    .WaitFor(api);
```

So với compose: compose dùng **DNS của network Docker** (`http://api:8080`); Aspire chạy process trên máy nên không có DNS đó → tên được phân giải từ **cấu hình** (`services__…`). Không có biến `services__…` (chạy Gateway đơn lẻ) → resolver giữ địa chỉ như cũ.

### F. Telemetry trên dashboard

- Aspire đặt `OTEL_EXPORTER_OTLP_ENDPOINT` → `AddOtlpExporter()` của #71 **tự** gửi về dashboard của AppHost, không sửa code.
- Tên trên Traces / Metrics là `service.name` do code đặt (`AddService("tickethub-api")`), không phải tên resource → **đặt tên resource trùng tên service** (lần đầu thử với resource `api`: dashboard hiện telemetry dưới tên `tickethub-api`, tách khỏi resource `api`).
- Metrics xuất mỗi **1 giây** (`OTEL_METRIC_EXPORT_INTERVAL=1000`) — dev thấy ngay, khác 60 giây ở #71.
- Log: dashboard có **Console logs** của từng process; log có cấu trúc vẫn vào **Seq** (container Seq của AppHost).

### G. Vòng đời và dữ liệu

| | Khi dừng AppHost |
|---|---|
| Container (Postgres, Redis…) | **Bị xóa** (DCP dọn) |
| Volume có tên (`WithDataVolume("…")`) | **Còn** → chạy lại thấy dữ liệu cũ (đã thử: sự kiện `LAB72 Concert` còn) |
| Redis, RabbitMQ (không volume) | Mất — dev thì chấp nhận được |
| Mật khẩu tự sinh | Lưu trong **user-secrets của AppHost** (`Parameters:postgres-password`…) → lần sau cùng mật khẩu, volume cũ mở được |
| Database mới | **Rỗng** → TicketHub áp migration khi `Database__MigrateOnStartup=true` (đoạn đã thêm sẵn ở `Program.cs`) |

### H. Aspire hay compose?

| | `compose.yaml` (#58–71) | Aspire AppHost |
|---|---|---|
| Ngôn ngữ | YAML | C# (kiểm tra kiểu, IntelliSense) |
| Service .NET chạy | Container (phải build image) | **Process** trên máy → F5, breakpoint, hot reload |
| Nối cấu hình | Tự viết biến + DNS `api:8080` | `WithReference` sinh biến; service discovery |
| Thứ tự | `depends_on: service_healthy` | `WaitFor` |
| Quan sát | Tự thêm Seq / dashboard | Dashboard có sẵn: resource, console log, trace, metrics |
| Production | Gần production (đúng image) | Chỉ lúc dev |

TicketHub giữ cả hai: compose để chạy **đúng image** như production, AppHost để **code và debug** hằng ngày.

---

## 3. Thực hành (→ README mục 3.A)

### A. Đã tạo sẵn

- Project **`src/TicketHub.AppHost`** (đã vào `TicketHub.slnx`): `.csproj` (SDK + package + `ProjectReference` tới Api, Notification, Gateway), `Properties/launchSettings.json` (dashboard **http://localhost:17080**, OTLP 17081, không cần đăng nhập), `AppHost.cs` có `TODO (bước N)`.
- TicketHub `Program.cs`: đoạn **`Database:MigrateOnStartup`** — áp migration ba DbContext khi cờ bật (AppHost bật, compose / `dotnet run` thường không bật).
- Gateway: package `Microsoft.Extensions.ServiceDiscovery.Yarp` 10.11.1; `TODO (bước 4)` ở `Program.cs`.
- Cần chạy sẵn trên máy (như trước): Identity (7026), FakeGateway (5118).

### B. Các bước

**Bước 1 — Đọc mục 2.A–D.** Rồi dừng compose (giữ dữ liệu, chỉ tắt container): `docker compose stop`.

**Bước 2 — Hạ tầng + TicketHub (tự viết).** `AppHost.cs`, `TODO (bước 2)`: Postgres (volume `tickethub-aspire-pgdata`) + database, Redis, RabbitMQ, project `tickethub-api` như mục 2.B, thêm `.WithEnvironment("Database__MigrateOnStartup", "true")` và `WaitFor` cả ba. Chạy:

```powershell
dotnet run --project src/TicketHub.AppHost
# Dashboard: http://localhost:17080 → Resources; tickethub-api → Environment variables
Invoke-RestMethod http://localhost:5200/health/ready
Invoke-RestMethod http://localhost:5200/api/events
```

> **Đoán 1:** TicketHub.Api lấy connection string Postgres từ đâu — `appsettings.Development.json` (`localhost:5432`) hay chỗ khác? `GET /api/events` trả về các sự kiện bạn đã tạo trên compose không?

<details>
<summary>Đã thử (bản sao, cổng 5391)</summary>

- Từ **biến môi trường** Aspire đặt: `ConnectionStrings__TicketHub = Host=localhost;Port=57399;…;Database=tickethub` — cổng ngẫu nhiên, đè `appsettings.Development.json`.
- `/health/ready`: `masstransit-bus`, `events-db`, `booking-db`, `payment-db` đều Healthy; `/api/events` → `totalCount: 0` — **Postgres mới**, database rỗng (migration chạy nhờ cờ), không dính dữ liệu compose.
- Container: `postgres:18.3`, `redis:8.6`, `rabbitmq:4.3` trên cổng `127.0.0.1:57xxx`.
</details>

- **Bạn đoán:** lấy từ config trong Docker; có dữ liệu cũ.
- **Nhận xét:** sai cả hai. Không có config Docker nào ở đây — compose đã `stop`, AppHost không đọc `compose.yaml`. Connection string là **biến môi trường** `ConnectionStrings__TicketHub` do AppHost đặt khi `WithReference(tickethubDb, connectionName: "TicketHub")`, trỏ vào **container Postgres riêng của Aspire** (cổng ngẫu nhiên), đè lên `localhost:5432` của `appsettings.Development.json`. Vì là Postgres mới (volume `tickethub-aspire-pgdata`, không phải `tickethub-pgdata` của compose) → database rỗng, `/api/events` trả `totalCount: 0`; bảng có được là nhờ cờ `MigrateOnStartup`.
- **Code:** Postgres + volume, database `tickethub-db` / `tickethub`, Redis, RabbitMQ, `connectionName: "TicketHub"` — đúng. Thiếu: `.WithEnvironment("Database__MigrateOnStartup", "true")` và `WaitFor(redis)` / `WaitFor(rabbitMq)`.
- **Bạn chạy (Claude kiểm lại):** `/health/ready` Healthy cả 4 check (DB kết nối được) nhưng `/api/events` → **500** `42P01: relation "events.events" does not exist` — database mới chưa có bảng vì thiếu cờ migration (bẫy 4.E, giờ đã thấy thật). Bài học phụ: ready chỉ kiểm **kết nối** (`AddDbContextCheck` = `CanConnect`), không kiểm schema.
- **Sau khi sửa:** thêm cờ migration → `/api/events` **200** `totalCount: 0`. `WaitFor` vẫn chỉ có database (chưa thêm Redis / RabbitMQ — chạy được nhờ hai container lên nhanh).

**Bước 3 — Notification, Seq, Mailpit (tự viết).** `TODO (bước 3)`: `AddSeq("seq")`, `AddMailPit("mailpit")`, database cho Notification (`tickethub_notification`), project `notification` (`WithReference` database với `connectionName: "Notification"` + RabbitMQ, `Smtp__Host` / `Smtp__Port` từ endpoint `smtp` của Mailpit, `WaitFor`). Thêm `Serilog__WriteTo__N__Args__serverUrl` = `seq.GetEndpoint("http")` cho cả hai project (TicketHub `2`, Notification `1`). Ctrl+C AppHost → chạy lại.

> **Đoán 2:** Đặt resource database là `AddDatabase("Notification", …)` cho khỏi phải viết `connectionName` — chạy được không?

<details>
<summary>Đã thử</summary>

**Không** — AppHost văng ngay: `Cannot add resource of type 'ProjectResource' with name 'notification' because resource of type 'PostgresDatabaseResource' with that name already exists. Resource names are case-insensitive.` → đặt `notification-db` + `WithReference(notificationDb, connectionName: "Notification")`.
</details>

- **Bạn đoán:** chạy được.
- **Nhận xét:** sai. Tên resource là **khóa duy nhất trong cả AppHost**, không phân biệt hoa thường và không phân biệt loại resource → database `Notification` và project `notification` trùng nhau → `DistributedApplicationException` ngay lúc `AddProject`, trước khi container nào kịp chạy. Tên resource ≠ tên connection: `connectionName` tách hai thứ đó ra, nên vẫn giữ được key `ConnectionStrings__Notification` mà code đang đọc.
- **Code bước 3 (bạn viết, Claude kiểm):** Seq, Mailpit, `connectionName: "Notification"`, `Smtp__Host` / `Smtp__Port` từ endpoint `smtp`, Seq index 1 của Notification, `WaitFor` cả hai — đúng. Sai / thiếu: (1) database đặt tên `Notification` — đúng lỗi của Đoán 2, AppHost sẽ văng; (2) TicketHub chưa có `Serilog__WriteTo__2__Args__serverUrl` → log vẫn bắn về Seq của compose (`localhost:5341`); (3) TicketHub vẫn chỉ `WaitFor(tickethubDb)`.
- **Claude sửa (theo yêu cầu):** `notification-db`, thêm Seq index 2 và `WaitFor(redis)` / `WaitFor(rabbitMq)` cho TicketHub.

**Bước 4 — Gateway + service discovery (tự viết).** Gateway `Program.cs`, `TODO (bước 4)`: `AddServiceDiscovery()` + `.AddServiceDiscoveryDestinationResolver()` (mục 2.E). `AppHost.cs`: project `gateway` như mục 2.E (+ `Serilog__WriteTo__1__…`). Chạy lại AppHost:

```powershell
Invoke-RestMethod http://localhost:5270/health/ready
Invoke-RestMethod http://localhost:5270/api/events      # qua gateway
```

> **Đoán 3:** Address của cluster là `http://tickethub-api` — không phải tên miền thật, không có DNS. Gateway gửi request tới đâu, nhờ cái gì?

<details>
<summary>Đã thử</summary>

`GET :5392/api/events` qua gateway → **200** (dữ liệu của TicketHub). `WithReference(api)` đặt `services__tickethub-api__http__0` (địa chỉ proxy của TicketHub); `AddServiceDiscoveryDestinationResolver` đọc nó và đổi `http://tickethub-api` thành địa chỉ thật trước khi YARP gửi.
</details>

- **Đáp án (bạn nhờ Claude làm phần còn lại):** gửi tới **địa chỉ thật của TicketHub** (proxy DCP, `http://localhost:5200`). `http://tickethub-api` chỉ là **tên logic**: `AddServiceDiscoveryDestinationResolver` tra nó trong cấu hình `services:tickethub-api:http:0` (biến môi trường do `WithReference(api)` đặt) rồi thay vào destination trước khi YARP gửi. Không có DNS nào — khác compose, nơi `http://api:8080` là tên DNS thật trong mạng Docker. Thiếu resolver → YARP gửi thẳng tới host `tickethub-api` → lỗi phân giải tên → 502.
- **Code (Claude viết):** Gateway `AddServiceDiscovery()` + `.AddServiceDiscoveryDestinationResolver()` sau `LoadFromConfig`; AppHost: project `gateway` với `WithReference(api)`, Address `http://tickethub-api`, Seq index 1, `WaitFor(api)`. Chạy compose thì không có biến `services__*`, Address là URL thật → resolver giữ nguyên, compose không hỏng.

**Bước 5 — Một lần thanh toán.** Đăng ký organizer (`POST /api/dev/organizers/me` — database mới chưa có bạn) → tạo sự kiện → loại vé → mở bán → giữ vé → thanh toán, **qua gateway 5270** (`TicketHub.Api.http`, `@host` đổi sang `http://localhost:5270`). Xem dashboard: **Traces**, **Metrics**, **Console logs**; Mailpit / Seq: dashboard → Resources → link endpoint.

> **Đoán 4:** Trace thanh toán trên dashboard AppHost có đủ 3 service không (bạn **không** sửa gì ở OpenTelemetry)? Metrics hiện sau bao lâu — 60 giây như #71?

<details>
<summary>Đã thử</summary>

- Một trace **18 span**: `gateway` → `tickethub-api` → `notification` — `AddOtlpExporter()` đọc `OTEL_EXPORTER_OTLP_ENDPOINT` do Aspire đặt.
- Metrics có gần như ngay: `OTEL_METRIC_EXPORT_INTERVAL=1000` (1 giây).
- Mailpit: 1 email `TicketHub — xác nhận đơn …`; Seq của AppHost: log của `TicketHub`, `Gateway`, `Notification`.
</details>

- **Đáp án:** **đủ 3 service** mà không sửa dòng OpenTelemetry nào: code đã có `AddOtlpExporter()` từ #71, exporter đọc `OTEL_EXPORTER_OTLP_ENDPOINT` do Aspire đặt → gửi về dashboard AppHost thay cho Aspire Dashboard của compose. Metrics **không** chờ 60 giây: Aspire đặt `OTEL_METRIC_EXPORT_INTERVAL=1000` → 1 giây, chỉ cho dev (production để mặc định 60 giây, đỡ tải).

**Bước 6 — Dừng và chạy lại.** Ctrl+C AppHost → `docker ps` → chạy lại → `GET :5270/api/events`.

> **Đoán 5:** Sau Ctrl+C, các container còn không? Chạy lại thì sự kiện vừa tạo còn không — vì sao?

<details>
<summary>Đã thử</summary>

- Container **bị xóa** hết (DCP dọn). Volume `lab72-pgdata` (bản thử) còn.
- Chạy lại: sự kiện `LAB72 Concert` **còn** — volume có tên + mật khẩu Postgres lưu trong user-secrets của AppHost (`Parameters:postgres-password`), nên container mới mở được dữ liệu cũ. Redis / RabbitMQ không có volume → trống.
</details>

- **Đáp án:** container **mất hết** — chúng là "tài nguyên tạm" của phiên AppHost, DCP xóa khi AppHost dừng (khác compose: `stop` giữ container). Sự kiện **còn**, vì Postgres có volume **có tên** `tickethub-aspire-pgdata`, và mật khẩu Postgres được sinh một lần rồi lưu trong user-secrets của AppHost → container mới dùng lại đúng volume và mở được. Redis, RabbitMQ không có volume nên trống — chấp nhận được với cache và queue khi dev.
- **Trên máy bạn:** Claude build `TicketHub.slnx` **0 lỗi**; chưa chạy lại AppHost của bạn (PID đang chạy là của bạn, bản bước 2). Các con số ở bước 4–6 đo trên bản sao (`th72`, cổng 539x). Khi chạy lại: Ctrl+C → `dotnet run --project src/TicketHub.AppHost` → thử bước 5 qua 5270.

**Kết quả buổi:** `dotnet run --project src/TicketHub.AppHost` chạy cả TicketHub (5 container + 3 process); dashboard 17080 thấy trạng thái, console log, trace xuyên 3 service, metrics.

---

## 4. Bẫy thường gặp (→ README mục 4)

### A. Trùng tên resource
Tên không phân biệt hoa thường, dùng chung cho mọi loại resource → `Notification` (database) và `notification` (project) văng lúc khởi động. Đặt `…-db` + `connectionName`.

### B. Tên connection không khớp code
`WithReference(db)` đặt `ConnectionStrings__<tên resource>`; code đọc `GetConnectionString("TicketHub")` → tên khác thì app báo thiếu connection string (hoặc lặng lẽ dùng `appsettings.Development.json` → nối nhầm Postgres của compose) *(suy luận)*.

### C. Compose còn chạy
Cổng **project** (5300 / 5301 của Notification) trùng cổng compose mở → resource không lên *(suy luận)*. `docker compose stop` trước.

### D. Tên resource khác `service.name`
Telemetry hiện dưới tên do code đặt (`AddService`), resource hiện theo tên trong AppHost → hai tên khác nhau là hai mục rời trên dashboard. Đặt trùng.

### E. Database mới rỗng
Postgres của AppHost không có bảng → cần migration lúc khởi động (cờ `Database__MigrateOnStartup`) hoặc chạy `dotnet ef database update` vào cổng của container.

### F. Quên `WaitFor`
Project chạy trước khi Postgres / RabbitMQ sẵn sàng → lỗi kết nối lúc khởi động (migration, MassTransit) *(suy luận)*. `WaitFor` = `depends_on: service_healthy` của compose.

### G. Cảnh báo `ASPIRE010`
Aspire 13.6 cảnh báo `AspireUseCliBundle=false` (chưa dùng Aspire CLI) — vô hại khi chạy bằng `dotnet run`; TicketHub tắt bằng `NoWarn`.

---

## 5. Câu hỏi tự kiểm tra (→ README mục 5, câu 1–3)

**Câu hỏi 1:** Aspire gồm những phần nào (AppHost, DCP, dashboard), mỗi phần làm gì? Aspire có thay compose / Kubernetes ở production không?

- **Đáp án:** **AppHost** — project C# mô tả hệ thống bằng code (resource, quan hệ, biến môi trường); **DCP** (Developer Control Plane) — tiến trình chạy thật mô hình đó: tạo container, chạy project, đặt proxy cổng, dọn khi dừng; **dashboard** — trang web xem trạng thái resource, console log, trace / metrics / log nhận qua OTLP. Aspire là công cụ **khi dev**: không chạy production. Muốn deploy thì Aspire có thể **xuất** mô hình ra compose / Kubernetes / Azure, nhưng chạy production vẫn là những thứ đó.

**Câu hỏi 2:** `WithReference`, `WaitFor`, `WithEnvironment` khác nhau thế nào? Vì sao TicketHub không phải sửa code đọc cấu hình để chạy dưới Aspire?

- **Đáp án:** `WithReference(x)` — **nối** project với resource `x`: đặt biến môi trường để tìm được nó (`ConnectionStrings__*` cho database / Redis / RabbitMQ, `services__*` cho project), và vẽ quan hệ trên dashboard. `WaitFor(x)` — **thứ tự khởi động**: chưa chạy project cho tới khi `x` healthy (như `depends_on: service_healthy`). `WithEnvironment(k, v)` — đặt **một biến bất kỳ**, giá trị có thể là chuỗi cố định hoặc biểu thức endpoint (cổng Mailpit, URL Seq) chỉ biết lúc chạy. Không phải sửa code vì cấu hình .NET đã đọc **biến môi trường đè appsettings** (`__` = `:`) — Aspire chỉ đặt đúng các key code đang đọc (nhờ `connectionName`, chỉ số `WriteTo`). Hai chỗ duy nhất phải thêm code là migration lúc khởi động (database mới) và resolver cho YARP.

**Câu hỏi 3:** Service discovery của Aspire khác cách compose tìm service (`http://api:8080`) thế nào? Khi nào dùng Aspire, khi nào dùng compose?

- **Đáp án:** compose: các container chung một mạng Docker, **DNS của Docker** biến `api` thành IP container, cổng cố định trong mạng. Aspire: project chạy trên máy (không có mạng Docker), cổng ngẫu nhiên → AppHost ghi địa chỉ vào **cấu hình** (`services__tickethub-api__http__0`), thư viện service discovery tra tên logic `http://tickethub-api` trong cấu hình đó → địa chỉ thật. Tức là tra **cấu hình**, không phải DNS. Dùng **Aspire** khi dev hằng ngày: F5 / debug được từng service, một lệnh chạy cả hệ, dashboard có sẵn trace. Dùng **compose** khi cần chạy giống môi trường thật trong container (image đã build, mạng Docker, CI, máy không có .NET SDK) hoặc chia sẻ cho người không dùng .NET.

---

## 6. Checklist (→ README mục 6)

- [x] **Buổi 72:** ⭐ .NET Aspire: chạy và quan sát hệ nhiều service khi dev (AppHost, dashboard, service discovery)
