# Databases: Relational, NoSQL, Search — Sổ tay tra cứu (Mục 15)

> **Dùng khi:** cần chọn database cho một nhu cầu, nhớ lại ACID / isolation / CAP, tra cú pháp `jsonb`, index, `EXPLAIN`, full-text search của PostgreSQL, khái niệm Elasticsearch, ôn phỏng vấn.
> **Phiên bản:** PostgreSQL 18 (`postgres:18-alpine`, container `tickethub-db`, database thử `lab34`), extension `unaccent`. Elasticsearch chỉ học khái niệm (không chạy).
> **Bài học đầy đủ + số đo thật:** [README.md](README.md) · **Lab:** [lab34/setup.sql](lab34/setup.sql) (bảng `events` 200.003 dòng).

## Mục lục

- [0. Tra nhanh](#0-tra-nhanh)
- **Khái niệm**
  - [1. Relational database và chuẩn hóa](#1-relational-database-và-chuẩn-hóa)
  - [2. Transaction: ACID, isolation level, MVCC](#2-transaction-acid-isolation-level-mvcc)
  - [3. NoSQL và các họ](#3-nosql-và-các-họ)
  - [4. BASE, CAP, PACELC](#4-base-cap-pacelc)
  - [5. Scale: replication và sharding](#5-scale-replication-và-sharding)
  - [6. Schema lúc ghi và schema lúc đọc](#6-schema-lúc-ghi-và-schema-lúc-đọc)
  - [7. Inverted index](#7-inverted-index)
- **Thực hành (PostgreSQL)**
  - [8. jsonb](#8-jsonb)
  - [9. Index trong PostgreSQL](#9-index-trong-postgresql)
  - [10. Đọc EXPLAIN](#10-đọc-explain)
  - [11. Full-text search](#11-full-text-search)
  - [12. Tiếng Việt không dấu](#12-tiếng-việt-không-dấu)
  - [13. Elasticsearch: khái niệm, mapping, query](#13-elasticsearch-khái-niệm-mapping-query)
  - [14. Lab lab34 và psql](#14-lab-lab34-và-psql)
- **Tra cứu**
  - [15. Chọn database](#15-chọn-database)
  - [16. Bảng so sánh nhanh](#16-bảng-so-sánh-nhanh)
  - [17. Bẫy hay gặp](#17-bẫy-hay-gặp)
  - [18. Câu hỏi phỏng vấn](#18-câu-hỏi-phỏng-vấn)
  - [19. Nguồn](#19-nguồn)

---

## 0. Tra nhanh

| Cần làm gì | Lệnh / API / cú pháp | Xem |
|---|---|---|
| Lọc `jsonb` theo cặp key–value, dùng được GIN | `where attrs @> '{"genre":"rock"}'` | [8](#8-jsonb) |
| Lấy field `jsonb` dạng text | `attrs->>'genre'`, lồng: `attrs#>>'{sponsor,tier}'` | [8](#8-jsonb) |
| Index cho `jsonb` | `create index ... using gin (attrs);` | [8](#8-jsonb) |
| Index cho `attrs->>'genre' = ...` | `create index ... on events ((attrs->>'genre'));` | [8](#8-jsonb) |
| Index cho `LIKE 'abc%'` (collation khác `C`) | `create index ... on events (title text_pattern_ops);` | [9](#9-index-trong-postgresql) |
| Index cho `LIKE` / `ILIKE '%abc%'` | `pg_trgm` + `using gin (title gin_trgm_ops)` | [9](#9-index-trong-postgresql) |
| Xem query có dùng index không | `explain analyze select ...` | [10](#10-đọc-explain) |
| Thống kê cũ, planner ước tính sai | `analyze <bảng>;` | [10](#10-đọc-explain) |
| Tìm theo từ, có xếp hạng | `to_tsvector('simple', title) @@ plainto_tsquery('simple', 'x')` + `ts_rank` | [11](#11-full-text-search) |
| Input người dùng cho full-text | `websearch_to_tsquery` / `plainto_tsquery` (không lỗi cú pháp) | [11](#11-full-text-search) |
| Tìm "am thuc" ra "ẩm thực" | `unaccent` hai phía; index cần hàm bọc `IMMUTABLE` | [12](#12-tiếng-việt-không-dấu) |
| Đổi isolation level | `begin isolation level serializable;` | [2](#2-transaction-acid-isolation-level-mvcc) |
| Chọn database cho nhu cầu mới | Bộ 6 câu hỏi, mặc định relational | [15](#15-chọn-database) |
| Tạo / xóa database lab | `docker exec tickethub-db psql -U postgres -c "create database lab34"` | [14](#14-lab-lab34-và-psql) |

---

## 1. Relational database và chuẩn hóa

**Là gì** — Dữ liệu là **bảng** có cột, kiểu cố định; luật (ràng buộc) nằm ở database nên đúng với mọi app ghi vào. Hỏi kiểu gì cũng được nhờ `JOIN` (ad-hoc query).

| Đặc điểm | Ý nghĩa |
|---|---|
| Bảng, cột, kiểu cố định | **Schema lúc ghi**: sai kiểu bị từ chối ngay khi `INSERT` |
| Chuẩn hóa + `JOIN` | Mỗi sự thật lưu **một chỗ**, ghép lại khi đọc |
| Ràng buộc PK, FK, UNIQUE, CHECK | Database tự giữ dữ liệu đúng, không phụ thuộc code app nào |
| Transaction **ACID** | Nhiều thay đổi cùng thành công hoặc không gì cả (mục 2) |
| Scale | Chủ yếu **dọc** + read replica; chia ghi (sharding) khó |

Điểm yếu: đổi cấu trúc cần migration; dữ liệu mỗi dòng một hình dạng thì bảng đầy cột `NULL`; tìm văn bản, đồ thị nhiều tầng không phải sở trường.

**Ví dụ** — ràng buộc làm việc thay app (`uuidv7()` có sẵn từ PostgreSQL 18):

```sql
create table ticket_types (
    id uuid primary key default uuidv7(),
    event_id uuid not null references events(id),
    name text not null,
    price numeric(12,2) not null check (price >= 0),
    unique (event_id, name)
);
```

**Chuẩn hóa (normalization)** — tách bảng để mỗi sự thật lưu một chỗ, tránh lỗi cập nhật lệch.

| Dạng | Yêu cầu | Vi phạm ví dụ |
|---|---|---|
| 1NF | Mỗi ô một giá trị nguyên tử, không nhóm lặp | Cột `phones = '090..., 091...'` |
| 2NF | 1NF + cột không khóa phụ thuộc **cả** khóa chính (khóa ghép) | `order_items(order_id, product_id, product_name)` — tên chỉ phụ thuộc `product_id` |
| 3NF | 2NF + không phụ thuộc bắc cầu qua cột không khóa | `orders(customer_id, customer_city)` — city phụ thuộc customer |

**Lưu ý** — **Phi chuẩn hóa** (denormalize) có chủ đích để đọc nhanh: lưu `total` trên đơn, snapshot giá lúc mua, read model. Đổi lại phải tự giữ đồng bộ.

Phổ biến: PostgreSQL, SQL Server, MySQL / MariaDB, Oracle, SQLite.

→ README [2.A](README.md#a-relational-dữ-liệu-là-bảng-luật-nằm-ở-database-buổi-34)

## 2. Transaction: ACID, isolation level, MVCC

**ACID**

| Chữ | Nghĩa | Ví dụ giữ vé |
|---|---|---|
| **A**tomicity | Tất cả hoặc không gì | Trừ vé + tạo đơn cùng thành công |
| **C**onsistency | Sau transaction mọi ràng buộc vẫn đúng | Không âm vé (CHECK) |
| **I**solation | Transaction song song không thấy dở dang của nhau | Hai người giữ vé không giẫm nhau |
| **D**urability | Commit xong là không mất, kể cả mất điện (WAL) | Đơn đã xác nhận còn đó |

```sql
begin;
update ticket_inventory set reserved = reserved + 2 where ticket_type_id = $1 and quantity - reserved - sold >= 2;
insert into orders (id, customer_id, status) values ($2, $3, 'Pending');
commit;   -- lỗi giữa chừng → rollback, không mất vé
```

**Hiện tượng (anomaly) khi chạy song song**

| Hiện tượng | Nghĩa |
|---|---|
| Dirty read | Đọc dữ liệu transaction khác **chưa commit** |
| Non-repeatable read | Đọc lại cùng dòng trong một transaction, giá trị đã đổi |
| Phantom read | Chạy lại cùng điều kiện, tập dòng thêm / bớt |
| Lost update | Hai transaction đọc rồi ghi đè nhau, mất một lần cập nhật |
| Serialization anomaly | Kết quả không khớp bất kỳ thứ tự chạy tuần tự nào (vd. write skew) |

**Isolation level trong PostgreSQL** (bảng theo tài liệu chính thức)

| Level | Dirty read | Non-repeatable | Phantom | Serialization anomaly |
|---|---|---|---|---|
| Read Uncommitted (= Read Committed trong PG) | không | có thể | có thể | có thể |
| **Read Committed** (mặc định) | không | có thể | có thể | có thể |
| Repeatable Read (snapshot) | không | không | **không** (PG chặn, chuẩn SQL cho phép) | có thể |
| Serializable (SSI) | không | không | không | không |

```sql
begin isolation level serializable;
-- ...
commit;   -- có thể lỗi 40001 serialization_failure → app phải thử lại cả transaction
```

**MVCC** — PostgreSQL giữ nhiều phiên bản dòng: người đọc không chặn người ghi và ngược lại; mỗi câu (Read Committed) hoặc cả transaction (Repeatable Read trở lên) đọc một **snapshot**. Phiên bản cũ được `VACUUM` dọn. Cột hệ thống `xmin` (transaction tạo ra phiên bản) là thứ TicketHub dùng làm token optimistic concurrency.

**Lưu ý**
- Chống bán quá: điều kiện trong `UPDATE ... where còn >= n` (nguyên tử), optimistic (`xmin` / rowversion), hoặc khóa bi quan `select ... for update`.
- Repeatable Read / Serializable có thể ném lỗi khi xung đột → luôn có retry.
- SQL Server mặc định cũng là Read Committed nhưng dùng khóa (trừ khi bật `READ_COMMITTED_SNAPSHOT`).

→ README [2.C](README.md#c-nhất-quán-acid-base-cap-buổi-34)

## 3. NoSQL và các họ

**Là gì** — "NoSQL" = "Not only SQL": mỗi họ tối ưu cho **một kiểu truy cập**, đổi lại bỏ bớt thứ relational làm sẵn (join, ràng buộc, transaction nhiều bản ghi).

| Họ | Mô hình | Giỏi | Ví dụ | Dùng cho |
|---|---|---|---|---|
| **Key-value** | key → value | Đọc / ghi theo key cực nhanh, TTL | Redis, DynamoDB | Cache, session, rate limit, khóa tạm |
| **Document** | Document JSON lồng nhau, mỗi cái một hình dạng | Đọc / ghi **cả cụm**, schema linh hoạt | MongoDB, Cosmos DB | Catalog nhiều thuộc tính, CMS, hồ sơ |
| **Wide-column** | Khóa phân vùng + nhiều cột thưa | Ghi khổng lồ, rải nhiều máy; phải biết trước câu hỏi | Cassandra, ScyllaDB | Log sự kiện, IoT, lịch sử tin nhắn |
| **Graph** | Đỉnh + cạnh có thuộc tính | Quan hệ nhiều tầng | Neo4j | Mạng xã hội, gợi ý, chống gian lận |
| **Search engine** | Document + **inverted index** | Tìm văn bản, xếp hạng, facet | Elasticsearch, OpenSearch | Ô tìm kiếm, tìm log (ELK) |

**Ví dụ** — cùng một dữ liệu, mỗi họ lưu một kiểu:

```text
Key-value (Redis)      SET tickethub:event:42 "{...json...}" EX 300
                       GET tickethub:event:42

Document (MongoDB)     { _id: 42, title: "Rock night", city: "Huế",
                         ticketTypes: [ { name: "VIP", price: 500000 } ] }

Wide-column (Cassandra) PRIMARY KEY ((event_id), viewed_at)   -- mọi lượt xem của 1 sự kiện nằm cùng phân vùng

Graph (Neo4j / Cypher) MATCH (u:User)-[:FOLLOWS]->(:User)-[:BOUGHT]->(e:Event) RETURN e

Search (Elasticsearch) GET events/_search { "query": { "match": { "title": "rock" } } }
```

**Lưu ý**
- "NoSQL nhanh hơn SQL" **sai nếu nói chung chung**: Redis nhanh khi đọc theo key nhưng không trả lời được "sự kiện ở Hà Nội tháng 12"; Mongo đọc một document nhanh nhưng gom từ nhiều collection thì vất vả. Phần nhanh thường đến từ việc **bỏ bớt** join, ràng buộc, transaction.
- MongoDB là document store, **không phải** search engine. `jsonb` là kiểu cột của PostgreSQL, **không phải** NoSQL.
- MongoDB có transaction nhiều document từ 4.0 (replica set), 4.2 (sharded cluster).

→ README [2.B](README.md#b-nosql-không-phải-một-thứ-mà-nhiều-họ-buổi-34)

## 4. BASE, CAP, PACELC

**BASE** = *Basically Available, Soft state, Eventually consistent*: luôn trả lời được, các bản sao **cuối cùng** mới giống nhau → có khoảnh khắc đọc ra dữ liệu cũ. Đã gặp ở mục 11: Redis cache + PostgreSQL (sai tối đa một TTL).

| Nghiệp vụ | Cần |
|---|---|
| Giữ vé, thanh toán, số dư | ACID, nhất quán ngay |
| Lượt xem, gợi ý, kết quả tìm kiếm, feed | Nhất quán cuối cùng là đủ |

**CAP** — hệ **phân tán** khi mạng giữa các node bị đứt (**P**artition) phải chọn: **C** — từ chối trả lời để không sai, hoặc **A** — vẫn trả lời, có thể dữ liệu cũ. Mạng không đứt thì không phải chọn.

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

**PACELC** — mở rộng CAP: nếu có **P**artition thì chọn **A** hay **C**; **E**lse (bình thường) chọn **L**atency hay **C**onsistency. Ví dụ: đọc replica đồng bộ (chờ đủ bản sao) = chọn C, trả lời ngay từ một node = chọn L.

**Lưu ý** — "C" trong CAP (linearizability) khác "C" trong ACID (ràng buộc vẫn đúng).

→ README [2.C](README.md#c-nhất-quán-acid-base-cap-buổi-34)

## 5. Scale: replication và sharding

| Khái niệm | Nghĩa |
|---|---|
| Scale dọc (vertical) | Máy to hơn: CPU, RAM, ổ nhanh — đơn giản, có giới hạn |
| Scale ngang (horizontal) | Thêm máy |
| Replication | Chép dữ liệu sang bản sao → đọc nhiều máy, chịu lỗi; ghi vẫn một primary |
| Sharding / partitioning | Chia dữ liệu theo khóa ra nhiều máy → chia được **ghi**; query chéo shard khó |

**Sơ đồ**

```mermaid
flowchart LR
    App["App"] -- "ghi" --> P[("Primary")]
    App -- "đọc" --> R1[("Read replica 1")]
    App -- "đọc" --> R2[("Read replica 2")]
    P -- "replication - có độ trễ" --> R1
    P -- "replication - có độ trễ" --> R2
```

| Kiểu replication | Commit trả về khi | Đánh đổi |
|---|---|---|
| Async (mặc định PostgreSQL streaming) | Primary ghi xong | Nhanh; primary chết có thể mất giao dịch chưa kịp chép |
| Sync (`synchronous_standby_names`) | Standby xác nhận | Không mất; chậm hơn, standby chết thì ghi bị treo |

| Cách chia shard | Ưu | Nhược |
|---|---|---|
| Theo khoảng (range) | Query theo khoảng gọn | Dồn tải (hot shard) vào khoảng mới nhất |
| Theo hash khóa | Chia đều | Query khoảng phải hỏi mọi shard |

**Lưu ý**
- Đọc từ replica ngay sau khi ghi có thể ra dữ liệu cũ (replication lag) — chính là nhất quán cuối cùng → thao tác cần "đọc ngay sau ghi" thì đọc từ primary.
- Partitioning **trong một máy** (PostgreSQL declarative partitioning theo ngày) khác sharding nhiều máy; giúp xóa dữ liệu cũ bằng `DROP` partition.

## 6. Schema lúc ghi và schema lúc đọc

| | Schema-on-write (relational) | Schema-on-read (document, `jsonb`) |
|---|---|---|
| Kiểm cấu trúc | Lúc `INSERT` — sai bị từ chối | Không kiểm — ghi gì cũng nhận |
| Lỗi lộ ra | Ngay khi ghi | Khi **đọc / query** (ép kiểu lỗi, field `NULL`) |
| Đổi cấu trúc | Migration | Không cần, nhưng code đọc phải chịu mọi phiên bản cũ |
| Ai giữ cấu trúc | Database | **Code app** |

**Ví dụ** (đo thật bước 3) — 3 hình dạng trong cùng cột `attrs jsonb`:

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

**Lưu ý** — Điểm giữa của PostgreSQL: **cột thường** cho phần cố định (tiêu đề, ngày, giá — cần ràng buộc, `JOIN`) + **`jsonb`** cho phần thay đổi theo loại. Muốn giữ chút cấu trúc trong `jsonb` thì thêm `CHECK`:

```sql
alter table events add constraint ck_age
    check (not attrs ? 'ageLimit' or jsonb_typeof(attrs->'ageLimit') = 'number');
-- insert '{"ageLimit":"mười tám"}' → ERROR: violates check constraint "ck_age"
```

→ README [2.D](README.md#d-schema-lúc-ghi-và-schema-lúc-đọc--jsonb-là-điểm-giữa-buổi-34)

## 7. Inverted index

**Là gì** — Tách văn bản thành **từ** (token), lưu *từ → danh sách dòng chứa nó*. Tìm một từ = tra một mục, không đọc cả bảng. PostgreSQL: **GIN**. Elasticsearch: Lucene. B-tree thì như danh bạ xếp theo **phần đầu** chuỗi → `LIKE '%từ%'` không có điểm bắt đầu → đọc từng dòng.

**Sơ đồ**

```mermaid
flowchart LR
    D1["id 200001: Đêm nhạc acoustic Trịnh Công Sơn"] --> T["Tách từ - chữ thường"]
    D2["id 200003: Workshop guitar acoustic"] --> T
    T --> I1["acoustic → 200001, 200002, 200003"]
    T --> I2["guitar → 200003"]
    T --> I3["nhạc → 200001, ..."]
    Q["Tìm: acoustic"] --> I1
```

**Ví dụ** (đo thật bước 5, 200.003 dòng, cùng ra 3 dòng)

| Cách tìm "acoustic" | Kế hoạch | Thời gian |
|---|---|---|
| `ILIKE '%acoustic%'` | Seq Scan | ~128 ms |
| Full-text, **chưa** có index | Seq Scan + tách từ từng dòng | ~155 ms (còn chậm hơn) |
| Full-text + GIN | `Bitmap Index Scan on ix_events_fts` | ~0,4 ms (~300 lần) |

→ README [2.E](README.md#e-vì-sao-like-từ-chậm--và-inverted-index-buổi-34), [3.A](README.md#a-jsonb-like-và-full-text-search-trong-postgresql--database-lab34-buổi-34)

---

## 8. jsonb

**`json` và `jsonb`**

| | `json` | `jsonb` |
|---|---|---|
| Lưu | Nguyên văn chuỗi | Dạng nhị phân đã phân tích |
| Giữ khoảng trắng, thứ tự key, key trùng | Có | Không (key trùng giữ cái cuối) |
| Index GIN, toán tử `@>` `?` | Không | **Có** |
| Dùng khi | Hầu như không | **Mặc định** |

**Toán tử đọc** — dữ liệu mẫu: `attrs = {"genre":"rock","ageLimit":18,"tags":["live","outdoor"]}`, dòng 3 có `{"sponsor":{"name":"ABC","tier":"gold"}}`.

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

**Sửa jsonb**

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

**Bung jsonb thành dòng**

```sql
select jsonb_array_elements_text(attrs->'speakers') from events where id = 2;   -- An | Bình (2 dòng)
select key, value from events, jsonb_each(attrs) where id = 3;                  -- mỗi key một dòng
select jsonb_typeof(attrs->'ageLimit') from events where id = 1;                -- number
select jsonb_path_query(attrs, '$.tags[*]') from events where id = 1;           -- "live" | "outdoor"
```

**Index cho jsonb**

| Index | Cú pháp | Phục vụ |
|---|---|---|
| GIN `jsonb_ops` (mặc định) | `create index ix_events_attrs on events using gin (attrs);` | `@>`, `?`, `?\|`, `?&`, `@?`, `@@` |
| GIN `jsonb_path_ops` | `create index ... using gin (attrs jsonb_path_ops);` | `@>`, `@?`, `@@` — nhỏ và nhanh hơn, **không** có `?` |
| B-tree biểu thức | `create index ix_events_genre on events ((attrs->>'genre'));` | `attrs->>'genre' = 'rock'`, sort, range |

**Ví dụ** (đo thật bước 3, 200.003 dòng, sau `analyze`; cả hai cùng đếm 66.666):

```sql
explain select count(*) from events where attrs @> '{"genre":"rock"}';   -- Bitmap Index Scan on ix_events_attrs
explain select count(*) from events where attrs->>'genre' = 'rock';      -- Parallel Seq Scan (GIN không giúp)
```

**Lưu ý**
- Index phải khớp **đúng toán tử / biểu thức** trong `WHERE` — luôn `EXPLAIN` sau khi tạo.
- Key phân biệt hoa thường; sai key → `NULL` âm thầm.
- EF Core + Npgsql: cột `jsonb` ánh xạ được bằng owned entity `.ToJson()` hoặc kiểu `JsonDocument` / `string` với `HasColumnType("jsonb")`.

→ README [2.D](README.md#d-schema-lúc-ghi-và-schema-lúc-đọc--jsonb-là-điểm-giữa-buổi-34), bước 3

## 9. Index trong PostgreSQL

**Là gì** — cấu trúc phụ giúp tìm dòng không phải đọc cả bảng. Đổi lại: tốn chỗ, chậm `INSERT` / `UPDATE` / `DELETE` vì phải cập nhật index.

| Loại | Cấu trúc | Dùng cho |
|---|---|---|
| **B-tree** (mặc định) | Cây có thứ tự | `=`, `<`, `>`, `BETWEEN`, `ORDER BY`, tiền tố |
| **GIN** | Inverted index: giá trị con → danh sách dòng | `jsonb`, mảng, full-text (`tsvector`), `pg_trgm` |
| GiST | Cây tổng quát | Hình học, khoảng (range), khoảng cách, cũng dùng cho full-text / trigram |
| BRIN | Tóm tắt theo khối | Bảng rất lớn, dữ liệu tăng dần theo thời gian (log) |
| Hash | Băm | Chỉ `=` (ít dùng) |

**Cú pháp**

```sql
create index ix_events_city on events (city);                                  -- B-tree
create index ix_events_city_starts on events (city, starts_at);                -- composite: cột trái dùng tốt nhất
create index ix_events_open on events (starts_at) where status = 'Published';  -- partial
create unique index ux_types on ticket_types (event_id, lower(name));          -- unique + biểu thức
create index ix_events_city_cover on events (city) include (title);            -- covering → Index Only Scan
create index concurrently ix_events_title2 on events (title);                  -- không khóa ghi (không chạy trong transaction)
```

**Composite index** — dùng tốt nhất khi `WHERE` có cột **bên trái**: `city = ...` hoặc `city = ... and starts_at > ...`. Lọc riêng `starts_at`: trước PG 18 thường không dùng được; từ PG 18 có **skip scan** B-tree, hiệu quả khi cột trái ít giá trị khác nhau — vẫn phải `EXPLAIN`.

**B-tree và `LIKE`** — collation mặc định của image là `en_US.utf8` (không phải `C`):

| Câu | B-tree thường | B-tree `text_pattern_ops` | GIN `pg_trgm` |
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

**Ví dụ** (đo thật bước 2) — B-tree trên `title`, `like '%ẩm thực%'` → `Parallel Seq Scan`, `Filter: (title ~~ '%ẩm thực%')`, 28.572 dòng, ~20 ms. Sau buổi: `text_pattern_ops` cho `LIKE 'Concert%'` → `Index Only Scan`, `Index Cond: title ~>=~ ... AND title ~<~ ...`.

**Lưu ý** — SQL Server: B-tree thường dùng được cho `LIKE 'abc%'`.

→ README [2.E](README.md#e-vì-sao-like-từ-chậm--và-inverted-index-buổi-34)

## 10. Đọc EXPLAIN

**Là gì** — `EXPLAIN` = kế hoạch dự kiến; `EXPLAIN ANALYZE` = **chạy thật** và in thời gian / số dòng thật (cẩn thận với `UPDATE` / `DELETE` — nó chạy thật). Từ PostgreSQL 18, `EXPLAIN ANALYZE` tự kèm `BUFFERS`.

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
| `Index Only Scan` | Chỉ đọc index (đủ cột, trang đã "all-visible") — thường nhanh nhất |
| `Bitmap Index Scan` + `Bitmap Heap Scan` | Gom danh sách dòng từ index rồi đọc theo khối (GIN hay ra dạng này) |
| `Filter:` | Điều kiện áp **từng dòng** sau khi đọc (`~~` = `LIKE`, `~~*` = `ILIKE`) |
| `Index Cond:` | Điều kiện được index xử lý |
| `cost=a..b` | Chi phí ước tính (khởi động..tổng), đơn vị tương đối |
| `rows=` ước tính vs `actual rows=` | Chênh lệch lớn → thống kê cũ → `analyze` |
| `Nested Loop` / `Hash Join` / `Merge Join` | Kiểu join: ít dòng ngoài / bảng băm / hai phía đã sắp xếp |

**Sơ đồ**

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

**Lưu ý**
- Bảng nhỏ thì planner **chủ động** chọn Seq Scan (rẻ hơn) — thử nghiệm có thể `set enable_seqscan = off;` trong phiên.
- `EXPLAIN ANALYZE` câu ghi → bọc `begin; ... rollback;`.

## 11. Full-text search

**Là gì** — `to_tsvector(config, text)` tách văn bản thành từ + vị trí; `tsquery` là câu tìm; `@@` là "khớp". Config `simple` = chỉ tách + chữ thường (hợp tiếng Việt); `english` còn đưa về gốc từ (stemming) và bỏ stop word.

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

Input từ người dùng → `plainto_tsquery` / `websearch_to_tsquery` (không lỗi cú pháp); `to_tsquery` cần chuỗi đúng cú pháp.

**Xếp hạng, highlight, trọng số**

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

**Index** — cách 1: index trên **đúng biểu thức** dùng trong `WHERE`:

```sql
create index ix_events_fts on events using gin (to_tsvector('simple', title));
analyze events;
select count(*) from events where to_tsvector('simple', title) @@ plainto_tsquery('simple', 'acoustic');
-- Bitmap Index Scan on ix_events_fts, ~0,4 ms
```

Cách 2: cột `tsvector` sinh tự động (gộp nhiều cột, query gọn):

```sql
alter table events add column search tsvector
    generated always as (to_tsvector('simple', title || ' ' || city)) stored;
create index ix_events_search on events using gin (search);
select title from events where search @@ plainto_tsquery('simple', 'acoustic');
```

**Lưu ý**
- Full-text **không** index còn chậm hơn `ILIKE` (bước 5: ~155 ms so với ~128 ms).
- `title || ' ' || city` ra `NULL` nếu một cột `NULL` → dùng `coalesce(city, '')` khi cột cho phép null.
- Full-text tìm theo **từ nguyên vẹn hoặc tiền tố**, không tìm "giữa từ" (`ock ni`) — việc đó là của `pg_trgm`.

→ README [2.E](README.md#e-vì-sao-like-từ-chậm--và-inverted-index-buổi-34), bước 4–5

## 12. Tiếng Việt không dấu

**Là gì** — `ILIKE` chỉ bỏ phân biệt hoa thường, **không** bỏ dấu: `ilike '%am thuc%'` → **0** dòng (đo thật). Dùng `unaccent` cả hai phía → **28.572** dòng:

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

**Lưu ý** — Hàm bọc là "lời hứa" của mình: đổi file từ điển `unaccent` thì phải dựng lại index. Elasticsearch giải bài này bằng analyzer có `asciifolding`.

→ README [2.F](README.md#f-elasticsearch--khái-niệm-buổi-34), bước 6

## 13. Elasticsearch: khái niệm, mapping, query

**Là gì** — search engine phân tán xây trên Lucene; lõi là inverted index, giao tiếp bằng REST + JSON.

| Elasticsearch | Gần giống trong SQL | Ghi chú |
|---|---|---|
| **Index** | Bảng | Khác nghĩa "index" của SQL |
| **Document** | Dòng | JSON, có `_id` |
| **Field** | Cột | |
| **Mapping** | Schema | Kiểu từng field; không khai thì dynamic mapping tự đoán |
| **Shard / replica** | Partition / bản sao | Mặc định 1 primary shard, 1 replica |
| **Query DSL** | `WHERE` | JSON |

| Kiểu field | Xử lý | Dùng cho |
|---|---|---|
| `text` | Qua analyzer, tách từ | Tìm toàn văn (`match`) |
| `keyword` | Giữ nguyên chuỗi | Lọc chính xác, sort, **facet / aggregation** |
| `integer`, `date`, `boolean`… | Như kiểu dữ liệu | Range, sort |

- **Analyzer** = tokenizer + bộ lọc (chữ thường, `asciifolding` bỏ dấu, đồng nghĩa), chạy **lúc ghi và lúc tìm**.
- **Relevance score** (BM25, mặc định): từ hiếm, xuất hiện nhiều trong tài liệu ngắn → điểm cao.
- **Near real-time**: ghi xong phải chờ **refresh** (mặc định `1s`) mới tìm thấy; shard không có search trong 30 giây (`index.search.idle.after`) thì tạm ngừng refresh nền tới khi có search.

**Cú pháp**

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
| `match` | Tìm toàn văn trên field `text` (qua analyzer, có điểm); `"fuzziness": "AUTO"` cho gõ sai |
| `term` | Khớp chính xác trên `keyword` (không phân tích) |
| `range` | Khoảng số / ngày |
| `bool` `must` / `should` / `must_not` / `filter` | Kết hợp; `filter` không tính điểm, được cache |
| `aggs` `terms` | Facet: "Hà Nội (12), Huế (3)" |

**Không phải nguồn dữ liệu gốc** — ES không có transaction nhiều document, nhất quán cuối cùng. Dữ liệu gốc ở PostgreSQL → đồng bộ sang ES; mất index thì dựng lại.

**Sơ đồ**

```mermaid
flowchart LR
    API["API ghi"] --> PG[("PostgreSQL - nguồn gốc")]
    PG -- "Outbox: event ghi cùng transaction" --> W["Worker / consumer"]
    PG -- "hoặc CDC: đọc WAL" --> W
    W -- "index document" --> ES[("Elasticsearch")]
    U["Ô tìm kiếm"] --> ES
    U -- "chi tiết, đặt vé" --> PG
```

**Lưu ý**
- PostgreSQL **cũng có** inverted index (GIN) → đó không phải lý do chọn ES. Chọn ES khi cần xử lý ngôn ngữ (bỏ dấu, fuzzy, đồng nghĩa, autocomplete), BM25 tinh chỉnh theo field, facet nhiều chiều, khối lượng lớn cần scale ngang / tách tải khỏi DB chính. Cái giá: thêm một hệ phải vận hành và **phải đồng bộ dữ liệu**.
- Log (ELK = Elasticsearch + Logstash + Kibana): chia index theo ngày `logs-2026.11.11`, hết hạn **xóa nguyên index** thay vì `DELETE` từng dòng.
- Số primary shard cố định lúc tạo index (đổi phải reindex / split); replica đổi được bất cứ lúc nào.

→ README [2.F](README.md#f-elasticsearch--khái-niệm-buổi-34)

## 14. Lab lab34 và psql

Chạy ở `D:\MyData\MyProjects\learning-notes`, một dòng một lệnh, cần `tickethub-db` đang chạy:

```powershell
docker exec tickethub-db psql -U postgres -c "create database lab34"
docker cp src/15_Databases/lab34/setup.sql tickethub-db:/tmp/setup.sql
docker exec tickethub-db psql -U postgres -d lab34 -f /tmp/setup.sql
docker exec -it tickethub-db psql -U postgres -d lab34
docker exec tickethub-db psql -U postgres -c "drop database lab34"
```

Bảng `events(id serial, title text, city text, attrs jsonb)`, 200.003 dòng (dòng cuối của setup in `so_su_kien = 200003`), B-tree `ix_events_title`, extension `unaccent`.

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

**Lưu ý** — Chuỗi luôn **nháy đơn** `'...'`; nháy kép `"..."` = tên cột / bảng.

→ README [3.A](README.md#a-jsonb-like-và-full-text-search-trong-postgresql--database-lab34-buổi-34)

---

## 15. Chọn database

**Bộ câu hỏi** (note kết quả của buổi 34)

| # | Câu hỏi | Nghiêng relational | Nghiêng NoSQL / chuyên dụng |
|---|---|---|---|
| 1 | Dữ liệu có quan hệ chặt, cần `JOIN`, hỏi ad-hoc? | Có | Ít quan hệ, đọc cả cụm → document |
| 2 | Cần transaction / nhất quán ngay (tiền, tồn kho)? | Có | Chịu trễ vài giây → BASE |
| 3 | Cấu trúc cố định hay mỗi bản ghi một kiểu? | Cố định | Thay đổi liên tục → document / `jsonb` |
| 4 | Kiểu truy cập chính? | Đa dạng, chưa biết trước | key → key-value · văn bản → search · nhiều tầng → graph · ghi theo thời gian → wide-column |
| 5 | Quy mô ghi vượt một máy? | Một máy + read replica đủ | Chia ghi nhiều máy từ đầu |
| 6 | Đội vận hành được không? Backup, giám sát, chi phí? | PostgreSQL / SQL Server quen | Thêm hệ = thêm việc vận hành |

**Sơ đồ**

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

**Polyglot persistence** — mặc định **bắt đầu bằng relational**, thêm hệ chuyên dụng khi có **một nhu cầu cụ thể đo được** mà relational làm kém — mỗi việc một kho phù hợp.

| TicketHub | Chọn | Vì sao |
|---|---|---|
| Sự kiện, đơn, vé còn, thanh toán | PostgreSQL | Quan hệ, ràng buộc, ACID (`xmin` chống bán quá) |
| Cache chi tiết / danh sách | Redis | Đọc theo key, TTL, chung giữa các instance |
| Thuộc tính riêng từng loại sự kiện (nếu cần) | Cột `jsonb` + GIN | Linh hoạt, không thêm hệ mới |
| Ô tìm kiếm (sau này) | Elasticsearch, đồng bộ từ PostgreSQL | Không dấu, gợi ý, facet |
| Log tập trung | Seq / ELK | Tìm theo property, giữ theo ngày |

**Ví dụ** (README câu 3): ví điện tử → **relational** (ACID: trừ A cộng B cùng thành công, không âm số dư); sản phẩm nhiều thuộc tính → **PostgreSQL cột thường + `jsonb`**; log 20 service tìm theo từ khóa 30 ngày → **Elasticsearch** (index theo ngày, xóa nguyên index cũ).

→ README [2.G](README.md#g-tiêu-chí-chọn-database--note-kết-quả-của-buổi-buổi-34)

## 16. Bảng so sánh nhanh

**Tìm văn bản: chọn cái nào**

| | `LIKE '%từ%'` / `ILIKE` | `pg_trgm` + GIN | Full-text PostgreSQL + GIN | Elasticsearch |
|---|---|---|---|---|
| Cơ chế | So chuỗi từng dòng | Trigram (3 ký tự) | Inverted index theo **từ** | Inverted index + analyzer |
| Tốc độ (bước 5, 200.003 dòng) | ~128 ms | — (chưa đo) | ~0,4 ms | — (chưa chạy) |
| Tìm giữa từ (`ock ni`) | Có | Có | Không | Có (n-gram analyzer) |
| Gõ sai chính tả | Không | `similarity` / `%` | Không | `fuzziness` |
| Bỏ dấu | Không | Không | `unaccent` (index cần hàm bọc) | `asciifolding` |
| Xếp hạng | Không | Theo độ giống | `ts_rank` | BM25 |
| Cụm từ, phủ định | Không | Không | `<->`, `!` | `match_phrase`, `must_not` |
| Facet kèm đếm | `GROUP BY` | `GROUP BY` | `GROUP BY` | `aggs` |
| Thêm hệ vận hành | Không | Không | Không | **Có** + đồng bộ dữ liệu |

**Relational / document / `jsonb`**

| | Bảng relational | Cột `jsonb` trong PostgreSQL | MongoDB |
|---|---|---|---|
| Schema | Lúc ghi | Lúc đọc (+ `CHECK` tùy chọn) | Lúc đọc (+ JSON Schema validation tùy chọn) |
| `JOIN`, FK | Có | Có (với cột thường) | `$lookup`, không FK |
| Transaction | ACID | ACID | Có (từ 4.0), nên giữ trong một document |
| Index | B-tree, … | GIN, B-tree biểu thức | Index theo field |

## 17. Bẫy hay gặp

| Triệu chứng | Nguyên nhân | Cách sửa | README |
|---|---|---|---|
| Phải tự viết join / transaction / ràng buộc trong app | Chọn NoSQL vì "nhanh hơn", "dễ scale" | Hỏi theo bộ tiêu chí, mặc định relational | [4.A](README.md#a-chọn-nosql-vì-nhanh-hơn-dễ-scale-buổi-34) |
| Có GIN mà `attrs->>'genre' = 'rock'` vẫn Seq Scan | GIN chỉ phục vụ `@>`, `?`, … | Viết `@>` hoặc index biểu thức `((attrs->>'genre'))`, luôn `EXPLAIN` | [4.B](README.md#b-có-index-gin-mà-query-không-dùng-buổi-34) |
| Một dòng bẩn hỏng cả query, sai key → `NULL` | `jsonb` làm thùng chứa mọi thứ | Phần cố định để cột thường, thêm `CHECK` | [4.C](README.md#c-dùng-jsonb--document-như-cái-thùng-chứa-mọi-thứ-buổi-34) |
| Ô tìm kiếm chậm dần, không bỏ dấu, không xếp hạng | `LIKE '%từ%'` đọc hết bảng | Full-text + GIN hoặc Elasticsearch | [4.D](README.md#d-like-từ-cho-ô-tìm-kiếm-buổi-34) |
| Mất index là mất dữ liệu, ghi xong chưa tìm thấy | Elasticsearch làm DB chính | Nguồn gốc ở DB, đồng bộ Outbox / CDC | [4.E](README.md#e-coi-elasticsearch-là-database-chính-buổi-34) |
| `syntax error at or near ...` ở `LINE 2`, câu bị nuốt, chuỗi thành tên cột | psql quên `;` / quên đóng `'` / nháy kép | Nhìn dấu nhắc, `\r` xóa câu dở, chuỗi luôn nháy đơn | [4.F](README.md#f-psql-câu-chưa-kết-thúc-nháy-kép-buổi-34-gặp-khi-làm-bài) |
| `functions in index expression must be marked IMMUTABLE` | `unaccent` là `STABLE` | Hàm bọc `IMMUTABLE` hoặc Elasticsearch | [3.A](README.md#a-jsonb-like-và-full-text-search-trong-postgresql--database-lab34-buổi-34) |
| Full-text còn chậm hơn `ILIKE` | Chưa có index | GIN trên **đúng biểu thức** `to_tsvector('simple', title)` | [3.A](README.md#a-jsonb-like-và-full-text-search-trong-postgresql--database-lab34-buổi-34) |
| `LIKE 'abc%'` vẫn Seq Scan dù có B-tree | Collation `en_US.utf8` | `text_pattern_ops` hoặc `pg_trgm` | [2.E](README.md#e-vì-sao-like-từ-chậm--và-inverted-index-buổi-34) |
| Lỗi cú pháp khi người dùng gõ `rock &` | `to_tsquery` với input thô | `plainto_tsquery` / `websearch_to_tsquery` | — |
| `EXPLAIN ANALYZE` làm đổi dữ liệu | Nó chạy thật câu `UPDATE` / `DELETE` | Bọc `begin; ... rollback;` | — |
| Planner chọn plan tệ sau khi nạp nhiều dữ liệu | Thống kê cũ | `analyze <bảng>;` | — |
| Vừa ghi xong đọc lại thấy dữ liệu cũ | Đọc từ read replica (replication lag) | Thao tác cần nhất quán đọc từ primary | — |
| Lỗi `40001 could not serialize access` | Repeatable Read / Serializable phát hiện xung đột | Thử lại cả transaction | — |
| Search ra `NULL` cho dòng thiếu `city` | `title \|\| ' ' \|\| city` với `NULL` | `coalesce(city, '')` | — |

## 18. Câu hỏi phỏng vấn

1. **SQL và NoSQL khác nhau thế nào?** Relational: bảng, schema lúc ghi, `JOIN`, PK / FK / CHECK, ACID; scale chủ yếu dọc + read replica. NoSQL: nhiều họ, mỗi họ tối ưu một kiểu truy cập, bỏ bớt join / ràng buộc / transaction, thường dễ scale ngang. "NoSQL nhanh hơn" sai nếu nói chung chung. → [3](#3-nosql-và-các-họ)
2. **Kể các họ NoSQL và việc mỗi họ giỏi?** Key-value (Redis: cache, session), document (MongoDB: catalog), wide-column (Cassandra: ghi lớn, IoT), graph (Neo4j: quan hệ nhiều tầng), search (Elasticsearch: tìm văn bản, log). → [3](#3-nosql-và-các-họ)
3. **ACID là gì? Cho ví dụ.** Atomicity, Consistency, Isolation, Durability. Giữ vé: trừ vé + tạo đơn trong một transaction, lỗi giữa chừng thì rollback. → [2](#2-transaction-acid-isolation-level-mvcc)
4. **Các isolation level và hiện tượng mỗi level chặn?** Read Committed (mặc định PG, SQL Server) chặn dirty read; Repeatable Read chặn non-repeatable (PG chặn cả phantom); Serializable chặn mọi anomaly, đổi lại có lỗi serialization phải retry. → [2](#2-transaction-acid-isolation-level-mvcc)
5. **MVCC là gì?** Giữ nhiều phiên bản dòng, mỗi transaction đọc snapshot → đọc không chặn ghi; `VACUUM` dọn bản cũ; `xmin` dùng làm token optimistic concurrency. → [2](#2-transaction-acid-isolation-level-mvcc)
6. **Chuẩn hóa là gì? Khi nào phi chuẩn hóa?** 1NF / 2NF / 3NF: mỗi sự thật một chỗ, tránh cập nhật lệch. Phi chuẩn hóa có chủ đích để đọc nhanh (tổng tiền, snapshot giá), đổi lại tự giữ đồng bộ. → [1](#1-relational-database-và-chuẩn-hóa)
7. **CAP nói gì? Hay bị hiểu sai ở đâu?** Khi mạng đứt (P) phải chọn C (từ chối) hay A (trả dữ liệu cũ). Sai: "chọn 2 trong 3 mọi lúc" — P không tránh được, mạng không đứt thì không phải chọn. PACELC bổ sung: bình thường chọn latency hay consistency. → [4](#4-base-cap-pacelc)
8. **BASE / eventual consistency? Nghiệp vụ nào chấp nhận được?** Bản sao cuối cùng mới giống nhau; được cho lượt xem, feed, tìm kiếm; không được cho tiền, tồn kho, giữ vé. Ví dụ: Redis cache sai tối đa một TTL. → [4](#4-base-cap-pacelc)
9. **Replication và sharding khác nhau?** Replication chép dữ liệu → chia tải đọc, chịu lỗi, có lag; sharding chia dữ liệu theo khóa → chia tải ghi, query chéo shard khó. → [5](#5-scale-replication-và-sharding)
10. **Vừa ghi xong đọc lại thấy dữ liệu cũ?** Đọc từ replica khi chưa chép kịp → thao tác cần nhất quán đọc từ primary. → [5](#5-scale-replication-và-sharding)
11. **Index là gì? Các loại trong PostgreSQL? Nhược điểm?** B-tree, GIN, GiST, BRIN, Hash; tốn chỗ, chậm ghi. → [9](#9-index-trong-postgresql)
12. **Composite `(city, starts_at)` có dùng cho `WHERE starts_at > ...`?** Dùng tốt theo cột trái; lọc riêng cột phải thường cần index khác — PG 18 có skip scan khi cột trái ít giá trị, vẫn phải `EXPLAIN`. → [9](#9-index-trong-postgresql)
13. **Vì sao `LIKE '%rock%'` không dùng index?** B-tree xếp theo phần đầu, không có điểm bắt đầu → Seq Scan; collation khác `C` còn không phục vụ `LIKE 'abc%'` → `text_pattern_ops`; giữa chuỗi → `pg_trgm`; theo từ → full-text. → [9](#9-index-trong-postgresql)
14. **Query chậm, điều tra thế nào?** `EXPLAIN ANALYZE`: Seq Scan hay Index Scan, `Filter` hay `Index Cond`, ước tính vs thật (lệch → `analyze`), index có khớp biểu thức không. → [10](#10-đọc-explain)
15. **Có GIN trên `jsonb` mà `attrs->>'genre' = 'rock'` vẫn Seq Scan?** GIN chỉ phục vụ `@>`, `?`, `?|`, `?&`, `@?`; viết `@>` hoặc B-tree biểu thức. → [8](#8-jsonb)
16. **`json` và `jsonb`? Khi nào `jsonb` thay vì thêm MongoDB?** `jsonb` nhị phân, có GIN → mặc định. Đã có PostgreSQL và chỉ một phần dữ liệu đổi hình dạng → cột thường + `jsonb`. → [8](#8-jsonb)
17. **Schema-on-write và schema-on-read? Rủi ro?** Ghi gì cũng nhận, lỗi lộ lúc đọc (ép kiểu lỗi, sai key → `NULL`), app phải chịu mọi phiên bản; giảm bằng `CHECK`. → [6](#6-schema-lúc-ghi-và-schema-lúc-đọc)
18. **Full-text PostgreSQL hơn `LIKE` ở đâu? Khi nào cần Elasticsearch?** Inverted index theo từ (~0,4 ms so với ~128 ms trong lab), `ts_rank`, cụm, phủ định. Cần ES khi cần fuzzy, đồng nghĩa, autocomplete, BM25 tinh chỉnh, facet, scale ngang. → [11](#11-full-text-search), [16](#16-bảng-so-sánh-nhanh)
19. **Elasticsearch làm DB chính được không? Đồng bộ thế nào?** Không: không transaction nhiều document, near real-time (~1 giây). Nguồn gốc ở PostgreSQL, đồng bộ qua Outbox hoặc CDC; mất index thì dựng lại. → [13](#13-elasticsearch-khái-niệm-mapping-query)
20. **`text` và `keyword` trong Elasticsearch?** `text` qua analyzer để tìm toàn văn; `keyword` giữ nguyên để lọc chính xác, sort, aggregation. → [13](#13-elasticsearch-khái-niệm-mapping-query)

## 19. Nguồn

- PostgreSQL 18 — Release notes (skip scan, `uuidv7()`, `EXPLAIN ANALYZE` kèm `BUFFERS`): https://www.postgresql.org/docs/release/18.0/
- PostgreSQL — Transaction isolation: https://www.postgresql.org/docs/current/transaction-iso.html · MVCC: https://www.postgresql.org/docs/current/mvcc-intro.html
- PostgreSQL — JSON types và index `jsonb`: https://www.postgresql.org/docs/current/datatype-json.html · hàm / toán tử: https://www.postgresql.org/docs/current/functions-json.html
- PostgreSQL — Index types: https://www.postgresql.org/docs/current/indexes-types.html · operator class (`text_pattern_ops`): https://www.postgresql.org/docs/current/indexes-opclass.html · multicolumn: https://www.postgresql.org/docs/current/indexes-multicolumn.html
- PostgreSQL — Using EXPLAIN: https://www.postgresql.org/docs/current/using-explain.html
- PostgreSQL — Full text search: https://www.postgresql.org/docs/current/textsearch.html · `unaccent`: https://www.postgresql.org/docs/current/unaccent.html · `pg_trgm`: https://www.postgresql.org/docs/current/pgtrgm.html
- PostgreSQL — Replication (high availability): https://www.postgresql.org/docs/current/high-availability.html · partitioning: https://www.postgresql.org/docs/current/ddl-partitioning.html
- Elasticsearch — Index settings (`refresh_interval`, shard / replica mặc định): https://www.elastic.co/docs/reference/elasticsearch/index-settings/index-modules
- Elasticsearch — Mapping, field types: https://www.elastic.co/docs/manage-data/data-store/mapping · Query DSL: https://www.elastic.co/docs/explore-analyze/query-filter/languages/querydsl · `asciifolding`: https://www.elastic.co/docs/reference/text-analysis/analysis-asciifolding-tokenfilter
- MongoDB — Transactions: https://www.mongodb.com/docs/manual/core/transactions/
