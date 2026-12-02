# Nháp buổi 62: Tách Notification khỏi TicketHub — hai service gọi nhau qua HTTP

> Kế hoạch TECH: buổi #62 (⭐ 🔴 Bắt buộc, 150′) · Kết quả cần có: **2 service chạy bằng docker compose, gọi nhau qua HTTP**.
>
> Làm trên **TicketHub** (`D:\MyData\MyProjects\TicketHub`). Đã chốt: gửi email qua **Mailpit** (SMTP giả), Notification có **database riêng + bảng `email_log`**, TicketHub gọi sang bằng **job Hangfire có retry**. Mọi kết quả "đã thử" chạy trên bản sao TicketHub + stack compose riêng (`lab62`), ngày 02/12/2026.

---

## 1. Mục tiêu (→ README mục 1)

- Tách một phần của modular monolith thành **service riêng**: project riêng, image riêng, **database riêng**, không reference code của nhau — chỉ nói chuyện qua **HTTP + JSON**.
- Hiểu vì sao **không** gọi service khác ngay trong request chính (thanh toán): dùng **job nền có retry** để lỗi của Notification không làm hỏng việc xác nhận đơn.
- Retry ⇒ bên nhận phải **idempotent**: gọi lại cùng đơn không gửi email lần hai.
- Chạy cả hai service (+ Mailpit) bằng **docker compose**, gọi nhau bằng **tên service**.

---

## 2. Bản chất (→ README mục 2.A–G)

### A. Vì sao tách Notification trước

`docs/design.md` mục 7 của TicketHub: tách service **ít rủi ro nhất** trước.

| | Notification | Events / Booking |
|---|---|---|
| Ai cần kết quả của nó? | **Không ai** — chỉ nhận "đơn đã xác nhận" rồi gửi email | Booking hỏi Events giá vé **đồng bộ**, cần trả lời ngay |
| Nó chết thì sao? | Email gửi trễ; mua vé vẫn chạy | Không giữ / thanh toán được |
| Dữ liệu | Riêng (`email_log`) | Dính nhau (đơn ↔ hạng vé ↔ tồn kho) |

### B. Service là gì so với module

| | Module (TicketHub hiện tại) | Service (Notification) |
|---|---|---|
| Code | Project trong cùng solution, reference `Contracts` của nhau | **Project riêng**, không reference project nào của TicketHub |
| Chạy | Cùng process `TicketHub.Api` | Process / container riêng (`http://notification:8080`) |
| Gọi nhau | Gọi hàm / event trong process | **HTTP + JSON** qua mạng |
| Database | Một database, schema theo module | **Database riêng** (`tickethub_notification`) |
| Build / deploy | Một image | Image riêng, build context riêng (`src/Services/Notification`) |
| Hợp đồng | Interface C# trong `Contracts` | **Hình dạng JSON**; mỗi bên một DTO riêng (`OrderConfirmedEmail` ↔ `OrderConfirmedRequest`) |

Không dùng chung project DTO giữa hai service: dùng chung = đổi một bên phải build / deploy lại cả hai (coupling lúc deploy). Cái giá: hai bên phải giữ JSON khớp nhau bằng tay (test / contract test).

### C. Luồng mới

```mermaid
sequenceDiagram
    participant K as Khách
    participant T as TicketHub
    participant H as Hangfire (DB TicketHub)
    participant N as Notification
    participant M as Mailpit
    K->>T: POST /api/orders/{id}/pay
    T->>T: PaymentSucceeded → đơn Confirmed, lưu DB
    T->>T: phát OrderConfirmed (trong process)
    T->>H: Enqueue NotificationJob(email)
    T-->>K: 200 Confirmed (không chờ email)
    H->>N: POST /api/notifications/order-confirmed
    alt Notification lỗi / tắt
        N--xH: 500 / không kết nối được
        H->>H: Failed → Scheduled (retry sau ~40 giây, tối đa 10 lần)
    else OK
        N->>N: email_log có order chưa? chưa → gửi
        N->>M: SMTP
        N->>N: lưu email_log
        N-->>H: 200 → Succeeded
    end
```

### D. Vì sao không gọi HTTP ngay trong request thanh toán

| | Gọi thẳng trong request | Job Hangfire |
|---|---|---|
| Notification chậm 10 giây | Khách chờ 10 giây | Khách nhận 200 ngay |
| Notification tắt | Thanh toán lỗi (dù tiền đã trừ) — hoặc nuốt lỗi → **mất email** | Đơn vẫn Confirmed; job thử lại tới khi Notification sống lại |
| Retry | Tự viết, sống trong RAM — app restart là mất | Job lưu trong PostgreSQL, retry có backoff, xem / chạy lại ở `/hangfire` |

Đây là **temporal coupling**: gọi đồng bộ = hai service phải cùng sống **cùng lúc**. Job nền cắt bớt sự phụ thuộc đó.

Hangfire `[AutomaticRetry(Attempts = 10)]`: lỗi → `Failed` → `Scheduled` (đợi lâu dần) → `Enqueued` → chạy lại. Hết lượt → `Failed` hẳn, chạy lại bằng tay ở dashboard.

### E. Retry ⇒ bên nhận phải idempotent

Retry nghĩa là **cùng một yêu cầu có thể tới nhiều lần** (lần trước gửi được email nhưng response mất trên đường về; Hangfire chạy lại sau khi server tắt giữa chừng...).

- Notification giữ bảng `email_log` khóa theo `order_id`: có rồi → trả `alreadySent = true`, không gửi lại.
- Thứ tự trong endpoint: **gửi email → lưu log**. Sập **giữa** hai bước → lần sau gửi lại → khách nhận 2 email. Đổi thứ tự (lưu log trước) thì ngược lại: sập giữa chừng → **không bao giờ** gửi. Với email, nhận trùng còn hơn mất → chọn gửi trước (**at-least-once**).
- Chống trùng tuyệt đối khi hai request đến **cùng lúc**: cần ràng buộc unique + bắt lỗi trùng khóa — #65 (idempotent consumer).

### F. Gọi nhau trong compose

- TicketHub gọi `http://notification:8080` — **tên service** + cổng **trong container**; DNS của compose phân giải tên ra IP (mục 24).
- `ports: "5300:8080"` chỉ để **máy host** (`.http`, trình duyệt) gọi thử.
- Container dừng → tên không còn trong DNS → `HttpRequestException: Resource temporarily unavailable (notification:8080)`.
- Máy dev (`dotnet run`): `Notification:BaseUrl = http://localhost:5300`; compose: `Notification__BaseUrl: http://notification:8080` (trong `x-app-env` — cả `migrate` cũng cần vì migration bundle chạy `Program.cs`).

### G. Còn hở gì (→ #64–68)

| Vấn đề | Buổi giải |
|---|---|
| Đơn đã lưu, **chưa kịp** xếp job thì process sập → mất email (hai lần ghi khác nhau: đơn và job Hangfire) | #68 Outbox |
| TicketHub phải **biết địa chỉ** Notification và gọi trực tiếp; thêm service nhận "đơn xác nhận" = sửa TicketHub | #64 RabbitMQ: phát event, ai cần thì nghe |
| Hai request trùng đến cùng lúc vẫn có thể gửi 2 email | #65 idempotent consumer |
| Notification không kiểm token — chỉ an toàn vì nằm trong mạng nội bộ của compose | #66 gateway + scope |
| Notification chậm → mỗi job giữ một worker Hangfire tới khi timeout (10 giây) | #67 timeout / circuit breaker |

---

## 3. Thực hành (→ README mục 3.A)

### A. Tách Notification service — TicketHub

**Đã tạo sẵn:**
- **Xóa** module rỗng `src/Modules/Notification` (khỏi solution, `TicketHub.Api.csproj`, `Dockerfile`).
- **Service mới** `src/Services/Notification/TicketHub.Notification.Api` (minimal API, cổng dev **5300**): `EmailLog`, `NotificationDbContext` (database `tickethub_notification`), migration `InitialNotification`, `SmtpEmailSender` (MailKit 5), `OrderConfirmedRequest`, `Program.cs` (tự migrate lúc khởi động), `Dockerfile` + `.dockerignore` (build context riêng), `TicketHub.Notification.Api.http`.
- **TicketHub**: event `OrderConfirmed` (`Booking.Contracts`), `Api/Notifications/` (`NotificationClient` + DTO, `OrderConfirmedHandler`, `NotificationJob`), đăng ký typed `HttpClient` trong `Program.cs`, `Notification:BaseUrl` trong `appsettings.Development.json`.
- **Test**: `FakeNotificationClient` thay HTTP; test `Pay_succeeds_sends_confirmation_email_in_background` (**đỏ** tới khi xong bước 4).
- `secrets/notification_connection.txt` trên máy bạn (không commit) — như `tickethub_connection.txt`, chỉ khác `Database=tickethub_notification`.
- `TODO (bước N)` ở: `OrderConfirmedEndpoint.cs` (3), `PaymentResultHandlers.cs` + `OrderConfirmedHandler.cs` (4), `NotificationClient.cs` (5).

**Bước 1 — đọc khung.** Mở `src/Services/Notification/` và `Dockerfile` của nó.

> **Đoán 1:** Dockerfile của Notification có cần `COPY` project nào của TicketHub (SharedKernel, Contracts) không? Database `tickethub_notification` được tạo lúc nào — ai tạo?

<details>
<summary>Đã thử</summary>

- **Không**: `TicketHub.Notification.Api.csproj` không có `ProjectReference` nào → build context chỉ là `src/Services/Notification`; image 192MB.
- Database: `Program.cs` gọi `Database.MigrateAsync()` lúc khởi động → Npgsql **tự tạo database** nếu chưa có, rồi tạo bảng `email_log` + `__EFMigrationsHistory`. `\l` trong Postgres: `tickethub` và `tickethub_notification` cùng một server, hai database.
- Tự migrate lúc khởi động hợp với service **một instance**; nhiều instance cùng khởi động → tách bước migrate như TicketHub (bundle, mục 24).
</details>

- **Bạn đoán:** không cần COPY vì đã tách riêng; database tạo lúc chạy service Notification.
- *Nhận xét:* đúng cả hai. Nói rõ hơn: không cần vì csproj **không có `ProjectReference`** nào ("tách riêng" về code chứ không chỉ về thư mục); "ai tạo" là `Database.MigrateAsync()` trong `Program.cs` — Npgsql tạo database nếu chưa có rồi chạy migration.

**Bước 2 — Mailpit (tự viết).** `compose.yaml`: thêm service `mailpit` (image `axllent/mailpit:v1.34.1`, cổng `8025:8025` giao diện web, `1025:1025` SMTP). Chạy `docker compose up -d mailpit`, mở `http://localhost:8025`.

**Bước 3 — endpoint idempotent (tự viết).** `OrderConfirmedEndpoint.cs`, `TODO (bước 3)`. Chạy Notification (profile `http`, cổng 5300; `db` và `mailpit` đang chạy), gửi lần lượt các request trong `TicketHub.Notification.Api.http`.

> **Đoán 2:** Request thứ hai (cùng `orderId`) trả gì? Mailpit có mấy email?

<details>
<summary>Đã thử</summary>

- Lần 1: `{"orderId":"…","alreadySent":false}`, Mailpit 1 email. Lần 2: `{"orderId":"…","alreadySent":true}`, Mailpit **vẫn 1**.
- Log: `Order … : confirmation email already sent, skipping`.
</details>

- **Bạn đoán:** vẫn 200 nhưng Mailpit chỉ có 1 email.
- *Nhận xét:* đúng. Bổ sung: body khác nhau ở `alreadySent` (false lần đầu, true lần hai) — bên gọi phân biệt được "vừa gửi" và "đã gửi từ trước"; cả hai đều là 200 vì với bên gọi, kết quả mong muốn (khách có email) đã đạt.
- **Code bước 3:** logic đúng (kiểm `email_log` bằng `AsNoTracking().FirstOrDefaultAsync`, gửi, lưu log, trả `alreadySent`). Đã sửa: bọc cả endpoint trong `try { … } catch (Exception ex) { logger.LogError(…); throw; }` → mỗi lỗi bị log **hai lần** (của mình + "An unhandled exception…" của ASP.NET Core), và cả khi client hủy request (`OperationCanceledException`) cũng thành Error. Bỏ try/catch, để exception bay ra; thêm log Information khi gửi thành công.
- **Chạy thật (máy bạn):** 3 request OK; Mailpit **1** email (`TicketHub — xác nhận đơn 11111111-… -> khach@test.local`); database `tickethub_notification` tự tạo, `email_log` 1 dòng.

**Bước 4 — phát event + xếp job (tự viết).**
1. `PaymentResultHandlers.cs`, `TODO (bước 4)`: sau `SaveChangesAsync`, phát `OrderConfirmed` qua `integrationEvents`.
2. `OrderConfirmedHandler.cs`, `TODO (bước 4)`: `jobs.Enqueue<NotificationJob>(job => job.SendOrderConfirmedAsync(email, CancellationToken.None))`.

Chạy `dotnet test tests/TicketHub.Api.Tests` → test email chuyển xanh.

> **Đoán 3:** Vì sao `OrderConfirmedHandler` chỉ **xếp job** chứ không gọi `INotificationClient` luôn? Test chờ tối đa 30 giây — thực tế job chạy sau bao lâu?

<details>
<summary>Đã thử</summary>

- Gọi luôn = HTTP chạy **trong request thanh toán** → Notification chậm / tắt thì khách chờ hoặc thanh toán lỗi (mục 2.D).
- Job chạy sau khoảng **0,4 giây** (Hangfire server trong cùng app lấy job gần như ngay).
- Cả bộ: 50/50 Api, 14/14 Booking (unit test `PaymentSucceededHandler` truyền thêm `IIntegrationEventPublisher` giả), 4/4 Architecture.
</details>

- **Bạn đoán:** gọi ngay mà Notification tắt → thanh toán báo lỗi dù tiền đã trừ, hoặc nuốt lỗi thì mất email.
- *Nhận xét:* đúng ý chính — nêu đủ cả hai ngả xấu. Thêm: Notification **chậm** (chưa chết) thì khách phải chờ theo. Chưa trả lời vế thời gian: job chạy sau ~0,4 giây ("nền" không có nghĩa là chậm).
- **Code bước 4:** phát `OrderConfirmed` sau `SaveChangesAsync` — đúng. `Enqueue` truyền `cancellationToken` của request → đã đổi thành `CancellationToken.None` (job chạy sau khi request xong; Hangfire không lưu token mà tự thay bằng token của server — viết token request dễ khiến người đọc tưởng job bị hủy theo request). Test: 50/50 Api, 14/14 Booking, 4/4 Architecture.

**Bước 5 — gọi HTTP thật (tự viết).** `NotificationClient.cs`, `TODO (bước 5)`: `PostAsJsonAsync` + `EnsureSuccessStatusCode`.

Chạy: Identity (7026), FakeGateway (5118), Notification (5300), TicketHub (5200). Trong `TicketHub.Api.http`: tạo sự kiện → hạng vé → mở bán → giữ vé → thanh toán → mở Mailpit.

Rồi **tắt Notification**, giữ + thanh toán đơn mới, mở `/hangfire` → Jobs.

- **Code bước 5:** `PostAsJsonAsync` + `EnsureSuccessStatusCode` — đúng. Đã bỏ khối `if (!response.IsSuccessStatusCode) throw …` phía sau: `EnsureSuccessStatusCode` đã ném khi không 2xx → `if` không bao giờ đúng (code chết).
- **Chạy thật (máy bạn, 02/12):** 2 đơn `Confirmed`, Mailpit thêm 2 email (`tickethub-tests@unknown.tickethub.local`). Lịch sử job:

```text
 5 | Enqueued → Processing → Succeeded               03:52:45   (Notification bật)
 6 | Processing → Failed                              03:54:34
 6 | Scheduled  Retry attempt 1 of 10: No connection could be made because the target machine actively refused it…   (Notification tắt)
 6 | Failed     03:55:02  Can not change the state to 'Enqueued': target method was not found.
 6 | Scheduled  Retry attempt 2 of 10: Could not resolve type 'TicketHub.Api.Notifications.NotificationJob…'
 6 | Enqueued → Processing → Succeeded               03:56:14   (sau khi bật Notification)
```

- **Bất ngờ ở retry 1:** job bị một **server Hangfire khác** lấy: `ServerId 080fac16f7d2:1:…` = container `tickethub-api-1` của compose (image cũ, build từ #61 — chưa có class `NotificationJob`). Hai app (VS 5200 + container 5280) dùng **chung storage Hangfire** (cùng database `tickethub`) → server nào rảnh thì lấy job; server chạy code cũ không tìm thấy kiểu → `Could not resolve type`, đốt một lượt retry. Lượt sau rơi vào app VS → thành công. Bài học: mọi server Hangfire chung một storage phải chạy **cùng phiên bản code** (deploy lệch phiên bản / chạy thử song song với bản cũ → job lỗi ngẫu nhiên). Bước 6 build lại container sẽ hết.

> **Đoán 4:** Thanh toán khi Notification tắt trả gì? Job ở trạng thái nào? Bật lại Notification thì sao?

<details>
<summary>Đã thử (stack lab62)</summary>

- Thanh toán: **200** `{"orderStatus":"Confirmed","payment":"Succeeded"}` — không bị ảnh hưởng.
- Job: `Enqueued → Processing → Failed → Scheduled` với lý do `Retry attempt 1 of 10: …`. Lần thử lại đầu sau **~40 giây**.
- Bật lại → lần thử kế tiếp `Succeeded`, email tới Mailpit, `email_log` có dòng của đơn.
- Kết quả dưới đây chạy trong compose (lý do lỗi là DNS — bước 7); chạy bằng `dotnet run` thì lý do là lỗi kết nối tới `localhost:5300`, các trạng thái giống hệt.

```text
 Enqueued   | 02:58:46 |
 Processing | 02:58:46 |
 Failed     | 02:58:51 | An exception occurred during performance of the job.
 Scheduled  | 02:58:51 | Retry attempt 1 of 10: Resource temporarily unavailable (notification:8080)
 Enqueued   | 02:59:33 | Triggered by DelayedJobScheduler
 Processing | 02:59:33 |
 Succeeded  | 02:59:33 |
```
</details>

- **Bạn đoán:** thanh toán trả 500; job Failed; bật lại thì gửi lại.
- *Nhận xét:* vế 1 **sai** — thanh toán trả **200 Confirmed**: request thanh toán chỉ *xếp* job, không gọi Notification, nên không biết Notification đang tắt (đây chính là lý do dùng job — Đoán 3). Vế 2 gần đúng: `Failed` chỉ thoáng qua rồi chuyển **`Scheduled`** ("Retry attempt 1 of 10") — chỉ thành Failed hẳn khi hết 10 lượt. Vế 3 đúng, nhưng không gửi *ngay* khi bật: phải chờ tới lượt retry kế tiếp (~40 giây ở lần 1, lâu dần ở các lần sau).

**Bước 6 — cả hệ thống bằng compose (tự viết).** `compose.yaml`:
1. Service `notification`: `build.context: src/Services/Notification`, cổng `5300:8080`, `Smtp__Host: mailpit`, `Smtp__Port: "1025"`, secret `notification_connection` → target `ConnectionStrings__Notification`, `depends_on` db (healthy) + mailpit (started), `restart: on-failure`, healthcheck `wget … /health`.
2. `x-app-env`: thêm `Notification__BaseUrl: http://notification:8080`.
3. Mục `secrets:` cuối file: thêm `notification_connection: file: ./secrets/notification_connection.txt`.

`docker compose up -d --build` → `docker compose ps` (6 service) → thanh toán một đơn qua cổng 5280 (container chạy **Production** → không có `/api/dev/...`; dùng tài khoản đã là ban tổ chức từ trước) → mở Mailpit.

- **Compose lần đầu (5 lỗi, đã sửa):** `build.context: …` (dấu chấm không lồng cấp YAML → phải `build:` + `context:`); `ports: "5300:8080"` và `secrets: source/target` không phải danh sách (`config` báo `services.notification.ports must be a array`); thiếu `Smtp__Host: mailpit` (mặc định `localhost` = chính container); thiếu `Notification__BaseUrl` trong `x-app-env` và khai báo `notification_connection` cuối file. Sửa xong `docker compose config -q` hợp lệ.

> **Đoán 4b:** Email gửi được không? (Gợi ý: `SmtpEmailSender` định dạng tiền bằng `CultureInfo.GetCultureInfo("vi-VN")`; image nền là `aspnet:10.0-alpine` — nhớ bẫy múi giờ ở #57.)

<details>
<summary>Đã thử</summary>

- **Không** — log `notification`:

```text
System.TypeInitializationException: The type initializer for 'TicketHub.Notification.Api.SmtpEmailSender' threw an exception.
 ---> System.Globalization.CultureNotFoundException: Only the invariant culture is supported in globalization-invariant mode.
vi-vn is an invalid culture identifier.
```

- Image .NET alpine bật **InvariantGlobalization** (không có ICU) → chỉ có culture invariant. `dotnet run` trên Windows có ICU nên chạy bình thường — lỗi **chỉ lộ trong container**.
- Đơn vẫn Confirmed, job Hangfire retry. Sửa (không cần thêm ICU ~30MB): tự đặt dấu phân cách nghìn

```csharp
private static readonly NumberFormatInfo VndFormat = new() { NumberGroupSeparator = ".", NumberDecimalDigits = 0 };
// ... item.UnitPrice.ToString("N0", VndFormat)
```

- `docker compose up -d --build notification` → lần retry kế tiếp (~40 giây) gửi được: `- VIP: 2 x 500.000 đ`, `Tổng: 1.000.000 đ`.
</details>

- **Bạn đoán:** không gửi được do lệch múi giờ.
- *Nhận xét:* đúng là **không gửi được**, sai nguyên nhân. Không liên quan múi giờ (Notification không gọi `FindSystemTimeZoneById`): thiếu **dữ liệu culture** — image alpine bật InvariantGlobalization, không có ICU → `GetCultureInfo("vi-VN")` ném `CultureNotFoundException`. Cùng **họ** lỗi với tzdata ở #57: image nhỏ bỏ bớt dữ liệu của hệ điều hành mà Windows có sẵn.
- **Chạy thật (máy bạn):** 6 service healthy; log `notification`: `CultureNotFoundException … vi-vn is an invalid culture identifier`; job #7 `Failed` → `Scheduled` (`Retry attempt 1 of 10: Response status code does not indicate success: 500`). Job do app VS (5200) xử lý — nó vẫn chạy, cũng dùng chung Hangfire, gọi `localhost:5300` = cổng của container notification.
- **Sau khi sửa (`VndFormat`):** job #7 thử lại 4 lần vẫn lỗi (container chưa build lại — build lúc 04:25:12, sau lượt 4 lúc 04:23:01; khoảng cách giữa các lượt tăng dần ~40 giây → 1 phút → 1 phút 15 → 3 phút), lượt 5 lúc 04:26:01 **Succeeded**. Mailpit: `- VIP: 2 x 500.000 đ`, `Tổng: 1.000.000 đ`; log `Email for order 01a234fb-… sent to tickethub-tests@unknown.tickethub.local.`

**Bước 7 — thí nghiệm.** `docker compose stop notification` → thanh toán một đơn → xem lý do lỗi của job ở `/hangfire` → `docker compose start notification`.

<details>
<summary>Đã thử</summary>

`HttpRequestException: Resource temporarily unavailable (notification:8080)` — container dừng thì tên `notification` không còn trong DNS của compose. Start lại → retry kế tiếp thành công.
</details>

- **Chạy thật (máy bạn, chỉ còn container — app VS đã tắt):** job #8 (Notification bật) `Succeeded` sau 1 giây; job #9 (đã `stop notification`): 3 lượt `Retry attempt n of 10: Resource temporarily unavailable (notification:8080)` (04:32:39, 04:33:03, 04:33:33), `start notification` → lượt kế tiếp 04:35:13 `Succeeded`.
- **Phát hiện thêm:** Mailpit chỉ còn email của lần này — Mailpit mặc định lưu email **trong RAM**, `docker compose stop` (hạ cả stack) xóa hết email cũ. Muốn giữ: volume + `MP_DATABASE=/data/mailpit.db`. Với SMTP giả cho máy dev, mất khi restart là chấp nhận được.
- Container `api` chạy Production → `/hangfire` không mở (dashboard chỉ map ở Development) → xem trạng thái job bằng truy vấn bảng `hangfire.job` / `hangfire.state`:

```powershell
docker exec tickethub-db-1 psql -U postgres -d tickethub -c "select j.id, s.name, to_char(s.createdat,'HH24:MI:SS') t, left(s.reason,75) reason from hangfire.job j join hangfire.state s on s.jobid = j.id where j.invocationdata::text like '%NotificationJob%' order by j.id, s.id"
```

**Kết quả buổi:** `docker compose ps` có `notification` + `mailpit` healthy; thanh toán qua TicketHub (5280) → email trong Mailpit; tắt Notification không làm hỏng thanh toán.

---

## 4. Bẫy thường gặp (→ README mục 4.A–H)

### A. Gọi service khác đồng bộ trong request chính
Service phụ (email) chậm / chết kéo theo service chính (thanh toán). Việc không cần kết quả ngay → job nền / message.

### B. Retry mà bên nhận không idempotent
Retry = cùng yêu cầu tới nhiều lần → gửi trùng email, trừ tiền hai lần. Bên nhận phải nhận ra "đã xử lý" (khóa theo `orderId`).

### C. Dùng chung database / bảng giữa các service
Notification đọc thẳng `booking.orders` = hai service dính schema, đổi bảng là vỡ service kia. Dữ liệu cần thì gửi kèm yêu cầu (email, tên sự kiện, số vé).

### D. Dùng chung project DTO / Domain giữa các service
Reference project của nhau = deploy dính nhau. Hợp đồng là JSON; mỗi bên một DTO.

### E. `CultureInfo` trong image alpine
Image alpine bật InvariantGlobalization → `GetCultureInfo("vi-VN")` ném `CultureNotFoundException` (chỉ trong container). Tự định dạng, hoặc cài ICU + `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false` (image to thêm ~30MB).

### F. MailKit 5 đổi API gửi
`client.SendAsync(message)` (v4, nhiều bài mẫu) không biên dịch với MailKit 5 → `client.SendAsync(new SendRequest(message), ct)`.

### G. Hai server Hangfire khác phiên bản dùng chung storage
Container compose (code cũ) và app VS (code mới) cùng trỏ database `tickethub` → container lấy job mới, không có class `NotificationJob` → `Could not resolve type`, mất một lượt retry (gặp thật ở bước 5). Mọi server chung storage phải cùng phiên bản; tắt / build lại bản cũ khi thử bản mới.

### H. Container Production không có endpoint dev
`/api/dev/...` chỉ map ở Development → gọi trong compose ra 404 → "chưa là ban tổ chức" → 403. Dữ liệu chuẩn bị phải có sẵn trong DB (hoặc chạy dev trên máy).

---

## 5. Câu hỏi tự kiểm tra (→ README mục 5, câu 1–3)

**Câu hỏi 1:** Vì sao TicketHub không gọi Notification ngay trong request thanh toán? Job Hangfire giải quyết được gì, và còn trường hợp nào email vẫn bị mất?

- **Trả lời**:
  - Gọi thẳng trong request = **temporal coupling**: Notification chậm → khách chờ theo; Notification tắt → hoặc báo thanh toán lỗi dù tiền đã trừ, hoặc nuốt lỗi → mất email.
  - Job Hangfire: request chỉ **xếp job** (lưu trong PostgreSQL) rồi trả 200 ngay; server Hangfire gọi Notification ở nền, lỗi thì **retry có backoff** (10 lượt, ~40 giây → vài phút → …); job sống qua restart app; xem / chạy lại ở dashboard. Thanh toán không bao giờ hỏng vì email (đã thử: tắt Notification vẫn `200 Confirmed`, bật lại thì email tới).
  - Vẫn mất email khi: (1) **process sập giữa** `SaveChangesAsync` (đơn Confirmed) và `Enqueue` — hai lần ghi khác nhau, không cùng transaction → không có job → Outbox #68; (2) hết 10 lượt retry → job `Failed` hẳn — chưa mất hẳn (dashboard requeue được) nhưng không ai tự gửi nữa, cần cảnh báo; (3) Notification nhận và trả 200 nhưng Mailpit / SMTP "nuốt" email (ngoài tầm kiểm soát).
  - *Nhận xét:* đúng ý gọi thẳng (chờ response, đã trừ tiền nhưng không gửi mail) và một trường hợp mất email (hết lượt retry). Thiếu vế "Hangfire giải quyết gì" (lưu job, retry, thanh toán trả ngay) và trường hợp mất email quan trọng nhất: **sập giữa lưu đơn và xếp job** — động lực của Outbox (#68).

**Câu hỏi 2:** Endpoint của Notification idempotent thế nào, vì sao bắt buộc phải idempotent khi bên gọi có retry? Còn trường hợp nào khách nhận 2 email?

- **Trả lời**:
  - Bảng `email_log` khóa chính `order_id`. Endpoint: có dòng của `orderId` → trả `alreadySent = true`, **không gửi**; chưa có → gửi email → lưu dòng → `alreadySent = false` (đã thử: gọi 2 lần → 1 email).
  - Bắt buộc vì retry = **cùng yêu cầu tới nhiều lần**: Notification gửi xong nhưng response bị mất (timeout, mạng) → Hangfire tưởng lỗi, gọi lại; Hangfire chạy lại job sau khi server tắt giữa chừng. Không idempotent → mỗi lần là một email.
  - Vẫn 2 email: (1) sập **giữa** "gửi" và "lưu log" → lần sau không thấy log → gửi lại (chấp nhận — at-least-once, trùng còn hơn mất); (2) hai request cùng `orderId` tới **cùng lúc** → cả hai cùng thấy "chưa có" → cùng gửi; lần lưu sau dính trùng khóa chính → 500 → retry → lần đó trả `alreadySent` (email đã đi 2 lần) → #65.
  - *Nhận xét:* đúng ý chính (kiểm theo `orderId`) nhưng quá ngắn: chưa nói kiểm ở đâu (`email_log`), trả gì, **vì sao** retry bắt buộc idempotent, và chưa trả lời vế "khi nào vẫn 2 email".

**Câu hỏi 3:** "Service riêng" khác "module" ở những điểm nào? Vì sao Notification không đọc thẳng bảng `booking.orders`, và vì sao hai bên không dùng chung một project DTO?

- **Trả lời**:
  - Module: project trong **cùng solution, cùng process** `TicketHub.Api`, gọi nhau bằng hàm / event trong process, chung một database (schema riêng), một image. Service: project **không reference** gì của TicketHub, **process / container riêng**, gọi nhau qua **HTTP + JSON**, **database riêng**, **image và build context riêng** → build, deploy, scale, hỏng độc lập (Notification tắt, TicketHub vẫn bán vé).
  - Không đọc `booking.orders`: về kỹ thuật nó ở database khác; về thiết kế — đọc bảng của service khác = **dính schema**: TicketHub đổi cột là Notification vỡ, hai service không còn deploy riêng được. Dữ liệu cần thì **gửi kèm yêu cầu** (email khách, tên sự kiện, số vé, tổng tiền).
  - Không chung project DTO: chung project = đổi DTO phải build / deploy lại **cả hai** cùng lúc (coupling lúc deploy) và kéo theo phụ thuộc code. Hợp đồng là **hình dạng JSON**; mỗi bên một DTO (`OrderConfirmedEmail` ↔ `OrderConfirmedRequest`). Cái giá: tự giữ JSON khớp (test / contract test).
  - *Nhận xét:* nêu được ba sự kiện (project riêng, DB riêng, DTO riêng) nhưng đều là **"cái gì"**, thiếu **"vì sao"**: module cũng là project riêng — khác ở chỗ process / deploy / database riêng; "không đọc được vì DB riêng" là hệ quả, lý do là tránh dính schema; DTO riêng để không dính nhau lúc deploy.

---

## 6. Checklist (→ README mục 6)

- [x] **Buổi 62:** ⭐ Tách 1 service nhỏ (Notification) khỏi TicketHub, 2 service gọi nhau qua HTTP
