# Mục 29: Microservices — Nền tảng chạy

> Roadmap: [roadmap.sh/aspnet-core](https://roadmap.sh/aspnet-core) → Microservices · Orchestration · Kế hoạch TECH: buổi #72, #73, #109
>
> **Trạng thái:** xong (buổi 72, 73, 109).
>
> Buổi 72 làm trên **TicketHub** (repo [TicketHub](https://github.com/Duon0402/TicketHub)): thêm project **`TicketHub.AppHost`** (Aspire 13.6.5 — `Aspire.AppHost.Sdk`, `Aspire.Hosting.PostgreSQL` / `Redis` / `RabbitMQ` / `Seq` 13.6.5, `CommunityToolkit.Aspire.Hosting.MailPit` 13.6.1) mô tả cả hệ thống bằng C#: Postgres, Redis, RabbitMQ, Seq, Mailpit chạy container; TicketHub.Api, Notification, Gateway chạy **process trên máy** (`dotnet run`, debug được). Gateway tìm TicketHub bằng **service discovery** (`Microsoft.Extensions.ServiceDiscovery.Yarp` 10.11.1). Aspire 17 đã ra (03/12/2026) nhưng còn quá mới → dùng 13.6.5, cùng phiên bản image dashboard ở #71. Kết quả "đã thử" của buổi 72 chạy trên bản sao TicketHub (cổng 5391–5396), 07/12/2026.
>
> Buổi 73 làm trên lab [KubeLab](KubeLab/) — hai service nhỏ **Quotes** (trả câu trích dẫn + tên pod) và **Web** (gọi Quotes qua HTTP), chạy trên cluster **kind** trong Docker Desktop. Công cụ: `kubectl` 1.36 (đi kèm Docker Desktop), `kind` 0.33 (cài qua winget — **mở terminal mới** để có lệnh `kind`).
>
> Buổi 109 (PROJECT) đưa TicketHub lên Kubernetes: thư mục mới `k8s/` trong repo TicketHub, dùng lại cluster **`kind-kubelab`** của buổi 73 (namespace riêng `tickethub`).
>
> Tra nhanh: [CHEATSHEET.md](CHEATSHEET.md) · Lab: [KubeLab](KubeLab/)

---

## 1. Mục tiêu bài học (Why & What)

- **Vấn đề giải quyết**:
  - *(Buổi 72)* Hiểu Aspire là gì (**điều phối lúc dev**: AppHost + DCP + dashboard) và không phải gì (không thay compose / K8s ở production).
  - *(Buổi 72)* Viết **AppHost**: khai báo resource (container, database, project), nối bằng `WithReference`, xếp thứ tự bằng `WaitFor`, cấu hình thêm bằng `WithEnvironment`.
  - *(Buổi 72)* Hiểu Aspire **truyền cấu hình bằng biến môi trường** (`ConnectionStrings__…`, `services__…`, `OTEL_…`) — app không cần biết mình chạy dưới Aspire.
  - *(Buổi 72)* **Service discovery**: Gateway gọi `http://tickethub-api` thay vì địa chỉ cứng. So sánh Aspire với `compose.yaml` đang có.
  - *(Buổi 73)* Hiểu Kubernetes giải quyết gì mà compose không làm được: **trạng thái mong muốn** + vòng lặp tự sửa.
  - *(Buổi 73)* Biết các thành phần của cluster (control plane, node) ở mức đủ để đọc lỗi.
  - *(Buổi 73)* Viết manifest YAML cho **Pod**, **Deployment**, **Service**, **ConfigMap**, **Secret**; áp bằng `kubectl apply`.
  - *(Buổi 73)* Thấy tận mắt: pod chết → Deployment tạo lại; Service cho một tên cố định và chia tải; đổi ConfigMap không tự vào pod đang chạy; liveness khác readiness.
  - *(Buổi 109)* Chuyển cả hệ compose của TicketHub (Postgres, Redis, RabbitMQ, Mailpit, migration, Api, Notification, Gateway) sang manifest Kubernetes.
  - *(Buổi 109)* Biết thêm ba object: **StatefulSet + PersistentVolumeClaim** (database giữ dữ liệu), **Job** (việc chạy một lần), **Secret tạo từ file**.
  - *(Buổi 109)* Scale Api lên nhiều bản sao và thấy những gì **không** tự nhiên chạy đều: chia tải qua gateway, dữ liệu khi database bị xóa pod.

- **Vị trí trong lộ trình**:
  - Dựa trên mục 24 (#57–59: Dockerfile, compose, secrets dạng file, `host.docker.internal`), mục 26 (#66–67: gateway YARP, resilience, health check chủ động của gateway), mục 28 (#71: OpenTelemetry, Aspire Dashboard, `/health/live` và `/health/ready`).
  - Buổi 72 dùng lại OpenTelemetry của #71 không sửa code; buổi 73 dùng `/health/live` / `/health/ready` làm liveness / readiness probe; buổi 109 ghép cả hai vào TicketHub thật.

---

## 2. Bản chất kỹ thuật & Cơ chế bên dưới (Under the Hood)

### A. Aspire là gì (buổi 72)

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

### B. Resource và mô hình (buổi 72)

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

### C. `WithReference` = biến môi trường (buổi 72)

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

### D. Cổng và proxy (buổi 72)

- Project giữ cổng trong `launchSettings.json` (Api 5200, Gateway 5270, Notification 5300 + 5301 đọc từ `Kestrel:Endpoints` của `appsettings.Development.json`): **DCP** nghe ở cổng đó rồi chuyển vào process chạy ở cổng ngẫu nhiên (`ASPNETCORE_URLS`).
- Container: cổng **ngẫu nhiên** trên máy (`127.0.0.1:57408->5432`) → không đụng `5432` / `6379` / `5672` của compose. Nhưng cổng **project** thì trùng: container `notification` của compose mở 5300 / 5301 → `docker compose stop` trước khi chạy AppHost *(suy luận)*.
- `WithReference(api)` cho Gateway → biến `services__tickethub-api__http__0` (địa chỉ http của TicketHub) → **service discovery** đổi `http://tickethub-api` thành địa chỉ đó.
- Profile: AppHost chạy profile `http` → mỗi project cũng chạy profile cùng tên trong `launchSettings.json` của nó *(theo tài liệu Aspire)*.

### E. Service discovery cho YARP (buổi 72)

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

### F. Telemetry trên dashboard (buổi 72)

- Aspire đặt `OTEL_EXPORTER_OTLP_ENDPOINT` → `AddOtlpExporter()` của #71 **tự** gửi về dashboard của AppHost, không sửa code.
- Tên trên Traces / Metrics là `service.name` do code đặt (`AddService("tickethub-api")`), không phải tên resource → **đặt tên resource trùng tên service** (lần đầu thử với resource `api`: dashboard hiện telemetry dưới tên `tickethub-api`, tách khỏi resource `api`).
- Metrics xuất mỗi **1 giây** (`OTEL_METRIC_EXPORT_INTERVAL=1000`) — dev thấy ngay, khác 60 giây ở #71.
- Log: dashboard có **Console logs** của từng process; log có cấu trúc vẫn vào **Seq** (container Seq của AppHost).

### G. Vòng đời và dữ liệu (buổi 72)

| | Khi dừng AppHost |
|---|---|
| Container (Postgres, Redis…) | **Bị xóa** (DCP dọn) |
| Volume có tên (`WithDataVolume("…")`) | **Còn** → chạy lại thấy dữ liệu cũ (đã thử: sự kiện `LAB72 Concert` còn) |
| Redis, RabbitMQ (không volume) | Mất — dev thì chấp nhận được |
| Mật khẩu tự sinh | Lưu trong **user-secrets của AppHost** (`Parameters:postgres-password`…) → lần sau cùng mật khẩu, volume cũ mở được |
| Database mới | **Rỗng** → TicketHub áp migration khi `Database__MigrateOnStartup=true` (đoạn đã thêm sẵn ở `Program.cs`) |

### H. Aspire hay compose? (buổi 72)

| | `compose.yaml` (#58–71) | Aspire AppHost |
|---|---|---|
| Ngôn ngữ | YAML | C# (kiểm tra kiểu, IntelliSense) |
| Service .NET chạy | Container (phải build image) | **Process** trên máy → F5, breakpoint, hot reload |
| Nối cấu hình | Tự viết biến + DNS `api:8080` | `WithReference` sinh biến; service discovery |
| Thứ tự | `depends_on: service_healthy` | `WaitFor` |
| Quan sát | Tự thêm Seq / dashboard | Dashboard có sẵn: resource, console log, trace, metrics |
| Production | Gần production (đúng image) | Chỉ lúc dev |

TicketHub giữ cả hai: compose để chạy **đúng image** như production, AppHost để **code và debug** hằng ngày.

### I. Vì sao cần Kubernetes (buổi 73)

Compose (#58) chạy container trên **một máy** theo file YAML: lệnh `up` tạo container rồi thôi. Máy chết → hết; muốn 3 bản sao trên 3 máy, thay phiên bản không gián đoạn, tự thay container hỏng → compose không làm.

Kubernetes làm việc theo kiểu **khai báo (declarative)**:

- Bạn ghi **trạng thái mong muốn** (desired state): "có 3 pod Quotes chạy image v1".
- Kubernetes lưu nó, rồi các **controller** chạy **vòng lặp đối chiếu** (reconcile loop) mãi mãi: so trạng thái thật với mong muốn → lệch thì sửa (thiếu pod → tạo, thừa → xóa, image khác → thay dần).

Nên bạn không ra lệnh "khởi động lại pod X"; bạn sửa mong muốn, hoặc xóa pod rồi để controller tự bù.

### J. Cluster gồm gì (buổi 73)

```mermaid
flowchart LR
    U[kubectl] -->|HTTPS, YAML| API
    subgraph CP[Control plane]
        API[API server] --- ETCD[(etcd)]
        SCH[Scheduler] --> API
        CM[Controller manager] --> API
    end
    subgraph N[Node]
        KL[kubelet] --> CR[containerd]
        KP[kube-proxy]
        CR --> P1[Pod]
        CR --> P2[Pod]
    end
    API <--> KL
```

| Thành phần | Việc |
|---|---|
| **API server** | Cửa vào duy nhất: `kubectl` và mọi thành phần khác đều nói chuyện qua nó |
| **etcd** | Kho key-value lưu toàn bộ object (trạng thái mong muốn + trạng thái thật) |
| **Scheduler** | Chọn node cho pod mới |
| **Controller manager** | Chạy các controller (Deployment, ReplicaSet, …) — vòng lặp đối chiếu |
| **kubelet** (mỗi node) | Nhận "pod này chạy ở node bạn" → bảo container runtime chạy, chạy probe, báo trạng thái |
| **kube-proxy** (mỗi node) | Dựng luật mạng để IP của Service chuyển tới các pod |

**kind** (Kubernetes IN Docker): mỗi **node** là một **container Docker** (`kubelab-control-plane`), bên trong có containerd chạy pod. Cluster một node: control plane kiêm luôn node chạy pod.

### K. Object và manifest (buổi 73)

Mọi thứ trong Kubernetes là **object**, viết bằng YAML với 4 phần:

```yaml
apiVersion: apps/v1      # nhóm API + phiên bản (Pod / Service / ConfigMap: v1; Deployment: apps/v1)
kind: Deployment         # loại object
metadata:                # tên, namespace, labels
  name: quotes
  namespace: kubelab
spec:                    # trạng thái MONG MUỐN (bạn viết)
  ...
# status:                # trạng thái THẬT (Kubernetes ghi, bạn chỉ đọc)
```

- `kubectl apply -f file.yaml` — gửi mong muốn lên; chạy lại nhiều lần vẫn an toàn (chỉ áp phần khác).
- **Namespace** — chia cluster thành các ngăn tên riêng (`kubelab`); xóa namespace là xóa hết bên trong.
- **Label** — cặp key/value gắn lên object (`app: quotes`). **Selector** — chọn object theo label. Deployment và Service tìm pod của mình **bằng label**, không bằng tên.

### L. Pod (buổi 73)

**Pod** = đơn vị nhỏ nhất Kubernetes chạy: một (hoặc vài) container **chung một IP**, chung vòng đời.

- Mỗi pod có IP riêng trong **mạng pod** (`10.244.x.x`) — chỉ đi được từ trong cluster, **không** gọi được từ Windows.
- Process trong container chết → **kubelet khởi động lại container** trong chính pod đó (`restartPolicy: Always`, cột `RESTARTS` tăng; tên, IP giữ nguyên).
- **Pod bị xóa** (hoặc node chết) → pod đơn lẻ **mất hẳn**, không ai tạo lại. Pod là thứ dùng một lần → không ai tạo pod trực tiếp ngoài lúc học.

### M. Deployment → ReplicaSet → Pod (buổi 73)

```mermaid
flowchart LR
    D[Deployment quotes<br/>replicas: 3, template] --> RS1[ReplicaSet quotes-66cdfc7cc4<br/>template cũ: 0 pod]
    D --> RS2[ReplicaSet quotes-6b94d49fcf<br/>template mới: 3 pod]
    RS2 --> P1[Pod quotes-6b94d49fcf-kcdvf]
    RS2 --> P2[Pod ...-nh6r2]
    RS2 --> P3[Pod ...-xxxxx]
```

- **ReplicaSet**: giữ đúng **N pod** khớp selector — thiếu thì tạo theo `template`, thừa thì xóa.
- **Deployment**: quản lý ReplicaSet. Đổi `template` (image, env, probe…) → tạo **ReplicaSet mới**, tăng dần pod mới và giảm dần pod cũ (**rolling update**), ReplicaSet cũ giữ lại (0 pod) để `kubectl rollout undo`.
- Tên pod = `<deployment>-<hash của template>-<ngẫu nhiên>`. Pod tạo lại là **pod mới**: tên mới, IP mới.
- `selector.matchLabels` **phải khớp** `template.metadata.labels` — không khớp thì API server từ chối.

### N. Service (buổi 73)

IP pod đổi mỗi lần pod được tạo lại, và có nhiều pod → client cần **một địa chỉ cố định**. Đó là **Service**:

- Service chọn pod bằng **selector** (`app: quotes`), có một **ClusterIP** cố định (`10.96.x.x`) và một **tên DNS**: `quotes` (cùng namespace) / `quotes.kubelab.svc.cluster.local` (đầy đủ).
- Danh sách pod đứng sau Service nằm trong **EndpointSlice**; chỉ pod **Ready** mới được nhận traffic.
- `port` = cổng của Service (client gọi `http://quotes:80`), `targetPort` = cổng container (8080).
- **kube-proxy** chia tải **theo kết nối TCP**, không theo request: client giữ kết nối keep-alive (như `HttpClient`) thì mọi request trên kết nối đó vào cùng một pod.
- Loại Service: **ClusterIP** (mặc định, chỉ trong cluster) · **NodePort** (mở cổng trên mọi node) · **LoadBalancer** (xin IP ngoài từ cloud). Học máy local: `kubectl port-forward`.
- Giống compose: tên service = host (`http://api:8080`, #58). Khác: phía sau là nhiều pod, có chia tải, pod hỏng bị loại ra.

### O. ConfigMap và Secret (buổi 73)

Tách cấu hình khỏi image (như `environment:` / `.env` của compose):

- **ConfigMap**: cặp key/value thường. **Secret**: cặp key/value nhạy cảm (mật khẩu, khóa API).
- Đưa vào pod bằng biến môi trường (`env` / `envFrom`) hoặc gắn thành file (volume).
- Key `Quotes__Greeting` → biến môi trường → .NET đọc `Quotes:Greeting` (giống #20, #72).
- Secret chỉ là **base64** — mã hóa để chở dữ liệu nhị phân, **không phải mật mã**: ai đọc được Secret thì giải được. Bảo vệ thật bằng phân quyền (RBAC), mã hóa etcd, hoặc kho ngoài (Vault, Key Vault).
- Biến môi trường được đọc **lúc container khởi động** → sửa ConfigMap / Secret không vào pod đang chạy; phải tạo lại pod: `kubectl rollout restart deployment/quotes`.

### P. Probe: liveness và readiness (buổi 73)

kubelet gọi định kỳ endpoint health của container (#71: `/health/live`, `/health/ready`):

| Probe | Hỏi | Lỗi thì |
|---|---|---|
| **livenessProbe** | "Process còn sống không, hay treo cứng?" | **Khởi động lại container** |
| **readinessProbe** | "Nhận traffic được chưa?" | **Bỏ pod khỏi Service** (pod vẫn chạy, không restart); khỏi thì vào lại |
| startupProbe | "Khởi động xong chưa?" (app khởi động chậm) | Chưa xong thì tạm hoãn hai probe trên |

Vì vậy ở #71: live **không** kiểm DB (DB chết mà restart app cũng vô ích), ready **có** kiểm DB (DB chết → ngừng nhận request).

### Q. Compose hay Kubernetes (buổi 73)

| | Compose | Kubernetes |
|---|---|---|
| Chạy ở | Một máy | Cluster nhiều máy |
| Kiểu | Chạy lệnh `up` một lần | Mong muốn + controller sửa liên tục |
| Container hỏng | `restart:` trên chính máy đó | Tạo lại pod, kể cả sang node khác |
| Nhiều bản sao + chia tải | Hạn chế | Deployment `replicas` + Service |
| Đổi phiên bản | Dừng rồi chạy lại | Rolling update, `rollout undo` |
| Hợp với | Dev, demo, hệ nhỏ một máy | Production nhiều service, cần scale / tự hồi phục |

### R. Compose → Kubernetes: đổi gì (buổi 109)

| Compose | Kubernetes |
|---|---|
| `services.db` + volume `pgdata` | **StatefulSet** `db` + **PVC** `pgdata-db-0` + Service `db` |
| `services.redis` / `rabbitmq` / `mailpit` | Deployment + Service (tên Service = host, như compose) |
| `x-app-env` | **ConfigMap** `tickethub-config` |
| `secrets:` (file trong `secrets/`) | **Secret** `tickethub-secrets` tạo **từ chính các file đó** |
| `migrate` + `depends_on: service_completed_successfully` | **Job** `migrate` (không có `depends_on` — xem mục 2.U) |
| `healthcheck:` | `readinessProbe` / `livenessProbe` (endpoint #71) |
| `ports: "5280:8080"` | Service `gateway` (ClusterIP) + `kubectl port-forward` (máy local) |
| `host.docker.internal` | Vẫn dùng được: pod → node kind (container Docker) → Docker Desktop → máy Windows |

### S. StatefulSet và PersistentVolumeClaim (buổi 109)

Deployment coi pod là **giống hệt nhau, thay được**: tên ngẫu nhiên, không có ổ đĩa riêng. Database thì khác: cần **tên ổn định** và **ổ đĩa đi theo nó**.

- **PersistentVolumeClaim (PVC)** — "xin một ổ đĩa 1Gi". Cluster cấp một **PersistentVolume (PV)** qua **StorageClass** (kind có sẵn `standard`, ghi vào thư mục trong container node).
- **StatefulSet** — như Deployment nhưng: pod tên **cố định theo số thứ tự** (`db-0`, `db-1`…), mỗi pod một PVC riêng tạo từ `volumeClaimTemplates` (`pgdata-db-0`). Pod `db-0` bị xóa → pod mới **vẫn tên `db-0`** và gắn lại **đúng PVC cũ** → dữ liệu còn.
- Xóa StatefulSet **không** xóa PVC (dữ liệu an toàn); muốn mất dữ liệu phải xóa PVC.
- Production: database thường **không** chạy trong cluster tự quản mà dùng dịch vụ quản lý (Azure Database for PostgreSQL, RDS…) hoặc operator chuyên dụng. Ở đây là để học.

### T. Job (buổi 109)

**Job** chạy pod **tới khi thành công** rồi dừng (khác Deployment: chạy mãi).

- `restartPolicy: Never` → lỗi thì Job tạo **pod mới** cho lần thử sau; `OnFailure` → chạy lại container trong pod cũ.
- `backoffLimit: 4` → tối đa 4 lần thử lại (chờ tăng dần 10s, 20s, 40s…), hết thì Job `Failed`.
- Chạy lại Job: xóa rồi tạo lại (`spec.template` của Job không sửa được sau khi tạo).

### U. Không có `depends_on` (buổi 109)

Kubernetes không có "chờ service kia healthy rồi mới chạy". Cách làm:

1. App **tự chịu được** phụ thuộc chưa sẵn sàng: lỗi lúc khởi động → container chết → kubelet chạy lại (backoff); hoặc readiness `503` tới khi phụ thuộc lên.
2. Thứ tự do **người chạy** (ở đây: chờ `db` Ready → chạy Job → chờ Job xong → Api), hoặc `initContainers` chờ trước khi container chính chạy.

### V. Secret từ file (buổi 109)

```powershell
kubectl -n tickethub create secret generic tickethub-secrets `
  --from-file=ConnectionStrings__TicketHub=secrets/tickethub_connection.txt `
  --from-file=ConnectionStrings__Notification=secrets/notification_connection.txt `
  --from-file=POSTGRES_PASSWORD=secrets/postgres_password.txt
```

`key=đường dẫn file` → nội dung file thành giá trị. **Không** ghi file YAML Secret có mật khẩu vào Git — tạo bằng lệnh từ file ngoài repo (như compose #59). Lưu ý file có dấu xuống dòng ở cuối → giá trị cũng có (mật khẩu sai). File của TicketHub không có.

### W. Scale: cần gì để chạy nhiều bản sao (buổi 109)

`kubectl scale deployment/api --replicas=3` dễ; chạy **đúng** khi nhiều bản sao thì app phải **stateless** — trạng thái nằm ngoài process:

| Trạng thái | TicketHub để ở đâu | Nhiều bản sao |
|---|---|---|
| Dữ liệu | Postgres | ✓ |
| Cache | Redis (`IDistributedCache`, #32) | ✓ — cùng một cache |
| SignalR | Redis backplane (`AddStackExchangeRedis`) | ✓ — client nối pod A vẫn nhận tin pod B phát |
| Job nền | Hangfire lưu trong Postgres | ✓ — mỗi job một server nhận |
| Outbox | MassTransit EF Outbox (khóa trong DB) | ✓ |
| Rate limit ở gateway | **bộ nhớ** của từng gateway | ✗ — 2 gateway → giới hạn thành 2 lần *(suy luận)* |

### X. Chia tải và HPA (buổi 109)

- Service chia **theo kết nối** (mục 2.N). YARP giữ kết nối keep-alive tới `http://api:8080` → gọi tuần tự thì một pod nhận hết; gọi song song thì YARP mở thêm kết nối → chia được một phần.
- **HorizontalPodAutoscaler (HPA)**: tự đổi `replicas` theo CPU / bộ nhớ (đọc từ **metrics-server**) — ví dụ giữ CPU trung bình 50%, từ 1 tới 5 pod. Pod phải khai `resources.requests.cpu` thì HPA mới tính được %. *(lý thuyết — tự scale theo tải chưa thử trên máy này; phần HPA khi thiếu metrics-server đã thử ở mục 3.F bước 7)*

---

## 3. Code & Kịch Bản Thực Hành (Code & Verify)

### A. Đã tạo sẵn (buổi 72)

- Project **`src/TicketHub.AppHost`** (đã vào `TicketHub.slnx`): `.csproj` (SDK + package + `ProjectReference` tới Api, Notification, Gateway), `Properties/launchSettings.json` (dashboard **http://localhost:17080**, OTLP 17081, không cần đăng nhập), `AppHost.cs` có `TODO (bước N)`.
- TicketHub `Program.cs`: đoạn **`Database:MigrateOnStartup`** — áp migration ba DbContext khi cờ bật (AppHost bật, compose / `dotnet run` thường không bật).
- Gateway: package `Microsoft.Extensions.ServiceDiscovery.Yarp` 10.11.1; `TODO (bước 4)` ở `Program.cs`.
- Cần chạy sẵn trên máy (như trước): Identity (7026), FakeGateway (5118).

### B. Các bước (buổi 72)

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
- **Code (bạn viết, Claude kiểm):** Seq, Mailpit, `connectionName: "Notification"`, `Smtp__Host` / `Smtp__Port` từ endpoint `smtp`, Seq index 1 của Notification, `WaitFor` cả hai — đúng. Sai / thiếu: (1) database đặt tên `Notification` — đúng lỗi của Đoán 2, AppHost sẽ văng; (2) TicketHub chưa có `Serilog__WriteTo__2__Args__serverUrl` → log vẫn bắn về Seq của compose (`localhost:5341`); (3) TicketHub vẫn chỉ `WaitFor(tickethubDb)`.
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

### C. Đã tạo sẵn (buổi 73)

- [KubeLab.Quotes](KubeLab/KubeLab.Quotes/Program.cs): `GET /quotes/random` → `{ pod, greeting, apiKeyLength, quote }` (`pod` = tên máy = tên pod; `greeting` từ `Quotes:Greeting`; `apiKeyLength` = độ dài `Quotes:ApiKey`, không in khóa). `/health/live`, `/health/ready`; `POST /lab/live/{true|false}`, `POST /lab/ready/{true|false}` để làm hỏng tay.
- [KubeLab.Web](KubeLab/KubeLab.Web/Program.cs): `GET /` gọi Quotes một lần; `GET /spread?n=30` gọi Quotes n lần bằng **cùng một HttpClient**, đếm mỗi pod trả lời bao nhiêu lần.
- `Dockerfile` cho mỗi project (multi-stage, alpine, như #57). Cả hai đã vào `learning-notes.slnx`.
- [k8s/](KubeLab/k8s/): `00-namespace.yaml` và **`04-web.yaml` viết sẵn làm mẫu**; `01`, `02`, `03`, `05` có `TODO (bước N)` — bạn viết.

Mọi lệnh chạy ở thư mục gốc `learning-notes`. Tiện thì đặt: `$k = "src/29_Orchestration/KubeLab/k8s"`.

### D. Các bước (buổi 73)

**Bước 1 — Dựng cluster, nạp image.** Đọc mục 2.I–K. Mở terminal **mới** (để có `kind`), rồi:

```powershell
kind create cluster --name kubelab          # ~1 phút; tự đặt context kubectl = kind-kubelab
kubectl get nodes                           # kubelab-control-plane  Ready
docker ps --filter name=kubelab             # node chính là một container

docker build -t kubelab-quotes:v1 src/29_Orchestration/KubeLab/KubeLab.Quotes
docker build -t kubelab-web:v1 src/29_Orchestration/KubeLab/KubeLab.Web
kind load docker-image kubelab-quotes:v1 kubelab-web:v1 --name kubelab   # chép image vào node
kubectl apply -f $k/00-namespace.yaml
```

> Vì sao phải `kind load`: node là container riêng có containerd riêng, **không thấy** image trong Docker Desktop của bạn. Không nạp → pod kéo image từ Docker Hub → không có → `ImagePullBackOff`.

- **Bạn chạy (Claude kiểm):** context `kind-kubelab`; node `kubelab-control-plane` **Ready**, Kubernetes v1.37.0; trong node (`crictl images`) có `kubelab-quotes:v1` và `kubelab-web:v1`; namespace `kubelab` **Active**.

**Bước 2 — Một Pod (tự viết `01-quotes-pod.yaml`).** Đọc mục 2.L.

```powershell
kubectl apply -f $k/01-quotes-pod.yaml
kubectl -n kubelab get pods -o wide                       # STATUS Running, cột IP 10.244.x.x
kubectl -n kubelab port-forward pod/quotes-solo 5411:8080 # terminal riêng, để chạy
Invoke-RestMethod http://localhost:5411/quotes/random     # pod = quotes-solo
kubectl -n kubelab logs quotes-solo
```

Rồi thử hai kiểu "chết":

```powershell
kubectl -n kubelab exec quotes-solo -- kill 1     # giết process chính trong container
kubectl -n kubelab get pods -o wide               # nhìn RESTARTS, tên, IP
kubectl -n kubelab delete pod quotes-solo
kubectl -n kubelab get pods
```

> **Đoán 1:** (a) `kill 1` xong, pod `quotes-solo` ra sao — mất hẳn hay còn, tên / IP có đổi? (b) `delete pod` xong thì sao? (c) Từ Windows gọi thẳng IP pod `http://10.244.x.x:8080` được không?

<details>
<summary>Đã thử (cluster thử lab73)</summary>

- `kill 1` → `0/1 Error` → sau ~1 giây `1/1 Running`, **`RESTARTS 1`**, **cùng tên, cùng IP** `10.244.0.6`: kubelet khởi động lại **container** trong pod cũ.
- `delete pod` → `No resources found in kubelab namespace.` — pod đơn lẻ không có ai tạo lại.
- `curl 10.244.0.5:8080` từ máy → không kết nối được (mã `000`): IP pod nằm trong mạng của cluster (bên trong container node), chỉ `port-forward` / Service mới đưa ra ngoài.
</details>

- **Bạn đoán:** (a) còn, cùng tên cùng IP; (b) `No resources found`; (c) không kết nối được.
- **Nhận xét:** đúng cả ba. (a) đúng vì `kill 1` chỉ làm chết **container**; pod (cái vỏ giữ IP, tên) vẫn còn, kubelet chạy lại container bên trong theo `restartPolicy: Always` → `RESTARTS` tăng 1. (b) đúng vì pod đơn lẻ không có controller nào theo dõi → xóa là mất. (c) đúng vì IP pod thuộc mạng ảo trong container node kind, Windows không có đường tới.
- **Code:** `01-quotes-pod.yaml` đúng đủ: `v1` / `Pod`, tên, namespace, label, container `quotes`, image `kubelab-quotes:v1`, `containerPort: 8080`.
- **Bạn chạy:** qua `port-forward` 5411 → `pod = quotes-solo`, `greeting = (chưa có Quotes:Greeting)`, `apiKeyLength = 0` (chưa có ConfigMap / Secret — bước 5). `logs`: `Now listening on: http://[::]:8080` (image `aspnet` đặt sẵn `ASPNETCORE_HTTP_PORTS=8080` → khớp `containerPort`), `Hosting environment: Production` (không ai đặt `ASPNETCORE_ENVIRONMENT`). Claude kiểm: sau `delete pod`, namespace `kubelab` không còn pod nào.

**Bước 3 — Deployment (tự viết `02-quotes-deployment.yaml`, phần `TODO (bước 3)`).** Đọc mục 2.M; xem `04-web.yaml` làm mẫu.

```powershell
kubectl apply -f $k/02-quotes-deployment.yaml
kubectl -n kubelab rollout status deployment/quotes
kubectl -n kubelab get deploy,rs,pods -o wide
kubectl -n kubelab delete pod <tên một pod quotes>
kubectl -n kubelab get pods -o wide
kubectl -n kubelab scale deployment/quotes --replicas=5 ; kubectl -n kubelab get pods
kubectl -n kubelab scale deployment/quotes --replicas=3
```

> **Đoán 2:** Xóa một trong 3 pod của Deployment thì còn mấy pod? Pod "thay thế" có giữ tên và IP của pod vừa xóa không?

<details>
<summary>Đã thử</summary>

- Trước: `quotes-66cdfc7cc4-924hz` (10.244.0.7), `-g8h7j` (.9), `-q5ldc` (.8). Xóa `-924hz` → ngay lập tức vẫn **3 pod**: thêm `quotes-66cdfc7cc4-lcrnv` **IP 10.244.0.10** — tên mới, IP mới. ReplicaSet thấy 2 < 3 → tạo 1.
- `get rs`: `quotes-66cdfc7cc4  DESIRED 3  CURRENT 3  READY 3` — đoạn `66cdfc7cc4` trong tên pod là hash của template.
</details>

- **Bạn đoán:** pod thay thế giữ tên và IP cũ.
- **Nhận xét:** sai. Số pod thì vẫn **3** (ReplicaSet bù ngay), nhưng pod bù là **pod mới hoàn toàn**: tên mới (đuôi ngẫu nhiên khác), IP mới. ReplicaSet không "hồi sinh" pod đã xóa — nó chỉ đếm "có 2, cần 3" rồi tạo thêm một pod theo `template`. Giữ tên + IP là chuyện của `kill 1` ở bước 2 (container chết **trong** pod còn sống). Chính vì IP pod đổi liên tục nên mới cần Service (bước 4).
- **Code (lần 1):** `appVersion` → phải là `apiVersion`; `kind: Development` → `Deployment`; thiếu `template`. **Lần 2:** cấu trúc đúng (`selector` khớp label `app: quotes`, `template` không có `name`), nhưng image là `quay.io/nhatminhle/kubelab-quotes:1.0.0` — image của **người lạ trên registry công khai** (có lẽ do gợi ý tự động của editor), không phải image bạn build → phải là `kubelab-quotes:v1`. Kéo image lạ = chạy code của người khác trong cluster của mình; với kind nó còn phải tải từ internet thay vì dùng image đã `kind load`. **Claude sửa (theo yêu cầu):** image → `kubelab-quotes:v1`; `kubectl apply --dry-run=server` → `deployment.apps/quotes created (server dry run)`.
- **Bạn chạy:** lần đầu lỗi do cách gõ (`$k` chưa đặt trong terminal mới → đường dẫn `/02-…`; đứng ở thư mục TicketHub; dán nguyên `<tên một pod quotes>` → PowerShell hiểu `<` là toán tử). Lần hai: 3 pod `-hvxh9` (10.244.0.7), `-r4sgb` (.6), `-xj2jj` (.8). Xóa `-hvxh9` → vẫn 3 pod, thêm **`-974w4` IP 10.244.0.9** — tên mới, IP mới, đúng đáp án. ReplicaSet tên **`quotes-66cdfc7cc4` — trùng hash với cluster thử của Claude**: hash tính từ nội dung `template`, cùng template → cùng hash. `scale 5` → thêm `-jmzm2`, `-xwcwx` (`ContainerCreating`); `scale 3` → hai pod **mới nhất** đó bị `Terminating`, ba pod cũ giữ nguyên (khi giảm, ReplicaSet ưu tiên xóa pod trẻ hơn).

**Bước 4 — Service + Web (tự viết `03-quotes-service.yaml`).** Đọc mục 2.N.

```powershell
kubectl apply -f $k/03-quotes-service.yaml -f $k/04-web.yaml
kubectl -n kubelab get svc,endpointslices                 # quotes: 3 IP pod
kubectl -n kubelab port-forward svc/web 5410:80           # terminal riêng
Invoke-RestMethod http://localhost:5410/                  # webPod + quote.pod
Invoke-RestMethod "http://localhost:5410/spread?n=30"
# Gọi Service từ một pod curl, mỗi lần một kết nối mới:
kubectl -n kubelab run curl --image=curlimages/curl:8.17.0 --restart=Never --rm -i --command -- sh -c 'for i in $(seq 1 30); do curl -s http://quotes/quotes/random; echo; done'
```

> **Đoán 3:** Service `quotes` có 3 pod. `/spread?n=30` (Web gọi 30 lần) — mỗi pod trả lời khoảng bao nhiêu lần? Vòng lặp `curl` 30 lần từ pod curl thì sao?

<details>
<summary>Đã thử</summary>

- EndpointSlice `quotes`: `10.244.0.8,10.244.0.9,10.244.0.10` — đúng 3 pod, Service tự tìm theo label.
- `/spread?n=30` → `{"quotes-66cdfc7cc4-g8h7j": 30}`, gọi lại vẫn 30 / 0 / 0: **một pod nhận hết**. `HttpClient` mở **một** kết nối TCP rồi giữ (keep-alive) → kube-proxy chỉ chọn pod **lúc mở kết nối**.
- `curl` 30 lần (mỗi lần một kết nối mới) → `13 / 7 / 10` — chia ra cả 3 pod.
- `port-forward svc/quotes` rồi gọi 15 lần với `Connection: close` → **cả 15 vào một pod**: `port-forward` qua Service chỉ chọn **một pod** lúc mở, không chia tải.
- `/etc/resolv.conf` của pod: `search kubelab.svc.cluster.local svc.cluster.local …`, `nameserver 10.96.0.10` → tên ngắn `quotes` thành `quotes.kubelab.svc.cluster.local`.
</details>

- **Đáp án (bạn nhờ Claude làm phần còn lại):** `/spread` → **một pod nhận cả 30**; `curl` → chia ra cả 3 pod. kube-proxy chia tải **lúc mở kết nối TCP**; `HttpClient` của Web mở một kết nối rồi giữ (keep-alive) nên mọi request sau đi đúng pod đó. Mỗi lần `curl` là một process mới, một kết nối mới → mỗi lần chọn lại.
- **Code (Claude viết):** `03-quotes-service.yaml` — Service `quotes`, selector `app: quotes`, `port 80` → `targetPort 8080`.
- **Claude chạy trên cluster của bạn:** EndpointSlice `quotes`: `10.244.0.8, .6, .9` (đúng 3 pod của bước 3); `/` → `webPod web-865976976c-w85vw`, `quote.pod quotes-66cdfc7cc4-974w4`; `/spread?n=30` hai lần → `{"quotes-66cdfc7cc4-974w4": 30}`; `curl` 30 lần → **12 / 6 / 12**.

**Bước 5 — ConfigMap + Secret (tự viết `05-quotes-config.yaml` + `TODO (bước 5)` trong Deployment).** Đọc mục 2.O.

```powershell
kubectl apply -f $k/05-quotes-config.yaml -f $k/02-quotes-deployment.yaml
kubectl -n kubelab get rs                                  # có ReplicaSet mới?
kubectl -n kubelab exec deploy/web -- wget -qO- http://quotes/quotes/random   # greeting, apiKeyLength
kubectl -n kubelab get secret quotes-secret -o jsonpath='{.data.Quotes__ApiKey}'
# Đổi lời chào, KHÔNG restart:
kubectl -n kubelab patch configmap quotes-config --type merge -p '{\"data\":{\"Quotes__Greeting\":\"Loi chao MOI\"}}'
kubectl -n kubelab exec deploy/web -- wget -qO- http://quotes/quotes/random
kubectl -n kubelab rollout restart deployment/quotes
kubectl -n kubelab exec deploy/web -- wget -qO- http://quotes/quotes/random
```

> **Đoán 4:** (a) Sau `patch` ConfigMap, pod Quotes đang chạy trả lời chào cũ hay mới? (b) Giá trị `data` của Secret lấy ra bằng `kubectl get secret` là chuỗi đã mã hóa an toàn chưa?

<details>
<summary>Đã thử</summary>

- Thêm `envFrom` vào template → Deployment tạo ReplicaSet mới `quotes-6b94d49fcf` (3 pod), cái cũ `66cdfc7cc4` về 0 — rolling update. Kết quả: `"greeting":"Xin chào từ ConfigMap","apiKeyLength":14`.
- (a) Sau `patch`: vẫn **`Xin chào từ ConfigMap`** — biến môi trường chỉ đọc lúc container khởi động. `rollout restart` → ReplicaSet mới `7d969fbc4c` → `"Lời chào MỚI"`.
- (b) `bGFiLWtleS0xMjM0NTY=` → `base64 -d` → `lab-key-123456`: **base64, không phải mật mã**.
</details>

- **Đáp án:** (a) **cũ** — biến môi trường chỉ được đọc khi container khởi động, phải `rollout restart`. (b) **Chưa** — chỉ là base64, ai `get secret` được là đọc được khóa.
- **Code (Claude viết):** `05-quotes-config.yaml` (ConfigMap `quotes-config`, Secret `quotes-secret` dùng `stringData` — Kubernetes tự base64); Deployment thêm `envFrom` `configMapRef` + `secretRef`.
- **Claude chạy trên cluster của bạn:** thêm `envFrom` → ReplicaSet mới `quotes-6b94d49fcf`, cái cũ `66cdfc7cc4` về 0. Secret: `bGFiLWtleS0xMjM0NTY=` → `lab-key-123456`. Sau `patch`: `"greeting":"Xin chào từ ConfigMap","apiKeyLength":14` (vẫn cũ); `rollout restart` → ReplicaSet `quotes-74d4bd7c46` → `"Lời chào MỚI"`.
- **Bất ngờ:** gọi `http://quotes` **ngay sau** khi rollout báo xong (cả hai lần) → `wget: can't connect to remote host (10.96.180.128): Operation timed out`; vài giây sau gọi lại thì 5/5 thành công. Đo kỹ: vừa `rollout restart` vừa gọi 60 lần (mỗi 0,2 giây) → **57 ok / 3 lỗi** khi chưa có probe. Xem bước 6 và bẫy 4.P.

**Bước 6 — Probe (`TODO (bước 6)` trong Deployment).** Đọc mục 2.P. Apply lại, chờ rollout xong, rồi làm hỏng **hai pod khác nhau**:

```powershell
kubectl apply -f $k/02-quotes-deployment.yaml ; kubectl -n kubelab rollout status deployment/quotes
kubectl -n kubelab get pods                                    # chọn pod A, pod B
kubectl -n kubelab exec <pod A> -- wget -qO- --post-data= http://localhost:8080/lab/ready/false
kubectl -n kubelab exec <pod B> -- wget -qO- --post-data= http://localhost:8080/lab/live/false
kubectl -n kubelab get pods -w                                 # theo dõi ~30 giây, Ctrl+C
kubectl -n kubelab get endpointslices -l kubernetes.io/service-name=quotes -o yaml   # ready của từng pod
kubectl -n kubelab describe pod <pod B>                        # phần Events
```

> **Đoán 5:** Pod A (ready → false) và pod B (live → false): pod nào bị khởi động lại? Pod nào còn nhận request qua Service `quotes`? Sau đó pod A có tự trở lại không?

<details>
<summary>Đã thử</summary>

- **Pod A** (`ready/false`): `0/1 Running`, **`RESTARTS 0`** mãi; EndpointSlice ghi `ready=false` → 20 lần curl qua Service chia `7 / 13` cho **hai pod còn lại**. Không tự trở lại, vì không ai gọi `ready/true` (process vẫn sống, cờ vẫn false).
- **Pod B** (`live/false`): sau 3 lần lỗi × 5 giây ≈ 15 giây — Events: `Liveness probe failed: HTTP probe failed with statuscode: 503` → `Container quotes failed liveness probe, will be restarted` → `RESTARTS 1`, cùng tên; process mới có `live = true` → `/health/live` trả `"live"`.
</details>

- **Đáp án:** **B** bị khởi động lại (liveness lỗi → kubelet giết container, chạy lại; cùng tên pod, `RESTARTS 1`, cờ `live` về `true` vì là process mới). **A** không restart, chỉ bị **bỏ khỏi Service** (`0/1`, EndpointSlice `ready=false`) — vẫn chạy, `exec` vào được. A **không tự trở lại**: process vẫn giữ cờ `ready = false`, readiness cứ lỗi mãi; trong thực tế readiness tự khỏi khi phụ thuộc (DB) sống lại.
- **Code (Claude viết):** `livenessProbe` `/health/live` (5 giây, lỗi 3 lần) + `readinessProbe` `/health/ready` (5 giây, lỗi 1 lần).
- **Claude chạy trên cluster của bạn:** A = `quotes-7dd4bbfffb-4mnwk`, B = `-kgttk`. B restart sau **~11 giây** (Events: `Liveness probe failed: HTTP probe failed with statuscode: 503` → `Container quotes failed liveness probe, will be restarted`); `/health/live` của B sau đó → `"live"`. Ngay lúc B vừa restart: cả A và B `0/1` → 20 request qua Service **20 / 20 vào pod còn lại** `-vllzj` (container mới của B chưa qua readiness). 15 giây sau: B `1/1`, A vẫn `0/1`, `RESTARTS 0` → chia **13 (B) / 7 (vllzj)**, A không nhận gì.
- **Rollout có probe:** đo lại như bước 5 → **58 ok / 2 lỗi** (hai lần như nhau). Readiness chặn được pod **mới** chưa sẵn sàng, nhưng vẫn lỗi ở pod **cũ đang tắt** → bẫy 4.P.

**Dọn dẹp:**

```powershell
kubectl delete namespace kubelab      # xóa mọi thứ trong ngăn
kind delete cluster --name kubelab    # xóa luôn cluster (container node)
```

**Kết quả buổi:** hai service chạy trên cluster local: 3 pod Quotes sau Service `quotes`, Web gọi qua DNS `http://quotes`, cấu hình từ ConfigMap / Secret, probe quyết định restart và nhận traffic.

### E. Đã tạo sẵn (buổi 109)

- Thư mục `k8s/` trong repo TicketHub. **Viết sẵn:** `00-namespace.yaml`, `11-infra.yaml` (Redis, RabbitMQ, Mailpit), `20-config.yaml` (ConfigMap), `31-notification.yaml`, `32-gateway.yaml`.
- **Bạn viết** (có `TODO (bước N)` + gợi ý từng trường): `10-postgres.yaml` (bước 2), `21-migrate-job.yaml` (bước 3), `30-api.yaml` (bước 4).
- Chuẩn bị như mọi lần: Identity (7026) và FakeGateway (5118) chạy trên máy. Compose **có thể để chạy** — hai bên không dùng chung cổng (gateway trên Kubernetes mở ra cổng **5281**).

Mọi lệnh chạy ở thư mục gốc **TicketHub**. Kiểm context trước: `kubectl config current-context` → `kind-kubelab` (nếu cluster đang tắt: `docker start kubelab-control-plane`, chờ ~30 giây).

### F. Các bước (buổi 109)

**Bước 1 — Image, namespace, Secret.** Đọc mục 2.R, 2.V.

```powershell
docker build -t tickethub-api:v1 --target final .
docker build -t tickethub-migrate:v1 --target migrate .
docker build -t tickethub-notification:v1 src/Services/Notification
docker build -t tickethub-gateway:v1 src/Gateway
kind load docker-image tickethub-api:v1 tickethub-migrate:v1 tickethub-notification:v1 tickethub-gateway:v1 --name kubelab
kubectl apply -f k8s/00-namespace.yaml
# lệnh create secret ở mục 2.V
kubectl -n tickethub get secret tickethub-secrets      # DATA 3
```

- **Bạn chạy:** lần đầu `docker build -t tickethub-api:v1 --target final` thiếu dấu `.` (build context) → `'docker buildx build' requires 1 argument`. Sau khi sửa (Claude kiểm): context `kind-kubelab`; trong node có `tickethub-api:v1` (66,4MB), `-gateway` (57,1MB), `-migrate` (113MB — chứa 3 bundle tự chạy, có runtime riêng), `-notification` (62,9MB); Secret `tickethub-secrets` **DATA 3**.

**Bước 2 — Postgres (tự viết `10-postgres.yaml`).** Đọc mục 2.S.

```powershell
kubectl apply -f k8s/10-postgres.yaml -f k8s/11-infra.yaml -f k8s/20-config.yaml
kubectl -n tickethub rollout status statefulset/db
kubectl -n tickethub get pods,pvc
```

> **Đoán 1:** Tên pod Postgres sẽ là gì — giống kiểu `quotes-66cdfc7cc4-xxxxx` của buổi 73 không? `get pvc` hiện gì?

<details>
<summary>Đã thử (cluster thử lab109)</summary>

- Pod tên **`db-0`** — StatefulSet đặt theo số thứ tự, không có hash, không ngẫu nhiên.
- `persistentvolumeclaim/pgdata-db-0  Bound  1Gi  RWO  standard` — PVC tên = `<tên volumeClaimTemplate>-<tên pod>`, StorageClass `standard` của kind tự cấp PV.
- RabbitMQ lần đầu (chưa có `emptyDir`) chết liên tục: `Error when reading /var/lib/rabbitmq/.erlang.cookie: eacces` → bẫy 4.Q, file `11-infra.yaml` đã sửa sẵn.
</details>

- **Bạn đoán:** không giống — tên cố định `db-0`, thêm bản sao thì tăng số thứ tự, không ngẫu nhiên; PVC tên = `<tên volumeClaimTemplate>-<tên pod>`.
- **Nhận xét:** đúng cả hai → `db-0` và `pgdata-db-0`. Thêm một ý: chính vì tên cố định nên StatefulSet mới **gắn lại đúng PVC** khi pod được tạo lại (`db-0` luôn đi với `pgdata-db-0`) — kiểm ở bước 6.
- **Code (lần 1, Claude kiểm):** trộn Service và StatefulSet thành một object: `apiVersion: v1` (StatefulSet là `apps/v1` → `no matches for kind "StatefulSet" in version "v1"` khi `--dry-run=server`); `selector: app: db` kiểu Service (StatefulSet cần `selector.matchLabels`); `ports` là trường của Service; thiếu `template`, `volumeClaimTemplates` và cả object Service `db`. Đúng: `serviceName: db`, `replicas: 1`, tên, namespace.
- **Code (lần 2):** đã tách đúng hai object, `apps/v1`, `matchLabels`; nhưng `template` bị thụt vào trong `selector` (phải ngang hàng `selector`) và chưa viết xong container. **Claude hoàn thành theo yêu cầu**: container postgres (image, containerPort, env có `secretKeyRef`, volumeMounts, readinessProbe) + `volumeClaimTemplates` ngang hàng `template`.
- **Bạn chạy:** `db-0` 1/1 Running, PVC `pgdata-db-0` Bound 1Gi RWO `standard` → khớp Đoán 1. Pod rabbitmq `RESTARTS 1`: log lần trước `Error when reading /var/lib/rabbitmq/.erlang.cookie: eacces`; file cookie có group `root` (`-r-------- rabbitmq root`). Nguyên nhân: readiness probe `rabbitmq-diagnostics` chạy bằng root ngay giây đầu (delay 0) và tự sinh cookie trước khi server kịp khởi động → server (user rabbitmq) không đọc được → văng; lần chạy lại entrypoint chown thư mục nên lên được. Claude thêm `initialDelaySeconds: 15` cho probe trong `11-infra.yaml`. Bài học: probe là một tiến trình chạy **bên trong** container, có thể gây tác dụng phụ.

**Bước 3 — Migration bằng Job (tự viết `21-migrate-job.yaml`).** Đọc mục 2.T, 2.U.

```powershell
kubectl apply -f k8s/21-migrate-job.yaml
kubectl -n tickethub wait --for=condition=complete job/migrate --timeout=180s
kubectl -n tickethub get job,pods -l job-name=migrate
kubectl -n tickethub logs job/migrate
```

> **Đoán 2:** Nếu migration lỗi (ví dụ thiếu cấu hình), Job làm gì — khởi động lại container như Deployment, hay khác? Bao giờ thì nó bỏ cuộc?

<details>
<summary>Đã thử</summary>

- Bản đầu **thiếu `envFrom` ConfigMap** → bundle (chạy `Program.cs` của Api) chết ở `PaymentModule.AddPaymentGateway` vì không có `PaymentGateway:BaseUrl` → `Unable to create a 'DbContext' of type 'EventsDbContext'`.
- Job tạo **5 pod** `migrate-xxxxx` đều `Error`, mỗi pod một lần thử (`restartPolicy: Never` → pod mới, không restart container), cách nhau xa dần; sau 1 + `backoffLimit 4` lần → Job **`Failed`** sau ~3 phút.
- Thêm `envFrom` → xóa Job, tạo lại → `Complete 1/1` trong **9 giây**, log `Done.` ×3 (events, booking, payment).
</details>

- **Bạn đoán:** chạy lại tới khi thành công, thử tối đa theo số lần cấu hình, mỗi lần cách nhau lâu dần, vẫn hỏng thì báo Failed.
- **Nhận xét:** đúng phần lớn (thử lại có giới hạn `backoffLimit`, chờ tăng dần 10s → 20s → 40s… tối đa 6 phút, cuối cùng `Failed`). Còn thiếu hai ý: (1) với `restartPolicy: Never`, Job **tạo pod mới** cho mỗi lần thử (pod cũ giữ lại ở `Error` để đọc log), không restart container trong cùng pod như Deployment; (2) `backoffLimit: 4` = 4 lần **thử lại**, tổng cộng 5 lần chạy → 5 pod rồi mới `Failed`. Khác Deployment ở chỗ Job chạy xong (exit 0) là dừng hẳn, không chạy lại.
- **Code (lần 1, Claude kiểm):** `--dry-run=server` → `strict decoding error: unknown field spec.template.spec.container / image / evn / evnFrom`. Lỗi: `container: migrate` phải là danh sách `containers:` với `- name: migrate`, `image`/`envFrom`/`env` thụt vào trong phần tử đó; gõ sai `evn`/`evnFrom`; `envFrom` là danh sách `- configMapRef: {name: tickethub-config}` (không phải name/value, tên ConfigMap sai `ticket-config`); `env` lấy từ Secret phải dùng `valueFrom.secretKeyRef` (name + key), `value: tickethub-secrets` sẽ gán nguyên chuỗi tên Secret làm connection string; tên Job `migartion` gõ nhầm (lệnh bước 3 dùng `job/migrate`). Đúng: `batch/v1`, `Job`, namespace, `backoffLimit: 4`, `restartPolicy: Never`, image.
- **Code (lần 2):** đã sửa: container thành phần tử danh sách có `name`, `env` dùng đúng `valueFrom.secretKeyRef`. Còn: `name: job/migrate` (→ `invalid resource name ... may not contain '/'`; `job/migrate` là cú pháp **loại/tên** của lệnh kubectl, trong manifest chỉ ghi `migrate`); `container:` vẫn thiếu `s`; `evnFrom`/`evn` vẫn gõ nhầm; trong `configMapRef` vẫn là `name: ConfigMap` + `value: ticket-config` và `name` chưa thụt vào dưới `configMapRef` → đúng là `configMapRef:` rồi dòng dưới thụt thêm `name: tickethub-config`.
- **Code (lần 3):** đúng hết, khớp bản tham chiếu; `--dry-run=server` → `job.batch/migrate created (server dry run)`.
- **Bạn chạy:** `Complete 1/1` trong **8 giây**, 1 pod `migrate-g2g74` `Completed` (READY `0/1` vì container đã thoát — bình thường với Job). Log `Done.` ×3. Mỗi lần có dòng `Cannot load library libgssapi_krb5.so.2`: Npgsql thử nạp thư viện Kerberos (GSSAPI) mà image Alpine không có → chỉ là cảnh báo, đăng nhập bằng mật khẩu vẫn chạy; không ảnh hưởng (cài `krb5-libs` nếu muốn tắt).

**Bước 4 — Api, Notification, Gateway (tự viết `30-api.yaml`).** Đọc mục 2.U.

```powershell
kubectl apply -f k8s/30-api.yaml -f k8s/31-notification.yaml -f k8s/32-gateway.yaml
kubectl -n tickethub rollout status deployment/api
kubectl -n tickethub get pods
kubectl -n tickethub port-forward svc/gateway 5281:8080      # terminal riêng
Invoke-RestMethod http://localhost:5281/api/events
# Pod chạy Production → không có /api/dev/organizers/me → tự đăng ký organizer cho client test:
kubectl -n tickethub exec db-0 -- psql -U postgres -d tickethub -c "INSERT INTO events.organizers (identity_sub, display_name, created_at) VALUES ('tickethub-tests', 'Test', now()) ON CONFLICT DO NOTHING;"
```

Rồi chạy luồng thanh toán bằng `TicketHub.Api.http`: `@host = http://localhost:5281`, token mới từ `.\scripts\get-test-token.ps1` (tạo sự kiện → loại vé → mở bán → giữ vé → thanh toán). Xem email: `kubectl -n tickethub port-forward svc/mailpit 8026:8025` → http://localhost:8026.

> **Đoán 3:** Trong pod, Api kiểm token bằng metadata ở `https://host.docker.internal:7026/…` nhưng `Identity__Authority` vẫn là `https://localhost:7026/`. Vì sao không đổi Authority thành `host.docker.internal` luôn cho gọn?

<details>
<summary>Đã thử</summary>

- Cả 3 Deployment Ready sau ~7 giây; `GET :5391/health` → 200.
- Luồng đủ: `pay → {"orderStatus":"Confirmed","payment":"Succeeded"}`; Notification log `Email for order … sent` + `OrderConfirmedEvent … consumed`; Mailpit `total 1` — RabbitMQ, outbox, FakeGateway trên máy (`host.docker.internal:5118`), Identity trên máy đều nối được từ pod.
- Token do Identity cấp có `iss = https://localhost:7026/` (Identity tự gọi mình là localhost) → Authority phải khớp `iss` để kiểm. Pod không tới được `localhost` của máy (localhost của pod là chính pod) → chỉ **chỗ tải metadata / khóa** đổi sang `host.docker.internal` (`MetadataAddress`), giống compose #59.
</details>

- **Bạn đoán:** token do Identity cấp có `iss = https://localhost:7026/` → Authority phải khớp `iss` thì mới kiểm được.
- **Nhận xét:** đúng. Bổ sung: issuer trong token do **nơi người dùng lấy token** quyết định (client trên máy gọi `localhost:7026`), không phải do pod; đổi Authority sang `host.docker.internal` → mọi token bị từ chối `IDX10205: Issuer validation failed` (401). Vì vậy tách hai việc: `Authority` = issuer mong đợi, `MetadataAddress` = địa chỉ pod **thật sự gọi tới** để tải discovery + khóa ký (JWKS).
- **Code (lần 1, Claude kiểm):** gần đúng hết (container, envFrom/env, đường dẫn probe, Service). Hai lỗi: (1) `matchLabels: api` — `matchLabels` là map nhãn, phải `matchLabels:` rồi dòng dưới `app: api`; (2) `livenessProbe` / `readinessProbe` thụt 8 dấu cách (ngang dấu `-` của phần tử container) thay vì 10 (ngang `image`, `env`) → YAML không parse được: `line 36: did not find expected '-' indicator` (lỗi báo ở dòng trước chỗ sai).
- **Code (lần 2):** `matchLabels` và `livenessProbe` đã đúng; nhưng chỉ dòng `readinessProbe:` được thụt, phần thân (`httpGet`, `periodSeconds`) vẫn ngang hàng → `readinessProbe` rỗng, còn `httpGet`/`periodSeconds` thành trường của container → `strict decoding error: unknown field "spec.template.spec.containers[0].httpGet"`. Lần này YAML parse được, lỗi bắt ở bước kiểm schema.
- **Code (lần 3):** đúng; `--dry-run=server` → `deployment.apps/api` + `service/api created (server dry run)`.
- **Bạn chạy:** api `1/1 Running` sau ~12 giây; `GET :5281/api/events` → `totalCount 0` (DB mới migrate). Hai lần vấp: (1) port-forward chạy chung terminal → Ctrl+C là tắt → `Unable to connect`; phải để terminal riêng; (2) `.http` còn `@host = http://localhost:5280` (Gateway ngoài cluster) → request không vào kind (DB cluster 0 đơn, log api chỉ có health check). Đổi sang 5281: đơn `Confirmed` 07:49:40, payment `Succeeded`, 9 giây sau email "TicketHub — xác nhận đơn …" trong Mailpit của cluster (notification log `Email for order … sent`). Log api còn cho thấy Gateway gọi `/health` của api mỗi 5 giây (client = IP pod gateway).

**Bước 5 — Scale Api.** Đọc mục 2.W, 2.X.

```powershell
kubectl -n tickethub scale deployment/api --replicas=3
kubectl -n tickethub rollout status deployment/api
1..30 | ForEach-Object { (Invoke-WebRequest http://localhost:5281/api/events -UseBasicParsing).StatusCode } | Group-Object
kubectl -n tickethub logs -l app=api --prefix --since=1m --tail=-1 | Select-String "GET /api/events" | Group-Object { $_.Line.Split(']')[0] } | Select-Object Count, Name
```

> **Đoán 4:** 3 pod Api, gọi tuần tự 30 lần qua gateway — mỗi pod nhận bao nhiêu? Nếu gửi 60 request **song song** thì sao?

<details>
<summary>Đã thử</summary>

- Tuần tự 30 lần → **30 / 0 / 0**: YARP giữ một kết nối keep-alive tới Service `api` → kube-proxy chỉ chọn pod một lần (giống bước 4 buổi 73).
- 3 đợt × 20 request song song → **46 / 14 / 0**: YARP mở thêm kết nối khi bận → chia được một phần, vẫn có pod không nhận gì.
- Muốn chia đều theo request: YARP trỏ thẳng tới từng pod (Service headless + nhiều destination), hoặc service mesh — ngoài phạm vi buổi này.
</details>

- **Bạn đoán:** tuần tự → 1 pod nhận cả 30; song song → mỗi pod 20.
- **Nhận xét:** ý tuần tự đúng (YARP giữ một kết nối keep-alive tới Service `api`, kube-proxy chỉ chọn pod lúc mở kết nối). Ý song song chưa đúng: kube-proxy chia theo **kết nối**, không theo request; YARP chỉ mở thêm kết nối khi các kết nối đang có bận, và mỗi kết nối mới được gán pod **ngẫu nhiên** → số request mỗi pod lệch nhau, có pod có thể không nhận gì (lab: 46 / 14 / 0), không ra đều 20/20/20.
- **Bạn chạy:** scale 3 pod Ready. Tuần tự 30 × `200` → log: **30 / 0 / 0** (`dzfxl`, pod cũ có sẵn kết nối keep-alive từ gateway) → khớp đoán. Song song 3 × 20 chạy ngay sau (chưa đợi 1 phút) nên log cộng dồn `57 / 21 / 12`; trừ 30 tuần tự → song song **27 / 21 / 12** — lệch, không phải 20/20/20. Lần này cả 3 pod đều có phần (lab: 46 / 14 / 0) → phân bổ ngẫu nhiên theo kết nối, mỗi lần chạy một khác. Lệnh curl in lẫn body ra màn hình vì `-o NUL` chỉ áp cho URL **đầu tiên** (curl ghép mỗi `-o` với một URL).

**Bước 6 — Xóa pod database.** Gọi API liên tục trong lúc xóa:

```powershell
kubectl -n tickethub get pod db-0 -o jsonpath='{.metadata.uid}'
kubectl -n tickethub delete pod db-0 --wait=false
1..15 | ForEach-Object { try { (Invoke-WebRequest http://localhost:5281/api/events -UseBasicParsing -TimeoutSec 3).StatusCode } catch { $_.Exception.Response.StatusCode.value__ }; Start-Sleep 2 }
kubectl -n tickethub get pod db-0 -o jsonpath='{.metadata.uid}'
kubectl -n tickethub get pvc
Invoke-RestMethod http://localhost:5281/api/events     # sự kiện bước 4 còn không?
```

> **Đoán 5:** Pod thay thế tên gì, UID có đổi không? Sự kiện đã tạo ở bước 4 còn không? Trong lúc chờ, API trả gì?

<details>
<summary>Đã thử</summary>

- Pod mới vẫn tên **`db-0`**, **UID khác** (`ab85320a…` → `cf65b1c9…`) — pod mới, nhưng gắn lại **đúng** `pgdata-db-0` (PVC không đổi, tuổi 7 phút) → `count(*) events = 1` trước và sau.
- API qua gateway: `200 200 200 503 503 200 …` — khoảng **5 giây** 503 rồi tự khỏi (pod Postgres mới khởi động xong). 503 do gateway hay readiness của Api: chưa tách được *(suy luận: health check chủ động của gateway #67 đánh dấu `api` không khỏe)*.
</details>

- **Bạn đoán:** pod thay thế tên `db-01`.
- **Nhận xét:** chưa đúng. Số thứ tự trong StatefulSet là **vị trí** (ordinal 0…replicas-1), không phải bộ đếm số lần tạo: pod thay thế vẫn tên **`db-0`** (danh tính cố định là điểm chính của StatefulSet, khác Deployment sinh hậu tố ngẫu nhiên). `db-1` chỉ xuất hiện khi scale lên 2 replica. Cái đổi là **UID** (object pod mới).
- **Bạn đoán (tiếp):** UID khác; sự kiện vẫn còn; khoảng 5 giây trả 503.
- **Nhận xét:** đúng cả ba: pod mới → UID mới; dữ liệu nằm trên PVC `pgdata-db-0` chứ không trong pod, pod mới gắn lại đúng PVC đó → sự kiện còn; Postgres khởi động lại vài giây → Api / gateway báo không khỏe → 503 rồi tự hết.
- **Bạn chạy:** UID `17d96094…` → `7cb603df…` (đổi); PVC `pgdata-db-0` vẫn tuổi **98m** (không tạo lại); sau đó `totalCount 1` — "Concert mùa đông" còn. Dãy mã: **`500 500`** rồi 13 × `200` → lỗi chỉ ~4 giây nhưng là **500**, không phải 503 như lab. Log api: `Npgsql.PostgresException 57P01: terminating connection due to administrator command` bọc trong `InvalidOperationException: ... likely due to a transient failure` — Postgres tắt êm (SIGTERM) cắt các kết nối đang nằm trong pool của Api, request đang dùng kết nối đó văng exception → 500. Lab ra 503 vì rơi đúng lúc khác (Postgres chưa nhận kết nối / Api báo không khỏe). Mã lỗi phụ thuộc **thời điểm**: kết nối bị cắt giữa chừng → 500; không mở được kết nối mới → 503. Gợi ý của EF (`EnableRetryOnFailure`) sẽ tự thử lại lỗi tạm thời kiểu này → khách có thể không thấy lỗi.

**Bước 7 (tùy chọn, chưa kiểm chứng) — HPA.** Cần metrics-server (cài từ manifest chính thức của kubernetes-sigs, thêm cờ `--kubelet-insecure-tls` vì kind dùng chứng chỉ tự ký), thêm `resources.requests.cpu` cho Api, rồi `kubectl -n tickethub autoscale deployment api --cpu-percent=50 --min=1 --max=5` và tạo tải → `kubectl -n tickethub get hpa -w`. Claude chưa chạy được bước này trên máy (bị chặn cài metrics-server tự động) — bạn tự làm nếu muốn.

<details>
<summary>Đã thử (Claude làm theo yêu cầu — phần chạy được khi <b>không</b> có metrics-server)</summary>

- Cluster chưa có Metrics API: `kubectl get apiservices v1beta1.metrics.k8s.io` → `NotFound`; `kubectl top pods` → `error: Metrics API not available`.
- `kubectl -n tickethub autoscale deployment api --cpu-percent=50 --min=1 --max=5` → vẫn **tạo được** HPA (kèm cảnh báo `--cpu-percent` đã lỗi thời, dùng `--cpu=50%`).
- Sau 40 giây: `TARGETS cpu: <unknown>/50%`, `REPLICAS 3`. `describe`: `AbleToScale True` nhưng `ScalingActive False  FailedGetResourceMetric … could not find the requested resource (get pods.metrics.k8s.io)`, event lặp mỗi 15 giây.
- Deployment giữ nguyên **3/3** — HPA không đọc được số đo thì **không đụng** `replicas` (không tự hạ về `min 1`). Đã xóa HPA sau khi xem.
- Bài học: HPA chỉ là một controller đọc Metrics API; thiếu metrics-server thì object vẫn tạo được nhưng "đứng im", lỗi chỉ hiện trong `describe` / event. Phần tự scale theo tải (cần metrics-server + `resources.requests.cpu`) vẫn **chưa kiểm chứng**.
</details>

**Dọn dẹp** (giữ cluster cho lần sau thì bỏ qua):

```powershell
kubectl delete namespace tickethub        # xóa luôn PVC → mất dữ liệu Postgres của Kubernetes (không đụng compose)
```

**Kết quả buổi:** cả TicketHub (Postgres StatefulSet + PVC, Redis, RabbitMQ, Mailpit, Job migration, Api, Notification, Gateway) chạy trên cluster kind; luồng thanh toán ra đơn `Confirmed` và email trong Mailpit của cluster; Api scale 3 bản, đo được cách chia tải theo kết nối; xóa pod database không mất dữ liệu.

---

## 4. Bẫy thường gặp & Best Practices (Gotchas)

### A. Trùng tên resource (buổi 72)
Tên không phân biệt hoa thường, dùng chung cho mọi loại resource → `Notification` (database) và `notification` (project) văng lúc khởi động. Đặt `…-db` + `connectionName`.

### B. Tên connection không khớp code (buổi 72)
`WithReference(db)` đặt `ConnectionStrings__<tên resource>`; code đọc `GetConnectionString("TicketHub")` → tên khác thì app báo thiếu connection string (hoặc lặng lẽ dùng `appsettings.Development.json` → nối nhầm Postgres của compose) *(suy luận)*.

### C. Compose còn chạy (buổi 72)
Cổng **project** (5300 / 5301 của Notification) trùng cổng compose mở → resource không lên *(suy luận)*. `docker compose stop` trước.

### D. Tên resource khác `service.name` (buổi 72)
Telemetry hiện dưới tên do code đặt (`AddService`), resource hiện theo tên trong AppHost → hai tên khác nhau là hai mục rời trên dashboard. Đặt trùng.

### E. Database mới rỗng (buổi 72)
Postgres của AppHost không có bảng → cần migration lúc khởi động (cờ `Database__MigrateOnStartup`) hoặc chạy `dotnet ef database update` vào cổng của container. Đã gặp: thiếu cờ → `/health/ready` vẫn Healthy (chỉ kiểm kết nối) nhưng `/api/events` → 500 `42P01: relation "events.events" does not exist`.

### F. Quên `WaitFor` (buổi 72)
Project chạy trước khi Postgres / RabbitMQ sẵn sàng → lỗi kết nối lúc khởi động (migration, MassTransit) *(suy luận)*. `WaitFor` = `depends_on: service_healthy` của compose.

### G. Cảnh báo `ASPIRE010` (buổi 72)
Aspire 13.6 cảnh báo `AspireUseCliBundle=false` (chưa dùng Aspire CLI) — vô hại khi chạy bằng `dotnet run`; TicketHub tắt bằng `NoWarn`.

### H. Quên nạp image vào kind (buổi 73, 109)
Image build bằng `docker build` nằm trong Docker Desktop; node kind không thấy → `ImagePullBackOff`. Đã thử: `kubelab-nope:v1` → `ImagePullBackOff` sau 25 giây. `kind load docker-image` sau **mỗi lần** build lại.

### I. Tag `latest` (buổi 73)
Không ghi tag hoặc tag `latest` → `imagePullPolicy` mặc định **`Always`** → luôn kéo từ registry → `ImagePullBackOff` dù đã `kind load`. Đã thử: `kubelab-quotes:latest` (đã nạp) → `ImagePullBackOff`, `imagePullPolicy: Always`. Dùng tag cụ thể (`v1`) → mặc định `IfNotPresent`.

### J. Build lại cùng tag mà pod không đổi (buổi 73, 109)
Build lại `v1` + `kind load` nhưng template không đổi → Deployment không tạo pod mới, pod cũ chạy image cũ. Phải `kind load` lại **và** `kubectl rollout restart deployment/<tên>` (hoặc tăng tag `v2` và sửa manifest — cách đúng).

### K. Selector không khớp label (buổi 73)
`selector.matchLabels` phải khớp `template.metadata.labels` (Deployment báo lỗi ngay); Service sai selector thì **không lỗi** — chỉ có EndpointSlice rỗng → gọi Service bị từ chối kết nối *(suy luận)*. Kiểm bằng `kubectl get endpointslices`.

### L. Tưởng Service / scale chia đều mọi request (buổi 73, 109)
Chia theo **kết nối**: `HttpClient` keep-alive → một pod nhận hết (buổi 73 bước 4: 30 / 0 / 0); gateway YARP giữ kết nối tới Service `api` → 3 pod Api vẫn 30 / 0 / 0 khi gọi tuần tự (buổi 109 bước 5). Chia theo request cần client tự chọn, hoặc service mesh / proxy L7. `port-forward svc/...` cũng chỉ vào một pod. Phải đo, không đoán.

### M. Sửa ConfigMap rồi chờ app đổi (buổi 73)
Biến môi trường không cập nhật trong pod đang chạy → `rollout restart`. (ConfigMap gắn dạng **file** thì file được cập nhật sau ít phút, nhưng app vẫn phải tự đọc lại.)

### N. Coi Secret là an toàn (buổi 73)
Base64 ≠ mã hóa. Không commit file Secret có giá trị thật vào Git (như `.env`, #59).

### O. Liveness kiểm phụ thuộc (buổi 73)
Liveness gọi DB → DB chết → **mọi** pod bị restart liên tục mà DB vẫn chết. Phụ thuộc chỉ để ở readiness (#71).

### P. Rollout vẫn rơi vài request (buổi 73)
Đo trên cluster của bạn: `rollout restart` trong lúc gọi liên tục → **3 / 60 lỗi** (không probe), **2 / 60** (có readiness). Pod cũ nhận SIGTERM, .NET tắt ngay, trong khi kube-proxy **chưa kịp** gỡ IP của nó khỏi luật mạng → request mới vẫn được gửi tới pod đã chết → timeout *(suy luận nguyên nhân; số lỗi là đo thật)*. Cách xử lý thường gặp: `lifecycle.preStop` chờ vài giây trước khi tắt, client có retry *(chưa thử)*.

### Q. RabbitMQ: `.erlang.cookie: eacces` (buổi 109)
Image khai `VOLUME /var/lib/rabbitmq`; Docker tạo volume với quyền của user `rabbitmq`, containerd của Kubernetes thì không → RabbitMQ không ghi được cookie, chết liên tục. Gắn `emptyDir` (hoặc PVC) vào `/var/lib/rabbitmq`. Thêm `initialDelaySeconds` cho readiness probe: `rabbitmq-diagnostics` chạy bằng root, chạy ngay giây đầu sẽ tự sinh cookie thuộc root trước server → văng `eacces` một lần (gặp ở bước 2, `RESTARTS 1`).

### R. Migration bundle thiếu cấu hình (buổi 109)
Bundle dựng DbContext bằng **`Program.cs` của Api** → mọi đăng ký dịch vụ đều chạy → thiếu một cấu hình bắt buộc (ở đây `PaymentGateway:BaseUrl`) là chết, dù migration không cần nó. Cho Job cùng ConfigMap với Api (compose cũng làm vậy qua `*app-env`).

### S. `kubectl` đổi context sau `kind create cluster` (buổi 109)
Tạo cluster mới tự chuyển context → lệnh sau đi nhầm cluster. Kiểm `kubectl config current-context`, chuyển bằng `kubectl config use-context kind-kubelab`.

### T. Pod gọi `localhost` (buổi 109)
`localhost` trong pod là chính pod. Dịch vụ trên máy Windows: `host.docker.internal`; dịch vụ trong cluster: tên Service. Riêng Identity: giữ `Authority` = `https://localhost:7026/` cho khớp `iss` của token, chỉ `MetadataAddress` trỏ `host.docker.internal` — đổi Authority → `IDX10205: Issuer validation failed` (401).

### U. Trạng thái trong bộ nhớ (buổi 109)
Thứ gì nằm trong RAM của một pod (rate limiter, `IMemoryCache`, SignalR không có backplane) sẽ sai khi nhiều bản sao. TicketHub đã đưa cache, SignalR, job nền ra Redis / Postgres từ trước; rate limit của gateway thì chưa.

### V. Xóa pod DB → 500 chứ không chỉ 503 (buổi 109)
Postgres tắt êm cắt các kết nối trong pool của Api → request đang dùng kết nối đó văng `57P01 terminating connection due to administrator command` → 500 (bước 6). Bật `EnableRetryOnFailure` cho EF để tự thử lại lỗi tạm thời.

### W. Lỗi hay gặp khi tự viết manifest (buổi 73, 109)
Đã gặp khi làm: gõ sai trường (`appVersion` thay `apiVersion`, `kind: Development`, `evn` / `evnFrom`, `container` thiếu `s`); trộn Service và StatefulSet thành một object (`apiVersion: v1`, `selector: app: db`, `ports`); `template` thụt vào trong `selector`; thân `readinessProbe` không thụt theo dòng `readinessProbe:` → `unknown field "spec.template.spec.containers[0].httpGet"`; `name: job/migrate` (`job/migrate` là cú pháp loại/tên của lệnh kubectl); image lạ trên registry công khai do gợi ý của editor. Kiểm trước khi áp bằng `kubectl apply --dry-run=server -f …` — bắt được cả lỗi YAML lẫn lỗi schema.

### X. `port-forward` chung terminal, quên đổi `@host` (buổi 109)
`port-forward` chạy chung terminal → Ctrl+C là tắt luôn → `Unable to connect`; để nó ở terminal riêng. File `.http` còn `@host = http://localhost:5280` (Gateway của compose) → request không vào kind dù không báo lỗi; đổi sang 5281.

---

## 5. Câu hỏi tự vấn kiểm tra (Self-Check Q&A)

**Câu hỏi 1:** Aspire gồm những phần nào (AppHost, DCP, dashboard), mỗi phần làm gì? Aspire có thay compose / Kubernetes ở production không?

- **Đáp án đầy đủ:** **AppHost** — project C# mô tả hệ thống bằng code (resource, quan hệ, biến môi trường); **DCP** (Developer Control Plane) — tiến trình chạy thật mô hình đó: tạo container, chạy project, đặt proxy cổng, dọn khi dừng; **dashboard** — trang web xem trạng thái resource, console log, trace / metrics / log nhận qua OTLP. Aspire là công cụ **khi dev**: không chạy production. Muốn deploy thì Aspire có thể **xuất** mô hình ra compose / Kubernetes / Azure, nhưng chạy production vẫn là những thứ đó.

**Câu hỏi 2:** `WithReference`, `WaitFor`, `WithEnvironment` khác nhau thế nào? Vì sao TicketHub không phải sửa code đọc cấu hình để chạy dưới Aspire?

- **Đáp án đầy đủ:** `WithReference(x)` — **nối** project với resource `x`: đặt biến môi trường để tìm được nó (`ConnectionStrings__*` cho database / Redis / RabbitMQ, `services__*` cho project), và vẽ quan hệ trên dashboard. `WaitFor(x)` — **thứ tự khởi động**: chưa chạy project cho tới khi `x` healthy (như `depends_on: service_healthy`). `WithEnvironment(k, v)` — đặt **một biến bất kỳ**, giá trị có thể là chuỗi cố định hoặc biểu thức endpoint (cổng Mailpit, URL Seq) chỉ biết lúc chạy. Không phải sửa code vì cấu hình .NET đã đọc **biến môi trường đè appsettings** (`__` = `:`) — Aspire chỉ đặt đúng các key code đang đọc (nhờ `connectionName`, chỉ số `WriteTo`). Hai chỗ duy nhất phải thêm code là migration lúc khởi động (database mới) và resolver cho YARP.

**Câu hỏi 3:** Service discovery của Aspire khác cách compose tìm service (`http://api:8080`) thế nào? Khi nào dùng Aspire, khi nào dùng compose?

- **Đáp án đầy đủ:** compose: các container chung một mạng Docker, **DNS của Docker** biến `api` thành IP container, cổng cố định trong mạng. Aspire: project chạy trên máy (không có mạng Docker), cổng ngẫu nhiên → AppHost ghi địa chỉ vào **cấu hình** (`services__tickethub-api__http__0`), thư viện service discovery tra tên logic `http://tickethub-api` trong cấu hình đó → địa chỉ thật. Tức là tra **cấu hình**, không phải DNS. Dùng **Aspire** khi dev hằng ngày: F5 / debug được từng service, một lệnh chạy cả hệ, dashboard có sẵn trace. Dùng **compose** khi cần chạy giống môi trường thật trong container (image đã build, mạng Docker, CI, máy không có .NET SDK) hoặc chia sẻ cho người không dùng .NET.

**Câu hỏi 4:** "Trạng thái mong muốn" và "vòng lặp đối chiếu" là gì? Lấy ví dụ bước 3 buổi 73 (xóa pod) để giải thích.

- **Đáp án đầy đủ:** **Trạng thái mong muốn** là cái bạn khai trong `spec` ("Deployment quotes, 3 bản sao, image v1"), lưu trong etcd. **Vòng lặp đối chiếu**: controller liên tục so trạng thái thật với mong muốn và làm cho chúng khớp. Bước 3: bạn xóa pod `-hvxh9` → ReplicaSet controller thấy "có 2, muốn 3" → tạo `-974w4`. Bạn không ra lệnh "tạo lại pod"; bạn chỉ làm lệch trạng thái thật, hệ thống tự kéo về. Tương tự `scale 5` (sửa mong muốn → tạo thêm 2) và `scale 3` (thừa 2 → xóa 2 pod trẻ nhất).

**Câu hỏi 5:** Pod, ReplicaSet, Deployment, Service khác nhau thế nào? Vì sao không gọi thẳng IP pod?

- **Đáp án đầy đủ:** **Pod** — một (vài) container chạy thật, có IP, dùng một lần. **ReplicaSet** — giữ đúng N pod theo một `template`. **Deployment** — quản lý ReplicaSet: đổi template → ReplicaSet mới, rolling update, `rollout undo`. **Service** — tên DNS + ClusterIP cố định, chọn pod theo label, chỉ đưa traffic tới pod Ready, chia tải theo kết nối. Không gọi thẳng IP pod vì IP đổi mỗi khi pod được tạo lại (bước 3: `.7` → `.9`), có nhiều pod cần chia tải, và pod hỏng phải bị loại ra — Service lo cả ba.

**Câu hỏi 6:** Liveness và readiness khác nhau thế nào? Endpoint nào ở TicketHub (#71) nên gắn vào probe nào, vì sao?

- **Đáp án đầy đủ:** **Liveness** hỏi "process có treo không" → lỗi thì **restart container**. **Readiness** hỏi "có nhận traffic được không" → lỗi thì **bỏ pod khỏi Service**, không restart (buổi 73 bước 6: A `0/1`, `RESTARTS 0`; B `RESTARTS 1`). TicketHub: **`/health/live` → livenessProbe** (không kiểm phụ thuộc: DB chết mà restart TicketHub cũng không chữa được, chỉ làm mọi pod restart liên tục); **`/health/ready` → readinessProbe** (kiểm DB, RabbitMQ: DB chết → ngừng nhận request, DB sống lại → tự nhận lại). Lưu ý RabbitMQ chết chỉ `Degraded` = vẫn 200 → pod vẫn nhận traffic (đúng ý: outbox giữ message).

**Câu hỏi 7:** StatefulSet khác Deployment thế nào? Vì sao Postgres dùng StatefulSet + PVC? Production có nên tự chạy Postgres trong cluster không?

- **Bạn trả lời:** nhờ Claude trả lời.
- **Đáp án đầy đủ:** Deployment coi các pod là **giống hệt, thay thế được**: tên hậu tố ngẫu nhiên, tạo / xóa song song, không pod nào có ổ đĩa riêng. StatefulSet cho mỗi pod **danh tính cố định**: tên theo số thứ tự (`db-0`, `db-1`…), tạo lần lượt theo thứ tự, mỗi pod một PVC riêng sinh từ `volumeClaimTemplates` (`pgdata-db-0`) và pod thay thế gắn lại **đúng** PVC đó. Postgres cần dữ liệu sống lâu hơn pod — buổi 109 bước 6: xóa `db-0` → UID đổi, PVC 98 phút tuổi giữ nguyên, sự kiện còn. Production: thường **không** tự chạy — dùng dịch vụ quản lý (Azure Database for PostgreSQL, RDS…) vì sao lưu, nâng cấp, failover, replica khó làm đúng; nếu bắt buộc trong cluster thì dùng operator (CloudNativePG…) chứ không tự viết StatefulSet một bản như buổi này.

**Câu hỏi 8:** Kubernetes không có `depends_on`. TicketHub xử lý thứ tự "database → migration → Api" thế nào? Nêu hai cách khác.

- **Bạn trả lời:** nhờ Claude trả lời.
- **Đáp án đầy đủ:** Kubernetes không chờ thứ tự mà để mọi thứ **tự hội tụ**. TicketHub: (1) migration là **Job** riêng chạy một lần, tự thử lại (`backoffLimit`) nếu DB chưa sẵn; (2) Api có **readiness** `/health/ready` kiểm DB + RabbitMQ → chưa sẵn thì không nhận traffic, liveness `/health/live` không kiểm phụ thuộc nên không bị restart oan; (3) lỗi kết nối lúc đầu thì container chết và được dựng lại. Hai cách khác: **initContainer** trong pod Api (ví dụ chờ `pg_isready`, hoặc chạy luôn migration bundle) — pod chỉ khởi động container chính khi initContainer thành công; hoặc **migrate lúc khởi động** trong code (`MigrateOnStartup` của #72) — đơn giản nhưng nhiều bản sao cùng migrate một lúc dễ đụng nhau. Ngoài ra Helm hook / Argo CD sync wave khi triển khai bằng công cụ.

**Câu hỏi 9:** Muốn chạy TicketHub.Api 3 bản sao, phải kiểm những gì trong code? Kết quả đo chia tải ở bước 5 buổi 109 nói lên điều gì?

- **Bạn trả lời:** nhờ Claude trả lời.
- **Đáp án đầy đủ:** Kiểm mọi **trạng thái nằm trong RAM của một tiến trình**: cache (`IMemoryCache` → Redis), SignalR (cần backplane Redis), job nền (Hangfire trên Postgres — không chạy trùng), giữ vé / tồn kho phải khóa ở DB chứ không lock trong bộ nhớ, outbox / inbox để message không bị xử lý hai lần, khóa Data Protection dùng chung nếu có cookie, rate limiter cục bộ (mỗi bản sao đếm riêng). Migration không chạy lúc khởi động của từng bản sao (đã tách ra Job). Bước 5: tuần tự **30 / 0 / 0**, song song **27 / 21 / 12** (lab 46 / 14 / 0) → Service chia theo **kết nối**, không theo request; gateway giữ keep-alive nên thêm pod chưa chắc chia được tải. Muốn đều phải để gateway thấy từng pod (Service headless + nhiều destination) hoặc dùng service mesh — và phải **đo**, không đoán.

---

## 6. Các buổi trong mục

- [x] **Buổi 72:** ⭐ .NET Aspire: chạy và quan sát hệ nhiều service khi dev (AppHost, dashboard, service discovery) *(xong — mục 2.A–H, 3.A–B, 4.A–G)*
- [x] **Buổi 73:** ⭐ Kubernetes cơ bản: Pod, Deployment, Service, ConfigMap / Secret; chạy 2 service trên cluster local *(xong — mục 2.I–Q, 3.C–D, 4.H–P, 4.W)*
- [x] **Buổi 109:** ⭐ PROJECT: đưa TicketHub lên Kubernetes local và scale *(xong — mục 2.R–X, 3.E–F, 4.H, 4.J, 4.L, 4.Q–X)*
