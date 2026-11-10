# Nháp buổi 33: Cache danh sách bằng Redis, xóa cache khi dữ liệu đổi

> Kế hoạch TECH: buổi #33 (⭐ 🔴 Bắt buộc) · Kết quả cần có: **Cache-aside pattern hoạt động đúng, không trả dữ liệu cũ**.
>
> Làm trên repo [TicketHub](https://github.com/Duon0402/TicketHub), nối tiếp buổi 32 (`CachedEventQueries`). Phiên bản như buổi 32: Redis 8.10, `Microsoft.Extensions.Caching.StackExchangeRedis` 10.0.14.

---

## 1. Mục tiêu (→ README mục 1)

- Cache danh sách sự kiện (US-06) — endpoint đọc nhiều nhất, có phân trang nên **một thay đổi ảnh hưởng nhiều key**.
- Xóa cache đúng lúc dữ liệu đổi (invalidation) để buổi 32 hết cảnh "hủy rồi vẫn báo Published".
- Biết vì sao `IDistributedCache` không xóa được "mọi key danh sách" và cách lách bằng **key phiên bản**.
- Hiểu thứ tự **lưu DB → xóa cache**, các khe hở còn lại, và vì sao vẫn giữ TTL làm lưới an toàn.

---

## 2. Bản chất (→ README mục 2.M–P)

### M. Cache-aside đủ vòng: đọc và ghi (buổi 33)

Buổi 29–32 mới làm nửa **đọc** của cache-aside. Đủ vòng:

```
Đọc:  app ──GET key──► cache ── hit ──► trả
                          └── miss ──► DB ──► SET key (TTL) ──► trả
Ghi:  app ──► DB (lưu, commit) ──► XÓA key liên quan ──► lần đọc sau miss, lấy dữ liệu mới
```

Khi ghi, có hai lựa chọn với cache:

| Cách | Làm gì | Vấn đề |
|---|---|---|
| **Xóa** key (chọn cách này) | `RemoveAsync(key)` | lần đọc sau tốn một lượt DB — chấp nhận được |
| Cập nhật key | dựng lại DTO rồi `SetAsync` | phải biết đúng mọi key bị ảnh hưởng và dựng đúng DTO ở chỗ ghi (trùng code query); hai request ghi cùng lúc có thể ghi đè bản cũ lên bản mới |

Xóa đơn giản và an toàn hơn: chỗ ghi chỉ cần biết **key nào**, không cần biết **dữ liệu mới trông ra sao**.

### N. Danh sách: nhiều key, xóa không xuể → key phiên bản (buổi 33)

Danh sách có phân trang → mỗi tổ hợp `page`, `pageSize` là một key. Hủy một sự kiện thì nó có thể nằm ở **bất kỳ trang nào** → phải xóa **mọi** key danh sách.

`IDistributedCache` chỉ có `RemoveAsync(key)` từng key, **không** có "xóa theo mẫu" (`events:list:*`). Dùng thẳng Redis thì có `SCAN` + `DEL` nhưng chậm và rắc rối (bẫy 4.M buổi 32).

Cách lách — **key phiên bản** (namespace versioning):

```
events:list:version  = "0"                   ← một key nhỏ, không hết hạn

Đọc trang 1:  version = GET events:list:version  → "0"
              key     = events:list:v0:p1:s20    → cache-aside như thường

Hủy sự kiện:  SET events:list:version = "2395292c…"    (Guid mới)

Đọc trang 1:  version = "2395292c…" → key = events:list:v2395292c…:p1:s20 → miss → DB → dữ liệu mới
              events:list:v0:p1:s20 vẫn còn trong Redis nhưng KHÔNG ai đọc nữa → tự hết hạn theo TTL
```

| | |
|---|---|
| Được | "xóa" mọi trang bằng **một** lệnh, không cần biết có bao nhiêu key |
| Mất | mỗi lần đọc danh sách thêm một lượt đọc key phiên bản; key cũ nằm thừa tới hết TTL (đã chạy thử: thấy `v0`, `v2395…`, `v9bc9…` cùng tồn tại) |
| Bắt buộc | key danh sách **phải có TTL** — không thì key cũ nằm mãi, Redis đầy dần |

Hai quyết định đi kèm (có trong khung):

- **Key tạo từ giá trị đã kẹp** (`EventQueries.Normalize`): `pageSize=1000` và `pageSize=50` cho cùng dữ liệu → cùng key `…:s50`. Tạo key từ input thô thì client gửi `pageSize=51, 52, 53…` đẻ ra vô số key giống hệt nhau.
- **Không cache khi có lọc ngày** (`from` / `to`): tổ hợp ngày gần như vô hạn, ít người dùng → cache chỉ tốn RAM. Cache **đường nóng** (trang chủ, vài trang đầu), phần còn lại hỏi DB.

Danh sách chỉ gồm sự kiện **chưa diễn ra** (`StartsAt > now`) → kể cả không ai sửa gì, kết quả vẫn đổi theo thời gian. TTL danh sách để ngắn (**1 phút**): sự kiện vừa bắt đầu có thể còn hiện tối đa 1 phút — chấp nhận được.

### O. Xóa cache ở đâu: Application gọi, Infrastructure làm (buổi 33)

Chỗ biết "dữ liệu vừa đổi" là **use case** trong `OrganizerEventService` (Application). Nhưng Application không được biết Redis hay key (dependency rule) → thêm một interface theo đúng kiểu đảo chiều phụ thuộc:

```csharp
// Application — chỉ nói "sự kiện này vừa đổi"
public interface IEventCacheInvalidator
{
    Task InvalidateAsync(Guid eventId, CancellationToken cancellationToken);
}

// Infrastructure — biết cache gì, key nào
public class EventCacheInvalidator(IDistributedCache cache) : IEventCacheInvalidator { ... }
```

Mọi key đặt ở **một chỗ** (`EventCacheKeys`): chỗ đọc (`CachedEventQueries`) và chỗ xóa (`EventCacheInvalidator`) dùng chung hàm tạo key — gõ tay chuỗi ở hai nơi thì sửa một nơi, quên nơi kia là cache không bao giờ bị xóa.

**Use case nào cần xóa?** Chỉ những thay đổi mà **khách có thể đang xem từ cache**. Bản nháp không bao giờ được cache (buổi 32 mục 2.K), và Domain chỉ cho sửa / thêm hạng vé khi còn nháp → câu đoán 4.

### P. Thứ tự lưu DB và xóa cache — các khe hở (buổi 33)

**Xóa TRƯỚC khi lưu — sai:**

```
Request ghi (hủy):   xóa cache ─────────────── lưu DB (Cancelled)
Request đọc:                    miss → đọc DB (còn Published) → ghi cache "Published"
                                                                    ↑ cache cũ, sống tới hết TTL
```

**Xóa SAU khi lưu — đúng**, nhưng vẫn còn khe hẹp:

```
Request đọc:   miss → đọc DB (Published) ................................ ghi cache "Published"
Request ghi:                         lưu DB (Cancelled) → xóa cache
```

Request đọc đọc DB trước khi ghi xong, nhưng ghi cache **sau** khi cache đã bị xóa → cache cũ. Hiếm (cần hai request đan nhau đúng khoảnh khắc) → chấp nhận, **TTL là lưới an toàn** cuối cùng: tệ nhất sai bằng đúng TTL.

**Xóa cache lỗi sau khi DB đã lưu** (đã chạy thử — tắt Redis rồi hủy sự kiện):

- DB đã `Cancelled` nhưng client nhận **500** sau ~6 giây → client tưởng chưa hủy, bấm lại → `400 Event is already cancelled`.
- Phiên bản danh sách không đổi → danh sách vẫn hiện sự kiện tới hết TTL (1 phút).

DB và Redis là **hai hệ riêng**, không có transaction chung → không bao giờ "lưu cả hai hoặc không gì cả". Hệ thật xử lý bằng: bắt lỗi xóa cache, ghi log, trả thành công (dữ liệu chính đã đúng, cache tự lành theo TTL); hoặc ghi "việc cần xóa cache" vào DB cùng transaction rồi job nền làm sau (Outbox — buổi #68).

---

## 3. Thực hành (→ README mục 3.D)

### D. Cache danh sách và invalidation — TicketHub (buổi 33)

**Đã tạo sẵn** (repo TicketHub):

| File | Có gì |
|---|---|
| `Application/Abstractions.cs` | `IEventCacheInvalidator` |
| `Application/OrganizerEventService.cs` | nhận `IEventCacheInvalidator` qua constructor (`_cache`) — **TODO bước 4** |
| `Persistence/EventCacheKeys.cs` | `Detail(id)`, `ListVersion`, `List(version, page, pageSize)` |
| `Persistence/EventCacheInvalidator.cs` | khung — **TODO bước 3** |
| `Persistence/EventQueries.cs` | tách `Normalize(query)` (kẹp page / pageSize) để decorator dùng chung |
| `Persistence/CachedEventQueries.cs` | `ListOptions` (1 phút), `DetailKey` chuyển sang `EventCacheKeys` — **TODO bước 2** |
| `EventsModule.cs` | đăng ký `IEventCacheInvalidator` |
| `TicketHub.Api.http` | mục "Cache danh sách + invalidation (buổi #33)" |

**Bạn viết:** bước 2, 3, 4.

**Bước 1 — chuẩn bị.** Redis đang chạy (`docker ps` thấy `tickethub-redis`). Cần **ít nhất 2 sự kiện đã mở bán** (tạo → thêm hạng vé → publish trong `.http`) và một sự kiện **nháp** có hạng vé (để publish ở bước 6).

**Bước 2 — cache danh sách (mục N, tự viết).** `CachedEventQueries.GetPublishedAsync` theo 4 gạch trong TODO.

**Bước 3 — `InvalidateAsync` (mục N, O, tự viết).** `EventCacheInvalidator`: xóa key chi tiết + đổi phiên bản danh sách.

**Bước 4 — gọi xóa cache trong use case (mục O, P, tự viết).** `OrganizerEventService`: tự chọn method cần gọi và đặt trước hay sau `SaveChangesAsync` (câu đoán 4, 5).

**Bước 5 — xem cache danh sách hoạt động.** Chạy API (5200) và instance thứ hai (5201, lệnh ở buổi 32 bước 6). Terminal thứ ba: `docker exec -it tickethub-redis redis-cli MONITOR`.

1. Gửi lần lượt 4 request trong mục "Cache danh sách" của `.http`. Log 5200 / 5201 lần nào có `Executed DbCommand`?
2. `Ctrl+C` MONITOR, vào `redis-cli` gõ `KEYS *` — có những key danh sách nào (câu đoán 2)?

**Bước 6 — invalidation.**

1. Gọi danh sách (5201) và chi tiết một sự kiện đang bán → đã nằm trong cache.
2. Bật lại MONITOR. Hủy sự kiện đó qua **5200** → MONITOR in gì?
3. Ngay lập tức gọi chi tiết + danh sách qua **5201** → status? còn trong danh sách không?
4. Publish sự kiện nháp ở bước 1 → gọi danh sách → có ngay không?
5. `KEYS *` — key `v0` cũ còn không? Phiên bản hiện tại: `HGET tickethub:events:list:version data` (key phiên bản cũng là hash — buổi 32 mục 2.J).

**Bước 7 — Redis sập lúc đang hủy (mục P).** Chọn một sự kiện đang bán, gọi danh sách cho nó vào cache, rồi:

```
docker stop tickethub-redis
```

Hủy sự kiện đó → status code? thời gian? Xem trong DB: `docker exec tickethub-db psql -U postgres -d tickethub -c "select title, status from events.events"`. Rồi `docker start tickethub-redis`, gọi danh sách ngay → sự kiện còn không? Chờ hơn 1 phút gọi lại. Thử hủy lại lần nữa → ?

**Đoán trước khi chạy:**
1. Làm xong bước 2, **chưa** làm bước 3–4: hủy một sự kiện đang bán → danh sách và chi tiết ra sao, trong bao lâu?
2. Bước 5: `?page=1&pageSize=20`, `?page=0&pageSize=1000`, `?from=…` — tạo ra những key nào?
3. Bước 6: sau khi hủy, `KEYS *` có gì? Key `v0` cũ có bị xóa không?
4. Bước 4: trong `Create`, `Update`, `AddTicketType`, `Publish`, `Cancel`, method nào **thật sự cần** gọi `InvalidateAsync`?
5. Bước 4: gọi `InvalidateAsync` **trước** `SaveChangesAsync` thì có thể sai thế nào?
6. Bước 7: Redis tắt, hủy sự kiện → client nhận gì? DB có đổi không? Danh sách sau khi bật lại Redis? Hủy lần hai?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. Chi tiết: vẫn **`Published`** tới 5 phút (như buổi 32). Danh sách: vẫn có sự kiện đó, `status: Published` tới **1 phút** (TTL danh sách) → TTL ngắn giới hạn thời gian sai, nhưng không làm hết sai.
2. `tickethub:events:list:v0:p1:s20` và `tickethub:events:list:v0:p1:s50` (`page=0` → 1, `pageSize=1000` → 50 — key từ giá trị đã kẹp). Có `from` → **không** key nào. Lần đầu có SQL (hai câu: đếm + lấy trang), lần sau / qua 5201 không có.
3. MONITOR khi hủy: `UNLINK "tickethub:events:detail:<id>"` (`RemoveAsync` dùng `UNLINK` — xóa không chặn) rồi `HMSET "tickethub:events:list:version" … "data" "<guid>"` **không** kèm `EXPIRE`. `KEYS *`: key `v0:…` **vẫn còn** (bị bỏ rơi, hết hạn sau ≤ 1 phút), thêm `events:list:version` và key `v<guid>:p1:s20` mới khi có người đọc lại. Chi tiết qua 5201: `Cancelled` ngay; danh sách không còn sự kiện. Publish sự kiện mới → có trong danh sách ngay.
4. **Chỉ `Publish` và `Cancel`.** `Create` tạo bản nháp; `UpdateDetails`, `AddTicketType` chỉ chạy khi còn nháp (Domain ném `DomainException` nếu không) — bản nháp không nằm trong cache nào. Gọi thêm ở `Update` / `AddTicketType` không sai (chỉ thừa một lượt Redis), và an toàn hơn nếu sau này luật Domain đổi (cho sửa sự kiện đang bán) — đánh đổi giữa "đúng tối thiểu" và "phòng xa".
5. Mục 2.P: request đọc chen vào giữa "xóa cache" và "lưu DB" → đọc DB cũ, ghi lại cache cũ → sai tới hết TTL. Ngoài ra nếu `SaveChangesAsync` lỗi (409 concurrency, 400 domain) thì cache đã bị xóa oan (vô hại nhưng vô ích).
6. **500** sau ~**6 giây** (`RedisConnectionException`), nhưng DB **đã** `Cancelled` (lưu xong mới xóa cache). Bật Redis lại → danh sách **vẫn còn** sự kiện (phiên bản chưa đổi) tới hết TTL 1 phút; chi tiết đúng nếu trước đó chưa cache. Hủy lần hai → **400** `Event is already cancelled` — client nhận 500 tưởng chưa hủy, thử lại thì bị báo lỗi khác.

</details>

---

## 4. Bẫy thường gặp (→ README mục 4.R–V)

### R. Xóa cache trước khi lưu DB (buổi 33)

- **Vấn đề**: request đọc chen vào giữa → ghi lại dữ liệu cũ vào cache, sai tới hết TTL (mục 2.P).
- **Best Practice**: lưu DB (commit) **rồi** mới xóa cache; giữ TTL làm lưới an toàn cho khe hở còn lại.

### S. Quên xóa cache ở một đường ghi (buổi 33)

- **Vấn đề**: thêm use case mới (ví dụ "đổi giờ sự kiện đang bán", job nền tự hủy sự kiện, script SQL sửa tay) mà quên gọi `InvalidateAsync` → cache cũ. Giống bẫy 4.A buổi 29 và 4.J buổi 30, nay ở quy mô nhiều module.
- **Best Practice**: một chỗ duy nhất biết key (`EventCacheKeys`, `IEventCacheInvalidator`); khi thêm đường ghi, rà "khách có đang xem dữ liệu này từ cache không"; sửa DB bằng tay thì xóa cache bằng tay (`DEL` / đổi phiên bản).

### T. Key cache tạo từ input thô (buổi 33)

- **Vấn đề**: `pageSize=50`, `51`, `1000`… cùng dữ liệu nhưng khác key → cache phình, tỉ lệ hit thấp; client có thể cố ý đẻ key để làm đầy Redis.
- **Best Practice**: chuẩn hóa input trước (kẹp, làm tròn, sắp xếp tham số) rồi mới tạo key; không cache các tổ hợp hiếm (lọc tự do).

### U. Lỗi xóa cache biến thành lỗi của request (buổi 33)

- **Vấn đề**: DB đã lưu nhưng Redis lỗi → 500 → client tưởng thất bại, thử lại (bước 7).
- **Best Practice**: dữ liệu chính đã đúng thì lỗi cache chỉ nên ghi log cảnh báo (cache tự lành theo TTL); việc cần chắc chắn thì đưa vào Outbox (buổi #68). Cùng ý với bẫy 4.L buổi 32 nhưng ở chiều ghi.

### V. Miss xong gọi DB hai lần (buổi 33, gặp khi làm bài)

- **Vấn đề**: `var list = await inner.GetPublishedAsync(...); await cache.SetStringAsync(..., list, ...); return await inner.GetPublishedAsync(...);` — mỗi lần miss chạy 4 câu SQL thay vì 2, và dữ liệu trả về có thể khác bản vừa ghi cache. Kèm theo: `?? new PagedResult([], 0, 0, 0)` khi deserialize ra `null` → bịa một trang trống thay vì báo lỗi / hỏi lại DB.
- **Best Practice**: miss → gọi nguồn **một lần**, ghi cache, trả **chính biến đó**; không bịa dữ liệu khi cache hỏng — coi như miss.

---

## 5. Câu hỏi tự kiểm tra (→ README mục 5, câu 10–12)

**Câu hỏi 10 (buổi 33): Cache-aside đủ vòng gồm những bước nào? Khi dữ liệu đổi, vì sao chọn xóa key thay vì cập nhật key?**

- **Trả lời**: Đọc: tạo key → hỏi cache → có thì trả; không có → query DB → ghi cache kèm TTL → trả. Ghi: lưu, commit DB → **sau đó** xóa key liên quan → lần đọc sau miss, lấy dữ liệu mới. Chọn xóa vì chỗ ghi chỉ cần biết **key**, không cần biết dữ liệu mới trông ra sao. Cập nhật key thì: phải dựng lại DTO giống hệt query (trùng code, query đổi quên sửa là lệch); không dựng lại được mọi trang danh sách bị ảnh hưởng; hai request ghi cùng lúc có thể ghi bản cũ đè bản mới — xóa hai lần vẫn chỉ là xóa, không có vấn đề thứ tự.

**Câu hỏi 11 (buổi 33): Vì sao không xóa được "mọi trang danh sách" bằng `IDistributedCache`? Key phiên bản giải quyết thế nào, cái giá là gì?**

- **Trả lời**: `IDistributedCache` chỉ có `RemoveAsync(key)` từng key, không có xóa theo mẫu (`events:list:*`), và chỗ ghi không biết đang tồn tại những key trang nào (`p1 s20`, `p2 s20`, `p1 s50`…); `SCAN` + `DEL` của Redis thì chậm và gắn code vào Redis. Key phiên bản: ghép phiên bản vào mọi key danh sách (`v0:p1:s20`); invalidation chỉ cần **một lệnh** đổi phiên bản → mọi lần đọc sau tạo key mới, miss, lấy DB; key cũ không bị xóa mà không còn ai đọc. Cái giá: key cũ nằm thừa tới hết TTL (key danh sách **bắt buộc** có TTL); mỗi lần đọc thêm một lượt đọc key phiên bản (hai `HMGET`); key phiên bản không được hết hạn (mất thì quay về `"0"`, có thể đọc trúng `v0` cũ).

**Câu hỏi 12 (buổi 33): Xóa cache trước hay sau khi lưu DB? Sau khi làm đúng thứ tự, còn những khe hở nào, và vì sao vẫn cần TTL?**

- **Trả lời**: **Sau.** Xóa trước thì request đọc chen vào giữa "xóa" và "lưu" đọc DB cũ, ghi lại cache cũ → sai tới hết TTL (lý do chính; còn "save lỗi thì đã xóa oan" chỉ tốn một lượt query, vô hại vì dữ liệu cũ vẫn đúng). Làm đúng thứ tự vẫn còn: (1) race hẹp — request đọc đọc DB trước khi commit nhưng ghi cache sau khi đã xóa; (2) xóa cache lỗi sau khi DB đã lưu (bước 7: DB `Cancelled`, client 500, danh sách vẫn hiện) — DB và Redis không có transaction chung. TTL là lưới an toàn cuối cùng: rơi vào khe nào thì cache sai tối đa bằng TTL (bước 7: 40 giây sau tự đúng).
