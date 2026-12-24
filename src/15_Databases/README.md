# Mục 15: Databases — Relational và NoSQL, khái niệm Elasticsearch

> Roadmap: [roadmap.sh/aspnet-core](https://roadmap.sh/aspnet-core) → Databases (Relational, NoSQL, Search Engines) · Kế hoạch TECH: buổi #34
>
> Phiên bản: PostgreSQL 18 (`postgres:18-alpine`, container `tickethub-db` của TicketHub, database riêng `lab34`), extension `unaccent`.
>
> Kết quả của buổi: **note so sánh, nêu rõ tiêu chí lựa chọn** → mục 2.G. Thực hành trên database riêng `lab34` (dữ liệu tạo bằng [lab34/setup.sql](lab34/setup.sql)), không đụng dữ liệu TicketHub. Elasticsearch chỉ học khái niệm (image nặng, cần 1–2 GB RAM); MongoDB thử ở buổi #37.
>
> Tra nhanh: [CHEATSHEET.md](CHEATSHEET.md)

---

## 1. Mục tiêu bài học (Why & What)

- Biết các họ NoSQL (key-value, document, wide-column, graph, search engine) mỗi họ giỏi việc gì, kèm ví dụ đã gặp (Redis ở mục 11).
- Hiểu đánh đổi thật sự: schema lúc ghi / lúc đọc, transaction ACID / nhất quán cuối cùng, scale dọc / ngang — không phải "NoSQL nhanh hơn".
- Thấy tận mắt giới hạn của `LIKE '%...%'` và **inverted index** — lõi của Elasticsearch — ngay trong PostgreSQL.
- Có **bộ câu hỏi chọn database** dùng được khi thiết kế và khi phỏng vấn.

---

## 2. Bản chất kỹ thuật & Cơ chế bên dưới (Under the Hood)

### A. Relational: dữ liệu là bảng, luật nằm ở database (buổi 34)

| Đặc điểm | Ý nghĩa |
|---|---|
| Bảng, cột, kiểu cố định | **Schema lúc ghi** (schema-on-write): dữ liệu sai kiểu bị từ chối ngay khi `INSERT` |
| Quan hệ + `JOIN` | Lưu mỗi sự thật **một chỗ** (chuẩn hóa), ghép lại khi đọc; hỏi kiểu gì cũng được (ad-hoc query) |
| Ràng buộc (PK, FK, UNIQUE, CHECK) | Database tự giữ dữ liệu đúng — không phụ thuộc code app nào |
| Transaction **ACID** | Nhiều thay đổi thành công cùng nhau hoặc không gì cả (mục 5); giữ vé + tạo đơn của TicketHub dựa vào đây |
| Scale | Chủ yếu **dọc** (máy to hơn) + bản sao chỉ đọc (read replica); chia nhỏ ghi (sharding) khó |

Điểm yếu: đổi cấu trúc cần migration; dữ liệu mỗi dòng một kiểu (thuộc tính tùy loại sự kiện) thì bảng đầy cột `NULL`; tìm kiếm văn bản, đồ thị quan hệ nhiều tầng không phải sở trường.

### B. NoSQL: không phải một thứ, mà nhiều họ (buổi 34)

"NoSQL" = "Not only SQL": mỗi họ tối ưu cho **một kiểu truy cập**, đổi lại bỏ bớt thứ relational làm sẵn.

| Họ | Mô hình dữ liệu | Giỏi | Ví dụ | Dùng ở đâu (TicketHub / thực tế) |
|---|---|---|---|---|
| **Key-value** | key → value (bytes, hash, list…) | đọc / ghi theo key cực nhanh, TTL | **Redis** (mục 11), DynamoDB | cache, session, rate limit, giữ chỗ tạm có hạn |
| **Document** | document JSON lồng nhau, mỗi document một hình dạng | đọc / ghi **cả cụm** một lần, schema linh hoạt | MongoDB, Cosmos DB | catalog sản phẩm nhiều thuộc tính khác nhau, nội dung CMS |
| **Wide-column** | hàng có khóa phân vùng + nhiều cột thưa | ghi khổng lồ, phân tán nhiều máy | Cassandra, ScyllaDB | log sự kiện, IoT, lịch sử hoạt động |
| **Graph** | đỉnh + cạnh có thuộc tính | truy vấn quan hệ nhiều tầng ("bạn của bạn của bạn") | Neo4j | mạng xã hội, gợi ý, phát hiện gian lận |
| **Search engine** | document + **inverted index** | tìm văn bản, xếp hạng mức liên quan, lọc nhiều chiều | **Elasticsearch**, OpenSearch | ô tìm kiếm sự kiện, tìm log (ELK) |

Không có họ nào "nhanh hơn" chung chung: Redis nhanh khi đọc theo key, nhưng không `JOIN` được; MongoDB đọc một document nhanh, nhưng gom dữ liệu từ nhiều collection thì vất vả.

### C. Nhất quán: ACID, BASE, CAP (buổi 34)

- **ACID** (relational, và cả MongoDB từ 4.0 cho transaction nhiều document): đọc ngay sau khi ghi là thấy, transaction trọn vẹn.
- **BASE** (nhiều hệ phân tán): *Basically Available, Soft state, Eventually consistent* — luôn trả lời được, các bản sao **cuối cùng** sẽ giống nhau (eventual consistency), nhưng có khoảnh khắc đọc ra dữ liệu cũ.
- **CAP**: khi mạng giữa các node bị đứt (Partition), hệ phân tán phải chọn **C** (từ chối trả lời để không sai) hoặc **A** (vẫn trả lời, có thể dữ liệu cũ). Không mất mạng thì không phải chọn.

Đã gặp ở mục 11: Redis cache và PostgreSQL là hai hệ → sau khi ghi DB, cache có thể sai trong tối đa một TTL — chính là nhất quán cuối cùng.

Nghiệp vụ cần đúng tuyệt đối (giữ vé, thanh toán, số dư) → ACID. Nghiệp vụ chịu được trễ vài giây (lượt xem, gợi ý, kết quả tìm kiếm) → nhất quán cuối cùng được.

### D. Schema lúc ghi và schema lúc đọc — JSONB là điểm giữa (buổi 34)

Document database (và cột `jsonb` của PostgreSQL) **không kiểm cấu trúc lúc ghi**: dòng nào có thuộc tính nấy.

```
attrs = {"genre":"rock","ageLimit":18}                      ← concert
attrs = {"speakers":["An","Bình"],"online":true}            ← hội thảo
attrs = {"foodStalls":12}                                    ← lễ hội ẩm thực
```

- Được: thêm thuộc tính mới không cần migration; mỗi loại sự kiện một hình dạng.
- Mất: database không còn giữ hộ — `"ageLimit": "mười tám"` vẫn ghi được, tới lúc query ép kiểu `::int` mới **lỗi**; gõ sai tên key (`agelimit`) thì nhận `NULL` **âm thầm** (đã chạy thử). Cấu trúc chuyển sang **code app** phải tự giữ — đó là ý nghĩa "schema-on-read".

PostgreSQL có cả hai: cột thường cho phần cố định (tiêu đề, ngày, giá — cần ràng buộc, `JOIN`), `jsonb` cho phần thay đổi theo loại. Nhiều hệ dùng cách này thay vì thêm một MongoDB.

Index cho JSONB là **GIN** (Generalized Inverted Index) và chỉ phục vụ một số toán tử — `attrs @> '{"genre":"rock"}'` dùng được, `attrs->>'genre' = 'rock'` **không** (bẫy 4.B).

### E. Vì sao `LIKE '%từ%'` chậm — và inverted index (buổi 34)

Index B-tree (mục 5) giống **mục lục xếp theo chữ cái đầu**: tìm "bắt đầu bằng…" nhanh, nhưng "chứa … ở giữa" thì phải đọc **từng dòng** (Seq Scan) — có index cũng vô ích.

> Bổ sung (kiểm chứng sau buổi): với collation khác `C` (database mặc định của image Postgres là `en_US.utf8`), B-tree thường **không** phục vụ cả `LIKE 'Concert%'` — kế hoạch vẫn `Seq Scan`. Muốn index cho "bắt đầu bằng…" phải tạo index với `text_pattern_ops` (`create index on events (title text_pattern_ops)` → `Index Only Scan`, `Index Cond: title ~>=~ ... AND title ~<~ ...`) hoặc dùng `pg_trgm`. SQL Server thì B-tree thường dùng được cho `LIKE 'abc%'`.

**Inverted index** (chỉ mục ngược) làm ngược lại: tách văn bản thành **từ** (token), lưu *từ → danh sách dòng chứa nó*:

```
"Đêm nhạc acoustic Trịnh Công Sơn"   (id 200001)
"Workshop guitar acoustic"           (id 200003)

acoustic → [200001, 200002, 200003]
guitar   → [200003]
nhạc     → [200001, …]
```

Tìm "acoustic" = tra một từ → có ngay danh sách. Đo thật trên 200.003 dòng: `ILIKE '%acoustic%'` **~128 ms** (đọc hết bảng) · full-text search với GIN **~0,4 ms**.

PostgreSQL có sẵn full-text search: `to_tsvector` (tách từ) + `to_tsquery` / `plainto_tsquery` + index GIN — đủ cho tìm kiếm đơn giản. Khi nào cần Elasticsearch → mục F.

### F. Elasticsearch — khái niệm (buổi 34)

Elasticsearch là **search engine** phân tán xây trên thư viện Lucene; lõi chính là inverted index ở mục E, cộng thêm:

| Khái niệm | Ý nghĩa |
|---|---|
| **Index** | Tập document cùng loại (gần giống "bảng") — khác nghĩa "index" của SQL |
| **Document** | Một bản ghi JSON |
| **Mapping** | Kiểu của từng field: `text` (tách từ để tìm), `keyword` (giữ nguyên để lọc / gom nhóm), số, ngày… |
| **Analyzer** | Chuỗi xử lý văn bản lúc ghi và lúc tìm: tách từ (tokenizer) → bộ lọc như chữ thường, **bỏ dấu** (`asciifolding`), từ đồng nghĩa… |
| **Relevance score** | Xếp hạng kết quả theo mức liên quan (mặc định BM25: từ hiếm, xuất hiện nhiều trong tài liệu ngắn → điểm cao) |
| **Shard / replica** | Index chia thành nhiều mảnh trên nhiều node để scale ngang; bản sao để chịu lỗi |
| **Near real-time** | Document ghi xong khoảng **1 giây** (refresh interval mặc định) mới tìm thấy |

Vì sao không chỉ dùng PostgreSQL full-text:

- Tiếng Việt: gõ "am thuc" phải ra "ẩm thực". PostgreSQL làm được bằng `unaccent` nhưng **không đưa thẳng vào index** được (`unaccent` không `IMMUTABLE` → lỗi, đã chạy thử) — phải tự viết hàm bọc. Elasticsearch khai báo analyzer có `asciifolding` là xong.
- Gợi ý khi gõ (autocomplete), sửa lỗi chính tả (fuzzy), lọc nhiều chiều kèm đếm (facet: "Hà Nội (12), Huế (3)"), xếp hạng tinh chỉnh được.
- Dữ liệu tìm kiếm / log rất lớn, cần scale ngang.

Nguyên tắc dùng: Elasticsearch **không phải nguồn dữ liệu gốc** (không transaction, nhất quán cuối cùng). Dữ liệu gốc ở PostgreSQL → đồng bộ sang Elasticsearch (phát event sau khi lưu — Outbox #68, hoặc đọc log thay đổi của database — CDC). Mất index thì dựng lại từ database.

Còn gặp lại ở phần log (#35–37): bộ **ELK** (Elasticsearch + Logstash + Kibana) tìm log của nhiều service.

### G. Tiêu chí chọn database — note kết quả của buổi (buổi 34)

Hỏi lần lượt — câu trả lời nghiêng về đâu thì chọn đó:

| # | Câu hỏi | Nghiêng relational | Nghiêng NoSQL / chuyên dụng |
|---|---|---|---|
| 1 | Dữ liệu có **quan hệ** chặt, cần `JOIN`, hỏi ad-hoc? | Có | Ít quan hệ, luôn đọc cả cụm → document |
| 2 | Cần **transaction / nhất quán ngay** (tiền, tồn kho)? | Có | Chịu được trễ vài giây → BASE được |
| 3 | **Cấu trúc** cố định hay mỗi bản ghi một kiểu? | Cố định | Thay đổi liên tục → document (hoặc `jsonb`) |
| 4 | **Kiểu truy cập** chính? | Đa dạng, chưa biết trước | Theo key → key-value · tìm văn bản → search engine · quan hệ nhiều tầng → graph · ghi khổng lồ theo thời gian → wide-column |
| 5 | **Quy mô** đọc / ghi có vượt một máy? | Một máy + read replica đủ | Cần chia ghi ra nhiều máy ngay từ đầu |
| 6 | Đội có **kinh nghiệm vận hành** hệ đó? Backup, giám sát, chi phí? | PostgreSQL / SQL Server quen thuộc | Thêm một hệ = thêm việc vận hành |

Mặc định hợp lý: **bắt đầu bằng relational** (PostgreSQL), thêm hệ chuyên dụng khi có **một nhu cầu cụ thể** mà relational làm kém — gọi là **polyglot persistence** (mỗi việc một kho phù hợp).

TicketHub áp dụng:

| Dữ liệu | Chọn | Vì sao |
|---|---|---|
| Sự kiện, đơn, vé còn, thanh toán | PostgreSQL | Quan hệ, ràng buộc, ACID (không bán quá — `xmin`) |
| Cache chi tiết / danh sách | Redis | Đọc theo key, TTL, chung giữa các instance |
| Thuộc tính riêng từng loại sự kiện (nếu cần) | Cột `jsonb` trong PostgreSQL | Linh hoạt mà không thêm hệ mới |
| Ô tìm kiếm sự kiện (sau này) | Elasticsearch, đồng bộ từ PostgreSQL | Tiếng Việt không dấu, gợi ý, facet — khi full-text của PostgreSQL không đủ |

---

## 3. Code & Kịch Bản Thực Hành (Code & Verify)

### A. JSONB, `LIKE` và full-text search trong PostgreSQL — database `lab34` (buổi 34)

**Đã tạo sẵn:** [lab34/setup.sql](lab34/setup.sql) — bảng `events` 200.003 dòng (`title`, `city`, `attrs jsonb` với 3 hình dạng khác nhau), index B-tree trên `title`, extension `unaccent`.

**Bạn viết:** các câu truy vấn ở bước 3 (JSONB) và bước 5 (full-text), theo gợi ý.

> Mỗi lệnh là **một dòng**, chạy ở thư mục `learning-notes`, dán được vào cả cmd lẫn PowerShell. Cần `tickethub-db` đang chạy (`docker ps`).

**Bước 1 — tạo dữ liệu.**

```
cd /d D:\MyData\MyProjects\learning-notes
docker exec tickethub-db psql -U postgres -c "create database lab34"
docker cp src/15_Databases/lab34/setup.sql tickethub-db:/tmp/setup.sql
docker exec tickethub-db psql -U postgres -d lab34 -f /tmp/setup.sql
```

Dòng cuối in `so_su_kien = 200003`. Mở phiên tương tác và bật đo thời gian:

```
docker exec -it tickethub-db psql -U postgres -d lab34
```

```
\timing on
\d events
```

**Bước 2 — `LIKE` và B-tree (mục E).**

```
explain select count(*) from events where title like '%ẩm thực%';
select count(*) from events where title like '%ẩm thực%';
```

`EXPLAIN` in kế hoạch thực thi: `Seq Scan` = đọc từng dòng, `Index Scan` / `Bitmap Index Scan` = dùng index (câu đoán 1).

**Bước 3 — JSONB (mục D, tự viết).**

1. Xem vài dòng: `select title, attrs from events limit 6;` — 3 hình dạng `attrs` khác nhau trong cùng một cột.
2. Đếm sự kiện có `genre` là `rock`, viết **hai cách**:
   - `attrs->>'genre' = 'rock'` (lấy giá trị field dạng text rồi so sánh)
   - `attrs @> '{"genre":"rock"}'` (attrs "chứa" cặp key–value này)
3. Tạo index GIN: `create index ix_events_attrs on events using gin (attrs);` rồi `analyze events;`
4. `explain` lại **cả hai** câu ở ý 2 — câu nào dùng index (câu đoán 2)?
5. Ghi một dòng sai kiểu: `insert into events (title, city, attrs) values ('Rock đêm khuya', 'Hà Nội', '{"genre":"rock","ageLimit":"mười tám"}');` → thành công không (câu đoán 3)? Rồi đếm sự kiện từ 18 tuổi: `select count(*) from events where (attrs->>'ageLimit')::int >= 18;`
6. Gõ sai hoa / thường tên key: `select attrs->>'agelimit' from events where title = 'Rock đêm khuya';`

**Bước 4 — tách từ (mục E).**

```
select to_tsvector('simple', 'Đêm nhạc acoustic Trịnh Công Sơn');
select to_tsvector('simple', unaccent('Đêm nhạc acoustic Trịnh Công Sơn'));
```

Đây chính là những "từ" đi vào inverted index (số sau dấu `:` là vị trí trong câu).

**Bước 5 — full-text search (mục E, tự viết).**

1. Tìm "acoustic" bằng `ILIKE '%acoustic%'` — chạy 2 lần, ghi thời gian.
2. Viết câu full-text: `where to_tsvector('simple', title) @@ plainto_tsquery('simple', 'acoustic')` — ghi thời gian.
3. Tạo index: `create index ix_events_fts on events using gin (to_tsvector('simple', title));` rồi `analyze events;` → chạy lại ý 2 hai lần, `explain` xem kế hoạch (câu đoán 4).

**Bước 6 — tiếng Việt không dấu (mục F).**

1. Người dùng gõ "am thuc": thử `ILIKE '%am thuc%'` (câu đoán 5).
2. Thử full-text có bỏ dấu cả hai phía: `where to_tsvector('simple', unaccent(title)) @@ plainto_tsquery('simple', unaccent('am thuc'))`.
3. Thử đưa vào index: `create index ix_events_fts_vi on events using gin (to_tsvector('simple', unaccent(title)));` (câu đoán 6).

Xong thì `\q`. Muốn dọn: `docker exec tickethub-db psql -U postgres -c "drop database lab34"`.

**Bước 7 — áp tiêu chí (mục G).** Trả lời câu hỏi tự kiểm tra 3 bằng bảng ở mục G.

**Đoán trước khi chạy:**
1. Bước 2: `title` đã có index B-tree. `LIKE '%ẩm thực%'` có dùng index không?
2. Bước 3: sau khi tạo GIN trên `attrs`, câu nào dùng index — `->> =`, `@>`, hay cả hai?
3. Bước 3: ghi `"ageLimit": "mười tám"` có bị từ chối không? Câu đếm `::int >= 18` ra sao? Gõ `agelimit` ra gì?
4. Bước 5: `ILIKE '%acoustic%'` và full-text có GIN, chênh nhau cỡ nào?
5. Bước 6: `ILIKE '%am thuc%'` tìm được bao nhiêu sự kiện "ẩm thực"?
6. Bước 6: tạo index GIN trên `to_tsvector('simple', unaccent(title))` được không?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. **Không** — `Parallel Seq Scan`, `Filter: (title ~~ '%ẩm thực%')`. B-tree xếp theo đầu chuỗi, "chứa ở giữa" phải đọc từng dòng. 28.572 dòng, ~20 ms (bảng nhỏ nên vẫn nhanh; bảng triệu dòng thì khác).
2. **Chỉ `@>`** — `Bitmap Index Scan on ix_events_attrs`. `attrs->>'genre' = 'rock'` vẫn `Parallel Seq Scan`: GIN mặc định (`jsonb_ops`) phục vụ các toán tử `@>`, `?`, `?|`, `?&`, không phục vụ so sánh trên giá trị đã lấy ra. Cả hai cùng ra 66.666 (hoặc 66.667 sau khi thêm dòng ở ý 5).
3. **Ghi thành công** (`INSERT 0 1`) — jsonb không kiểm cấu trúc. Câu đếm **lỗi**: `ERROR: invalid input syntax for type integer: "mười tám"` — một dòng bẩn làm hỏng cả câu query. `agelimit` → **`NULL`**, không báo lỗi (key phân biệt hoa thường).
4. `ILIKE` **~128 ms** (đọc hết 200.003 dòng); full-text **chưa** có index cũng chậm (~155 ms, phải tách từ từng dòng); **có** GIN → **~0,4 ms**, `Bitmap Index Scan on ix_events_fts` — nhanh hơn ~300 lần. Cả ba ra 3 dòng.
5. **0** — `ILIKE` chỉ không phân biệt hoa thường, không bỏ dấu. Full-text có `unaccent` hai phía → **28.572** (`to_tsvector('simple', unaccent(...))` cho `'cong' 'dem' 'nhac' 'son' 'trinh'`).
6. **Không** — `ERROR: functions in index expression must be marked IMMUTABLE`. `unaccent` phụ thuộc file từ điển nên khai báo `STABLE`; muốn index phải tự viết hàm bọc khai báo `IMMUTABLE`. Elasticsearch giải bài này bằng analyzer có `asciifolding`.

</details>

---

## 4. Bẫy thường gặp & Best Practices (Gotchas)

### A. Chọn NoSQL vì "nhanh hơn", "dễ scale" (buổi 34)

- **Vấn đề**: chọn MongoDB cho dữ liệu đơn hàng / thanh toán vì nghe nói nhanh → sau đó cần `JOIN`, transaction, ràng buộc → tự viết lại trong code app, dễ sai.
- **Best Practice**: hỏi theo bảng mục 2.G; mặc định relational, thêm hệ chuyên dụng cho **một nhu cầu cụ thể** đo được.

### B. Có index GIN mà query không dùng (buổi 34)

- **Vấn đề**: tạo GIN trên `jsonb` rồi viết `attrs->>'genre' = 'rock'` → vẫn Seq Scan (bước 3).
- **Best Practice**: viết theo toán tử index hỗ trợ (`@>`), hoặc index biểu thức riêng `create index on events ((attrs->>'genre'))`; luôn `EXPLAIN` sau khi tạo index.

### C. Dùng `jsonb` / document như cái thùng chứa mọi thứ (buổi 34)

- **Vấn đề**: dữ liệu quan trọng (giá, ngày, trạng thái) nhét vào JSON → mất kiểu, mất ràng buộc, một dòng bẩn làm hỏng cả query (bước 3), sai tên key trả `NULL` âm thầm.
- **Best Practice**: phần cố định và cần ràng buộc → cột thường; chỉ phần thật sự thay đổi theo loại mới vào `jsonb`; app kiểm dữ liệu trước khi ghi.

### D. `LIKE '%từ%'` cho ô tìm kiếm (buổi 34)

- **Vấn đề**: chạy được lúc ít dữ liệu, chậm dần theo số dòng (đọc hết bảng), không bỏ dấu, không xếp hạng mức liên quan.
- **Best Practice**: full-text search của PostgreSQL + GIN cho nhu cầu đơn giản; Elasticsearch khi cần không dấu, gợi ý, facet, quy mô lớn.

### E. Coi Elasticsearch là database chính (buổi 34)

- **Vấn đề**: ghi thẳng vào Elasticsearch làm nguồn duy nhất → không transaction, ghi xong ~1 giây mới tìm thấy, mất index là mất dữ liệu.
- **Best Practice**: dữ liệu gốc ở database có transaction, đồng bộ sang Elasticsearch (Outbox / CDC); index dựng lại được bất cứ lúc nào.

### F. psql: câu chưa kết thúc, nháy kép (buổi 34, gặp khi làm bài)

- **Vấn đề**: quên `;` → psql ghép dòng sau vào câu trước, báo `syntax error at or near "explain"` ở `LINE 2` (dấu nhắc `lab34-#`); quên đóng `'` → mọi thứ gõ sau bị nuốt vào chuỗi (dấu nhắc `lab34'#`); viết chuỗi bằng nháy kép `"%ẩm thực%"` → Postgres hiểu là **tên cột**.
- **Best Practice**: nhìn dấu nhắc — `=#` là sẵn sàng, `-#` đang chờ câu dở, `'#` đang ở trong chuỗi; `Ctrl+C` hoặc `\r` xóa câu dở. Chuỗi luôn nháy đơn, nháy kép chỉ cho tên.

---

## 5. Câu hỏi tự vấn kiểm tra (Self-Check Q&A)

**Câu hỏi 1 (buổi 34): Kể các họ NoSQL, mỗi họ giỏi việc gì, ví dụ cụ thể. "NoSQL nhanh hơn SQL" đúng không?**

- **Trả lời**:
  - **Key-value** (Redis): tra theo khóa rất nhanh — cache, session, đếm. **Document** (MongoDB): mỗi bản ghi là một JSON tự chứa, hình dạng khác nhau, đọc cả cụm một lần — catalog, hồ sơ. **Wide-column** (Cassandra): ghi khối lượng lớn rải nhiều máy, phải biết trước câu hỏi — IoT, lịch sử tin nhắn. **Graph** (Neo4j): đi theo quan hệ nhiều tầng — gợi ý bạn bè, chống gian lận. **Search engine** (Elasticsearch): inverted index, tìm theo từ, chấm điểm liên quan — ô tìm kiếm, log.
  - "NoSQL nhanh hơn" **sai nếu nói chung chung**: mỗi họ chỉ nhanh với đúng kiểu truy cập nó thiết kế cho, ra ngoài kiểu đó thì chậm hoặc không làm được (Redis không trả lời được "sự kiện ở Hà Nội tháng 12"). Phần nhanh thường đến từ việc **bỏ bớt** join, ràng buộc, transaction.
  - *Lưu ý:* MongoDB là document store, không phải công cụ "search" — search là họ riêng.

**Câu hỏi 2 (buổi 34): Vì sao `LIKE '%từ%'` không dùng được index B-tree? Inverted index giải quyết thế nào, và khi nào cần Elasticsearch thay vì full-text của PostgreSQL?**

- **Trả lời**:
  - B-tree xếp chuỗi **theo phần đầu** (như danh bạ). `'Concert%'` biết phần đầu nên *có thể* nhảy thẳng tới (Postgres với collation khác `C` cần index `text_pattern_ops` mới làm được — mục 2.E); `'%ẩm thực%'` thì chỗ khớp có thể ở bất kỳ đâu → không có điểm bắt đầu → phải quét hết (`Parallel Seq Scan`). "Quét từng dòng" là hệ quả, không phải lý do.
  - Inverted index **đảo chiều**: lưu "từ → các dòng chứa từ" (chính là `to_tsvector`). Tìm một từ = tra một mục trong danh sách đã sắp xếp: ~128 ms → ~0,4 ms ở bước 5.
  - Postgres **cũng có** inverted index (GIN), nên đó không phải lý do chọn Elasticsearch. Cần Elasticsearch khi: xử lý ngôn ngữ (bỏ dấu, gõ sai, đồng nghĩa — bước 6 Postgres vướng `IMMUTABLE`), chấm điểm liên quan BM25 có trọng số theo field, autocomplete và facet, khối lượng lớn hoặc log cần tách khỏi database chính. Cái giá: thêm một hệ thống phải vận hành và phải đồng bộ dữ liệu.

**Câu hỏi 3 (buổi 34): Áp bảng tiêu chí mục 2.G cho 3 tình huống — chọn gì, vì sao? (a) Ví điện tử lưu số dư và lịch sử giao dịch. (b) Trang thương mại điện tử có sản phẩm nhiều loại thuộc tính khác nhau (áo có size / màu, laptop có CPU / RAM). (c) Hệ thống gom log của 20 service, cần tìm theo từ khóa trong 30 ngày.**

- **Trả lời**:
  - **(a) Relational.** Lý do chính là **ACID transaction**: chuyển tiền = trừ A và cộng B phải cùng thành công hoặc cùng thất bại, hai lệnh rút đồng thời không được làm âm số dư. Sai một đồng là mất tiền thật → nhất quán trên hết.
  - **(b) PostgreSQL: cột thường + cột `jsonb`.** Phần chung (tên, giá, tồn kho, danh mục) là cột có ràng buộc và transaction khi đặt hàng; thuộc tính riêng từng loại để trong `jsonb` + GIN để lọc bằng `@>`. *Lưu ý:* `jsonb` là kiểu cột của Postgres, **không phải NoSQL**. MongoDB cũng được nhưng đơn hàng / tồn kho khó nhất quán hơn.
  - **(c) Elasticsearch.** Log chỉ ghi thêm, cần tìm theo từ khóa trong text lớn (inverted index), mất vài dòng chấp nhận được nên không cần làm nguồn gốc. Chia index theo ngày (`logs-2026.11.11`), hết 30 ngày xóa nguyên index cũ thay vì `DELETE` từng dòng (bộ ELK).

---

## 6. Các buổi trong mục

- [x] **Buổi 34:** Relational và NoSQL: tiêu chí lựa chọn. Đọc khái niệm Elasticsearch *(mục 2.A–G, 3.A, 4.A–F)*
