# Kafka — Sổ tay tra cứu (Mục 30)

> **Dùng khi:** cần nhớ lại khái niệm Kafka, tra lệnh CLI / cấu hình client .NET, ôn phỏng vấn.
> **Phiên bản:** Kafka 4.3.1 (image `apache/kafka`, KRaft) · Confluent.Kafka 2.16.0 (librdkafka) · .NET 10 · MassTransit 8.5.12.
> **Bài học đầy đủ + số đo thật:** [README.md](README.md) · **Code thật:** TicketHub — `compose.yaml` (service `kafka`), `src/TicketHub.Api/Kafka/`, `src/Services/Analytics/TicketHub.Analytics/`.

## Mục lục

- [0. Tra nhanh](#0-tra-nhanh)
- **Khái niệm**
  - [1. Log và queue](#1-log-và-queue)
  - [2. Topic, partition, offset](#2-topic-partition-offset)
  - [3. Retention và compaction](#3-retention-và-compaction)
  - [4. Replication, leader, ISR](#4-replication-leader-isr)
  - [5. Producer: key, partitioner, acks, idempotence](#5-producer-key-partitioner-acks-idempotence)
  - [6. Consumer group và rebalance](#6-consumer-group-và-rebalance)
  - [7. Offset commit: mất hay trùng](#7-offset-commit-mất-hay-trùng)
  - [8. Exactly-once và transaction](#8-exactly-once-và-transaction)
  - [9. Retry và dead-letter topic](#9-retry-và-dead-letter-topic)
  - [10. KRaft và listener](#10-kraft-và-listener)
- **Thực hành**
  - [11. Compose cho một node Kafka](#11-compose-cho-một-node-kafka)
  - [12. Producer .NET (Confluent.Kafka)](#12-producer-net-confluentkafka)
  - [13. Consumer .NET (Confluent.Kafka)](#13-consumer-net-confluentkafka)
  - [14. TicketHub: outbox → RabbitMQ → bridge → Kafka](#14-tickethub-outbox--rabbitmq--bridge--kafka)
- **Tra cứu**
  - [15. Bảng cấu hình hay dùng](#15-bảng-cấu-hình-hay-dùng)
  - [16. Lệnh CLI](#16-lệnh-cli)
  - [17. Kafka hay RabbitMQ](#17-kafka-hay-rabbitmq)
  - [18. Bẫy hay gặp](#18-bẫy-hay-gặp)
  - [19. Câu hỏi phỏng vấn](#19-câu-hỏi-phỏng-vấn)
  - [20. Nguồn](#20-nguồn)

---

## 0. Tra nhanh

| Cần làm gì | Lệnh / API | Xem |
|---|---|---|
| Tạo topic 3 partition | `kafka-topics.sh --create --topic X --partitions 3` | [16](#16-lệnh-cli) |
| Xem partition, leader, ISR của topic | `kafka-topics.sh --describe --topic X` | [16](#16-lệnh-cli) |
| Gửi message có key từ CLI | `printf 'A:a1\n' \| kafka-console-producer.sh … --reader-property parse.key=true --reader-property key.separator=:` | [16](#16-lệnh-cli) |
| Đọc từ đầu, in partition / offset / key | `kafka-console-consumer.sh --from-beginning --formatter-property print.partition=true …` | [16](#16-lệnh-cli) |
| Xem offset, lag của group | `kafka-consumer-groups.sh --describe --group G` | [16](#16-lệnh-cli) |
| Đọc lại từ đầu (replay) | Group mới + `AutoOffsetReset.Earliest`, hoặc `--reset-offsets --to-earliest --execute` | [7](#7-offset-commit-mất-hay-trùng) |
| Giữ thứ tự theo đối tượng | Key = id đối tượng (`orderId`) | [5](#5-producer-key-partitioner-acks-idempotence) |
| .NET và Java ghi cùng key vào cùng partition | `Partitioner = Partitioner.Murmur2Random` | [5](#5-producer-key-partitioner-acks-idempotence) |
| Không mất, chấp nhận trùng | Commit **sau** khi xử lý + consumer idempotent | [7](#7-offset-commit-mất-hay-trùng) |
| Kafka trong Docker, container và host cùng kết nối | Hai listener: `INTERNAL://kafka:19092`, `EXTERNAL://localhost:9092` | [10](#10-kraft-và-listener) |
| Producer bền nhất | `Acks.All` + `EnableIdempotence = true` (+ `min.insync.replicas ≥ 2` khi có nhiều broker) | [4](#4-replication-leader-isr) |
| Chỉ giữ bản mới nhất theo key | `cleanup.policy=compact` | [3](#3-retention-và-compaction) |

---

## 1. Log và queue

**Là gì** — RabbitMQ là **queue**: consumer ack thì message bị xóa, broker theo dõi từng message. Kafka là **log**: message ghi nối đuôi trên đĩa, **giữ theo retention** (mặc định 7 ngày) dù đã có ai đọc hay chưa; consumer tự nhớ **offset** đã đọc tới đâu.

| | RabbitMQ (queue) | Kafka (log) |
|---|---|---|
| Sau khi xử lý | xóa | còn tới hết retention |
| Ai nhớ vị trí | broker (ack) | consumer group (offset) |
| Nhiều bên cùng nhận | mỗi bên một queue | mỗi bên một group |
| Đọc lại | không | có |
| Thứ tự | theo queue (mất khi nhiều consumer song song) | trong từng partition |
| Song song | thêm consumer | thêm partition |
| Retry, DLQ, routing | có sẵn | tự làm |
| Thông lượng | chục nghìn msg/s | trăm nghìn – triệu msg/s (ghi tuần tự, gom lô) |

**Lưu ý** — Kafka đổi "broker lo hết" lấy "đọc lại được, nhiều hệ cùng đọc"; retry / DLQ / lọc trùng là việc của consumer.

→ README [2.A](README.md#a-kafka-là-một-cái-log-không-phải-hàng-đợi)

## 2. Topic, partition, offset

**Là gì**
- **Topic**: tên luồng dữ liệu, chỉ ghi thêm.
- **Partition**: topic chia thành N log độc lập, mỗi log có thứ tự; là đơn vị **song song** và đơn vị **thứ tự**.
- **Offset**: số thứ tự **trong một partition**. Định danh một message = **(topic, partition, offset)**.

**Sơ đồ** (đo thật ở bước 2: 5 key A–E, 3 partition)

```mermaid
flowchart LR
    P[Producer] -->|key A, B, C, E| P1
    P -->|key D| P0
    subgraph T[topic demo, 3 partition]
        P0["p0: d1"]
        P1["p1: a1 b1 c1 a2 b2 c2 a3 a4 e1"]
        P2["p2: (trống)"]
    end
```

**Lưu ý**
- Thứ tự chỉ có trong một partition; giữa các partition không có thứ tự chung.
- Ít key → phân bố lệch (một partition trống ở ví dụ trên). Chia đều chỉ đúng khi có rất nhiều key khác nhau.
- **Không giảm** được số partition; tăng thì key đổi partition (mục 5).

→ README [2.B](README.md#b-topic-partition-offset)

## 3. Retention và compaction

**Là gì** — Kafka xóa dữ liệu theo **chính sách của topic**, không theo việc đã đọc hay chưa.

| `cleanup.policy` | Giữ gì | Dùng cho |
|---|---|---|
| `delete` (mặc định) | Mọi message tới hết `retention.ms` (mặc định 604800000 = 7 ngày) hoặc `retention.bytes` | Event, log, luồng dữ liệu |
| `compact` | **Bản mới nhất của mỗi key**; message value `null` (tombstone) → xóa key | Trạng thái hiện tại (giá vé, hồ sơ khách), `__consumer_offsets` |
| `compact,delete` | Cả hai | Trạng thái nhưng không giữ mãi |

**Cú pháp**

```powershell
docker compose exec kafka $kb/kafka-configs.sh --bootstrap-server localhost:9092 --alter --entity-type topics --entity-name demo --add-config retention.ms=86400000
```

**Lưu ý** — Replay chỉ đọc được trong hạn retention. Compaction chạy nền theo segment, không xóa ngay.

## 4. Replication, leader, ISR

**Là gì**
- Mỗi partition có `replication.factor` bản sao trên các broker khác nhau; một bản là **leader** (nhận ghi / đọc), các bản khác là **follower** (chép theo).
- **ISR** (in-sync replicas): các bản sao đang theo kịp leader. Leader chết → một bản trong ISR lên làm leader.
- `acks=all` chờ **mọi bản trong ISR** ghi xong. `min.insync.replicas` (mặc định 1): ISR ít hơn số này thì producer `acks=all` bị từ chối (`NotEnoughReplicas`).

**Ví dụ cấu hình production thường gặp** — 3 broker, `replication.factor=3`, `min.insync.replicas=2`, producer `acks=all` → chịu được mất 1 broker mà không mất dữ liệu đã xác nhận.

**Lưu ý** — Lab TicketHub một broker: replication factor 1, các topic nội bộ cũng phải đặt về 1 (mục 11). `default.replication.factor` mặc định 1.

## 5. Producer: key, partitioner, acks, idempotence

**Là gì** — Message = key (có thể rỗng) + value (byte) + header + timestamp. Key quyết định partition.

| Trường hợp | Partition |
|---|---|
| Có key | `hash(key) % số partition` → **cùng key, cùng partition, giữ thứ tự** |
| Không key | "Sticky": dồn cả lô vào một partition rồi đổi (bước 2: 6 message không key vào cùng một partition) |

| Client | Hàm băm mặc định |
|---|---|
| Java, CLI | murmur2 |
| librdkafka / Confluent.Kafka | `consistent_random` (CRC32) → đặt `Partitioner.Murmur2Random` để khớp Java |

**acks và idempotence**

| Cấu hình | Ý nghĩa | Mặc định Java client | Mặc định librdkafka |
|---|---|---|---|
| `acks=0` | không chờ | | |
| `acks=1` | leader ghi xong | | |
| `acks=all` (-1) | mọi bản trong ISR ghi xong | **all** | **all** |
| `enable.idempotence` | gửi lại do lỗi mạng không sinh bản trùng (số thứ tự theo producer + partition) | **true** | **false** → tự bật |

**Lưu ý**
- Idempotence chỉ chống trùng **trong một lần gửi** (retry nội bộ); gọi `ProduceAsync` hai lần với cùng dữ liệu vẫn ra hai message.
- Tăng số partition → `% N` đổi → key đổi partition → mất thứ tự trong giai đoạn chuyển. Chọn số partition từ đầu.
- Từ Kafka 4.0, `linger.ms` mặc định của Java producer đổi 0 → 5 (librdkafka vốn là 5): chờ tối đa 5 ms để gom lô.

→ README [2.C](README.md#c-producer-key-quyết-định-partition)

## 6. Consumer group và rebalance

**Là gì** — Các consumer cùng `GroupId` **chia nhau** partition; mỗi partition chỉ thuộc **một** consumer trong group. Group khác nhau **độc lập**, mỗi group đọc đủ mọi message.

**Sơ đồ** (đo thật ở bước 6: 3 partition, 4 consumer)

```mermaid
flowchart LR
    subgraph T[order-confirmed]
        P0[p0]
        P1[p1]
        P2[p2]
    end
    subgraph G[group analytics: 4 consumer]
        A[A]
        B[B]
        C["C (nhận [])"]
        D[D]
    end
    P0 --> A
    P1 --> D
    P2 --> B
```

**Rebalance** — chia lại partition khi consumer vào / ra / sập / xử lý quá lâu.

| Sự kiện | Kết quả (đo thật) | Cấu hình liên quan |
|---|---|---|
| Consumer tắt êm (`Close()`, Ctrl+C) | Chia lại sau ~3–4 giây | — |
| Process bị giết / sập | Group chờ **45 giây** mới chia lại | `session.timeout.ms` = 45000 |
| Xử lý một lô quá lâu | Bị đá khỏi group | `max.poll.interval.ms` = 300000 (5 phút) |

**Giao thức group mới (KIP-848)** — GA ở broker từ Kafka 4.0: broker tự tính phân chia, rebalance từng phần, không "dừng cả group". Client phải tự bật `group.protocol=consumer` (mặc định vẫn `classic`); librdkafka hỗ trợ GA từ 2.12. Lab TicketHub dùng `classic`.

**Lưu ý** — Consumer nhiều hơn partition thì phần dư ngồi chơi: song song tối đa = số partition.

→ README [2.D](README.md#d-consumer-group)

## 7. Offset commit: mất hay trùng

**Là gì** — Consumer lưu (commit) offset vào topic nội bộ `__consumer_offsets`. Giá trị lưu = **offset kế tiếp cần đọc** (`Commit(result)` của offset 7 lưu 8). Lưu lúc nào quyết định ngữ nghĩa:

| Thứ tự | Sập giữa chừng thì | Ngữ nghĩa |
|---|---|---|
| Commit → xử lý | message **mất** | at-most-once |
| Xử lý → commit | message **xử lý lại** | at-least-once |
| Auto commit (mặc định, 5 giây ở nền) | tùy lúc | khó đoán |

**Sơ đồ**

```mermaid
sequenceDiagram
    participant C as Consumer
    participant K as Kafka
    Note over C,K: Xử lý rồi commit (at-least-once)
    C->>K: Consume offset 5
    C->>C: Process
    C--xC: sập trước Commit
    C->>K: chạy lại → Consume offset 5 lần nữa (TRÙNG)
    Note over C,K: Commit rồi xử lý (at-most-once)
    C->>K: Consume offset 6
    C->>K: Commit (lưu 7)
    C--xC: sập trước Process
    C->>K: chạy lại → đọc từ 7 (offset 6 MẤT)
```

**Replay, lag, reset**
- `AutoOffsetReset` chỉ dùng khi group **chưa có** offset; mặc định `Latest` (bỏ qua lịch sử).
- **Lag** = `LOG-END-OFFSET − CURRENT-OFFSET` = số message group còn nợ — chỉ số cần cảnh báo khi vận hành.
- Reset offset chỉ khi group **không còn consumer nào chạy** (không thì lỗi `… current state is Stable`).

```
GROUP     TOPIC           PARTITION CURRENT-OFFSET LOG-END-OFFSET LAG
analytics order-confirmed 0         3              4              1
analytics order-confirmed 1         2              7              5
analytics order-confirmed 2         3              4              1
```

**Lưu ý** — Thực tế chọn **at-least-once + consumer idempotent**: lưu id đã xử lý cùng transaction với kết quả (Inbox), hoặc ghi đè / upsert theo id thay vì cộng dồn.

→ README [2.E](README.md#e-offset-commit--mất-hay-trùng), bước 7–8

## 8. Exactly-once và transaction

**Là gì** — Kafka có **transaction**: một producer ghi nhiều partition và commit offset của consumer **trong cùng một transaction** → luồng "đọc Kafka → xử lý → ghi Kafka" xử lý đúng một lần. Consumer đọc với `isolation.level=read_committed` để bỏ message của transaction bị hủy.

| Luồng | Đạt exactly-once bằng |
|---|---|
| Kafka → Kafka | Transaction (`TransactionalId`, `SendOffsetsToTransaction`) hoặc Kafka Streams `exactly_once_v2` |
| Kafka → DB / email / HTTP | **Không có sẵn** → at-least-once + idempotent (Inbox, upsert theo id) |

**Lưu ý** — Câu "Kafka hỗ trợ exactly-once" chỉ đúng trong phạm vi Kafka. Ra hệ ngoài thì vẫn phải tự chống trùng.

## 9. Retry và dead-letter topic

**Là gì** — Kafka không có retry / DLQ có sẵn như RabbitMQ. Mẫu thường dùng:

```mermaid
flowchart LR
    T[order-confirmed] --> C[consumer]
    C -->|lỗi tạm thời| R1[order-confirmed.retry-1m]
    R1 -->|consumer chờ đủ 1 phút| C
    C -->|lỗi hẳn / hết lượt| DLT[order-confirmed.dlt]
```

**Lưu ý**
- Retry ngay trong vòng lặp (vài lần, chờ ngắn) cho lỗi tạm thời; quá lâu thì vượt `max.poll.interval.ms` → rebalance.
- Đẩy sang topic retry / DLT thì **mất thứ tự** của key đó; cần thứ tự thì dừng partition và chờ.
- Message độc (không parse được) → thẳng DLT, không retry.

## 10. KRaft và listener

**Là gì**
- **KRaft**: metadata nằm trong chính Kafka (`__cluster_metadata`), bỏ ZooKeeper. Kafka 4.0 trở đi chỉ còn KRaft. Lab một node đóng cả hai vai `broker,controller`.
- Client kết nối hai bước: gọi **bootstrap** để hỏi metadata → broker trả **advertised listener** → client **kết nối lại theo địa chỉ đó** cho mọi lần đọc / ghi.

| Listener | Nghe | Quảng bá | Ai dùng |
|---|---|---|---|
| INTERNAL | `:19092` | `kafka:19092` | Container trong compose (api), broker ↔ broker |
| EXTERNAL | `:9092` (mở `9092:9092`) | `localhost:9092` | Máy host (Analytics `dotnet run`, CLI) |
| CONTROLLER | `:9093` | — | KRaft nội bộ |

**Lưu ý** — Advertised sai hoặc trống host → bootstrap vẫn thông nhưng sau đó `Failed to resolve '<id-container>:9092'` hoặc treo `Timed out waiting for a node assignment` (đo thật: 64 giây).

→ README [2.F](README.md#f-kraft-và-listener--vì-sao-cấu-hình-compose-dài)

---

## 11. Compose cho một node Kafka

```yaml
kafka:
  image: apache/kafka:4.3.1
  ports:
    - "9092:9092"
  environment:
    KAFKA_NODE_ID: 1
    KAFKA_PROCESS_ROLES: broker,controller
    KAFKA_CONTROLLER_QUORUM_VOTERS: 1@localhost:9093
    KAFKA_CONTROLLER_LISTENER_NAMES: CONTROLLER
    KAFKA_LISTENERS: INTERNAL://:19092,EXTERNAL://:9092,CONTROLLER://:9093
    KAFKA_ADVERTISED_LISTENERS: INTERNAL://kafka:19092,EXTERNAL://localhost:9092
    KAFKA_LISTENER_SECURITY_PROTOCOL_MAP: CONTROLLER:PLAINTEXT,INTERNAL:PLAINTEXT,EXTERNAL:PLAINTEXT
    KAFKA_INTER_BROKER_LISTENER_NAME: INTERNAL
    KAFKA_OFFSETS_TOPIC_REPLICATION_FACTOR: 1
    KAFKA_TRANSACTION_STATE_LOG_REPLICATION_FACTOR: 1
    KAFKA_TRANSACTION_STATE_LOG_MIN_ISR: 1
    KAFKA_GROUP_INITIAL_REBALANCE_DELAY_MS: 0
    KAFKA_LOG_DIRS: /var/lib/kafka/data
  volumes:
    - kafkadata:/var/lib/kafka/data
  healthcheck:
    test: ["CMD-SHELL", "/opt/kafka/bin/kafka-broker-api-versions.sh --bootstrap-server localhost:9092 > /dev/null 2>&1"]
```

- Api trong compose: `Kafka__BootstrapServers: kafka:19092` (không `http://`, không `localhost`).
- Đặt biến `KAFKA_*` thì image **bỏ** `server.properties` mặc định → phải khai đủ.
- `KAFKA_LISTENERS` để trống host = nghe mọi địa chỉ; `KAFKA_ADVERTISED_LISTENERS` **phải có host** mà người gọi dùng được.
- Broker mặc định `auto.create.topics.enable=true`, `num.partitions=1` → gửi vào topic chưa tạo sẽ tự tạo 1 partition (cảnh báo `UNKNOWN_TOPIC_OR_PARTITION` lần đầu).

## 12. Producer .NET (Confluent.Kafka)

```csharp
// Singleton: thread-safe, giữ kết nối
services.AddSingleton(_ => new ProducerBuilder<string, string>(new ProducerConfig
{
    BootstrapServers = "kafka:19092",
    Acks = Acks.All,
    EnableIdempotence = true,                 // librdkafka mặc định false
    Partitioner = Partitioner.Murmur2Random   // cùng partition với client Java / CLI
}).Build());

var result = await producer.ProduceAsync("order-confirmed", new Message<string, string>
{
    Key = message.OrderId.ToString(),
    Value = JsonSerializer.Serialize(message, JsonSerializerOptions.Web)
}, cancellationToken);
// result.Partition.Value, result.Offset.Value
```

| Cách gửi | Khi nào |
|---|---|
| `await ProduceAsync` | Cần biết chắc đã ghi (bridge ack RabbitMQ sau khi Kafka ghi xong) |
| `Produce(msg, handler)` | Thông lượng cao; phải `Flush()` trước khi tắt app |

**Lưu ý** — Broker chết → librdkafka tự thử lại tới `message.timeout.ms` (mặc định 300000 = 5 phút) rồi mới ném lỗi.

## 13. Consumer .NET (Confluent.Kafka)

```csharp
var config = new ConsumerConfig
{
    BootstrapServers = "localhost:9092",
    GroupId = "analytics",
    AutoOffsetReset = AutoOffsetReset.Earliest,
    EnableAutoCommit = false
};
using var consumer = new ConsumerBuilder<string, string>(config)
    .SetPartitionsAssignedHandler((_, ps) => log("Được giao", ps))
    .SetPartitionsRevokedHandler((_, ps) => log("Bị thu hồi", ps))
    .Build();
consumer.Subscribe("order-confirmed");
try
{
    while (!ct.IsCancellationRequested)
    {
        var result = consumer.Consume(ct);   // chặn — không có bản async
        Process(result);
        consumer.Commit(result);             // sau khi xử lý → at-least-once
    }
}
catch (OperationCanceledException) { }
finally { consumer.Close(); }                // rời group ngay, không bắt group chờ 45 giây
```

- Trong `BackgroundService`: chạy vòng lặp trên thread riêng (`Task.Factory.StartNew(..., TaskCreationOptions.LongRunning)`), không chặn host lúc khởi động.
- Nhiều bản cùng `GroupId` = scale ngang; khác `GroupId` = hệ độc lập.

## 14. TicketHub: outbox → RabbitMQ → bridge → Kafka

```mermaid
flowchart LR
    Pay[PaymentSucceededHandler] -->|cùng transaction| OB[(booking.outbox_message)]
    OB --> X{{exchange OrderConfirmedEvent}}
    X --> Q1[queue order-confirmed] --> N[Notification: email]
    X --> Q2[queue order-confirmed-kafka-bridge] --> B[OrderConfirmedKafkaBridge]
    B -->|key = orderId| K[(topic order-confirmed)]
    K --> A[Analytics: group analytics]
```

- **Vì sao không gọi Kafka trong transaction thanh toán:** ghi hai nơi (dual write) — Kafka nhận mà DB rollback → topic có đơn chưa từng xác nhận.
- Bridge `await ProduceAsync` xong mới ack RabbitMQ → **at-least-once**. Kafka tắt → message nằm unacked trong queue bridge; email không bị ảnh hưởng.
- Trùng (đo thật): cùng đơn phát 2 lần → Notification gửi **1** email (`email_log`), Kafka giữ **2** message, Analytics cộng 2 lần (chưa idempotent).
- Bridge xử lý song song → thứ tự ghi khác thứ tự queue; cần thứ tự thì `ConcurrentMessageLimit = 1`.
- Ngoài đời: Kafka Connect (RabbitMQ source), hoặc Debezium đọc bảng outbox từ WAL (CDC).

→ README [2.G](README.md#g-đưa-event-của-tickethub-sang-kafka-mà-không-phá-outbox)

---

## 15. Bảng cấu hình hay dùng

**Producer**

| Cấu hình | Mặc định | Ghi chú |
|---|---|---|
| `acks` | all (Java & librdkafka) | 0 / 1 / all |
| `enable.idempotence` | Java true · librdkafka **false** | bật → tự ép `acks=all` |
| `linger.ms` | 5 | Java đổi 0 → 5 từ Kafka 4.0 |
| `batch.size` | 16384 (Java) | gom lô theo partition |
| `delivery.timeout.ms` / `message.timeout.ms` | Java 120000 · librdkafka 300000 | tổng thời gian thử gửi |
| `partitioner` | Java murmur2 · librdkafka `consistent_random` | |
| `compression.type` | none | `lz4` / `zstd` giảm băng thông |

**Consumer**

| Cấu hình | Mặc định | Ghi chú |
|---|---|---|
| `group.id` | — | bắt buộc khi dùng group |
| `auto.offset.reset` | latest | chỉ khi group chưa có offset |
| `enable.auto.commit` | true | tắt để tự commit sau xử lý |
| `auto.commit.interval.ms` | 5000 | |
| `session.timeout.ms` | 45000 | consumer sập → group chờ ngần này |
| `heartbeat.interval.ms` | 3000 | |
| `max.poll.interval.ms` | 300000 | quá → bị đá khỏi group |
| `max.poll.records` | 500 (Java) | |
| `partition.assignment.strategy` | Java `[Range, CooperativeSticky]` · librdkafka `range,roundrobin` | |
| `group.protocol` | classic | `consumer` = KIP-848 |
| `isolation.level` | read_uncommitted (Java) | `read_committed` khi dùng transaction |

**Broker / topic**

| Cấu hình | Mặc định | Ghi chú |
|---|---|---|
| `retention.ms` | 604800000 (7 ngày) | |
| `cleanup.policy` | delete | `compact` giữ bản mới nhất theo key |
| `num.partitions` | 1 | cho topic tự tạo |
| `auto.create.topics.enable` | true | production thường tắt |
| `default.replication.factor` | 1 | |
| `min.insync.replicas` | 1 | production thường 2 (RF 3) |

## 16. Lệnh CLI

```powershell
$kb = "/opt/kafka/bin"   # trong container apache/kafka
# topic
docker compose exec kafka $kb/kafka-topics.sh --bootstrap-server localhost:9092 --create --topic demo --partitions 3
docker compose exec kafka $kb/kafka-topics.sh --bootstrap-server localhost:9092 --describe --topic demo
docker compose exec kafka $kb/kafka-topics.sh --bootstrap-server localhost:9092 --list
docker compose exec kafka $kb/kafka-get-offsets.sh --bootstrap-server localhost:9092 --topic demo
# gửi có key — printf TRONG container (pipe từ PowerShell chèn BOM vào key)
docker compose exec kafka sh -c "printf 'A:a1\nB:b1\n' | $kb/kafka-console-producer.sh --bootstrap-server localhost:9092 --topic demo --reader-property parse.key=true --reader-property key.separator=:"
# đọc từ đầu, in partition / offset / key
docker compose exec kafka sh -c "$kb/kafka-console-consumer.sh --bootstrap-server localhost:9092 --topic demo --from-beginning --formatter-property print.partition=true --formatter-property print.offset=true --formatter-property print.key=true --timeout-ms 5000 2>/dev/null"
# group
docker compose exec kafka $kb/kafka-consumer-groups.sh --bootstrap-server localhost:9092 --list
docker compose exec kafka $kb/kafka-consumer-groups.sh --bootstrap-server localhost:9092 --describe --group analytics --members
# reset offset (dừng mọi consumer của group trước)
docker compose exec kafka $kb/kafka-consumer-groups.sh --bootstrap-server localhost:9092 --group analytics --topic order-confirmed --reset-offsets --to-earliest --dry-run
docker compose exec kafka $kb/kafka-consumer-groups.sh --bootstrap-server localhost:9092 --group analytics --topic order-confirmed --reset-offsets --to-earliest --execute
```

- Kiểu reset khác: `--to-latest`, `--to-offset N`, `--shift-by -5`, `--to-datetime 2026-12-10T00:00:00.000`.
- Trên Kafka 4.3.1 (đã thử), `--property` cũ được thay bằng `--reader-property` (producer) / `--formatter-property` (consumer).
- `kafka-console-consumer` không có `--group` → tự tạo group tạm `console-consumer-<số>`.

## 17. Kafka hay RabbitMQ

| Chọn RabbitMQ | Chọn Kafka |
|---|---|
| Giao **việc** cho một bên (gửi email, xử lý đơn) | Ghi **sự thật đã xảy ra** cho nhiều hệ đọc, kể cả hệ sau này |
| Routing linh hoạt, retry, delay, DLQ có sẵn | Replay, audit, dựng lại dữ liệu |
| Ít message, vận hành đơn giản | Thông lượng rất lớn, thứ tự theo key, stream processing |

TicketHub: email ở RabbitMQ, phân tích doanh thu ở Kafka — hai thứ sống chung là bình thường. → README [2.H](README.md#h-khi-nào-chọn-kafka-khi-nào-rabbitmq)

## 18. Bẫy hay gặp

| Triệu chứng | Nguyên nhân | Cách sửa | README |
|---|---|---|---|
| Treo, `Failed to resolve`, `Timed out waiting for a node assignment` | Advertised listener sai / api dùng `localhost` | Mỗi mạng một listener; api `kafka:19092` | [4.A](README.md#a-advertised-listener-sai--api-dùng-localhost9092) |
| Cảnh báo `UNKNOWN_TOPIC_OR_PARTITION`, topic chỉ 1 partition | Topic tự tạo | Tạo topic trước, tắt auto create | [4.B](README.md#b-topic-tự-tạo-với-1-partition) |
| Key đổi partition, mất thứ tự | Tăng partition sau khi có dữ liệu | Chọn số partition từ đầu | [4.C](README.md#c-tăng-partition-sau-khi-đã-có-dữ-liệu) |
| Cùng key, .NET và Java vào partition khác nhau | Hàm băm khác | `Murmur2Random` | [4.D](README.md#d-producer-khác-ngôn-ngữ--cùng-key-khác-partition) |
| Key có ký tự lạ ở đầu | Pipe PowerShell → BOM | `printf` trong container | [4.E](README.md#e-pipe-từ-powershell-vào-docker-exec--i--bom-trong-key) |
| Group đứng 45 giây | Process bị giết | `Close()` trong `finally` | [4.F](README.md#f-giết-process-thay-vì-tắt-êm--group-đứng-45-giây) |
| Consumer mới nhận `[]` | Thừa consumer so với partition | Thêm partition | [4.G](README.md#g-thêm-consumer-mà-không-thêm-partition) |
| Mất message khi sập | Auto commit / commit trước | Commit sau khi xử lý | [4.H](README.md#h-auto-commit--commit-trước-khi-xử-lý--mất-message) |
| Doanh thu cộng trùng | At-least-once | Consumer idempotent | [4.I](README.md#i-at-least-once-nghĩa-là-có-trùng) |
| Thứ tự trên topic khác thứ tự queue | Bridge xử lý song song | `ConcurrentMessageLimit = 1` | [4.J](README.md#j-bridge-xử-lý-song-song--mất-thứ-tự) |
| `… current state is Stable` khi reset | Group còn consumer chạy | Dừng hết consumer | [4.K](README.md#k-reset-offset-khi-group-đang-chạy) |
| Host khởi động treo | `Consume()` là hàm chặn | Chạy vòng lặp trên thread riêng | [4.L](README.md#l-consume-là-hàm-chặn) |
| Producer `NotEnoughReplicas` | ISR < `min.insync.replicas` | Kiểm broker / replica | — |

## 19. Câu hỏi phỏng vấn

1. **Kafka khác RabbitMQ thế nào?** RabbitMQ là queue — ack xong xóa, broker theo dõi từng message, routing / DLQ có sẵn. Kafka là log — giữ theo retention, consumer group tự giữ offset, đọc lại được, song song theo partition. → [1](#1-log-và-queue)
2. **Partition là gì, vì sao cần?** Topic chia thành nhiều log độc lập; là đơn vị song song (mỗi partition một consumer trong group) và đơn vị thứ tự. → [2](#2-topic-partition-offset)
3. **Kafka đảm bảo thứ tự thế nào?** Chỉ trong một partition. Muốn thứ tự theo đối tượng thì dùng id làm key, producer gửi tuần tự cho key đó. → [5](#5-producer-key-partitioner-acks-idempotence)
4. **3 partition, 5 consumer cùng group?** 3 làm việc, 2 ngồi chơi; group khác đọc độc lập. → [6](#6-consumer-group-và-rebalance)
5. **Rebalance là gì, khi nào xảy ra?** Chia lại partition khi consumer vào / ra / sập / xử lý quá `max.poll.interval.ms`. Tắt êm thì nhanh, sập thì chờ `session.timeout.ms` (45 giây). KIP-848 (Kafka 4.0) cho rebalance từng phần do broker điều phối. → [6](#6-consumer-group-và-rebalance)
6. **At-most-once, at-least-once, exactly-once?** Commit trước → có thể mất; commit sau → có thể trùng; exactly-once chỉ trọn vẹn Kafka → Kafka bằng transaction, ra hệ ngoài thì at-least-once + idempotent. → [7](#7-offset-commit-mất-hay-trùng), [8](#8-exactly-once-và-transaction)
7. **Làm consumer idempotent thế nào?** Lưu id đã xử lý (bảng, Inbox) cùng transaction với kết quả, hoặc upsert theo id thay vì cộng dồn. → [7](#7-offset-commit-mất-hay-trùng)
8. **Offset lưu ở đâu? Lag là gì?** Topic nội bộ `__consumer_offsets` (compacted), giá trị = offset kế tiếp cần đọc. Lag = log-end − committed. → [7](#7-offset-commit-mất-hay-trùng)
9. **Đọc lại dữ liệu cũ thế nào?** Group mới với `auto.offset.reset=earliest`, hoặc dừng group rồi `--reset-offsets`; chỉ trong hạn retention. → [7](#7-offset-commit-mất-hay-trùng)
10. **Chọn key thế nào? Hot partition?** Key = đối tượng cần giữ thứ tự (orderId); key quá ít hoặc lệch → một partition gánh hết. → [5](#5-producer-key-partitioner-acks-idempotence)
11. **`acks` và idempotent producer?** `acks=all` chờ mọi bản trong ISR; idempotence gắn số thứ tự để broker bỏ bản gửi lại, không chống trùng giữa hai lần gửi khác nhau. → [5](#5-producer-key-partitioner-acks-idempotence)
12. **Replication, ISR, `min.insync.replicas`?** Mỗi partition có leader + follower; ISR là các bản theo kịp. RF 3 + `min.insync.replicas=2` + `acks=all` → mất 1 broker không mất dữ liệu đã xác nhận. → [4](#4-replication-leader-isr)
13. **Retention khác compaction?** `delete` giữ theo thời gian / dung lượng; `compact` giữ bản mới nhất mỗi key (trạng thái hiện tại). → [3](#3-retention-và-compaction)
14. **Advertised listener là gì? Vì sao Kafka trong Docker hay lỗi kết nối?** Địa chỉ broker tự khai để client kết nối lại sau bootstrap; trong Docker cần listener riêng cho trong network và ngoài host. → [10](#10-kraft-và-listener)
15. **KRaft là gì?** Kafka tự quản metadata bằng Raft, bỏ ZooKeeper (Kafka 4.0 chỉ còn KRaft). → [10](#10-kraft-và-listener)
16. **Đẩy event từ DB sang Kafka không mất, không ghi hai nơi?** Outbox cùng transaction rồi relay (hoặc Debezium CDC); TicketHub: outbox → RabbitMQ → bridge → Kafka, at-least-once. → [14](#14-tickethub-outbox--rabbitmq--bridge--kafka)
17. **Retry và DLQ trong Kafka?** Không có sẵn: retry ngắn trong vòng lặp, lỗi lâu → topic retry, lỗi hẳn → dead-letter topic; đổi lại mất thứ tự theo key. → [9](#9-retry-và-dead-letter-topic)
18. **Khi nào chọn Kafka thay RabbitMQ?** Nhiều hệ cùng đọc, cần replay / audit, thông lượng lớn, stream processing; giao việc + retry / routing thì RabbitMQ. → [17](#17-kafka-hay-rabbitmq)

## 20. Nguồn

- Apache Kafka — Documentation (design, configuration 4.0): https://kafka.apache.org/documentation/ · cấu hình: https://kafka.apache.org/40/configuration/producer-configs/, https://kafka.apache.org/40/configuration/consumer-configs/, https://kafka.apache.org/40/configuration/topic-level-configs/
- ZooKeeper → KRaft (Kafka 4.0): https://kafka.apache.org/40/getting-started/zk2kraft/
- KIP-848 — giao thức consumer group mới: https://cwiki.apache.org/confluence/display/KAFKA/KIP-848%3A+The+Next+Generation+of+the+Consumer+Rebalance+Protocol
- librdkafka — cấu hình và mặc định: https://github.com/confluentinc/librdkafka/blob/master/CONFIGURATION.md · CHANGELOG (KIP-848 GA ở 2.12): https://github.com/confluentinc/librdkafka/blob/master/CHANGELOG.md
- Confluent.Kafka (.NET client): https://github.com/confluentinc/confluent-kafka-dotnet
- Image Docker chính thức: https://hub.docker.com/r/apache/kafka
