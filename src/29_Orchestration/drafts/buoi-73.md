# Nháp buổi 73: Kubernetes cơ bản — Pod, Deployment, Service, ConfigMap / Secret

> Lab: [KubeLab](../KubeLab/) — hai service nhỏ **Quotes** (trả câu trích dẫn + tên pod) và **Web** (gọi Quotes qua HTTP), chạy trên cluster **kind** trong Docker Desktop.
> Công cụ (đã có trên máy): `kubectl` 1.36 (đi kèm Docker Desktop), `kind` 0.33 (Claude cài qua winget — **mở terminal mới** để có lệnh `kind`).

---

## 1. Mục tiêu (→ README mục 1)

- Hiểu Kubernetes giải quyết gì mà compose không làm được: **trạng thái mong muốn** + vòng lặp tự sửa.
- Biết các thành phần của cluster (control plane, node) ở mức đủ để đọc lỗi.
- Viết manifest YAML cho **Pod**, **Deployment**, **Service**, **ConfigMap**, **Secret**; áp bằng `kubectl apply`.
- Thấy tận mắt: pod chết → Deployment tạo lại; Service cho một tên cố định và chia tải; đổi ConfigMap không tự vào pod đang chạy; liveness khác readiness.

---

## 2. Bản chất (→ README mục 2)

### A. Vì sao cần Kubernetes

Compose (#58) chạy container trên **một máy** theo file YAML: lệnh `up` tạo container rồi thôi. Máy chết → hết; muốn 3 bản sao trên 3 máy, thay phiên bản không gián đoạn, tự thay container hỏng → compose không làm.

Kubernetes làm việc theo kiểu **khai báo (declarative)**:

- Bạn ghi **trạng thái mong muốn** (desired state): "có 3 pod Quotes chạy image v1".
- Kubernetes lưu nó, rồi các **controller** chạy **vòng lặp đối chiếu** (reconcile loop) mãi mãi: so trạng thái thật với mong muốn → lệch thì sửa (thiếu pod → tạo, thừa → xóa, image khác → thay dần).

Nên bạn không ra lệnh "khởi động lại pod X"; bạn sửa mong muốn, hoặc xóa pod rồi để controller tự bù.

### B. Cluster gồm gì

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

### C. Object và manifest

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

### D. Pod

**Pod** = đơn vị nhỏ nhất Kubernetes chạy: một (hoặc vài) container **chung một IP**, chung vòng đời.

- Mỗi pod có IP riêng trong **mạng pod** (`10.244.x.x`) — chỉ đi được từ trong cluster, **không** gọi được từ Windows.
- Process trong container chết → **kubelet khởi động lại container** trong chính pod đó (`restartPolicy: Always`, cột `RESTARTS` tăng; tên, IP giữ nguyên).
- **Pod bị xóa** (hoặc node chết) → pod đơn lẻ **mất hẳn**, không ai tạo lại. Pod là thứ dùng một lần → không ai tạo pod trực tiếp ngoài lúc học.

### E. Deployment → ReplicaSet → Pod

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

### F. Service

IP pod đổi mỗi lần pod được tạo lại, và có nhiều pod → client cần **một địa chỉ cố định**. Đó là **Service**:

- Service chọn pod bằng **selector** (`app: quotes`), có một **ClusterIP** cố định (`10.96.x.x`) và một **tên DNS**: `quotes` (cùng namespace) / `quotes.kubelab.svc.cluster.local` (đầy đủ).
- Danh sách pod đứng sau Service nằm trong **EndpointSlice**; chỉ pod **Ready** mới được nhận traffic.
- `port` = cổng của Service (client gọi `http://quotes:80`), `targetPort` = cổng container (8080).
- **kube-proxy** chia tải **theo kết nối TCP**, không theo request: client giữ kết nối keep-alive (như `HttpClient`) thì mọi request trên kết nối đó vào cùng một pod.
- Loại Service: **ClusterIP** (mặc định, chỉ trong cluster) · **NodePort** (mở cổng trên mọi node) · **LoadBalancer** (xin IP ngoài từ cloud). Học máy local: `kubectl port-forward`.
- Giống compose: tên service = host (`http://api:8080`, #58). Khác: phía sau là nhiều pod, có chia tải, pod hỏng bị loại ra.

### G. ConfigMap và Secret

Tách cấu hình khỏi image (như `environment:` / `.env` của compose):

- **ConfigMap**: cặp key/value thường. **Secret**: cặp key/value nhạy cảm (mật khẩu, khóa API).
- Đưa vào pod bằng biến môi trường (`env` / `envFrom`) hoặc gắn thành file (volume).
- Key `Quotes__Greeting` → biến môi trường → .NET đọc `Quotes:Greeting` (giống #20, #72).
- Secret chỉ là **base64** — mã hóa để chở dữ liệu nhị phân, **không phải mật mã**: ai đọc được Secret thì giải được. Bảo vệ thật bằng phân quyền (RBAC), mã hóa etcd, hoặc kho ngoài (Vault, Key Vault).
- Biến môi trường được đọc **lúc container khởi động** → sửa ConfigMap / Secret không vào pod đang chạy; phải tạo lại pod: `kubectl rollout restart deployment/quotes`.

### H. Probe: liveness và readiness

kubelet gọi định kỳ endpoint health của container (#71: `/health/live`, `/health/ready`):

| Probe | Hỏi | Lỗi thì |
|---|---|---|
| **livenessProbe** | "Process còn sống không, hay treo cứng?" | **Khởi động lại container** |
| **readinessProbe** | "Nhận traffic được chưa?" | **Bỏ pod khỏi Service** (pod vẫn chạy, không restart); khỏi thì vào lại |
| startupProbe | "Khởi động xong chưa?" (app khởi động chậm) | Chưa xong thì tạm hoãn hai probe trên |

Vì vậy ở #71: live **không** kiểm DB (DB chết mà restart app cũng vô ích), ready **có** kiểm DB (DB chết → ngừng nhận request).

### I. Compose hay Kubernetes

| | Compose | Kubernetes |
|---|---|---|
| Chạy ở | Một máy | Cluster nhiều máy |
| Kiểu | Chạy lệnh `up` một lần | Mong muốn + controller sửa liên tục |
| Container hỏng | `restart:` trên chính máy đó | Tạo lại pod, kể cả sang node khác |
| Nhiều bản sao + chia tải | Hạn chế | Deployment `replicas` + Service |
| Đổi phiên bản | Dừng rồi chạy lại | Rolling update, `rollout undo` |
| Hợp với | Dev, demo, hệ nhỏ một máy | Production nhiều service, cần scale / tự hồi phục |

---

## 3. Thực hành (→ README mục 3.A)

### A. Đã tạo sẵn

- [KubeLab.Quotes](../KubeLab/KubeLab.Quotes/Program.cs): `GET /quotes/random` → `{ pod, greeting, apiKeyLength, quote }` (`pod` = tên máy = tên pod; `greeting` từ `Quotes:Greeting`; `apiKeyLength` = độ dài `Quotes:ApiKey`, không in khóa). `/health/live`, `/health/ready`; `POST /lab/live/{true|false}`, `POST /lab/ready/{true|false}` để làm hỏng tay.
- [KubeLab.Web](../KubeLab/KubeLab.Web/Program.cs): `GET /` gọi Quotes một lần; `GET /spread?n=30` gọi Quotes n lần bằng **cùng một HttpClient**, đếm mỗi pod trả lời bao nhiêu lần.
- `Dockerfile` cho mỗi project (multi-stage, alpine, như #57). Cả hai đã vào `learning-notes.slnx`.
- [k8s/](../KubeLab/k8s/): `00-namespace.yaml` và **`04-web.yaml` viết sẵn làm mẫu**; `01`, `02`, `03`, `05` có `TODO (bước N)` — bạn viết.

Mọi lệnh chạy ở thư mục gốc `learning-notes`. Tiện thì đặt: `$k = "src/29_Orchestration/KubeLab/k8s"`.

### B. Các bước

**Bước 1 — Dựng cluster, nạp image.** Đọc mục 2.A–C. Mở terminal **mới** (để có `kind`), rồi:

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

**Bước 2 — Một Pod (tự viết `01-quotes-pod.yaml`).** Đọc mục 2.D.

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

**Bước 3 — Deployment (tự viết `02-quotes-deployment.yaml`, phần `TODO (bước 3)`).** Đọc mục 2.E; xem `04-web.yaml` làm mẫu.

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
- **Nhận xét:** sai. Số pod thì vẫn **3** (ReplicaSet bù ngay), nhưng pod bù là **pod mới hoàn toàn**: tên mới (đuôi ngẫu nhiên khác), IP mới. ReplicaSet không "hồi sinh" pod đã xóa — nó chỉ đếm "có 2, cần 3" rồi tạo thêm một pod theo `template`. Giữ tên + IP là chuyện của `kill 1` ở bước 1 (container chết **trong** pod còn sống). Chính vì IP pod đổi liên tục nên mới cần Service (bước 4).
- **Code (lần đầu):** `appVersion` → phải là `apiVersion`; `kind: Development` → `Deployment`; thiếu `template`. **Lần hai:** cấu trúc đúng (`selector` khớp label `app: quotes`, `template` không có `name`), nhưng image là `quay.io/nhatminhle/kubelab-quotes:1.0.0` — image của **người lạ trên registry công khai** (có lẽ do gợi ý tự động của editor), không phải image bạn build → phải là `kubelab-quotes:v1`. Kéo image lạ = chạy code của người khác trong cluster của mình; với kind nó còn phải tải từ internet thay vì dùng image đã `kind load`. **Claude sửa (theo yêu cầu):** image → `kubelab-quotes:v1`; `kubectl apply --dry-run=server` → `deployment.apps/quotes created (server dry run)`.
- **Bạn chạy:** lần đầu lỗi do cách gõ (`$k` chưa đặt trong terminal mới → đường dẫn `/02-…`; đứng ở thư mục TicketHub; dán nguyên `<tên một pod quotes>` → PowerShell hiểu `<` là toán tử). Lần hai: 3 pod `-hvxh9` (10.244.0.7), `-r4sgb` (.6), `-xj2jj` (.8). Xóa `-hvxh9` → vẫn 3 pod, thêm **`-974w4` IP 10.244.0.9** — tên mới, IP mới, đúng đáp án. ReplicaSet tên **`quotes-66cdfc7cc4` — trùng hash với cluster thử của Claude**: hash tính từ nội dung `template`, cùng template → cùng hash. `scale 5` → thêm `-jmzm2`, `-xwcwx` (`ContainerCreating`); `scale 3` → hai pod **mới nhất** đó bị `Terminating`, ba pod cũ giữ nguyên (khi giảm, ReplicaSet ưu tiên xóa pod trẻ hơn).

**Bước 4 — Service + Web (tự viết `03-quotes-service.yaml`).** Đọc mục 2.F.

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

**Bước 5 — ConfigMap + Secret (tự viết `05-quotes-config.yaml` + `TODO (bước 5)` trong Deployment).** Đọc mục 2.G.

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
- **Bất ngờ:** gọi `http://quotes` **ngay sau** khi rollout báo xong (cả hai lần) → `wget: can't connect to remote host (10.96.180.128): Operation timed out`; vài giây sau gọi lại thì 5/5 thành công. Đo kỹ: vừa `rollout restart` vừa gọi 60 lần (mỗi 0,2 giây) → **57 ok / 3 lỗi** khi chưa có probe. Xem bước 6 và bẫy 4.I.

**Bước 6 — Probe (`TODO (bước 6)` trong Deployment).** Đọc mục 2.H. Apply lại, chờ rollout xong, rồi làm hỏng **hai pod khác nhau**:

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
- **Rollout có probe:** đo lại như bước 5 → **58 ok / 2 lỗi** (hai lần như nhau). Readiness chặn được pod **mới** chưa sẵn sàng, nhưng vẫn lỗi ở pod **cũ đang tắt** → bẫy 4.I.

**Dọn dẹp:**

```powershell
kubectl delete namespace kubelab      # xóa mọi thứ trong ngăn
kind delete cluster --name kubelab    # xóa luôn cluster (container node)
```

**Kết quả buổi:** hai service chạy trên cluster local: 3 pod Quotes sau Service `quotes`, Web gọi qua DNS `http://quotes`, cấu hình từ ConfigMap / Secret, probe quyết định restart và nhận traffic.

---

## 4. Bẫy thường gặp (→ README mục 4)

### A. Quên nạp image vào kind
Image build bằng `docker build` nằm trong Docker Desktop; node kind không thấy → `ImagePullBackOff`. Đã thử: `kubelab-nope:v1` → `ImagePullBackOff` sau 25 giây. `kind load docker-image` sau **mỗi lần** build lại.

### B. Tag `latest`
Không ghi tag hoặc tag `latest` → `imagePullPolicy` mặc định **`Always`** → luôn kéo từ registry → `ImagePullBackOff` dù đã `kind load`. Đã thử: `kubelab-quotes:latest` (đã nạp) → `ImagePullBackOff`, `imagePullPolicy: Always`. Dùng tag cụ thể (`v1`) → mặc định `IfNotPresent`.

### C. Build lại cùng tag mà pod không đổi
Build lại `v1` + `kind load` nhưng template không đổi → Deployment không tạo pod mới, pod cũ chạy image cũ. Cần `kubectl rollout restart deployment/quotes` (hoặc tăng tag `v2` và sửa manifest — cách đúng).

### D. Selector không khớp label
`selector.matchLabels` phải khớp `template.metadata.labels` (Deployment báo lỗi ngay); Service sai selector thì **không lỗi** — chỉ có EndpointSlice rỗng → gọi Service bị từ chối kết nối *(suy luận)*. Kiểm bằng `kubectl get endpointslices`.

### E. Tưởng Service chia đều mọi request
Chia theo **kết nối**: `HttpClient` keep-alive → một pod nhận hết (bước 4: 30 / 0 / 0). Chia theo request cần client tự chọn, hoặc service mesh / proxy L7. `port-forward svc/...` cũng chỉ vào một pod.

### F. Sửa ConfigMap rồi chờ app đổi
Biến môi trường không cập nhật trong pod đang chạy → `rollout restart`. (ConfigMap gắn dạng **file** thì file được cập nhật sau ít phút, nhưng app vẫn phải tự đọc lại.)

### G. Coi Secret là an toàn
Base64 ≠ mã hóa. Không commit file Secret có giá trị thật vào Git (như `.env`, #59).

### H. Liveness kiểm phụ thuộc
Liveness gọi DB → DB chết → **mọi** pod bị restart liên tục mà DB vẫn chết. Phụ thuộc chỉ để ở readiness (#71).


### I. Rollout vẫn rơi vài request
Đo trên cluster của bạn: `rollout restart` trong lúc gọi liên tục → **3 / 60 lỗi** (không probe), **2 / 60** (có readiness). Pod cũ nhận SIGTERM, .NET tắt ngay, trong khi kube-proxy **chưa kịp** gỡ IP của nó khỏi luật mạng → request mới vẫn được gửi tới pod đã chết → timeout *(suy luận nguyên nhân; số lỗi là đo thật)*. Cách xử lý thường gặp: `lifecycle.preStop` chờ vài giây trước khi tắt, client có retry — để buổi 109.
---

## 5. Câu hỏi tự kiểm tra (→ README mục 5, câu 4–6)

**Câu hỏi 4:** "Trạng thái mong muốn" và "vòng lặp đối chiếu" là gì? Lấy ví dụ bước 3 (xóa pod) để giải thích.

- **Đáp án:** **Trạng thái mong muốn** là cái bạn khai trong `spec` ("Deployment quotes, 3 bản sao, image v1"), lưu trong etcd. **Vòng lặp đối chiếu**: controller liên tục so trạng thái thật với mong muốn và làm cho chúng khớp. Bước 3: bạn xóa pod `-hvxh9` → ReplicaSet controller thấy "có 2, muốn 3" → tạo `-974w4`. Bạn không ra lệnh "tạo lại pod"; bạn chỉ làm lệch trạng thái thật, hệ thống tự kéo về. Tương tự `scale 5` (sửa mong muốn → tạo thêm 2) và `scale 3` (thừa 2 → xóa 2 pod trẻ nhất).

**Câu hỏi 5:** Pod, ReplicaSet, Deployment, Service khác nhau thế nào? Vì sao không gọi thẳng IP pod?

- **Đáp án:** **Pod** — một (vài) container chạy thật, có IP, dùng một lần. **ReplicaSet** — giữ đúng N pod theo một `template`. **Deployment** — quản lý ReplicaSet: đổi template → ReplicaSet mới, rolling update, `rollout undo`. **Service** — tên DNS + ClusterIP cố định, chọn pod theo label, chỉ đưa traffic tới pod Ready, chia tải theo kết nối. Không gọi thẳng IP pod vì IP đổi mỗi khi pod được tạo lại (bước 3: `.7` → `.9`), có nhiều pod cần chia tải, và pod hỏng phải bị loại ra — Service lo cả ba.

**Câu hỏi 6:** Liveness và readiness khác nhau thế nào? Endpoint nào ở TicketHub (#71) nên gắn vào probe nào, vì sao?

- **Đáp án:** **Liveness** hỏi "process có treo không" → lỗi thì **restart container**. **Readiness** hỏi "có nhận traffic được không" → lỗi thì **bỏ pod khỏi Service**, không restart (bước 6: A `0/1`, `RESTARTS 0`; B `RESTARTS 1`). TicketHub: **`/health/live` → livenessProbe** (không kiểm phụ thuộc: DB chết mà restart TicketHub cũng không chữa được, chỉ làm mọi pod restart liên tục); **`/health/ready` → readinessProbe** (kiểm DB, RabbitMQ: DB chết → ngừng nhận request, DB sống lại → tự nhận lại). Lưu ý RabbitMQ chết chỉ `Degraded` = vẫn 200 → pod vẫn nhận traffic (đúng ý: outbox giữ message).

---

## 6. Checklist (→ README mục 6)

- [x] **Buổi 73:** ⭐ Kubernetes cơ bản: Pod, Deployment, Service, ConfigMap / Secret; chạy 2 service trên cluster local
