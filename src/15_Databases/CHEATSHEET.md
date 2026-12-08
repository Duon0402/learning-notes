# Databases: Relational, NoSQL, Search — Sổ tay tra cứu (Mục 15)

> Ôn nhanh: lý thuyết ngắn, cú pháp, ví dụ, sơ đồ. Bài học chi tiết và thực hành: [README.md](README.md).
>
> SQL trong file: **PostgreSQL 18** (container `tickethub-db`, database thử `lab34`). Ví dụ kết quả đã chạy thật trên PostgreSQL 18.

## Mục lục

- [1. Relational database](#1-relational-database)
- [2. NoSQL và các họ](#2-nosql-và-các-họ)
- [3. Nhất quán và mở rộng: ACID, BASE, CAP](#3-nhất-quán-và-mở-rộng-acid-base-cap)
- [4. Schema lúc ghi và schema lúc đọc](#4-schema-lúc-ghi-và-schema-lúc-đọc)
- [5. PostgreSQL jsonb](#5-postgresql-jsonb)
- [6. Index và EXPLAIN](#6-index-và-explain)
- [7. Tìm kiếm văn bản: LIKE và full-text search](#7-tìm-kiếm-văn-bản-like-và-full-text-search)
- [8. Elasticsearch](#8-elasticsearch)
- [9. Chọn database](#9-chọn-database)
- [10. Lab và psql](#10-lab-và-psql)
- [11. Bẫy hay gặp](#11-bẫy-hay-gặp)
- [12. Câu hỏi phỏng vấn hay gặp](#12-câu-hỏi-phỏng-vấn-hay-gặp)

---

## 1. Relational database

### 1.1 Đặc điểm

Dữ liệu là **bảng** có cột, kiểu cố định; luật (ràng buộc) nằm ở database nên đúng với mọi app ghi vào. Hỏi kiểu gì cũng được nhờ `JOIN` (ad-hoc query).

| Đặc điểm | Ý nghĩa |
|---|---|
| Bảng, cột, kiểu cố định | **Schema lúc ghi**: sai kiểu bị từ chối ngay khi `INSERT` |
| Chuẩn hóa + `JOIN` | Mỗi sự thật lưu **một chỗ**, ghép lại khi đọc |
| Ràng buộc PK, FK, UNIQUE, CHECK | Database tự giữ dữ liệu đúng |
| Transaction **ACID** | Nhiều thay đổi cùng thành công hoặc không gì cả |
| Scale | Chủ yếu **dọc** + read replica; chia ghi (sharding) khó |

Điểm yếu: đổi cấu trúc cần migration; dữ liệu mỗi dòng một hình dạng thì bảng đầy cột `NULL`; tìm văn bản, đồ thị nhiều tầng không phải sở trường.

**Ví dụ** — ràng buộc làm việc thay app:

```sql
create table ticket_types (
    id uuid primary key default uuidv7(),
    event_id uuid not null references events(id),
    name text not null,
    price numeric(12,2) not null check (price >= 0),
    unique (event_id, name)
);
```

Phổ biến: PostgreSQL, SQL Server, MySQL / MariaDB, Oracle, SQLite.

---

## 2. NoSQL và các họ

### 2.1 Năm họ chính

"NoSQL" = "Not only SQL": mỗi họ tối ưu cho **một kiểu truy cập**, đổi lại bỏ bớt thứ relational làm sẵn (join, ràng buộc, transaction nhiều bản ghi).

| Họ | Mô hình | Giỏi | Ví dụ | Dùng cho |
|---|---|---|---|---|
| **Key-value** | key → value | Đọc / ghi theo key cực nhanh, TTL | Redis, DynamoDB | Cache, session, rate limit, khóa tạm |
| **Document** | Document JSON lồng nhau, mỗi cái một hình dạng | Đọc / ghi **cả cụm**, schema linh hoạt | MongoDB, Cosmos DB | Catalog nhiều thuộc tính, CMS, hồ sơ |
| **Wide-column** | Khóa phân vùng + nhiều cột thưa | Ghi khổng lồ, rải nhiều máy | Cassandra, ScyllaDB | Log sự kiện, IoT, lịch sử tin nhắn |
| **Graph** | Đỉnh + cạnh có thuộc tính | Quan hệ nhiều tầng | Neo4j | Mạng xã hội, gợi ý, chống gian lận |
| **Search engine** | Document + **inverted index** | Tìm văn bản, xếp hạng, facet | Elasticsearch, OpenSearch | Ô tìm kiếm, tìm log (ELK) |

### 2.2 Cùng một dữ liệu, mỗi họ lưu một kiểu

```text
Key-value (Redis)      SET tickethub:event:42 "{...json...}" EX 300
                       GET tickethub:event:42

Document (MongoDB)     { _id: 42, title: "Rock night", city: "Huế",
                         ticketTypes: [ { name: "VIP", price: 500000 } ] }

Wide-column (Cassandra) PRIMARY KEY ((event_id), viewed_at)   -- mọi lượt xem của 1 sự kiện nằm cùng phân vùng

Graph (Neo4j / Cypher) MATCH (u:User)-[:FOLLOWS]->(:User)-[:BOUGHT]->(e:Event) RETURN e

Search (Elasticsearch) GET events/_search { "query": { "match": { "title": "rock" } } }
```

- "NoSQL nhanh hơn SQL" **sai nếu nói chung chung**: Redis nhanh khi đọc theo key nhưng không trả lời được "sự kiện ở Hà Nội tháng 12"; Mongo đọc một document nhanh nhưng gom từ nhiều collection thì vất vả.
- MongoDB là document store, **không phải** search engine. `jsonb` là kiểu cột của PostgreSQL, **không phải** NoSQL.

---

## 3. Nhất quán và mở rộng: ACID, BASE, CAP

### 3.1 ACID

| Chữ | Nghĩa | Ví dụ giữ vé |
|---|---|---|
| **A**tomicity | Tất cả hoặc không gì | Trừ vé + tạo đơn cùng thành công |
| **C**onsistency | Sau transaction mọi ràng buộc vẫn đúng | Không âm vé (CHECK) |
| **I**solation | Transaction song song không thấy dở dang của nhau | Hai người giữ vé không giẫm nhau |
| **D**urability | Commit xong là không mất, kể cả mất điện | Đơn đã xác nhận còn đó |

```sql
begin;
update ticket_inventory set reserved = reserved + 2 where ticket_type_id = $1 and quantity - reserved - sold >= 2;
insert into orders (id, customer_id, status) values ($2, $3, 'Pending');
commit;   -- lỗi giữa chừng → rollback, không mất vé
```

### 3.2 BASE và eventual consistency

**BASE** = *Basically Available, Soft state, Eventually consistent*: luôn trả lời được, các bản sao **cuối cùng** mới giống nhau → có khoảnh khắc đọc ra dữ liệu cũ. Ví dụ đã gặp: Redis cache + PostgreSQL (sai tối đa một TTL).

| Nghiệp vụ | Cần |
|---|---|
| Giữ vé, thanh toán, số dư | ACID, nhất quán ngay |
| Lượt xem, gợi ý, kết quả tìm kiếm, feed | Nhất quán cuối cùng là đủ |

### 3.3 CAP

Hệ **phân tán** khi mạng giữa các node bị đứt (**P**artition) phải chọn: **C** — từ chối trả lời để không sai, hoặc **A** — vẫn trả lời, có thể dữ liệu cũ. Mạng không đứt thì không phải chọn.

```mermaid
flowchart LR
    C1["Client"] --> N1["Node 1 - có bản ghi mới"]
    C2["Client"] --> N2["Node 2 - chưa nhận bản ghi mới"]
    N1 -. "mạng đứt - Partition" .- N2
    N2 --> Q{"Node 2 trả lời thế nào?"}
    Q -- "chọn C" --> E["Từ chối / lỗi - không trả dữ liệu cũ"]
    Q -- "chọn A" --> F["Trả dữ liệu cũ - nhất quán sau"]
```

| Hướng | Ví dụ |
|---|---|
| CP | Ngân hàng, giữ vé, cluster có quorum (MongoDB ghi `majority`) |
| AP | Cassandra, DynamoDB mặc định, DNS, giỏ hàng |

### 3.4 Scale dọc, scale ngang, replication, sharding

| Khái niệm | Nghĩa |
|---|---|
| Scale dọc (vertical) | Máy to hơn: CPU, RAM, ổ nhanh — đơn giản, có giới hạn |
| Scale ngang (horizontal) | Thêm máy |
| Replication | Chép dữ liệu sang bản sao → đọc nhiều máy, chịu lỗi; ghi vẫn một primary |
| Sharding / partitioning | Chia dữ liệu theo khóa ra nhiều máy → chia được **ghi**; query chéo shard khó |

```mermaid
flowchart LR
    App["App"] -- "ghi" --> P[("Primary")]
    App -- "đọc" --> R1[("Read replica 1")]
    App -- "đọc" --> R2[("Read replica 2")]
    P -- "replication - có độ trễ" --> R1
    P -- "replication - có độ trễ" --> R2
```

Đọc từ replica ngay sau khi ghi có thể ra dữ liệu cũ (replication lag) — chính là nhất quán cuối cùng.

---

## 4. Schema lúc ghi và schema lúc đọc

| | Schema-on-write (relational) | Schema-on-read (document, `jsonb`) |
|---|---|---|
| Kiểm cấu trúc | Lúc `INSERT` — sai bị từ chối | Không kiểm — ghi gì cũng nhận |
| Lỗi lộ ra | Ngay khi ghi | Khi **đọc / query** (ép kiểu lỗi, field `NULL`) |
| Đổi cấu trúc | Migration | Không cần, nhưng code đọc phải chịu mọi phiên bản cũ |
| Ai giữ cấu trúc | Database | **Code app** |

**Ví dụ** — 3 hình dạng trong cùng cột `attrs jsonb`:

| id | title | attrs |
|---|---|---|
| 1 | Rock night | `{"genre":"rock","ageLimit":18}` |
| 2 | Tech talk | `{"speakers":["An","Bình"],"online":true}` |
| 3 | Food fest | `{"foodStalls":12}` |

```sql
insert into events (title, city, attrs) values ('Rock đêm khuya', 'Hà Nội', '{"genre":"rock","ageLimit":"mười tám"}');
-- INSERT 0 1  (jsonb chỉ kiểm JSON hợp lệ)
select count(*) from events where (attrs->>'ageLimit')::int >= 18;
-- ERROR: invalid input syntax for type integer: "mười tám"   ← một dòng bẩn hỏng cả câu
select attrs->>'agelimit' from events where title = 'Rock đêm khuya';
-- NULL   ← sai hoa / thường tên key, không báo lỗi
```

Điểm giữa của PostgreSQL: **cột thường** cho phần cố định (tiêu đề, ngày, giá — cần ràng buộc, `JOIN`) + **`jsonb`** cho phần thay đổi theo loại. Muốn giữ chút cấu trúc trong `jsonb` thì thêm `CHECK`:

```sql
alter table events add constraint ck_age
    check (not attrs ? 'ageLimit' or jsonb_typeof(attrs->'ageLimit') = 'number');
-- insert '{"ageLimit":"mười tám"}' → ERROR: violates check constraint "ck_age"
```

---

## 5. PostgreSQL jsonb

### 5.1 `json` và `jsonb`

| | `json` | `jsonb` |
|---|---|---|
| Lưu | Nguyên văn chuỗi | Dạng nhị phân đã phân tích |
| Giữ khoảng trắng, thứ tự key, key trùng | Có | Không (key trùng giữ cái cuối) |
| Index GIN, toán tử `@>` `?` | Không | **Có** |
| Dùng khi | Hầu như không | **Mặc định** |

### 5.2 Toán tử đọc

Dữ liệu mẫu: `attrs = {"genre":"rock","ageLimit":18,"tags":["live","outdoor"]}`, dòng 3 có `{"sponsor":{"name":"ABC","tier":"gold"}}`.

| Toán tử | Ví dụ | Kết quả |
|---|---|---|
| `->` key, trả `jsonb` | `attrs->'genre'` | `"rock"` (có nháy) |
| `->>` key, trả `text` | `attrs->>'genre'` | `rock` |
| `->` / `->>` chỉ số mảng | `attrs->'speakers'->>0` | `An` |
| `#>` / `#>>` đường dẫn | `attrs#>>'{sponsor,tier}'` | `gold` |
| `@>` chứa | `attrs @> '{"tags":["live"]}'` | `true` |
| `?` có key | `attrs ? 'genre'` | `true` |
| `?\|` có **bất kỳ** key | `attrs ?\| array['genre','online']` | `true` |
| `?&` có **tất cả** key | `attrs ?& array['genre','ageLimit']` | `true` |
| `@?` JSON path | `attrs @? '$.ageLimit ? (@ >= 18)'` | `true` |

```sql
select title from events where attrs @> '{"genre":"rock"}';
select title from events where (attrs->>'ageLimit')::int >= 18;     -- ép kiểu sau ->>
select title, attrs->'sponsor'->>'name' as sponsor from events where attrs ? 'sponsor';
```

### 5.3 Sửa jsonb

| Thao tác | Cú pháp | Kết quả với `{"genre":"rock","ageLimit":18,"tags":[...]}` |
|---|---|---|
| Gộp / ghi đè key | `attrs \|\| '{"ageLimit":16}'` | `ageLimit` thành 16 |
| Xóa key | `attrs - 'tags'` | Mất `tags` |
| Đặt giá trị lồng | `jsonb_set(attrs, '{sponsor,tier}', '"silver"')` | `tier` thành `silver` |
| Tạo object | `jsonb_build_object('a', 1, 'b', array[1,2])` | `{"a": 1, "b": [1, 2]}` |

```sql
update events set attrs = jsonb_set(attrs, '{ageLimit}', '21') where id = 1 returning attrs;
-- {"tags": ["live", "outdoor"], "genre": "rock", "ageLimit": 21}
```

### 5.4 Bung jsonb thành dòng

```sql
select jsonb_array_elements_text(attrs->'speakers') from events where id = 2;   -- An | Bình (2 dòng)
select key, value from events, jsonb_each(attrs) where id = 3;                  -- mỗi key một dòng
select jsonb_typeof(attrs->'ageLimit') from events where id = 1;                -- number
select jsonb_path_query(attrs, '$.tags[*]') from events where id = 1;           -- "live" | "outdoor"
```

### 5.5 Index cho jsonb

| Index | Cú pháp | Phục vụ |
|---|---|---|
| GIN `jsonb_ops` (mặc định) | `create index ix_events_attrs on events using gin (attrs);` | `@>`, `?`, `?\|`, `?&`, `@?` |
| GIN `jsonb_path_ops` | `create index ... using gin (attrs jsonb_path_ops);` | `@>`, `@?` — nhỏ và nhanh hơn, **không** có `?` |
| B-tree biểu thức | `create index ix_events_genre on events ((attrs->>'genre'));` | `attrs->>'genre' = 'rock'`, sort, range |

**Ví dụ** (200.003 dòng, sau `analyze`):

```sql
explain select count(*) from events where attrs @> '{"genre":"rock"}';   -- Bitmap Index Scan on ix_events_attrs
explain select count(*) from events where attrs->>'genre' = 'rock';      -- Parallel Seq Scan (GIN không giúp)
```

Index phải khớp **đúng toán tử / biểu thức** trong `WHERE` — luôn `EXPLAIN` sau khi tạo.

EF Core + Npgsql: cột `jsonb` ánh xạ được bằng owned entity `.ToJson()` hoặc kiểu `JsonDocument` / `string` với `HasColumnType("jsonb")`.

---

## 6. Index và EXPLAIN

### 6.1 Các loại index trong PostgreSQL

| Loại | Cấu trúc | Dùng cho |
|---|---|---|
| **B-tree** (mặc định) | Cây có thứ tự | `=`, `<`, `>`, `BETWEEN`, `ORDER BY`, tiền tố |
| **GIN** | Inverted index: giá trị con → danh sách dòng | `jsonb`, mảng, full-text (`tsvector`), `pg_trgm` |
| GiST | Cây tổng quát | Hình học, khoảng (range), khoảng cách |
| BRIN | Tóm tắt theo khối | Bảng rất lớn, dữ liệu tăng dần theo thời gian (log) |
| Hash | Băm | Chỉ `=` (ít dùng) |

```sql
create index ix_events_city on events (city);                                  -- B-tree
create index ix_events_city_starts on events (city, starts_at);                -- composite: cột trái dùng được một mình
create index ix_events_open on events (starts_at) where status = 'Published';  -- partial
create unique index ux_types on ticket_types (event_id, lower(name));          -- unique + biểu thức
```

### 6.2 B-tree và `LIKE`

B-tree xếp chuỗi **theo phần đầu** như danh bạ → `'%ẩm thực%'` không có điểm bắt đầu → đọc từng dòng.

| Câu | B-tree thường (collation `en_US.utf8`) | B-tree `text_pattern_ops` | GIN `pg_trgm` |
|---|---|---|---|
| `title = 'Rock night'` | Dùng | Dùng | — |
| `title like 'Rock%'` | **Không** (collation không phải `C`) | Dùng | Dùng |
| `title like '%ock ni%'` | Không | Không | Dùng |
| `title ilike '%ock ni%'` | Không | Không | Dùng |

```sql
create index ix_title_prefix on events (title text_pattern_ops);              -- cho LIKE 'abc%'
create extension if not exists pg_trgm;
create index ix_title_trgm on events using gin (title gin_trgm_ops);         -- cho LIKE / ILIKE '%abc%'
select similarity('acoustic', 'acustic');                                     -- 0.545..., gần đúng chính tả
```

### 6.3 Đọc EXPLAIN

`EXPLAIN` = kế hoạch dự kiến; `EXPLAIN ANALYZE` = **chạy thật** và in thời gian / số dòng thật (cẩn thận với `UPDATE` / `DELETE` — nó chạy thật).

```sql
explain analyze select * from ev where search @@ plainto_tsquery('simple', 'rock');
```

```text
Bitmap Heap Scan on ev  (cost=8.52..12.54 rows=1 width=132) (actual time=0.078..0.079 rows=1.00 loops=1)
  Recheck Cond: (search @@ '''rock'''::tsquery)
  ->  Bitmap Index Scan on ix_ev_search  (cost=0.00..8.52 rows=1 width=0) (actual time=0.070..0.070 rows=1.00 loops=1)
        Index Cond: (search @@ '''rock'''::tsquery)
Planning Time: 0.057 ms
Execution Time: 0.112 ms
```

| Thấy | Nghĩa |
|---|---|
| `Seq Scan` / `Parallel Seq Scan` | Đọc cả bảng |
| `Index Scan` | Đi theo index rồi đọc dòng |
| `Index Only Scan` | Chỉ đọc index (đủ cột) — nhanh nhất |
| `Bitmap Index Scan` + `Bitmap Heap Scan` | Gom danh sách dòng từ index rồi đọc theo khối (GIN hay ra dạng này) |
| `Filter:` | Điều kiện áp **từng dòng** sau khi đọc (`~~` = `LIKE`, `~~*` = `ILIKE`) |
| `Index Cond:` | Điều kiện được index xử lý |
| `cost=a..b` | Chi phí ước tính (khởi động..tổng), đơn vị tương đối |
| `rows=` ước tính vs `actual rows=` | Chênh lệch lớn → thống kê cũ → `analyze` |

Bảng nhỏ thì planner **chủ động** chọn Seq Scan (rẻ hơn) — thử nghiệm có thể `set enable_seqscan = off;` trong phiên.

```mermaid
flowchart LR
    Q["Câu SQL"] --> P["Planner: ước tính chi phí từ thống kê"]
    P --> A["Seq Scan"]
    P --> B["Index Scan"]
    P --> C["Bitmap Scan"]
    A --> X["Chọn plan rẻ nhất"]
    B --> X
    C --> X
    X --> E["Executor chạy"]
```

---

## 7. Tìm kiếm văn bản: LIKE và full-text search

### 7.1 Inverted index

Tách văn bản thành **từ** (token), lưu *từ → danh sách dòng chứa nó*. Tìm một từ = tra một mục, không đọc cả bảng. PostgreSQL: **GIN**. Elasticsearch: Lucene.

```mermaid
flowchart LR
    D1["id 200001: Đêm nhạc acoustic Trịnh Công Sơn"] --> T["Tách từ - chữ thường"]
    D2["id 200003: Workshop guitar acoustic"] --> T
    T --> I1["acoustic → 200001, 200002, 200003"]
    T --> I2["guitar → 200003"]
    T --> I3["nhạc → 200001, ..."]
    Q["Tìm: acoustic"] --> I1
```

| | `LIKE '%từ%'` / `ILIKE` | Full-text search |
|---|---|---|
| Cơ chế | So chuỗi từng dòng | Inverted index theo **từ** |
| Tốc độ (200.003 dòng) | ~128 ms | ~0,4 ms với GIN (chưa index: ~155 ms, còn chậm hơn) |
| Bỏ dấu | Không | Có với `unaccent` |
| Xếp hạng liên quan | Không | `ts_rank` |
| Tìm cụm, phủ định | Không | `<->`, `!` |
| Tìm "giữa từ" (`ock ni`) | Có | Không (theo từ nguyên vẹn hoặc tiền tố) |

### 7.2 `tsvector` và `tsquery`

`to_tsvector(config, text)` tách văn bản thành từ + vị trí; `tsquery` là câu tìm; `@@` là "khớp". Config `simple` = chỉ tách + chữ thường (hợp tiếng Việt); `english` còn đưa về gốc từ (stemming) và bỏ stop word.

```sql
select to_tsvector('simple', 'Đêm nhạc Acoustic Trịnh Công Sơn');
-- 'acoustic':3 'công':5 'nhạc':2 'sơn':6 'trịnh':4 'đêm':1
select to_tsvector('english', 'The runners were running quickly');
-- 'quick':5 'run':4 'runner':2
```

| Hàm tạo tsquery | Input | Kết quả |
|---|---|---|
| `to_tsquery` | `'acoustic & (guitar \| piano) & !rock'` | `'acoustic' & ( 'guitar' \| 'piano' ) & !'rock'` |
| `plainto_tsquery` | `'đêm nhạc'` | `'đêm' & 'nhạc'` |
| `phraseto_tsquery` | `'đêm nhạc'` | `'đêm' <-> 'nhạc'` (đứng liền nhau) |
| `websearch_to_tsquery` | `'"đêm nhạc" acoustic -rock or jazz'` | `'đêm' <-> 'nhạc' & 'acoustic' & !'rock' \| 'jazz'` |
| Tiền tố | `to_tsquery('simple', 'acous:*')` | Khớp `acoustic` (autocomplete đơn giản) |

Input từ người dùng → dùng `plainto_tsquery` / `websearch_to_tsquery` (không lỗi cú pháp); `to_tsquery` cần chuỗi đúng cú pháp.

### 7.3 Query, xếp hạng, highlight

```sql
select title, ts_rank(to_tsvector('simple', title), q) as rank
from events, plainto_tsquery('simple', 'acoustic') q
where to_tsvector('simple', title) @@ q
order by rank desc
limit 20;

select ts_headline('simple', 'Workshop guitar acoustic cuối tuần', plainto_tsquery('simple', 'acoustic'));
-- Workshop guitar <b>acoustic</b> cuối tuần
```

Trọng số theo field (tiêu đề quan trọng hơn thành phố): `setweight(to_tsvector('simple', title), 'A') || setweight(to_tsvector('simple', city), 'B')` → `'hà':3B 'night':2A 'nội':4B 'rock':1A`.

### 7.4 Index full-text

Cách 1 — index trên **đúng biểu thức** dùng trong `WHERE`:

```sql
create index ix_events_fts on events using gin (to_tsvector('simple', title));
analyze events;
select count(*) from events where to_tsvector('simple', title) @@ plainto_tsquery('simple', 'acoustic');
-- Bitmap Index Scan on ix_events_fts, ~0,4 ms
```

Cách 2 — cột `tsvector` sinh tự động (gộp nhiều cột, query gọn):

```sql
alter table events add column search tsvector
    generated always as (to_tsvector('simple', title || ' ' || city)) stored;
create index ix_events_search on events using gin (search);
select title from events where search @@ plainto_tsquery('simple', 'acoustic');
```

### 7.5 Tiếng Việt không dấu

`ILIKE` chỉ bỏ phân biệt hoa thường, **không** bỏ dấu: `ilike '%am thuc%'` → 0 dòng. Dùng `unaccent` cả hai phía:

```sql
create extension if not exists unaccent;
select count(*) from events
where to_tsvector('simple', unaccent(title)) @@ plainto_tsquery('simple', unaccent('am thuc'));   -- 28.572

create index ix_events_fts_vi on events using gin (to_tsvector('simple', unaccent(title)));
-- ERROR: functions in index expression must be marked IMMUTABLE
```

`unaccent` là `STABLE` (phụ thuộc file từ điển) → muốn index phải tự viết hàm bọc `IMMUTABLE`:

```sql
create function immutable_unaccent(text) returns text
language sql immutable parallel safe strict
as $$ select public.unaccent('public.unaccent'::regdictionary, $1) $$;

alter table events add column search_vi tsvector
    generated always as (to_tsvector('simple', immutable_unaccent(title || ' ' || city))) stored;
create index ix_events_search_vi on events using gin (search_vi);
select title from events where search_vi @@ plainto_tsquery('simple', immutable_unaccent('ha noi'));
```

Elasticsearch giải bài này bằng analyzer có `asciifolding`.

---

## 8. Elasticsearch

### 8.1 Khái niệm

Search engine phân tán xây trên Lucene; lõi là inverted index, giao tiếp bằng REST + JSON.

| Elasticsearch | Gần giống trong SQL | Ghi chú |
|---|---|---|
| **Index** | Bảng | Khác nghĩa "index" của SQL |
| **Document** | Dòng | JSON, có `_id` |
| **Field** | Cột | |
| **Mapping** | Schema | Kiểu từng field |
| **Shard / replica** | Partition / bản sao | Scale ngang, chịu lỗi |
| **Query DSL** | `WHERE` | JSON |

| Kiểu field | Xử lý | Dùng cho |
|---|---|---|
| `text` | Qua analyzer, tách từ | Tìm toàn văn (`match`) |
| `keyword` | Giữ nguyên chuỗi | Lọc chính xác, sort, **facet / aggregation** |
| `integer`, `date`, `boolean`… | Như kiểu dữ liệu | Range, sort |

- **Analyzer** = tokenizer + bộ lọc (chữ thường, `asciifolding` bỏ dấu, đồng nghĩa), chạy **lúc ghi và lúc tìm**.
- **Relevance score** (BM25): từ hiếm, xuất hiện nhiều trong tài liệu ngắn → điểm cao.
- **Near real-time**: ghi xong khoảng **1 giây** (refresh interval) mới tìm thấy.

### 8.2 Mapping và query mẫu

```http
PUT /events
{
  "settings": { "analysis": { "analyzer": {
    "vi_folding": { "tokenizer": "standard", "filter": ["lowercase", "asciifolding"] } } } },
  "mappings": { "properties": {
    "title":    { "type": "text", "analyzer": "vi_folding" },
    "city":     { "type": "keyword" },
    "startsAt": { "type": "date" },
    "minPrice": { "type": "scaled_float", "scaling_factor": 100 } } }
}
```

```http
GET /events/_search
{
  "query": { "bool": {
    "must":   [ { "match": { "title": "am thuc" } } ],
    "filter": [ { "term": { "city": "Hà Nội" } },
                { "range": { "startsAt": { "gte": "2026-12-01" } } } ] } },
  "aggs": { "by_city": { "terms": { "field": "city" } } }
}
```

| Query | Nghĩa |
|---|---|
| `match` | Tìm toàn văn trên field `text` (qua analyzer, có điểm) |
| `term` | Khớp chính xác trên `keyword` (không phân tích) |
| `range` | Khoảng số / ngày |
| `bool` `must` / `should` / `must_not` / `filter` | Kết hợp; `filter` không tính điểm, được cache |
| `aggs` `terms` | Facet: "Hà Nội (12), Huế (3)" |

### 8.3 Khi nào cần Elasticsearch thay vì full-text của PostgreSQL

PostgreSQL **cũng có** inverted index (GIN), nên đó không phải lý do. Cần ES khi:

- Xử lý ngôn ngữ: bỏ dấu, gõ sai (fuzzy), đồng nghĩa, autocomplete.
- Xếp hạng BM25 tinh chỉnh theo field, facet nhiều chiều kèm đếm.
- Khối lượng lớn / log nhiều service, cần scale ngang, tách tải khỏi DB chính.

Cái giá: thêm một hệ phải vận hành và **phải đồng bộ dữ liệu**.

### 8.4 Không phải nguồn dữ liệu gốc

ES không có transaction nhiều document, nhất quán cuối cùng. Dữ liệu gốc ở PostgreSQL → đồng bộ sang ES; mất index thì dựng lại.

```mermaid
flowchart LR
    API["API ghi"] --> PG[("PostgreSQL - nguồn gốc")]
    PG -- "Outbox: event ghi cùng transaction" --> W["Worker / consumer"]
    PG -- "hoặc CDC: đọc WAL" --> W
    W -- "index document" --> ES[("Elasticsearch")]
    U["Ô tìm kiếm"] --> ES
    U -- "chi tiết, đặt vé" --> PG
```

Log (ELK = Elasticsearch + Logstash + Kibana): chia index theo ngày `logs-2026.11.11`, hết hạn **xóa nguyên index** thay vì `DELETE` từng dòng.

---

## 9. Chọn database

### 9.1 Bộ câu hỏi

| # | Câu hỏi | Nghiêng relational | Nghiêng NoSQL / chuyên dụng |
|---|---|---|---|
| 1 | Dữ liệu có quan hệ chặt, cần `JOIN`, hỏi ad-hoc? | Có | Ít quan hệ, đọc cả cụm → document |
| 2 | Cần transaction / nhất quán ngay (tiền, tồn kho)? | Có | Chịu trễ vài giây → BASE |
| 3 | Cấu trúc cố định hay mỗi bản ghi một kiểu? | Cố định | Thay đổi liên tục → document / `jsonb` |
| 4 | Kiểu truy cập chính? | Đa dạng, chưa biết trước | key → key-value · văn bản → search · nhiều tầng → graph · ghi theo thời gian → wide-column |
| 5 | Quy mô ghi vượt một máy? | Một máy + read replica đủ | Chia ghi nhiều máy từ đầu |
| 6 | Đội vận hành được không? Backup, giám sát, chi phí? | PostgreSQL / SQL Server quen | Thêm hệ = thêm việc vận hành |

```mermaid
flowchart TD
    S["Nhu cầu dữ liệu mới"] --> A{"Cần ACID, quan hệ, JOIN?"}
    A -- "có" --> R["Relational - PostgreSQL"]
    A -- "không" --> B{"Kiểu truy cập chính?"}
    B -- "theo key, TTL" --> KV["Key-value - Redis"]
    B -- "đọc cả cụm, hình dạng thay đổi" --> J{"Đã có PostgreSQL?"}
    J -- "có" --> JB["Cột jsonb + GIN"]
    J -- "không" --> DOC["Document - MongoDB"]
    B -- "tìm văn bản, facet" --> SE["Search - Elasticsearch, đồng bộ từ DB gốc"]
    B -- "quan hệ nhiều tầng" --> G["Graph - Neo4j"]
    B -- "ghi khổng lồ theo thời gian" --> WC["Wide-column - Cassandra"]
```

### 9.2 Polyglot persistence

Mặc định **bắt đầu bằng relational**, thêm hệ chuyên dụng khi có **một nhu cầu cụ thể đo được** mà relational làm kém — mỗi việc một kho phù hợp.

| TicketHub | Chọn | Vì sao |
|---|---|---|
| Sự kiện, đơn, vé còn, thanh toán | PostgreSQL | Quan hệ, ràng buộc, ACID (`xmin` chống bán quá) |
| Cache chi tiết / danh sách | Redis | Đọc theo key, TTL, chung giữa các instance |
| Thuộc tính riêng từng loại sự kiện | Cột `jsonb` + GIN | Linh hoạt, không thêm hệ mới |
| Ô tìm kiếm (sau này) | Elasticsearch, đồng bộ từ PostgreSQL | Không dấu, gợi ý, facet |
| Log tập trung | Seq / ELK | Tìm theo property, giữ theo ngày |

Ba tình huống mẫu (README câu 3): ví điện tử → **relational** (ACID); sản phẩm nhiều thuộc tính → **PostgreSQL cột thường + `jsonb`**; log 20 service tìm theo từ khóa 30 ngày → **Elasticsearch**.

---

## 10. Lab và psql

Chạy ở `D:\MyData\MyProjects\learning-notes`, một dòng một lệnh:

```powershell
docker exec tickethub-db psql -U postgres -c "create database lab34"
docker cp src/15_Databases/lab34/setup.sql tickethub-db:/tmp/setup.sql
docker exec tickethub-db psql -U postgres -d lab34 -f /tmp/setup.sql
docker exec -it tickethub-db psql -U postgres -d lab34
docker exec tickethub-db psql -U postgres -c "drop database lab34"
```

Bảng `events(id serial, title text, city text, attrs jsonb)`, 200.003 dòng, B-tree `ix_events_title`, extension `unaccent`.

| Lệnh psql | Làm gì |
|---|---|
| `\timing on` | In thời gian mỗi câu |
| `\d events` | Cấu trúc bảng + index |
| `\di` / `\dt` / `\dx` | Danh sách index / bảng / extension |
| `\x` | Bật / tắt hiển thị dọc (dòng dài) |
| `\r` hoặc `Ctrl+C` | Xóa câu đang gõ dở |
| `\q` | Thoát |

| Dấu nhắc | Nghĩa |
|---|---|
| `lab34=#` | Sẵn sàng |
| `lab34-#` | Câu dở, chưa có `;` |
| `lab34'#` | Đang trong chuỗi, chưa đóng `'` |

Chuỗi luôn **nháy đơn** `'...'`; nháy kép `"..."` = tên cột / bảng.

---

## 11. Bẫy hay gặp

- **Chọn NoSQL vì "nhanh hơn"** — sau phải tự viết lại join / transaction trong app → hỏi theo bảng tiêu chí, mặc định relational ([README 4.A](README.md))
- **Có GIN mà không dùng** — `attrs->>'genre' = 'rock'` vẫn Seq Scan → viết `@>` hoặc index biểu thức `((attrs->>'genre'))`, luôn `EXPLAIN` ([README 4.B](README.md))
- **`jsonb` làm thùng chứa mọi thứ** — mất kiểu, một dòng bẩn hỏng cả query, sai key → `NULL` → phần cố định để cột thường, thêm `CHECK` ([README 4.C](README.md))
- **`LIKE '%từ%'` cho ô tìm kiếm** — đọc hết bảng, không bỏ dấu, không xếp hạng → full-text + GIN hoặc Elasticsearch ([README 4.D](README.md))
- **Elasticsearch làm DB chính** — không transaction, mất index là mất dữ liệu → nguồn gốc ở DB, đồng bộ Outbox / CDC ([README 4.E](README.md))
- **psql quên `;` / quên đóng `'` / chuỗi nháy kép** — `syntax error at or near ...`, câu bị nuốt, Postgres hiểu là tên cột → nhìn dấu nhắc, chuỗi luôn nháy đơn ([README 4.F](README.md))
- **`unaccent` trong index** — `must be marked IMMUTABLE` → hàm bọc `IMMUTABLE` hoặc Elasticsearch ([README 3.A bước 6](README.md))
- **Full-text không index** — còn chậm hơn `ILIKE` → GIN trên **đúng biểu thức** `to_tsvector('simple', title)` ([README 3.A bước 5](README.md))
- **Tin `LIKE 'abc%'` luôn dùng B-tree** — với collation `en_US.utf8` B-tree thường không phục vụ `LIKE` → `text_pattern_ops` hoặc `pg_trgm`
- **`to_tsquery` với input người dùng** — gõ `rock &` là lỗi cú pháp → `plainto_tsquery` / `websearch_to_tsquery`
- **`EXPLAIN ANALYZE` câu `UPDATE` / `DELETE`** — chạy thật, đổi dữ liệu → bọc trong `begin; ... rollback;`
- **Quên `analyze` sau khi nạp nhiều dữ liệu / tạo index** — planner ước tính sai, chọn plan tệ → `analyze <bảng>;`
- **Đọc từ read replica ngay sau khi ghi** — thấy dữ liệu cũ (replication lag) → đọc lại từ primary cho thao tác cần nhất quán

---

## 12. Câu hỏi phỏng vấn hay gặp

**Câu 1: SQL và NoSQL khác nhau thế nào?**
- Relational: bảng, schema cố định lúc ghi, `JOIN`, ràng buộc PK / FK / CHECK, transaction ACID; scale chủ yếu dọc + read replica.
- NoSQL: nhiều họ (key-value, document, wide-column, graph, search), mỗi họ tối ưu cho một kiểu truy cập, bỏ bớt join / ràng buộc / transaction nhiều bản ghi, thường dễ scale ngang hơn.
- "NoSQL nhanh hơn" sai nếu nói chung chung: Redis nhanh theo key nhưng không lọc được theo điều kiện bất kỳ. → xem [mục 2](#2-nosql-và-các-họ)

**Câu 2: ACID là gì? Cho ví dụ.**
Atomicity (tất cả hoặc không gì), Consistency (ràng buộc vẫn đúng sau transaction), Isolation (transaction song song không thấy dở dang của nhau), Durability (commit xong không mất). Ví dụ giữ vé: trừ vé + tạo đơn trong một transaction, lỗi giữa chừng thì rollback, không mất vé. → xem [mục 3.1](#31-acid)

**Câu 3: Định lý CAP nói gì? Hay bị hiểu sai ở đâu?**
Hệ phân tán khi mạng giữa các node bị đứt (Partition) phải chọn: C — từ chối trả lời để không sai, hoặc A — vẫn trả lời, có thể dữ liệu cũ. Hiểu sai hay gặp: "chọn 2 trong 3 mọi lúc". Thật ra P không tránh được; mạng không đứt thì không phải chọn. Ví dụ CP: giữ vé, ngân hàng. AP: Cassandra, DNS, giỏ hàng. → xem [mục 3.3](#33-cap)

**Câu 4: BASE / eventual consistency là gì? Nghiệp vụ nào chấp nhận được?**
Luôn trả lời được, các bản sao cuối cùng mới giống nhau → có lúc đọc ra dữ liệu cũ. Chấp nhận được cho lượt xem, feed, gợi ý, kết quả tìm kiếm. Không chấp nhận cho tiền, tồn kho, giữ vé. Ví dụ đã gặp: Redis cache + PostgreSQL, sai tối đa một TTL. → xem [mục 3.2](#32-base-và-eventual-consistency)

**Câu 5: Replication và sharding khác nhau thế nào?**
- Replication: chép dữ liệu sang bản sao → chia tải đọc, chịu lỗi; ghi vẫn ở một primary. Có replication lag.
- Sharding: chia dữ liệu theo khóa ra nhiều máy → chia được tải ghi; query chéo shard khó. → xem [mục 3.4](#34-scale-dọc-scale-ngang-replication-sharding)

**Câu 6: Vừa ghi xong, đọc lại thì thấy dữ liệu cũ. Nguyên nhân và cách xử lý?**
Thường do đọc từ read replica khi replication chưa kịp chép (replication lag). Cách xử lý: thao tác cần nhất quán (đọc ngay sau ghi, thanh toán) thì đọc từ primary; còn lại chấp nhận nhất quán cuối cùng. → xem [mục 3.4](#34-scale-dọc-scale-ngang-replication-sharding)

**Câu 7: Index là gì? Có những loại nào trong PostgreSQL? Index có nhược điểm gì?**
Cấu trúc phụ giúp tìm dòng không phải đọc cả bảng. B-tree (mặc định: `=`, range, `ORDER BY`), GIN (inverted index: `jsonb`, mảng, full-text, `pg_trgm`), GiST, BRIN (bảng rất lớn tăng dần theo thời gian), Hash. Nhược điểm: tốn chỗ, làm chậm `INSERT` / `UPDATE` vì phải cập nhật index. → xem [mục 6.1](#61-các-loại-index-trong-postgresql)

**Câu 8: Composite index `(city, starts_at)` có dùng được cho `WHERE starts_at > ...` không?**
Thường không hiệu quả: composite index dùng được theo cột **bên trái** trước. `WHERE city = ...` hoặc `WHERE city = ... AND starts_at > ...` dùng tốt; lọc riêng `starts_at` thì cần index khác. Luôn kiểm bằng `EXPLAIN`. → xem [mục 6.1](#61-các-loại-index-trong-postgresql)

**Câu 9: Vì sao `WHERE title LIKE '%rock%'` không dùng index?**
B-tree xếp chuỗi theo phần đầu, `'%...'` không có điểm bắt đầu → Seq Scan. Thêm bẫy: với collation `en_US.utf8`, B-tree thường còn không phục vụ cả `LIKE 'abc%'` → cần `text_pattern_ops`. Tìm giữa chuỗi → GIN `pg_trgm`; tìm theo từ → full-text search. → xem [mục 6.2](#62-b-tree-và-like)

**Câu 10: Query chậm, bạn điều tra thế nào?**
- Chạy `EXPLAIN ANALYZE`: xem `Seq Scan` hay `Index Scan`, `Filter:` hay `Index Cond:`.
- So `rows=` ước tính với `actual rows=`: chênh lớn → thống kê cũ → `analyze <bảng>`.
- Index có mà không dùng → kiểm index có khớp đúng toán tử / biểu thức trong `WHERE`.
- Lưu ý: bảng nhỏ thì planner chủ động chọn Seq Scan; `EXPLAIN ANALYZE` câu `UPDATE` / `DELETE` chạy thật → bọc `begin; ... rollback;`. → xem [mục 6.3](#63-đọc-explain)

**Câu 11: Đã tạo GIN trên cột `jsonb` mà `attrs->>'genre' = 'rock'` vẫn Seq Scan. Vì sao?**
GIN `jsonb_ops` chỉ phục vụ toán tử `@>`, `?`, `?|`, `?&`, `@?`. Sửa: viết `attrs @> '{"genre":"rock"}'`, hoặc tạo B-tree trên biểu thức `((attrs->>'genre'))`. → xem [mục 5.5](#55-index-cho-jsonb)

**Câu 12: `json` và `jsonb` khác nhau? Khi nào dùng cột `jsonb` thay vì thêm MongoDB?**
`json` lưu nguyên văn; `jsonb` lưu nhị phân đã phân tích, có GIN và toán tử `@>` `?` → mặc định dùng `jsonb`. Khi đã có PostgreSQL và chỉ một phần dữ liệu đổi hình dạng theo loại → cột thường cho phần cố định + `jsonb` cho phần thay đổi, không thêm hệ mới. Trong TicketHub: thuộc tính riêng từng loại sự kiện để ở `jsonb` + GIN. → xem [mục 5.1](#51-json-và-jsonb)

**Câu 13: Schema-on-write và schema-on-read khác nhau thế nào? Rủi ro của schema-on-read?**
Schema-on-write: database kiểm cấu trúc lúc `INSERT`, sai bị từ chối ngay. Schema-on-read: ghi gì cũng nhận, lỗi lộ ra lúc đọc (ép kiểu lỗi, sai tên key → `NULL` không báo lỗi), code app phải chịu mọi phiên bản cũ. Giảm rủi ro: thêm `CHECK` trên `jsonb`. → xem [mục 4](#4-schema-lúc-ghi-và-schema-lúc-đọc)

**Câu 14: Full-text search trong PostgreSQL hơn `LIKE` ở đâu? Khi nào cần Elasticsearch?**
Full-text dùng inverted index (GIN) theo từ: nhanh (lab 200.003 dòng: ~0,4 ms so với ~128 ms của `ILIKE`), có xếp hạng `ts_rank`, tìm cụm, phủ định; bỏ dấu với `unaccent`. Cần Elasticsearch khi cần fuzzy, đồng nghĩa, autocomplete, BM25 tinh chỉnh, facet nhiều chiều, khối lượng lớn cần scale ngang. Cái giá: thêm hệ vận hành và phải đồng bộ dữ liệu. → xem [mục 8.3](#83-khi-nào-cần-elasticsearch-thay-vì-full-text-của-postgresql)

**Câu 15: Có nên dùng Elasticsearch làm database chính? Đồng bộ dữ liệu sang ES thế nào?**
Không: ES không có transaction nhiều document, nhất quán cuối cùng (near real-time ~1 giây). Nguồn gốc ở PostgreSQL, đồng bộ sang ES qua Outbox (event ghi cùng transaction) hoặc CDC (đọc WAL); mất index thì dựng lại. → xem [mục 8.4](#84-không-phải-nguồn-dữ-liệu-gốc)
