# Nền tảng chạy: Aspire và Kubernetes — Sổ tay tra cứu (Mục 29)

> **Dùng khi:** cần nhớ lại Aspire AppHost / service discovery, viết manifest Kubernetes (Deployment, Service, ConfigMap / Secret, probe, StatefulSet, Job), tra lệnh `kubectl` / `kind`, chọn Aspire / compose / Kubernetes, ôn phỏng vấn.
> **Phiên bản:** .NET 10 · Aspire 13.6.5 (`Aspire.AppHost.Sdk`, `Aspire.Hosting.PostgreSQL` / `Redis` / `RabbitMQ` / `Seq`) · `CommunityToolkit.Aspire.Hosting.MailPit` 13.6.1 · `Microsoft.Extensions.ServiceDiscovery.Yarp` 10.11.1 · kubectl 1.36 · kind 0.33 (Kubernetes v1.37.0).
> **Bài học đầy đủ + số đo thật:** [README.md](README.md) · **Code thật:** TicketHub — `src/TicketHub.AppHost/AppHost.cs`, `src/Gateway/Program.cs`, thư mục `k8s/`; lab [KubeLab](KubeLab/) (`KubeLab.Quotes`, `KubeLab.Web`, `k8s/`).

## Mục lục

- [0. Tra nhanh](#0-tra-nhanh)
- **Khái niệm — Aspire**
  - [1. Aspire: AppHost, DCP, dashboard](#1-aspire-apphost-dcp-dashboard)
  - [2. Resource, `WithReference` và biến môi trường](#2-resource-withreference-và-biến-môi-trường)
  - [3. Cổng, proxy, telemetry và vòng đời dữ liệu](#3-cổng-proxy-telemetry-và-vòng-đời-dữ-liệu)
  - [4. Service discovery cho YARP](#4-service-discovery-cho-yarp)
- **Khái niệm — Kubernetes**
  - [5. Trạng thái mong muốn và cluster](#5-trạng-thái-mong-muốn-và-cluster)
  - [6. Object, manifest, namespace, label](#6-object-manifest-namespace-label)
  - [7. Pod](#7-pod)
  - [8. Deployment → ReplicaSet → Pod, rollout](#8-deployment--replicaset--pod-rollout)
  - [9. Service, DNS và chia tải theo kết nối](#9-service-dns-và-chia-tải-theo-kết-nối)
  - [10. ConfigMap và Secret](#10-configmap-và-secret)
  - [11. Probe: liveness, readiness, startup](#11-probe-liveness-readiness-startup)
  - [12. StatefulSet và PersistentVolumeClaim](#12-statefulset-và-persistentvolumeclaim)
  - [13. Job và CronJob](#13-job-và-cronjob)
  - [14. Thứ tự khởi động khi không có `depends_on`](#14-thứ-tự-khởi-động-khi-không-có-depends_on)
  - [15. Scale, resources và HPA](#15-scale-resources-và-hpa)
  - [16. Object khác hay được hỏi](#16-object-khác-hay-được-hỏi)
- **Thực hành**
  - [17. AppHost của TicketHub](#17-apphost-của-tickethub)
  - [18. TicketHub: compose → Kubernetes](#18-tickethub-compose--kubernetes)
  - [19. Pod gọi ra máy: `host.docker.internal`](#19-pod-gọi-ra-máy-hostdockerinternal)
  - [20. kind: dựng cluster, nạp image](#20-kind-dựng-cluster-nạp-image)
- **Tra cứu**
  - [21. Aspire, compose hay Kubernetes](#21-aspire-compose-hay-kubernetes)
  - [22. Bảng mặc định hay dùng](#22-bảng-mặc-định-hay-dùng)
  - [23. Lệnh `kubectl`](#23-lệnh-kubectl)
  - [24. Bẫy hay gặp](#24-bẫy-hay-gặp)
  - [25. Câu hỏi phỏng vấn](#25-câu-hỏi-phỏng-vấn)
  - [26. Nguồn](#26-nguồn)

---

## 0. Tra nhanh

| Cần làm gì | Lệnh / API / cú pháp | Xem |
|---|---|---|
| Chạy cả hệ lúc dev | `dotnet run --project src/TicketHub.AppHost` → dashboard `http://localhost:17080` | [1](#1-aspire-apphost-dcp-dashboard) |
| Nối project với DB, giữ key connection string code đang đọc | `.WithReference(db, connectionName: "TicketHub")` | [2](#2-resource-withreference-và-biến-môi-trường) |
| Chờ phụ thuộc healthy (như `depends_on`) | `.WaitFor(db)` | [2](#2-resource-withreference-và-biến-môi-trường) |
| Giữ dữ liệu sau khi dừng AppHost | `.WithDataVolume("tickethub-aspire-pgdata")` | [3](#3-cổng-proxy-telemetry-và-vòng-đời-dữ-liệu) |
| YARP gọi `http://tickethub-api` dưới Aspire | `AddServiceDiscovery()` + `.AddServiceDiscoveryDestinationResolver()` | [4](#4-service-discovery-cho-yarp) |
| Kiểm manifest mà không áp | `kubectl apply --dry-run=server -f file.yaml` | [6](#6-object-manifest-namespace-label) |
| Giữ N bản sao, tự thay pod hỏng | Deployment `replicas: N` | [8](#8-deployment--replicaset--pod-rollout) |
| Quay về bản trước | `kubectl rollout undo deployment/<tên>` | [8](#8-deployment--replicaset--pod-rollout) |
| Địa chỉ cố định cho nhóm pod | Service + `selector` → `http://quotes` | [9](#9-service-dns-và-chia-tải-theo-kết-nối) |
| Gọi Service từ máy local | `kubectl port-forward svc/gateway 5281:8080` (terminal riêng) | [9](#9-service-dns-và-chia-tải-theo-kết-nối) |
| Đổi ConfigMap / Secret cho pod đang chạy | `kubectl rollout restart deployment/<tên>` | [10](#10-configmap-và-secret) |
| Tạo Secret không ghi mật khẩu vào Git | `kubectl create secret generic X --from-file=KEY=path` | [10](#10-configmap-và-secret) |
| Restart khi treo / ngừng nhận traffic khi phụ thuộc chết | `livenessProbe` `/health/live` · `readinessProbe` `/health/ready` | [11](#11-probe-liveness-readiness-startup) |
| Database cần tên + ổ đĩa ổn định | StatefulSet + `volumeClaimTemplates` | [12](#12-statefulset-và-persistentvolumeclaim) |
| Migration chạy một lần | Job `restartPolicy: Never` + `kubectl wait --for=condition=complete` | [13](#13-job-và-cronjob) |
| Tự scale theo CPU | HPA + metrics-server + `resources.requests.cpu` | [15](#15-scale-resources-và-hpa) |
| Pod gọi dịch vụ trên máy Windows | `host.docker.internal` | [19](#19-pod-gọi-ra-máy-hostdockerinternal) |
| Image build xong mà pod `ImagePullBackOff` | `kind load docker-image <img>:v1 --name kubelab` | [20](#20-kind-dựng-cluster-nạp-image) |

---

## 1. Aspire: AppHost, DCP, dashboard

**Là gì** — Aspire (trước đây ".NET Aspire") là công cụ **điều phối lúc dev**: mô tả cả hệ thống bằng C#, một lệnh `dotnet run` chạy hết. Thay "mở 5 terminal + `docker compose up db redis` + nhớ thứ tự". Không thay compose / Kubernetes ở production.

**Sơ đồ**

```mermaid
flowchart LR
    AH[AppHost<br/>AppHost.cs — mô tả hệ thống bằng C#] -->|mô hình resource| DCP[DCP<br/>Developer Control Plane]
    DCP -->|docker run| C[Container<br/>Postgres · Redis · RabbitMQ · Seq · Mailpit]
    DCP -->|dotnet run| P[Process trên máy<br/>tickethub-api · notification · gateway]
    P -->|OTLP| D[Dashboard :17080<br/>resource, console log, trace, metrics]
    AH --> D
```

| Phần | Việc |
|---|---|
| **AppHost** | Project console (`Aspire.AppHost.Sdk`); `AppHost.cs` khai báo resource và quan hệ |
| **DCP** | Tạo container, chạy project thành process, dựng proxy cổng; AppHost dừng → **dọn container** |
| **Dashboard** | Aspire Dashboard + biết resource: trạng thái, biến môi trường, console log từng process, nút dừng / chạy lại |
| **ServiceDefaults** *(không dùng trong TicketHub)* | Project mẫu `AddServiceDefaults()`: OpenTelemetry, health check, service discovery, resilience cho `HttpClient` — TicketHub đã tự có từ #71 |

**Lưu ý**
- Aspire có thể **xuất** mô hình ra compose / Kubernetes / Azure (`aspire publish`, `aspire deploy`) — bài học không dùng *(không thử)*.
- Cảnh báo `ASPIRE010` (`AspireUseCliBundle=false`) khi chạy bằng `dotnet run` thay vì Aspire CLI: vô hại, TicketHub tắt bằng `NoWarn`.

→ README [2.A](README.md#a-aspire-là-gì-buổi-72)

## 2. Resource, `WithReference` và biến môi trường

**Cú pháp**

```csharp
var builder = DistributedApplication.CreateBuilder(args);

var postgres = builder.AddPostgres("postgres").WithDataVolume("tickethub-aspire-pgdata");
var tickethubDb = postgres.AddDatabase("tickethub-db", "tickethub");   // tên resource, tên database thật
var redis = builder.AddRedis("Redis");
var rabbitMq = builder.AddRabbitMQ("RabbitMq").WithManagementPlugin();

var api = builder.AddProject<Projects.TicketHub_Api>("tickethub-api")  // Projects.* sinh từ ProjectReference
    .WithReference(tickethubDb, connectionName: "TicketHub")
    .WithReference(redis)
    .WithReference(rabbitMq)
    .WithEnvironment("Database__MigrateOnStartup", "true")
    .WaitFor(tickethubDb).WaitFor(redis).WaitFor(rabbitMq);

builder.Build().Run();
```

| API | Làm gì |
|---|---|
| `AddPostgres` / `AddRedis` / `AddRabbitMQ` / `AddSeq` / `AddMailPit` | Container hạ tầng, mật khẩu tự sinh |
| `AddDatabase("tên-resource", "tên-db")` | Database trong Postgres (Aspire tự `CREATE DATABASE`) |
| `AddProject<Projects.X>("tên")` | Chạy project .NET thành **process** trên máy |
| `WithReference(r)` | Đặt biến môi trường chứa thông tin kết nối tới `r` + vẽ quan hệ trên dashboard |
| `WithReference(r, connectionName: "X")` | Như trên nhưng key là `ConnectionStrings__X` (tách tên resource khỏi tên connection) |
| `WaitFor(r)` | Chỉ chạy khi `r` **healthy** = `depends_on: service_healthy` |
| `WithEnvironment("KEY", giá trị / endpoint)` | Biến tự đặt cho config không theo quy ước (Seq, SMTP) |
| `GetEndpoint("http")` / `.Property(EndpointProperty.Port)` | **Endpoint expression**: giá trị chỉ biết lúc chạy (URL Seq, cổng SMTP Mailpit) |
| `WithDataVolume("tên")` | Volume có tên → dữ liệu còn sau khi dừng |

**Ví dụ** — biến Aspire đặt cho `tickethub-api` (đã thử, mật khẩu che):

```text
ConnectionStrings__TicketHub = Host=localhost;Port=57399;Username=postgres;Password=***;Database=tickethub
ConnectionStrings__Redis = localhost:57396,password=***
ConnectionStrings__RabbitMq = amqp://guest:***@localhost:57397
ASPNETCORE_URLS = http://localhost:23691      ← cổng ngẫu nhiên, DCP proxy ở 5200 (launchSettings)
OTEL_EXPORTER_OTLP_ENDPOINT = http://localhost:5396
OTEL_SERVICE_NAME = tickethub-api
OTEL_METRIC_EXPORT_INTERVAL = 1000            ← metrics mỗi 1 giây (mặc định 60)
OTEL_BSP_SCHEDULE_DELAY = 1000
OTEL_TRACES_SAMPLER = always_on
```

**Lưu ý**
- App **không biết** mình chạy dưới Aspire: `ConnectionStrings__X` → `GetConnectionString("X")`, biến môi trường đè `appsettings.Development.json` (`__` = `:`).
- Tên resource **duy nhất, không phân biệt hoa thường, không phân biệt loại** → database `Notification` + project `notification` văng ngay (`Cannot add resource of type 'ProjectResource' with name 'notification' … Resource names are case-insensitive.`). Đặt `notification-db` + `connectionName: "Notification"`.
- Serilog sink Seq: `WithEnvironment("Serilog__WriteTo__2__Args__serverUrl", seq.GetEndpoint("http"))` — chỉ số `WriteTo` phải khớp thứ tự sink trong appsettings (TicketHub `2`, Notification / Gateway `1`).

→ README [2.B](README.md#b-resource-và-mô-hình-buổi-72), [2.C](README.md#c-withreference--biến-môi-trường-buổi-72)

## 3. Cổng, proxy, telemetry và vòng đời dữ liệu

**Cổng và proxy**
- Project giữ cổng trong `launchSettings.json` (Api 5200, Gateway 5270, Notification 5300 + 5301): **DCP** nghe ở cổng đó rồi chuyển vào process chạy ở cổng ngẫu nhiên (`ASPNETCORE_URLS`).
- Container: cổng **ngẫu nhiên** trên máy (`127.0.0.1:57408->5432`) → không đụng 5432 / 6379 / 5672 của compose. Cổng **project** thì có thể trùng container compose → `docker compose stop` trước.
- AppHost chạy profile `http` → mỗi project chạy profile cùng tên trong `launchSettings.json` của nó *(theo tài liệu Aspire)*.

**Telemetry** — Aspire đặt `OTEL_EXPORTER_OTLP_ENDPOINT` → `AddOtlpExporter()` (#71) tự gửi về dashboard. Đã thử: trace thanh toán **18 span** `gateway` → `tickethub-api` → `notification`, không sửa dòng OpenTelemetry nào; metrics hiện gần như ngay (1 giây thay 60 giây). Tên trên Traces / Metrics là `service.name` do code đặt (`AddService("tickethub-api")`) → đặt **tên resource trùng** service name, nếu không dashboard tách hai mục.

**Vòng đời khi Ctrl+C AppHost**

| | Kết quả (đã thử) |
|---|---|
| Container | **Bị xóa** (khác `docker compose stop`: giữ container) |
| Volume có tên (`WithDataVolume("…")`) | **Còn** → chạy lại thấy dữ liệu cũ (sự kiện `LAB72 Concert` còn) |
| Mật khẩu tự sinh | Lưu ở **user-secrets của AppHost** (`Parameters:postgres-password`) → volume cũ mở được |
| Redis, RabbitMQ không volume | Mất (dev chấp nhận được) |
| Database mới | **Rỗng** → cần migration lúc khởi động (`Database__MigrateOnStartup=true`) |

**Lưu ý** — Thiếu cờ migration: `/health/ready` vẫn **Healthy** (chỉ kiểm kết nối, `AddDbContextCheck` = `CanConnect`) nhưng `/api/events` → **500** `42P01: relation "events.events" does not exist`.

→ README [2.D](README.md#d-cổng-và-proxy-buổi-72), [2.F](README.md#f-telemetry-trên-dashboard-buổi-72), [2.G](README.md#g-vòng-đời-và-dữ-liệu-buổi-72)

## 4. Service discovery cho YARP

**Là gì** — Dưới Aspire, project chạy trên máy với cổng ngẫu nhiên, không có DNS mạng Docker. Tên logic `http://tickethub-api` được tra trong **cấu hình** `services__tickethub-api__http__0` (biến do `WithReference(api)` đặt).

**Cú pháp**

```csharp
// Gateway/Program.cs
builder.Services.AddServiceDiscovery();
builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"))
    .AddServiceDiscoveryDestinationResolver();   // "http://tickethub-api" → địa chỉ thật lúc chạy

// AppHost.cs
builder.AddProject<Projects.TicketHub_Gateway>("gateway")
    .WithReference(api)                          // → services__tickethub-api__http__0
    .WithEnvironment("ReverseProxy__Clusters__tickethub__Destinations__api__Address", "http://tickethub-api")
    .WaitFor(api);
```

**Sơ đồ**

```mermaid
flowchart LR
    G[Gateway YARP<br/>Address http://tickethub-api] --> R[ServiceDiscovery resolver]
    R -->|tra cấu hình| CFG["services:tickethub-api:http:0<br/>(biến do WithReference đặt)"]
    CFG --> A[http://localhost:5200<br/>proxy DCP → tickethub-api]
```

| | Compose | Aspire |
|---|---|---|
| Tìm service | **DNS** của network Docker (`http://api:8080`) | Tra **cấu hình** `services__<tên>__<scheme>__<i>` |
| Không có biến `services__…` | — | Resolver giữ nguyên địa chỉ → compose vẫn chạy |
| Thiếu resolver | — | YARP gửi tới host `tickethub-api` → lỗi phân giải tên → 502 |

**Ví dụ** — `GET :5270/api/events` qua gateway → **200** (đã thử).

→ README [2.E](README.md#e-service-discovery-cho-yarp-buổi-72)

---

## 5. Trạng thái mong muốn và cluster

**Là gì**
- **Declarative**: bạn ghi **trạng thái mong muốn** (`spec`: "3 pod Quotes image v1"), lưu trong etcd.
- **Controller** chạy **vòng lặp đối chiếu** (reconcile loop) mãi: so thật với mong muốn → thiếu pod thì tạo, thừa thì xóa, image khác thì thay dần.
- Không ra lệnh "khởi động lại pod X" — sửa mong muốn, hoặc xóa pod để controller bù.

**Sơ đồ**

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
| **API server** | Cửa vào duy nhất, mọi thành phần nói chuyện qua nó |
| **etcd** | Kho key-value lưu mọi object (mong muốn + thật) |
| **Scheduler** | Chọn node cho pod mới (theo `requests`, affinity, taint…) |
| **Controller manager** | Chạy các controller (Deployment, ReplicaSet, Job…) |
| **kubelet** (mỗi node) | Bảo container runtime chạy pod, chạy probe, báo trạng thái |
| **kube-proxy** (mỗi node) | Dựng luật mạng: IP Service → các pod |
| **CoreDNS** | DNS trong cluster (`nameserver 10.96.0.10` trong pod) |

**kind** = Kubernetes IN Docker: mỗi node là một container Docker (`kubelab-control-plane`) có containerd riêng. Cluster một node: control plane kiêm node chạy pod.

→ README [2.I](README.md#i-vì-sao-cần-kubernetes-buổi-73), [2.J](README.md#j-cluster-gồm-gì-buổi-73)

## 6. Object, manifest, namespace, label

**Cú pháp**

```yaml
apiVersion: apps/v1      # Pod / Service / ConfigMap / Secret: v1 · Deployment / StatefulSet: apps/v1 · Job / CronJob: batch/v1
kind: Deployment
metadata:
  name: quotes
  namespace: kubelab
  labels:
    app: quotes
spec:                    # trạng thái MONG MUỐN (bạn viết)
  ...
# status:                # trạng thái THẬT (Kubernetes ghi, bạn chỉ đọc)
```

- `kubectl apply -f file.yaml` — idempotent, chạy lại chỉ áp phần khác. Kiểm trước: `kubectl apply --dry-run=server -f …` (bắt cả lỗi YAML lẫn lỗi schema `strict decoding error: unknown field …`).
- **Namespace** — ngăn tên riêng (`kubelab`, `tickethub`); xóa namespace = xóa mọi thứ bên trong (kể cả PVC).
- **Label** `app: quotes` + **selector** — Deployment, Service tìm pod **bằng label**, không bằng tên.
- Tên object không chứa `/`: `job/migrate` là cú pháp **loại/tên** của lệnh kubectl, trong manifest chỉ ghi `migrate`.
- Tra trường: `kubectl explain deployment.spec.strategy`.

→ README [2.K](README.md#k-object-và-manifest-buổi-73)

## 7. Pod

**Là gì** — Đơn vị nhỏ nhất: một (vài) container **chung một IP**, chung vòng đời. Pod là thứ dùng một lần — không tạo trực tiếp ngoài lúc học.

**Cú pháp**

```yaml
apiVersion: v1
kind: Pod
metadata:
  name: quotes-solo
  namespace: kubelab
  labels:
    app: quotes
spec:
  containers:
    - name: quotes
      image: kubelab-quotes:v1
      ports:
        - containerPort: 8080   # image aspnet đặt sẵn ASPNETCORE_HTTP_PORTS=8080
```

**Ví dụ** (đã thử)

| Sự kiện | Kết quả |
|---|---|
| Process trong container chết (`exec … kill 1`) | `0/1 Error` → ~1 giây sau `1/1 Running`, `RESTARTS 1`, **cùng tên, cùng IP** (`restartPolicy: Always`) |
| `kubectl delete pod` (pod đơn lẻ) | **Mất hẳn** — `No resources found` |
| Gọi IP pod `10.244.x.x` từ Windows | Không được — mạng pod nằm trong cluster; dùng `port-forward` / Service |

**Lưu ý**
- Không ai đặt `ASPNETCORE_ENVIRONMENT` → pod chạy `Production` (không có endpoint `/api/dev/...`).
- Trạng thái hay gặp: `ImagePullBackOff` (không kéo được image) · `CrashLoopBackOff` / `Error` (container chết, kubelet chờ tăng dần 10s → … tối đa 5 phút) · `0/1 Running` (readiness lỗi) · `Completed` (Job xong).

→ README [2.L](README.md#l-pod-buổi-73)

## 8. Deployment → ReplicaSet → Pod, rollout

**Là gì** — **ReplicaSet** giữ đúng N pod khớp selector; **Deployment** quản lý ReplicaSet. Đổi `template` (image, env, probe) → ReplicaSet **mới**, rolling update, cái cũ giữ 0 pod để `rollout undo`.

**Sơ đồ** (đã thử: thêm `envFrom` → ReplicaSet mới)

```mermaid
flowchart LR
    D[Deployment quotes<br/>replicas: 3, template] --> RS1[ReplicaSet quotes-66cdfc7cc4<br/>template cũ: 0 pod]
    D --> RS2[ReplicaSet quotes-6b94d49fcf<br/>template mới: 3 pod]
    RS2 --> P1[Pod quotes-6b94d49fcf-kcdvf]
    RS2 --> P2[Pod ...]
    RS2 --> P3[Pod ...]
```

**Cú pháp**

```yaml
apiVersion: apps/v1
kind: Deployment
metadata:
  name: quotes
  namespace: kubelab
spec:
  replicas: 3
  # strategy: RollingUpdate, maxSurge 25%, maxUnavailable 25% (mặc định)
  selector:
    matchLabels:
      app: quotes           # PHẢI khớp template.metadata.labels, không thì API server từ chối
  template:
    metadata:
      labels:
        app: quotes
    spec:
      containers:
        - name: quotes
          image: kubelab-quotes:v1
          ports:
            - containerPort: 8080
```

**Ví dụ** (đã thử)
- Tên pod = `<deployment>-<hash template>-<ngẫu nhiên>`; cùng template → cùng hash (`66cdfc7cc4` trùng giữa hai cluster).
- Xóa 1 trong 3 pod → ngay lập tức vẫn 3 pod, pod bù **tên mới, IP mới** (`.7` → `.9`) — ReplicaSet không "hồi sinh", chỉ đếm "có 2, cần 3".
- `scale 5` rồi `scale 3` → hai pod **mới nhất** bị `Terminating`, ba pod cũ giữ nguyên.
- Rollout **vẫn rơi request** (gọi 60 lần mỗi 0,2 giây): **3 / 60 lỗi** không probe, **2 / 60** có readiness.

| Việc | Lệnh |
|---|---|
| Chờ rollout xong | `kubectl -n kubelab rollout status deployment/quotes` |
| Tạo lại mọi pod (nạp lại config, image cùng tag) | `kubectl -n kubelab rollout restart deployment/quotes` |
| Lịch sử / quay về bản trước | `rollout history deployment/quotes` · `rollout undo deployment/quotes` |
| Đổi số bản sao | `kubectl -n kubelab scale deployment/quotes --replicas=5` |

**Lưu ý**
- Rơi request khi rollout: pod cũ nhận SIGTERM và tắt trong khi kube-proxy chưa kịp gỡ IP *(suy luận)*. Hướng xử lý: `lifecycle.preStop` chờ vài giây, graceful shutdown trong `terminationGracePeriodSeconds` (mặc định 30), client retry *(chưa thử)*.
- Chiến lược khác: `Recreate` (xóa hết rồi tạo mới — có downtime). Blue/green, canary cần công cụ thêm (hai Deployment + đổi selector, Argo Rollouts, service mesh).

→ README [2.M](README.md#m-deployment--replicaset--pod-buổi-73), bẫy [4.P](README.md#p-rollout-vẫn-rơi-vài-request-buổi-73)

## 9. Service, DNS và chia tải theo kết nối

**Là gì** — IP pod đổi liên tục → **Service** cho một địa chỉ cố định: ClusterIP (`10.96.x.x`) + tên DNS `quotes` (cùng namespace) / `quotes.kubelab.svc.cluster.local`.

**Cú pháp**

```yaml
apiVersion: v1
kind: Service
metadata:
  name: quotes
  namespace: kubelab
spec:
  selector:
    app: quotes
  ports:
    - port: 80          # client gọi http://quotes:80
      targetPort: 8080  # cổng container
```

**Sơ đồ**

```mermaid
flowchart LR
    W[Pod web<br/>HttpClient keep-alive] -->|http://quotes| S[Service quotes<br/>ClusterIP 10.96.x.x]
    S --> ES[EndpointSlice<br/>chỉ pod Ready]
    ES --> Q1[Pod quotes A]
    ES -.-> Q2[Pod quotes B]
    ES -.-> Q3[Pod quotes C]
```

| Loại Service | Dùng khi |
|---|---|
| **ClusterIP** (mặc định) | Gọi trong cluster |
| **NodePort** | Mở một cổng (mặc định dải 30000–32767) trên mọi node |
| **LoadBalancer** | Xin IP ngoài từ cloud |
| **Headless** (`clusterIP: None`) | DNS trả thẳng IP từng pod — client / gateway tự chia; StatefulSet dùng để có `db-0.db` |
| **ExternalName** | Tên DNS trỏ ra dịch vụ ngoài cluster |
| Máy local | `kubectl port-forward svc/<tên> <cổng máy>:<cổng svc>` |

**Ví dụ** — số đo thật trên 3 pod

| Kiểu gọi | Kết quả | Vì sao |
|---|---|---|
| Web `/spread?n=30` (một `HttpClient`) | **30 / 0 / 0** | Một kết nối keep-alive |
| `curl` 30 lần từ pod (mỗi lần kết nối mới) | **12 / 6 / 12** (lab: 13 / 7 / 10) | Mỗi kết nối chọn lại pod |
| `port-forward svc/quotes`, 15 lần `Connection: close` | 15 vào **một** pod | port-forward chọn một pod lúc mở |
| TicketHub: 30 request tuần tự qua gateway YARP | **30 / 0 / 0** | YARP giữ keep-alive tới `http://api:8080` |
| TicketHub: 3 × 20 request song song | **27 / 21 / 12** (lab: **46 / 14 / 0**) | YARP mở thêm kết nối khi bận, mỗi kết nối gán pod ngẫu nhiên |

**Lưu ý**
- **kube-proxy chia theo kết nối TCP**, không theo request: chọn pod **lúc mở kết nối**. Muốn chia đều theo request: client / gateway tự thấy từng pod (headless + nhiều destination) hoặc service mesh / proxy L7.
- Danh sách pod nằm trong **EndpointSlice**; chỉ pod **Ready** nhận traffic. Sai selector → không lỗi, chỉ EndpointSlice rỗng.
- DNS: `/etc/resolv.conf` của pod có `search kubelab.svc.cluster.local svc.cluster.local …`, `nameserver 10.96.0.10` → tên ngắn `quotes` thành tên đầy đủ.
- Giống compose: tên service = host. Khác: phía sau nhiều pod, có chia tải, pod hỏng bị loại.

→ README [2.N](README.md#n-service-buổi-73), [2.X](README.md#x-chia-tải-và-hpa-buổi-109)

## 10. ConfigMap và Secret

**Là gì** — Tách cấu hình khỏi image (như `environment:` / `secrets:` của compose). ConfigMap: key/value thường; Secret: key/value nhạy cảm. Key `Quotes__Greeting` → biến môi trường → .NET đọc `Quotes:Greeting`.

**Cú pháp**

```yaml
apiVersion: v1
kind: ConfigMap
metadata:
  name: quotes-config
  namespace: kubelab
data:
  Quotes__Greeting: "Xin chào từ ConfigMap"
---
apiVersion: v1
kind: Secret
metadata:
  name: quotes-secret
  namespace: kubelab
stringData:                 # Kubernetes tự base64 vào data
  Quotes__ApiKey: "***"
```

```yaml
# Trong container:
envFrom:                    # cả ConfigMap / Secret thành biến môi trường
  - configMapRef:
      name: quotes-config
  - secretRef:
      name: quotes-secret
env:                        # lấy một key
  - name: ConnectionStrings__TicketHub
    valueFrom:
      secretKeyRef:
        name: tickethub-secrets
        key: ConnectionStrings__TicketHub
```

Secret tạo **từ file** (không ghi YAML có mật khẩu vào Git):

```powershell
kubectl -n tickethub create secret generic tickethub-secrets `
  --from-file=ConnectionStrings__TicketHub=secrets/tickethub_connection.txt `
  --from-file=ConnectionStrings__Notification=secrets/notification_connection.txt `
  --from-file=POSTGRES_PASSWORD=secrets/postgres_password.txt
```

**Ví dụ** (đã thử)
- Thêm `envFrom` → ReplicaSet mới; pod trả `"greeting":"Xin chào từ ConfigMap","apiKeyLength":14`.
- `kubectl patch configmap … Quotes__Greeting=Loi chao MOI` → pod vẫn trả lời chào **cũ**; `rollout restart` → lời chào mới.
- `kubectl get secret … -o jsonpath='{.data.Quotes__ApiKey}'` → chuỗi base64, `base64 -d` ra nguyên khóa.

| Điều cần nhớ | Chi tiết |
|---|---|
| Secret chỉ là **base64** | Không phải mật mã. Bảo vệ thật: RBAC, mã hóa etcd (encryption at rest), Vault / Key Vault (External Secrets, CSI driver) |
| Đổi ConfigMap / Secret | Biến môi trường đọc lúc container khởi động → `kubectl rollout restart deployment/<tên>` |
| Gắn dạng file (volume) | File cập nhật sau ít phút (trừ `subPath`), app vẫn phải tự đọc lại (`reloadOnChange`) |
| `value: tickethub-secrets` | Gán **nguyên chuỗi tên Secret** — phải dùng `valueFrom.secretKeyRef` |
| File có xuống dòng cuối | Giá trị cũng có → mật khẩu sai |

→ README [2.O](README.md#o-configmap-và-secret-buổi-73), [2.V](README.md#v-secret-từ-file-buổi-109)

## 11. Probe: liveness, readiness, startup

**Là gì** — kubelet gọi định kỳ endpoint health của container.

| Probe | Hỏi | Lỗi thì | TicketHub (#71) |
|---|---|---|---|
| **livenessProbe** | Process còn sống / treo? | **Restart container** (cùng pod, `RESTARTS` +1) | `/health/live` — không kiểm phụ thuộc |
| **readinessProbe** | Nhận traffic được chưa? | **Bỏ khỏi Service** (không restart); khỏi thì vào lại | `/health/ready` — kiểm DB, RabbitMQ |
| **startupProbe** | Khởi động xong chưa? | Chưa xong thì hoãn hai probe trên; quá ngưỡng → restart | — |

Kiểu probe: `httpGet` (200–399 là đạt), `tcpSocket`, `exec` (lệnh trong container, exit 0), `grpc`.

**Cú pháp**

```yaml
livenessProbe:
  httpGet:
    path: /health/live
    port: 8080
  periodSeconds: 5
  failureThreshold: 3       # 3 lần × 5 giây → restart
readinessProbe:
  httpGet:
    path: /health/ready
    port: 8080
  periodSeconds: 5
  failureThreshold: 1
  # initialDelaySeconds: 15 — cho probe có tác dụng phụ (rabbitmq-diagnostics)
```

**Sơ đồ**

```mermaid
flowchart LR
    K[kubelet] -->|liveness| L["/health/live"]
    K -->|readiness| R["/health/ready"]
    L -- fail --> RS[Restart container<br/>RESTARTS +1, cùng tên]
    R -- fail --> OUT[EndpointSlice ready=false<br/>không nhận traffic, 0/1]
```

**Ví dụ** (đã thử) — pod A `ready/false` → `0/1`, `RESTARTS 0` mãi, 20 request chia cho hai pod còn lại (`7 / 13`), không tự trở lại vì cờ vẫn false. Pod B `live/false` → sau ~11–15 giây `Liveness probe failed: HTTP probe failed with statuscode: 503` → `RESTARTS 1`. Ngay lúc B vừa restart: A và B cùng `0/1` → **20 / 20** vào pod còn lại.

**Lưu ý**
- Liveness kiểm DB = DB chết thì **mọi** pod restart vô ích → phụ thuộc chỉ để ở readiness.
- RabbitMQ chết chỉ `Degraded` = `/health/ready` vẫn 200 → pod vẫn nhận traffic (đúng ý: outbox giữ message).
- Probe là tiến trình chạy **trong** container → có thể gây tác dụng phụ (`rabbitmq-diagnostics` chạy bằng root sinh cookie → `eacces`).
- Mặc định nếu không ghi: xem [22](#22-bảng-mặc-định-hay-dùng).

→ README [2.P](README.md#p-probe-liveness-và-readiness-buổi-73)

## 12. StatefulSet và PersistentVolumeClaim

**Là gì** — Database cần **tên ổn định** và **ổ đĩa đi theo nó**. **PVC** = "xin ổ 1Gi" → cluster cấp **PV** qua **StorageClass** (kind: `standard`). **StatefulSet** = như Deployment nhưng pod tên theo số thứ tự, mỗi pod một PVC riêng.

**Cú pháp**

```yaml
apiVersion: apps/v1
kind: StatefulSet
metadata:
  name: db
  namespace: tickethub
spec:
  serviceName: db
  replicas: 1
  selector:
    matchLabels:
      app: db
  template:                 # ngang hàng selector
    metadata:
      labels:
        app: db
    spec:
      containers:
        - name: postgres
          image: postgres:18-alpine
          env:
            - name: POSTGRES_PASSWORD
              valueFrom:
                secretKeyRef:
                  name: tickethub-secrets
                  key: POSTGRES_PASSWORD
          volumeMounts:
            - name: pgdata
              mountPath: /var/lib/postgresql   # Postgres 18: thư mục cha, như compose
  volumeClaimTemplates:     # ngang hàng template
    - metadata:
        name: pgdata
      spec:
        accessModes: ["ReadWriteOnce"]
        resources:
          requests:
            storage: 1Gi
---
apiVersion: v1              # Service là object riêng
kind: Service
metadata:
  name: db
  namespace: tickethub
spec:
  selector:
    app: db
  ports:
    - port: 5432
```

| | Deployment | StatefulSet |
|---|---|---|
| Tên pod | `api-<hash>-<ngẫu nhiên>` | `db-0`, `db-1`… — số thứ tự là **vị trí**, không phải bộ đếm |
| Pod thay thế | Tên mới, IP mới | **Vẫn `db-0`**, UID mới |
| Ổ đĩa | Không có riêng | Mỗi pod một PVC từ `volumeClaimTemplates`: `<template>-<pod>` = `pgdata-db-0` |
| Tạo / xóa | Song song | Lần lượt theo thứ tự |
| Hợp với | App stateless (Api, Gateway) | Database, broker cần danh tính + dữ liệu |

**Ví dụ** (đã thử) — `persistentvolumeclaim/pgdata-db-0 Bound 1Gi RWO standard`. Xóa `db-0` → UID `17d96094…` → `7cb603df…`, PVC vẫn tuổi 98 phút, sự kiện còn (`totalCount 1`); trong lúc đó API trả `500 500` (lab: `503 503`) ~4–5 giây.

**Lưu ý**
- Xóa StatefulSet **không** xóa PVC; xóa namespace thì có.
- Production: dùng Postgres được quản lý (Azure Database for PostgreSQL, RDS) hoặc operator (CloudNativePG…) — sao lưu, failover, replica khó tự làm đúng.

→ README [2.S](README.md#s-statefulset-và-persistentvolumeclaim-buổi-109)

## 13. Job và CronJob

**Là gì** — **Job** chạy pod **tới khi thành công** rồi dừng (Deployment thì chạy mãi). TicketHub dùng cho migration bundle. **CronJob** tạo Job theo lịch cron (`schedule: "0 2 * * *"`) *(lý thuyết, chưa thử)*.

**Cú pháp**

```yaml
apiVersion: batch/v1
kind: Job
metadata:
  name: migrate             # không phải "job/migrate"
  namespace: tickethub
spec:
  backoffLimit: 4           # 4 lần thử lại = tổng 5 lần chạy (mặc định 6)
  template:
    spec:
      restartPolicy: Never  # mỗi lần thử một pod mới
      containers:
        - name: migrate
          image: tickethub-migrate:v1
          envFrom:
            - configMapRef:
                name: tickethub-config   # bundle chạy Program.cs của Api → cần đủ config
          env:
            - name: ConnectionStrings__TicketHub
              valueFrom:
                secretKeyRef:
                  name: tickethub-secrets
                  key: ConnectionStrings__TicketHub
```

| | `restartPolicy: Never` | `restartPolicy: OnFailure` |
|---|---|---|
| Lần thử sau | **Pod mới** (pod cũ giữ ở `Error` để đọc log) | Chạy lại container trong pod cũ |

**Ví dụ** (đã thử)
- Thiếu `envFrom` ConfigMap → 5 pod `Error`, chờ tăng dần, Job `Failed` sau ~3 phút.
- Đủ config: `Complete 1/1` trong **8 giây** (lab 9 giây), pod `Completed` với READY `0/1` (bình thường), log `Done.` ×3.

```powershell
kubectl -n tickethub wait --for=condition=complete job/migrate --timeout=180s
kubectl -n tickethub logs job/migrate
```

**Lưu ý**
- Chờ giữa các lần thử tăng dần 10s → 20s → 40s… (tối đa 6 phút).
- `spec.template` của Job không sửa được → chạy lại = xóa rồi tạo lại. `ttlSecondsAfterFinished` để tự dọn Job đã xong.
- Cảnh báo `Cannot load library libgssapi_krb5.so.2` (Npgsql trên Alpine) là vô hại.

→ README [2.T](README.md#t-job-buổi-109)

## 14. Thứ tự khởi động khi không có `depends_on`

**Là gì** — Kubernetes không "chờ service kia healthy". Hệ thống **tự hội tụ**.

**Sơ đồ**

```mermaid
flowchart LR
    DB[StatefulSet db<br/>chờ Ready] --> J[Job migrate<br/>thử lại theo backoffLimit]
    J -->|Complete| A[Deployment api<br/>readiness /health/ready]
    A --> G[Deployment gateway]
```

| Cách | Ý |
|---|---|
| App tự chịu lỗi | Lỗi lúc khởi động → container chết → kubelet chạy lại (backoff); readiness 503 tới khi phụ thuộc lên |
| Người / script chạy theo thứ tự | Chờ `db` Ready → apply Job → `kubectl wait` Job → apply Api (cách của buổi 109) |
| `initContainers` | Chờ (`pg_isready`) / chạy migration trước khi container chính chạy |
| Migrate lúc khởi động | `MigrateOnStartup` (#72) — đơn giản, nhưng nhiều bản sao migrate cùng lúc dễ đụng nhau |
| Công cụ triển khai | Helm hook, Argo CD sync wave |

→ README [2.U](README.md#u-không-có-depends_on-buổi-109)

## 15. Scale, resources và HPA

**Là gì** — `kubectl scale deployment/api --replicas=3` thì dễ; chạy **đúng** khi app **stateless** — trạng thái nằm ngoài process.

| Trạng thái | TicketHub để ở | Nhiều bản sao |
|---|---|---|
| Dữ liệu | Postgres | ✓ |
| Cache | Redis (`IDistributedCache`) | ✓ — cùng một cache |
| SignalR | Redis backplane | ✓ — client nối pod A vẫn nhận tin pod B phát |
| Job nền | Hangfire trên Postgres | ✓ — mỗi job một server nhận |
| Outbox | MassTransit EF Outbox | ✓ |
| Rate limit gateway | **Bộ nhớ** từng gateway | ✗ *(suy luận: 2 gateway → giới hạn ×2)* |
| Migration | Job riêng, không chạy ở từng bản sao | ✓ |

Thêm khi tự kiểm app: giữ vé / tồn kho khóa ở DB (không lock trong RAM), khóa Data Protection dùng chung nếu có cookie.

**Resources** *(lý thuyết)*

```yaml
resources:
  requests:            # scheduler dùng để xếp pod; HPA tính % trên con số này
    cpu: 100m
    memory: 128Mi
  limits:              # CPU vượt → bị bóp (throttle); memory vượt → OOMKilled
    memory: 256Mi
```

QoS: `Guaranteed` (requests = limits mọi container) · `Burstable` · `BestEffort` (không khai gì — bị đuổi trước khi node thiếu bộ nhớ).

**HPA** (HorizontalPodAutoscaler) — controller tự đổi `replicas` theo CPU / bộ nhớ đọc từ **metrics-server** (Metrics API); pod phải khai `resources.requests.cpu` thì mới tính được %.

```powershell
kubectl -n tickethub autoscale deployment api --cpu-percent=50 --min=1 --max=5   # bản mới cảnh báo: dùng --cpu=50%
kubectl -n tickethub get hpa -w
```

**Ví dụ** (đã thử — chỉ phần thiếu metrics-server)
- `kubectl top pods` → `error: Metrics API not available`; HPA vẫn tạo được; `TARGETS cpu: <unknown>/50%`, `ScalingActive False … FailedGetResourceMetric`, event lặp mỗi 15 giây.
- Deployment giữ nguyên 3/3 (không đụng `replicas`, không tự hạ về `min`). Lỗi chỉ thấy trong `describe` / event.
- **Tự scale theo tải: CHƯA kiểm chứng** (cần metrics-server + `--kubelet-insecure-tls` trên kind + `resources.requests.cpu`).

**Lưu ý** — Thêm pod chưa chắc chia được tải: Service chia theo kết nối ([9](#9-service-dns-và-chia-tải-theo-kết-nối)). Phải đo.

→ README [2.W](README.md#w-scale-cần-gì-để-chạy-nhiều-bản-sao-buổi-109), [2.X](README.md#x-chia-tải-và-hpa-buổi-109)

## 16. Object khác hay được hỏi

*(Lý thuyết bổ sung — không có trong bài thực hành.)*

| Object / công cụ | Là gì |
|---|---|
| **Ingress** + Ingress controller | Định tuyến HTTP(S) từ ngoài vào Service theo host / path, kết thúc TLS. Chỉ là luật — cần controller (NGINX, Traefik…) |
| **Gateway API** | API kế nhiệm Ingress (`GatewayClass`, `Gateway`, `HTTPRoute`), tách vai hạ tầng / ứng dụng |
| **DaemonSet** | Mỗi node một pod (agent log, monitoring, CNI) |
| **CronJob** | Tạo Job theo lịch |
| **PodDisruptionBudget** | Giới hạn số pod bị gián đoạn cùng lúc khi bảo trì node (`minAvailable`) |
| **RBAC** (`Role`, `RoleBinding`, `ServiceAccount`) | Ai được làm gì trên object nào — cách bảo vệ Secret thật |
| **NetworkPolicy** | Tường lửa giữa các pod (cần CNI hỗ trợ) |
| **Helm** / **Kustomize** | Đóng gói / tham số hóa manifest cho nhiều môi trường |
| **Operator** | Controller tự viết cho một loại ứng dụng (CloudNativePG cho Postgres) |
| **Service mesh** (Istio, Linkerd) | Sidecar / proxy L7: chia tải theo request, mTLS, retry, telemetry |

---

## 17. AppHost của TicketHub

```csharp
var builder = DistributedApplication.CreateBuilder(args);

var postgres = builder.AddPostgres("postgres").WithDataVolume("tickethub-aspire-pgdata");
var tickethubDb = postgres.AddDatabase("tickethub-db", "tickethub");
var notificationDb = postgres.AddDatabase("notification-db", "tickethub_notification");
var redis = builder.AddRedis("Redis");
var rabbitMq = builder.AddRabbitMQ("RabbitMq").WithManagementPlugin();
var seq = builder.AddSeq("seq");
var mailpit = builder.AddMailPit("mailpit");

var api = builder.AddProject<Projects.TicketHub_Api>("tickethub-api")
    .WithReference(tickethubDb, connectionName: "TicketHub")
    .WithReference(redis)
    .WithReference(rabbitMq)
    .WithEnvironment("Database__MigrateOnStartup", "true")
    .WithEnvironment("Serilog__WriteTo__2__Args__serverUrl", seq.GetEndpoint("http"))
    .WaitFor(tickethubDb).WaitFor(redis).WaitFor(rabbitMq);

builder.AddProject<Projects.TicketHub_Notification_Api>("notification")
    .WithReference(notificationDb, connectionName: "Notification")
    .WithReference(rabbitMq)
    .WithEnvironment("Smtp__Host", mailpit.GetEndpoint("smtp").Property(EndpointProperty.Host))
    .WithEnvironment("Smtp__Port", mailpit.GetEndpoint("smtp").Property(EndpointProperty.Port))
    .WithEnvironment("Serilog__WriteTo__1__Args__serverUrl", seq.GetEndpoint("http"))
    .WaitFor(notificationDb).WaitFor(rabbitMq);

builder.AddProject<Projects.TicketHub_Gateway>("gateway")
    .WithReference(api)
    .WithEnvironment("ReverseProxy__Clusters__tickethub__Destinations__api__Address", "http://tickethub-api")
    .WithEnvironment("Serilog__WriteTo__1__Args__serverUrl", seq.GetEndpoint("http"))
    .WaitFor(api);

builder.Build().Run();
```

*(Khớp `src/TicketHub.AppHost/AppHost.cs`, chỉ khác thứ tự khai báo: file thật khai `notification` trước `tickethub-api`. Seq của Api ở `WriteTo` index 2 vì Console 0, File 1.)*

- Kết quả: 5 container + 3 process; dashboard 17080 thấy trạng thái, console log, trace xuyên 3 service, metrics.
- Cần chạy sẵn trên máy: Identity (7026), FakeGateway (5118). Dừng compose trước: `docker compose stop`.
- Database mới chưa có organizer → `POST /api/dev/organizers/me` trước khi tạo sự kiện; `@host` của `.http` đổi sang `http://localhost:5270`.

→ README [3.B](README.md#b-các-bước-buổi-72)

## 18. TicketHub: compose → Kubernetes

| Compose | Kubernetes | File `k8s/` |
|---|---|---|
| `services.db` + volume `pgdata` | StatefulSet `db` + PVC `pgdata-db-0` + Service `db` | `10-postgres.yaml` |
| `redis` / `rabbitmq` / `mailpit` | Deployment + Service (tên Service = host) | `11-infra.yaml` |
| `x-app-env` | ConfigMap `tickethub-config` | `20-config.yaml` |
| `secrets:` (file) | Secret `tickethub-secrets` `--from-file` | lệnh, không có file |
| `migrate` + `service_completed_successfully` | Job `migrate` | `21-migrate-job.yaml` |
| `healthcheck:` | `readinessProbe` / `livenessProbe` | |
| Api / Notification / Gateway | Deployment + Service | `30-api.yaml`, `31-notification.yaml`, `32-gateway.yaml` |
| `ports: "5280:8080"` | Service `gateway` (ClusterIP) + `port-forward 5281:8080` | |
| `host.docker.internal` | Vẫn dùng được | |

Thứ tự áp (lệnh chạy ở gốc TicketHub):

```powershell
docker build -t tickethub-api:v1 --target final .
docker build -t tickethub-migrate:v1 --target migrate .
docker build -t tickethub-notification:v1 src/Services/Notification
docker build -t tickethub-gateway:v1 src/Gateway
kind load docker-image tickethub-api:v1 tickethub-migrate:v1 tickethub-notification:v1 tickethub-gateway:v1 --name kubelab
kubectl apply -f k8s/00-namespace.yaml
# create secret từ file — mục 10
kubectl apply -f k8s/10-postgres.yaml -f k8s/11-infra.yaml -f k8s/20-config.yaml
kubectl -n tickethub rollout status statefulset/db
kubectl apply -f k8s/21-migrate-job.yaml
kubectl -n tickethub wait --for=condition=complete job/migrate --timeout=180s
kubectl apply -f k8s/30-api.yaml -f k8s/31-notification.yaml -f k8s/32-gateway.yaml
kubectl -n tickethub port-forward svc/gateway 5281:8080       # terminal riêng
kubectl -n tickethub port-forward svc/mailpit 8026:8025       # xem email
```

**Ví dụ** (đã thử) — luồng thanh toán qua 5281: đơn `Confirmed`, payment `Succeeded`, 9 giây sau email trong Mailpit của cluster. Pod chạy `Production` → không có `/api/dev/organizers/me` → tự `INSERT` organizer bằng `kubectl exec db-0 -- psql …`.

**Lưu ý** — RabbitMQ cần `emptyDir` ở `/var/lib/rabbitmq` + `initialDelaySeconds: 15` cho readiness probe (bẫy `.erlang.cookie: eacces`).

→ README [2.R](README.md#r-compose--kubernetes-đổi-gì-buổi-109), [3.F](README.md#f-các-bước-buổi-109)

## 19. Pod gọi ra máy: `host.docker.internal`

**Là gì** — `localhost` trong pod là **chính pod**. Dịch vụ trong cluster → tên Service (`http://api:8080`, `db`); dịch vụ trên Windows → `host.docker.internal` (pod → node kind → Docker Desktop → máy).

| Cấu hình Identity | Giá trị | Vì sao |
|---|---|---|
| `Identity__Authority` | `https://localhost:7026/` | Phải khớp `iss` trong token (client trên máy lấy token ở localhost) |
| `MetadataAddress` | `https://host.docker.internal:7026/…` | Chỗ pod **thật sự gọi** để tải discovery + JWKS |

**Lưu ý** — Đổi Authority sang `host.docker.internal` → `IDX10205: Issuer validation failed` (401). FakeGateway trên máy: `host.docker.internal:5118`.

→ README [4.T](README.md#t-pod-gọi-localhost-buổi-109)

## 20. kind: dựng cluster, nạp image

```powershell
kind create cluster --name kubelab                    # ~1 phút, tự đổi context thành kind-kubelab
kubectl get nodes                                     # kubelab-control-plane Ready
docker build -t kubelab-quotes:v1 src/29_Orchestration/KubeLab/KubeLab.Quotes
kind load docker-image kubelab-quotes:v1 --name kubelab   # chép image vào node, SAU MỖI LẦN build
kubectl config current-context                        # kiểm trước khi apply
docker start kubelab-control-plane                    # bật lại cluster đã tắt (~30 giây)
kind delete cluster --name kubelab
```

**Lưu ý**
- Node kind có containerd riêng, **không thấy** image của Docker Desktop → không `kind load` thì `ImagePullBackOff` (đã thử: sau 25 giây).
- Tag `latest` / không tag → `imagePullPolicy: Always` → vẫn `ImagePullBackOff` dù đã nạp. Dùng tag cụ thể (`v1`) → `IfNotPresent`.
- Build lại cùng tag: `kind load` lại **và** `rollout restart` (hoặc tăng tag — cách đúng).
- `kind` cài qua winget → mở terminal mới mới có lệnh.

→ README [3.D](README.md#d-các-bước-buổi-73)

---

## 21. Aspire, compose hay Kubernetes

| | Aspire AppHost | `compose.yaml` | Kubernetes |
|---|---|---|---|
| Viết bằng | C# (kiểm kiểu, IntelliSense) | YAML | YAML (manifest) |
| Service .NET chạy | **Process** trên máy (F5, breakpoint, hot reload) | Container (build image) | Pod (image) |
| Chạy ở | Máy dev | Một máy | Cluster nhiều máy |
| Kiểu | Chạy theo mô hình | Lệnh `up` một lần | Trạng thái mong muốn + controller sửa liên tục |
| Tìm service | Cấu hình `services__…` | DNS mạng Docker | DNS Service (CoreDNS) |
| Nối cấu hình | `WithReference` sinh biến | Tự viết biến | ConfigMap / Secret |
| Thứ tự | `WaitFor` | `depends_on: service_healthy` | Không có — tự hội tụ ([14](#14-thứ-tự-khởi-động-khi-không-có-depends_on)) |
| Container hỏng | — | `restart:` trên chính máy | Tạo lại pod, kể cả sang node khác |
| Bản sao + chia tải | — | Hạn chế | Deployment `replicas` + Service |
| Đổi phiên bản | Chạy lại | Dừng rồi chạy lại | Rolling update, `rollout undo` |
| Quan sát | Dashboard có sẵn | Tự thêm Seq / dashboard | Tự thêm |
| Hợp với | Code + debug hằng ngày | Chạy đúng image như production, CI, demo | Production nhiều service, cần scale / tự hồi phục |

TicketHub giữ cả ba: AppHost để code, compose chạy đúng image, `k8s/` để học production. → README [2.H](README.md#h-aspire-hay-compose-buổi-72), [2.Q](README.md#q-compose-hay-kubernetes-buổi-73)

## 22. Bảng mặc định hay dùng

**Probe** (khi không ghi)

| Trường | Mặc định |
|---|---|
| `initialDelaySeconds` | 0 |
| `periodSeconds` | 10 |
| `timeoutSeconds` | 1 |
| `successThreshold` | 1 (liveness / startup bắt buộc 1) |
| `failureThreshold` | 3 |

**Workload**

| Trường | Mặc định | Ghi chú |
|---|---|---|
| Deployment `strategy.type` | `RollingUpdate` | `Recreate` = có downtime |
| `maxSurge` / `maxUnavailable` | 25% / 25% | |
| `revisionHistoryLimit` | 10 | số ReplicaSet cũ giữ cho `rollout undo` |
| Pod `restartPolicy` | `Always` | Job chỉ cho `Never` / `OnFailure` |
| `terminationGracePeriodSeconds` | 30 | SIGTERM → chờ → SIGKILL |
| Job `backoffLimit` | 6 | chờ 10s, 20s, 40s… tối đa 6 phút |
| CrashLoopBackOff | 10s, gấp đôi, tối đa 5 phút | |
| `imagePullPolicy` | `Always` nếu tag `latest` / không tag; còn lại `IfNotPresent` | |
| Service `type` | `ClusterIP` | NodePort dải 30000–32767 |
| HPA | kiểm mỗi 15 giây | cần metrics-server |
| `kubectl logs -l …` | `--tail=10` | `--tail=-1` để lấy hết |

**Biến Aspire đặt cho project**

| Biến | Ý nghĩa |
|---|---|
| `ConnectionStrings__<tên>` | Từ `WithReference(resource)` |
| `services__<tên>__<scheme>__<i>` | Từ `WithReference(project)` — service discovery |
| `ASPNETCORE_URLS` | Cổng ngẫu nhiên phía sau proxy DCP |
| `OTEL_EXPORTER_OTLP_ENDPOINT`, `OTEL_SERVICE_NAME` | Gửi telemetry về dashboard |
| `OTEL_METRIC_EXPORT_INTERVAL`, `OTEL_BSP_SCHEDULE_DELAY` | 1000 ms (dev; SDK mặc định 60000 / 5000) |
| `OTEL_TRACES_SAMPLER` | `always_on` |

## 23. Lệnh `kubectl`

| Việc | Lệnh |
|---|---|
| Context | `kubectl config current-context` · `config use-context kind-kubelab` |
| Kiểm manifest không áp | `kubectl apply --dry-run=server -f k8s/30-api.yaml` |
| Áp | `kubectl apply -f k8s/30-api.yaml -f k8s/31-notification.yaml` |
| Xem | `kubectl -n tickethub get pods -o wide` · `get deploy,rs,pods` · `get svc,endpointslices` · `get pods,pvc` · `get job,pods -l job-name=migrate` |
| Theo dõi | `kubectl -n tickethub get pods -w` |
| Chờ | `kubectl -n tickethub rollout status deployment/api` · `wait --for=condition=complete job/migrate` |
| Log | `kubectl -n tickethub logs job/migrate` · `logs -l app=api --prefix --since=1m --tail=-1` · `logs <pod> --previous` (container trước khi restart) |
| Sự kiện, lý do lỗi | `kubectl -n kubelab describe pod <pod>` (phần Events) · `get events --sort-by=.lastTimestamp` |
| EndpointSlice có pod nào Ready | `kubectl -n kubelab get endpointslices -l kubernetes.io/service-name=quotes -o yaml` |
| Vào container | `kubectl -n tickethub exec db-0 -- psql -U postgres -d tickethub -c "…"` · `exec deploy/web -- wget -qO- http://quotes/quotes/random` |
| Mở cổng ra máy | `kubectl -n tickethub port-forward svc/gateway 5281:8080` (**terminal riêng**) |
| Scale / restart / undo | `scale deployment/api --replicas=3` · `rollout restart deployment/api` · `rollout undo deployment/api` |
| Sửa ConfigMap | `kubectl -n kubelab patch configmap quotes-config --type merge -p '{"data":{"Quotes__Greeting":"..."}}'` |
| Xóa pod | `kubectl -n tickethub delete pod db-0 --wait=false` |
| Đọc Secret / UID | `get secret quotes-secret -o jsonpath='{.data.Quotes__ApiKey}'` · `get pod db-0 -o jsonpath='{.metadata.uid}'` |
| Pod tạm để thử | `kubectl -n kubelab run curl --image=curlimages/curl:8.17.0 --restart=Never --rm -i --command -- sh -c '…'` |
| Metrics | `kubectl top pods` (cần metrics-server) · `get apiservices v1beta1.metrics.k8s.io` |
| Tra trường | `kubectl explain deployment.spec.template.spec.containers.livenessProbe` |
| Dọn | `kubectl delete namespace tickethub` (mất cả PVC) |

**Lưu ý** — Trong PowerShell không dán nguyên `<tên pod>` (`<` là toán tử); `$k` đặt ở terminal cũ không có trong terminal mới.

## 24. Bẫy hay gặp

| Triệu chứng | Nguyên nhân | Cách sửa | README |
|---|---|---|---|
| AppHost văng lúc khởi động `… Resource names are case-insensitive` | Trùng tên resource (`Notification` / `notification`) | `…-db` + `connectionName` | [4.A](README.md#a-trùng-tên-resource-buổi-72) |
| Thiếu connection string / nối nhầm Postgres compose | Tên connection không khớp code | `connectionName:` đúng key code đọc | [4.B](README.md#b-tên-connection-không-khớp-code-buổi-72) |
| Resource project không lên | Compose còn chạy, trùng cổng project (5300 / 5301) | `docker compose stop` | [4.C](README.md#c-compose-còn-chạy-buổi-72) |
| Dashboard tách hai mục cho một service | Tên resource khác `service.name` | Đặt trùng | [4.D](README.md#d-tên-resource-khác-servicename-buổi-72) |
| Ready Healthy nhưng `/api/events` 500 `42P01` | Database mới của AppHost rỗng | `Database__MigrateOnStartup=true` | [4.E](README.md#e-database-mới-rỗng-buổi-72) |
| Lỗi kết nối lúc khởi động | Quên `WaitFor` | `WaitFor` mọi phụ thuộc | [4.F](README.md#f-quên-waitfor-buổi-72) |
| Cảnh báo `ASPIRE010` | Chưa dùng Aspire CLI | Vô hại; `NoWarn` | [4.G](README.md#g-cảnh-báo-aspire010-buổi-72) |
| `ImagePullBackOff` | Quên `kind load` | `kind load docker-image` sau mỗi lần build | [4.H](README.md#h-quên-nạp-image-vào-kind-buổi-73-109) |
| `ImagePullBackOff` dù đã nạp | Tag `latest` → `imagePullPolicy: Always` | Tag cụ thể (`v1`) | [4.I](README.md#i-tag-latest-buổi-73) |
| Pod vẫn chạy image cũ | Build lại cùng tag | `rollout restart` hoặc tăng tag | [4.J](README.md#j-build-lại-cùng-tag-mà-pod-không-đổi-buổi-73-109) |
| Gọi Service bị từ chối, không lỗi khi apply | Service sai selector → EndpointSlice rỗng | `kubectl get endpointslices` | [4.K](README.md#k-selector-không-khớp-label-buổi-73) |
| Một pod nhận hết (30 / 0 / 0) | Service chia theo kết nối, keep-alive | Headless + nhiều destination / mesh; **đo** | [4.L](README.md#l-tưởng-service--scale-chia-đều-mọi-request-buổi-73-109) |
| Sửa ConfigMap, app vẫn giá trị cũ | Biến môi trường đọc lúc khởi động | `rollout restart` | [4.M](README.md#m-sửa-configmap-rồi-chờ-app-đổi-buổi-73) |
| Lộ mật khẩu | Coi Secret (base64) là mã hóa | RBAC, không commit Secret thật | [4.N](README.md#n-coi-secret-là-an-toàn-buổi-73) |
| Mọi pod restart liên tục khi DB chết | Liveness kiểm DB | Phụ thuộc để ở readiness | [4.O](README.md#o-liveness-kiểm-phụ-thuộc-buổi-73) |
| Rollout rơi 3 / 60 (2 / 60 có readiness) | Pod cũ tắt trước khi gỡ khỏi luật mạng | `preStop` chờ, client retry | [4.P](README.md#p-rollout-vẫn-rơi-vài-request-buổi-73) |
| RabbitMQ chết liên tục `.erlang.cookie: eacces` | Quyền volume khác Docker; probe root sinh cookie | `emptyDir` ở `/var/lib/rabbitmq`, `initialDelaySeconds` | [4.Q](README.md#q-rabbitmq-erlangcookie-eacces-buổi-109) |
| Job `Failed` sau 5 lần | Migration bundle chạy `Program.cs` của Api, thiếu config | Job dùng chung ConfigMap với Api | [4.R](README.md#r-migration-bundle-thiếu-cấu-hình-buổi-109) |
| Lệnh đi nhầm cluster | Context đổi sau `kind create cluster` | `kubectl config current-context` | [4.S](README.md#s-kubectl-đổi-context-sau-kind-create-cluster-buổi-109) |
| Không kết nối / 401 `IDX10205` | Pod gọi `localhost` / đổi Authority | `host.docker.internal`, chỉ đổi `MetadataAddress` | [4.T](README.md#t-pod-gọi-localhost-buổi-109) |
| Sai khi nhiều bản sao | Trạng thái trong RAM | Đưa ra Redis / Postgres | [4.U](README.md#u-trạng-thái-trong-bộ-nhớ-buổi-109) |
| Xóa pod DB → 500 `57P01` (không chỉ 503) | Postgres tắt cắt kết nối trong pool | `EnableRetryOnFailure` | [4.V](README.md#v-xóa-pod-db--500-chứ-không-chỉ-503-buổi-109) |
| `unknown field`, YAML không parse, `invalid resource name` | Sai trường / thụt lề / `name: job/migrate` | `kubectl apply --dry-run=server` | [4.W](README.md#w-lỗi-hay-gặp-khi-tự-viết-manifest-buổi-73-109) |
| `Unable to connect` / request vào compose | `port-forward` chung terminal, `@host` còn 5280 | Terminal riêng, `@host` = 5281 | [4.X](README.md#x-port-forward-chung-terminal-quên-đổi-host-buổi-109) |

## 25. Câu hỏi phỏng vấn

1. **Aspire là gì? Có thay được compose / Kubernetes không?** Công cụ điều phối **lúc dev**: AppHost mô tả hệ thống bằng C#, DCP chạy container + project (process, debug được), dashboard xem resource, log, trace, metrics. Không chạy production; deploy vẫn là image + compose / Kubernetes (Aspire có thể xuất manifest). → [1](#1-aspire-apphost-dcp-dashboard), [21](#21-aspire-compose-hay-kubernetes)
2. **Aspire truyền connection string thế nào? App có phải sửa code không?** `WithReference` đặt **biến môi trường** (`ConnectionStrings__…`, `services__…`, `OTEL_…`); cấu hình .NET đọc biến môi trường đè appsettings nên app không biết mình chạy dưới Aspire. `connectionName` tách tên resource khỏi key. Chỉ phải thêm migration lúc khởi động và resolver cho YARP. → [2](#2-resource-withreference-và-biến-môi-trường)
3. **`WithReference`, `WaitFor`, `WithEnvironment` khác nhau?** Nối (đặt biến kết nối) · thứ tự khởi động (chờ healthy) · đặt một biến bất kỳ, kể cả endpoint expression chỉ biết lúc chạy. → [2](#2-resource-withreference-và-biến-môi-trường)
4. **Service discovery của Aspire khác DNS trong compose / Kubernetes?** Compose / Kubernetes: tên service là DNS thật. Aspire: tên logic tra trong **cấu hình** `services__tickethub-api__http__0`; YARP cần `AddServiceDiscoveryDestinationResolver()`. → [4](#4-service-discovery-cho-yarp)
5. **Kubernetes giải quyết gì mà compose không làm được?** Giữ **trạng thái mong muốn**, controller đối chiếu liên tục: tự thay pod hỏng (kể cả sang node khác), nhiều bản sao + chia tải, rolling update / rollback, scale, nhiều máy. → [5](#5-trạng-thái-mong-muốn-và-cluster)
6. **Các thành phần của cluster?** Control plane: API server, etcd, scheduler, controller manager. Mỗi node: kubelet, container runtime, kube-proxy. → [5](#5-trạng-thái-mong-muốn-và-cluster)
7. **Pod, ReplicaSet, Deployment khác nhau? Xóa một pod của Deployment thì sao?** Pod: container chạy thật, dùng một lần. ReplicaSet: giữ N pod. Deployment: quản lý ReplicaSet, rolling update / undo. Xóa pod → pod **mới** (tên mới, IP mới); container chết trong pod → kubelet restart container (cùng tên, cùng IP). → [7](#7-pod), [8](#8-deployment--replicaset--pod-rollout)
8. **Service là gì, có những loại nào? Vì sao không gọi thẳng IP pod?** IP pod đổi, có nhiều pod, pod hỏng phải loại → Service cho ClusterIP + DNS cố định, chọn pod theo label, chỉ gửi tới pod Ready. Loại: ClusterIP, NodePort, LoadBalancer, headless, ExternalName. → [9](#9-service-dns-và-chia-tải-theo-kết-nối)
9. **Scale Api lên 3 pod nhưng một pod nhận hết request. Vì sao?** kube-proxy chia theo **kết nối TCP**; `HttpClient` / YARP giữ keep-alive (đo: 30 / 0 / 0; song song 27 / 21 / 12). Muốn đều: headless + nhiều destination hoặc service mesh. → [9](#9-service-dns-và-chia-tải-theo-kết-nối)
10. **ConfigMap và Secret khác nhau? Secret có an toàn? Đổi ConfigMap app có nhận?** Cùng key/value đưa vào pod; Secret chỉ **base64** → RBAC, mã hóa etcd, Vault. Biến môi trường đọc lúc khởi động → `rollout restart`. → [10](#10-configmap-và-secret)
11. **Liveness, readiness, startup khác nhau? Có kiểm DB trong liveness?** Liveness lỗi → restart; readiness lỗi → bỏ khỏi Service; startup hoãn hai probe kia. Không kiểm DB trong liveness: DB chết → mọi pod restart vô ích. → [11](#11-probe-liveness-readiness-startup)
12. **StatefulSet khác Deployment? Production có tự chạy Postgres trong cluster?** Danh tính cố định (`db-0`), tạo lần lượt, PVC riêng gắn lại đúng pod. Production: DB được quản lý hoặc operator. → [12](#12-statefulset-và-persistentvolumeclaim)
13. **Chạy migration trên Kubernetes thế nào?** Job chạy bundle tới khi thành công (`backoffLimit`, `restartPolicy: Never`) trước khi apply Api; hoặc initContainer; tránh migrate lúc khởi động khi nhiều bản sao. → [13](#13-job-và-cronjob)
14. **Không có `depends_on`, xử lý thứ tự khởi động thế nào?** Tự hội tụ: app chịu lỗi + readiness; thứ tự do script (`kubectl wait`), Helm hook, sync wave hoặc initContainers. → [14](#14-thứ-tự-khởi-động-khi-không-có-depends_on)
15. **App cần gì để chạy nhiều bản sao? HPA hoạt động thế nào?** Stateless: trạng thái ở Postgres / Redis. HPA đọc Metrics API (metrics-server), cần `requests.cpu`; thiếu metrics-server thì `<unknown>`, không đụng `replicas`. → [15](#15-scale-resources-và-hpa)
16. **Requests và limits khác nhau?** Requests: scheduler xếp pod, HPA tính %. Limits: CPU vượt bị bóp, memory vượt bị OOMKilled. QoS Guaranteed / Burstable / BestEffort. → [15](#15-scale-resources-và-hpa)
17. **Rolling update có đảm bảo không rơi request?** Không hẳn: đo 3 / 60 lỗi không probe, 2 / 60 có readiness. Giảm bằng readiness, `preStop`, graceful shutdown, client retry. → [8](#8-deployment--replicaset--pod-rollout)
18. **Ingress là gì, khác Service LoadBalancer?** Ingress định tuyến HTTP theo host / path tới nhiều Service qua một điểm vào, cần Ingress controller; LoadBalancer cấp một IP ngoài cho một Service. Gateway API là bản kế nhiệm. → [16](#16-object-khác-hay-được-hỏi)
19. **`latest` tag có vấn đề gì?** `imagePullPolicy` thành `Always`, không biết pod chạy bản nào, rollback khó; dùng tag cụ thể / digest. → [20](#20-kind-dựng-cluster-nạp-image)

## 26. Nguồn

- Aspire — tổng quan và AppHost: https://aspire.dev/get-started/app-host/ · Service Defaults: https://aspire.dev/get-started/csharp-service-defaults/ · Deployment: https://aspire.dev/deployment/
- Aspire (Microsoft Learn): https://learn.microsoft.com/dotnet/aspire/
- Service discovery trong .NET: https://learn.microsoft.com/dotnet/core/extensions/service-discovery
- YARP: https://learn.microsoft.com/aspnet/core/fundamentals/servers/yarp/yarp-overview
- Kubernetes — Concepts: https://kubernetes.io/docs/concepts/ · Components: https://kubernetes.io/docs/concepts/overview/components/
- Deployment: https://kubernetes.io/docs/concepts/workloads/controllers/deployment/ · StatefulSet: https://kubernetes.io/docs/concepts/workloads/controllers/statefulset/ · Job: https://kubernetes.io/docs/concepts/workloads/controllers/job/
- Service: https://kubernetes.io/docs/concepts/services-networking/service/ · Ingress: https://kubernetes.io/docs/concepts/services-networking/ingress/ · Gateway API: https://gateway-api.sigs.k8s.io/
- ConfigMap: https://kubernetes.io/docs/concepts/configuration/configmap/ · Secret: https://kubernetes.io/docs/concepts/configuration/secret/
- Probe: https://kubernetes.io/docs/tasks/configure-pod-container/configure-liveness-readiness-startup-probes/
- Resources: https://kubernetes.io/docs/concepts/configuration/manage-resources-containers/ · HPA: https://kubernetes.io/docs/tasks/run-application/horizontal-pod-autoscale/
- kubectl: https://kubernetes.io/docs/reference/kubectl/ · kind: https://kind.sigs.k8s.io/
- metrics-server: https://github.com/kubernetes-sigs/metrics-server
