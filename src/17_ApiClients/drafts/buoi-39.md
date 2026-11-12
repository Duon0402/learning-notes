# Nháp buổi 39: Pagination, filtering và sorting cho endpoint danh sách

> Kế hoạch TECH: buổi #39 (🟡 Nên học) · Kết quả cần có: **endpoint hỗ trợ phân trang và lọc, test được**.
>
> TicketHub đã có phân trang offset (`page`, `pageSize`, `ThenBy(Id)` — #49) và lọc `From` / `To`. Buổi này thêm lọc từ khóa / giá, sắp xếp có whitelist, metadata trang; so offset với keyset bằng lab SQL [lab39/setup.sql](../lab39/setup.sql). Số liệu trong bài đã đo thật.

---

## 1. Mục tiêu (→ README mục 1)

- Thiết kế query string cho danh sách: phân trang, lọc, sắp xếp — an toàn với input của client.
- Hiểu hai kiểu phân trang **offset** và **keyset (cursor)**: chi phí, trôi trang, khi nào dùng cái nào.
- Sắp xếp **ổn định** (cột phụ duy nhất) và chỉ cho sắp xếp theo whitelist.
- Biết cái giá của `COUNT(*)`, của filter với cache, và index cho danh sách.

---

## 2. Bản chất (→ README mục 2.F–J)

### F. Hình dạng request và response

```
GET /api/events?page=2&pageSize=20&q=concert&maxPrice=300000&from=2027-01-01&sort=-startsAt
```

| Phần | Quy ước |
|---|---|
| Phân trang | `page` (từ 1) + `pageSize` (mặc định 20, **kẹp** tối đa 50 — không tin client) |
| Lọc | Mỗi điều kiện một tham số rõ nghĩa: `q`, `maxPrice`, `from`, `to`; nhiều tham số = **AND** |
| Sắp xếp | `sort=startsAt` tăng dần, `sort=-startsAt` giảm dần; chỉ field trong **whitelist** |

```json
{
  "items": [ ... ],
  "page": 2, "pageSize": 20,
  "totalCount": 137, "totalPages": 7, "hasNextPage": true
}
```

Metadata trang (`totalPages`, `hasNextPage`) giúp client vẽ nút phân trang mà không tự tính. Một số API đặt link trang trong header `Link: <...?page=3>; rel="next"` — TicketHub dùng body cho đơn giản.

### G. Offset và keyset pagination

| | Offset (`OFFSET n LIMIT k`) | Keyset / cursor (`WHERE (starts_at, id) > (...) LIMIT k`) |
|---|---|---|
| Client gửi | Số trang | "Con trỏ" = giá trị sắp xếp của dòng cuối trang trước |
| Nhảy tới trang bất kỳ | ✅ | ❌ chỉ tới trang kế / trước |
| Chi phí trang sâu | **Tăng theo n** — DB đọc rồi bỏ n dòng | **Không đổi** — nhảy thẳng vào index |
| Dữ liệu thêm / xóa giữa hai lần đọc | Trôi trang: dòng **lặp** hoặc **bị bỏ sót** | Không trôi |
| Hợp với | Danh sách có số trang, dữ liệu vừa phải (TicketHub) | Feed vô hạn, cuộn mãi, bảng rất lớn, đồng bộ dữ liệu |

Đo trên 200.000 dòng, index `(starts_at, id)`:

| Truy vấn | Thời gian |
|---|---|
| `ORDER BY starts_at, id LIMIT 20 OFFSET 0` | 0,19 ms |
| `... OFFSET 190000` | **37 ms** — `Index Scan ... rows=190020`, đọc rồi bỏ 190.000 dòng |
| `WHERE (starts_at, id) > ('2028-01-31 20:00+00', '01a1...') ... LIMIT 20` | **0,23 ms** — `Index Cond: ROW(starts_at, id) > ROW(...)` |
| `SELECT count(*)` toàn bảng | 17,7 ms — `Seq Scan`, mỗi request trả `totalCount` đều trả giá này |

Trôi trang (đã thử): đọc trang 1 (#1, #2, #3) → có người chèn một sự kiện mới vào đầu → đọc trang 2 bằng `OFFSET 3` được #3, #4, #5 — **#3 lặp lại**. Xóa thì ngược lại: một dòng bị bỏ sót.

Keyset trong EF Core:

```csharp
var page = await db.Events
    .Where(e => e.StartsAt > lastStartsAt || (e.StartsAt == lastStartsAt && e.Id.CompareTo(lastId) > 0))
    .OrderBy(e => e.StartsAt).ThenBy(e => e.Id)
    .Take(pageSize)
    .ToListAsync(ct);
// cursor trả cho client: Base64 của (StartsAt, Id) dòng cuối — client không cần hiểu nội dung
```

### H. Sắp xếp ổn định và whitelist

- **Ổn định**: nhiều sự kiện trùng `StartsAt` (lab: mỗi giờ 20 sự kiện) → `ORDER BY starts_at` không quy định thứ tự giữa chúng → DB có thể trả khác nhau giữa hai lần gọi → dòng nhảy trang. Luôn thêm **cột phụ duy nhất** (`ThenBy(e => e.Id)`).
- **Whitelist**: không ghép thẳng `sort` của client vào truy vấn (dynamic LINQ / SQL theo tên cột) — client có thể sắp theo cột không có index (chậm), cột nhạy cảm, hoặc gây lỗi. Map từng giá trị cho phép sang biểu thức cố định; giá trị lạ → **400**, không âm thầm dùng mặc định (client tưởng đã sắp theo ý mình).
- Mỗi kiểu sắp xếp hay dùng nên có **index khớp thứ tự** (`(starts_at, id)`); sắp theo giá tính từ bảng con (`MIN(price)`) thì DB phải tính cho mọi dòng rồi mới sắp — chấp nhận được với dữ liệu nhỏ.

### I. Lọc an toàn

- Giá trị lọc đi qua **tham số** (EF tự tham số hóa) → không SQL injection.
- Nhưng `LIKE` / `ILIKE` có ký tự đặc biệt riêng: `%` (mọi chuỗi), `_` (một ký tự). Client gửi `q=%` → `ILIKE '%%%'` khớp **tất cả**; `q=a_c` khớp cả "abc". Cần **escape** (`\%`, `\_`, `\\`) nếu muốn tìm đúng ký tự đó — gọi là wildcard injection.
- `ILIKE '%từ%'` không dùng B-tree (mục 15) → bảng lớn dùng full-text search / `pg_trgm`.
- Kẹp mọi giới hạn: `pageSize ≤ 50`, độ dài `q`, khoảng ngày hợp lý.

### J. `COUNT` và cache

- `totalCount` = một câu `COUNT(*)` riêng với cùng điều kiện lọc — bảng lớn tốn kém. Lựa chọn: bỏ `totalCount` (chỉ trả `hasNextPage` bằng cách lấy `pageSize + 1` dòng), đếm ước lượng, hoặc cache số đếm.
- Cache danh sách (#33) chỉ hợp với tổ hợp tham số **ít và hay gặp**. Mỗi `q` / `maxPrice` / `sort` khác nhau là một key → tỉ lệ trúng thấp, Redis đầy key rác → **không cache** các truy vấn có lọc / sắp xếp riêng (TicketHub đã làm vậy với `From` / `To`).

---

## 3. Thực hành (→ README mục 3.C–D)

### C. Offset vs keyset — [lab39/setup.sql](../lab39/setup.sql)

```
cd /d D:\MyData\MyProjects\learning-notes
docker exec tickethub-db psql -U postgres -c "create database lab39"
docker cp src/17_ApiClients/lab39/setup.sql tickethub-db:/tmp/setup39.sql
docker exec tickethub-db psql -U postgres -d lab39 -f /tmp/setup39.sql
docker exec -it tickethub-db psql -U postgres -d lab39
```

Trong psql (`\timing on`):

```sql
explain analyze select id, title, starts_at from events order by starts_at, id limit 20 offset 0;
explain analyze select id, title, starts_at from events order by starts_at, id limit 20 offset 190000;

-- lấy dòng cuối "trang trước" để làm con trỏ
select starts_at, id from events order by starts_at, id limit 1 offset 189999;
-- dán giá trị vừa lấy vào đây
explain analyze select id, title, starts_at from events
where (starts_at, id) > ('<starts_at>', '<id>') order by starts_at, id limit 20;

-- trôi trang: chạy trong transaction để không làm bẩn dữ liệu
begin;
select title from events order by starts_at, id limit 3 offset 0;
insert into events (title, starts_at) values ('MỚI chen vào đầu', '2026-12-31 00:00+00');
select title from events order by starts_at, id limit 3 offset 3;
rollback;
```

Xong: `\q`, dọn `docker exec tickethub-db psql -U postgres -c "drop database lab39"`.

### D. Lọc, sắp xếp, metadata trang — TicketHub

**Đã làm sẵn:**
- `EventListQuery` thêm `Q`, `MaxPrice`, `Sort`; lớp `EventListSort` với hằng số và `Allowed` (`Dtos.cs`).
- `TODO (buổi #39)` ở `Dtos.cs` (2 chỗ), `EventQueries.cs` (3 chỗ), `CachedEventQueries.cs`, `EventsEndpoints.cs`.

**Bạn viết:**
1. `EventListSort.IsValid(string? sort)`.
2. `PagedResult<T>`: `TotalPages` (làm tròn lên), `HasNextPage`.
3. `EventQueries.GetPublishedAsync`: lọc `Q` (tiêu đề **hoặc** địa điểm, `EF.Functions.ILike`), lọc `MaxPrice` (`TicketTypes.Any(...)`), `switch` theo `Sort` — luôn `ThenBy(e => e.Id)`.
4. `CachedEventQueries`: có `Q` / `MaxPrice` / `Sort` → gọi thẳng `inner`, không cache.
5. Endpoint: `Sort` không hợp lệ → `Results.ValidationProblem(new Dictionary<string, string[]> { ["sort"] = [...] })`.

**Chạy thử** (thêm vào `TicketHub.Api.http`): tạo vài sự kiện published có giá khác nhau rồi gọi `?q=...`, `?maxPrice=...`, `?sort=-price`, `?sort=abc`, `?q=%`, `?pageSize=1&page=2`.

**Đoán trước khi chạy:**
1. Lab: `OFFSET 190000` chậm hơn `OFFSET 0` cỡ bao nhiêu lần? Keyset ở cùng vị trí thì sao?
2. Lab trôi trang: chèn một sự kiện vào đầu giữa hai lần đọc → trang 2 có gì lạ?
3. Bỏ `ThenBy(e => e.Id)`, chỉ `OrderBy(StartsAt)` trong khi nhiều sự kiện trùng giờ → chuyện gì có thể xảy ra khi lật trang?
4. TicketHub `?sort=abc` → nếu chỉ dùng `switch` với nhánh `default` = theo ngày, client nhận gì? Có lỗi không? Vì sao bài chọn trả 400?
5. TicketHub `?q=%` → bao nhiêu sự kiện khớp?
6. `?pageSize=1000` → `pageSize` trong response là bao nhiêu?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. **~200 lần** (0,19 ms → 37 ms; `rows=190020` — đọc rồi bỏ). Keyset ở cùng vị trí **0,23 ms** — gần bằng trang đầu.
2. **#3 xuất hiện ở cả trang 1 và trang 2** — mọi dòng bị đẩy lùi một vị trí. Xóa thì có dòng bị bỏ sót.
3. Thứ tự giữa các sự kiện trùng giờ không được quy định → mỗi lần gọi DB có thể xếp khác → một sự kiện xuất hiện ở hai trang hoặc không trang nào.
4. Nhận danh sách sắp theo ngày, **200**, không lỗi — client tưởng đã sắp theo ý mình (lỗi âm thầm, khó phát hiện). 400 kèm danh sách giá trị hợp lệ → client sửa ngay.
5. **Tất cả** — `%` là ký tự đại diện của `ILIKE`; tham số hóa chặn SQL injection nhưng không chặn wildcard. Muốn tìm đúng ký tự `%` → escape.
6. **50** — `Normalize` kẹp `pageSize` (#49).

</details>

---

## 4. Bẫy thường gặp (→ README mục 4.F–K)

### F. Sắp xếp không có cột phụ duy nhất

- **Vấn đề**: `OrderBy(StartsAt)` với giá trị trùng → thứ tự không ổn định → dòng lặp / mất giữa các trang.
- **Best Practice**: luôn `ThenBy(Id)`; index khớp `(cột sắp xếp, id)`.

### G. Offset cho trang rất sâu / feed lớn

- **Vấn đề**: `OFFSET` tăng tuyến tính (đo: 37 ms ở 190.000 so với 0,19 ms ở trang đầu); dữ liệu đổi liên tục → trôi trang.
- **Best Practice**: keyset (cursor) cho feed / cuộn vô hạn / export; giới hạn số trang tối đa với offset.

### H. Sắp xếp / lọc động theo tên cột từ client

- **Vấn đề**: `OrderBy(query.Sort)` bằng dynamic LINQ / ghép SQL → sắp theo cột không index, cột nhạy cảm, lỗi runtime.
- **Best Practice**: whitelist + `switch` sang biểu thức cố định; giá trị lạ → 400.

### I. `ILIKE` không escape

- **Vấn đề**: `q=%` khớp mọi thứ, `q=_` khớp mọi tiêu đề có ít nhất một ký tự — không phải SQL injection nhưng kết quả sai và có thể quét toàn bảng.
- **Best Practice**: escape `%`, `_`, `\` khi muốn tìm đúng ký tự; giới hạn độ dài `q`; bảng lớn dùng full-text.

### J. Cache mọi tổ hợp tham số

- **Vấn đề**: mỗi `q` / `sort` / `maxPrice` một key → cache gần như không bao giờ trúng, Redis đầy key rác.
- **Best Practice**: chỉ cache trang mặc định hay gặp; truy vấn có lọc riêng đi thẳng DB.

### K. Lỗi "build qua nhưng chạy sai" khi viết lọc / sắp xếp (buổi 39, gặp khi làm bài)

- **Vấn đề**: `IsValid` viết `&&` thay `||` → mọi request 400; `TotalPages = ...` (field) thay `=> ...` (property) → không có trong JSON; `ILike(e.Title, q)` thiếu `%` → chỉ khớp khi bằng đúng; `OrderBy(e => e.TicketTypes)` (cả collection) → EF không dịch được, 500 lúc chạy.
- **Best Practice**: gọi thử từng tham số (có / không / giá trị lạ) và đọc JSON thật — compiler không bắt được các lỗi này.

---

## 5. Câu hỏi tự kiểm tra (→ README mục 5, câu 4–6)

**Câu hỏi 4 (buổi 39): Offset và keyset pagination khác nhau thế nào về chi phí và độ đúng khi dữ liệu thay đổi? TicketHub nên dùng cái nào cho danh sách sự kiện, cái nào cho "lịch sử giao dịch" của người dùng?**

- **Trả lời**:
  - **Offset**: client gửi số trang; chi phí **tăng theo độ sâu** (DB đọc rồi bỏ n dòng — lab: 0,32 ms → 58 ms ở 190.000, `Buffers` 4 → 2.715); dữ liệu thêm / xóa giữa hai lần đọc → **trôi trang** (dòng lặp / bỏ sót — lab: #3 ở cả hai trang); nhảy được tới trang bất kỳ, có `totalCount`.
  - **Keyset**: client gửi **con trỏ = giá trị sắp xếp + id** của dòng cuối (`(starts_at, id)`), không chỉ id; chi phí **gần như không đổi** (một lần tra B-tree — lab: 0,32 ms ở cùng vị trí); **không trôi trang** (trang sau = các dòng *sau* con trỏ); chỉ đi trang kế / trước, cần index khớp thứ tự.
  - TicketHub: **danh sách sự kiện → offset** (có số trang, ít trang, có lọc, cần tổng); **lịch sử giao dịch → keyset** (cuộn "xem thêm", dữ liệu thêm liên tục, dài theo thời gian).

**Câu hỏi 5 (buổi 39): Vì sao phải có cột phụ duy nhất khi sắp xếp danh sách phân trang? Vì sao chỉ cho sắp xếp theo whitelist, và giá trị lạ nên trả 400 thay vì dùng mặc định?**

- **Trả lời**:
  - Cột phụ duy nhất: giá trị trùng (nhiều sự kiện cùng giờ) → DB không cam kết thứ tự → mỗi lần gọi có thể xếp khác → một dòng ở **hai trang** hoặc **không trang nào**. `ThenBy(e => e.Id)` cố định thứ tự.
  - Whitelist: chỉ sắp theo cột **có index** (sắp cột không index trên bảng lớn = sắp cả bảng); không lộ cột nhạy cảm qua thứ tự; API rõ ràng, tài liệu liệt kê được. SQL injection chỉ là rủi ro khi ghép `sort` vào SQL / dynamic LINQ.
  - 400 thay vì mặc định: tránh **lỗi âm thầm** — `sort=pirce` mà vẫn 200 theo ngày → client tưởng đã sắp theo giá, hiển thị sai không ai biết; 400 kèm danh sách giá trị hợp lệ → lộ lỗi ngay khi dev.

**Câu hỏi 6 (buổi 39): `totalCount` có cái giá gì? Khi nào nên bỏ nó, và thay bằng gì để client vẫn biết còn trang sau?**

- **Trả lời**:
  - Giá: **một câu `COUNT(*)` riêng** cùng điều kiện lọc ở **mỗi lần** gọi — đếm hết dòng khớp (lab: 17,7 ms cho 200.000 dòng, lâu hơn cả câu lấy trang đầu 0,3 ms).
  - Bỏ khi: cuộn liên tục / "Xem thêm" (không hiện tổng trang), bảng rất lớn, endpoint gọi rất nhiều. Thay bằng `hasNextPage` tính bằng **lấy dư một dòng**: `Take(pageSize + 1)` → có dòng thứ `pageSize + 1` thì còn trang sau, trả về `pageSize` dòng. Muốn hiện tổng mà rẻ: đếm ước lượng ("khoảng 12.000") hoặc cache số đếm.
  - TicketHub giữ `totalCount` vì danh sách nhỏ, giao diện có số trang.
