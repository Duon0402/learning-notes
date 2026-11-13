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
