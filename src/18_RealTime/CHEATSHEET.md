# Real-Time Communication với SignalR — Sổ tay tra cứu (Mục 18)

> Ôn nhanh: lý thuyết ngắn, cú pháp, ví dụ, sơ đồ. Bài học chi tiết và thực hành: [README.md](README.md). Code thật: repo `D:\MyData\MyProjects\TicketHub` (`src/TicketHub.Api/Realtime/`, `wwwroot/realtime.html`).
>
> Phiên bản: .NET 10 (SignalR có sẵn trong ASP.NET Core), client `@microsoft/signalr` 10.0.11, `Microsoft.AspNetCore.SignalR.StackExchangeRedis` 10.0.15.

## Mục lục

- [1. Đẩy dữ liệu từ server xuống client](#1-đẩy-dữ-liệu-từ-server-xuống-client)
- [2. SignalR là gì, kết nối diễn ra thế nào](#2-signalr-là-gì-kết-nối-diễn-ra-thế-nào)
- [3. Hub phía server](#3-hub-phía-server)
- [4. Gửi tin: Clients, group, user](#4-gửi-tin-clients-group-user)
- [5. Gửi từ ngoài hub: IHubContext](#5-gửi-từ-ngoài-hub-ihubcontext)
- [6. Client JavaScript](#6-client-javascript)
- [7. Kết nối lại](#7-kết-nối-lại)
- [8. Lỗi và giới hạn](#8-lỗi-và-giới-hạn)
- [9. Xác thực](#9-xác-thực)
- [10. Nhiều instance: backplane](#10-nhiều-instance-backplane)
- [11. SignalR và message broker](#11-signalr-và-message-broker)
- [12. Bẫy hay gặp](#12-bẫy-hay-gặp)
- [13. Câu hỏi phỏng vấn hay gặp](#13-câu-hỏi-phỏng-vấn-hay-gặp)

---

## 1. Đẩy dữ liệu từ server xuống client

HTTP thường: client hỏi, server trả lời — server **không tự gửi** được.

| Cách | Làm thế nào | Ưu | Nhược |
|---|---|---|---|
| **Polling** | Client hỏi lại mỗi N giây | Đơn giản | Trễ tới N giây, phần lớn request trả "không có gì" |
| **Long polling** | Server **giữ request** tới khi có tin / hết giờ; client hỏi tiếp ngay | Gần realtime, chạy mọi nơi | Mỗi tin một request mới |
| **SSE** | Một response không đóng (`text/event-stream`), server ghi dần | Chuẩn trình duyệt, tự nối lại | **Một chiều**, chỉ chữ |
| **WebSocket** | Nâng cấp HTTP (`101 Switching Protocols`) thành kênh **hai chiều** | Độ trễ thấp, chữ + nhị phân | Proxy cũ có thể chặn; tự lo nối lại, định dạng tin |

```mermaid
sequenceDiagram
    participant C as Client
    participant S as Server
    Note over C,S: Polling
    C->>S: có gì mới không?
    S-->>C: không
    C->>S: có gì mới không?
    S-->>C: có: tin 1
    Note over C,S: WebSocket
    C->>S: Upgrade: websocket
    S-->>C: 101 Switching Protocols
    S-->>C: tin 1
    S-->>C: tin 2
    C->>S: gọi hàm
```

---

## 2. SignalR là gì, kết nối diễn ra thế nào

SignalR = thư viện realtime của ASP.NET Core, bọc ba transport và thêm:

| SignalR thêm | So với WebSocket thuần |
|---|---|
| Tự lùi transport: WebSocket → SSE → long polling | Tự viết fallback |
| **Gọi hàm theo tên** hai chiều | Tự định dạng / phân loại tin |
| JSON hoặc MessagePack | Tự serialize |
| Group, user, connection | Tự quản lý danh sách socket |
| Client tự kết nối lại | Tự viết |
| Xác thực ASP.NET Core | Tự đọc token |
| Scale-out (Redis, Azure SignalR Service) | Tự làm pub/sub |

### Negotiate → kết nối

```json
// POST /hubs/events/negotiate?negotiateVersion=1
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
    S-->>C: EventPublished(message)
```

Mỗi kết nối một **`connectionId`**; nối lại → id **mới**.

---

## 3. Hub phía server

```csharp
// Hàm server gọi xuống client
public interface IEventsClient
{
    Task EventPublished(EventPublishedMessage message);
    Task EventCancelled(EventCancelledMessage message);
}

public record EventPublishedMessage(Guid EventId, string Title, DateTime StartsAt);

// Hàm client gọi lên server
public class EventsHub : Hub<IEventsClient>
{
    public static string GroupName(Guid eventId) => $"event-{eventId}";

    public Task WatchEvent(Guid eventId) => Groups.AddToGroupAsync(Context.ConnectionId, GroupName(eventId));

    public Task UnwatchEvent(Guid eventId) => Groups.RemoveFromGroupAsync(Context.ConnectionId, GroupName(eventId));

    public override Task OnConnectedAsync() => base.OnConnectedAsync();
    public override Task OnDisconnectedAsync(Exception? exception) => base.OnDisconnectedAsync(exception);
}
```

```csharp
builder.Services.AddSignalR();
app.MapHub<EventsHub>("/hubs/events");
```

| | Hub có kiểu `Hub<IEventsClient>` | Hub thường `Hub` |
|---|---|---|
| Gửi | `Clients.All.EventPublished(msg)` | `Clients.All.SendAsync("EventPublished", msg)` |
| Sai tên / tham số | Lỗi **biên dịch** | Client im lặng không nhận |

**Context trong hub**: `Context.ConnectionId`, `Context.User`, `Context.UserIdentifier`, `Context.Items` (dữ liệu theo kết nối), `Context.ConnectionAborted`.

**Hub là transient** — mỗi lần client gọi một hàm là một instance mới:

```csharp
private int _counter;
public int Count() => ++_counter;   // gọi 2 lần → 1, 1 (đã thử)
```

---

## 4. Gửi tin: Clients, group, user

| Gửi tới | Cú pháp | Trong hub | Ngoài hub |
|---|---|---|---|
| Mọi kết nối | `Clients.All` | ✅ | ✅ |
| Người vừa gọi | `Clients.Caller` | ✅ | ❌ |
| Mọi người trừ người gọi | `Clients.Others` | ✅ | ❌ |
| Một group | `Clients.Group("event-7")` | ✅ | ✅ |
| Group trừ người gọi | `Clients.OthersInGroup("event-7")` | ✅ | ❌ |
| Mọi kết nối của một user | `Clients.User(userId)` | ✅ | ✅ |
| Một kết nối | `Clients.Client(connectionId)` | ✅ | ✅ |
| Trừ vài kết nối | `Clients.AllExcept(ids)` | ✅ | ✅ |

### Group

- Danh sách **`connectionId`**; tên tùy ý, tự có khi có kết nối đầu tiên vào.
- Gửi tới group trống → không lỗi.
- **Không lưu lâu dài**; kết nối lại = id mới = không ở group nào.

Ví dụ (TicketHub, đã chạy): tab A `WatchEvent(X)`, tab B không theo dõi gì.

| Server gửi | Tab A | Tab B |
|---|---|---|
| `Clients.All.EventPublished(Y)` | ✅ | ✅ |
| `Clients.Group("event-X").EventCancelled(X)` | ✅ | ❌ |

```mermaid
flowchart LR
    S["Server: Clients.Group event-X"] --> G["Group event-X"]
    G --> A["Tab A: connectionId a1"]
    B["Tab B: connectionId b1"]
    ALL["Server: Clients.All"] --> A
    ALL --> B
```

### User

`Clients.User(id)` gửi tới **mọi kết nối** (nhiều tab, nhiều thiết bị) có `Context.UserIdentifier == id`. Mặc định lấy claim `ClaimTypes.NameIdentifier` — xem [9.2](#92-useridentifier-và-iuseridprovider).

---

## 5. Gửi từ ngoài hub: IHubContext

| | Hub | `IHubContext<THub>` |
|---|---|---|
| Chạy khi | **Client gọi lên** | **Server tự có việc** (service, endpoint, job) |
| Có người gọi (`Caller`, `Context`) | ✅ | ❌ |
| Gửi tới | Cùng các kết nối của hub | Cùng các kết nối của hub |

```csharp
// Application: không biết SignalR
public interface IEventNotifier
{
    Task EventPublishedAsync(Guid eventId, string title, DateTime startsAt, CancellationToken cancellationToken);
    Task EventCancelledAsync(Guid eventId, string title, CancellationToken cancellationToken);
}

// Api: cài đặt bằng IHubContext
public class SignalREventNotifier(IHubContext<EventsHub, IEventsClient> hubContext) : IEventNotifier
{
    public Task EventPublishedAsync(Guid eventId, string title, DateTime startsAt, CancellationToken ct)
        => hubContext.Clients.All.EventPublished(new EventPublishedMessage(eventId, title, startsAt));

    public Task EventCancelledAsync(Guid eventId, string title, CancellationToken ct)
        => hubContext.Clients.Group(EventsHub.GroupName(eventId)).EventCancelled(new EventCancelledMessage(eventId, title));
}

builder.Services.AddScoped<IEventNotifier, SignalREventNotifier>();
```

```csharp
// OrganizerEventService.PublishAsync — báo SAU khi đã lưu
@event.Publish(Now);
await _unitOfWork.SaveChangesAsync(cancellationToken);
await _notifier.EventPublishedAsync(eventId, @event.Title, @event.StartsAt, cancellationToken);
```

```mermaid
flowchart LR
    API["POST publish"] --> SVC["OrganizerEventService"]
    SVC --> DB["SaveChanges"]
    SVC --> N["IEventNotifier"]
    N --> IMPL["SignalREventNotifier"]
    IMPL --> HC["IHubContext"]
    HC --> TAB["Trình duyệt"]
```

Không `new EventsHub()` để gửi.

---

## 6. Client JavaScript

```html
<script src="https://cdn.jsdelivr.net/npm/@microsoft/signalr@10.0.11/dist/browser/signalr.min.js"></script>
```

```js
const connection = new signalR.HubConnectionBuilder()
    .withUrl("/hubs/events")
    .withAutomaticReconnect()
    .configureLogging(signalR.LogLevel.Information)
    .build();

// Server gọi xuống — field record C# thành camelCase
connection.on("EventPublished", m => console.log(m.title, m.eventId));
connection.off("EventPublished");                 // bỏ nghe

await connection.start();

// Client gọi lên
await connection.invoke("WatchEvent", eventId);   // chờ kết quả / lỗi
connection.send("WatchEvent", eventId);           // gửi đi, không chờ kết quả

await connection.stop();
```

| | `invoke` | `send` |
|---|---|---|
| Trả về | Kết quả của hàm hub | Chỉ biết đã gửi đi |
| Hub lỗi | Promise reject → `catch` | Không biết |

- Tên message **không phân biệt hoa thường**: `on("eventpublished")` vẫn nhận `EventPublished` (đã thử).
- Server gửi message client không nghe → client chỉ cảnh báo `No client method with the name 'x' found.`
- Client .NET: `Microsoft.AspNetCore.SignalR.Client`, cú pháp tương tự (`HubConnectionBuilder`, `On<T>`, `InvokeAsync`).

---

## 7. Kết nối lại

```js
connection.onreconnecting(error => setStatus("reconnecting"));
connection.onreconnected(async connectionId => {          // id MỚI
    for (const id of watched) {
        await connection.invoke("WatchEvent", id);        // vào lại group
    }
});
connection.onclose(error => setStatus("disconnected"));    // hết lượt thử
```

| Lần thử | Chờ trước đó | Tính từ lúc mất kết nối |
|---|---|---|
| 1 | 0 s | 0 s |
| 2 | 2 s | 2 s |
| 3 | 10 s | 12 s |
| 4 | 30 s | 42 s |
| Hết | — | `onclose` |

Đã chạy trên TicketHub: tắt server lúc 1:52:13 → `reconnecting` (WebSocket `1006`) → nối lại 1:52:26 (13 s, lần thử giây 12), `connectionId` mới, "Đã theo dõi lại 2 sự kiện".

```mermaid
stateDiagram-v2
    [*] --> Connecting: start
    Connecting --> Connected: thành công
    Connecting --> Disconnected: lỗi lần đầu, không tự thử lại
    Connected --> Reconnecting: mất kết nối
    Reconnecting --> Connected: nối lại, connectionId mới
    Reconnecting --> Disconnected: hết lượt thử
    Disconnected --> [*]
```

- `start()` lần đầu thất bại → **không** tự thử lại; tự `catch` rồi thử lại nếu cần.
- Tự đặt lịch: `.withAutomaticReconnect([0, 1000, 5000, 10000])`.
- Tin gửi trong lúc mất kết nối **mất luôn** → sau `onreconnected` nên tải lại dữ liệu từ API nếu cần đầy đủ.

---

## 8. Lỗi và giới hạn

| Hub làm gì | Client nhận (đã thử) |
|---|---|
| Ném `InvalidOperationException("secret db info")` | `An unexpected error occurred invoking 'Boom' on the server.` |
| Ném `HubException("Event not found")` | `... HubException: Event not found` |
| Gọi hàm không có | `Failed to invoke 'Nope' ... HubException: Method does not exist.` |
| `"abc"` cho tham số `Guid` / thiếu tham số | `Failed to invoke 'WatchGuid' due to an error on the server.` |
| Gửi tin 40 KB | Server đóng kết nối: `The maximum message size of 32768B was exceeded` |

```csharp
builder.Services.AddSignalR(options =>
{
    options.EnableDetailedErrors = builder.Environment.IsDevelopment();   // lộ chi tiết exception
    options.MaximumReceiveMessageSize = 64 * 1024;                        // mặc định 32 KB
    options.KeepAliveInterval = TimeSpan.FromSeconds(15);                 // server ping
    options.ClientTimeoutInterval = TimeSpan.FromSeconds(30);             // không nghe gì → coi client đã mất
});
```

Lỗi muốn người dùng thấy → `HubException`.

---

## 9. Xác thực

### 9.1 Token qua query string

API `WebSocket` / `EventSource` của **trình duyệt** chỉ nhận URL, không gắn header được:

```js
fetch("/api/x", { headers: { Authorization: "Bearer eyJ..." } });   // được
new WebSocket("wss://tickethub/hubs/events");                       // không có chỗ cho header
```

→ client JS: negotiate gửi **header**, mở WebSocket / SSE gửi **`?access_token=`**.

```js
.withUrl("/hubs/secure", { accessTokenFactory: () => getToken() })
```

```csharp
.AddJwtBearer(options =>
{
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
});

[Authorize]
public class SecureHub : Hub { }
```

| Hub `[Authorize]` (đã thử) | Kết quả |
|---|---|
| Negotiate không token | 401 |
| Negotiate có header | 200 |
| WebSocket + `?access_token=`, **chưa** có `OnMessageReceived` | **401** |
| Như trên, **có** `OnMessageReceived` | 101 |

**Rủi ro token trong URL** — log `Microsoft.AspNetCore` mức `Information` ghi nguyên:

```text
Request starting HTTP/1.1 GET http://localhost:5391/hubs/secure?id=nGta...&access_token=eyJhbGciOiJIUzI1NiIs...
```

| Lộ ở đâu | |
|---|---|
| Đường truyền HTTPS / WSS | ❌ (query được mã hóa) |
| Lịch sử trình duyệt, `Referer` | ❌ |
| Log app, proxy, gateway, APM | ⚠️ |

Giảm rủi ro: chỉ đọc ở `/hubs`; không log query string (`Microsoft.AspNetCore` = `Warning`, Serilog request logging chỉ ghi `RequestPath`); token sống ngắn; vé kết nối dùng một lần ~30 s; hoặc cookie cùng site. Client .NET / Node gắn header được → không cần query.

### 9.2 `UserIdentifier` và `IUserIdProvider`

Mặc định `UserIdentifier` = claim `ClaimTypes.NameIdentifier`. `MapInboundClaims = false` (TicketHub) → claim tên gốc `sub` → `UserIdentifier` **null** → `Clients.User(...)` không tới ai (đã thử).

```csharp
public class SubUserIdProvider : IUserIdProvider
{
    public string? GetUserId(HubConnectionContext connection) => connection.User.FindFirst("sub")?.Value;
}

builder.Services.AddSingleton<IUserIdProvider, SubUserIdProvider>();
```

---

## 10. Nhiều instance: backplane

Mỗi instance chỉ biết kết nối **của chính nó** (socket mở trên đúng máy đó).

| Thử (2 instance, client nối 5391) | Client nhận |
|---|---|
| Không backplane, gửi từ 5391 | ✅ |
| Không backplane, gửi từ 5392 | ❌ |
| Có Redis backplane, gửi từ 5392 | ✅ |

```csharp
builder.Services.AddSignalR().AddStackExchangeRedis(redisConnectionString, options =>
{
    options.Configuration.ChannelPrefix = RedisChannel.Literal("tickethub-signalr");
});
```

```mermaid
flowchart LR
    C1["Client 1"] --> A["Instance A"]
    C2["Client 2"] --> B["Instance B"]
    B -- "PUBLISH" --> R["Redis pub/sub"]
    R -- "SUBSCRIBE" --> A
    R -- "SUBSCRIBE" --> B
    A --> C1
    B --> C2
```

```bash
docker exec tickethub-redis redis-cli PUBSUB CHANNELS "tickethub-signalr*"
# tickethub-signalrTicketHub.Api.Realtime.EventsHub:all
# tickethub-signalrTicketHub.Api.Realtime.EventsHub:internal:groups
```

| | Distributed cache | Backplane |
|---|---|---|
| Lệnh Redis | `GET` / `SET` | `PUBLISH` / `SUBSCRIBE` |
| Lưu lại | ✅ | ❌ |
| Đăng ký | `AddStackExchangeRedisCache` | `AddSignalR().AddStackExchangeRedis` |

| Cách scale-out | Khi nào |
|---|---|
| Redis backplane | Tự host, đã có Redis |
| Azure SignalR Service | Rất nhiều kết nối; dịch vụ giữ hộ kết nối |
| Sticky session | **Bắt buộc** thêm khi dùng SSE / long polling (negotiate + request sau phải vào cùng instance) |

---

## 11. SignalR và message broker

| | SignalR | Message broker (RabbitMQ…) |
|---|---|---|
| Người nhận offline lúc gửi | **Mất tin** | Lưu trong hàng đợi, bật lại vẫn nhận |
| Xác nhận đã nhận | ❌ | ack |
| Lỗi | Không thử lại | Thử lại, dead-letter |
| Dùng cho | Thông báo trên giao diện | Việc bắt buộc: email, cập nhật đơn, đồng bộ service |

```mermaid
flowchart LR
    BK["Booking: OrderConfirmed"] --> MQ["RabbitMQ"]
    MQ --> NT["Notification service"]
    NT --> EM["Gửi email - bắt buộc"]
    NT --> SR["SignalR - báo trình duyệt nếu đang mở"]
```

Gửi thông báo **sau** khi lưu DB thành công.

---

## 12. Bẫy hay gặp

| Bẫy | Hậu quả | Cách đúng |
|---|---|---|
| Quên vào lại group sau khi nối lại | Không nhận tin group nữa | `onreconnected` gọi lại `WatchEvent` (hoặc server thêm trong `OnConnectedAsync`) |
| Lưu trạng thái trong field của hub | Mất sau mỗi lần gọi | `Context.Items`, singleton, Redis, DB |
| `new Hub()` để gửi từ service | Không có kết nối nào | `IHubContext` |
| Hub `[Authorize]` không đọc `access_token` | WebSocket 401 | `OnMessageReceived`, chỉ ở `/hubs` |
| `Clients.User` với `MapInboundClaims = false` | Không tới ai | `IUserIdProvider` đọc `sub` |
| Token trong query lọt vào log | Ai đọc log dùng lại được token | Không log query, token ngắn, vé một lần |
| Nhiều instance không backplane | "Thỉnh thoảng" mới nhận tin | Redis backplane / Azure SignalR Service |
| SSE / long polling nhiều instance không sticky | Negotiate xong request sau vào instance khác → lỗi | Sticky session hoặc chỉ WebSocket |
| Coi SignalR là hàng đợi tin cậy | Mất tin lúc client offline | Broker / Outbox cho việc bắt buộc |
| Gửi thông báo trước khi lưu DB | Client nhận tin rồi gọi API không thấy dữ liệu / rollback | Gửi sau `SaveChanges` |
| Ném exception thường muốn client thấy lỗi | Chỉ nhận "unexpected error" | `HubException` |
| Bật `EnableDetailedErrors` ở production | Lộ chi tiết nội bộ | Chỉ Development |
| Tin lớn hơn 32 KB | Kết nối bị đóng | Gửi id rồi client gọi API lấy dữ liệu; hoặc tăng `MaximumReceiveMessageSize` |
| `start()` lần đầu lỗi tưởng sẽ tự thử lại | Trang đứng ở disconnected | Tự `catch` và thử lại |

---

## 13. Câu hỏi phỏng vấn hay gặp

**Câu 1: Có những cách nào để server đẩy dữ liệu xuống client? So sánh.**
- Polling: client hỏi mỗi N giây — đơn giản, trễ tới N giây, phần lớn request vô ích.
- Long polling: server giữ request tới khi có tin; mỗi tin một request mới.
- SSE: một response không đóng, server ghi dần — chỉ một chiều, chỉ chữ, trình duyệt tự nối lại.
- WebSocket: nâng cấp HTTP (`101 Switching Protocols`) thành kênh hai chiều, độ trễ thấp. → xem [mục 1](#1-đẩy-dữ-liệu-từ-server-xuống-client)

**Câu 2: SignalR là gì? Hơn WebSocket thuần ở đâu?**
Thư viện realtime của ASP.NET Core, bọc ba transport và tự lùi: WebSocket → SSE → long polling. Thêm: gọi hàm theo tên hai chiều, JSON / MessagePack, group / user, client tự kết nối lại, dùng xác thực ASP.NET Core, scale-out qua Redis / Azure SignalR Service. Kết nối bắt đầu bằng `POST .../negotiate` để chọn transport. → xem [mục 2](#2-signalr-là-gì-kết-nối-diễn-ra-thế-nào)

**Câu 3: Hub có lifetime gì? Lưu một biến đếm trong field của hub có được không?**
Hub là transient: mỗi lần client gọi một hàm là một instance mới → field mất sau mỗi lần gọi (đã thử: gọi 2 lần ra 1, 1). Lưu trạng thái theo kết nối ở `Context.Items`; trạng thái chung ở singleton, Redis, DB. → xem [mục 3](#3-hub-phía-server)

**Câu 4: `Hub<IEventsClient>` (strongly-typed hub) hơn `Hub` thường ở đâu?**
Gửi bằng `Clients.All.EventPublished(msg)` thay vì `SendAsync("EventPublished", msg)`. Sai tên / tham số → lỗi biên dịch; với `SendAsync` chuỗi sai thì client im lặng không nhận. → xem [mục 3](#3-hub-phía-server)

**Câu 5: Group là gì? Client mất kết nối rồi nối lại thì còn ở group không?**
Group là danh sách `connectionId`, tên tùy ý, không lưu lâu dài. Nối lại → `connectionId` mới → không còn ở group nào. Phải vào lại group trong `onreconnected` (TicketHub gọi lại `WatchEvent` cho từng sự kiện đang theo dõi) hoặc server thêm trong `OnConnectedAsync`. → xem [mục 4](#4-gửi-tin-clients-group-user)

**Câu 6: Làm sao gửi tin SignalR từ service / controller / background job (ngoài hub)?**
Tiêm `IHubContext<THub>` (hoặc `IHubContext<THub, TClient>`), không `new Hub()`. Không có `Caller` / `Context` vì không có ai gọi. Trong TicketHub: tầng Application chỉ biết `IEventNotifier`, tầng Api cài bằng `IHubContext`, gọi sau `SaveChangesAsync`. → xem [mục 5](#5-gửi-từ-ngoài-hub-ihubcontext)

**Câu 7: Vì sao phải gửi thông báo sau khi lưu DB?**
Gửi trước mà lưu lỗi / rollback → client nhận tin rồi gọi API không thấy dữ liệu. Luôn gửi sau `SaveChanges` thành công. → xem [mục 5](#5-gửi-từ-ngoài-hub-ihubcontext)

**Câu 8: `invoke` và `send` ở client JS khác nhau thế nào?**
`invoke` chờ kết quả hàm hub, hub lỗi → Promise reject, bắt được bằng `catch`. `send` chỉ gửi đi, không biết kết quả hay lỗi. → xem [mục 6](#6-client-javascript)

**Câu 9: `withAutomaticReconnect` hoạt động thế nào? Có gì cần tự xử lý?**
Mặc định thử lại sau 0, 2, 10, 30 giây; hết lượt → `onclose`. Tự xử lý: `start()` lần đầu thất bại không tự thử lại; nối lại có `connectionId` mới → vào lại group; tin gửi trong lúc mất kết nối mất luôn → tải lại dữ liệu từ API nếu cần đầy đủ. → xem [mục 7](#7-kết-nối-lại)

**Câu 10: Hub ném exception thì client thấy gì?**
Exception thường → client chỉ nhận "An unexpected error occurred invoking ..." (không lộ chi tiết). Muốn người dùng thấy lỗi → ném `HubException`. `EnableDetailedErrors` chỉ bật ở Development. Tin lớn hơn 32 KB mặc định → server đóng kết nối. → xem [mục 8](#8-lỗi-và-giới-hạn)

**Câu 11: Xác thực JWT cho SignalR thế nào? Vì sao token lại nằm trong query string?**
API `WebSocket` / `EventSource` của trình duyệt không gắn header được → client JS gửi `?access_token=`. Server đọc trong `JwtBearerEvents.OnMessageReceived`, chỉ cho path `/hubs`. Thiếu bước này → WebSocket 401. Rủi ro: token lọt vào log app / proxy → không log query string, token sống ngắn. → xem [mục 9.1](#91-token-qua-query-string)

**Câu 12: `Clients.User(id)` không gửi tới ai. Nguyên nhân hay gặp?**
`UserIdentifier` mặc định lấy claim `ClaimTypes.NameIdentifier`. TicketHub đặt `MapInboundClaims = false` → claim là `sub` → `UserIdentifier` null. Sửa: cài `IUserIdProvider` đọc `sub`. → xem [mục 9.2](#92-useridentifier-và-iuseridprovider)

**Câu 13: Chạy nhiều instance sau load balancer thì client "thỉnh thoảng" mới nhận tin. Vì sao, sửa thế nào?**
Mỗi instance chỉ biết kết nối của chính nó; gửi từ instance B thì client nối vào A không nhận. Sửa: Redis backplane (`AddSignalR().AddStackExchangeRedis(...)`, dùng pub/sub) hoặc Azure SignalR Service. Dùng SSE / long polling thì còn cần sticky session. → xem [mục 10](#10-nhiều-instance-backplane)

**Câu 14: SignalR có thay được message broker (RabbitMQ) không?**
Không. SignalR không lưu tin khi người nhận offline, không ack, không retry / dead-letter. Việc bắt buộc (email, cập nhật đơn, đồng bộ service) đi qua broker + Outbox; SignalR chỉ báo giao diện nếu trình duyệt đang mở. → xem [mục 11](#11-signalr-và-message-broker)
