# Microservices — Kafka — Sổ tay tra cứu (Mục 30)

> Ôn nhanh: lý thuyết ngắn, cú pháp, ví dụ, sơ đồ. Bài học chi tiết và kết quả chạy thật: [README.md](README.md). Code thật: `D:\MyData\MyProjects\TicketHub` (`compose.yaml` service `kafka`, `src/TicketHub.Api/Kafka/`, `src/Services/Analytics/TicketHub.Analytics/`).
>
> Phiên bản: .NET 10 · Kafka 4.3.1 (image `apache/kafka`, KRaft) · Confluent.Kafka 2.16.0 (librdkafka) · MassTransit.RabbitMQ 8.5.12.

## Mục lục

- [1. Kafka là log, RabbitMQ là queue](#1-kafka-là-log-rabbitmq-là-queue)
- [2. Topic, partition, offset](#2-topic-partition-offset)
- [3. Producer và key](#3-producer-và-key)
- [4. Consumer group và rebalance](#4-consumer-group-và-rebalance)
- [5. Offset commit: mất hay trùng](#5-offset-commit-mất-hay-trùng)
- [6. Replay, lag, reset offset](#6-replay-lag-reset-offset)
- [7. KRaft và listener](#7-kraft-và-listener)
- [8. Compose cho một node Kafka](#8-compose-cho-một-node-kafka)
- [9. Producer bằng Confluent.Kafka](#9-producer-bằng-confluentkafka)
- [10. Consumer bằng Confluent.Kafka](#10-consumer-bằng-confluentkafka)
- [11. TicketHub: outbox → RabbitMQ → bridge → Kafka](#11-tickethub-outbox--rabbitmq--bridge--kafka)
- [12. Lệnh CLI hay dùng](#12-lệnh-cli-hay-dùng)
- [13. Kafka hay RabbitMQ](#13-kafka-hay-rabbitmq)
- [14. Bẫy hay gặp](#14-bẫy-hay-gặp)
- [15. Câu hỏi phỏng vấn hay gặp](#15-câu-hỏi-phỏng-vấn-hay-gặp)

---

## 1. Kafka là log, RabbitMQ là queue

- **Queue (RabbitMQ):** consumer ack → message **bị xóa**. Broker theo dõi từng message (ack, giao lại, `_error`).
- **Log (Kafka):** message **ghi nối đuôi** trên đĩa và **giữ theo retention** (mặc định 7 ngày) dù đã đọc hay chưa. Broker không theo dõi từng message — consumer tự nhớ **offset** đã đọc tới đâu.
- Hệ quả: nhiều hệ cùng đọc một dữ liệu, **đọc lại** (replay) được; đổi lại phải tự làm retry / DLQ / lọc trùng.

| | RabbitMQ | Kafka |
|---|---|---|
| Sau khi xử lý | xóa | còn tới hết retention |
| Ai nhớ vị trí | broker (ack) | consumer group (offset) |
| Nhiều bên nhận | mỗi bên một queue | mỗi bên một group |
| Đọc lại | không | có |
| Thứ tự | theo queue | trong từng partition |
| Song song | thêm consumer | thêm partition |

→ README [2.A](README.md#a-kafka-là-một-cái-log-không-phải-hàng-đợi)

## 2. Topic, partition, offset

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

- **Topic** = tên luồng; **partition** = log độc lập có thứ tự; **offset** = số thứ tự **trong một partition**.
- Định danh một message: **(topic, partition, offset)**.
- Thứ tự chỉ có **trong một partition**; consumer đọc hết partition này rồi mới tới partition khác.
- Ví dụ thật (bước 2): 5 key A–E vào 3 partition → `D` p0, `A B C E` p1, p2 trống → ít key thì lệch.

→ README [2.B](README.md#b-topic-partition-offset)

## 3. Producer và key

- Có key → `partition = hash(key) % N` → **cùng key cùng partition → giữ thứ tự** cho key đó.
- Không key → "sticky": dồn cả lô vào **một** partition ngẫu nhiên rồi đổi (bước 2: 6 message không key vào cùng một partition).
- Hàm băm: Java / CLI = **murmur2**; Confluent.Kafka mặc định = **CRC32** (`consistent_random`) → đặt `Partitioner = Partitioner.Murmur2Random` khi trộn ngôn ngữ.
- Tăng số partition → `% N` đổi → key đổi partition → mất thứ tự giai đoạn chuyển. **Không giảm** được partition.
- `Acks.All` + `EnableIdempotence = true`: broker ghi xong mới báo; gửi lại do lỗi mạng không sinh bản trùng (chỉ trong **một** lần `ProduceAsync`).

→ README [2.C](README.md#c-producer-key-quyết-định-partition)

## 4. Consumer group và rebalance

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

- Cùng `GroupId` → **chia nhau** partition; mỗi partition **một** consumer trong group.
- Consumer > partition → phần dư nhận `[]` (ngồi chơi). Song song tối đa = số partition.
- Group khác nhau **độc lập**, mỗi group đọc đủ mọi message.
- **Rebalance** khi có consumer vào / ra: `Close()` (Ctrl+C) → chia lại sau ~3–4 giây; process **sập** → chờ `session.timeout.ms` = **45 giây**.
- Xử lý một message lâu hơn `max.poll.interval.ms` (5 phút) → bị đá khỏi group.

→ README [2.D](README.md#d-consumer-group)

## 5. Offset commit: mất hay trùng

```mermaid
sequenceDiagram
    participant C as Consumer
    participant K as Kafka
    Note over C,K: AfterProcess (at-least-once)
    C->>K: Consume offset 5
    C->>C: Process
    C--xC: sập trước Commit
    C->>K: chạy lại → Consume offset 5 lần nữa (TRÙNG)
    Note over C,K: BeforeProcess (at-most-once)
    C->>K: Consume offset 6
    C->>K: Commit (lưu 7)
    C--xC: sập trước Process
    C->>K: chạy lại → đọc từ 7 (offset 6 MẤT)
```

| Thứ tự | Sập giữa chừng | Ngữ nghĩa |
|---|---|---|
| Commit → Process | mất | at-most-once |
| Process → Commit | trùng | at-least-once |
| Auto commit (mặc định) | tùy lúc | khó đoán |

- Chọn **at-least-once + consumer idempotent** (nhớ id đã xử lý, hoặc ghi đè theo id thay vì cộng dồn).
- Giá trị commit = **offset kế tiếp cần đọc** (`Commit(result)` của offset 7 lưu 8).
- `AutoOffsetReset = Earliest` chỉ dùng khi group **chưa có** offset; mặc định `Latest`.

→ README [2.E](README.md#e-offset-commit--mất-hay-trùng)

## 6. Replay, lag, reset offset

- **Replay**: group mới + `Earliest` → đọc lại từ đầu; hoặc reset offset của group cũ.
- **Lag** = `LOG-END-OFFSET − CURRENT-OFFSET` → số message group còn nợ; chỉ số cần cảnh báo.
- Reset chỉ khi group **không có consumer nào chạy** (không thì `group ... is inactive, but the current state is Stable`).

```powershell
$kb = "/opt/kafka/bin"
docker compose exec kafka $kb/kafka-consumer-groups.sh --bootstrap-server localhost:9092 --describe --group analytics
docker compose exec kafka $kb/kafka-consumer-groups.sh --bootstrap-server localhost:9092 --group analytics --topic order-confirmed --reset-offsets --to-earliest --dry-run
docker compose exec kafka $kb/kafka-consumer-groups.sh --bootstrap-server localhost:9092 --group analytics --topic order-confirmed --reset-offsets --to-earliest --execute
```

```
GROUP     TOPIC           PARTITION CURRENT-OFFSET LOG-END-OFFSET LAG
analytics order-confirmed 0         3              4              1
analytics order-confirmed 1         2              7              5
analytics order-confirmed 2         3              4              1
```

Khác: `--to-latest`, `--to-offset N`, `--shift-by -5`, `--to-datetime 2026-12-10T00:00:00.000`.

→ README [3.B bước 5, 8](README.md#b-các-bước)

## 7. KRaft và listener

- **KRaft** (Kafka 4.x): metadata nằm trong Kafka (`__cluster_metadata`), không còn ZooKeeper. Lab một node = `broker,controller`.
- Client: **bootstrap** để hỏi metadata → broker trả **advertised listener** → client **kết nối lại theo địa chỉ đó**.
- Mỗi "mặt mạng" một listener:

| Listener | Nghe | Quảng bá | Ai dùng |
|---|---|---|---|
| INTERNAL | `:19092` | `kafka:19092` | container trong compose (api) |
| EXTERNAL | `:9092` | `localhost:9092` | máy host (Analytics, CLI) |
| CONTROLLER | `:9093` | — | KRaft |

- Advertised sai / trống host → bootstrap thông nhưng sau đó `Failed to resolve '<id-container>:9092'` hoặc treo `Timed out waiting for a node assignment`.

→ README [2.F](README.md#f-kraft-và-listener--vì-sao-cấu-hình-compose-dài)

## 8. Compose cho một node Kafka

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
- Đặt biến môi trường `KAFKA_*` là image **bỏ** `server.properties` mặc định → phải khai đủ.
- Một broker → các topic nội bộ replication factor 1.

## 9. Producer bằng Confluent.Kafka

```csharp
// Singleton: thread-safe, giữ kết nối
services.AddSingleton(_ => new ProducerBuilder<string, string>(new ProducerConfig
{
    BootstrapServers = "kafka:19092",
    Acks = Acks.All,
    EnableIdempotence = true,
    Partitioner = Partitioner.Murmur2Random
}).Build());

var result = await producer.ProduceAsync("order-confirmed", new Message<string, string>
{
    Key = message.OrderId.ToString(),
    Value = JsonSerializer.Serialize(message, JsonSerializerOptions.Web)
}, cancellationToken);
// result.Partition.Value, result.Offset.Value
```

- `ProduceAsync` chờ broker ghi xong. Broker chết → librdkafka **tự thử lại** tới `message.timeout.ms` (5 phút) rồi mới ném lỗi.
- `Produce(..., handler)` (không await) nhanh hơn nhưng phải `Flush()` trước khi tắt.

## 10. Consumer bằng Confluent.Kafka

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
finally { consumer.Close(); }                // rời group ngay
```

- Trong `BackgroundService`: chạy vòng lặp trên thread riêng (`Task.Factory.StartNew(..., TaskCreationOptions.LongRunning)`), không chặn host lúc khởi động.
- Nhiều bản cùng `GroupId` = scale ngang; khác `GroupId` = hệ độc lập.

## 11. TicketHub: outbox → RabbitMQ → bridge → Kafka

```mermaid
flowchart LR
    Pay[PaymentSucceededHandler] -->|cùng transaction| OB[(outbox_message)]
    OB --> X{{exchange OrderConfirmedEvent}}
    X --> Q1[queue order-confirmed] --> N[Notification: email]
    X --> Q2[queue order-confirmed-kafka-bridge] --> B[OrderConfirmedKafkaBridge]
    B -->|key = orderId| K[(topic order-confirmed)]
    K --> A[Analytics: group analytics]
```

- Không gọi Kafka trong transaction thanh toán (ghi hai nơi). Bridge `await ProduceAsync` xong mới ack RabbitMQ → **at-least-once**.
- Kafka tắt → message nằm **unacked** trong queue bridge, Kafka lên lại thì ghi tiếp; email không bị ảnh hưởng.
- Trùng: cùng đơn phát 2 lần → Notification gửi **1** email (`email_log`), Kafka giữ **2** message, Analytics cộng 2 lần (chưa idempotent).
- Bridge xử lý song song → thứ tự ghi khác thứ tự queue; cần thứ tự thì `ConcurrentMessageLimit = 1`.
- Ngoài đời: Kafka Connect (RabbitMQ source), Debezium đọc outbox từ WAL (CDC).

→ README [2.G](README.md#g-đưa-event-của-tickethub-sang-kafka-mà-không-phá-outbox)

## 12. Lệnh CLI hay dùng

```powershell
$kb = "/opt/kafka/bin"   # trong container apache/kafka
# topic
docker compose exec kafka $kb/kafka-topics.sh --bootstrap-server localhost:9092 --create --topic demo --partitions 3
docker compose exec kafka $kb/kafka-topics.sh --bootstrap-server localhost:9092 --describe --topic demo
docker compose exec kafka $kb/kafka-topics.sh --bootstrap-server localhost:9092 --list
docker compose exec kafka $kb/kafka-get-offsets.sh --bootstrap-server localhost:9092 --topic demo
# gửi có key — printf TRONG container (pipe từ PowerShell chèn BOM)
docker compose exec kafka sh -c "printf 'A:a1\nB:b1\n' | $kb/kafka-console-producer.sh --bootstrap-server localhost:9092 --topic demo --reader-property parse.key=true --reader-property key.separator=:"
# đọc từ đầu, in partition / offset / key
docker compose exec kafka sh -c "$kb/kafka-console-consumer.sh --bootstrap-server localhost:9092 --topic demo --from-beginning --formatter-property print.partition=true --formatter-property print.offset=true --formatter-property print.key=true --timeout-ms 5000 2>/dev/null"
# group
docker compose exec kafka $kb/kafka-consumer-groups.sh --bootstrap-server localhost:9092 --list
docker compose exec kafka $kb/kafka-consumer-groups.sh --bootstrap-server localhost:9092 --describe --group analytics --members
```

- Kafka 4.3: `--property` đã cũ → `--reader-property` (producer) / `--formatter-property` (consumer).
- `kafka-console-consumer` không `--group` → tự tạo group tạm `console-consumer-<số>`.

## 13. Kafka hay RabbitMQ

| Chọn RabbitMQ | Chọn Kafka |
|---|---|
| Giao **việc** cho một bên (gửi email, xử lý đơn) | Ghi **sự thật** cho nhiều hệ đọc, kể cả hệ sau này |
| Routing linh hoạt, retry, delay, DLQ có sẵn | Replay, audit, dựng lại dữ liệu |
| Ít message, vận hành đơn giản | Thông lượng rất lớn, thứ tự theo key, stream processing |

TicketHub: email ở RabbitMQ, phân tích doanh thu ở Kafka. → README [2.H](README.md#h-khi-nào-chọn-kafka-khi-nào-rabbitmq)

## 14. Bẫy hay gặp

| Bẫy | Triệu chứng | Sửa | README |
|---|---|---|---|
| Advertised sai / api dùng `localhost` | treo, `Failed to resolve`, `Timed out waiting for a node assignment` | mỗi mạng một listener; api `kafka:19092` | [4.A](README.md#a-advertised-listener-sai--api-dùng-localhost9092) |
| Topic tự tạo | `UNKNOWN_TOPIC_OR_PARTITION` (recoverable), topic 1 partition | tạo topic trước, tắt auto create | [4.B](README.md#b-topic-tự-tạo-với-1-partition) |
| Tăng partition | key đổi partition | chọn số partition từ đầu | [4.C](README.md#c-tăng-partition-sau-khi-đã-có-dữ-liệu) |
| .NET vs Java hash | cùng key khác partition | `Murmur2Random` | [4.D](README.md#d-producer-khác-ngôn-ngữ--cùng-key-khác-partition) |
| Pipe PowerShell | BOM trong key | `printf` trong container | [4.E](README.md#e-pipe-từ-powershell-vào-docker-exec--i--bom-trong-key) |
| Process sập | group đứng 45 giây | `Close()` trong `finally` | [4.F](README.md#f-giết-process-thay-vì-tắt-êm--group-đứng-45-giây) |
| Thừa consumer | nhận `[]` | thêm partition | [4.G](README.md#g-thêm-consumer-mà-không-thêm-partition) |
| Auto commit / commit trước | mất message | commit sau khi xử lý | [4.H](README.md#h-auto-commit--commit-trước-khi-xử-lý--mất-message) |
| At-least-once | cộng trùng | consumer idempotent | [4.I](README.md#i-at-least-once-nghĩa-là-có-trùng) |
| Bridge song song | thứ tự đảo | `ConcurrentMessageLimit = 1` | [4.J](README.md#j-bridge-xử-lý-song-song--mất-thứ-tự) |
| Reset khi đang chạy | `... current state is Stable` | dừng hết consumer | [4.K](README.md#k-reset-offset-khi-group-đang-chạy) |
| `Consume()` chặn | host khởi động treo | thread riêng | [4.L](README.md#l-consume-là-hàm-chặn) |

## 15. Câu hỏi phỏng vấn hay gặp

1. **Kafka khác RabbitMQ thế nào?** RabbitMQ là queue — ack xong xóa, broker theo dõi từng message, routing / DLQ có sẵn. Kafka là log — message giữ theo retention, consumer group tự giữ offset, đọc lại được, song song theo partition. → [1](#1-kafka-là-log-rabbitmq-là-queue)
2. **Partition là gì, vì sao cần?** Topic chia thành nhiều log độc lập; là đơn vị song song (mỗi partition một consumer trong group) và đơn vị thứ tự. → [2](#2-topic-partition-offset)
3. **Kafka đảm bảo thứ tự thế nào?** Chỉ trong một partition. Muốn thứ tự theo đối tượng thì dùng id làm key, producer gửi tuần tự cho key đó. → [3](#3-producer-và-key)
4. **Consumer group hoạt động ra sao? 3 partition, 5 consumer?** Cùng group chia nhau partition, mỗi partition một consumer → 3 làm việc, 2 ngồi chơi; group khác đọc độc lập. → [4](#4-consumer-group-và-rebalance)
5. **Rebalance là gì, khi nào xảy ra?** Chia lại partition khi consumer vào / ra / sập / xử lý quá `max.poll.interval.ms`. Tắt êm thì nhanh, sập thì chờ session timeout (45 giây). → [4](#4-consumer-group-và-rebalance)
6. **At-most-once, at-least-once, exactly-once?** Commit trước → có thể mất; commit sau → có thể trùng; exactly-once chỉ trọn vẹn Kafka → Kafka bằng transaction, ra hệ ngoài thì at-least-once + idempotent. → [5](#5-offset-commit-mất-hay-trùng)
7. **Làm consumer idempotent thế nào?** Lưu id đã xử lý (bảng, Redis set, Inbox) cùng transaction với kết quả, hoặc ghi đè / upsert theo id thay vì cộng dồn. → [5](#5-offset-commit-mất-hay-trùng)
8. **Offset được lưu ở đâu? Lag là gì?** Topic nội bộ `__consumer_offsets`, giá trị = offset kế tiếp cần đọc. Lag = log-end − committed, đo độ trễ của group. → [6](#6-replay-lag-reset-offset)
9. **Đọc lại dữ liệu cũ thế nào?** Group mới với `auto.offset.reset=earliest`, hoặc dừng group rồi `--reset-offsets --to-earliest / --to-datetime`; chỉ trong hạn retention. → [6](#6-replay-lag-reset-offset)
10. **Chọn key thế nào? Hot partition?** Key = đối tượng cần giữ thứ tự (orderId, customerId); key quá ít hoặc lệch (một khách cực lớn) → một partition gánh hết. → [3](#3-producer-và-key)
11. **`acks` và idempotent producer?** `acks=0/1/all` — all chờ mọi bản sao đồng bộ ghi; idempotence gắn số thứ tự để broker bỏ bản gửi lại, không chống trùng giữa hai lần gửi khác nhau. → [9](#9-producer-bằng-confluentkafka)
12. **Advertised listener là gì? Vì sao Kafka trong Docker hay lỗi kết nối?** Địa chỉ broker tự khai cho client kết nối lại sau bootstrap; trong Docker cần listener riêng cho trong network và ngoài host. → [7](#7-kraft-và-listener)
13. **KRaft là gì?** Kafka tự quản metadata bằng Raft, bỏ ZooKeeper (bắt buộc từ Kafka 4.0). → [7](#7-kraft-và-listener)
14. **Đẩy event từ DB sang Kafka không mất, không ghi hai nơi?** Outbox trong cùng transaction rồi relay (hoặc Debezium CDC đọc WAL); TicketHub: outbox → RabbitMQ → bridge → Kafka, at-least-once. → [11](#11-tickethub-outbox--rabbitmq--bridge--kafka)
15. **Khi nào chọn Kafka thay RabbitMQ?** Nhiều hệ cùng đọc, cần replay / audit, thông lượng lớn, stream processing; còn giao việc + retry / routing thì RabbitMQ. → [13](#13-kafka-hay-rabbitmq)
