# Nháp buổi 109: PROJECT — đưa TicketHub lên Kubernetes local và scale

> Làm trong repo TicketHub, thư mục mới [`k8s/`](../../../../TicketHub/k8s/). Cluster: dùng lại **`kind-kubelab`** của buổi 73 (namespace riêng `tickethub`).
> Chuẩn bị như mọi lần: Identity (7026) và FakeGateway (5118) chạy trên máy. Compose **có thể để chạy** — hai bên không dùng chung cổng (gateway trên Kubernetes mở ra cổng **5281**).

---

## 1. Mục tiêu (→ README mục 1)

- Chuyển cả hệ compose của TicketHub (Postgres, Redis, RabbitMQ, Mailpit, migration, Api, Notification, Gateway) sang manifest Kubernetes.
- Biết thêm ba object: **StatefulSet + PersistentVolumeClaim** (database giữ dữ liệu), **Job** (việc chạy một lần), **Secret tạo từ file**.
- Scale Api lên nhiều bản sao và thấy những gì **không** tự nhiên chạy đều: chia tải qua gateway, dữ liệu khi database bị xóa pod.

---

## 2. Bản chất (→ README mục 2)

### A. Compose → Kubernetes: đổi gì

| Compose | Kubernetes |
|---|---|
| `services.db` + volume `pgdata` | **StatefulSet** `db` + **PVC** `pgdata-db-0` + Service `db` |
| `services.redis` / `rabbitmq` / `mailpit` | Deployment + Service (tên Service = host, như compose) |
| `x-app-env` | **ConfigMap** `tickethub-config` |
| `secrets:` (file trong `secrets/`) | **Secret** `tickethub-secrets` tạo **từ chính các file đó** |
| `migrate` + `depends_on: service_completed_successfully` | **Job** `migrate` (không có `depends_on` — xem mục D) |
| `healthcheck:` | `readinessProbe` / `livenessProbe` (endpoint #71) |
| `ports: "5280:8080"` | Service `gateway` (ClusterIP) + `kubectl port-forward` (máy local) |
| `host.docker.internal` | Vẫn dùng được: pod → node kind (container Docker) → Docker Desktop → máy Windows |

### B. StatefulSet và PersistentVolumeClaim

Deployment coi pod là **giống hệt nhau, thay được**: tên ngẫu nhiên, không có ổ đĩa riêng. Database thì khác: cần **tên ổn định** và **ổ đĩa đi theo nó**.

- **PersistentVolumeClaim (PVC)** — "xin một ổ đĩa 1Gi". Cluster cấp một **PersistentVolume (PV)** qua **StorageClass** (kind có sẵn `standard`, ghi vào thư mục trong container node).
- **StatefulSet** — như Deployment nhưng: pod tên **cố định theo số thứ tự** (`db-0`, `db-1`…), mỗi pod một PVC riêng tạo từ `volumeClaimTemplates` (`pgdata-db-0`). Pod `db-0` bị xóa → pod mới **vẫn tên `db-0`** và gắn lại **đúng PVC cũ** → dữ liệu còn.
- Xóa StatefulSet **không** xóa PVC (dữ liệu an toàn); muốn mất dữ liệu phải xóa PVC.
- Production: database thường **không** chạy trong cluster tự quản mà dùng dịch vụ quản lý (Azure Database for PostgreSQL, RDS…) hoặc operator chuyên dụng. Ở đây là để học.

### C. Job

**Job** chạy pod **tới khi thành công** rồi dừng (khác Deployment: chạy mãi).

- `restartPolicy: Never` → lỗi thì Job tạo **pod mới** cho lần thử sau; `OnFailure` → chạy lại container trong pod cũ.
- `backoffLimit: 4` → tối đa 4 lần thử lại (chờ tăng dần 10s, 20s, 40s…), hết thì Job `Failed`.
- Chạy lại Job: xóa rồi tạo lại (`spec.template` của Job không sửa được sau khi tạo).

### D. Không có `depends_on`

Kubernetes không có "chờ service kia healthy rồi mới chạy". Cách làm:

1. App **tự chịu được** phụ thuộc chưa sẵn sàng: lỗi lúc khởi động → container chết → kubelet chạy lại (backoff); hoặc readiness `503` tới khi phụ thuộc lên.
2. Thứ tự do **người chạy** (ở đây: chờ `db` Ready → chạy Job → chờ Job xong → Api), hoặc `initContainers` chờ trước khi container chính chạy.

### E. Secret từ file

```powershell
kubectl -n tickethub create secret generic tickethub-secrets `
  --from-file=ConnectionStrings__TicketHub=secrets/tickethub_connection.txt `
  --from-file=ConnectionStrings__Notification=secrets/notification_connection.txt `
  --from-file=POSTGRES_PASSWORD=secrets/postgres_password.txt
```

`key=đường dẫn file` → nội dung file thành giá trị. **Không** ghi file YAML Secret có mật khẩu vào Git — tạo bằng lệnh từ file ngoài repo (như compose #59). Lưu ý file có dấu xuống dòng ở cuối → giá trị cũng có (mật khẩu sai). File của TicketHub không có.

### F. Scale: cần gì để chạy nhiều bản sao

`kubectl scale deployment/api --replicas=3` dễ; chạy **đúng** khi nhiều bản sao thì app phải **stateless** — trạng thái nằm ngoài process:

| Trạng thái | TicketHub để ở đâu | Nhiều bản sao |
|---|---|---|
| Dữ liệu | Postgres | ✓ |
| Cache | Redis (`IDistributedCache`, #32) | ✓ — cùng một cache |
| SignalR | Redis backplane (`AddStackExchangeRedis`) | ✓ — client nối pod A vẫn nhận tin pod B phát |
| Job nền | Hangfire lưu trong Postgres | ✓ — mỗi job một server nhận |
| Outbox | MassTransit EF Outbox (khóa trong DB) | ✓ |
| Rate limit ở gateway | **bộ nhớ** của từng gateway | ✗ — 2 gateway → giới hạn thành 2 lần *(suy luận)* |

### G. Chia tải và HPA

- Service chia **theo kết nối** (#73). YARP giữ kết nối keep-alive tới `http://api:8080` → gọi tuần tự thì một pod nhận hết; gọi song song thì YARP mở thêm kết nối → chia được một phần.
- **HorizontalPodAutoscaler (HPA)**: tự đổi `replicas` theo CPU / bộ nhớ (đọc từ **metrics-server**) — ví dụ giữ CPU trung bình 50%, từ 1 tới 5 pod. Pod phải khai `resources.requests.cpu` thì HPA mới tính được %. *(lý thuyết — chưa thử trên máy này)*

---

## 3. Thực hành (→ README mục 3.A)

### A. Đã tạo sẵn (TicketHub `k8s/`)

- **Viết sẵn:** `00-namespace.yaml`, `11-infra.yaml` (Redis, RabbitMQ, Mailpit), `20-config.yaml` (ConfigMap), `31-notification.yaml`, `32-gateway.yaml`.
- **Bạn viết** (có `TODO (bước N)` + gợi ý từng trường): `10-postgres.yaml` (bước 2), `21-migrate-job.yaml` (bước 3), `30-api.yaml` (bước 4).

Mọi lệnh chạy ở thư mục gốc **TicketHub**. Kiểm context trước: `kubectl config current-context` → `kind-kubelab` (nếu cluster đang tắt: `docker start kubelab-control-plane`, chờ ~30 giây).

### B. Các bước

**Bước 1 — Image, namespace, Secret.** Đọc mục 2.A, 2.E.

```powershell
docker build -t tickethub-api:v1 --target final .
docker build -t tickethub-migrate:v1 --target migrate .
docker build -t tickethub-notification:v1 src/Services/Notification
docker build -t tickethub-gateway:v1 src/Gateway
kind load docker-image tickethub-api:v1 tickethub-migrate:v1 tickethub-notification:v1 tickethub-gateway:v1 --name kubelab
kubectl apply -f k8s/00-namespace.yaml
# lệnh create secret ở mục 2.E
kubectl -n tickethub get secret tickethub-secrets      # DATA 3
```

- **Bạn chạy:** lần đầu `docker build -t tickethub-api:v1 --target final` thiếu dấu `.` (build context) → `'docker buildx build' requires 1 argument`. Sau khi sửa (Claude kiểm): context `kind-kubelab`; trong node có `tickethub-api:v1` (66,4MB), `-gateway` (57,1MB), `-migrate` (113MB — chứa 3 bundle tự chạy, có runtime riêng), `-notification` (62,9MB); Secret `tickethub-secrets` **DATA 3**.

**Bước 2 — Postgres (tự viết `10-postgres.yaml`).** Đọc mục 2.B.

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
- RabbitMQ lần đầu (chưa có `emptyDir`) chết liên tục: `Error when reading /var/lib/rabbitmq/.erlang.cookie: eacces` → bẫy 4.B, file `11-infra.yaml` đã sửa sẵn.
</details>

- **Bạn đoán:** không giống — tên cố định `db-0`, thêm bản sao thì tăng số thứ tự, không ngẫu nhiên; PVC tên = `<tên volumeClaimTemplate>-<tên pod>`.
- **Nhận xét:** đúng cả hai → `db-0` và `pgdata-db-0`. Thêm một ý: chính vì tên cố định nên StatefulSet mới **gắn lại đúng PVC** khi pod được tạo lại (`db-0` luôn đi với `pgdata-db-0`) — kiểm ở bước 6.
- **Code (lần 1, Claude kiểm):** trộn Service và StatefulSet thành một object: `apiVersion: v1` (StatefulSet là `apps/v1` → `no matches for kind "StatefulSet" in version "v1"` khi `--dry-run=server`); `selector: app: db` kiểu Service (StatefulSet cần `selector.matchLabels`); `ports` là trường của Service; thiếu `template`, `volumeClaimTemplates` và cả object Service `db`. Đúng: `serviceName: db`, `replicas: 1`, tên, namespace.
- **Code (lần 2):** đã tách đúng hai object, `apps/v1`, `matchLabels`; nhưng `template` bị thụt vào trong `selector` (phải ngang hàng `selector`) và chưa viết xong container. **Claude hoàn thành theo yêu cầu**: container postgres (image, containerPort, env có `secretKeyRef`, volumeMounts, readinessProbe) + `volumeClaimTemplates` ngang hàng `template`.
- **Bạn chạy:** `db-0` 1/1 Running, PVC `pgdata-db-0` Bound 1Gi RWO `standard` → khớp Đoán 1. Pod rabbitmq `RESTARTS 1`: log lần trước `Error when reading /var/lib/rabbitmq/.erlang.cookie: eacces`; file cookie có group `root` (`-r-------- rabbitmq root`). Nguyên nhân: readiness probe `rabbitmq-diagnostics` chạy bằng root ngay giây đầu (delay 0) và tự sinh cookie trước khi server kịp khởi động → server (user rabbitmq) không đọc được → văng; lần chạy lại entrypoint chown thư mục nên lên được. Claude thêm `initialDelaySeconds: 15` cho probe trong `11-infra.yaml`. Bài học: probe là một tiến trình chạy **bên trong** container, có thể gây tác dụng phụ.

**Bước 3 — Migration bằng Job (tự viết `21-migrate-job.yaml`).** Đọc mục 2.C, 2.D.

```powershell
kubectl apply -f k8s/21-migrate-job.yaml
kubectl -n tickethub wait --for=condition=complete job/migrate --timeout=180s
kubectl -n tickethub get job,pods -l job-name=migrate
kubectl -n tickethub logs job/migrate
```

> **Đoán 2:** Nếu migration lỗi (ví dụ thiếu cấu hình), Job làm gì — khởi động lại container như Deployment, hay khác? Bao giờ thì nó bỏ cuộc?

- **Bạn đoán:** chạy lại tới khi thành công, thử tối đa theo số lần cấu hình, mỗi lần cách nhau lâu dần, vẫn hỏng thì báo Failed.
- **Nhận xét:** đúng phần lớn (thử lại có giới hạn `backoffLimit`, chờ tăng dần 10s → 20s → 40s… tối đa 6 phút, cuối cùng `Failed`). Còn thiếu hai ý: (1) với `restartPolicy: Never`, Job **tạo pod mới** cho mỗi lần thử (pod cũ giữ lại ở `Error` để đọc log), không restart container trong cùng pod như Deployment; (2) `backoffLimit: 4` = 4 lần **thử lại**, tổng cộng 5 lần chạy → 5 pod rồi mới `Failed`. Khác Deployment ở chỗ Job chạy xong (exit 0) là dừng hẳn, không chạy lại.
- **Code (lần 1, Claude kiểm):** `--dry-run=server` → `strict decoding error: unknown field spec.template.spec.container / image / evn / evnFrom`. Lỗi: `container: migrate` phải là danh sách `containers:` với `- name: migrate`, `image`/`envFrom`/`env` thụt vào trong phần tử đó; gõ sai `evn`/`evnFrom`; `envFrom` là danh sách `- configMapRef: {name: tickethub-config}` (không phải name/value, tên ConfigMap sai `ticket-config`); `env` lấy từ Secret phải dùng `valueFrom.secretKeyRef` (name + key), `value: tickethub-secrets` sẽ gán nguyên chuỗi tên Secret làm connection string; tên Job `migartion` gõ nhầm (lệnh bước 3 dùng `job/migrate`). Đúng: `batch/v1`, `Job`, namespace, `backoffLimit: 4`, `restartPolicy: Never`, image.
- **Code (lần 2):** đã sửa: container thành phần tử danh sách có `name`, `env` dùng đúng `valueFrom.secretKeyRef`. Còn: `name: job/migrate` (→ `invalid resource name ... may not contain '/'`; `job/migrate` là cú pháp **loại/tên** của lệnh kubectl, trong manifest chỉ ghi `migrate`); `container:` vẫn thiếu `s`; `evnFrom`/`evn` vẫn gõ nhầm; trong `configMapRef` vẫn là `name: ConfigMap` + `value: ticket-config` và `name` chưa thụt vào dưới `configMapRef` → đúng là `configMapRef:` rồi dòng dưới thụt thêm `name: tickethub-config`.
- **Code (lần 3):** đúng hết, khớp bản tham chiếu; `--dry-run=server` → `job.batch/migrate created (server dry run)`.
- **Bạn chạy:** `Complete 1/1` trong **8 giây**, 1 pod `migrate-g2g74` `Completed` (READY `0/1` vì container đã thoát — bình thường với Job). Log `Done.` ×3. Mỗi lần có dòng `Cannot load library libgssapi_krb5.so.2`: Npgsql thử nạp thư viện Kerberos (GSSAPI) mà image Alpine không có → chỉ là cảnh báo, đăng nhập bằng mật khẩu vẫn chạy; không ảnh hưởng (cài `krb5-libs` nếu muốn tắt).

<details>
<summary>Đã thử</summary>

- Bản đầu **thiếu `envFrom` ConfigMap** → bundle (chạy `Program.cs` của Api) chết ở `PaymentModule.AddPaymentGateway` vì không có `PaymentGateway:BaseUrl` → `Unable to create a 'DbContext' of type 'EventsDbContext'`.
- Job tạo **5 pod** `migrate-xxxxx` đều `Error`, mỗi pod một lần thử (`restartPolicy: Never` → pod mới, không restart container), cách nhau xa dần; sau 1 + `backoffLimit 4` lần → Job **`Failed`** sau ~3 phút.
- Thêm `envFrom` → xóa Job, tạo lại → `Complete 1/1` trong **9 giây**, log `Done.` ×3 (events, booking, payment).
</details>

**Bước 4 — Api, Notification, Gateway (tự viết `30-api.yaml`).** Đọc mục 2.D.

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

- **Bạn đoán:** token do Identity cấp có `iss = https://localhost:7026/` → Authority phải khớp `iss` thì mới kiểm được.
- **Nhận xét:** đúng. Bổ sung: issuer trong token do **nơi người dùng lấy token** quyết định (client trên máy gọi `localhost:7026`), không phải do pod; đổi Authority sang `host.docker.internal` → mọi token bị từ chối `IDX10205: Issuer validation failed` (401). Vì vậy tách hai việc: `Authority` = issuer mong đợi, `MetadataAddress` = địa chỉ pod **thật sự gọi tới** để tải discovery + khóa ký (JWKS).
- **Code (lần 1, Claude kiểm):** gần đúng hết (container, envFrom/env, đường dẫn probe, Service). Hai lỗi: (1) `matchLabels: api` — `matchLabels` là map nhãn, phải `matchLabels:` rồi dòng dưới `app: api`; (2) `livenessProbe` / `readinessProbe` thụt 8 dấu cách (ngang dấu `-` của phần tử container) thay vì 10 (ngang `image`, `env`) → YAML không parse được: `line 36: did not find expected '-' indicator` (lỗi báo ở dòng trước chỗ sai).
- **Code (lần 2):** `matchLabels` và `livenessProbe` đã đúng; nhưng chỉ dòng `readinessProbe:` được thụt, phần thân (`httpGet`, `periodSeconds`) vẫn ngang hàng → `readinessProbe` rỗng, còn `httpGet`/`periodSeconds` thành trường của container → `strict decoding error: unknown field "spec.template.spec.containers[0].httpGet"`. Lần này YAML parse được, lỗi bắt ở bước kiểm schema.
- **Code (lần 3):** đúng; `--dry-run=server` → `deployment.apps/api` + `service/api created (server dry run)`.
- **Bạn chạy:** api `1/1 Running` sau ~12 giây; `GET :5281/api/events` → `totalCount 0` (DB mới migrate). Hai lần vấp: (1) port-forward chạy chung terminal → Ctrl+C là tắt → `Unable to connect`; phải để terminal riêng; (2) `.http` còn `@host = http://localhost:5280` (Gateway ngoài cluster) → request không vào kind (DB cluster 0 đơn, log api chỉ có health check). Đổi sang 5281: đơn `Confirmed` 07:49:40, payment `Succeeded`, 9 giây sau email "TicketHub — xác nhận đơn …" trong Mailpit của cluster (notification log `Email for order … sent`). Log api còn cho thấy Gateway gọi `/health` của api mỗi 5 giây (client = IP pod gateway).

<details>
<summary>Đã thử</summary>

- Cả 3 Deployment Ready sau ~7 giây; `GET :5391/health` → 200.
- Luồng đủ: `pay → {"orderStatus":"Confirmed","payment":"Succeeded"}`; Notification log `Email for order … sent` + `OrderConfirmedEvent … consumed`; Mailpit `total 1` — RabbitMQ, outbox, FakeGateway trên máy (`host.docker.internal:5118`), Identity trên máy đều nối được từ pod.
- Token do Identity cấp có `iss = https://localhost:7026/` (Identity tự gọi mình là localhost) → Authority phải khớp `iss` để kiểm. Pod không tới được `localhost` của máy (localhost của pod là chính pod) → chỉ **chỗ tải metadata / khóa** đổi sang `host.docker.internal` (`MetadataAddress`), giống compose #59.
</details>

**Bước 5 — Scale Api.** Đọc mục 2.F, 2.G.

```powershell
kubectl -n tickethub scale deployment/api --replicas=3
kubectl -n tickethub rollout status deployment/api
1..30 | ForEach-Object { (Invoke-WebRequest http://localhost:5281/api/events -UseBasicParsing).StatusCode } | Group-Object
kubectl -n tickethub logs -l app=api --prefix --since=1m --tail=-1 | Select-String "GET /api/events" | Group-Object { $_.Line.Split(']')[0] } | Select-Object Count, Name
```

> **Đoán 4:** 3 pod Api, gọi tuần tự 30 lần qua gateway — mỗi pod nhận bao nhiêu? Nếu gửi 60 request **song song** thì sao?

- **Bạn đoán:** tuần tự → 1 pod nhận cả 30; song song → mỗi pod 20.
- **Nhận xét:** ý tuần tự đúng (YARP giữ một kết nối keep-alive tới Service `api`, kube-proxy chỉ chọn pod lúc mở kết nối). Ý song song chưa đúng: kube-proxy chia theo **kết nối**, không theo request; YARP chỉ mở thêm kết nối khi các kết nối đang có bận, và mỗi kết nối mới được gán pod **ngẫu nhiên** → số request mỗi pod lệch nhau, có pod có thể không nhận gì (lab: 46 / 14 / 0), không ra đều 20/20/20.
- **Bạn chạy:** scale 3 pod Ready. Tuần tự 30 × `200` → log: **30 / 0 / 0** (`dzfxl`, pod cũ có sẵn kết nối keep-alive từ gateway) → khớp đoán. Song song 3 × 20 chạy ngay sau (chưa đợi 1 phút) nên log cộng dồn `57 / 21 / 12`; trừ 30 tuần tự → song song **27 / 21 / 12** — lệch, không phải 20/20/20. Lần này cả 3 pod đều có phần (lab: 46 / 14 / 0) → phân bổ ngẫu nhiên theo kết nối, mỗi lần chạy một khác. Lệnh curl in lẫn body ra màn hình vì `-o NUL` chỉ áp cho URL **đầu tiên** (curl ghép mỗi `-o` với một URL).

<details>
<summary>Đã thử</summary>

- Tuần tự 30 lần → **30 / 0 / 0**: YARP giữ một kết nối keep-alive tới Service `api` → kube-proxy chỉ chọn pod một lần (giống bước 4 buổi 73).
- 3 đợt × 20 request song song → **46 / 14 / 0**: YARP mở thêm kết nối khi bận → chia được một phần, vẫn có pod không nhận gì.
- Muốn chia đều theo request: YARP trỏ thẳng tới từng pod (Service headless + nhiều destination), hoặc service mesh — ngoài phạm vi buổi này.
</details>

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

- **Bạn đoán:** pod thay thế tên `db-01`.
- **Nhận xét:** chưa đúng. Số thứ tự trong StatefulSet là **vị trí** (ordinal 0…replicas-1), không phải bộ đếm số lần tạo: pod thay thế vẫn tên **`db-0`** (danh tính cố định là điểm chính của StatefulSet, khác Deployment sinh hậu tố ngẫu nhiên). `db-1` chỉ xuất hiện khi scale lên 2 replica. Cái đổi là **UID** (object pod mới).
- **Bạn đoán (tiếp):** UID khác; sự kiện vẫn còn; khoảng 5 giây trả 503.
- **Nhận xét:** đúng cả ba: pod mới → UID mới; dữ liệu nằm trên PVC `pgdata-db-0` chứ không trong pod, pod mới gắn lại đúng PVC đó → sự kiện còn; Postgres khởi động lại vài giây → Api / gateway báo không khỏe → 503 rồi tự hết.
- **Bạn chạy:** UID `17d96094…` → `7cb603df…` (đổi); PVC `pgdata-db-0` vẫn tuổi **98m** (không tạo lại); sau đó `totalCount 1` — "Concert mùa đông" còn. Dãy mã: **`500 500`** rồi 13 × `200` → lỗi chỉ ~4 giây nhưng là **500**, không phải 503 như lab. Log api: `Npgsql.PostgresException 57P01: terminating connection due to administrator command` bọc trong `InvalidOperationException: ... likely due to a transient failure` — Postgres tắt êm (SIGTERM) cắt các kết nối đang nằm trong pool của Api, request đang dùng kết nối đó văng exception → 500. Lab ra 503 vì rơi đúng lúc khác (Postgres chưa nhận kết nối / Api báo không khỏe). Mã lỗi phụ thuộc **thời điểm**: kết nối bị cắt giữa chừng → 500; không mở được kết nối mới → 503. Gợi ý của EF (`EnableRetryOnFailure`) sẽ tự thử lại lỗi tạm thời kiểu này → khách có thể không thấy lỗi.

<details>
<summary>Đã thử</summary>

- Pod mới vẫn tên **`db-0`**, **UID khác** (`ab85320a…` → `cf65b1c9…`) — pod mới, nhưng gắn lại **đúng** `pgdata-db-0` (PVC không đổi, tuổi 7 phút) → `count(*) events = 1` trước và sau.
- API qua gateway: `200 200 200 503 503 200 …` — khoảng **5 giây** 503 rồi tự khỏi (pod Postgres mới khởi động xong). 503 do gateway hay readiness của Api: chưa tách được *(suy luận: health check chủ động của gateway #67 đánh dấu `api` không khỏe)*.
</details>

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

---

## 4. Bẫy thường gặp (→ README mục 4)

### A. Quên `kind load` / dùng tag `latest`
Như buổi 73: `ImagePullBackOff`. Build lại cùng tag → phải `kind load` lại **và** `rollout restart`.

### B. RabbitMQ: `.erlang.cookie: eacces`
Image khai `VOLUME /var/lib/rabbitmq`; Docker tạo volume với quyền của user `rabbitmq`, containerd của Kubernetes thì không → RabbitMQ không ghi được cookie, chết liên tục. Gắn `emptyDir` (hoặc PVC) vào `/var/lib/rabbitmq`. Thêm `initialDelaySeconds` cho readiness probe: `rabbitmq-diagnostics` chạy bằng root, chạy ngay giây đầu sẽ tự sinh cookie thuộc root trước server → văng `eacces` một lần (gặp ở bước 2, `RESTARTS 1`).

### C. Migration bundle thiếu cấu hình
Bundle dựng DbContext bằng **`Program.cs` của Api** → mọi đăng ký dịch vụ đều chạy → thiếu một cấu hình bắt buộc (ở đây `PaymentGateway:BaseUrl`) là chết, dù migration không cần nó. Cho Job cùng ConfigMap với Api (compose cũng làm vậy qua `*app-env`).

### D. `kubectl` đổi context sau `kind create cluster`
Tạo cluster mới tự chuyển context → lệnh sau đi nhầm cluster. Kiểm `kubectl config current-context`, chuyển bằng `kubectl config use-context kind-kubelab`.

### E. Pod gọi `localhost`
`localhost` trong pod là chính pod. Dịch vụ trên máy Windows: `host.docker.internal`; dịch vụ trong cluster: tên Service.

### F. Nghĩ scale = chia đều
Gateway giữ kết nối → 30 / 0 / 0. Phải đo, không đoán.

### G. Trạng thái trong bộ nhớ
Thứ gì nằm trong RAM của một pod (rate limiter, `IMemoryCache`, SignalR không có backplane) sẽ sai khi nhiều bản sao. TicketHub đã đưa cache, SignalR, job nền ra Redis / Postgres từ trước; rate limit của gateway thì chưa.

### H. Xóa pod DB → 500 chứ không chỉ 503
Postgres tắt êm cắt các kết nối trong pool của Api → request đang dùng kết nối đó văng `57P01 terminating connection due to administrator command` → 500 (bước 6). Bật `EnableRetryOnFailure` cho EF để tự thử lại lỗi tạm thời.

---

## 5. Câu hỏi tự kiểm tra (→ README mục 5, câu 7–9)

**Câu hỏi 7:** StatefulSet khác Deployment thế nào? Vì sao Postgres dùng StatefulSet + PVC? Production có nên tự chạy Postgres trong cluster không?

> **Trả lời (Claude, theo yêu cầu):** Deployment coi các pod là **giống hệt, thay thế được**: tên hậu tố ngẫu nhiên, tạo / xóa song song, không pod nào có ổ đĩa riêng. StatefulSet cho mỗi pod **danh tính cố định**: tên theo số thứ tự (`db-0`, `db-1`…), tạo lần lượt theo thứ tự, mỗi pod một PVC riêng sinh từ `volumeClaimTemplates` (`pgdata-db-0`) và pod thay thế gắn lại **đúng** PVC đó. Postgres cần dữ liệu sống lâu hơn pod — bước 6: xóa `db-0` → UID đổi, PVC 98 phút tuổi giữ nguyên, sự kiện còn. Production: thường **không** tự chạy — dùng dịch vụ quản lý (Azure Database for PostgreSQL, RDS…) vì sao lưu, nâng cấp, failover, replica khó làm đúng; nếu bắt buộc trong cluster thì dùng operator (CloudNativePG…) chứ không tự viết StatefulSet một bản như buổi này.

**Câu hỏi 8:** Kubernetes không có `depends_on`. TicketHub xử lý thứ tự "database → migration → Api" thế nào? Nêu hai cách khác.

> **Trả lời (Claude, theo yêu cầu):** Kubernetes không chờ thứ tự mà để mọi thứ **tự hội tụ**. TicketHub: (1) migration là **Job** riêng chạy một lần, tự thử lại (`backoffLimit`) nếu DB chưa sẵn; (2) Api có **readiness** `/health/ready` kiểm DB + RabbitMQ → chưa sẵn thì không nhận traffic, liveness `/health/live` không kiểm phụ thuộc nên không bị restart oan; (3) lỗi kết nối lúc đầu thì container chết và được dựng lại. Hai cách khác: **initContainer** trong pod Api (ví dụ chờ `pg_isready`, hoặc chạy luôn migration bundle) — pod chỉ khởi động container chính khi initContainer thành công; hoặc **migrate lúc khởi động** trong code (`MigrateOnStartup` của #72) — đơn giản nhưng nhiều bản sao cùng migrate một lúc dễ đụng nhau. Ngoài ra Helm hook / Argo CD sync wave khi triển khai bằng công cụ.

**Câu hỏi 9:** Muốn chạy TicketHub.Api 3 bản sao, phải kiểm những gì trong code? Kết quả đo chia tải ở bước 5 nói lên điều gì?

> **Trả lời (Claude, theo yêu cầu):** Kiểm mọi **trạng thái nằm trong RAM của một tiến trình**: cache (`IMemoryCache` → Redis), SignalR (cần backplane Redis), job nền (Hangfire trên Postgres — không chạy trùng), giữ vé / tồn kho phải khóa ở DB chứ không lock trong bộ nhớ, outbox / inbox để message không bị xử lý hai lần, khóa Data Protection dùng chung nếu có cookie, rate limiter cục bộ (mỗi bản sao đếm riêng). Migration không chạy lúc khởi động của từng bản sao (đã tách ra Job). Bước 5: tuần tự **30 / 0 / 0**, song song **27 / 21 / 12** (lab 46 / 14 / 0) → Service chia theo **kết nối**, không theo request; gateway giữ keep-alive nên thêm pod chưa chắc chia được tải. Muốn đều phải để gateway thấy từng pod (Service headless + nhiều destination) hoặc dùng service mesh — và phải **đo**, không đoán.

---

## 6. Checklist (→ README mục 6)

- [x] **Buổi 109:** ⭐ PROJECT: đưa TicketHub lên Kubernetes local và scale
