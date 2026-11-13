# Mục 18: Real-Time Communication — SignalR

> Roadmap: [roadmap.sh/aspnet-core](https://roadmap.sh/aspnet-core) → Real-Time Communication (SignalR Core) · Kế hoạch TECH: buổi #42
>
> Phiên bản: .NET 10 (SignalR có sẵn trong ASP.NET Core), client `@microsoft/signalr` 10.0.11, `Microsoft.AspNetCore.SignalR.StackExchangeRedis` 10.0.15. Làm **trên repo [TicketHub](https://github.com/Duon0402/TicketHub)**: hub `/hubs/events`, trang thử `/realtime.html` (Development).
>
> Tra nhanh: [CHEATSHEET.md](CHEATSHEET.md)

---

## 1. Mục tiêu bài học (Why & What)

- **Vấn đề giải quyết**:
  - *(Buổi 42)* Biết các cách đẩy dữ liệu từ server xuống client (polling, long polling, SSE, WebSocket) và SignalR đứng ở đâu.
  - *(Buổi 42)* Dựng **Hub** có kiểu (`Hub<T>`), dùng **group**, gửi thông báo từ ngoài hub bằng **`IHubContext`** — giữ Application không biết SignalR.
  - *(Buổi 42)* Viết client JavaScript: kết nối, nghe message, gọi hàm hub, **tự kết nối lại** và vào lại group.
  - *(Buổi 42)* Hiểu hai chuyện thực tế: **xác thực** trên WebSocket (token qua query string) và **chạy nhiều instance** (Redis backplane).

- **Vị trí trong lộ trình**:
  - Dựa trên mục 13 (Clean Architecture — `IEventNotifier` đảo chiều phụ thuộc), mục 11 (Redis — backplane dùng pub/sub), mục 14 (TicketHub, xác thực JWT từ Identity).
  - Sau mục này: tách Notification thành service (#62), RabbitMQ (#64–65) cho tin bắt buộc phải tới, Outbox (#68).

---

## 2. Bản chất kỹ thuật & Cơ chế bên dưới (Under the Hood)

### A. Đẩy dữ liệu từ server xuống client (buổi 42)

HTTP thường: client hỏi, server trả lời. Server **không tự gửi** được. Muốn "có sự kiện mới là trình duyệt biết ngay" thì có 4 cách:

| Cách | Làm thế nào | Ưu | Nhược |
|---|---|---|---|
| **Polling** | Client hỏi lại mỗi N giây | Đơn giản, HTTP thường | Trễ tới N giây; phần lớn request trả "không có gì" → tốn tải |
| **Long polling** | Client hỏi, server **giữ request** tới khi có tin (hoặc hết giờ) rồi trả; client hỏi tiếp ngay | Gần realtime, chạy mọi nơi | Mỗi tin một request mới; tốn kết nối |
| **Server-Sent Events (SSE)** | Một response HTTP **không đóng**, server ghi dần từng tin (`text/event-stream`) | Chuẩn trình duyệt, tự kết nối lại | **Một chiều** server → client; chỉ chữ |
| **WebSocket** | Nâng cấp kết nối HTTP (`101 Switching Protocols`) thành kênh **hai chiều**, giữ mở | Hai chiều, độ trễ thấp, chữ + nhị phân | Proxy / firewall cũ có thể chặn; phải tự lo kết nối lại, định dạng tin |

**SignalR** là thư viện của ASP.NET Core bọc cả ba cách realtime: tự chọn **WebSocket**, không được thì lùi xuống **SSE**, rồi **long polling**. Nó còn lo: định dạng tin (JSON hoặc MessagePack), gọi hàm hai chiều theo tên, group, tự kết nối lại, gửi cho đúng người dùng.

```mermaid
flowchart LR
    B["Trình duyệt: signalr.js"] -- "WebSocket / SSE / Long polling" --> H["Hub trên server"]
    S["Service: mở bán sự kiện"] --> X["IHubContext"]
    X --> H
    H -- "EventPublished" --> B
```

### B. Kết nối diễn ra thế nào (buổi 42)

1. Client gửi `POST /hubs/events/negotiate` → server trả danh sách transport hỗ trợ + `connectionToken`.
2. Client chọn transport tốt nhất (WebSocket) và mở kết nối.
3. Hai bên bắt tay giao thức (`json` hay `messagepack`), sau đó gửi tin qua lại tới khi một bên đóng.

Response negotiate thật (đã thử):

```json
{
  "negotiateVersion": 1,
  "connectionId": "7P7ePbMx8U8rSXm_alZpmg",
  "connectionToken": "9n2ZTvJbfLQt4leOA7Hygg",
  "availableTransports": [
    { "transport": "WebSockets", "transferFormats": ["Text", "Binary"] },
    { "transport": "ServerSentEvents", "transferFormats": ["Text"] },
    { "transport": "LongPolling", "transferFormats": ["Text", "Binary"] }
  ]
}
```

Client Node chọn `WebSocketTransport` (đã thử). Mỗi kết nối có một **`connectionId`**; mất kết nối rồi nối lại → **id mới**.

```mermaid
sequenceDiagram
    participant C as Trình duyệt
    participant S as TicketHub
    C->>S: POST /hubs/events/negotiate
    S-->>C: connectionToken + transports
    C->>S: GET /hubs/events?id=token (Upgrade: websocket)
    S-->>C: 101 Switching Protocols
    C->>S: invoke WatchEvent(id)
    S-->>C: kết quả
    Note over S: Ban tổ chức mở bán sự kiện
    S-->>C: EventPublished(message)
```

### C. Hub, client có kiểu, group, `IHubContext` (buổi 42)

```csharp
public interface IEventsClient                      // các hàm server gọi xuống client
{
    Task EventPublished(EventPublishedMessage message);
}

public class EventsHub : Hub<IEventsClient>         // client gọi lên: WatchEvent, UnwatchEvent
{
    public Task WatchEvent(Guid eventId) => Groups.AddToGroupAsync(Context.ConnectionId, $"event-{eventId}");
}

app.MapHub<EventsHub>("/hubs/events");
```

| Gửi tới | Trong hub | Ngoài hub (`IHubContext<EventsHub, IEventsClient>`) |
|---|---|---|
| Mọi kết nối | `Clients.All` | `Clients.All` |
| Người vừa gọi | `Clients.Caller` | — (ngoài hub không có "người gọi") |
| Mọi người trừ người gọi | `Clients.Others` | — |
| Một group | `Clients.Group("event-7")` | `Clients.Group("event-7")` |
| Mọi kết nối của một user | `Clients.User(userId)` | `Clients.User(userId)` |
| Một kết nối | `Clients.Client(connectionId)` | `Clients.Client(connectionId)` |

- **Hub có kiểu** (`Hub<IEventsClient>`): gọi `Clients.All.EventPublished(msg)` → sai tên / sai tham số lỗi lúc **biên dịch**. Hub thường (`Hub`) dùng `SendAsync("EventPublished", msg)` — gõ sai tên thì client im lặng không nhận.
- **Hub là transient**: mỗi lần client gọi một hàm là **một instance mới** → field trong hub không giữ được gì (đã thử: gọi `Count()` hai lần đều trả `1`). Trạng thái lưu ở chỗ khác (DB, Redis, singleton).
- **Group**: tên tùy ý, tự tạo khi có người vào, không cần khai báo; gửi tới group không ai → không lỗi (đã thử). Group gắn với **`connectionId`**, không lưu lại → **mất khi kết nối lại**.
- **`IHubContext`**: gửi từ service / endpoint / background job — **không** `new EventsHub()`.
- Clean Architecture: Application định nghĩa `IEventNotifier`, Api cài đặt bằng `IHubContext` (giống `IEventCacheInvalidator` ở mục 11) → Application không tham chiếu SignalR.

Lỗi trong hub (đã thử):

| Hub làm gì | Client nhận |
|---|---|
| Ném `InvalidOperationException("secret db info")` | `An unexpected error occurred invoking 'Boom' on the server.` — **giấu** chi tiết |
| Ném `HubException("Event not found")` | `... HubException: Event not found` — message **đi tới client** |
| Gọi hàm không có | `Failed to invoke 'Nope' due to an error on the server. HubException: Method does not exist.` |
| Gửi `"abc"` cho tham số `Guid` / thiếu tham số | `Failed to invoke 'WatchGuid' due to an error on the server.` |
| Gửi tin 40 KB | Server đóng kết nối: `The maximum message size of 32768B was exceeded` (mặc định 32 KB, chỉnh bằng `MaximumReceiveMessageSize`) |

→ Lỗi muốn cho người dùng thấy thì ném `HubException`; `EnableDetailedErrors = true` chỉ bật ở Development.

### D. Client JavaScript (buổi 42)

```js
const connection = new signalR.HubConnectionBuilder()
    .withUrl("/hubs/events")
    .withAutomaticReconnect()                   // chờ 0, 2, 10, 30 giây giữa các lần thử rồi bỏ cuộc
    .build();

connection.on("EventPublished", m => console.log(m.title));      // tên field camelCase
connection.onreconnected(id => connection.invoke("WatchEvent", eventId));   // vào lại group

await connection.start();
await connection.invoke("WatchEvent", eventId);  // invoke: chờ kết quả / lỗi; send: gửi đi, không chờ
```

- Tên message **không phân biệt hoa thường**: `on("eventpublished", ...)` vẫn nhận `EventPublished` (đã thử). Server gửi message mà client không nghe → client chỉ in cảnh báo `No client method with the name 'nohandler' found.`
- **Kết nối lại** (đã thử, tắt server rồi bật lại): client báo `reconnecting` ngay (`WebSocket closed with status code: 1006`), chờ 0, 2, 10, 30 giây giữa các lần thử — tức thử ở giây **0, 2, 12, 42** sau khi mất kết nối → nối lại ở lần thử giây ~12 với **`connectionId` mới**. Không gọi lại `WatchEvent` trong `onreconnected` → **không nhận** tin của group nữa; có gọi lại → nhận bình thường. Server tắt quá ~42 giây → client bỏ cuộc, `onclose`.
- `start()` lần đầu thất bại thì **không** tự thử lại — `withAutomaticReconnect` chỉ lo kết nối đã từng thành công.

### E. Xác thực và chạy nhiều instance (buổi 42)

**Token trên WebSocket.** Trình duyệt không cho gắn header `Authorization` khi mở WebSocket / SSE → client JS gửi token qua **query string** `?access_token=...`. JwtBearer mặc định **không đọc** query → phải tự đọc:

```csharp
options.Events = new JwtBearerEvents
{
    OnMessageReceived = context =>
    {
        var token = context.Request.Query["access_token"];
        if (!string.IsNullOrEmpty(token) && context.HttpContext.Request.Path.StartsWithSegments("/hubs"))
        {
            context.Token = token;
        }
        return Task.CompletedTask;
    }
};
// client: .withUrl("/hubs/secure", { accessTokenFactory: () => token })
```

| Thử với hub `[Authorize]` (đã thử) | Kết quả |
|---|---|
| Negotiate không token | **401** |
| Negotiate có header `Authorization` | 200 |
| Mở WebSocket với `?access_token=` — **chưa** có `OnMessageReceived` | **401** |
| Như trên, **có** `OnMessageReceived` | **101** — kết nối được |

Token nằm trong URL → có thể lọt vào log của proxy / server (đã thử: log `Microsoft.AspNetCore` mức `Information` ghi nguyên token) → chỉ chấp nhận ở đường dẫn `/hubs`, không log query string, token sống ngắn, HTTPS (xem bẫy 4.G).

**`Clients.User(...)` cần `UserIdentifier`.** Mặc định SignalR lấy claim `ClaimTypes.NameIdentifier`. TicketHub tắt `MapInboundClaims` (claim giữ tên gốc `sub`) → `Context.UserIdentifier` = **null** → `Clients.User("u-42")` không tới ai (đã thử). Sửa: tự cài `IUserIdProvider` (đã thử: `UserIdentifier = u-42`, nhận được tin):

```csharp
public class SubUserIdProvider : IUserIdProvider
{
    public string? GetUserId(HubConnectionContext connection) => connection.User.FindFirst("sub")?.Value;
}
builder.Services.AddSingleton<IUserIdProvider, SubUserIdProvider>();
```

**Nhiều instance.** Mỗi instance chỉ biết các kết nối **của chính nó**. Chạy 2 instance sau load balancer: service ở instance B gửi `Clients.All` → chỉ client nối vào B nhận, client nối vào A **không** (đã thử). Cách giải:

| Cách | Làm gì |
|---|---|
| **Redis backplane** (`AddStackExchangeRedis`) | Mọi instance publish / subscribe tin qua Redis pub/sub → instance nào cũng phát được cho mọi client (đã thử: nhận cả tin từ instance kia) |
| **Azure SignalR Service** | Dịch vụ giữ hộ mọi kết nối; app chỉ gửi tin lên đó |
| **Sticky session** | Load balancer giữ một client ở một instance — **bắt buộc** khi dùng SSE / long polling (negotiate và các request sau phải vào cùng instance); WebSocket thuần thì không cần |

```mermaid
flowchart LR
    C1["Client 1"] --> A["Instance A"]
    C2["Client 2"] --> B["Instance B"]
    B -- "publish tin" --> R["Redis pub/sub"]
    R -- "chuyển tin" --> A
    R -- "chuyển tin" --> B
    A --> C1
    B --> C2
```

SignalR **không** thay message broker: tin chỉ tới ai **đang kết nối lúc đó** — mất kết nối thì mất tin, không lưu, không thử lại. Dùng cho thông báo "nice to have" trên giao diện; việc bắt buộc phải xảy ra (gửi email, cập nhật đơn) đi qua broker / Outbox (#68).

---

## 3. Code & Kịch Bản Thực Hành (Code & Verify)

### A. Thông báo sự kiện realtime — TicketHub (buổi 42)

**Đã làm sẵn:**
- `IEventNotifier` trong `Events.Application/Abstractions.cs`; `OrganizerEventService` gọi `EventPublishedAsync` / `EventCancelledAsync` **sau** khi lưu và xóa cache.
- `TicketHub.Api/Realtime/`: `IEventsClient` + 2 record message; khung `EventsHub` (có `GroupName(eventId)`); khung `SignalREventNotifier` (đã nhận `IHubContext<EventsHub, IEventsClient>`).
- `Program.cs`: `AddSignalR()`, đăng ký `IEventNotifier` → `SignalREventNotifier`; ở Development thêm `UseStaticFiles()` để mở `/realtime.html`.
- `wwwroot/realtime.html`: giao diện (trạng thái, ô id sự kiện, nút Theo dõi / Bỏ theo dõi, nhật ký), script `@microsoft/signalr` 10.0.11 từ jsDelivr.
- Package `Microsoft.AspNetCore.SignalR.StackExchangeRedis` 10.0.15 (cho bước 5; bản 10.0.14 bị cảnh báo lỗ hổng NU1903).

**Bạn viết** (`TODO (buổi #42)`):
1. `EventsHub.WatchEvent` / `UnwatchEvent`: thêm / bỏ `Context.ConnectionId` khỏi group.
2. `Program.cs`: `MapHub<EventsHub>("/hubs/events")`.
3. `SignalREventNotifier`: mở bán → `Clients.All`; hủy → `Clients.Group(EventsHub.GroupName(eventId))`.
4. `realtime.html`: tạo connection (tự kết nối lại), nghe 2 message, `start()`, nút Theo dõi / Bỏ theo dõi, `onreconnected` vào lại group.
5. (Sau khi chạy xong 1–4) Redis backplane: `.AddStackExchangeRedis(...)` sau `AddSignalR()` (cần `using StackExchange.Redis;`).

**Chạy thử:** TicketHub như thường (5200, cần Identity để lấy token ban tổ chức) → mở **2 tab** `http://localhost:5200/realtime.html` → tab A dán id sự kiện X, bấm Theo dõi → dùng `TicketHub.Api.http` tạo + thêm hạng vé + **mở bán** sự kiện Y, rồi **hủy** sự kiện X (X phải đã mở bán).

**Đoán trước khi chạy:**
1. Mở bán sự kiện Y: tab nào hiện "Mở bán"? Tab A (đang theo dõi X), tab B (không theo dõi gì), hay cả hai?
2. Hủy sự kiện X: tab nào hiện "Đã hủy"?
3. Hai tab vẫn mở, bạn **tắt TicketHub** rồi bật lại (mất ~5–10 giây). Trạng thái trên trang đổi thế nào, sau khoảng bao lâu thì "connected" lại? `connectionId` có giữ nguyên? Nếu bạn tắt lâu hơn 1 phút thì sao?
4. Giả sử `onreconnected` **không** gọi lại `WatchEvent`. Sau khi TicketHub bật lại, hủy một sự kiện tab A đang theo dõi — tab A có nhận không?
5. Trong `EventsHub`, nếu lưu danh sách id đang theo dõi vào một field `private readonly List<Guid> _watched = new();` rồi viết thêm hàm `GetWatched()` trả field đó — gọi `WatchEvent(X)` xong gọi `GetWatched()` được gì? Và gõ id `"abc"` vào ô rồi bấm Theo dõi thì trang báo gì?
6. Chạy **2 instance** TicketHub (5200 và 5201). Tab mở ở 5200; mở bán sự kiện bằng request gửi tới **5201**. Tab có nhận không? Thêm Redis backplane (bước 5) rồi thử lại thì sao?

<details>
<summary>Kết quả (mở sau khi tự chạy)</summary>

1. **Cả hai** — mở bán gửi `Clients.All`, không liên quan group.
2. **Chỉ tab A** — hủy gửi tới group `event-{X}`, chỉ tab đã `WatchEvent(X)` ở trong group.
3. Ngay khi tắt: **reconnecting** (WebSocket đóng với mã 1006). Client thử lại ở giây **0, 2, 12, 42** sau khi mất kết nối (chờ 0, 2, 10, 30 giây giữa các lần) → TicketHub bật lại trong ~10 giây thì nối lại ở lần thử giây **12**; lâu hơn thì lần giây 42. **`connectionId` mới.** Tắt quá ~42 giây → lần thử cuối thất bại, client bỏ cuộc → **disconnected**, phải tải lại trang.
4. **Không** — group gắn với `connectionId` cũ; kết nối mới chưa ở group nào. Vì vậy trang giữ `watched` và gọi lại `WatchEvent` trong `onreconnected`.
5. **Danh sách rỗng** — hub transient, mỗi lần gọi là một instance mới (đã thử: `Count()` hai lần đều `1`). `"abc"` → `Failed to invoke 'WatchEvent' due to an error on the server.` (không bind được `Guid`; chi tiết bị giấu).
6. Không backplane: **không nhận** — instance 5201 chỉ biết kết nối của chính nó. Có Redis backplane: **nhận** — 5201 publish qua Redis, 5200 phát xuống tab.

</details>

### B. Chạy 2 instance (bước 5) (buổi 42)

```
:: cửa sổ 1 — instance thường của bạn (5200)
:: cửa sổ 2 — instance thứ hai
dotnet run --project src/TicketHub.Api --no-launch-profile --urls http://localhost:5201 --environment Development
```

Mở bán bằng `.http` với `@host = http://localhost:5201`, tab vẫn mở ở 5200. Thêm backplane → chạy lại cả hai instance → thử lại. `docker exec tickethub-redis redis-cli PUBSUB CHANNELS "tickethub-signalr*"` để xem các kênh SignalR tạo trong Redis.

---

## 4. Bẫy thường gặp & Best Practices (Gotchas)

### A. Quên vào lại group sau khi kết nối lại (buổi 42)

Group gắn với `connectionId`; kết nối lại = id mới, group trống. Client phải nhớ mình đang theo dõi gì và gọi lại trong `onreconnected` (hoặc server tự thêm lại trong `OnConnectedAsync` dựa trên dữ liệu đã lưu).

### B. Lưu trạng thái trong field của hub (buổi 42)

Hub transient — field mất sau mỗi lần gọi. Trạng thái theo kết nối: `Context.Items`; dùng chung: singleton / Redis / DB.

### C. Hub `[Authorize]` mà không đọc `access_token` từ query (buổi 42)

Negotiate qua được (có header) nhưng mở WebSocket bị **401** → trình duyệt lùi xuống transport khác hoặc lỗi kết nối. Thêm `OnMessageReceived`; giới hạn ở đường dẫn `/hubs`.

### D. `Clients.User(...)` không tới ai (buổi 42)

`MapInboundClaims = false` → không có claim `NameIdentifier` → `UserIdentifier` null. Cài `IUserIdProvider` đọc `sub`.

### E. Nhiều instance không có backplane (buổi 42)

Chạy local một instance thì chạy đúng; lên production 2+ instance thì người dùng chỉ "thỉnh thoảng" nhận được tin — khó tìm nguyên nhân. Redis backplane / Azure SignalR Service; SSE / long polling cần thêm sticky session.

### F. Coi SignalR như hàng đợi tin cậy (buổi 42)

Tin không được lưu: client mất kết nối đúng lúc đó → mất tin. Thông báo trên UI thì được; việc bắt buộc (email xác nhận, cập nhật đơn) dùng broker / Outbox. Gửi thông báo **sau** khi lưu DB thành công, không gửi trong lúc transaction còn có thể rollback.

### G. Token trong query string lọt vào log (buổi 42)

Đã thử: bật log `Microsoft.AspNetCore` ở mức `Information` → dòng `Request starting HTTP/1.1 GET http://localhost:5391/hubs/secure?id=...&access_token=eyJhbGciOiJIUzI1NiIs...` ghi **nguyên token** vào log. Ai đọc được log (Seq, file, đồng nghiệp, công cụ giám sát) là dùng lại được token tới khi hết hạn.

Token trong URL có thể lộ ở: log của chính app, log của reverse proxy / load balancer / API gateway (nginx, IIS, Azure Front Door ghi cả URL), công cụ APM. **Không** lộ trên đường truyền nếu dùng HTTPS / WSS (query string được mã hóa cùng request; chỉ tên miền lộ qua SNI) và WebSocket không vào lịch sử trình duyệt hay header `Referer`.

Giảm rủi ro:
- Chỉ đọc `access_token` ở đường dẫn `/hubs` (đoạn `StartsWithSegments("/hubs")`).
- Giữ `Microsoft.AspNetCore` ở `Warning` (TicketHub đang vậy); Serilog request logging ghi `RequestPath` **không** kèm query → an toàn. Cấu hình proxy không log query string, hoặc che (`access_token=***`).
- Access token sống ngắn (TicketHub / Identity: vài phút tới 1 giờ); luôn HTTPS.
- Cách chặt hơn: client gọi một endpoint có `Authorization` header để đổi lấy **vé kết nối dùng một lần, sống ~30 giây**, rồi đưa vé đó vào query thay cho access token; hoặc dùng **cookie** (cùng site) — trình duyệt tự gửi cookie khi mở WebSocket.
- Client .NET / Node gửi được header khi mở WebSocket → không cần query (đã thử: request WebSocket của client Node không có `access_token` trong URL). Chỉ trình duyệt mới bị giới hạn này.

---

## 5. Câu hỏi tự vấn kiểm tra (Self-Check Q&A)

**Câu hỏi 1 (buổi 42): Polling, long polling, SSE, WebSocket khác nhau thế nào? SignalR giúp gì so với tự dùng WebSocket? Negotiate để làm gì?**

- **Trả lời**:
  - **Polling**: client hỏi lại mỗi N giây → trễ tới N giây, phần lớn request trả "không có gì" (tốn tải).
  - **Long polling**: client hỏi, server **giữ request** tới khi có tin / hết giờ rồi trả, client hỏi tiếp ngay → gần realtime, nhưng mỗi tin một request mới.
  - **SSE**: một response HTTP không đóng (`text/event-stream`), server ghi dần từng tin → **một chiều** server → client, chỉ chữ, trình duyệt tự kết nối lại.
  - **WebSocket**: nâng cấp kết nối HTTP (`101 Switching Protocols`) thành kênh **hai chiều** giữ mở → độ trễ thấp, chữ + nhị phân; proxy / firewall cũ có thể chặn.
  - **SignalR thêm gì so với tự dùng WebSocket**: (1) tự **lùi transport** WebSocket → SSE → long polling khi môi trường không hỗ trợ; (2) **gọi hàm theo tên** hai chiều (`invoke("WatchEvent", id)`, `Clients.All.EventPublished(msg)`) thay vì tự định dạng / phân loại tin; (3) serialize JSON / MessagePack; (4) **group, user, connection** có sẵn; (5) **tự kết nối lại** phía client; (6) tích hợp xác thực ASP.NET Core; (7) **scale-out** bằng Redis backplane / Azure SignalR Service. Tự viết WebSocket thuần thì phải làm hết những thứ đó.
  - **Negotiate** (`POST /hubs/events/negotiate`): server trả danh sách **transport hỗ trợ** + `connectionToken` / `connectionId` → client chọn transport tốt nhất rồi mở kết nối bằng token đó. Nhiều instance dùng SSE / long polling thì negotiate và các request sau phải vào **cùng instance** → sticky session.
  - *Nhận xét:* định nghĩa 4 cách đúng nhưng thiếu ưu / nhược. Ý "SignalR giúp gì" chưa đúng trọng tâm — câu trả lời mô tả WebSocket, chưa nêu những gì SignalR **thêm vào** (fallback, gọi hàm theo tên, group, tự kết nối lại, scale-out). Negotiate đúng ý chính, thiếu `connectionToken`.

**Câu hỏi 2 (buổi 42): Hub và `IHubContext` khác nhau thế nào, khi nào dùng cái nào? Group hoạt động ra sao, vì sao phải vào lại group sau khi kết nối lại? Vì sao TicketHub để Application gọi `IEventNotifier` thay vì gọi hub trực tiếp?**

- **Trả lời**:
  - **Hub**: code chạy **khi client gọi lên** (`invoke("WatchEvent", id)`) — có ngữ cảnh của kết nối đang gọi: `Context.ConnectionId`, `Context.User`, `Clients.Caller` / `Others`, `Groups`. Hub transient, sống trong đúng một lần gọi.
  - **`IHubContext<THub>`**: gửi tin **từ ngoài hub** — service, endpoint, background job (TicketHub: `SignalREventNotifier` sau khi mở bán / hủy). Không có "người gọi" → không có `Caller` / `Others` / `Context`; vẫn có `Clients.All` / `Group` / `User` / `Client`, `Groups`. **Không** `new` hub để gửi.
  - Cả hai gửi tới **cùng** các kết nối của hub đó — khác nhau ở **ai kích hoạt**: client gọi lên → hub; server tự có chuyện cần báo → `IHubContext`.
  - **Group**: tên tùy ý, tự có khi có kết nối đầu tiên vào, không khai báo trước; gửi tới group trống không lỗi. Group là danh sách **`connectionId`**, giữ trong bộ nhớ (hoặc qua backplane), **không** lưu lâu dài. Kết nối lại → `connectionId` **mới** → kết nối mới không ở group nào → client phải gọi lại `WatchEvent` (TicketHub: `onreconnected` duyệt `watched`), hoặc server tự thêm trong `OnConnectedAsync` dựa trên dữ liệu đã lưu.
  - **`IEventNotifier`**: Application chỉ biết "báo sự kiện vừa mở bán / hủy", không biết SignalR (đảo chiều phụ thuộc, mục 13 — giống `IEventCacheInvalidator`). Lợi: Application không tham chiếu package SignalR; đổi cách báo (sau #62 Notification tách service → phát qua broker) chỉ đổi phần cài đặt; test truyền bản giả / no-op.
  - *Nhận xét:* ý Hub / `IHubContext` chưa đúng — không phải "người trong hub" và "người ngoài hub" (hai bên gửi tới cùng những kết nối), mà khác ở **chỗ code chạy**: trong lần client gọi lên hay từ service bên ngoài. Group thiếu ý chính "danh sách `connectionId`, mất khi kết nối lại" (dù bạn đã suy ra đúng ở câu đoán 4). `IEventNotifier` đúng hướng, nên nói rõ tên nguyên tắc: Application không phụ thuộc hạ tầng.

**Câu hỏi 3 (buổi 42): Chạy TicketHub 2 instance thì SignalR gặp vấn đề gì, giải quyết thế nào? Hub cần đăng nhập thì token đi qua WebSocket bằng cách nào? Vì sao SignalR không thay được message broker?**

- **Trả lời**:
  - **2 instance**: mỗi instance chỉ biết kết nối **của chính nó** (socket mở trên đúng máy đó) → instance B gửi `Clients.All` thì client nối vào A không nhận (đã thử). Giải: **Redis backplane** (`AddSignalR().AddStackExchangeRedis(...)`) — mọi instance `SUBSCRIBE` kênh chung, gửi = `PUBLISH` → instance nào cũng phát xuống kết nối của mình; hoặc **Azure SignalR Service** giữ hộ mọi kết nối. SSE / long polling cần thêm **sticky session**.
  - Backplane **không phải** distributed cache: cache = `GET` / `SET` lưu để đọc lại; backplane = `PUBLISH` / `SUBSCRIBE` đẩy tin ngay, không lưu. Cùng Redis, khác tính năng.
  - **Token**: API WebSocket / `EventSource` của **trình duyệt** chỉ nhận URL, không cho gắn header → client JS gửi negotiate bằng header, còn mở WebSocket / SSE thì gửi `?access_token=...`. Server: JwtBearer mặc định chỉ đọc header → tự đọc query trong `OnMessageReceived`, chỉ ở đường dẫn `/hubs`. Client .NET / Node gắn header được. Token trong URL có thể lọt vào log (bẫy 4.G).
  - **Không thay message broker**: tin SignalR chỉ tới ai **đang kết nối đúng lúc gửi** — không lưu, không xác nhận đã nhận, không thử lại. Tab mất kết nối 13 giây mà có tin hủy trong lúc đó → **mất luôn**; kết nối lại chỉ vào lại group, không nhận bù. Broker (RabbitMQ…) **lưu** tin tới khi consumer xác nhận (ack), consumer tắt lúc gửi thì bật lại vẫn nhận, lỗi thì thử lại → dùng cho việc **bắt buộc xảy ra** (email xác nhận, cập nhật đơn, đồng bộ giữa service). SignalR cho thông báo trên giao diện; muốn không mất tin thì client tải lại dữ liệu sau khi kết nối lại.
  - *Nhận xét:* vấn đề 2 instance đúng; giải pháp nói "distributed cache" chưa chính xác (là pub/sub backplane). Token: biết dùng query nhưng chưa biết vì sao (giới hạn của API trình duyệt). Ý broker đúng trọng tâm (tin mất khi đang mất kết nối), thiếu phần broker làm được gì (lưu, ack, thử lại).

---

## 6. Các buổi trong mục

- [x] **Buổi 42:** SignalR Core: dựng Hub thông báo realtime *(mục 2.A–E, 3.A–B, 4.A–G · làm trên TicketHub)*
