# Microservices — Nền tảng chạy — Sổ tay tra cứu (Mục 29)

> Ôn nhanh: lý thuyết ngắn, cú pháp, ví dụ, sơ đồ. Bài học chi tiết và kết quả chạy thật: [README.md](README.md). Code thật: `D:\MyData\MyProjects\TicketHub` (`src/TicketHub.AppHost/AppHost.cs`, `src/Gateway/Program.cs`, thư mục `k8s/`) và [KubeLab](KubeLab/) (`KubeLab.Quotes`, `KubeLab.Web`, `k8s/`).
>
> Phiên bản: .NET 10 · Aspire 13.6.5 (`Aspire.AppHost.Sdk`, `Aspire.Hosting.PostgreSQL` / `Redis` / `RabbitMQ` / `Seq`) · `CommunityToolkit.Aspire.Hosting.MailPit` 13.6.1 · `Microsoft.Extensions.ServiceDiscovery.Yarp` 10.11.1 · kubectl 1.36 · kind 0.33 (Kubernetes v1.37.0).

## Mục lục

- [1. Aspire: AppHost, DCP, dashboard](#1-aspire-apphost-dcp-dashboard)
- [2. Resource, `WithReference` và biến môi trường](#2-resource-withreference-và-biến-môi-trường)
- [3. Service discovery cho YARP](#3-service-discovery-cho-yarp)
- [4. Aspire, compose hay Kubernetes](#4-aspire-compose-hay-kubernetes)
- [5. Kubernetes: trạng thái mong muốn và cluster](#5-kubernetes-trạng-thái-mong-muốn-và-cluster)
- [6. Object, manifest, namespace, label](#6-object-manifest-namespace-label)
- [7. Pod](#7-pod)
- [8. Deployment → ReplicaSet → Pod, rollout](#8-deployment--replicaset--pod-rollout)
- [9. Service, DNS và chia tải theo kết nối](#9-service-dns-và-chia-tải-theo-kết-nối)
- [10. ConfigMap và Secret](#10-configmap-và-secret)
- [11. Probe: liveness, readiness, startup](#11-probe-liveness-readiness-startup)
- [12. StatefulSet và PersistentVolumeClaim](#12-statefulset-và-persistentvolumeclaim)
- [13. Job](#13-job)
- [14. Thứ tự khởi động khi không có `depends_on`](#14-thứ-tự-khởi-động-khi-không-có-depends_on)
- [15. Pod gọi ra máy: `host.docker.internal`](#15-pod-gọi-ra-máy-hostdockerinternal)
- [16. Scale nhiều bản sao và HPA](#16-scale-nhiều-bản-sao-và-hpa)
- [17. kind và lệnh `kubectl` hay dùng](#17-kind-và-lệnh-kubectl-hay-dùng)
- [18. Bẫy hay gặp](#18-bẫy-hay-gặp)
- [19. Câu hỏi phỏng vấn hay gặp](#19-câu-hỏi-phỏng-vấn-hay-gặp)

---

## 1. Aspire: AppHost, DCP, dashboard

Aspire = công cụ **điều phối lúc dev**: mô tả cả hệ thống bằng C#, một lệnh `dotnet run` chạy hết. Không thay compose / Kubernetes ở production.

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

Vòng đời khi dừng AppHost:

| | Khi Ctrl+C AppHost |
|---|---|
| Container | **Bị xóa** (khác `docker compose stop`: giữ container) |
| Volume có tên (`WithDataVolume("…")`) | **Còn** → chạy lại thấy dữ liệu cũ |
| Mật khẩu tự sinh | Lưu ở **user-secrets của AppHost** (`Parameters:postgres-password`) → volume cũ mở được |
| Redis, RabbitMQ không volume | Mất (dev chấp nhận được) |
| Database mới | **Rỗng** → cần migration lúc khởi động (`Database__MigrateOnStartup=true`) |

---

## 2. Resource, `WithReference` và biến môi trường

```csharp
var builder = DistributedApplication.CreateBuilder(args);

var postgres = builder.AddPostgres("postgres").WithDataVolume("tickethub-aspire-pgdata");
var tickethubDb = postgres.AddDatabase("tickethub-db", "tickethub");   // tên resource, tên database thật
var redis = builder.AddRedis("Redis");
var rabbitMq = builder.AddRabbitMQ("RabbitMq").WithManagementPlugin();
var seq = builder.AddSeq("seq");

var api = builder.AddProject<Projects.TicketHub_Api>("tickethub-api")
    .WithReference(tickethubDb, connectionName: "TicketHub")
    .WithReference(redis)
    .WithReference(rabbitMq)
    .WithEnvironment("Database__MigrateOnStartup", "true")
    .WithEnvironment("Serilog__WriteTo__2__Args__serverUrl", seq.GetEndpoint("http"))
    .WaitFor(tickethubDb).WaitFor(redis).WaitFor(rabbitMq);

builder.Build().Run();
```

| API | Làm gì |
|---|---|
| `AddPostgres` / `AddRedis` / `AddRabbitMQ` / `AddSeq` / `AddMailPit` | Container hạ tầng, mật khẩu tự sinh |
| `AddDatabase("tên-resource", "tên-db")` | Database trong Postgres (Aspire tự `CREATE DATABASE`) |
| `AddProject<Projects.X>("tên")` | Chạy project .NET thành **process** trên máy |
| `WithReference(r)` | Đặt biến môi trường chứa thông tin kết nối tới `r` |
| `WithReference(r, connectionName: "X")` | Như trên nhưng key là `ConnectionStrings__X` (tách tên resource khỏi tên connection) |
| `WaitFor(r)` | Chỉ chạy khi `r` **healthy** = `depends_on: service_healthy` |
| `WithEnvironment("KEY", giá trị / endpoint)` | Biến tự đặt cho config không theo quy ước (Seq, SMTP) |
| `WithDataVolume("tên")` | Volume có tên → dữ liệu còn sau khi dừng |

Biến Aspire đặt cho `tickethub-api` (đã thử):

```text
ConnectionStrings__TicketHub = Host=localhost;Port=57399;Username=postgres;Password=***;Database=tickethub
ConnectionStrings__Redis = localhost:57396,password=***
ConnectionStrings__RabbitMq = amqp://guest:***@localhost:57397
ASPNETCORE_URLS = http://localhost:23691      ← cổng ngẫu nhiên, DCP proxy ở 5200 (launchSettings)
OTEL_EXPORTER_OTLP_ENDPOINT = http://localhost:5396
OTEL_SERVICE_NAME = tickethub-api
OTEL_METRIC_EXPORT_INTERVAL = 1000            ← metrics mỗi 1 giây (mặc định 60)
```

- App **không biết** mình chạy dưới Aspire: `ConnectionStrings__X` → `GetConnectionString("X")`, biến môi trường đè `appsettings.Development.json`.
- `AddOtlpExporter()` (#71) tự đọc `OTEL_EXPORTER_OTLP_ENDPOINT` → trace thanh toán **18 span** xuyên 3 service trên dashboard, không sửa code.
- Tên resource **duy nhất, không phân biệt hoa thường, không phân biệt loại** → database `Notification` + project `notification` văng lúc khởi động. Đặt `notification-db` + `connectionName: "Notification"`.
- Đặt tên resource **trùng** `service.name` của code (`AddService("tickethub-api")`), nếu không dashboard tách làm hai mục.

---

## 3. Service discovery cho YARP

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

---

## 4. Aspire, compose hay Kubernetes

| | Aspire AppHost | `compose.yaml` | Kubernetes |
|---|---|---|---|
| Viết bằng | C# | YAML | YAML (manifest) |
| Service .NET chạy | **Process** trên máy (F5, breakpoint) | Container (build image) | Pod (image) |
| Chạy ở | Máy dev | Một máy | Cluster nhiều máy |
| Kiểu | Chạy theo mô hình | Lệnh `up` một lần | Trạng thái mong muốn + controller sửa liên tục |
| Nối cấu hình | `WithReference` sinh biến | Tự viết biến + DNS | ConfigMap / Secret + DNS Service |
| Thứ tự | `WaitFor` | `depends_on: service_healthy` | Không có — tự hội tụ ([mục 14](#14-thứ-tự-khởi-động-khi-không-có-depends_on)) |
| Container hỏng | — | `restart:` trên chính máy | Tạo lại pod, kể cả sang node khác |
| Bản sao + chia tải | — | Hạn chế | Deployment `replicas` + Service |
| Đổi phiên bản | Chạy lại | Dừng rồi chạy lại | Rolling update, `rollout undo` |
| Quan sát | Dashboard có sẵn | Tự thêm Seq / dashboard | Tự thêm |
| Hợp với | Code + debug hằng ngày | Chạy đúng image như production, CI, demo | Production nhiều service, cần scale / tự hồi phục |

TicketHub giữ cả ba: AppHost để code, compose chạy đúng image, `k8s/` để học production.

---

## 5. Kubernetes: trạng thái mong muốn và cluster

- **Declarative**: bạn ghi **trạng thái mong muốn** (`spec`: "3 pod Quotes image v1"), lưu trong etcd.
- **Controller** chạy **vòng lặp đối chiếu** (reconcile loop) mãi: so thật với mong muốn → thiếu pod thì tạo, thừa thì xóa, image khác thì thay dần.
- Không ra lệnh "khởi động lại pod X" — sửa mong muốn, hoặc xóa pod để controller bù.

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
| **Scheduler** | Chọn node cho pod mới |
| **Controller manager** | Chạy các controller (Deployment, ReplicaSet, Job…) |
| **kubelet** (mỗi node) | Bảo container runtime chạy pod, chạy probe, báo trạng thái |
| **kube-proxy** (mỗi node) | Dựng luật mạng: IP Service → các pod |

**kind** = Kubernetes IN Docker: mỗi node là một container Docker (`kubelab-control-plane`) có containerd riêng. Cluster một node: control plane kiêm node chạy pod.

---

## 6. Object, manifest, namespace, label

```yaml
apiVersion: apps/v1      # Pod / Service / ConfigMap / Secret: v1 · Deployment / StatefulSet: apps/v1 · Job: batch/v1
kind: Deployment
metadata:
  name: quotes
  namespace: kubelab
  labels:
    app: quotes
spec:                    # trạng thái MONG MUỐN (bạn viết)
  ...
# status:                # trạng thái THẬT (Kubernetes ghi)
```

- `kubectl apply -f file.yaml` — idempotent, chạy lại chỉ áp phần khác. Kiểm trước: `kubectl apply --dry-run=server -f …` (bắt cả lỗi YAML lẫn lỗi schema).
- **Namespace** — ngăn tên riêng (`kubelab`, `tickethub`); xóa namespace = xóa mọi thứ bên trong (kể cả PVC).
- **Label** `app: quotes` + **selector** — Deployment, Service tìm pod **bằng label**, không bằng tên.

---

## 7. Pod

Đơn vị nhỏ nhất: một (vài) container **chung một IP**, chung vòng đời. Pod là thứ dùng một lần — không tạo trực tiếp ngoài lúc học.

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

| Sự kiện | Kết quả (đã thử) |
|---|---|
| Process trong container chết (`exec … kill 1`) | kubelet chạy lại **container**: `RESTARTS 1`, **cùng tên, cùng IP** |
| `kubectl delete pod` (pod đơn lẻ) | **Mất hẳn** — `No resources found` |
| Gọi IP pod `10.244.x.x` từ Windows | Không được — mạng pod nằm trong cluster; dùng `port-forward` / Service |

---

## 8. Deployment → ReplicaSet → Pod, rollout

```mermaid
flowchart LR
    D[Deployment quotes<br/>replicas: 3, template] --> RS1[ReplicaSet quotes-66cdfc7cc4<br/>template cũ: 0 pod]
    D --> RS2[ReplicaSet quotes-6b94d49fcf<br/>template mới: 3 pod]
    RS2 --> P1[Pod quotes-6b94d49fcf-kcdvf]
    RS2 --> P2[Pod ...]
    RS2 --> P3[Pod ...]
```

```yaml
apiVersion: apps/v1
kind: Deployment
metadata:
  name: quotes
  namespace: kubelab
spec:
  replicas: 3
  selector:
    matchLabels:
      app: quotes           # PHẢI khớp template.metadata.labels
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

- **ReplicaSet** giữ đúng N pod; **Deployment** quản lý ReplicaSet. Đổi `template` (image, env, probe) → ReplicaSet **mới**, rolling update, cái cũ giữ 0 pod để `rollout undo`.
- Tên pod = `<deployment>-<hash template>-<ngẫu nhiên>`; cùng template → cùng hash (`66cdfc7cc4` trùng giữa hai cluster).
- Xóa 1 trong 3 pod → ngay lập tức vẫn 3 pod, pod bù **tên mới, IP mới** (không "hồi sinh").
- Scale giảm → xóa pod **trẻ nhất** trước.

| Việc | Lệnh |
|---|---|
| Chờ rollout xong | `kubectl -n kubelab rollout status deployment/quotes` |
| Tạo lại mọi pod (nạp lại config, image cùng tag) | `kubectl -n kubelab rollout restart deployment/quotes` |
| Quay về bản trước | `kubectl -n kubelab rollout undo deployment/quotes` |
| Đổi số bản sao | `kubectl -n kubelab scale deployment/quotes --replicas=5` |

Rollout **vẫn rơi request** (đo thật, gọi 60 lần mỗi 0,2 giây): **3 / 60 lỗi** không probe, **2 / 60** có readiness — pod cũ tắt trước khi kube-proxy gỡ IP. Hướng xử lý: `lifecycle.preStop` chờ vài giây, client retry *(chưa thử)*.

---

## 9. Service, DNS và chia tải theo kết nối

IP pod đổi liên tục → **Service** cho một địa chỉ cố định: ClusterIP (`10.96.x.x`) + tên DNS `quotes` (cùng namespace) / `quotes.kubelab.svc.cluster.local`.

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

```mermaid
flowchart LR
    W[Pod web<br/>HttpClient keep-alive] -->|http://quotes| S[Service quotes<br/>ClusterIP 10.96.x.x]
    S --> ES[EndpointSlice<br/>chỉ pod Ready]
    ES --> Q1[Pod quotes A]
    ES -.-> Q2[Pod quotes B]
    ES -.-> Q3[Pod quotes C]
```

- Danh sách pod nằm trong **EndpointSlice**; chỉ pod **Ready** nhận traffic. Sai selector → không lỗi, chỉ EndpointSlice rỗng.
- **kube-proxy chia theo kết nối TCP**, không theo request: chọn pod **lúc mở kết nối**.
- Loại: **ClusterIP** (mặc định, trong cluster) · **NodePort** (cổng trên mọi node) · **LoadBalancer** (IP ngoài từ cloud) · máy local: `kubectl port-forward`.
- DNS: `/etc/resolv.conf` của pod có `search kubelab.svc.cluster.local …`, `nameserver 10.96.0.10` → tên ngắn `quotes` thành tên đầy đủ.

Số đo thật:

| Kiểu gọi | Kết quả trên 3 pod | Vì sao |
|---|---|---|
| Web `/spread?n=30` (một `HttpClient`) | **30 / 0 / 0** | Một kết nối keep-alive |
| `curl` 30 lần từ pod (mỗi lần kết nối mới) | **12 / 6 / 12** (lab: 13 / 7 / 10) | Mỗi kết nối chọn lại pod |
| `port-forward svc/quotes`, 15 lần `Connection: close` | 15 vào **một** pod | port-forward chọn một pod lúc mở |
| TicketHub: 30 request tuần tự qua gateway YARP | **30 / 0 / 0** | YARP giữ keep-alive tới `http://api:8080` |
| TicketHub: 3 × 20 request song song | **27 / 21 / 12** (lab: **46 / 14 / 0**) | YARP mở thêm kết nối khi bận, mỗi kết nối gán pod ngẫu nhiên |

Muốn chia đều theo request: client / gateway tự thấy từng pod (Service headless + nhiều destination) hoặc service mesh / proxy L7.

---

## 10. ConfigMap và Secret

Tách cấu hình khỏi image (như `environment:` / `secrets:` của compose). Key `Quotes__Greeting` → biến môi trường → .NET đọc `Quotes:Greeting`.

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
stringData:                 # Kubernetes tự base64
  Quotes__ApiKey: "lab-key-123456"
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
  --from-file=POSTGRES_PASSWORD=secrets/postgres_password.txt
```

| Điều cần nhớ | Chi tiết |
|---|---|
| Secret chỉ là **base64** | `bGFiLWtleS0xMjM0NTY=` → `lab-key-123456`. Bảo vệ thật: RBAC, mã hóa etcd, Vault / Key Vault |
| Đổi ConfigMap / Secret | Pod đang chạy **không** thấy (biến đọc lúc container khởi động) → `kubectl rollout restart deployment/<tên>` |
| Gắn dạng file (volume) | File cập nhật sau ít phút, app vẫn phải tự đọc lại |
| `value: tickethub-secrets` | Gán **nguyên chuỗi tên Secret** — phải dùng `valueFrom.secretKeyRef` |
| File có xuống dòng cuối | Giá trị cũng có → mật khẩu sai |

---

## 11. Probe: liveness, readiness, startup

| Probe | Hỏi | Lỗi thì | TicketHub (#71) |
|---|---|---|---|
| **livenessProbe** | Process còn sống / treo? | **Restart container** (cùng pod, `RESTARTS` +1) | `/health/live` — không kiểm phụ thuộc |
| **readinessProbe** | Nhận traffic được chưa? | **Bỏ khỏi Service** (không restart); khỏi thì vào lại | `/health/ready` — kiểm DB, RabbitMQ |
| startupProbe | Khởi động xong chưa? | Chưa xong thì hoãn hai probe trên | — |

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

```mermaid
flowchart LR
    K[kubelet] -->|liveness| L["/health/live"]
    K -->|readiness| R["/health/ready"]
    L -- fail --> RS[Restart container<br/>RESTARTS +1, cùng tên]
    R -- fail --> OUT[EndpointSlice ready=false<br/>không nhận traffic, 0/1]
```

Đã thử: pod A `ready/false` → `0/1`, `RESTARTS 0` mãi, 20 request chia cho hai pod còn lại; pod B `live/false` → sau ~11–15 giây `Liveness probe failed … 503` → `RESTARTS 1`. Liveness kiểm DB = DB chết thì **mọi** pod restart vô ích. Probe là tiến trình chạy **trong** container → có thể gây tác dụng phụ (cookie RabbitMQ thuộc root).

---

## 12. StatefulSet và PersistentVolumeClaim

Database cần **tên ổn định** và **ổ đĩa đi theo nó**. **PVC** = "xin ổ 1Gi" → cluster cấp **PV** qua **StorageClass** (kind: `standard`).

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

Đã thử: xóa `db-0` → UID `17d96094…` → `7cb603df…`, PVC `pgdata-db-0` vẫn tuổi 98 phút, sự kiện còn; trong lúc đó API trả `500 500` (lab: `503 503`) ~4–5 giây. Xóa StatefulSet **không** xóa PVC; xóa namespace thì có. Production: dùng Postgres được quản lý (Azure Database for PostgreSQL, RDS) hoặc operator.

---

## 13. Job

Chạy pod **tới khi thành công** rồi dừng (Deployment thì chạy mãi). TicketHub dùng cho migration bundle.

```yaml
apiVersion: batch/v1
kind: Job
metadata:
  name: migrate             # không phải "job/migrate" — đó là cú pháp của lệnh kubectl
  namespace: tickethub
spec:
  backoffLimit: 4           # 4 lần thử lại = tổng 5 lần chạy
  template:
    spec:
      restartPolicy: Never  # mỗi lần thử một pod mới
      containers:
        - name: migrate
          image: tickethub-migrate:v1
          envFrom:
            - configMapRef:
                name: tickethub-config   # bundle chạy Program.cs của Api → cần đủ config
```

| | `restartPolicy: Never` | `restartPolicy: OnFailure` |
|---|---|---|
| Lần thử sau | **Pod mới** (pod cũ giữ ở `Error` để đọc log) | Chạy lại container trong pod cũ |

- Chờ giữa các lần thử tăng dần 10s → 20s → 40s… (tối đa 6 phút); hết `backoffLimit` → `Failed` (đã thử: 5 pod `Error`, ~3 phút).
- Thành công: `Complete 1/1` trong **8 giây**, pod `Completed` với READY `0/1` (bình thường).
- `spec.template` của Job không sửa được → chạy lại = xóa rồi tạo lại.

```powershell
kubectl -n tickethub wait --for=condition=complete job/migrate --timeout=180s
kubectl -n tickethub logs job/migrate
```

---

## 14. Thứ tự khởi động khi không có `depends_on`

Kubernetes không "chờ service kia healthy". Hệ thống **tự hội tụ**:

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
| `initContainers` | Chờ / chạy migration trước khi container chính chạy |
| Migrate lúc khởi động | `MigrateOnStartup` (#72) — đơn giản, nhưng nhiều bản sao migrate cùng lúc dễ đụng nhau |

Compose → Kubernetes:

| Compose | Kubernetes |
|---|---|
| `services.db` + volume `pgdata` | StatefulSet `db` + PVC `pgdata-db-0` + Service `db` |
| `redis` / `rabbitmq` / `mailpit` | Deployment + Service (tên Service = host) |
| `x-app-env` | ConfigMap `tickethub-config` |
| `secrets:` (file) | Secret `tickethub-secrets` `--from-file` |
| `migrate` + `service_completed_successfully` | Job `migrate` |
| `healthcheck:` | `readinessProbe` / `livenessProbe` |
| `ports: "5280:8080"` | Service `gateway` (ClusterIP) + `port-forward 5281:8080` |

---

## 15. Pod gọi ra máy: `host.docker.internal`

`localhost` trong pod là **chính pod**. Dịch vụ trong cluster → tên Service (`http://api:8080`, `db`); dịch vụ trên Windows → `host.docker.internal` (pod → node kind → Docker Desktop → máy).

| Cấu hình Identity | Giá trị | Vì sao |
|---|---|---|
| `Identity__Authority` | `https://localhost:7026/` | Phải khớp `iss` trong token (client trên máy lấy token ở localhost) |
| `MetadataAddress` | `https://host.docker.internal:7026/…` | Chỗ pod **thật sự gọi** để tải discovery + JWKS |

Đổi Authority sang `host.docker.internal` → `IDX10205: Issuer validation failed` (401). FakeGateway trên máy: `host.docker.internal:5118`.

---

## 16. Scale nhiều bản sao và HPA

`kubectl scale deployment/api --replicas=3` thì dễ; chạy **đúng** khi app **stateless**:

| Trạng thái | TicketHub để ở | Nhiều bản sao |
|---|---|---|
| Dữ liệu | Postgres | ✓ |
| Cache | Redis (`IDistributedCache`) | ✓ |
| SignalR | Redis backplane | ✓ |
| Job nền | Hangfire trên Postgres | ✓ |
| Outbox | MassTransit EF Outbox | ✓ |
| Rate limit gateway | **Bộ nhớ** từng gateway | ✗ *(suy luận: 2 gateway → giới hạn ×2)* |
| Migration | Job riêng, không chạy ở từng bản sao | ✓ |

**HPA** (HorizontalPodAutoscaler): controller tự đổi `replicas` theo CPU / bộ nhớ đọc từ **metrics-server**; pod phải khai `resources.requests.cpu` thì mới tính được %.

```powershell
kubectl -n tickethub autoscale deployment api --cpu-percent=50 --min=1 --max=5   # bản mới: --cpu=50%
kubectl -n tickethub get hpa -w
```

- **Đã thử chỉ phần thiếu metrics-server**: HPA vẫn tạo được; `TARGETS cpu: <unknown>/50%`, `ScalingActive False … FailedGetResourceMetric`; Deployment giữ nguyên 3/3 (không đụng `replicas`). Lỗi chỉ thấy trong `describe` / event.
- **Tự scale theo tải: CHƯA kiểm chứng** (cần metrics-server + `--kubelet-insecure-tls` trên kind + `resources.requests.cpu`).

---

## 17. kind và lệnh `kubectl` hay dùng

```powershell
kind create cluster --name kubelab                    # tự đổi context thành kind-kubelab
docker build -t kubelab-quotes:v1 src/29_Orchestration/KubeLab/KubeLab.Quotes
kind load docker-image kubelab-quotes:v1 --name kubelab   # chép image vào node, SAU MỖI LẦN build
kubectl config current-context                        # kiểm trước khi apply
docker start kubelab-control-plane                    # bật lại cluster đã tắt (~30 giây)
kind delete cluster --name kubelab
```

| Việc | Lệnh |
|---|---|
| Kiểm manifest không áp | `kubectl apply --dry-run=server -f k8s/30-api.yaml` |
| Áp | `kubectl apply -f k8s/30-api.yaml -f k8s/31-notification.yaml` |
| Xem | `kubectl -n tickethub get pods -o wide` · `get deploy,rs,pods` · `get svc,endpointslices` · `get pods,pvc` |
| Theo dõi | `kubectl -n tickethub get pods -w` |
| Chờ | `kubectl -n tickethub rollout status deployment/api` · `wait --for=condition=complete job/migrate` |
| Log | `kubectl -n tickethub logs job/migrate` · `logs -l app=api --prefix --since=1m --tail=-1` (có selector thì mặc định chỉ 10 dòng → `--tail=-1`) |
| Sự kiện, lý do lỗi | `kubectl -n kubelab describe pod <pod>` (phần Events) |
| Vào container | `kubectl -n tickethub exec db-0 -- psql -U postgres -d tickethub -c "…"` · `exec deploy/web -- wget -qO- http://quotes/quotes/random` |
| Mở cổng ra máy | `kubectl -n tickethub port-forward svc/gateway 5281:8080` (**terminal riêng**) |
| Scale / restart | `kubectl -n tickethub scale deployment/api --replicas=3` · `rollout restart deployment/api` |
| Xóa pod | `kubectl -n tickethub delete pod db-0 --wait=false` |
| Đọc Secret | `kubectl -n kubelab get secret quotes-secret -o jsonpath='{.data.Quotes__ApiKey}'` |
| Pod tạm để thử | `kubectl -n kubelab run curl --image=curlimages/curl:8.17.0 --restart=Never --rm -i --command -- sh -c '…'` |
| Dọn | `kubectl delete namespace tickethub` (mất cả PVC) |

Trạng thái pod hay gặp: `ImagePullBackOff` (không có image) · `CrashLoopBackOff` / `Error` (container chết) · `0/1 Running` (readiness lỗi) · `Completed` (Job xong).

---

## 18. Bẫy hay gặp

| Bẫy | Hậu quả | Cách tránh | README |
|---|---|---|---|
| Trùng tên resource Aspire | AppHost văng lúc khởi động | `…-db` + `connectionName` | [4.A](README.md#a-trùng-tên-resource-buổi-72) |
| Tên connection không khớp code | Thiếu connection string / nối nhầm Postgres compose | `connectionName:` đúng key code đọc | [4.B](README.md#b-tên-connection-không-khớp-code-buổi-72) |
| Database mới của AppHost rỗng | Ready vẫn Healthy, `/api/events` 500 `42P01` | `Database__MigrateOnStartup=true` | [4.E](README.md#e-database-mới-rỗng-buổi-72) |
| Quên `WaitFor` | Lỗi kết nối lúc khởi động | `WaitFor` mọi phụ thuộc | [4.F](README.md#f-quên-waitfor-buổi-72) |
| Quên `kind load` | `ImagePullBackOff` | `kind load docker-image` sau mỗi lần build | [4.H](README.md#h-quên-nạp-image-vào-kind-buổi-73-109) |
| Tag `latest` | `imagePullPolicy: Always` → `ImagePullBackOff` dù đã nạp | Tag cụ thể (`v1`) | [4.I](README.md#i-tag-latest-buổi-73) |
| Build lại cùng tag | Pod vẫn chạy image cũ | `rollout restart` hoặc tăng tag | [4.J](README.md#j-build-lại-cùng-tag-mà-pod-không-đổi-buổi-73-109) |
| Service sai selector | Không báo lỗi, EndpointSlice rỗng | `kubectl get endpointslices` | [4.K](README.md#k-selector-không-khớp-label-buổi-73) |
| Tưởng Service chia đều request | Một pod nhận hết (30 / 0 / 0) | Biết chia theo kết nối, **đo** | [4.L](README.md#l-tưởng-service--scale-chia-đều-mọi-request-buổi-73-109) |
| Sửa ConfigMap rồi chờ | App vẫn giá trị cũ | `rollout restart` | [4.M](README.md#m-sửa-configmap-rồi-chờ-app-đổi-buổi-73) |
| Coi Secret là mã hóa | Lộ mật khẩu | RBAC, không commit Secret thật | [4.N](README.md#n-coi-secret-là-an-toàn-buổi-73) |
| Liveness kiểm DB | Mọi pod restart liên tục | Phụ thuộc để ở readiness | [4.O](README.md#o-liveness-kiểm-phụ-thuộc-buổi-73) |
| Rollout rơi request | 3 / 60 lỗi (2 / 60 có readiness) | `preStop` chờ, client retry | [4.P](README.md#p-rollout-vẫn-rơi-vài-request-buổi-73) |
| RabbitMQ `.erlang.cookie: eacces` | Pod chết liên tục | `emptyDir` cho `/var/lib/rabbitmq`, `initialDelaySeconds` cho probe | [4.Q](README.md#q-rabbitmq-erlangcookie-eacces-buổi-109) |
| Migration bundle thiếu config | Job `Failed` sau 5 lần | Job dùng chung ConfigMap với Api | [4.R](README.md#r-migration-bundle-thiếu-cấu-hình-buổi-109) |
| Context đổi sau `kind create cluster` | Lệnh đi nhầm cluster | `kubectl config current-context` | [4.S](README.md#s-kubectl-đổi-context-sau-kind-create-cluster-buổi-109) |
| Pod gọi `localhost` / đổi Authority | Không kết nối / 401 `IDX10205` | `host.docker.internal`, chỉ đổi `MetadataAddress` | [4.T](README.md#t-pod-gọi-localhost-buổi-109) |
| Trạng thái trong RAM | Sai khi nhiều bản sao | Đưa ra Redis / Postgres | [4.U](README.md#u-trạng-thái-trong-bộ-nhớ-buổi-109) |
| Xóa pod DB | 500 `57P01` (không chỉ 503) | `EnableRetryOnFailure` | [4.V](README.md#v-xóa-pod-db--500-chứ-không-chỉ-503-buổi-109) |
| Sai trường / thụt lề manifest | `unknown field`, YAML không parse | `kubectl apply --dry-run=server` | [4.W](README.md#w-lỗi-hay-gặp-khi-tự-viết-manifest-buổi-73-109) |
| `port-forward` chung terminal, quên `@host` | `Unable to connect` / request vào compose | Terminal riêng, `@host` = 5281 | [4.X](README.md#x-port-forward-chung-terminal-quên-đổi-host-buổi-109) |

## 19. Câu hỏi phỏng vấn hay gặp

**Câu 1: .NET Aspire là gì? Có thay được compose / Kubernetes không?**
Công cụ điều phối **lúc dev**: AppHost mô tả hệ thống bằng C#, DCP chạy container + project (process trên máy, debug được), dashboard xem resource, log, trace, metrics. Không chạy production; deploy vẫn là image + compose / Kubernetes (Aspire có thể xuất manifest). → xem [mục 1](#1-aspire-apphost-dcp-dashboard) và [mục 4](#4-aspire-compose-hay-kubernetes)

**Câu 2: Aspire truyền connection string cho project thế nào? App có phải sửa code không?**
`WithReference` đặt **biến môi trường** (`ConnectionStrings__TicketHub`, `services__…`, `OTEL_…`); cấu hình .NET đọc biến môi trường đè appsettings (`__` = `:`) nên app không biết mình chạy dưới Aspire. `connectionName` tách tên resource khỏi key connection string. Chỉ phải thêm migration lúc khởi động (database mới rỗng) và resolver cho YARP. → xem [mục 2](#2-resource-withreference-và-biến-môi-trường)

**Câu 3: Service discovery của Aspire khác DNS trong compose / Kubernetes thế nào?**
Compose / Kubernetes: tên service là **DNS** thật (`http://api:8080`). Aspire chạy process trên máy, cổng ngẫu nhiên → tên logic `http://tickethub-api` được tra trong **cấu hình** `services__tickethub-api__http__0`; YARP cần `AddServiceDiscoveryDestinationResolver()`. → xem [mục 3](#3-service-discovery-cho-yarp)

**Câu 4: Kubernetes giải quyết gì mà Docker Compose không làm được?**
Compose chạy trên một máy, `up` một lần rồi thôi. Kubernetes giữ **trạng thái mong muốn** và controller **đối chiếu liên tục**: tự thay pod hỏng (kể cả sang node khác), nhiều bản sao + chia tải, rolling update / rollback, scale. → xem [mục 5](#5-kubernetes-trạng-thái-mong-muốn-và-cluster)

**Câu 5: Kể các thành phần của một cluster Kubernetes.**
- Control plane: API server (cửa vào duy nhất), etcd (lưu object), scheduler (chọn node), controller manager (vòng lặp đối chiếu).
- Mỗi node: kubelet (chạy pod, chạy probe), container runtime (containerd), kube-proxy (luật mạng cho Service). → xem [mục 5](#5-kubernetes-trạng-thái-mong-muốn-và-cluster)

**Câu 6: Pod, ReplicaSet, Deployment khác nhau thế nào? Xóa một pod của Deployment thì sao?**
Pod: container chạy thật, có IP, dùng một lần. ReplicaSet: giữ đúng N pod theo template. Deployment: quản lý ReplicaSet, đổi template → ReplicaSet mới (rolling update, `rollout undo`). Xóa pod → ReplicaSet tạo ngay pod **mới** (tên mới, IP mới); container chết trong pod thì kubelet restart container (cùng tên, cùng IP). → xem [mục 7](#7-pod) và [mục 8](#8-deployment--replicaset--pod-rollout)

**Câu 7: Service là gì? Vì sao không gọi thẳng IP pod? Có những loại Service nào?**
IP pod đổi mỗi lần tạo lại, có nhiều pod, pod hỏng phải bị loại → Service cho ClusterIP + tên DNS cố định, chọn pod theo label, chỉ gửi tới pod Ready (EndpointSlice). Loại: ClusterIP, NodePort, LoadBalancer (+ headless cho client tự thấy từng pod). → xem [mục 9](#9-service-dns-và-chia-tải-theo-kết-nối)

**Câu 8: Scale Api lên 3 pod nhưng một pod nhận hết request. Vì sao?**
kube-proxy chia theo **kết nối TCP**, chọn pod lúc mở kết nối. `HttpClient` / YARP giữ keep-alive → mọi request đi một pod (đo: 30 / 0 / 0); song song thì YARP mở thêm kết nối nhưng vẫn lệch (27 / 21 / 12, lab 46 / 14 / 0). Muốn đều: gateway thấy từng pod (headless) hoặc service mesh. → xem [mục 9](#9-service-dns-và-chia-tải-theo-kết-nối)

**Câu 9: ConfigMap và Secret khác nhau thế nào? Secret có an toàn không? Đổi ConfigMap thì app có nhận không?**
Cùng là key/value đưa vào pod qua `env` / `envFrom` / volume; Secret dành cho dữ liệu nhạy cảm nhưng chỉ **base64**, không phải mật mã → bảo vệ bằng RBAC, mã hóa etcd, Vault. Biến môi trường chỉ đọc lúc container khởi động → phải `rollout restart`. → xem [mục 10](#10-configmap-và-secret)

**Câu 10: Liveness, readiness và startup probe khác nhau thế nào? Có nên kiểm DB trong liveness?**
Liveness lỗi → restart container; readiness lỗi → bỏ khỏi Service, không restart; startup hoãn hai probe kia khi app khởi động chậm. Không kiểm DB trong liveness: DB chết → mọi pod restart liên tục mà không chữa được; DB để ở readiness. → xem [mục 11](#11-probe-liveness-readiness-startup)

**Câu 11: StatefulSet khác Deployment thế nào? Khi nào dùng?**
StatefulSet cho pod **danh tính cố định** (`db-0`), tạo lần lượt, mỗi pod một PVC riêng từ `volumeClaimTemplates`; pod thay thế vẫn tên `db-0` (UID mới) và gắn lại đúng PVC → dữ liệu còn. Dùng cho database / broker; app stateless dùng Deployment. Production thường dùng database được quản lý hoặc operator. → xem [mục 12](#12-statefulset-và-persistentvolumeclaim)

**Câu 12: Chạy database migration trên Kubernetes thế nào?**
Một **Job** chạy migration bundle tới khi thành công (`backoffLimit`, `restartPolicy: Never` → mỗi lần thử một pod mới), chạy trước khi apply Api; hoặc `initContainer`; tránh migrate lúc khởi động khi có nhiều bản sao. Bẫy TicketHub: bundle chạy `Program.cs` của Api nên cần cùng ConfigMap. → xem [mục 13](#13-job) và [mục 14](#14-thứ-tự-khởi-động-khi-không-có-depends_on)

**Câu 13: Kubernetes không có `depends_on`. Xử lý thứ tự khởi động thế nào?**
Để hệ **tự hội tụ**: app chịu được phụ thuộc chưa sẵn (container chết → chạy lại với backoff, readiness 503 tới khi phụ thuộc lên); thứ tự do script / công cụ triển khai (`kubectl wait`, Helm hook, sync wave) hoặc `initContainers`. → xem [mục 14](#14-thứ-tự-khởi-động-khi-không-có-depends_on)

**Câu 14: App cần gì để chạy nhiều bản sao? HPA hoạt động thế nào?**
Stateless: dữ liệu, cache, SignalR backplane, job nền, outbox nằm ngoài process (Postgres / Redis); thứ trong RAM (rate limiter cục bộ) sẽ sai. HPA đọc CPU / bộ nhớ từ metrics-server, cần `resources.requests.cpu`; thiếu metrics-server thì HPA vẫn tạo được nhưng `<unknown>`, không đụng `replicas` (đã thử; tự scale theo tải chưa thử). → xem [mục 16](#16-scale-nhiều-bản-sao-và-hpa)

**Câu 15: Rolling update có đảm bảo không rơi request không?**
Không hẳn: đo thật 3 / 60 lỗi khi không probe, 2 / 60 khi có readiness — pod cũ tắt trước khi kube-proxy gỡ IP. Giảm bằng readiness, `lifecycle.preStop` chờ vài giây, graceful shutdown và client retry. → xem [mục 8](#8-deployment--replicaset--pod-rollout) và [mục 18](#18-bẫy-hay-gặp)
