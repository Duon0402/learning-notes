# Nháp buổi 110: PROJECT — luồng đặt vé (phần 1: tồn kho qua event, giữ vé, chống bán quá)

> Kế hoạch TECH: buổi #110 (⭐ 🔴, PROJECT, bổ sung 16/11/2026) · Kết quả cần có: **Khách giữ vé → đơn `Pending` 10 phút; 2 người tranh vé cuối chỉ 1 người được; thanh toán thành công → `Confirmed`, lỗi → `PaymentFailed` + nhả vé; job #46 nhả đơn quá hạn thật**.
>
> Chia 2 phần: **phần 1** (bản nháp này) — tạo tồn kho qua event `TicketTypeCreated`, giữ vé US-01, chống bán quá; **phần 2** — thanh toán US-02, idempotent. Làm **trên TicketHub**; kết quả "đã thử" chạy trên bản nháp của TicketHub với PostgreSQL thật (cổng 5290), dữ liệu thử đã xóa.

---

## 1. Mục tiêu (→ README mục 1)

- Cho hai module nói chuyện đúng quy tắc modular monolith: **interface trong `Contracts`** (gọi đồng bộ) và **integration event** (báo tin, không chờ ai).
- Tự viết **bus event trong process** tối giản; hiểu giới hạn của nó (nền cho Outbox #68, RabbitMQ #64–65).
- Viết **handler idempotent**; bổ sung dữ liệu cũ bằng cách phát lại event.
- Viết use case **giữ vé** (US-01): kiểm tra qua module khác, trừ tồn kho + tạo đơn trong **một transaction**, **không bao giờ bán quá** khi nhiều người giữ cùng lúc.

---

## 2. Bản chất (→ README mục 2.P–U)

### P. Module gọi nhau thế nào

Quy tắc (design.md mục 6): module chỉ reference **`Contracts`** của module khác; không reference `Domain` / `Infrastructure`, không đọc bảng của nhau.

| Kiểu | Khi nào | TicketHub |
|---|---|---|
| **Interface trong Contracts** (đồng bộ, có kết quả) | Cần câu trả lời ngay để làm tiếp | Booking hỏi Events: `IEventsModule.GetTicketTypesForBookingAsync` (tên, giá, sự kiện đang bán?) |
| **Integration event** (báo tin, không chờ) | "Chuyện này vừa xảy ra", module phát không cần biết ai nghe | Events phát `TicketTypeCreated` → Booking tạo tồn kho |

```mermaid
flowchart LR
    subgraph Events
        S["OrganizerEventService"] --> C1["Events.Contracts: TicketTypeCreated, IEventsModule"]
        I["EventsModuleApi"]
    end
    subgraph Booking
        H["TicketTypeCreatedHandler"]
        B["BookingService.HoldAsync"]
    end
    C1 -- "event" --> H
    B -- "IEventsModule" --> I
```

Events không biết Booking tồn tại (chỉ phát event); Booking chỉ biết `Events.Contracts`. Khi tách service: interface → HTTP, event → RabbitMQ — code nghiệp vụ không đổi.

### Q. Bus event trong process

```csharp
// SharedKernel
public interface IIntegrationEvent;
public interface IIntegrationEventPublisher
{
    Task PublishAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken) where TEvent : IIntegrationEvent;
}
public interface IIntegrationEventHandler<in TEvent> where TEvent : IIntegrationEvent
{
    Task HandleAsync(TEvent integrationEvent, CancellationToken cancellationToken);
}

// Api: tìm mọi handler trong DI, gọi lần lượt — cùng request, cùng scope
public class InProcessIntegrationEventPublisher(IServiceProvider services) : IIntegrationEventPublisher
{
    public async Task PublishAsync<TEvent>(TEvent e, CancellationToken ct) where TEvent : IIntegrationEvent
    {
        foreach (var handler in services.GetServices<IIntegrationEventHandler<TEvent>>())
        {
            await handler.HandleAsync(e, ct);
        }
    }
}
```

```mermaid
sequenceDiagram
    participant API as POST ticket-types
    participant EV as OrganizerEventService
    participant EDB as events schema
    participant BUS as Publisher
    participant BK as TicketTypeCreatedHandler
    participant BDB as booking schema
    API->>EV: AddTicketTypeAsync
    EV->>EDB: SaveChanges - hạng vé đã lưu
    EV->>BUS: PublishAsync TicketTypeCreated
    BUS->>BK: HandleAsync
    BK->>BDB: SaveChanges - tồn kho
    BK-->>API: xong, 201
```

**Giới hạn** (đã thử): event không được lưu, handler chạy trong cùng request **sau khi** Events đã lưu → handler lỗi thì request trả **500**, nhưng hạng vé **đã nằm trong DB** còn tồn kho **không có** — hai module lệch nhau. Process sập giữa hai `SaveChanges` cũng vậy. Cách chữa thật: **Outbox** (#68) — ghi event vào bảng cùng transaction với dữ liệu, worker gửi sau, thử lại tới khi thành công. Tạm thời: handler idempotent + phát lại (mục S).

Không dùng MediatR: từ v13 cùng license Lucky Penny với AutoMapper (mục 19); bus tự viết vài dòng, buổi #64 thay phần cài đặt bằng MassTransit.

### R. Handler idempotent

Cùng một event có thể tới **nhiều lần** (phát lại để bổ sung dữ liệu, RabbitMQ giao lại khi chưa ack, Outbox gửi lại sau lỗi mạng) → handler xử lý lần 2 phải **không đổi gì, không lỗi**:

```csharp
if (await store.InventoryExistsAsync(e.TicketTypeId, ct))
{
    return;                               // đã có → bỏ qua
}
store.AddInventory(new TicketInventory(e.TicketTypeId, e.EventId, e.Quantity));
await store.SaveChangesAsync(ct);
```

Khóa chính `ticket_inventory.ticket_type_id` là lớp chặn cuối nếu hai bản cùng event chạy đồng thời.

### S. Bổ sung dữ liệu cũ (backfill)

Hạng vé tạo **trước** khi có event chưa có tồn kho. Không viết SQL riêng mà **phát lại** `TicketTypeCreated` cho mọi hạng vé → đi qua đúng handler (cùng quy tắc), idempotent nên chạy bao nhiêu lần cũng được. Đã thử: lần 1 `inventoryBefore 0 → inventoryAfter 7`, lần 2 `7 → 7`. Endpoint dev: `POST /api/dev/booking/backfill-inventory`.

### T. Use case giữ vé

```mermaid
flowchart TD
    R["HoldTicketsRequest"] --> V["ValidationFilter: 1–10 hạng, mỗi hạng 1–4 vé, không lặp"]
    V --> E["IEventsModule: tên, giá, đang bán?, chưa diễn ra?"]
    E --> I["Nạp tồn kho các hạng vé - một truy vấn"]
    I --> O["Order.Place + Reserve + AddItem"]
    O --> S["Một SaveChanges: trừ tồn kho + tạo đơn"]
```

- Đọc Events qua interface (DbContext của Events, **không** chung transaction) — chỉ đọc nên không sao; mọi **ghi** nằm trong schema `booking` → **một** transaction (lý do design.md đặt tồn kho ở Booking).
- `order_items` lưu **bản sao** tên / giá lúc giữ: Events đổi giá sau đó không làm sai đơn cũ.
- Kiểm tra theo trạng thái → `DomainException` → 400: sự kiện chưa mở bán (`Event is not on sale`), đã diễn ra, hết vé (`Only 1 tickets left` — đã thử); `Order.AddItem` chặn > 4 vé / hạng.

### U. Chống bán quá khi nhiều người giữ cùng lúc

Hai request cùng đọc tồn kho "còn 2", cùng trừ 2 → nếu cả hai lưu được thì bán 4 vé trên 2. Các cách:

| Cách | Làm gì | Ghi chú |
|---|---|---|
| **Optimistic concurrency** (`xmin`) — TicketHub | `UPDATE ... WHERE ticket_type_id = @id AND xmin = @cũ`; 0 dòng → `DbUpdateConcurrencyException` → **409** | Không khóa; người thua thử lại. Đã có sẵn `TicketInventory.Version` |
| UPDATE nguyên tử có điều kiện | `UPDATE ticket_inventory SET reserved = reserved + 2 WHERE ... AND quantity - reserved - sold >= 2` | Một câu SQL, không cần đọc trước; logic nằm ngoài domain |
| Pessimistic (`SELECT ... FOR UPDATE`) | Khóa dòng tới hết transaction | Người sau **chờ** thay vì lỗi; dễ nghẽn khi bán vé hot |
| Redis `DECRBY` | Đếm vé trong Redis | Rất nhanh; phải đồng bộ với DB |

Đã thử (request song song giữ 2 vé cuối của hạng vé 2 vé): một **201**; người thua nhận **400** `Only 0 tickets left` khi đọc sau lúc người thắng đã lưu (thường gặp), hoặc **409** `"The data was changed by someone else, please retry"` khi hai bên cùng đọc trước khi ai lưu (cửa sổ hẹp — `xmin` chặn). DB luôn `quantity 2 / reserved 2`, **1** dòng `order_items` — không bán quá.

---

## 3. Thực hành (→ README mục 3.D)

### D. Phần 1 — tồn kho qua event, giữ vé — TicketHub

**Đã làm sẵn:**
- `SharedKernel/IntegrationEvents.cs`: `IIntegrationEvent`, `IIntegrationEventPublisher`, `IIntegrationEventHandler<T>`.
- `Events.Contracts`: `TicketTypeCreated`, `IEventsModule` + `BookableTicketType`; `Events.Infrastructure/EventsModuleApi` (cài đặt); `OrganizerEventService.AddTicketTypeAsync` phát `TicketTypeCreated` sau khi lưu.
- `Api/Messaging/InProcessIntegrationEventPublisher` (đăng ký Scoped).
- `Booking.Application`: `IBookingStore`, DTO, `HoldTicketsRequestValidator`, khung `TicketTypeCreatedHandler`, khung `BookingService` (`GetMyOrderAsync` xong sẵn); `Booking.Infrastructure/Persistence/BookingStore`; đăng ký trong `BookingModule`.
- `Api/Endpoints/BookingEndpoints.cs`: `POST /api/orders` (giữ vé, `ValidationFilter`), `GET /api/orders/{id}` (đơn của tôi, khác → 404).
- Dev: `POST /api/dev/booking/backfill-inventory`.
- Sửa nhỏ `ValidationFilter` (buổi 44): key lỗi lồng nhau `items[0].quantity` (trước đó `items[0].Quantity`).

**Bạn viết** (`TODO (buổi #110)`):
1. `TicketTypeCreatedHandler.HandleAsync` — idempotent.
2. `BookingService.HoldAsync` — hỏi Events, kiểm tra, nạp tồn kho, `Place` + `Reserve` + `AddItem`, một `SaveChanges`.

Chạy thử (TicketHub 5200 + token): `POST /api/dev/booking/backfill-inventory` (2 lần) → tạo sự kiện + hạng vé 3 vé (xem `booking.ticket_inventory`) → giữ khi còn nháp → mở bán → giữ 2 → giữ thêm 2 → hai request song song cho vé cuối (hạng vé 2 vé, PowerShell `Start-Job` hoặc hai cửa sổ `.http`).

**Đoán trước khi chạy:**
1. Gọi `backfill-inventory` hai lần liên tiếp (DB có 7 hạng vé, chưa có tồn kho). `inventoryBefore / inventoryAfter` mỗi lần là bao nhiêu?
2. Thêm hạng vé 3 vé cho sự kiện nháp. Dòng tồn kho có ngay trong cùng request không? `quantity / reserved` bao nhiêu?
3. Giữ 1 vé khi sự kiện **còn nháp** → mã gì, thông báo gì?
4. Sau khi mở bán: giữ 2 vé (còn 3) → ? Giữ thêm 2 vé → ?
5. Hạng vé chỉ 2 vé, **hai request song song** cùng giữ 2 vé → mỗi request nhận gì? DB `reserved` và số dòng `order_items` bao nhiêu?
6. Nếu `TicketTypeCreatedHandler` ném exception (Booking lỗi) khi ban tổ chức thêm hạng vé: response mã gì? Hạng vé có được lưu không? Tồn kho thì sao? Chữa thế nào?
7. `{"items":[{"ticketTypeId":"<id>","quantity":5},{"ticketTypeId":"<cùng id>","quantity":1}]}` → bao nhiêu lỗi, key lỗi là gì?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. Lần 1: `inventoryBefore 0`, `inventoryAfter 7`; lần 2: `7 → 7` — handler idempotent, phát lại không tạo trùng.
2. **Có**, ngay trong request thêm hạng vé (bus chạy đồng bộ trong process): `quantity 3 / reserved 0`.
3. **400** `"Business rule violated"`, `"detail": "Event is not on sale"`.
4. Giữ 2: **201** `{ orderId, expiresAt (+10 phút), total: 1000000 }`; giữ thêm 2: **400** `"Only 1 tickets left"`.
5. Một **201**; người thua nhận **một trong hai**, tùy thời điểm: **400** `"Only 0 tickets left"` nếu đọc tồn kho **sau** khi người thắng đã lưu (trường hợp thường gặp — đã thử 3 lượt × 3 request song song: `201 400 400`), hoặc **409** `"The data was changed by someone else, please retry"` nếu hai bên **cùng đọc trước** khi ai kịp lưu (`DbUpdateConcurrencyException` nhờ `xmin` — đã thử, cần chèn 1,5 giây chờ giữa đọc và lưu mới thấy). Cả hai trường hợp: DB `quantity 2 / reserved 2`, **1** dòng `order_items` — không bán quá; transaction của người thua rollback nên đơn của họ không hề được tạo.
6. **500**; hạng vé **đã lưu** (Events `SaveChanges` xong trước khi phát event), tồn kho **không có** → hai module lệch nhau, hạng vé không giữ được. Chữa tạm: `backfill-inventory` (idempotent); chữa thật: Outbox (#68) — event lưu cùng transaction, gửi lại tới khi handler thành công.
7. **400** với 2 lỗi: `items` → `order.items.duplicate_ticket_type`, `items[0].quantity` → `order.item.quantity_out_of_range` (key lồng nhau camelCase sau khi sửa `ValidationFilter`).

</details>

---

## 4. Bẫy thường gặp (→ README mục 4.Q–V)

### Q. Module đọc bảng / reference Domain của module khác

Nhanh lúc đầu nhưng khóa chặt hai module: Events đổi cột là Booking vỡ, không tách service được. Hỏi qua interface trong `Contracts`, nhận tin qua event.

### R. Handler không idempotent

Event tới hai lần (phát lại, giao lại) → tạo trùng / lỗi khóa chính. Kiểm tra "đã xử lý chưa" trước khi ghi; dữ liệu có khóa duy nhất làm lớp chặn cuối.

### S. Tưởng event trong process "luôn tới"

Handler lỗi / process sập sau khi module phát đã lưu → mất event, dữ liệu lệch (đã thử: hạng vé có, tồn kho không). Biết giới hạn; cần chắc chắn → Outbox.

### T. Kiểm tra còn vé rồi mới trừ, không có cơ chế đồng thời

`if (available >= n) reserved += n` ở hai request song song → bán quá. Cần `xmin` / UPDATE có điều kiện / khóa.

### U. Trừ tồn kho và tạo đơn ở hai lần lưu

Lưu tồn kho xong rồi lỗi khi lưu đơn → vé bị giữ mà không có đơn. Một `SaveChanges` cho cả hai (cùng schema `booking`).

### V. Đọc giá lúc thanh toán thay vì lưu lúc giữ

Ban tổ chức đổi giá giữa chừng → khách trả giá khác lúc giữ. Chép tên / giá vào `order_items` lúc giữ.

---

## 5. Câu hỏi tự kiểm tra (→ README mục 5, câu 10–12)

**Câu hỏi 10 (buổi 110): Booking cần dữ liệu của Events và Events cần báo cho Booking — mỗi chiều dùng cách nào, vì sao không cho Booking đọc thẳng bảng `events.ticket_types`?**

- **Trả lời**:
  - **Booking → Events** (cần câu trả lời ngay để giữ vé): gọi **interface trong `Events.Contracts`** — `IEventsModule.GetTicketTypesForBookingAsync` trả `BookableTicketType` (tên, giá, đang bán?, giờ bắt đầu); Events tự cài đặt (`EventsModuleApi`).
  - **Events → Booking** (báo "vừa có hạng vé mới", không cần kết quả): **integration event** `TicketTypeCreated` → `TicketTypeCreatedHandler` của Booking tạo tồn kho. Events không reference / không biết Booking.
  - **Không đọc thẳng `events.ticket_types`**: (1) bảng là chi tiết bên trong của Events — đổi tên cột, tách bảng là Booking vỡ, Events mất quyền tự đổi schema; (2) bỏ qua quy tắc của Events (vd. "đang bán" = `Status == Published` — Booking phải tự biết, dễ sai lệch); (3) không tách được: khi thành microservice, mỗi service một database, không còn bảng của nhau để đọc — interface thì chỉ đổi cài đặt sang HTTP, event sang RabbitMQ, code Booking giữ nguyên.
  - *Nhận xét:* đúng chiều Booking → Events (qua Contracts) và lý do chung (modular monolith, sau tách microservice). Thiếu chiều Events → Booking (**event**, không phải interface) và lý do cụ thể vì sao đọc thẳng bảng là xấu (schema thuộc về Events, quy tắc nghiệp vụ nằm ở Events).

**Câu hỏi 11 (buổi 110): Bus event trong process hoạt động thế nào, giới hạn của nó là gì (đã thấy gì khi handler lỗi)? Vì sao handler phải idempotent?**

- **Trả lời**:
  - **Hoạt động**: module phát gọi `IIntegrationEventPublisher.PublishAsync(event)`; `InProcessIntegrationEventPublisher` lấy mọi `IIntegrationEventHandler<TEvent>` đã đăng ký trong DI (cùng scope request) và gọi **lần lượt, chờ từng cái** — tất cả trong **cùng request**, cùng process, trước khi response trả về (thêm hạng vé xong là tồn kho đã có).
  - **Giới hạn**: event **không được lưu** ở đâu; handler chạy **sau** khi module phát đã `SaveChanges` → handler lỗi thì request 500 nhưng hạng vé đã nằm trong DB, tồn kho không có — hai module lệch nhau (đã thử); process sập / deploy giữa hai lần lưu cũng mất event; handler chậm làm request chậm; không thử lại. → Outbox (#68): ghi event cùng transaction với dữ liệu, worker gửi lại tới khi thành công; RabbitMQ (#64–65) cho chạy bất đồng bộ.
  - **Idempotent vì cùng một event có thể tới nhiều lần**: phát lại để bổ sung dữ liệu (`backfill-inventory` — đã thử 7 → 7), Outbox gửi lại sau lỗi mạng, RabbitMQ giao **ít nhất một lần** (at-least-once — handler xong nhưng chưa kịp ack thì bị giao lại). Handler kiểm tra "đã có tồn kho chưa" → lần 2 không đổi gì; khóa chính `ticket_type_id` chặn cuối.
  - *Nhận xét:* phần giới hạn đúng và đúng với điều đã thấy khi thử. Thiếu: mô tả bus hoạt động thế nào (DI tìm handler, gọi tuần tự trong cùng request) và lý do handler phải idempotent (event có thể tới nhiều lần).

**Câu hỏi 12 (buổi 110): Hai khách cùng giữ những vé cuối — TicketHub đảm bảo không bán quá bằng cách nào, người thua nhận gì? So sánh với UPDATE có điều kiện và `SELECT ... FOR UPDATE`.**

- **Trả lời**:
  - **TicketHub**: optimistic concurrency bằng cột hệ thống **`xmin`** (`TicketInventory.Version`, `IsRowVersion`). EF đọc `xmin` lúc nạp tồn kho, khi lưu sinh `UPDATE booking.ticket_inventory SET reserved = ... WHERE ticket_type_id = @id AND xmin = @đã_đọc`; người khác vừa sửa dòng → `xmin` đổi → 0 dòng → `DbUpdateConcurrencyException` → cả transaction rollback (đơn của người thua không được tạo).
  - **Người thua nhận**: **400** `Only 0 tickets left` nếu đọc sau khi người thắng đã lưu (thường gặp — đã thử `201 400 400`), hoặc **409** "The data was changed by someone else, please retry" nếu hai bên cùng đọc trước khi ai lưu (`xmin` chặn). Cả hai: không bán quá, 1 dòng `order_items`.
  - **So sánh**:
    - `UPDATE ... SET reserved = reserved + n WHERE ... AND quantity - reserved - sold >= n`: một câu SQL nguyên tử, không cần đọc trước, không có "người thua phải thử lại" (0 dòng = hết vé); nhưng quy tắc nằm trong SQL thay vì domain (`Reserve`), khó kết hợp nhiều bước trong entity.
    - `SELECT ... FOR UPDATE` (pessimistic): khóa dòng tới hết transaction → người sau **chờ** rồi đọc số mới (không 409); nhưng vé hot nhiều người tranh → xếp hàng, nghẽn, nguy cơ deadlock khi khóa nhiều dòng theo thứ tự khác nhau.
    - Redis `DECRBY`: cực nhanh, chịu tải lớn (flash sale); nhưng hai nơi giữ số liệu → phải đồng bộ với DB, Redis mất dữ liệu là sai.
    - `xmin` (optimistic): không khóa, rẻ khi ít tranh chấp, quy tắc giữ trong domain; nhiều tranh chấp → nhiều 409 / thử lại.
  - *Nhận xét:* nêu đúng tên 4 cách. Thiếu: cơ chế `xmin` hoạt động ra sao, người thua nhận gì (400 hoặc 409, đơn không được tạo) và so sánh ưu / nhược giữa các cách — câu hỏi yêu cầu so sánh.
