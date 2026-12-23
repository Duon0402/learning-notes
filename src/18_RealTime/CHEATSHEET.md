# Real-Time Communication với SignalR — Sổ tay tra cứu (Mục 18)

> **Dùng khi:** cần nhớ lại cách đẩy dữ liệu server → client, tra cú pháp Hub / `IHubContext` / client JS, cấu hình SignalR, xác thực, scale-out, ôn phỏng vấn.
> **Phiên bản:** .NET 10 (SignalR có sẵn trong ASP.NET Core) · client `@microsoft/signalr` 10.0.11 · `Microsoft.AspNetCore.SignalR.StackExchangeRedis` 10.0.15.
> **Bài học đầy đủ + số đo thật:** [README.md](README.md) · **Code thật:** TicketHub (`D:\MyData\MyProjects\TicketHub`) — `src/TicketHub.Api/Realtime/` (`EventsHub`, `IEventsClient`, `SignalREventNotifier`), `wwwroot/realtime.html`, `Events.Application/Abstractions.cs` (`IEventNotifier`).

## Mục lục

- [0. Tra nhanh](#0-tra-nhanh)
- **Khái niệm**
  - [1. Đẩy dữ liệu từ server xuống client](#1-đẩy-dữ-liệu-từ-server-xuống-client)
  - [2. SignalR là gì, kết nối diễn ra thế nào](#2-signalr-là-gì-kết-nối-diễn-ra-thế-nào)
  - [3. Hub phía server](#3-hub-phía-server)
  - [4. Gửi tin: Clients, group, user](#4-gửi-tin-clients-group-user)
  - [5. Gửi từ ngoài hub: IHubContext](#5-gửi-từ-ngoài-hub-ihubcontext)
  - [6. Lỗi và giới hạn](#6-lỗi-và-giới-hạn)
  - [7. Xác thực và phân quyền](#7-xác-thực-và-phân-quyền)
  - [8. Kết nối lại](#8-kết-nối-lại)
  - [9. Nhiều instance: backplane](#9-nhiều-instance-backplane)
  - [10. Streaming, client results, hub filter](#10-streaming-client-results-hub-filter)
  - [11. SignalR và message broker](#11-signalr-và-message-broker)
- **Thực hành**
  - [12. Client JavaScript](#12-client-javascript)
  - [13. Client .NET](#13-client-net)
  - [14. TicketHub: thông báo sự kiện realtime](#14-tickethub-thông-báo-sự-kiện-realtime)
- **Tra cứu**
  - [15. Bảng cấu hình hay dùng](#15-bảng-cấu-hình-hay-dùng)
  - [16. Chọn cách nào](#16-chọn-cách-nào)
  - [17. Bẫy hay gặp](#17-bẫy-hay-gặp)
  - [18. Câu hỏi phỏng vấn](#18-câu-hỏi-phỏng-vấn)
  - [19. Nguồn](#19-nguồn)

---

## 0. Tra nhanh

| Cần làm gì | Lệnh / API / cú pháp | Xem |
|---|---|---|
| Bật SignalR, map hub | `builder.Services.AddSignalR();` · `app.MapHub<EventsHub>("/hubs/events");` | [3](#3-hub-phía-server) |
| Hub có kiểu (sai tên → lỗi biên dịch) | `class EventsHub : Hub<IEventsClient>` | [3](#3-hub-phía-server) |
| Thêm kết nối vào group | `Groups.AddToGroupAsync(Context.ConnectionId, "event-7")` | [4](#4-gửi-tin-clients-group-user) |
| Gửi cho mọi người / group / user | `Clients.All` · `Clients.Group(name)` · `Clients.User(userId)` | [4](#4-gửi-tin-clients-group-user) |
| Gửi từ service / endpoint / job | Tiêm `IHubContext<EventsHub, IEventsClient>` | [5](#5-gửi-từ-ngoài-hub-ihubcontext) |
| Lỗi muốn client thấy | `throw new HubException("...")` | [6](#6-lỗi-và-giới-hạn) |
| Nhận tin lớn hơn 32 KB | `options.MaximumReceiveMessageSize = ...` (tốt hơn: gửi id, client gọi API) | [6](#6-lỗi-và-giới-hạn) |
| JWT cho WebSocket từ trình duyệt | Client `accessTokenFactory`; server đọc `access_token` trong `OnMessageReceived` | [7](#7-xác-thực-và-phân-quyền) |
| `Clients.User` khi claim là `sub` | Cài `IUserIdProvider` đọc `sub` | [7](#7-xác-thực-và-phân-quyền) |
| Client tự kết nối lại | `.withAutomaticReconnect()` + `onreconnected` vào lại group | [8](#8-kết-nối-lại) |
| Không mất tin khi rớt mạng ngắn | `withStatefulReconnect()` + `AllowStatefulReconnects = true` | [8](#8-kết-nối-lại) |
| Chạy nhiều instance | `AddSignalR().AddStackExchangeRedis(...)` hoặc Azure SignalR Service | [9](#9-nhiều-instance-backplane) |
| Xem kênh SignalR trong Redis | `redis-cli PUBSUB CHANNELS "tickethub-signalr*"` | [9](#9-nhiều-instance-backplane) |
| Đẩy luồng dữ liệu | Hàm hub trả `IAsyncEnumerable<T>`; client `connection.stream(...)` | [10](#10-streaming-client-results-hub-filter) |
| Tin bắt buộc phải tới (email, đơn) | Broker + Outbox, không phải SignalR | [11](#11-signalr-và-message-broker) |
| Giảm kích thước tin | `.AddMessagePackProtocol()` | [2](#2-signalr-là-gì-kết-nối-diễn-ra-thế-nào) |

---

## 1. Đẩy dữ liệu từ server xuống client

**Là gì** — HTTP thường: client hỏi, server trả lời; server **không tự gửi** được. Có 4 cách để "có sự kiện mới là trình duyệt biết ngay":

| Cách | Làm thế nào | Ưu | Nhược |
|---|---|---|---|
| **Polling** | Client hỏi lại mỗi N giây | Đơn giản, HTTP thường | Trễ tới N giây; phần lớn request trả "không có gì" → tốn tải |
| **Long polling** | Server **giữ request** tới khi có tin / hết giờ; client hỏi tiếp ngay | Gần realtime, chạy mọi nơi | Mỗi tin một request mới; tốn kết nối |
| **SSE** (Server-Sent Events) | Một response không đóng (`text/event-stream`), server ghi dần | Chuẩn trình duyệt (`EventSource`), tự nối lại | **Một chiều** server → client, chỉ chữ |
| **WebSocket** | Nâng cấp HTTP (`101 Switching Protocols`) thành kênh **hai chiều**, giữ mở | Độ trễ thấp, chữ + nhị phân | Proxy / firewall cũ có thể chặn; tự lo nối lại, định dạng tin |

**Sơ đồ**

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

**Lưu ý** — Chỉ cần đẩy một chiều, không cần group / gọi hàm: từ .NET 10 Minimal API trả SSE trực tiếp bằng `TypedResults.ServerSentEvents(IAsyncEnumerable<T>)`, không cần SignalR.

→ README [2.A](README.md#a-đẩy-dữ-liệu-từ-server-xuống-client-buổi-42)

## 2. SignalR là gì, kết nối diễn ra thế nào

**Là gì** — Thư viện realtime của ASP.NET Core, bọc ba transport: tự chọn **WebSocket**, không được thì lùi **SSE**, rồi **long polling**. Thêm so với WebSocket thuần:

| SignalR thêm | WebSocket thuần thì |
|---|---|
| Tự lùi transport: WebSocket → SSE → long polling | Tự viết fallback |
| **Gọi hàm theo tên** hai chiều (RPC) | Tự định dạng / phân loại tin |
| JSON hoặc MessagePack | Tự serialize |
| Group, user, connection | Tự quản lý danh sách socket |
| Client tự kết nối lại | Tự viết |
| Xác thực / phân quyền ASP.NET Core | Tự đọc token |
| Scale-out (Redis backplane, Azure SignalR Service) | Tự làm pub/sub |

**Kết nối 3 bước**
1. `POST /hubs/events/negotiate` → server trả transport hỗ trợ + `connectionToken` / `connectionId`.
2. Client chọn transport tốt nhất (WebSocket) và mở kết nối với token đó.
3. Bắt tay giao thức (`json` / `messagepack`), sau đó gửi tin qua lại tới khi một bên đóng.

**Ví dụ** — response negotiate thật (đã thử):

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

**Sơ đồ**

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

**Giao thức (hub protocol)**

| | JSON (mặc định) | MessagePack |
|---|---|---|
| Định dạng | Chữ, dễ đọc khi debug | Nhị phân, nhỏ và nhanh hơn |
| Server | có sẵn; chỉnh `.AddJsonProtocol(o => ...)` | package `Microsoft.AspNetCore.SignalR.Protocols.MessagePack`, `.AddMessagePackProtocol()` |
| Client JS | có sẵn | `@microsoft/signalr-protocol-msgpack`, `.withHubProtocol(new signalR.protocols.msgpack.MessagePackHubProtocol())` |
| Tên field | camelCase mặc định | phân biệt hoa thường, không đổi tên |

**Lưu ý**
- Mỗi kết nối một **`connectionId`**; nối lại → id **mới** (client Node đã thử chọn `WebSocketTransport`).
- Chỉ bật WebSocket thì client có thể `skipNegotiation: true` (không dùng được với Azure SignalR Service).

→ README [2.B](README.md#b-kết-nối-diễn-ra-thế-nào-buổi-42)

## 3. Hub phía server

**Là gì** — Hub = lớp chứa các hàm **client gọi lên**; qua `Clients` gọi ngược hàm **trên client**.

**Cú pháp**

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
    public override Task OnDisconnectedAsync(Exception? exception) => base.OnDisconnectedAsync(exception);   // exception null = đóng êm
}

builder.Services.AddSignalR();
app.MapHub<EventsHub>("/hubs/events");
```

| | Hub có kiểu `Hub<IEventsClient>` | Hub thường `Hub` |
|---|---|---|
| Gửi | `Clients.All.EventPublished(msg)` | `Clients.All.SendAsync("EventPublished", msg)` |
| Sai tên / tham số | Lỗi **biên dịch** | Client im lặng không nhận |

**Context trong hub**: `Context.ConnectionId`, `Context.User`, `Context.UserIdentifier`, `Context.Items` (dữ liệu theo kết nối), `Context.ConnectionAborted`, `Context.Abort()`.

**Ví dụ** — **Hub là transient**: mỗi lần client gọi một hàm là một instance mới:

```csharp
private int _counter;
public int Count() => ++_counter;   // gọi 2 lần → 1, 1 (đã thử)
```

**Lưu ý**
- Trạng thái theo kết nối: `Context.Items`; dùng chung: singleton / Redis / DB.
- Hàm hub là `async` thì phải `await` — hub bị dispose sau khi hàm trả về.
- Từ .NET 7, tham số hàm hub có thể tự lấy từ DI (`[FromServices]` hoặc ngầm định; tắt bằng `DisableImplicitFromServicesParameters`).

→ README [2.C](README.md#c-hub-client-có-kiểu-group-ihubcontext-buổi-42)

## 4. Gửi tin: Clients, group, user

**Cú pháp**

| Gửi tới | Cú pháp | Trong hub | Ngoài hub (`IHubContext`) |
|---|---|---|---|
| Mọi kết nối | `Clients.All` | có | có |
| Người vừa gọi | `Clients.Caller` | có | không |
| Mọi người trừ người gọi | `Clients.Others` | có | không |
| Một group | `Clients.Group("event-7")` | có | có |
| Nhiều group | `Clients.Groups(names)` | có | có |
| Group trừ người gọi | `Clients.OthersInGroup("event-7")` | có | không |
| Mọi kết nối của một user | `Clients.User(userId)` | có | có |
| Một kết nối | `Clients.Client(connectionId)` | có | có |
| Trừ vài kết nối | `Clients.AllExcept(ids)` / `GroupExcept(name, ids)` | có | có |

**Group**
- Danh sách **`connectionId`**; tên tùy ý, tự có khi có kết nối đầu tiên vào, không cần khai báo.
- Gửi tới group trống → không lỗi (đã thử).
- **Không lưu lâu dài**; kết nối lại = id mới = không ở group nào.

**Ví dụ** (TicketHub, đã chạy): tab A `WatchEvent(X)`, tab B không theo dõi gì.

| Server gửi | Tab A | Tab B |
|---|---|---|
| `Clients.All.EventPublished(Y)` | nhận | nhận |
| `Clients.Group("event-X").EventCancelled(X)` | nhận | **không** |

**Sơ đồ**

```mermaid
flowchart LR
    S["Server: Clients.Group event-X"] --> G["Group event-X"]
    G --> A["Tab A: connectionId a1"]
    B["Tab B: connectionId b1"]
    ALL["Server: Clients.All"] --> A
    ALL --> B
```

**User** — `Clients.User(id)` gửi tới **mọi kết nối** (nhiều tab, nhiều thiết bị) có `Context.UserIdentifier == id`. Mặc định lấy claim `ClaimTypes.NameIdentifier` — xem [7](#7-xác-thực-và-phân-quyền).

→ README [2.C](README.md#c-hub-client-có-kiểu-group-ihubcontext-buổi-42)

## 5. Gửi từ ngoài hub: IHubContext

**Là gì** — Gửi tin từ service / endpoint / background job. Gửi tới **cùng** các kết nối của hub; khác hub ở **ai kích hoạt**.

| | Hub | `IHubContext<THub>` |
|---|---|---|
| Chạy khi | **Client gọi lên** | **Server tự có việc** (service, endpoint, job) |
| Có người gọi (`Caller`, `Others`, `Context`) | có | không |
| `Clients.All` / `Group` / `User` / `Client`, `Groups` | có | có |

**Cú pháp** (TicketHub — Application không biết SignalR)

```csharp
// Application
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

**Sơ đồ**

```mermaid
flowchart LR
    API["POST publish"] --> SVC["OrganizerEventService"]
    SVC --> DB["SaveChanges"]
    SVC --> N["IEventNotifier"]
    N --> IMPL["SignalREventNotifier"]
    IMPL --> HC["IHubContext"]
    HC --> TAB["Trình duyệt"]
```

**Lưu ý**
- **Không** `new EventsHub()` để gửi — instance tự tạo không gắn kết nối nào.
- `IEventNotifier` = đảo chiều phụ thuộc (mục 13, giống `IEventCacheInvalidator` mục 11): Application không tham chiếu SignalR, đổi cách báo chỉ đổi phần cài đặt, test truyền bản giả.
- Gửi **sau** `SaveChanges` thành công; gửi trước mà rollback → client nhận tin, gọi API không thấy dữ liệu.

→ README [2.C](README.md#c-hub-client-có-kiểu-group-ihubcontext-buổi-42)

## 6. Lỗi và giới hạn

**Ví dụ** (đã thử)

| Hub làm gì | Client nhận |
|---|---|
| Ném `InvalidOperationException("secret db info")` | `An unexpected error occurred invoking 'Boom' on the server.` — **giấu** chi tiết |
| Ném `HubException("Event not found")` | `... HubException: Event not found` — message **đi tới client** |
| Gọi hàm không có | `Failed to invoke 'Nope' due to an error on the server. HubException: Method does not exist.` |
| `"abc"` cho tham số `Guid` / thiếu tham số | `Failed to invoke 'WatchGuid' due to an error on the server.` |
| Gửi tin 40 KB | Server đóng kết nối: `The maximum message size of 32768B was exceeded` |

**Cú pháp**

```csharp
builder.Services.AddSignalR(options =>
{
    options.EnableDetailedErrors = builder.Environment.IsDevelopment();   // mặc định false
    options.MaximumReceiveMessageSize = 64 * 1024;                        // mặc định 32 KB
    options.KeepAliveInterval = TimeSpan.FromSeconds(15);                 // server ping, mặc định 15 s
    options.ClientTimeoutInterval = TimeSpan.FromSeconds(30);             // không nghe gì → coi client đã mất, mặc định 30 s
});

// Chỉ một hub
builder.Services.AddSignalR().AddHubOptions<EventsHub>(o => o.MaximumReceiveMessageSize = 64 * 1024);
```

**Lưu ý**
- Lỗi muốn người dùng thấy → `HubException`; `EnableDetailedErrors` chỉ bật ở Development.
- Tăng `MaximumReceiveMessageSize` (hoặc `null` = không giới hạn) → tăng rủi ro DoS bộ nhớ. Dữ liệu lớn: gửi id qua SignalR, client gọi API / upload qua endpoint riêng.
- `ClientTimeoutInterval` nên ≈ 2 × `KeepAliveInterval` của client; `serverTimeout` của client nên ≈ 2 × `KeepAliveInterval` của server.

→ README [2.C](README.md#c-hub-client-có-kiểu-group-ihubcontext-buổi-42)

## 7. Xác thực và phân quyền

### 7.1 Token qua query string

**Là gì** — API `WebSocket` / `EventSource` của **trình duyệt** chỉ nhận URL, không gắn header được → client JS: negotiate gửi **header**, mở WebSocket / SSE gửi **`?access_token=`**. JwtBearer mặc định chỉ đọc header → phải tự đọc query.

```js
fetch("/api/x", { headers: { Authorization: "Bearer eyJ..." } });   // được
new WebSocket("wss://tickethub/hubs/events");                       // không có chỗ cho header
```

**Cú pháp**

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
public class SecureHub : Hub
{
    [Authorize(Roles = "Organizer")]          // phân quyền từng hàm
    public Task Broadcast(string text) => Clients.All.SendAsync("Notice", text);
}
```

**Ví dụ** (hub `[Authorize]`, đã thử)

| Thử | Kết quả |
|---|---|
| Negotiate không token | **401** |
| Negotiate có header `Authorization` | 200 |
| WebSocket + `?access_token=`, **chưa** có `OnMessageReceived` | **401** |
| Như trên, **có** `OnMessageReceived` | **101** — kết nối được |

**Rủi ro token trong URL** — log `Microsoft.AspNetCore` mức `Information` ghi nguyên (đã thử):

```text
Request starting HTTP/1.1 GET http://localhost:5391/hubs/secure?id=nGta...&access_token=eyJhbGciOiJIUzI1NiIs...
```

| Lộ ở đâu | |
|---|---|
| Đường truyền HTTPS / WSS | Không (query mã hóa cùng request; chỉ tên miền lộ qua SNI) |
| Lịch sử trình duyệt, `Referer` | Không (với WebSocket) |
| Log app, reverse proxy, gateway, APM | **Có thể** |

Giảm rủi ro: chỉ đọc ở `/hubs`; không log query string (`Microsoft.AspNetCore` = `Warning`, Serilog request logging chỉ ghi `RequestPath`; proxy che `access_token=***`); token sống ngắn; HTTPS; vé kết nối dùng một lần ~30 s đổi bằng request có header; hoặc cookie cùng site. Client .NET / Node gắn header được → không cần query (đã thử).

### 7.2 `UserIdentifier` và `IUserIdProvider`

Mặc định `UserIdentifier` = claim `ClaimTypes.NameIdentifier`. TicketHub `MapInboundClaims = false` → claim giữ tên gốc `sub` → `UserIdentifier` **null** → `Clients.User("u-42")` không tới ai (đã thử). Sửa (đã thử: `UserIdentifier = u-42`, nhận được tin):

```csharp
public class SubUserIdProvider : IUserIdProvider
{
    public string? GetUserId(HubConnectionContext connection) => connection.User.FindFirst("sub")?.Value;
}

builder.Services.AddSingleton<IUserIdProvider, SubUserIdProvider>();
```

### 7.3 Token hết hạn, CORS

- Xác thực chỉ kiểm **lúc kết nối**: token hết hạn thì kết nối đang mở **vẫn sống** (mặc định `CloseOnAuthenticationExpiration = false`). Bật trên `MapHub(..., o => o.CloseOnAuthenticationExpiration = true)` để đóng khi hết hạn; client nối lại bằng token mới.
- Trình duyệt khác origin: CORS phải `WithOrigins(...)` cụ thể + `AllowCredentials()` (client JS mặc định `withCredentials: true`; không dùng được `AllowAnyOrigin` cùng credentials).

**Lưu ý** — Thiếu `OnMessageReceived` thì negotiate qua được (có header) nhưng WebSocket 401 → trình duyệt lùi transport khác hoặc lỗi kết nối.

→ README [2.E](README.md#e-xác-thực-và-chạy-nhiều-instance-buổi-42), bẫy [4.G](README.md#g-token-trong-query-string-lọt-vào-log-buổi-42)

## 8. Kết nối lại

### 8.1 `withAutomaticReconnect`

**Cú pháp**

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

**Ví dụ** (TicketHub, đã chạy): tắt server lúc 1:52:13 → `reconnecting` ngay (WebSocket đóng mã `1006`) → nối lại 1:52:26 (13 s, lần thử giây 12), `connectionId` mới, "Đã theo dõi lại 2 sự kiện". Không gọi lại `WatchEvent` trong `onreconnected` → **không nhận** tin group nữa. Tắt quá ~42 s → client bỏ cuộc, `onclose`.

**Sơ đồ**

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

**Lưu ý**
- `start()` lần đầu thất bại → **không** tự thử lại; tự `catch` rồi thử lại.
- Tự đặt lịch: `.withAutomaticReconnect([0, 1000, 5000, 10000])`, hoặc truyền object có `nextRetryDelayInMilliseconds(ctx)` để thử mãi.
- Tin gửi trong lúc mất kết nối **mất luôn** → sau `onreconnected` tải lại dữ liệu từ API nếu cần đầy đủ.
- Cách khác vào lại group: server tự thêm trong `OnConnectedAsync` dựa trên dữ liệu đã lưu.

### 8.2 Stateful reconnect (.NET 8+)

**Là gì** — Rớt mạng ngắn thì nối lại **giữ nguyên `connectionId`**, hai bên đệm và ack tin, gửi bù tin trong lúc mất → không mất group, không mất tin (trong giới hạn bộ đệm).

```csharp
app.MapHub<EventsHub>("/hubs/events", o => o.AllowStatefulReconnects = true);   // mặc định false
builder.Services.AddSignalR(o => o.StatefulReconnectBufferSize = 100_000);       // mặc định 100 000 byte
```

```js
new signalR.HubConnectionBuilder().withUrl("/hubs/events").withStatefulReconnect().build();
```

**Lưu ý** — Chỉ giúp đứt ngắn (đổi mạng); server restart / quá bộ đệm thì vẫn là kết nối mới như 8.1. Lab TicketHub không dùng.

→ README [2.D](README.md#d-client-javascript-buổi-42), bẫy [4.A](README.md#a-quên-vào-lại-group-sau-khi-kết-nối-lại-buổi-42)

## 9. Nhiều instance: backplane

**Là gì** — Mỗi instance chỉ biết kết nối **của chính nó** (socket mở trên đúng máy đó). Backplane = mọi instance `SUBSCRIBE` kênh chung trên Redis, gửi = `PUBLISH` → instance nào cũng phát xuống kết nối của mình.

**Ví dụ** (đã thử, 2 instance, client nối instance A)

| Thử | Client nhận |
|---|---|
| Không backplane, gửi từ A | có |
| Không backplane, gửi từ B | **không** |
| Có Redis backplane, gửi từ B | có |

**Cú pháp**

```csharp
builder.Services.AddSignalR().AddStackExchangeRedis(redisConnectionString, options =>
{
    options.Configuration.ChannelPrefix = RedisChannel.Literal("tickethub-signalr");
});
```

```bash
docker exec tickethub-redis redis-cli PUBSUB CHANNELS "tickethub-signalr*"
# tickethub-signalrTicketHub.Api.Realtime.EventsHub:all
# tickethub-signalrTicketHub.Api.Realtime.EventsHub:internal:groups
```

**Sơ đồ**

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

| | Distributed cache | Backplane |
|---|---|---|
| Lệnh Redis | `GET` / `SET` | `PUBLISH` / `SUBSCRIBE` |
| Lưu lại | có | không |
| Đăng ký | `AddStackExchangeRedisCache` | `AddSignalR().AddStackExchangeRedis` |

**Lưu ý**
- **Sticky session bắt buộc** khi có SSE / long polling (negotiate và các request sau phải vào cùng instance); chỉ WebSocket + `skipNegotiation` thì không cần.
- Backplane không giảm số kết nối mỗi instance phải giữ; rất nhiều kết nối → Azure SignalR Service (`AddSignalR().AddAzureSignalR()`), dịch vụ giữ hộ kết nối.
- Redis backplane không đảm bảo tin tới nếu Redis rớt — vẫn là "best effort".

→ README [2.E](README.md#e-xác-thực-và-chạy-nhiều-instance-buổi-42), bẫy [4.E](README.md#e-nhiều-instance-không-có-backplane-buổi-42)

## 10. Streaming, client results, hub filter

*Không có trong lab TicketHub; khái niệm hay được hỏi.*

**Streaming server → client** — hàm hub trả `IAsyncEnumerable<T>` (hoặc `ChannelReader<T>`), client nhận từng phần tử:

```csharp
public async IAsyncEnumerable<int> Counter(int count, int delayMs, [EnumeratorCancellation] CancellationToken ct)
{
    for (var i = 0; i < count; i++)
    {
        yield return i;
        await Task.Delay(delayMs, ct);
    }
}
```

```js
connection.stream("Counter", 10, 500).subscribe({
    next: item => console.log(item),
    complete: () => console.log("xong"),
    error: err => console.error(err)
});
```

**Streaming client → server** — tham số hàm hub là `IAsyncEnumerable<T>` / `ChannelReader<T>`; client JS truyền `new signalR.Subject()` rồi `subject.next(x)`, `subject.complete()`. Bộ đệm upload mặc định `StreamBufferCapacity = 10`.

**Client results (.NET 7+)** — server **hỏi** một client và chờ trả lời:

```csharp
// Ngoài hub
var answer = await hubContext.Clients.Client(connectionId).InvokeAsync<string>("GetMessage", cancellationToken);
```

```js
connection.on("GetMessage", () => "đồng ý");   // giá trị trả về gửi lại server
```

Chỉ gửi cho **một** kết nối (`Client`, `Caller`, `Single`). Gọi từ trong hàm hub cần `MaximumParallelInvocationsPerClient > 1`, không thì treo.

**Hub filter (.NET 5+)** — middleware cho hàm hub (log, validate, đo thời gian):

```csharp
public class LogFilter(ILogger<LogFilter> logger) : IHubFilter
{
    public async ValueTask<object?> InvokeMethodAsync(HubInvocationContext context, Func<HubInvocationContext, ValueTask<object?>> next)
    {
        logger.LogInformation("Gọi {Method}", context.HubMethodName);
        return await next(context);
    }
}

builder.Services.AddSignalR(o => o.AddFilter<LogFilter>());
```

**Lưu ý** — Mặc định mỗi client chỉ chạy **1** hàm hub cùng lúc (`MaximumParallelInvocationsPerClient = 1`), các lời gọi sau xếp hàng; streaming không tính vào giới hạn này.

## 11. SignalR và message broker

**Là gì** — Tin SignalR chỉ tới ai **đang kết nối đúng lúc gửi**: không lưu, không ack, không thử lại.

| | SignalR | Message broker (RabbitMQ…) |
|---|---|---|
| Người nhận offline lúc gửi | **Mất tin** | Lưu trong hàng đợi, bật lại vẫn nhận |
| Xác nhận đã nhận | không | ack |
| Lỗi | Không thử lại | Thử lại, dead-letter |
| Dùng cho | Thông báo trên giao diện ("nice to have") | Việc bắt buộc: email, cập nhật đơn, đồng bộ service |

**Sơ đồ**

```mermaid
flowchart LR
    BK["Booking: OrderConfirmed"] --> MQ["RabbitMQ"]
    MQ --> NT["Notification service"]
    NT --> EM["Gửi email - bắt buộc"]
    NT --> SR["SignalR - báo trình duyệt nếu đang mở"]
```

**Lưu ý** — Gửi thông báo **sau** khi lưu DB thành công. Muốn không mất tin trên UI: client tải lại dữ liệu sau khi kết nối lại.

→ README bẫy [4.F](README.md#f-coi-signalr-như-hàng-đợi-tin-cậy-buổi-42)

---

## 12. Client JavaScript

```html
<script src="https://cdn.jsdelivr.net/npm/@microsoft/signalr@10.0.11/dist/browser/signalr.min.js"></script>
```

```js
const connection = new signalR.HubConnectionBuilder()
    .withUrl("/hubs/events")
    .withAutomaticReconnect()                     // chờ 0, 2, 10, 30 s giữa các lần thử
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

**Lưu ý**
- Tên message **không phân biệt hoa thường**: `on("eventpublished")` vẫn nhận `EventPublished` (đã thử).
- Server gửi message client không nghe → client chỉ cảnh báo `No client method with the name 'x' found.`
- Giới hạn transport: `.withUrl(url, { transport: signalR.HttpTransportType.WebSockets })`.
- `headers` trong options **không** gửi được với WebSocket / SSE trên trình duyệt (lý do của `access_token`, mục 7).

→ README [2.D](README.md#d-client-javascript-buổi-42)

## 13. Client .NET

Package `Microsoft.AspNetCore.SignalR.Client`:

```csharp
var connection = new HubConnectionBuilder()
    .WithUrl("https://localhost:5200/hubs/events", options =>
    {
        options.AccessTokenProvider = () => Task.FromResult<string?>(token);   // gửi bằng header, không qua query
    })
    .WithAutomaticReconnect()
    .Build();

connection.On<EventPublishedMessage>("EventPublished", m => Console.WriteLine(m.Title));
connection.Reconnected += async _ => await connection.InvokeAsync("WatchEvent", eventId);

await connection.StartAsync();
await connection.InvokeAsync("WatchEvent", eventId);
```

Dùng cho: service khác nghe hub, console test, Blazor WebAssembly, MAUI.

## 14. TicketHub: thông báo sự kiện realtime

**Thành phần**
- `IEventNotifier` (`Events.Application/Abstractions.cs`); `OrganizerEventService` gọi `EventPublishedAsync` / `EventCancelledAsync` **sau** khi lưu và xóa cache.
- `TicketHub.Api/Realtime/`: `IEventsClient` + 2 record message, `EventsHub` (`GroupName`, `WatchEvent` / `UnwatchEvent`), `SignalREventNotifier` (mở bán → `Clients.All`, hủy → `Clients.Group`).
- `Program.cs`: `AddSignalR()` (+ `.AddStackExchangeRedis(...)`), `MapHub<EventsHub>("/hubs/events")`; Development: `UseStaticFiles()` cho `/realtime.html`.
- `wwwroot/realtime.html`: trạng thái, ô id sự kiện, nút Theo dõi / Bỏ theo dõi, nhật ký; `onreconnected` vào lại các group trong `watched`.
- Package Redis backplane 10.0.15 (bản 10.0.14 bị cảnh báo lỗ hổng NU1903).

**Kết quả đo** (2 tab `http://localhost:5200/realtime.html`, tab A theo dõi X)

| Thử | Kết quả |
|---|---|
| Mở bán Y | **Cả hai** tab nhận (`Clients.All`) |
| Hủy X | **Chỉ tab A** (group `event-{X}`) |
| Tắt / bật TicketHub ~10 s | `reconnecting` → nối lại ở lần thử giây 12, `connectionId` mới; tắt > ~42 s → `disconnected` |
| `onreconnected` không gọi lại `WatchEvent` | Tab A **không** nhận tin hủy |
| Field `List<Guid>` trong hub, `GetWatched()` | **Rỗng** (hub transient) |
| Gõ `"abc"` làm id | `Failed to invoke 'WatchEvent' due to an error on the server.` |
| 2 instance (5200 / 5201), mở bán qua 5201, không backplane | Tab ở 5200 **không** nhận |
| Như trên, có Redis backplane | **Nhận** |

**Chạy instance thứ hai**

```
dotnet run --project src/TicketHub.Api --no-launch-profile --urls http://localhost:5201 --environment Development
```

→ README [3.A](README.md#a-thông-báo-sự-kiện-realtime--tickethub-buổi-42), [3.B](README.md#b-chạy-2-instance-bước-5-buổi-42)

---

## 15. Bảng cấu hình hay dùng

**Server — `HubOptions`** (`AddSignalR(o => ...)`, riêng một hub: `AddHubOptions<THub>`)

| Option | Mặc định | Ghi chú |
|---|---|---|
| `KeepAliveInterval` | 15 s | Server ping client |
| `ClientTimeoutInterval` | 30 s | Không nhận gì (kể cả ping) → coi client đã mất; nên ≈ 2 × keep-alive của client |
| `HandshakeTimeout` | 15 s | Client không bắt tay kịp → đóng |
| `MaximumReceiveMessageSize` | 32 KB (32 768 byte) | Vượt → đóng kết nối |
| `EnableDetailedErrors` | false | Chỉ bật ở Development |
| `MaximumParallelInvocationsPerClient` | 1 | Số hàm hub một client chạy song song |
| `StreamBufferCapacity` | 10 | Bộ đệm stream client → server |
| `StatefulReconnectBufferSize` | 100 000 byte | Chỉ khi bật `AllowStatefulReconnects` |
| `SupportedProtocols` | Mọi protocol đã đăng ký | JSON, MessagePack |
| `DisableImplicitFromServicesParameters` | false | Tham số hàm hub lấy từ DI |

**Server — `HttpConnectionDispatcherOptions`** (`MapHub<T>(path, o => ...)`)

| Option | Mặc định | Ghi chú |
|---|---|---|
| `Transports` | Tất cả | `HttpTransportType.WebSockets \| ...` |
| `ApplicationMaxBufferSize` / `TransportMaxBufferSize` | 64 KB | Backpressure |
| `CloseOnAuthenticationExpiration` | false | true → đóng kết nối khi token hết hạn |
| `AllowStatefulReconnects` | false | Stateful reconnect |
| `LongPolling.PollTimeout` | 90 s | |
| `WebSockets.CloseTimeout` | 5 s | |

**Client JS** (`HubConnectionBuilder`)

| Option | Mặc định | Ghi chú |
|---|---|---|
| `withAutomaticReconnect()` | không bật; bật thì `[0, 2000, 10000, 30000]` ms | |
| `withServerTimeout` | 30 000 ms | Không nghe server → `onclose` |
| `withKeepAliveInterval` | 15 000 ms | Client ping server |
| `withStatefulReconnect({ bufferSize })` | không bật; bufferSize 100 000 | |
| `accessTokenFactory` | null | Header với HTTP, `access_token` với WebSocket / SSE |
| `skipNegotiation` | false | Chỉ khi chỉ dùng WebSocket |
| `withCredentials` | true | Gửi cookie với CORS |

## 16. Chọn cách nào

**Cách đẩy dữ liệu**

| Tình huống | Chọn |
|---|---|
| Cập nhật thưa, chấp nhận trễ vài giây | Polling |
| Chỉ server → client, chữ (feed, tiến độ job) | SSE (`TypedResults.ServerSentEvents` từ .NET 10) |
| Hai chiều, group, user, tự nối lại, nhiều loại client | SignalR |
| Giao thức riêng, cần kiểm soát từng frame | WebSocket thuần (`app.UseWebSockets()`) |
| Tin bắt buộc phải tới | Message broker + Outbox (SignalR chỉ để báo UI) |

**Scale-out**

| Cách | Khi nào |
|---|---|
| Redis backplane | Tự host, đã có Redis |
| Azure SignalR Service | Rất nhiều kết nối; dịch vụ giữ hộ kết nối, app chỉ gửi tin |
| Sticky session | **Thêm vào** khi dùng SSE / long polling nhiều instance (không thay backplane) |

## 17. Bẫy hay gặp

| Triệu chứng | Nguyên nhân | Cách sửa | README |
|---|---|---|---|
| Nối lại xong không nhận tin group | Group gắn `connectionId` cũ | `onreconnected` gọi lại `WatchEvent` (hoặc server thêm trong `OnConnectedAsync`) | [4.A](README.md#a-quên-vào-lại-group-sau-khi-kết-nối-lại-buổi-42) |
| Field trong hub luôn rỗng / reset | Hub transient | `Context.Items`, singleton, Redis, DB | [4.B](README.md#b-lưu-trạng-thái-trong-field-của-hub-buổi-42) |
| Gửi từ service không ai nhận | `new Hub()` | `IHubContext` | — |
| Negotiate 200 nhưng WebSocket 401 | JwtBearer không đọc `access_token` | `OnMessageReceived`, chỉ ở `/hubs` | [4.C](README.md#c-hub-authorize-mà-không-đọc-access_token-từ-query-buổi-42) |
| `Clients.User(...)` không tới ai | `MapInboundClaims = false` → không có `NameIdentifier` | `IUserIdProvider` đọc `sub` | [4.D](README.md#d-clientsuser-không-tới-ai-buổi-42) |
| Token xuất hiện trong log | Query string bị log | Không log query, token ngắn, vé một lần, HTTPS | [4.G](README.md#g-token-trong-query-string-lọt-vào-log-buổi-42) |
| Production "thỉnh thoảng" mới nhận tin | Nhiều instance không backplane | Redis backplane / Azure SignalR Service | [4.E](README.md#e-nhiều-instance-không-có-backplane-buổi-42) |
| SSE / long polling lỗi sau negotiate khi nhiều instance | Request sau vào instance khác | Sticky session hoặc chỉ WebSocket | [4.E](README.md#e-nhiều-instance-không-có-backplane-buổi-42) |
| Mất tin khi client offline | Coi SignalR là hàng đợi tin cậy | Broker / Outbox cho việc bắt buộc | [4.F](README.md#f-coi-signalr-như-hàng-đợi-tin-cậy-buổi-42) |
| Client nhận tin rồi gọi API không thấy dữ liệu | Gửi trước khi lưu / rollback | Gửi sau `SaveChanges` | [4.F](README.md#f-coi-signalr-như-hàng-đợi-tin-cậy-buổi-42) |
| Client chỉ thấy "unexpected error" | Ném exception thường | `HubException` | — |
| Lộ chi tiết exception | `EnableDetailedErrors` bật ở production | Chỉ Development | — |
| Kết nối bị đóng khi gửi tin lớn | Vượt 32 KB | Gửi id rồi gọi API; hoặc tăng `MaximumReceiveMessageSize` cho riêng hub | — |
| Trang đứng ở disconnected ngay từ đầu | `start()` lần đầu lỗi không tự thử lại | Tự `catch` và thử lại | — |
| Kết nối vẫn chạy sau khi token hết hạn | Chỉ xác thực lúc kết nối | `CloseOnAuthenticationExpiration = true` | — |
| Client results / hàm hub sau bị treo | `MaximumParallelInvocationsPerClient = 1` | Tăng giới hạn, không chờ client trong hàm hub | — |

## 18. Câu hỏi phỏng vấn

1. **Có những cách nào để server đẩy dữ liệu xuống client? So sánh.** Polling (đơn giản, trễ, tốn request), long polling (giữ request tới khi có tin), SSE (một chiều, chữ, tự nối lại), WebSocket (hai chiều, `101 Switching Protocols`, độ trễ thấp). → [1](#1-đẩy-dữ-liệu-từ-server-xuống-client)
2. **SignalR là gì? Hơn WebSocket thuần ở đâu?** Bọc 3 transport và tự lùi; gọi hàm theo tên, JSON / MessagePack, group / user, tự nối lại, xác thực ASP.NET Core, scale-out. → [2](#2-signalr-là-gì-kết-nối-diễn-ra-thế-nào)
3. **Negotiate để làm gì?** `POST .../negotiate` trả transport hỗ trợ + `connectionToken`; client chọn transport rồi mở kết nối. Nhiều instance + SSE / long polling cần sticky session vì negotiate và request sau phải cùng instance. → [2](#2-signalr-là-gì-kết-nối-diễn-ra-thế-nào)
4. **Hub có lifetime gì? Lưu biến đếm trong field được không?** Transient — mỗi lần gọi một instance mới (đã thử: 1, 1). Lưu ở `Context.Items` / singleton / Redis / DB. → [3](#3-hub-phía-server)
5. **Strongly-typed hub hơn `Hub` thường ở đâu?** `Clients.All.EventPublished(msg)` thay `SendAsync("EventPublished", msg)` → sai tên / tham số lỗi biên dịch thay vì client im lặng. → [3](#3-hub-phía-server)
6. **Group là gì? Nối lại có còn ở group không?** Danh sách `connectionId`, không lưu lâu dài; nối lại = id mới = không còn → vào lại trong `onreconnected` hoặc `OnConnectedAsync`. → [4](#4-gửi-tin-clients-group-user)
7. **Hub và `IHubContext` khác nhau thế nào?** Cùng gửi tới các kết nối của hub; hub chạy khi client gọi lên (có `Caller`, `Context`), `IHubContext` dùng khi server tự có việc (service, job). Không `new Hub()`. → [5](#5-gửi-từ-ngoài-hub-ihubcontext)
8. **Vì sao Application gọi `IEventNotifier` thay vì hub?** Đảo chiều phụ thuộc: Application không biết SignalR, đổi cách báo chỉ đổi cài đặt, dễ test. → [5](#5-gửi-từ-ngoài-hub-ihubcontext)
9. **Vì sao gửi thông báo sau khi lưu DB?** Gửi trước mà rollback → client nhận tin về dữ liệu không tồn tại. → [5](#5-gửi-từ-ngoài-hub-ihubcontext)
10. **Hub ném exception thì client thấy gì?** Exception thường → "unexpected error" (giấu chi tiết); `HubException` → message tới client. `EnableDetailedErrors` chỉ ở Development. → [6](#6-lỗi-và-giới-hạn)
11. **Giới hạn kích thước tin, vì sao không nên tăng bừa?** Mặc định 32 KB, vượt thì đóng kết nối; tăng → rủi ro DoS bộ nhớ. Gửi id, dữ liệu lớn qua API. → [6](#6-lỗi-và-giới-hạn)
12. **JWT cho SignalR thế nào, vì sao token nằm trong query?** API WebSocket / EventSource của trình duyệt không gắn header → `?access_token=`; server đọc trong `OnMessageReceived` chỉ cho `/hubs`. Rủi ro lọt log. → [7](#7-xác-thực-và-phân-quyền)
13. **`Clients.User(id)` không gửi tới ai, vì sao?** `UserIdentifier` lấy `ClaimTypes.NameIdentifier`; `MapInboundClaims = false` → claim là `sub` → null. Cài `IUserIdProvider`. → [7](#7-xác-thực-và-phân-quyền)
14. **Token hết hạn thì kết nối SignalR có bị ngắt?** Mặc định không — chỉ xác thực lúc kết nối; bật `CloseOnAuthenticationExpiration`. → [7](#7-xác-thực-và-phân-quyền)
15. **`withAutomaticReconnect` hoạt động thế nào, phải tự xử lý gì?** Thử ở 0, 2, 10, 30 s rồi `onclose`; `start()` đầu lỗi không tự thử; id mới → vào lại group; tin lúc mất kết nối mất → tải lại từ API. → [8](#8-kết-nối-lại)
16. **Stateful reconnect khác automatic reconnect?** Stateful (.NET 8+) giữ `connectionId`, đệm + ack + gửi bù tin khi đứt ngắn; automatic tạo kết nối mới, mất group và tin. → [8](#8-kết-nối-lại)
17. **Chạy nhiều instance thì sao?** Mỗi instance chỉ biết kết nối của mình → Redis backplane (pub/sub, không phải cache) hoặc Azure SignalR Service; SSE / long polling thêm sticky session. → [9](#9-nhiều-instance-backplane)
18. **SignalR streaming và client results là gì?** Hàm hub trả `IAsyncEnumerable<T>` để đẩy từng phần; client results (.NET 7+) cho server `InvokeAsync<T>` một client và chờ trả lời. → [10](#10-streaming-client-results-hub-filter)
19. **SignalR có thay message broker?** Không: không lưu, không ack, không retry. Việc bắt buộc qua broker + Outbox, SignalR chỉ báo UI. → [11](#11-signalr-và-message-broker)
20. **`invoke` và `send` ở client khác nhau?** `invoke` chờ kết quả, lỗi → Promise reject; `send` gửi đi không biết kết quả. → [12](#12-client-javascript)

## 19. Nguồn

- Tổng quan SignalR: https://learn.microsoft.com/aspnet/core/signalr/introduction
- Hubs (lifetime, Clients, strongly-typed, HubException, client results): https://learn.microsoft.com/aspnet/core/signalr/hubs
- Gửi từ ngoài hub (`IHubContext`): https://learn.microsoft.com/aspnet/core/signalr/hubcontext
- Groups và users: https://learn.microsoft.com/aspnet/core/signalr/groups
- Cấu hình (HubOptions, HttpConnectionDispatcherOptions, client, stateful reconnect): https://learn.microsoft.com/aspnet/core/signalr/configuration
- Client JavaScript (reconnect, `invoke` / `send`): https://learn.microsoft.com/aspnet/core/signalr/javascript-client
- Client .NET: https://learn.microsoft.com/aspnet/core/signalr/dotnet-client
- Xác thực và phân quyền (`access_token`, `IUserIdProvider`): https://learn.microsoft.com/aspnet/core/signalr/authn-and-authz
- Bảo mật (CORS, token trong URL): https://learn.microsoft.com/aspnet/core/signalr/security
- Streaming: https://learn.microsoft.com/aspnet/core/signalr/streaming
- Hub filters: https://learn.microsoft.com/aspnet/core/signalr/hub-filters
- MessagePack: https://learn.microsoft.com/aspnet/core/signalr/messagepackhubprotocol
- Redis backplane: https://learn.microsoft.com/aspnet/core/signalr/redis-backplane
- Scale-out, sticky session: https://learn.microsoft.com/aspnet/core/signalr/scale
- Azure SignalR Service: https://learn.microsoft.com/azure/azure-signalr/signalr-overview
- Server-Sent Events trong Minimal API (.NET 10): https://learn.microsoft.com/aspnet/core/fundamentals/minimal-apis/responses
