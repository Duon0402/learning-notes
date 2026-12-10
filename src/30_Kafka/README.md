# Mục 30: Microservices — Kafka

> Roadmap: [roadmap.sh/aspnet-core](https://roadmap.sh/aspnet-core) → Microservices · Message Brokers (Kafka) · Kế hoạch TECH: buổi #111
>
> **Trạng thái:** xong (buổi 111).
>
> Làm trên **TicketHub** (repo [TicketHub](https://github.com/Duon0402/TicketHub)): Kafka **4.3.1** (image `apache/kafka`, chế độ KRaft — không ZooKeeper) là service `kafka` trong `compose.yaml`; cầu nối RabbitMQ → Kafka (`OrderConfirmedKafkaBridge`) trong TicketHub.Api; service mới **TicketHub.Analytics** (Worker) đọc topic `order-confirmed`. Thư viện .NET: **Confluent.Kafka 2.16.0** (client chính thức, bọc librdkafka). Kết quả "đã thử" chạy trên bản sao TicketHub (cổng 5290–5396) rồi chạy lại trên stack thật, 10/12/2026. #56 mới có Kafka ở mức khái niệm (mô phỏng `MiniLog` trong bộ nhớ) — buổi này là Kafka thật.
>
> Tra nhanh: [CHEATSHEET.md](CHEATSHEET.md)

---

## 1. Mục tiêu bài học (Why & What)

- Chạy Kafka thật (một node KRaft trong Docker), hiểu **topic → partition → offset** và vì sao Kafka là **log giữ lại** chứ không phải queue xóa sau khi nhận.
- TicketHub đẩy `OrderConfirmedEvent` sang topic `order-confirmed` **không phá Outbox của #68**: outbox → RabbitMQ (như cũ) → **cầu nối** → Kafka.
- Service mới **TicketHub.Analytics** đọc topic bằng consumer group `analytics`, cộng doanh thu theo sự kiện.
- Thử tận tay: cùng key giữ thứ tự, số consumer vượt số partition, group mới đọc lại từ đầu (replay), lưu offset trước / sau khi xử lý (mất message hay xử lý trùng), lag.
- Chốt được **khi nào chọn Kafka, khi nào RabbitMQ**.

---

## 2. Bản chất kỹ thuật & Cơ chế bên dưới (Under the Hood)

### A. Kafka là một cái log, không phải hàng đợi

RabbitMQ (#64–65): message vào **queue**, consumer nhận + ack → message **bị xóa**. Mỗi bên muốn nhận phải có queue riêng, message chỉ tồn tại tới khi được xử lý.

Kafka: message được **ghi nối vào cuối** một file log trên đĩa của broker và **giữ lại theo thời gian** (mặc định 7 ngày — `retention.ms`), **dù đã có ai đọc hay chưa**. Consumer không "lấy đi" message — nó chỉ **nhớ mình đã đọc tới vị trí nào** (offset). Vì vậy:

- Nhiều hệ khác nhau đọc **cùng một dữ liệu** mà không cần copy ra nhiều queue.
- Đọc lại quá khứ (**replay**) được: hệ mới ra đời vẫn dựng lại được dữ liệu từ đầu; sửa bug xử lý rồi chạy lại.
- Cái giá: broker không theo dõi từng message (không ack từng cái, không dead-letter queue sẵn, không định tuyến theo routing key) — phần đó consumer tự lo.

| | RabbitMQ (queue) | Kafka (log) |
|---|---|---|
| Sau khi xử lý | message bị xóa | message **còn nguyên** tới hết hạn retention |
| Ai nhớ đã đọc tới đâu | broker (ack từng message) | **consumer group** (lưu offset) |
| Nhiều bên cùng nhận | mỗi bên một queue (fanout exchange) | mỗi bên một **group**, cùng đọc một topic |
| Đọc lại quá khứ | không | được — lùi offset hoặc group mới |
| Thứ tự | theo queue (mất khi nhiều consumer song song) | **trong từng partition** |
| Song song hóa | thêm consumer vào queue (competing consumers) | thêm **partition** (giới hạn cứng) |
| Định tuyến, retry, DLQ | có sẵn (exchange, routing key, `_error`) | tự làm (topic retry, DLQ là topic riêng) |
| Thông lượng | chục nghìn msg/s | trăm nghìn – triệu msg/s (ghi tuần tự, gom lô) |

### B. Topic, partition, offset

```mermaid
flowchart LR
    P[Producer<br/>key = orderId] -->|hash key % 3| T
    subgraph T[Topic order-confirmed]
        P0["Partition 0: [0][1][2][3] →"]
        P1["Partition 1: [0][1] →"]
        P2["Partition 2: [0][1][2] →"]
    end
```

- **Topic**: tên luồng dữ liệu (`order-confirmed`), giống "bảng" nhưng chỉ ghi thêm.
- **Partition**: topic chia thành N log độc lập. Mỗi partition là một dãy có thứ tự; message mới luôn ghi vào cuối.
- **Offset**: số thứ tự của message **trong một partition** (0, 1, 2…). Offset 5 ở partition 0 và offset 5 ở partition 1 là hai message khác nhau → muốn chỉ đích danh một message phải nói **(topic, partition, offset)**.
- Thứ tự chỉ được đảm bảo **trong một partition**. Giữa các partition không có thứ tự chung.
- Số partition là **đơn vị song song hóa**: một group đọc nhanh nhất là mỗi partition một consumer.

### C. Producer: key quyết định partition

- Message gồm **key** (có thể rỗng), **value** (byte — ở đây chuỗi JSON), header, timestamp.
- Có key → partition = `hash(key) % số partition` (murmur2). **Cùng key → luôn cùng partition → giữ thứ tự** cho key đó (mọi event của một đơn đi theo đúng thứ tự).
- Không key → client tự rải (gom một lô vào một partition rồi mới đổi — "sticky"), không có thứ tự theo đối tượng nào.
- Hàm băm **khác nhau giữa các client**: Java (và lệnh CLI) dùng murmur2, librdkafka / Confluent.Kafka mặc định dùng CRC32 (`consistent_random`) → cùng key, hai producer khác ngôn ngữ ghi vào **hai partition khác nhau**. TicketHub đặt `Partitioner = Murmur2Random` để khớp Java.
- **Tăng số partition sau khi đã có dữ liệu** → `% số partition` đổi → key cũ có thể rơi sang partition khác → mất thứ tự cho key đó trong giai đoạn chuyển. Chọn số partition từ đầu.
- `acks=all`: broker chỉ báo thành công khi mọi bản sao đồng bộ đã ghi. `EnableIdempotence=true`: producer tự gửi lại (mạng lỗi) mà không sinh bản trùng trong log. Bật idempotence thì client tự buộc `acks=all`; TicketHub vẫn ghi cả hai cho dễ đọc.
- `ProduceAsync` chờ broker báo lại (**delivery report**) → biết message nằm ở partition nào, offset nào.

### D. Consumer group

```mermaid
flowchart LR
    subgraph T[order-confirmed]
        P0[Partition 0]
        P1[Partition 1]
        P2[Partition 2]
    end
    subgraph G1[group analytics]
        C1[consumer 1]
        C2[consumer 2]
    end
    subgraph G2[group analytics-replay]
        C3[consumer 1]
    end
    P0 --> C1
    P1 --> C1
    P2 --> C2
    P0 --> C3
    P1 --> C3
    P2 --> C3
```

- Các consumer cùng `GroupId` **chia nhau** các partition: mỗi partition chỉ thuộc **một** consumer trong group tại một thời điểm → trong group không ai xử lý trùng, thứ tự trong partition được giữ.
- Consumer nhiều hơn partition → phần dư **ngồi chơi** (không có partition nào để nhận). 3 partition thì tối đa 3 consumer làm việc.
- Group khác nhau **độc lập hoàn toàn**: mỗi group có offset riêng, cùng đọc đủ mọi message (tương đương mỗi bên một queue trong RabbitMQ).
- **Rebalance**: consumer vào / ra group (khởi động, tắt, sập, xử lý quá lâu không gọi `Consume`) → broker (group coordinator) chia lại partition. Consumer tắt êm (`Close()`) báo rời group ngay; consumer sập thì broker phải chờ hết **session timeout** (mặc định 45 giây) mới biết.

### E. Offset commit — mất hay trùng

Consumer đọc xong phải **lưu offset** (commit) vào topic nội bộ `__consumer_offsets`, để lần sau (hoặc consumer khác sau rebalance) đọc tiếp từ đó. Lưu lúc nào quyết định ngữ nghĩa:

| Cách | Sập giữa lúc xử lý thì | Gọi là |
|---|---|---|
| Commit **trước** rồi mới xử lý | offset đã qua → message **mất** (không ai xử lý lại) | at-most-once (nhiều nhất một lần) |
| Xử lý xong **rồi mới** commit | offset chưa lưu → khởi động lại đọc lại → **xử lý trùng** | at-least-once (ít nhất một lần) |
| Auto commit (mặc định của Kafka) | commit định kỳ 5 giây ở nền theo vị trí đã **đọc** — tùy lúc sập mà mất hoặc trùng | khó đoán |

- Thực tế chọn **at-least-once + consumer idempotent** (như Inbox / `email_log` của #68 — nhớ id đã xử lý). "Exactly-once" của Kafka chỉ trọn vẹn khi đọc Kafka → ghi Kafka trong transaction; ghi ra DB / gửi email thì vẫn phải tự idempotent.
- Giá trị được lưu là **offset kế tiếp cần đọc**: `Commit(result)` của message offset 7 lưu **8** — vì vậy `CURRENT-OFFSET` trong `kafka-consumer-groups --describe` = offset cuối đã xử lý + 1 (đọc offset 0, 1 xong → `CURRENT-OFFSET 2`).
- `AutoOffsetReset = Earliest`: group **chưa có** offset đã lưu thì bắt đầu từ đầu topic (mặc định `Latest` — chỉ đọc message mới, bỏ qua lịch sử). Group đã có offset thì cấu hình này không có tác dụng.
- **Lag** = offset cuối của partition − offset group đã commit = số message group còn nợ. Chỉ số quan trọng nhất khi vận hành consumer.

### F. KRaft và listener — vì sao cấu hình compose dài

- Kafka cũ cần thêm cụm **ZooKeeper** giữ metadata. Từ Kafka 4.0 chỉ còn **KRaft**: metadata nằm trong chính Kafka (topic nội bộ `__cluster_metadata`), node đóng vai `controller`. Lab một node: vừa `broker` vừa `controller`.
- Client kết nối theo hai bước: (1) gọi tới **bootstrap server** bất kỳ để hỏi metadata; (2) broker trả về **advertised listener** (địa chỉ broker tự khai) và client **kết nối lại theo địa chỉ đó** cho mọi lần đọc / ghi.
- Vì vậy một broker có nhiều "mặt": container khác trong network phải thấy `kafka:19092`, máy host thấy `localhost:9092`. Mỗi mặt là một **listener**; mỗi listener một advertised address. Khai sai advertised → bootstrap vẫn thông, nhưng sau đó client đi tìm một địa chỉ không tới được → treo tới timeout.

| Listener | Nghe ở | Quảng bá | Ai dùng |
|---|---|---|---|
| `INTERNAL` | `:19092` | `kafka:19092` | TicketHub.Api trong compose, broker ↔ broker |
| `EXTERNAL` | `:9092` (mở `9092:9092`) | `localhost:9092` | Analytics `dotnet run`, lệnh CLI |
| `CONTROLLER` | `:9093` | — | KRaft nội bộ |

### G. Đưa event của TicketHub sang Kafka mà không phá Outbox

`OrderConfirmed` được phát **trong** transaction của `PaymentSucceededHandler` (trước `SaveChanges`). Gọi Kafka ngay ở đó là **ghi hai nơi** (dual write — bài học #68): Kafka nhận rồi mà `SaveChanges` lỗi → topic có đơn chưa từng xác nhận; Kafka sập → thanh toán lỗi theo.

TicketHub đã có đường an toàn: Outbox → RabbitMQ. Buổi này thêm một **cầu nối** (bridge) — một consumer MassTransit trong TicketHub.Api nhận `OrderConfirmedEvent` từ queue riêng `order-confirmed-kafka-bridge` rồi `ProduceAsync` vào Kafka, Kafka báo ghi xong mới ack RabbitMQ:

```mermaid
flowchart LR
    Pay[PaymentSucceededHandler] -->|cùng transaction| OB[(booking.outbox_message)]
    OB -->|delivery service| X{{exchange OrderConfirmedEvent}}
    X --> Q1[queue order-confirmed<br/>Notification]
    X --> Q2[queue order-confirmed-kafka-bridge]
    Q2 --> B[OrderConfirmedKafkaBridge<br/>TicketHub.Api]
    B -->|key = orderId| K[(topic order-confirmed)]
    K --> A1[Analytics<br/>group analytics]
    K --> A2[... group khác<br/>đọc lại từ đầu]
```

- Lỗi Kafka → bridge ném lỗi → MassTransit retry (1s, 5s, 15s) rồi đưa vào `_error` → không mất, thanh toán không bị ảnh hưởng.
- Bridge sập **sau** khi Kafka ghi nhưng **trước** khi ack RabbitMQ → RabbitMQ giao lại → topic có **bản trùng** (cùng key = orderId). Đây là at-least-once — Analytics phải chịu được trùng.
- Ngoài đời: cùng ý tưởng nhưng làm bằng công cụ — **Kafka Connect** (connector RabbitMQ source), hoặc **Debezium** đọc thẳng bảng outbox từ WAL của Postgres (CDC) đẩy vào Kafka. Hệ chỉ dùng Kafka thì relay của outbox produce thẳng vào Kafka.

### H. Khi nào chọn Kafka, khi nào RabbitMQ

| Chọn **RabbitMQ** khi | Chọn **Kafka** khi |
|---|---|
| Giao **việc** cho một bên làm (gửi email, xử lý đơn) — xong là thôi | Ghi **sự thật đã xảy ra** để nhiều hệ cùng đọc, kể cả hệ chưa ra đời |
| Cần định tuyến linh hoạt (routing key, topic exchange, header) | Cần **đọc lại** (replay), dựng lại dữ liệu, audit |
| Cần retry / delay / DLQ / ưu tiên có sẵn | Thông lượng rất lớn (log, clickstream, IoT, CDC) |
| Ít message, hệ nhỏ, vận hành đơn giản | Cần **thứ tự theo key** ở quy mô lớn, xử lý luồng (Kafka Streams, Flink) |

TicketHub: email xác nhận (Notification) **vẫn ở RabbitMQ** — đúng loại "giao việc", cần retry / `_error`. Phân tích doanh thu là "đọc sự thật, có thể đọc lại" → Kafka. Hai thứ sống chung là bình thường.

---

## 3. Code & Kịch Bản Thực Hành (Code & Verify)

> Chuẩn bị: stack compose của TicketHub (`docker compose up -d`). Identity (7026) và FakeGateway (5118) chỉ cần khi thử thanh toán thật (bước 3); các bước khác phát event bằng script `scripts/publish-order-confirmed.ps1` có sẵn từ #65.

### A. Đã tạo sẵn (TicketHub)

- **Viết sẵn:**
  - `compose.yaml`: service `kafka` (image, KRaft, volume `tickethub-kafkadata`, healthcheck), `api` chờ `kafka` healthy.
  - `TicketHub.Api`: package Confluent.Kafka 2.16.0, `Kafka/KafkaOptions.cs`, đăng ký trong `Program.cs` (producer Singleton với `acks=all` + idempotence + murmur2, `AddConsumer<OrderConfirmedKafkaBridge>` kèm retry, `ConfigureEndpoints`). Bridge **chỉ bật khi có** `Kafka:BootstrapServers`: chạy `dotnet run` / test / AppHost không có Kafka vẫn như cũ.
  - Project mới `src/Services/Analytics/TicketHub.Analytics` (Worker, đã thêm vào `TicketHub.slnx`): `Program.cs`, `AnalyticsOptions`, `OrderConfirmedMessage`, `RevenueStats`, `appsettings.json`; trong `OrderConfirmedWorker` có sẵn handler log partition được giao / thu hồi, `Process` (đọc JSON, cộng doanh thu, log `p{partition} @{offset}`), `CrashIfRequested`, `Close()` trong `finally`.
- **Bạn viết:**

| Bước | File | Viết gì |
|---|---|---|
| 1 | `compose.yaml` (service `kafka`) | `KAFKA_LISTENERS`, `KAFKA_ADVERTISED_LISTENERS` |
| 3 | `compose.yaml` (`x-app-env`) | `Kafka__BootstrapServers` cho api |
| 3 | `src/TicketHub.Api/Kafka/OrderConfirmedKafkaBridge.cs` | thân `Consume`: tạo message (key, JSON), `ProduceAsync`, log partition / offset |
| 4 | `OrderConfirmedWorker.cs` | 3 thuộc tính `ConsumerConfig`; vòng lặp `Consume` → `Process` → `Commit` |
| 7 | `OrderConfirmedWorker.cs` | tách thứ tự theo `CommitMode` |

Mọi lệnh chạy ở thư mục gốc **TicketHub** (trừ `dotnet run` của Analytics). Lệnh Kafka CLI nằm trong container, đặt biến một lần cho mỗi terminal:

```powershell
$kb = "/opt/kafka/bin"
```

### B. Các bước

**Bước 1 — Kafka trong compose (tự viết 2 dòng listener).** Đọc mục 2.F.

```powershell
docker compose up -d kafka
docker compose ps kafka                     # chờ (healthy)
docker compose exec kafka $kb/kafka-topics.sh --bootstrap-server localhost:9092 --list
docker volume ls --filter name=tickethub-kafkadata
```

Rồi thử gửi vào một topic **chưa tạo**:

```powershell
docker compose exec kafka sh -c "printf 'hello\n' | $kb/kafka-console-producer.sh --bootstrap-server localhost:9092 --topic demo-auto"
docker compose exec kafka $kb/kafka-topics.sh --bootstrap-server localhost:9092 --describe --topic demo-auto
```

> **Đoán 1:** Gửi vào topic `demo-auto` chưa hề tạo thì lỗi "topic không tồn tại", hay Kafka tự tạo? Nếu tự tạo thì có mấy partition?

<details>
<summary>Đã thử (lab)</summary>

- Cấu hình đúng: container `(healthy)` sau **11 giây**; `--list` rỗng (chỉ có topic nội bộ ẩn); volume `tickethub-kafkadata` được tạo. Thư mục `/var/lib/kafka/data` có sẵn trong image, thuộc `appuser` → gắn volume không lỗi quyền (khác RabbitMQ #109).
- `demo-auto` **được tạo tự động**, `PartitionCount: 1`. Broker mặc định `auto.create.topics.enable=true`, `num.partitions=1` → bẫy 4.B: quên tạo topic thì cả hệ chạy được nhưng chỉ 1 partition, thêm consumer không nhanh hơn.
- Advertised listener sai (lab cố tình quảng bá `localhost:5396` cho EXTERNAL rồi gọi CLI trong container bằng `localhost:9092`): bootstrap thông nhưng lệnh treo **64 giây** rồi `TimeoutException: Timed out waiting for a node assignment. Call: listTopics` — client đã kết nối lại theo địa chỉ được quảng bá, địa chỉ đó trong container không có gì.
</details>

- **Code (lần 1, Claude kiểm):** `KAFKA_LISTENERS: INTERNAL:19092, EXTERNAL:9092, CONTROLLER:9093` và `KAFKA_ADVERTISED_LISTENERS: INTERNAL:19092, EXTERNAL:9092`. Đúng: đủ 3 listener, đúng cổng, advertised chỉ có INTERNAL / EXTERNAL. Sai: (1) thiếu `://` — định dạng là `TÊN://host:cổng` → Kafka không khởi động được: `IllegalArgumentException: Error creating broker listeners from '[INTERNAL:19092, EXTERNAL:9092, CONTROLLER:9093]': Unable to parse INTERNAL:19092 to a broker endpoint` (Claude chạy thử đúng giá trị này); (2) advertised **thiếu host** — chính phần quan trọng nhất: phải là `INTERNAL://kafka:19092,EXTERNAL://localhost:9092` (container khác gọi bằng tên service `kafka`, máy host gọi `localhost`). `KAFKA_LISTENERS` để host trống (`INTERNAL://:19092`) = nghe trên mọi địa chỉ. Dấu cách sau dấu phẩy không sao (đã thử: Kafka tự bỏ).
- **Code (lần 2, Claude kiểm):** đã thêm `://` — `KAFKA_LISTENERS: INTERNAL://:19092, EXTERNAL://:9092, CONTROLLER://:9093` **đúng**. `KAFKA_ADVERTISED_LISTENERS: INTERNAL://:19092, EXTERNAL://:9092` vẫn **trống host**. Claude chạy thử đúng giá trị này: Kafka **khởi động được**, broker tự điền host = **hostname của container** (`3893a7b7cfef:9092 (id: 1 ...)`). Trong container tên đó trỏ về chính nó → healthcheck `(healthy)`, lệnh CLI bước 1–2 đều chạy → lỗi **giấu tới bước 4**: Analytics trên máy Windows bootstrap `localhost` được, rồi đi theo địa chỉ quảng bá → `Failed to resolve '95730f2a630c:9092': No such host is known` · `1/1 brokers are down`, lặp mãi. Host trống chỉ hợp lệ ở `KAFKA_LISTENERS` (nghe mọi địa chỉ); advertised phải là tên **người gọi** dùng được.
- **Bạn đoán:** chưa có thì Kafka tự tạo, 1 partition.
- **Nhận xét:** đúng cả hai. Bổ sung lý do: hai cấu hình **phía broker** — `auto.create.topics.enable=true` và `num.partitions=1` (mặc định). Hệ quả: lỗi gõ tên topic (`order-confirm`) không báo gì mà âm thầm tạo topic mới; topic quên tạo chỉ có 1 partition → về sau thêm consumer không nhanh hơn (bước 6). Production thường tắt auto create và tạo topic bằng script / IaC.
- **Claude đưa đáp án theo yêu cầu:** `KAFKA_ADVERTISED_LISTENERS: INTERNAL://kafka:19092,EXTERNAL://localhost:9092` — `kafka` là tên service (DNS của network compose, api gọi tới), `localhost` vì cổng 9092 của container đã mở ra cổng 9092 của máy Windows.
- **Bạn chạy:** volume `tickethub-kafkadata` Created, container Started; `docker compose ps kafka` → `Up 8 seconds (healthy)`, `0.0.0.0:9092->9092/tcp`; `--list` rỗng (topic nội bộ như `__consumer_offsets` bị ẩn); `docker volume ls` có `tickethub-kafkadata`. Khớp lab.
- **Bạn chạy (demo-auto):** producer in `WARN ... The metadata response from the cluster reported a recoverable issue with correlation id 1 : {demo-auto=UNKNOWN_TOPIC_OR_PARTITION}` rồi vẫn gửi được; `--describe` → `PartitionCount: 1  ReplicationFactor: 1`, `Partition: 0  Leader: 1`. Khớp Đoán 1. Cảnh báo đó chính là **dấu vết của việc tự tạo**: lần hỏi metadata đầu, topic chưa có → broker trả `UNKNOWN_TOPIC_OR_PARTITION` (lỗi "recoverable") **và** tạo topic; producer hỏi lại, thấy partition 0 có leader → gửi. Lab chạy cùng lệnh nhưng không thấy dòng này vì đã cắt bớt output — nếu thấy cảnh báo này trong log service thật là dấu hiệu đang gửi vào topic chưa ai tạo.

**Bước 2 — Topic, key, partition bằng CLI.** Đọc mục 2.B, 2.C.

```powershell
docker compose exec kafka $kb/kafka-topics.sh --bootstrap-server localhost:9092 --create --topic order-confirmed --partitions 3
docker compose exec kafka $kb/kafka-topics.sh --bootstrap-server localhost:9092 --create --topic demo --partitions 3
# 10 message có key (dạng key:value)
docker compose exec kafka sh -c "printf 'A:a1\nB:b1\nC:c1\nA:a2\nB:b2\nC:c2\nA:a3\nA:a4\nD:d1\nE:e1\n' | $kb/kafka-console-producer.sh --bootstrap-server localhost:9092 --topic demo --reader-property parse.key=true --reader-property key.separator=:"
# đọc lại từ đầu, in partition / offset / key; tự thoát sau 5 giây không có message mới
docker compose exec kafka sh -c "$kb/kafka-console-consumer.sh --bootstrap-server localhost:9092 --topic demo --from-beginning --formatter-property print.partition=true --formatter-property print.offset=true --formatter-property print.key=true --timeout-ms 5000 2>/dev/null"
```

> **Đoán 2:** 5 key A–E vào 3 partition — chia đều? Consumer in ra theo đúng thứ tự đã gửi (a1, b1, c1, a2…) không? Các message `A` có giữ thứ tự a1 → a4 không?

Rồi gửi 6 message **không key** và xem offset cuối của từng partition:

```powershell
docker compose exec kafka sh -c "printf 'n1\nn2\nn3\nn4\nn5\nn6\n' | $kb/kafka-console-producer.sh --bootstrap-server localhost:9092 --topic demo"
docker compose exec kafka $kb/kafka-get-offsets.sh --bootstrap-server localhost:9092 --topic demo
```

<details>
<summary>Đã thử (lab)</summary>

```
Partition:0	Offset:0	D	d1
Partition:1	Offset:0	A	a1
Partition:1	Offset:1	B	b1
Partition:1	Offset:2	C	c1
Partition:1	Offset:3	A	a2
...
Partition:1	Offset:7	A	a4
Partition:1	Offset:8	E	e1
```

- **Không chia đều**: A, B, C, E cùng vào partition 1, chỉ D vào 0, partition 2 trống. Ít key thì `hash % 3` dễ dồn lệch — số partition ≠ số key.
- Consumer in **hết partition 0 rồi mới tới partition 1** — không phải thứ tự gửi (d1 gửi thứ 9 mà in đầu tiên). Kafka không có thứ tự giữa các partition.
- Trong partition 1, a1 → a2 → a3 → a4 **đúng thứ tự** — cùng key thì cùng partition, cùng partition thì giữ thứ tự.
- 6 message không key: offset `demo:0:1  demo:1:9  demo:2:6` → **cả 6 vào partition 2** (sticky: gom cả lô vào một partition).
- Kafka 4.3: `--property` vẫn chạy nhưng báo `--property is deprecated ... Use --reader-property instead` (consumer: `--formatter-property`).
- Đừng pipe từ PowerShell (`"A:a1..." | docker compose exec -T kafka ...`): PowerShell chèn **BOM** vào đầu dòng đầu → key đầu thành `\uFEFFA`, băm khác, lab thấy `A` đầu tiên rơi vào partition 0 còn các `A` sau ở partition 1 → bẫy 4.E. Vì vậy dùng `printf` chạy **trong** container.
</details>

- **Bạn đoán:** không chia đều; thứ tự in ra chỉ đúng trong cùng một partition, khác partition thì có thể sai; các message `A` giữ thứ tự.
- **Nhận xét:** đúng cả ba. Bổ sung lý do cho từng ý: (1) partition = `hash(key) % 3` — chỉ 5 key thì gần như chắc chắn lệch, chia đều chỉ đúng **thống kê** khi có rất nhiều key khác nhau (hàng nghìn `orderId`); (2) consumer kéo dữ liệu **theo từng partition** rồi trả ra, nên thường in hết một partition rồi mới sang partition khác — giữa các partition không có thứ tự chung nào để giữ; (3) cùng key → cùng partition → ghi nối đuôi → đọc đúng thứ tự. Lưu ý (3) chỉ đúng khi **một producer gửi tuần tự**; producer gửi song song hoặc gửi lại khi lỗi (không bật idempotence) vẫn có thể đảo.
- **Bạn chạy:** phần có key **giống hệt lab** — `D` ở partition 0; `A, B, C, E` ở partition 1 (offset 0–8), a1 → a2 → a3 → a4 đúng thứ tự; partition 2 trống; in hết partition 0 rồi mới tới 1. Cùng key + cùng hàm băm (murmur2 của client Java) + cùng số partition → cùng kết quả trên mọi máy. 6 message không key: `demo:0:1  demo:1:15  demo:2:0` → **cả 6 vào partition 1** (lab: cả 6 vào partition 2). Sticky: cả lô dồn vào **một** partition, nhưng partition nào là ngẫu nhiên mỗi lần — không key thì không đoán trước được.

**Bước 3 — Cầu nối RabbitMQ → Kafka (tự viết `Consume` + biến môi trường).** Đọc mục 2.G.

```powershell
docker compose up -d --build api
docker compose logs api | Select-String "kafka-bridge"           # Configured endpoint order-confirmed-kafka-bridge
.\scripts\publish-order-confirmed.ps1                             # 3 lần: 3 đơn khác nhau
.\scripts\publish-order-confirmed.ps1
.\scripts\publish-order-confirmed.ps1
.\scripts\publish-order-confirmed.ps1 -Count 2 -OrderId 11111111-1111-1111-1111-111111111111
docker compose logs api | Select-String "partition"
docker compose exec kafka sh -c "$kb/kafka-console-consumer.sh --bootstrap-server localhost:9092 --topic order-confirmed --from-beginning --formatter-property print.partition=true --formatter-property print.offset=true --formatter-property print.key=true --timeout-ms 5000 2>/dev/null"
```

Giao diện RabbitMQ (http://localhost:15672 → Queues): queue mới `order-confirmed-kafka-bridge` cạnh `order-confirmed` của Notification.

> **Đoán 3:** (a) Đơn `1111…` được phát 2 lần → topic có mấy message của đơn này, nằm ở đâu? (b) Thứ tự message trong topic có đúng thứ tự bạn chạy script không? (c) Mailpit có thêm email không?

<details>
<summary>Đã thử (lab)</summary>

- Log Api: `OrderConfirmedEvent 1111… → order-confirmed partition 2 offset 0` và `… partition 2 offset 2` — **2 message**, cùng key → **cùng partition**. Kafka không chống trùng hộ (idempotence của producer chỉ chống gửi lại **trong một lần** `ProduceAsync`; hai message RabbitMQ khác nhau là hai lần gửi khác nhau) → consumer phải chịu được trùng.
- Thứ tự trong topic **khác** thứ tự chạy script: đơn chạy sau (`1111…`) lại nằm offset 0. MassTransit nhận nhiều message **song song** (prefetch) nên bridge ghi lẫn thứ tự → bẫy 4.J. Không sao với TicketHub (mỗi đơn chỉ có một event), nhưng nếu cần thứ tự theo key thì bridge phải xử lý tuần tự.
- 16 đơn khác nhau rải 5 / 2 / 9 (lab chạy partitioner mặc định trước khi đổi sang murmur2 — số của bạn sẽ khác, nhưng vẫn không đều tuyệt đối).
- Value là JSON camelCase; chữ có dấu bị escape (`"eventTitle":"Ph\u00E1t tay #65"`) — `JsonSerializerOptions.Web` dùng encoder mặc định, đọc lại bằng .NET vẫn ra đúng.
- Mailpit vẫn nhận email: Notification đọc queue **của nó**, bridge đọc queue riêng — fanout của RabbitMQ.
- Thanh toán thật qua gateway (cần Identity + FakeGateway, như #64): đơn `Confirmed`, log `→ order-confirmed partition 0 offset 11`. Lần gửi đầu sau khi api vừa khởi động có cảnh báo `Failed to acquire idempotence PID from broker ... Coordinator load in progress: retrying` — vô hại, librdkafka tự thử lại.
</details>

- **Code (lần 1, Claude kiểm):** `OrderConfirmedKafkaBridge.Consume` **đúng hoàn toàn**: key = `OrderId.ToString()` (mọi event của một đơn cùng partition), value JSON `JsonSerializerOptions.Web` (khớp `OrderConfirmedMessage` của Analytics), `await ProduceAsync(options.Value.Topic, …, context.CancellationToken)` — chờ broker ghi xong rồi mới return → MassTransit mới ack RabbitMQ; log lấy partition / offset từ `DeliveryResult`. Build Api 0 lỗi. **Còn thiếu** `Kafka__BootstrapServers` trong `x-app-env` (dòng TODO chưa sửa) → `Program.cs` thấy rỗng → **không đăng ký** producer lẫn consumer bridge: api chạy bình thường, không lỗi gì, nhưng không có queue `order-confirmed-kafka-bridge` và topic không bao giờ có message — "tắt im lặng" theo thiết kế (để `dotnet run` / test không cần Kafka).
- **Code (lần 2, Claude kiểm):** `Kafka__BootstrapServers: http:localhost:9092` — sai hai chỗ. (1) Kafka **không phải HTTP**: bootstrap là danh sách `host:cổng` (TCP, giao thức riêng của Kafka), không có `http://`. Claude thử đúng chuỗi này: librdkafka hiểu cả cụm `http:localhost:9092` là **tên máy**, tự ghép thêm cổng mặc định → `Failed to resolve '[http:localhost:9092]:9092': No such host is known` · `1/1 brokers are down`. (2) Bỏ `http:` thì `localhost:9092` **vẫn sai** trong container api: `localhost` là **chính container api**, không có Kafka ở đó (bẫy 4.A) — `localhost:9092` chỉ đúng cho process chạy trên máy Windows. Đúng: `kafka:19092` (tên service + cổng listener INTERNAL — đúng địa chỉ đã quảng bá ở bước 1).
- **Code (lần 3):** `Kafka__BootstrapServers: kafka:19092` — đúng.
- **Bạn đoán:** (a) 2 message, cùng key, cùng partition; (b) không đúng thứ tự; (c) vẫn nhận mail.
- **Nhận xét:** đúng cả ba. Bổ sung lý do: (a) Kafka **không chống trùng hộ** — idempotence của producer chỉ loại bản gửi lại của **cùng một** lần `ProduceAsync`; hai message RabbitMQ là hai lần gọi khác nhau → hai bản ghi, consumer phải tự lọc. (b) nguyên nhân không nằm ở Kafka mà ở **bridge**: MassTransit lấy nhiều message từ queue cùng lúc (prefetch) và gọi `Consume` song song → lần `ProduceAsync` nào xong trước thì ghi trước. Cần giữ thứ tự thì bridge phải xử lý tuần tự (`ConcurrentMessageLimit = 1`). (c) exchange `OrderConfirmedEvent` fanout ra **hai queue** độc lập — Notification không biết bridge tồn tại.
- **Bạn chạy (Claude thực hiện theo yêu cầu, 10/12):** `up -d --build` dựng lại cả stack (db, rabbitmq… đã dừng từ lúc Docker tắt); log `Configured endpoint order-confirmed-kafka-bridge, Consumer: TicketHub.Api.Kafka.OrderConfirmedKafkaBridge`. 5 message: `1111…` → partition 0 offset 0 **và** offset 1 (khớp a); 3 đơn còn lại → p1 @0, p1 @1, p2 @0. Thứ tự **dòng log** của api (`1111… offset 1` in trước `1111… offset 0`, `14a0… offset 1` trước `1f57… offset 0`) khác thứ tự offset → `Consume` chạy song song, dòng nào log xong trước không phải dòng nào ghi trước (khớp b). Queue: `order-confirmed` 1 consumer, `order-confirmed-kafka-bridge` 1 consumer, đều 0 message. Mailpit: **4 email** cho 5 message — đơn `1111…` phát 2 lần nhưng Notification chỉ gửi 1 nhờ `email_log` (idempotent consumer #68) → cùng một event: Notification **lọc trùng**, Kafka **giữ cả hai**. (`order-confirmed_error 2` là message lỗi cũ từ #65.)

**Bước 4 — Analytics đọc topic (tự viết config + vòng lặp).** Đọc mục 2.D, 2.E.

```powershell
cd src/Services/Analytics/TicketHub.Analytics
dotnet run
# đọc xong → Ctrl+C, rồi chạy lại
dotnet run
```

Terminal khác (thư mục gốc TicketHub):

```powershell
docker compose exec kafka $kb/kafka-consumer-groups.sh --bootstrap-server localhost:9092 --describe --group analytics
```

> **Đoán 4:** Lần chạy thứ hai in ra gì? `--describe` cho `CURRENT-OFFSET`, `LOG-END-OFFSET`, `LAG` bao nhiêu? Đơn `1111…` được cộng mấy lần?

<details>
<summary>Đã thử (lab)</summary>

- Lần 1: `Được giao partition: [0, 1, 2]`, in đủ **16** message (`p2 @0 key 1111… | Phát tay #65 +500,000 → 1 đơn, 500,000 đ` … `→ 16 đơn, 8,000,000 đ`) — đọc **hết partition này rồi tới partition khác**.
- Lần 2: chỉ có dòng `Group analytics đọc topic …` và `Được giao partition` — **không in message nào**: offset đã commit, `AutoOffsetReset = Earliest` chỉ áp dụng khi group **chưa có** offset.
- `--describe`: mỗi partition `CURRENT-OFFSET = LOG-END-OFFSET`, `LAG 0`.
- Đơn `1111…` được cộng **2 lần** → doanh thu sai 500.000 đ. Analytics chưa idempotent (bẫy 4.I).
- Lab tắt process bằng cách giết cứng (không Ctrl+C) rồi chạy lại ngay: lần sau **chờ ~25–45 giây** mới được giao partition — broker còn giữ thành viên cũ tới hết session timeout (45 giây) → bẫy 4.F. Ctrl+C thì `Close()` báo rời group ngay.
</details>

- **Code (Claude viết theo yêu cầu):** `ConsumerConfig` thêm `GroupId = settings.GroupId`, `AutoOffsetReset = AutoOffsetReset.Earliest`, `EnableAutoCommit = false`; vòng lặp `var result = consumer.Consume(stoppingToken);` rồi tách theo `CommitMode` (bước 7) — như bản lab. Build 0 lỗi.
- **Bạn chạy (Claude thực hiện):** lần 1 `Được giao partition: [0, 1, 2]`, đọc đủ **5** message theo từng partition (p2 → p1 → p0), cuối cùng `→ 5 đơn, 2,500,000 đ` — đơn `1111…` cộng **2 lần** (thực tế 4 đơn, 2.000.000 đ). Lần 2: chỉ `Được giao partition`, không message nào. `--describe`: `0 2 2 0`, `1 2 2 0`, `2 1 1 0` (CURRENT = LOG-END, LAG 0). Khớp lab.

**Bước 5 — Đọc lại từ đầu bằng group mới (replay).** Đọc mục 2.A.

```powershell
dotnet run -- --Kafka:GroupId=analytics-replay
docker compose exec kafka $kb/kafka-consumer-groups.sh --bootstrap-server localhost:9092 --list
```

So sánh: http://localhost:15672 → queue `order-confirmed` (Notification) còn message nào không?

> **Đoán 5:** Group mới đọc bao nhiêu message? Group `analytics` có bị ảnh hưởng không? Muốn "đọc lại" ở RabbitMQ thì làm được không?

<details>
<summary>Đã thử (lab)</summary>

- `analytics-replay` đọc **toàn bộ** topic từ offset 0 (lab: 19 message, cộng lại đủ doanh thu); `--list` → `analytics`, `analytics-replay`. Group `analytics` giữ nguyên offset của nó — mỗi group độc lập.
- Queue RabbitMQ `order-confirmed`: `messages 0` — Notification ack xong là message **biến mất**, không đọc lại được. Đây là khác biệt cốt lõi: hệ phân tích ra đời sau vẫn dựng lại được dữ liệu từ Kafka (trong hạn retention).
</details>

- **Bạn chạy (Claude thực hiện):** `analytics-replay` đọc lại đủ 5 message từ offset 0, cùng kết quả `5 đơn, 2,500,000 đ`; `--list` → `analytics`, `analytics-replay` và **`console-consumer-98645`** — lệnh `kafka-console-consumer` không có `--group` tự tạo một group tạm tên ngẫu nhiên (mỗi lần chạy một group). Queue RabbitMQ `order-confirmed` 0 message.

**Bước 6 — Nhiều consumer trong một group.** Đọc mục 2.D. Mở **4 terminal**, mỗi terminal `cd src/Services/Analytics/TicketHub.Analytics` rồi `dotnet run`, cách nhau vài giây. Xem dòng `Được giao partition` / `Bị thu hồi partition` ở mọi terminal sau mỗi lần thêm. Cuối cùng **Ctrl+C một terminal đang giữ partition**.

```powershell
docker compose exec kafka $kb/kafka-consumer-groups.sh --bootstrap-server localhost:9092 --describe --group analytics --members
```

> **Đoán 6:** Với 1, 2, 3, 4 consumer thì mỗi consumer giữ partition nào? Consumer thứ 4 làm gì? Ctrl+C một consumer → bao lâu thì partition của nó có chủ mới?

<details>
<summary>Đã thử (lab)</summary>

- 1 consumer: `[0, 1, 2]` · 2: `[0, 1]` + `[2]` · 3: mỗi bản một partition · 4: một bản nhận **`[]`** — ngồi chơi, không có partition nào. Muốn 4 consumer cùng làm phải có ≥ 4 partition.
- Mỗi lần có consumer vào, **mọi** consumer đều log `Bị thu hồi` rồi `Được giao` (rebalance kiểu "dừng cả group rồi chia lại").
- Ctrl+C B lúc 09:15:22 → 09:15:26 C, D đã chia lại (`D: [0, 1]`): **~3 giây** vì B gọi `Close()` báo rời group.
- Kafka 4.x còn có giao thức rebalance mới (KIP-848, `group.protocol=consumer`) chia lại từng phần không dừng cả group — CLI gợi ý ngay khi chạy: `The consumer rebalance protocol (KIP-848) is production-ready!`. Buổi này dùng giao thức cũ (mặc định của librdkafka).
</details>

- **Bạn chạy (Claude thực hiện, 4 bản cách nhau 7 giây):** A `[0, 1, 2]` → khi B vào: A `[0, 1]`, B `[2]` → khi C vào: A `[0]`, B `[1]`, C `[2]` → khi D vào: A `[0]`, B `[2]`, D `[1]`, **C `[]`**; `--describe --members` → một member `#PARTITIONS 0`. Ctrl+C A lúc 10:16:51 → 10:16:55 chia lại: B `[1]`, D `[0]`, C (đang ngồi chơi) nhận `[2]` — **~4 giây**. Mỗi lần có người vào / ra, **mọi** consumer đều bị thu hồi rồi giao lại.

**Bước 7 — Lưu offset trước hay sau khi xử lý (tự viết tách theo `CommitMode`).** Đọc mục 2.E. Tắt hết Analytics, giữ 2 terminal: **T1** ở thư mục Analytics, **T2** ở gốc TicketHub. Mỗi lần thử: T2 phát 1 đơn mới → T1 chạy bản "sập" → T2 xem `--describe` → T1 chạy lại bình thường, **chờ tới ~1 phút**.

(a) AfterProcess — xử lý xong, sập **trước** khi commit:

```powershell
# T2
.\scripts\publish-order-confirmed.ps1 -OrderId 22222222-2222-2222-2222-222222222222
# T1
dotnet run -- --Kafka:SimulateCrash=true
# T2
docker compose exec kafka $kb/kafka-consumer-groups.sh --bootstrap-server localhost:9092 --describe --group analytics
# T1
dotnet run
```

(b) BeforeProcess — commit xong, sập **trước** khi xử lý:

```powershell
# T2
.\scripts\publish-order-confirmed.ps1 -OrderId 33333333-3333-3333-3333-333333333333
# T1
dotnet run -- --Kafka:SimulateCrash=true --Kafka:CommitMode=BeforeProcess
# T2
docker compose exec kafka $kb/kafka-consumer-groups.sh --bootstrap-server localhost:9092 --describe --group analytics
# T1
dotnet run
```

> **Đoán 7:** Ở (a) và (b), lần chạy lại có xử lý đơn `2222…` / `3333…` không? Trường hợp nào **xử lý trùng**, trường hợp nào **mất**? `LAG` ngay sau khi sập là bao nhiêu? Đơn bị mất còn cứu được không?

<details>
<summary>Đã thử (lab)</summary>

- (a) Sập: `p0 @5 key 2222… | … → 1 đơn` rồi `Giả lập sập process tại offset 5 (AfterProcess: bước sau chưa chạy)`; `--describe` partition 0: `CURRENT-OFFSET 5  LOG-END-OFFSET 6  LAG 1`. Chạy lại: chờ tới **09:16:37 — đúng 45 giây** sau lúc sập (session timeout) mới được giao partition, rồi `p0 @5 key 2222…` **xử lý lần nữa** → trùng (at-least-once).
- (b) Sập: chỉ có dòng `Giả lập sập process tại offset 2 (BeforeProcess: bước sau chưa chạy)` — **không có** dòng `p… @2`; `--describe`: `LAG 0` (offset đã lưu). Chạy lại: được giao partition rồi **im lặng** — message **mất** với group này (at-most-once).
- Cứu được: message vẫn nằm trong log — group `analytics-replay` (bước 5) đọc lại thấy cả đơn bị mất. Đó là lý do Kafka hay dùng để "sửa sai bằng cách đọc lại".
- `Environment.Exit(1)` trong worker tắt process ngay (~1 giây), không chạy `finally` → không `Close()` → đúng tình huống máy sập.
</details>

- **Code (Claude viết):** tách `BeforeProcess` (Commit → CrashIfRequested → Process) / `AfterProcess` (Process → CrashIfRequested → Commit).
- **Bạn chạy (Claude thực hiện):** (a) `p2 @1 key 2222…` → `Giả lập sập process tại offset 1 (AfterProcess…)`; `--describe` partition 2 `1 2 1` (LAG **1**). Chạy lại lúc 10:17:30 → **10:18:11** mới được giao partition (45 giây sau lúc sập 10:17:26) → `p2 @1 key 2222…` **xử lý lần 2**. (b) `Giả lập sập process tại offset 2 (BeforeProcess…)`, không có dòng `p0 @2`; `--describe` partition 0 `3 3 0` (LAG **0**). Chạy lại → 10:19:23 được giao, **không xử lý gì** → đơn `3333…` mất với group `analytics`. Khớp lab.

**Bước 8 — Lag và reset offset.** Analytics chạy chậm cố ý, rồi đẩy nhiều đơn vào:

```powershell
dotnet run -- --Kafka:ProcessDelayMs=3000
```

Terminal khác (thư mục gốc TicketHub):

```powershell
1..8 | ForEach-Object { .\scripts\publish-order-confirmed.ps1 | Out-Null }
docker compose exec kafka $kb/kafka-consumer-groups.sh --bootstrap-server localhost:9092 --describe --group analytics
docker compose exec kafka $kb/kafka-consumer-groups.sh --bootstrap-server localhost:9092 --group analytics --topic order-confirmed --reset-offsets --to-earliest --execute
```

Chờ Analytics xử lý hết → Ctrl+C → chạy lại hai lệnh reset (`--dry-run` trước, rồi `--execute`) → `dotnet run`.

> **Đoán 8:** `LAG` lúc vừa đẩy 8 đơn là bao nhiêu, chia theo partition thế nào? Reset offset **khi Analytics đang chạy** thì sao? Sau khi reset thành công, chạy lại Analytics thấy gì?

<details>
<summary>Đã thử (lab)</summary>

- `--describe` ngay sau khi đẩy: partition 0 `LAG 4`, partition 1 `LAG 0`, partition 2 `LAG 2` — 3 giây / message nên group nợ dần; lag là con số cần cảnh báo khi vận hành.
- Reset lúc group đang chạy: `Error: Assignments can only be reset if the group 'analytics' is inactive, but the current state is Stable.` — phải dừng hết consumer của group.
- Đã dừng: `--dry-run` in bảng `NEW-OFFSET 0` cho cả 3 partition mà **không đổi gì**; `--execute` in cùng bảng và áp dụng. Chạy lại → đọc lại từ đầu, doanh thu cộng lại từ 0 (RevenueStats nằm trong RAM nên khớp; nếu cộng dồn vào DB thì reset = cộng trùng → bẫy 4.I).
- Các lựa chọn khác của `--reset-offsets`: `--to-latest` (bỏ qua tồn đọng), `--to-offset N`, `--shift-by -5`, `--to-datetime 2026-12-10T00:00:00.000`.
</details>

- **Bạn chạy (Claude thực hiện):** lag ngay sau khi đẩy 8 đơn: partition 0 `LAG 1`, partition 1 `LAG 5`, partition 2 `LAG 1`. Reset lúc đang chạy → `Error: Assignments can only be reset if the group 'analytics' is inactive, but the current state is Stable.` Chạy hết tồn đọng (LAG 0 cả 3) → Ctrl+C → `--dry-run` / `--execute` đều in `NEW-OFFSET 0` × 3. Chạy lại → đọc **15** message (5 + `2222…` + `3333…` + 8), kết thúc `→ 15 đơn, 7,500,000 đ` — đơn `3333…` bị mất ở bước 7b giờ được tính, nhưng `1111…` vẫn bị cộng 2 lần.

**Bước 9 — Tắt Kafka khi đang có đơn.** Đọc mục 2.G.

```powershell
docker compose stop kafka
.\scripts\publish-order-confirmed.ps1 -OrderId 55555555-5555-5555-5555-555555555555
# 20 giây sau: http://localhost:15672 → Queues → order-confirmed-kafka-bridge
docker compose logs --since 30s api | Select-String "rdkafka" | Select-Object -Last 3
docker compose start kafka
docker compose logs --since 60s api | Select-String "5555"
```

> **Đoán 9:** Khi Kafka tắt: Notification có gửi email không? Message cho bridge đi đâu — `_error`, mất, hay nằm chờ? Kafka bật lại thì sao?

<details>
<summary>Đã thử (lab)</summary>

- Queue `order-confirmed` (Notification) `0` — email vẫn gửi; queue `order-confirmed-kafka-bridge`: `messages 1, unacknowledged 1` — bridge đang **giữ** message, chưa ack.
- Log api: `1/1 brokers are down`, `Failed to resolve 'kafka:19092'` (container dừng → tên DNS biến mất), `Connection refused`. `ProduceAsync` **không ném lỗi ngay**: librdkafka tự thử lại trong `message.timeout.ms` (mặc định **5 phút**) → retry của MassTransit chưa cần dùng tới.
- Kafka bật lại (tắt tổng cộng 21 giây) → ~5 giây sau: `OrderConfirmedEvent 5555… → order-confirmed partition 2 offset 12`, queue về 0. Không mất, thanh toán không bị ảnh hưởng. Tắt quá 5 phút → `ProduceAsync` ném lỗi → MassTransit retry 1s / 5s / 15s → `_error` → chuyển lại bằng shovel như #65.
</details>

- **Bạn chạy (Claude thực hiện):** tắt Kafka 10:21:15 → phát `5555…` → 20 giây sau: `order-confirmed` 0, `order-confirmed-kafka-bridge` **1 message, 1 unacknowledged**; Mailpit **+1 email**; log api `Failed to resolve 'kafka:19092': Try again (after 5003ms in state CONNECT)`. Bật lại 10:21:36 → `OrderConfirmedEvent 5555… → order-confirmed partition 2 offset 4`, queue bridge về 0. Api vẫn `(healthy)` suốt lúc Kafka tắt — health check `/health/ready` (#71) chỉ kiểm DB và RabbitMQ; muốn biết Kafka chết phải thêm check riêng (hoặc theo dõi queue bridge / lag). Khớp lab.

---

## 4. Bẫy thường gặp & Best Practices (Gotchas)

### A. Advertised listener sai / api dùng `localhost:9092`
Bootstrap chỉ là lần hỏi đầu; sau đó client đi theo địa chỉ broker **tự khai**. Quảng bá `localhost:9092` cho container khác → container đó gọi chính nó → treo tới timeout (lab: 64 giây, `Timed out waiting for a node assignment`). Mỗi "mặt mạng" một listener; api trong compose dùng `kafka:19092`.

### B. Topic tự tạo với 1 partition
Gửi / đọc topic chưa có → broker tự tạo, `num.partitions=1`. Hệ vẫn chạy nên khó phát hiện; tới lúc thêm consumer mới thấy chỉ một cái làm việc. Tạo topic rõ ràng (hoặc tắt `auto.create.topics.enable` ở production).

### C. Tăng partition sau khi đã có dữ liệu
`hash(key) % N` đổi theo N → key cũ có thể sang partition mới, message mới của key đó có thể được xử lý **trước** message cũ còn tồn ở partition cũ. Không giảm được partition. Chọn số partition từ đầu (dư một chút).

### D. Producer khác ngôn ngữ → cùng key khác partition
Confluent.Kafka mặc định CRC32 (`consistent_random`), Java / CLI dùng murmur2. Lab với key A–E: .NET mặc định `A→p2 B→p1 C→p2 D→p2 E→p1`, murmur2 `A→p1 B→p1 C→p1 D→p0 E→p1`. Hệ nhiều ngôn ngữ cùng ghi một topic → đặt `Partitioner = Murmur2Random`.

### E. Pipe từ PowerShell vào `docker exec -i` → BOM trong key
Dòng đầu bị thêm `\uFEFF` → key khác, partition khác. Dùng `sh -c "printf ... | kafka-console-producer.sh ..."` trong container.

### F. Giết process thay vì tắt êm → group đứng 45 giây
Không `Close()` → broker chờ hết `session.timeout.ms` (45 giây) mới coi consumer chết; trong lúc đó partition của nó **không ai đọc**. Luôn để `Close()` trong `finally` (Ctrl+C / `StopAsync` của host đi qua đó). Xử lý một message quá `max.poll.interval.ms` (mặc định 5 phút) cũng bị đá khỏi group.

### G. Thêm consumer mà không thêm partition
Consumer thứ N+1 nhận `[]`. Song song tối đa = số partition. Ngược lại: nhiều partition hơn nhiều consumer thì một consumer giữ nhiều partition — vẫn chạy.

### H. Auto commit / commit trước khi xử lý → mất message
Mặc định Kafka `enable.auto.commit=true`: commit ở nền theo vị trí **đã đọc**, không phải đã xử lý xong → sập là mất hoặc trùng tùy thời điểm. Tắt auto commit, commit **sau** khi xử lý.

### I. At-least-once nghĩa là có trùng
Hai nguồn trùng trong TicketHub: RabbitMQ giao lại cho bridge (bước 3: `1111…` hai lần), consumer sập trước commit (bước 7a). Analytics cộng trùng → doanh thu sai. Sửa: nhớ `orderId` đã cộng (bảng / Redis set, như Inbox #68), hoặc ghi theo kiểu ghi đè (`UPSERT ... WHERE order_id = …`) thay vì cộng dồn.

### J. Bridge xử lý song song → mất thứ tự
MassTransit nhận nhiều message cùng lúc → thứ tự ghi vào Kafka khác thứ tự trong queue. Cần thứ tự theo key thì giới hạn `ConcurrentMessageLimit = 1` cho consumer bridge (đổi lại chậm hơn) hoặc partition hóa ở RabbitMQ.

### K. Reset offset khi group đang chạy
`Error: Assignments can only be reset if the group 'analytics' is inactive`. Dừng mọi consumer của group; chạy `--dry-run` trước `--execute`.

### L. `Consume()` là hàm chặn
Confluent.Kafka không có `ConsumeAsync`. Gọi trong `ExecuteAsync` trực tiếp sẽ chặn thread khởi động host → chạy trên thread riêng (`Task.Factory.StartNew(..., LongRunning)`).

---

## 5. Câu hỏi tự vấn kiểm tra (Self-Check Q&A)

**Câu hỏi 1:** Kafka khác RabbitMQ ở điểm cốt lõi nào? Trong TicketHub, việc nào để RabbitMQ, việc nào đưa sang Kafka, vì sao?

- **Bạn trả lời:** nhờ Claude trả lời.
- **Đáp án đầy đủ:** RabbitMQ là **hàng đợi**: broker giữ message tới khi consumer ack rồi **xóa**, broker theo dõi từng message (ack, redelivery, `_error`), định tuyến linh hoạt bằng exchange. Kafka là **log chỉ ghi thêm**: message **ở lại** theo retention dù đã đọc hay chưa, broker không theo dõi từng message — mỗi consumer group tự nhớ **offset** đã đọc tới đâu. Hệ quả: Kafka cho nhiều hệ cùng đọc một dữ liệu và **đọc lại** được (bước 5: `analytics-replay` đọc lại cả 5 đơn, queue `order-confirmed` của RabbitMQ thì đã 0); RabbitMQ cho sẵn retry / DLQ / routing. TicketHub: **email xác nhận ở lại RabbitMQ** — là "giao việc" cho một bên, cần retry và `_error` (#65), không ai cần đọc lại email đã gửi. **Phân tích doanh thu sang Kafka** — là "ghi lại sự thật đã xảy ra" cho bên đọc tự quyết định đọc lúc nào, đọc lại khi sửa bug hoặc khi có hệ phân tích mới. Event vẫn đi qua outbox → RabbitMQ trước rồi mới tới Kafka (bridge) để không ghi hai nơi trong transaction thanh toán.

**Câu hỏi 2:** Topic `order-confirmed` có 3 partition, group `analytics` chạy 5 consumer. Bao nhiêu consumer làm việc? Kafka đảm bảo thứ tự ở mức nào, và làm sao để mọi event của một đơn được xử lý đúng thứ tự?

- **Bạn trả lời:** nhờ Claude trả lời.
- **Đáp án đầy đủ:** **3** consumer làm việc, 2 consumer nhận `[]` ngồi chơi — trong một group mỗi partition chỉ thuộc một consumer (bước 6: 4 bản thì C nhận `[]`; Ctrl+C một bản thì ~4 giây sau C mới có việc). Muốn 5 cùng làm phải ≥ 5 partition, mà tăng partition sau này lại làm key đổi partition → chọn số partition từ đầu. Thứ tự chỉ được đảm bảo **trong một partition** (bước 2: consumer in hết partition 0 rồi mới tới 1, nhưng a1 → a4 trong partition 1 đúng thứ tự). Để mọi event của một đơn đúng thứ tự: dùng **`orderId` làm key** → cùng partition → cùng một consumer đọc tuần tự; producer gửi tuần tự cho cùng key (bridge xử lý song song đã làm đảo thứ tự ghi — bước 3); mọi producer dùng cùng hàm băm (Confluent.Kafka đặt `Murmur2Random` cho khớp Java); consumer xử lý xong message trước mới sang message sau trong partition đó.

**Câu hỏi 3:** Commit offset trước và sau khi xử lý khác nhau thế nào khi consumer sập? Vì sao thực tế chọn at-least-once, và consumer phải làm gì thêm? Muốn tính lại doanh thu từ đầu thì làm thế nào (hai cách)?

- **Bạn trả lời:** nhờ Claude trả lời.
- **Đáp án đầy đủ:** Commit **trước** rồi sập giữa chừng → offset đã qua mà chưa xử lý → message **mất** với group đó (at-most-once; bước 7b: `3333…` không bao giờ được cộng, LAG 0). Xử lý xong rồi mới commit, sập trước commit → chạy lại đọc lại từ offset cũ → **xử lý trùng** (at-least-once; bước 7a: `2222…` được cộng 2 lần, chạy lại phải chờ 45 giây vì process sập không `Close()`). Thực tế chọn at-least-once vì **mất thì không biết để sửa**, còn trùng thì chặn được: consumer phải **idempotent** — nhớ id đã xử lý (bảng `processed_orders`, Redis set, Inbox như #68) hoặc ghi kiểu ghi đè theo `orderId` thay vì cộng dồn. Analytics hiện chưa làm → `1111…` (bridge giao trùng) bị cộng 2 lần. Tính lại từ đầu: (1) **group mới** (`--Kafka:GroupId=analytics-replay`) — `AutoOffsetReset = Earliest` đọc từ offset 0, group cũ không ảnh hưởng; (2) **reset offset** của group cũ: dừng hết consumer rồi `kafka-consumer-groups --reset-offsets --to-earliest --execute` (đang chạy thì bị chặn: `group … is inactive, but the current state is Stable`). Cả hai chỉ đọc được dữ liệu còn trong hạn retention (mặc định 7 ngày) và kết quả cũ phải được xóa / làm idempotent, không thì cộng chồng.

---

## 6. Các buổi trong mục

- [x] **Buổi 111:** ⭐ Kafka thực hành trên TicketHub: KRaft trong compose, cầu nối RabbitMQ → Kafka, Analytics, partition / key / consumer group / offset / replay *(xong — mục 2.A–H, 3.A–B, 4.A–L)*
