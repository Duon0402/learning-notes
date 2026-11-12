# Nháp buổi 38: REST best practice — status code chuẩn, versioning, idempotency

> Kế hoạch TECH: buổi #38 (🟡 Nên học) · Kết quả cần có: **note checklist một REST API tốt** (→ mục 2.E).
>
> Versioning thử trên project [RestLab/](../RestLab/) (Claude viết sẵn — bạn chạy và quan sát). Idempotency bạn tự code trên TicketHub. Mọi kết quả đã chạy thử trước trên project nháp.

---

## 1. Mục tiêu (→ README mục 1)

- Thiết kế URL / method / status code theo đúng ngữ nghĩa HTTP — client đoán được API hành xử thế nào mà không cần đọc code.
- Biết **khi nào** cần version API, các cách đánh version và đánh đổi; dùng `Asp.Versioning`.
- Hiểu **idempotency**: method nào an toàn khi gửi lại, vì sao `POST` thì không, và làm `Idempotency-Key` đúng (gửi lại y hệt, phát hiện body khác, request song song).
- Có **checklist một REST API tốt** dùng khi review / thiết kế / phỏng vấn.

---

## 2. Bản chất (→ README mục 2.A–E)

### A. REST cốt lõi: resource, URL, method

- **Resource** là danh từ, số nhiều: `/api/events`, `/api/events/{id}`, `/api/events/{id}/ticket-types`. Hành động nằm ở **method**, không ở URL (`POST /api/events`, không `POST /api/createEvent`).
- Hành động không phải CRUD → sub-resource dạng động từ được chấp nhận khi không có cách tự nhiên hơn: `POST /api/organizer/events/{id}/publish` (TicketHub).
- Lồng tối đa 1–2 cấp; chữ thường, gạch nối (`ticket-types`); lọc / sắp xếp / phân trang bằng query string (#39).

| Method | Dùng cho | Safe (không đổi dữ liệu) | Idempotent (gọi N lần = gọi 1 lần) |
|---|---|---|---|
| `GET` | Đọc | ✅ | ✅ |
| `HEAD` / `OPTIONS` | Metadata / CORS preflight | ✅ | ✅ |
| `PUT` | Thay **toàn bộ** resource (biết id) | ❌ | ✅ |
| `DELETE` | Xóa | ❌ | ✅ (lần 2 trả 404 nhưng trạng thái server như nhau) |
| `PATCH` | Sửa **một phần** | ❌ | ❌ theo chuẩn (vd. "cộng thêm 1") — thường thiết kế cho idempotent |
| `POST` | Tạo mới / hành động | ❌ | ❌ — gửi 2 lần tạo 2 bản ghi |

Idempotent nói về **trạng thái server**, không phải response giống nhau.

### B. Status code chuẩn

| Tình huống | Code | Ghi chú |
|---|---|---|
| Đọc thành công | **200** | Body là dữ liệu |
| Tạo thành công | **201** + header `Location` | Body thường là resource / id mới (TicketHub: `Created("/api/events/{id}", new { id })`) |
| Đã nhận, xử lý sau (hàng đợi) | **202** | Trả link để hỏi trạng thái |
| Thành công, không có gì trả | **204** | `PUT` / `DELETE` / publish (TicketHub) |
| Request sai cú pháp / không qua validation | **400** | ProblemDetails + `errors` |
| Chưa xác thực | **401** | Thiếu / sai / hết hạn token |
| Đã xác thực, không đủ quyền | **403** | Thiếu scope / role |
| Không có — hoặc không phải của bạn | **404** | Chống IDOR (#49) |
| Xung đột trạng thái | **409** | Concurrency (`xmin`), trùng, request cùng `Idempotency-Key` đang chạy |
| Điều kiện `If-Match` sai | **412** | Optimistic concurrency qua ETag |
| Sai `Content-Type` | **415** | Gửi XML cho API nhận JSON |
| Đúng cú pháp nhưng sai ngữ nghĩa | **422** | Vd. cùng `Idempotency-Key` mà body khác |
| Quá nhiều request | **429** + `Retry-After` | Rate limiting |
| Lỗi server | **500** | Không lộ stack trace; có `traceId` |
| Server phía sau lỗi / quá tải | **502 / 503 / 504** | Gateway, bảo trì, timeout |

Lỗi luôn trả **ProblemDetails** (RFC 9457: `type`, `title`, `status`, `detail`, `traceId`). Vi phạm quy tắc nghiệp vụ: TicketHub đang dùng **400**; nhiều API dùng **409** (xung đột trạng thái) hoặc **422** — chọn một quy ước rồi giữ thống nhất.

### C. Versioning

Cần version khi có **breaking change**: đổi tên / xóa field, đổi kiểu, đổi hình dạng response, đổi ngữ nghĩa. Thêm field mới, thêm endpoint mới **không** cần version mới (client phải bỏ qua field lạ).

| Cách | Ví dụ | Ưu | Nhược |
|---|---|---|---|
| URL segment | `/api/v2/events/7` | Rõ ràng, dễ test, cache / log theo URL | URL "đổi" giữa các version |
| Query string | `/api/events/7?api-version=2.0` | URL resource giữ nguyên | Dễ quên, lẫn với filter |
| Header | `X-Api-Version: 2.0` | URL sạch | Khó thử bằng trình duyệt, cache phải `Vary` theo header |
| Media type | `Accept: application/vnd.tickethub.v2+json` | Đúng "lý thuyết REST" | Phức tạp nhất |

Thực tế phổ biến nhất: **URL segment**. `Asp.Versioning.Http`:
- `AddApiVersioning(...)` — version mặc định, đọc từ đâu (`ApiVersionReader.Combine`), `ReportApiVersions` (header `api-supported-versions`, `api-deprecated-versions`).
- `app.NewVersionedApi()` → `MapGroup(...).HasApiVersion(2.0)` / `.HasDeprecatedApiVersion(1.0)`.
- Gửi version không tồn tại qua URL → **404**; gửi hai version mâu thuẫn (query 1.0 + header 2.0) → **400 `AmbiguousApiVersion`** (đã thử).
- `AssumeDefaultVersionWhenUnspecified = true`: không gửi version → coi là mặc định. Analyzer **AV0016** cảnh báo: chỉ nên bật cho API **cũ** chưa từng có version — API mới thì bắt client nói rõ version.

Bỏ version cũ: đánh dấu deprecated (header báo client), thông báo thời hạn, theo dõi còn ai gọi (log), rồi mới tắt.

TicketHub hiện **chưa** version: chưa có client ngoài, chưa có breaking change → YAGNI; thêm `v1` khi có client đầu tiên.

### D. Idempotency và `Idempotency-Key`

Vấn đề: client gửi `POST` → mạng chập chờn, không nhận được response → **không biết** server đã tạo chưa → gửi lại → 2 bản ghi (2 sự kiện, 2 đơn hàng, trừ tiền 2 lần). Người dùng bấm nút 2 lần cũng vậy.

```mermaid
sequenceDiagram
    participant C as Client
    participant A as API
    participant S as Kho key
    C->>A: POST /events + Idempotency-Key k1
    A->>S: k1 chưa có, ghi processing
    A->>A: tạo sự kiện
    A->>S: lưu response 201 + Location + body
    A-->>C: response bị mất trên đường
    Note over A,C: client không nhận được, gửi lại
    C->>A: POST /events + Idempotency-Key k1
    A->>S: k1 đã có response
    A-->>C: 201 y hệt lần đầu + Idempotent-Replayed true
```

Thiết kế (theo bản nháp chuẩn IETF và cách Stripe làm):

| Quyết định | Làm thế nào |
|---|---|
| Key do ai sinh | **Client** (thường là UUID), gửi lại **cùng key** khi retry |
| Phạm vi key | Theo **người gọi** (+ endpoint): `idempotency:{sub}:{key}` — hai người dùng cùng key không đụng nhau |
| Lần đầu | Ghi trạng thái **processing**, chạy thật, lưu **status + Location + body** |
| Gửi lại khi đã xong | Trả **y hệt** lần đầu (kể cả casing JSON), thêm header `Idempotent-Replayed: true` |
| Gửi lại khi lần đầu **đang chạy** | **409** — client đợi rồi thử lại |
| Cùng key, **body khác** | **422** — so **dấu vân tay** (hash) của request; không có thì client nhận nhầm response của request khác (đã thử) |
| Lần đầu lỗi | Xóa key → client gửi lại được |
| Hết hạn | TTL (vd. 24 giờ) |

Lưu ở đâu:
- **Redis / `IDistributedCache`**: nhanh, tự hết hạn. `IDistributedCache` không có "ghi nếu chưa có" → hai request **đúng cùng lúc** vẫn có khe hở rất hẹp; Redis `SET key value NX` (StackExchange.Redis `When.NotExists`) đóng khe này.
- **Database, cùng transaction với nghiệp vụ** (bảng `idempotency_keys` có `UNIQUE (sub, key)`): chắc chắn nhất — tạo đơn và ghi key cùng thành công hoặc cùng thất bại. Dùng cho đặt vé / thanh toán.

### E. Checklist một REST API tốt — note kết quả của buổi

**URL và method**
- [ ] Resource là danh từ số nhiều, chữ thường, gạch nối; hành động nằm ở method
- [ ] `GET` không đổi dữ liệu; `PUT` / `DELETE` idempotent; `POST` tạo mới có `Idempotency-Key` khi tạo thứ quan trọng (đơn, thanh toán)
- [ ] Lọc / sắp xếp / phân trang bằng query string, có giới hạn `pageSize`

**Response**
- [ ] Status code đúng ngữ nghĩa: 201 + `Location`, 204, 400 / 401 / 403 / 404 / 409 / 422 / 429
- [ ] Lỗi luôn là ProblemDetails, không lộ stack trace, có `traceId`
- [ ] Tên field nhất quán (camelCase), thời gian ISO 8601 UTC, id không đoán được (Guid)
- [ ] Không trả entity thẳng ra ngoài — dùng DTO

**Tiến hóa**
- [ ] Có chiến lược version trước khi có client ngoài; breaking change → version mới
- [ ] Thêm field không phá client; deprecate có thông báo và thời hạn

**An toàn và vận hành**
- [ ] HTTPS; xác thực (JWT) + phân quyền theo dữ liệu (chống IDOR)
- [ ] Validate input; giới hạn kích thước request; rate limiting (429)
- [ ] Concurrency: optimistic (`xmin` / ETag + `If-Match`) cho chỗ sửa đồng thời
- [ ] Log có cấu trúc, correlation id / TraceId (mục 16)
- [ ] Tài liệu OpenAPI đầy đủ, có ví dụ (#40)

---

## 3. Thực hành (→ README mục 3.A–B)

### A. Versioning — [RestLab/](../RestLab/) (Claude viết sẵn)

```
cd /d D:\MyData\MyProjects\learning-notes
dotnet run --project src/17_ApiClients/RestLab
```

Gửi lần lượt các request trong [RestLab.http](../RestLab/RestLab.http) (cổng 5117), xem status, body và các header `api-supported-versions`, `api-deprecated-versions` (câu đoán 1–3).

### B. `Idempotency-Key` cho endpoint tạo sự kiện — TicketHub

**Đã làm sẵn:** `src/TicketHub.Api/Idempotency/IdempotencyFilter.cs` — endpoint filter generic `IdempotencyFilter<TRequest>` với hằng số, `CacheKey`, `Fingerprint` (SHA-256 của request), `Store` (lưu status + `Location` + body camelCase), `Replay` (trả lại + `Idempotent-Replayed: true`), record `StoredResponse`. Build còn 2 cảnh báo "biến chưa dùng" — hết khi viết xong.

**Bạn viết:** phần thân `InvokeAsync` theo 6 `TODO (buổi #38)` (bảng mục 2.D), và gắn filter vào endpoint tạo sự kiện:

```csharp
organizer.MapPost("/", ...)
    .AddEndpointFilter<IdempotencyFilter<CreateEventRequest>>();
```

Gợi ý:
- `sub` của người gọi: `context.HttpContext.User.GetSub()` (có sẵn trong `TicketHub.Api.Auth`).
- ProblemDetails: `Results.Problem(statusCode: 409, title: "...")`.
- Đọc / ghi chuỗi: `cache.GetStringAsync`, `cache.SetStringAsync(key, value, options)`, `cache.RemoveAsync`; `JsonSerializer.Serialize` / `Deserialize<StoredResponse>`.

**Chạy thử** (thêm vào `TicketHub.Api.http`):
1. Tạo sự kiện **không** có header → 201 như cũ.
2. Tạo với `Idempotency-Key: thu-38` **hai lần** → lần 2 trả gì, có thêm sự kiện mới không (đếm bằng `GET /api/organizer/events`)?
3. Cùng `thu-38` nhưng đổi `title` → ?
4. Key dài hơn 64 ký tự → ?
5. Xem key trong Redis: `docker exec tickethub-redis redis-cli --scan --pattern "tickethub:idempotency:*"` → `HGETALL` một key.

**Đoán trước khi chạy:**
1. RestLab: gọi `/api/v3/events/7` (v3 không tồn tại) → 400 hay 404?
2. RestLab: gửi `?api-version=1.0` **và** header `X-Api-Version: 2.0` cùng lúc → server chọn cái nào?
3. RestLab: không gửi version nào tới `/api/events/7` → lỗi hay chạy? `version` trong body là gì?
4. TicketHub bước 2: lần gửi thứ hai trả status gì? Có tạo sự kiện thứ hai không? `id` trong body có giống lần đầu?
5. TicketHub bước 3: cùng key, đổi `title` → nếu **không** có fingerprint thì client nhận gì? Có fingerprint thì sao?
6. Hai request cùng key gửi **song song**, request thứ hai tới khi request đầu chưa xong → status gì?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. **404** — version trong URL là một phần của route; không có route `v3` thì không khớp endpoint nào.
2. **Không chọn** — **400** `AmbiguousApiVersion`: "At most, only a single API version may be specified".
3. **Chạy**, `version = "1.0"` — `AssumeDefaultVersionWhenUnspecified` + `DefaultApiVersion = 1.0`. Mọi response có `api-supported-versions: 1.0, 2.0` và `api-deprecated-versions: 1.0`.
4. **201**, cùng `Location`, cùng `id`, thêm `Idempotent-Replayed: true`; **không** tạo sự kiện thứ hai.
5. Không fingerprint: nhận **201 của request cũ** (id + title cũ) — client tưởng đã tạo sự kiện mới (đã thử trên project nháp). Có fingerprint: **422**.
6. **409** — key đang ở trạng thái `processing` (đã thử: request song song nhận 409, chỉ 1 bản ghi được tạo).

</details>

---

## 4. Bẫy thường gặp (→ README mục 4.A–E)

### A. Động từ trong URL, sai method

- **Vấn đề**: `POST /api/getEvents`, `GET /api/deleteEvent?id=7` — `GET` đổi dữ liệu thì crawler / prefetch / retry tự động có thể xóa dữ liệu.
- **Best Practice**: resource là danh từ, hành động ở method; `GET` luôn safe.

### B. Trả 200 cho mọi thứ

- **Vấn đề**: `200 { "success": false, "error": "not found" }` → client, proxy, monitoring đều tưởng thành công; không retry đúng chỗ.
- **Best Practice**: status code đúng ngữ nghĩa + ProblemDetails.

### C. Breaking change không version

- **Vấn đề**: đổi `startsAt` thành `schedule.startsAt` → app di động bản cũ hỏng ngay khi deploy.
- **Best Practice**: thêm field thay vì đổi; bắt buộc đổi → version mới, giữ bản cũ tới hết thời hạn deprecate.

### D. Idempotency chỉ trả lại "một phần"

- **Vấn đề**: replay thiếu header `Location`, hoặc body đổi casing (`title` → `Title` do serializer khác cấu hình) — client parse lỗi ở lần retry (gặp khi thử).
- **Best Practice**: lưu đủ status + header cần thiết + body, serialize bằng cùng cấu hình với response thật (`JsonSerializerOptions.Web`).

### E. Idempotency-Key không có fingerprint / không theo người gọi

- **Vấn đề**: cùng key khác body → trả response cũ, client tưởng đã tạo bản mới (đã thử); key không gắn người gọi → người B dùng trùng key nhận response của người A (lộ dữ liệu).
- **Best Practice**: key = `{sub}:{key}`; lưu hash request, khác → 422; tạo thứ liên quan tiền → lưu key trong DB cùng transaction, `UNIQUE`.

---

## 5. Câu hỏi tự kiểm tra (→ README mục 5, câu 1–3)

**Câu hỏi 1 (buổi 38): Safe và idempotent khác nhau thế nào? Xếp `GET`, `PUT`, `PATCH`, `DELETE`, `POST` vào bảng. Vì sao `DELETE` gọi lần 2 trả 404 mà vẫn là idempotent?**

- **Trả lời**:
  - **Safe** = không đổi dữ liệu server: `GET`, `HEAD`, `OPTIONS`. **Idempotent** = gọi N lần, **trạng thái server** như gọi 1 lần: mọi method safe + `PUT`, `DELETE`. **Không** idempotent: `POST` (mỗi lần tạo một bản ghi), `PATCH` theo chuẩn (vd. "cộng thêm 1") — thường thiết kế cho idempotent nhưng không được đảm bảo. Safe ⇒ idempotent, ngược lại không đúng.
  - `DELETE` lần 2 trả 404 vẫn idempotent vì idempotency nói về **trạng thái server** (sau lần 1 hay lần N, bản ghi đều không còn), không đòi response giống nhau.

**Câu hỏi 2 (buổi 38): Khi nào cần version API? So sánh version qua URL, query string, header. TicketHub có nên version ngay không?**

- **Trả lời**:
  - Cần version khi có **breaking change**: đổi tên / xóa field, đổi kiểu, đổi hình dạng response, đổi ngữ nghĩa. Thêm field / endpoint mới thì không cần.
  - URL (`/api/v2/events/7`): rõ, dễ test, cache / log theo URL — URL đổi giữa các version; phổ biến nhất. Query (`?api-version=2.0`): URL resource giữ nguyên — dễ quên, lẫn với filter. Header (`X-Api-Version: 2.0`): URL sạch — khó thử trên trình duyệt, cache phải `Vary` theo header.
  - TicketHub: hai cách đều hợp lý — chưa có client ngoài, chưa breaking change → có thể hoãn (YAGNI); hoặc đặt `v1` ngay từ đầu vì **rẻ lúc chưa ai dùng**, thêm sau thì phải đổi URL của client đang có. Quan trọng là quyết định **trước** khi có client ngoài.

**Câu hỏi 3 (buổi 38): Thiết kế `Idempotency-Key` cho endpoint đặt vé: key do ai sinh, lưu ở đâu, xử lý thế nào khi gửi lại lúc đang chạy / đã xong / body khác? Vì sao đặt vé nên lưu key trong database thay vì Redis?**

- **Trả lời**:
  - Key do **client** sinh (UUID), gửi lại cùng key khi retry; phạm vi theo **người gọi**: `{sub}:{key}` — hai người trùng key không đụng nhau.
  - Lần đầu: ghi `processing` → chạy → lưu status + `Location` + body + **fingerprint** (hash request), TTL (vd. 24 giờ). Gửi lại khi **đang chạy** → 409; **đã xong**, fingerprint khớp → trả y hệt + `Idempotent-Replayed: true`; **body khác** → 422. Lần đầu lỗi → xóa key cho phép gửi lại.
  - Đặt vé lưu key trong **database cùng transaction** với giữ vé / tạo đơn (`UNIQUE (sub, key)`): tạo đơn và ghi key cùng thành công hoặc cùng thất bại; không có khe "ghi Redis xong mà DB lỗi" hay ngược lại; `UNIQUE` chặn tuyệt đối hai request đồng thời (`IDistributedCache` không có `SET NX`); không mất key khi Redis bị xóa / hết RAM (eviction).
