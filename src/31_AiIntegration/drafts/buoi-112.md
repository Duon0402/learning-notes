# Buổi #112 — Structured output và tool calling: trợ lý tìm sự kiện TicketHub

> Phiên bản: .NET 10, Microsoft.Extensions.AI 11.1.0 (+ `.OpenAI`). Nhà cung cấp: Kilo Gateway `kilo-auto/free` (mặc định), Ollama `llama3.2:3b` để so sánh. Làm trong **TicketHub** (`src/TicketHub.Api/Assistant/`), không phải AiLab.

## 1. Mục tiêu (→ README mục 1)

- Bắt LLM trả về **dữ liệu có cấu trúc** (JSON đúng một kiểu C#) thay vì đoạn văn — để code dùng được kết quả.
- Cho LLM **gọi hàm C# của mình** (tool calling) để lấy dữ liệu thật của TicketHub, thay vì trả lời theo trí nhớ.
- Hiểu rõ ai làm gì: model chỉ **đề nghị** gọi hàm; **code của mình** chạy hàm, kiểm tra tham số, quyết định quyền.
- Kết quả: endpoint trợ lý hiểu câu hỏi tự nhiên ("tháng sau có gì dưới 1 triệu?") và trả lời bằng dữ liệu thật.

## 2. Bản chất (→ README mục 2.H–N)

> Đọc trước: [README mục 31 — 1.6 Structured output, tool calling, agent, MCP](../README.md#16-structured-output-tool-calling-agent-mcp) và mục 2.B của [buổi #82](buoi-82.md#b-chat-completion-api) (vai trò `tool`, `finish_reason: tool_calls`).

### H. Vấn đề: LLM trả về chữ, code cần dữ liệu

Ở #82, `/chat` trả về **một đoạn văn**. Người đọc được, code thì không: muốn lấy "giá tối đa 800 nghìn" từ câu "Tìm concert dưới 800 nghìn" thì phải tự cắt chuỗi — mỗi lần model diễn đạt khác là hỏng.

Hai kỹ thuật giải quyết hai nhu cầu khác nhau:

| Nhu cầu | Kỹ thuật | Ai gọi ai | Ví dụ TicketHub |
|---|---|---|---|
| Biến chữ tự nhiên thành **dữ liệu** để code xử lý | **Structured output** | Code gọi LLM một lần, nhận JSON | "concert rock tháng 1 dưới 800k" → `{ keyword: "rock", from: 2027-01-01, to: 2027-01-31, maxPrice: 800000 }` |
| Để LLM **tự lấy dữ liệu / làm việc** khi trả lời | **Tool calling** (function calling) | LLM đề nghị gọi hàm → code chạy hàm → LLM đọc kết quả rồi trả lời | "Tháng sau có gì rẻ?" → model gọi `search_events(...)`, rồi `get_event_detail(id)`, rồi viết câu trả lời |

Structured output: **code cầm lái**, LLM chỉ đọc hiểu. Tool calling: **LLM cầm lái** trong phạm vi các hàm được phép. Đây cũng là nền của agent (#115).

### I. Structured output — ba mức chặt dần

| Mức | Cách làm | Đảm bảo |
|---|---|---|
| 1. Dặn trong prompt | "Trả lời bằng JSON có các trường…" | Không gì cả — model có thể thêm câu chào, bọc trong ```` ```json ````, đặt sai tên trường |
| 2. JSON mode | `response_format: { "type": "json_object" }` | Chắc chắn là JSON hợp lệ, **không** chắc đúng các trường |
| 3. JSON Schema | `response_format: { "type": "json_schema", "json_schema": { … } }` | Nhà cung cấp hỗ trợ đầy đủ thì **ép model sinh đúng schema** (constrained decoding: token nào làm JSON sai schema thì không được chọn) |

`GetResponseAsync<T>` của Microsoft.Extensions.AI làm mức 3 cho mình:

```mermaid
sequenceDiagram
    participant C as Code (endpoint)
    participant M as Microsoft.Extensions.AI
    participant L as LLM
    C->>M: GetResponseAsync<EventSearchIntent>(messages)
    M->>M: sinh JSON Schema từ record (tên, kiểu, nullable, [Description])
    M->>L: messages + response_format = json_schema
    L-->>M: {"keyword":"rock","from":"2027-01-01",...}
    M->>M: JsonSerializer.Deserialize<EventSearchIntent>
    M-->>C: ChatResponse<EventSearchIntent> (.Result / TryGetResult)
```

Những điều cần biết:

- **Schema sinh từ kiểu C#.** Tên property → tên trường, `string?` → được phép `null`, `DateOnly` → chuỗi định dạng `date`, `[Description]` → mô tả trong schema. Model **chỉ đọc schema**, nên mô tả là "hướng dẫn sử dụng" cho từng trường ("giữ nguyên dấu tiếng Việt", "800 nghìn = 800000").
- Kiểu không phải object (`int`, `string[]`, enum) được bọc thành `{ "data": … }` vì JSON Schema của nhà cung cấp đòi gốc là object.
- `response.Result` **ném lỗi** nếu không đọc được JSON; `response.TryGetResult(out var x)` trả `false` — dùng cái này để xử lý êm.
- Tham số `useJsonSchemaResponseFormat` (mặc định `true`): model / nhà cung cấp không hỗ trợ schema thì có thể lỗi; đặt `false` thì schema được **chèn vào prompt** (về mức 1–2, kém chắc hơn).
- **"Hỗ trợ" mỗi nơi một kiểu.** Đã thử trước khi soạn bài (cùng câu "concert rock ở Hà Nội tháng 1 năm sau, dưới 800 nghìn", có ngày hôm nay trong system):

| Model | Kết quả | Bài học |
|---|---|---|
| `kilo-auto/free` | `rock`, `2027-01-01` → `2027-01-31`, `800000` — đúng hết, 2,6 s | Model tốt + schema → dùng được |
| `nemotron-3.5-super-vl:free` | Ngày đúng, nhưng `keyword` = cả câu và **mất dấu** ("Ha Noi") | Đúng schema ≠ đúng ý |
| `nemotron-3.5-lightning:free` | Mọi trường `null`, 117 s | JSON hợp lệ, đúng schema, **vô dụng** |
| Ollama `llama3.2:3b` | `"from": "1/1/2024"` → **không parse được**, 12,5 s | Schema không được ép chặt; sai cả năm |

→ **Schema đảm bảo hình dạng, không đảm bảo giá trị.** Sau khi parse vẫn phải kiểm tra bằng code (ngày trong quá khứ? `from > to`? giá âm?) như kiểm tra input người dùng.

### J. Tool calling — model không chạy code

Đây là điểm hay bị hiểu nhầm nhất: **LLM không gọi được hàm nào cả.** Nó chỉ sinh ra một đoạn JSON nói "tôi muốn gọi hàm X với tham số Y". Code của mình đọc, chạy hàm thật, rồi gửi kết quả lại.

```mermaid
sequenceDiagram
    participant U as Người dùng
    participant A as TicketHub API
    participant L as LLM
    participant D as IEventQueries (DB)
    U->>A: "Tháng sau có gì dưới 1 triệu?"
    A->>L: messages + tools [search_events, get_event_detail] (tên, mô tả, JSON Schema tham số)
    L-->>A: finish_reason = tool_calls: search_events({from:"2027-01-01", to:"2027-01-31", maxPrice:1000000})
    A->>D: GetPublishedAsync(...)
    D-->>A: 2 sự kiện
    A->>L: messages + lời gọi + {role: tool, kết quả JSON}
    L-->>A: finish_reason = tool_calls: get_event_detail({id:"..."})
    A->>D: GetDetailAsync(id)
    D-->>A: các hạng vé
    A->>L: ... + kết quả
    L-->>A: finish_reason = stop: "Tháng 1 có Rock Hà Nội 2027, vé rẻ nhất 500.000đ..."
    A-->>U: câu trả lời
```

- Mỗi mũi tên `A → L` là **một lần gọi API tính tiền**. Một câu hỏi có thể thành 2–4 lần gọi.
- Mỗi lần gửi lại **toàn bộ** lịch sử: câu hỏi + mô tả tool + các lời gọi + kết quả → token đầu vào tăng dần (giống hội thoại nhiều lượt ở #82).
- Model nhìn thấy tool qua **tên + mô tả + schema tham số**, không thấy code. Mô tả mơ hồ → gọi sai hoặc không gọi.
- Tham số do model sinh ra = **input không tin cậy**: có thể sai kiểu, sai giá trị, thậm chí bị người dùng lái (prompt injection) → kiểm tra trong hàm như kiểm tra request.

### K. `UseFunctionInvocation` và `AIFunctionFactory`

Tự viết vòng lặp ở mục J rất dài. Microsoft.Extensions.AI có sẵn:

| Thành phần | Làm gì |
|---|---|
| `AIFunctionFactory.Create(method, name)` | Bọc một method C# thành `AIFunction`: sinh JSON Schema từ tham số + `[Description]`; khi được gọi thì đọc JSON tham số, chuyển kiểu, gọi method, serialize kết quả. Tham số `CancellationToken`, `IServiceProvider` được **tự truyền**, không lộ ra schema |
| `ChatOptions.Tools` | Danh sách tool gửi kèm request — chỉ tool có trong danh sách mới được gọi |
| `.UseFunctionInvocation()` | Middleware (`FunctionInvokingChatClient`): thấy `FunctionCallContent` trong response → chạy hàm → thêm `FunctionResultContent` → gọi lại model → lặp tới khi model trả lời chữ |

Thiếu `.UseFunctionInvocation()` thì response chỉ chứa **lời đề nghị gọi hàm** (`FunctionCallContent`), `Text` rỗng, không ai chạy hàm.

Mặc định của `FunctionInvokingChatClient` (đọc từ tài liệu XML của gói 11.1.0):

| Thuộc tính | Mặc định | Ý nghĩa |
|---|---|---|
| `MaximumIterationsPerRequest` | **40** | Tối đa 40 vòng "gọi model → chạy tool" mỗi request — chặn model lặp vô hạn (và hóa đơn vô hạn). Thực tế nên hạ xuống (vd 5) |
| `MaximumConsecutiveErrorsPerRequest` | 3 | Tool ném lỗi 3 lần liền thì ném exception ra ngoài |
| `IncludeDetailedErrors` | `false` | Tool ném lỗi → model chỉ nhận thông báo chung chung, **không** thấy message exception (tránh lộ chi tiết nội bộ) |
| `AllowConcurrentInvocation` | `false` | Model xin gọi nhiều tool một lượt → chạy lần lượt |

Thứ tự middleware: `.UseFunctionInvocation().UseLogging()` → logging nằm **bên trong**, ghi lại **từng** lần gọi model (thấy được 2–4 lượt). Đảo ngược thì chỉ thấy một lượt tổng.

### L. Thiết kế tool an toàn

- **Tool chạy với quyền của app**, không phải quyền của người dùng. Tool đọc dữ liệu công khai (sự kiện đang bán) thì ổn; tool đọc đơn hàng phải tự lọc theo `sub` của người đang hỏi — **không** nhận `userId` từ model.
- **Chỉ mở việc đọc** ở buổi này. Việc có hậu quả (đặt vé, thanh toán, hủy) cần người dùng xác nhận — học ở #115 (human-in-the-loop).
- **Trả gọn**: mọi thứ tool trả về là token đầu vào của lượt sau. Trả 5 sự kiện với 5 trường, không trả cả entity.
- **Model vẫn có thể bịa**: hỏi việc không có tool (đặt vé) → model có thể nói "đã đặt xong". System prompt giảm bớt, nhưng câu trả lời quan trọng phải dựa trên dữ liệu tool trả về.

### M. Chọn cái nào

| Tình huống | Chọn |
|---|---|
| Trích xuất / phân loại: đọc email → loại yêu cầu; câu hỏi → bộ lọc; review → điểm cảm xúc | Structured output |
| Biết trước các bước, chỉ cần LLM hiểu ý | Structured output + code tự chạy tiếp (rẻ: 1 lần gọi, dễ test) |
| Không biết trước cần dữ liệu gì, hội thoại mở | Tool calling |
| Nhiều bước, tự lập kế hoạch, có hành động | Agent (#115) = tool calling + vòng lặp + trạng thái + xác nhận |

## 3. Thực hành (→ README mục 3)

Mỗi bước: **đọc phần "Đọc trước"** → trả lời **Đoán** → viết code `TODO` → chạy → so với dự đoán → mới mở **Đáp án**.

### Đã tạo sẵn

| File (TicketHub) | Nội dung |
|---|---|
| `src/TicketHub.Api/Assistant/AssistantOptions.cs` | Cấu hình `Assistant:Provider` + `Assistant:Providers:<tên>:{Endpoint, Model, ApiKey}` (cùng kiểu AiLab) |
| `.../Assistant/AssistantRegistration.cs` | `AddAssistant`: `Provider` trống → không bật (compose, test chạy như cũ); thiếu key → fail fast; đăng ký `IChatClient` + `UseLogging`. **TODO bước 4**: `UseFunctionInvocation` |
| `.../Assistant/AssistantModels.cs` | `AssistantRequest(Question)`, `EventSearchIntent(Keyword, From, To, MaxPrice)` có `[Description]` |
| `.../Assistant/EventSearchTools.cs` | Lớp tool nhận `IEventQueries`, `TimeProvider`; `TodayInVietnam()`. **TODO bước 3**: `ToEventListQuery`; **TODO bước 4**: `SearchEventsAsync`, `GetEventDetailAsync` |
| `.../Assistant/AssistantEndpoints.cs` | Nhóm `/api/assistant` ẩn danh: `GET /provider`; **TODO** `/parse` (bước 2), `/search` (bước 3), `/chat` (bước 4); `DescribeToolCalls` liệt kê lượt gọi tool |
| `Program.cs` | `AddAssistant(...)` → chỉ `MapAssistantEndpoints()` khi bật |
| `appsettings.json` | `Assistant:Provider` = `""`; Kilo (`kilo-auto/free`) và Ollama (`llama3.2:3b`) |
| `appsettings.Development.json` | Log `Microsoft.Extensions.AI` mức `Verbose` → thấy nguyên request / response gửi LLM |
| `TicketHub.Api.csproj` | Gói `Microsoft.Extensions.AI` + `.OpenAI` 11.1.0, `UserSecretsId` |
| `tests/.../TicketHubApiFactory.cs` | `Assistant:Provider` = `""` khi test → test không gọi LLM |
| `TicketHub.Api.http` | Request cho các bước 2–6 (cuối file) |

### Bước 1 — Bật trợ lý bằng cấu hình

**Đọc trước:** `AssistantRegistration.cs` (đọc hết, ngắn) · ôn User Secrets ở [buổi #82 bước 1](buoi-82.md#bước-1--tạo-key-và-cất-vào-user-secrets).

Chạy hạ tầng và đặt cấu hình (key Kilo dùng lại key của AiLab — **tự dán**, không gửi vào chat):

```powershell
cd D:\MyData\MyProjects\TicketHub
docker compose up -d db redis rabbitmq
dotnet user-secrets set "Assistant:Provider" "Kilo" --project src/TicketHub.Api
dotnet user-secrets set "Assistant:Providers:Kilo:ApiKey" "<key Kilo>" --project src/TicketHub.Api
cls
dotnet run --project src/TicketHub.Api
```

Gọi `GET /api/assistant/provider` (request đầu tiên của phần Trợ lý trong `TicketHub.Api.http`).

> **Đoán 1:** Nếu **không** đặt `Assistant:Provider` (như khi chạy compose hoặc test), gọi `GET /api/assistant/provider` nhận được gì? Vì sao thiết kế "để trống là tắt" lại hợp với TicketHub hơn "thiếu là lỗi" như AiLab?

<details><summary>Đáp án</summary>

**404** — endpoint không được map (`Program.cs` chỉ gọi `MapAssistantEndpoints()` khi `AddAssistant` trả `true`). TicketHub chạy ở nhiều nơi (compose, Kubernetes, test, Aspire) mà không nơi nào có key LLM; bắt buộc key thì mọi nơi đó vỡ. Tính năng tùy chọn → "không cấu hình là tắt" (giống Kafka ở #111); nhưng **đã chọn bật** mà thiếu key thì vẫn fail fast. Đã thử: *(điền khi chạy)*
</details>

### Bước 2 — Structured output: câu hỏi → `EventSearchIntent` (TODO bước 2)

**Đọc trước:** mục [2.H](#h-vấn-đề-llm-trả-về-chữ-code-cần-dữ-liệu) và [2.I](#i-structured-output--ba-mức-chặt-dần) · Microsoft Learn: [Microsoft.Extensions.AI libraries](https://learn.microsoft.com/dotnet/ai/microsoft-extensions-ai) (phần "Request structured output" nếu có, hoặc tìm `GetResponseAsync<T>`).

Viết `/parse` theo gợi ý trong `AssistantEndpoints.cs`. **Lần đầu, system prompt KHÔNG có dòng "Hôm nay là …".** Chạy request "Bước 2", xem log (mức `Verbose` in nguyên request gửi đi).

> **Đoán 2a:** Câu hỏi nói "tháng 1 **năm sau**". Không có ngày hôm nay trong prompt, `From` sẽ là năm nào? Vì sao?
>
> **Đoán 2b:** So với request `/chat` ở #82, request gửi lên LLM có thêm phần nào? (tìm trong log)

Sau đó thêm dòng `Hôm nay là {tools.TodayInVietnam():yyyy-MM-dd}` vào system, chạy lại.

<details><summary>Đáp án</summary>

- 2a: model không biết hôm nay là ngày nào — nó chỉ có kiến thức tới **knowledge cutoff** và đoán "năm nay" theo dữ liệu huấn luyện (thường 2023–2025). Mọi thứ phụ thuộc thời gian ("tháng sau", "cuối tuần") phải **đưa ngày hiện tại vào prompt**, lấy từ `TimeProvider` (test được). Đã thử (30/12/2026, `kilo-auto/free`, câu "concert rock ở Hà Nội trong tháng 1 năm sau, dưới 800 nghìn"):

| | Không có ngày hôm nay | Có "Hôm nay là 2026-12-30" |
|---|---|---|
| Model thật (`AnsweredBy`) | `reflection/beam-contributor` | `nvidia/nemotron-3.5-super-vl:free` |
| `from` → `to` | **`2025-01-01` → `2025-01-31`** (sai năm) | `2027-01-01` → `2027-01-31` |
| `keyword` | `rock` | `concert rock` (cả cụm → `ILIKE` sẽ không khớp, xem bước 3) |
| Token vào / ra | 344 / 1025 | 87 / 1179 |

Cả hai `parsed: true` — JSON đúng schema nhưng lần 1 sai năm. Đầu ra ~80 ký tự JSON mà tốn hơn 1000 token: phần lớn là token suy nghĩ của model reasoning. Token vào 344 vs 87 không so được vì router chọn hai model khác nhau (khác tokenizer).
- 2b: có thêm `response_format` kiểu `json_schema` chứa schema sinh từ `EventSearchIntent` (tên trường, kiểu, `[Description]`). Schema này cũng tốn token đầu vào. Đã thử — log `Verbose` của `GetResponseAsync invoked`:

```json
"responseFormat": {
  "$type": "json",
  "schema": {
    "type": "object",
    "properties": {
      "keyword":  { "description": "Một từ khóa ngắn … giữ nguyên dấu tiếng Việt…", "type": ["string", "null"] },
      "from":     { "description": "Ngày bắt đầu khoảng tìm (yyyy-MM-dd)…", "type": ["string", "null"], "format": "date" },
      "to":       { "…": "…" },
      "maxPrice": { "description": "… (800 nghìn = 800000)…", "type": ["number", "null"] }
    },
    "required": ["keyword", "from", "to", "maxPrice"]
  },
  "schemaName": "EventSearchIntent"
}
```

Để ý: `DateOnly?` → `string` + `format: date`; nullable → `["string", "null"]` nhưng **vẫn nằm trong `required`** (model phải ghi rõ `null`, không được bỏ trường). Cùng câu hỏi, cùng model `super-vl`, chạy 2 lần: token suy nghĩ **1125 rồi 169**, thời gian **13,3 s rồi 4,9 s** — chi phí và độ trễ của một lời gọi giống hệt nhau có thể chênh gấp 3–6 lần.

Log mức `Verbose` in **nguyên văn prompt và câu trả lời** — chỉ bật ở Development; production mà bật là ghi dữ liệu người dùng vào log.
</details>

### Bước 3 — Tìm bằng câu hỏi tự nhiên, code cầm lái (TODO bước 3)

**Đọc trước:** cuối mục [2.I](#i-structured-output--ba-mức-chặt-dần) (schema ≠ giá trị đúng) · `GetPublishedAsync` trong `src/Modules/Events/TicketHub.Events.Infrastructure/Persistence/EventQueries.cs` (lọc `ILIKE`, so `StartsAt`).

Viết `ToEventListQuery` trong `EventSearchTools.cs` và `/search` (parse → kiểm tra → tìm). Chạy request "Bước 3", rồi tự thử thêm vài câu.

> **Đoán 3a:** Trong `ToEventListQuery`, nếu chỉ viết `intent.From.Value.ToDateTime(TimeOnly.MinValue)` (không đổi sang UTC) thì query chạy được không? (Gợi ý: cột `StartsAt` là `timestamp with time zone`, Npgsql 6+.)
>
> **Đoán 3b:** Hỏi "Có gì ở **Ha Noi** không?" (không dấu) trong khi địa điểm lưu là "Hà Nội". Có ra kết quả không? Lỗi nằm ở LLM hay ở chỗ khác?

<details><summary>Đáp án</summary>

- 3a: văng exception — Npgsql không cho ghi `DateTime` khác UTC vào `timestamptz`; phải đổi 00:00 giờ Việt Nam sang UTC.
  - Đã thử (console nháp gọi `EventQueries` thật, chỉ đọc DB):

    | `From` truyền vào | Kết quả |
    |---|---|
    | `ToDateTime(...)` → `Kind = Unspecified` | `System.ArgumentException: Cannot write DateTime with Kind=Unspecified to PostgreSQL type 'timestamp with time zone', only UTC is supported.` |
    | `Kind = Local` | cùng lỗi (`Kind=Local`) — Npgsql chỉ nhận `Utc` |
    | `ConvertTimeToUtc(..., VietnamTime)` | OK, 25 sự kiện |

  - Lỗi văng lúc **EF chạy query** (`GetPublishedAsync`), không phải lúc tạo `DateTime`.
  - **Bẫy gặp khi làm:** `ConvertTimeToUtc(dt)` một tham số (không truyền múi giờ) **không** văng lỗi — nó coi `Unspecified` là giờ của **máy chạy app**. Máy dev đặt giờ VN nên ra đúng; lên container Linux (múi giờ UTC) thì 00:00 thành 07:00 giờ VN, lệch 7 tiếng mà không báo gì. Luôn truyền `VietnamTime`.
  - Cùng một câu hỏi, hai lần chạy model trả `from` khác nhau (`2027-01-01` rồi `2026-12-31`) — kết quả tìm giống nhau vì sự kiện đã diễn ra đằng nào cũng bị lọc.
- 3b: không — `ILIKE` bỏ qua hoa/thường nhưng **không** bỏ qua dấu. LLM làm đúng việc: chép nguyên từ người dùng gõ. Cách sửa thuộc tầng tìm kiếm (extension `unaccent` / cột đã bỏ dấu); dặn model "thêm dấu tiếng Việt" chỉ là vá, không chắc chắn.
  - Đã thử:

    | Câu hỏi (`/search`, Kilo) | `keyword` model trả | Kết quả |
    |---|---|---|
    | "Có sự kiện gì ở Hà Nội không?" | `Hà Nội` | 15 sự kiện, toàn "Hà Nội" |
    | "Có sự kiện gì ở Ha Noi không?" | `Ha Noi` | 9 sự kiện, toàn "Ha Noi" |

    Gọi thẳng `EventQueries`: `Q = "hà nội"` (chữ thường) vẫn ra đúng 15 sự kiện "Hà Nội" → hoa/thường không sao, chỉ dấu là khác. Hai nhóm dữ liệu không bao giờ thấy nhau.
</details>

### Bước 4 — Tool calling (TODO bước 4)

**Đọc trước:** mục [2.J](#j-tool-calling--model-không-chạy-code), [2.K](#k-usefunctioninvocation-và-aifunctionfactory), [2.L](#l-thiết-kế-tool-an-toàn) · Microsoft Learn: [Microsoft.Extensions.AI libraries](https://learn.microsoft.com/dotnet/ai/microsoft-extensions-ai) (phần "Tool calling").

1. Viết `SearchEventsAsync` và `GetEventDetailAsync` (có `[Description]`), và `/chat` với `ChatOptions.Tools`. **Chưa** thêm `UseFunctionInvocation`.
2. Chạy request "Bước 4" đầu tiên.

> **Đoán 4a:** Chưa có `UseFunctionInvocation`, `/chat` trả về gì? `Answer` có chữ không? `FinishReason` là gì?

3. Thêm `.UseFunctionInvocation()` vào `AssistantRegistration.cs`, chạy lại cả hai request "Bước 4".

> **Đoán 4b:** Câu "Tháng sau có sự kiện gì vé dưới 1 triệu? Hạng vé rẻ nhất giá bao nhiêu?" — model gọi LLM bao nhiêu lần, gọi những tool nào? `InputTokens` so với `/parse` gấp khoảng mấy lần?
>
> **Đoán 4c:** Câu "Chào bạn, bạn làm được gì?" có gọi tool không?

<details><summary>Đáp án</summary>

- 4a: model trả về **lời đề nghị** gọi `search_events` (`FunctionCallContent`), `Answer` rỗng, `FinishReason` = `tool_calls`. Không ai chạy hàm — đúng như "model không chạy code".
  - Đã thử (console nháp dùng chính `EventSearchTools.cs`, cùng system prompt với `/chat`, bỏ `FunctionInvokingChatClient`; câu hỏi của 4b):

    | Model | Số lần gọi LLM | `FinishReason` | Tham số model đề nghị | Answer | Token vào / ra |
    |---|---|---|---|---|---|
    | Ollama llama3.2:3b | 1 | `tool_calls` | `from 2026-01-01, to 2026-12-31, maxPrice "1000000", keyword ""` — **sai năm** | rỗng | 536 / 47 |
    | Kilo (`upstage/solar-mini-4-5-free`) | 1 | `tool_calls` | `from 2027-01-01, to 2027-01-31, maxPrice 1000000` — đúng | rỗng | 730 / 180 |

  - Token vào đã ~536–730 dù chưa gọi tool nào: phần lớn là **mô tả hai tool** gửi kèm mọi request.
- 4b: ít nhất 2 lần (gọi `search_events` → trả lời); thường 3 (thêm `get_event_detail` để lấy giá từng hạng). `Usage` của response là **tổng** các lượt; token đầu vào lớn hơn nhiều vì mỗi lượt gửi lại mô tả tool + kết quả.
  - Đã thử (có `UseFunctionInvocation`):

    | Model | Lần gọi LLM | Tool đã gọi | Token vào / ra | Thời gian | Nhận xét |
    |---|---|---|---|---|---|
    | Ollama llama3.2:3b (qua `/chat`) | 2 | `search_events(from 2026-12-31, to 2027-01-31, maxPrice 1000000)` | 1203 / 143 | 31,5 s | Đúng giá rẻ nhất 500.000; chỉ kể 1 trong 24 sự kiện; tự thêm câu "giá vé có thể thay đổi tùy nguồn vé" — **không có trong kết quả tool** |
    | Kilo → `upstage/solar-mini-4-5-free` | 3 | `search_events` → `get_event_detail` (1 sự kiện) | 3342 / 1120 | 11,5 s | Trả lời đúng: 24 kết quả, LAB64 Concert **09:33** (giờ VN — nhờ đổi `StartsAt` sang +07:00), hạng VIP 500.000 |
    | Kilo → `nemotron-3.5-super-vl:free` | 6 | 3× `search_events` (chia nửa tháng, có lượt gọi **song song** 2 tool một lúc) + 2× `get_event_detail` | 10353 / 3216 | 115 s | Kết quả đúng nhưng tốn gấp ~3 lần solar-mini |
    | Kilo (lần đầu) | — | — | — | — | **Crash**: provider trả response không có `choices` → `ArgumentOutOfRangeException` trong `OpenAIChatClient`. Ở `/chat` thật sẽ thành 500 |

  - So với `/parse` (87–344 token vào): gấp khoảng **4–30 lần**, và tùy model quyết định gọi bao nhiêu vòng. Cùng một câu, `kilo-auto` chuyển sang model khác thì số vòng đi từ 3 lên 6, thời gian từ 11 s lên 115 s → muốn ổn định chi phí phải **ghim model** và/hoặc giảm `MaximumIterationsPerRequest`.
- 4c: thường không — model tự quyết định có cần tool hay không (`ToolMode` mặc định `Auto`).
  - Đã thử:

    | Model | Gọi tool? | Token vào / ra | Nhận xét |
    |---|---|---|---|
    | Kilo → `reflection/beam-contributor` | Không, 1 lần gọi LLM, `stop` | 419 / 205 | Giới thiệu đúng vai trò, nhắc "không đặt vé hộ" |
    | Ollama llama3.2:3b (qua `/chat`) | **Có**: `search_events(keyword "null", id "null", from = to = 2026-12-31)` | 744 / 83 | Model nhỏ "nhiệt tình quá": gọi tool không cần thiết, truyền chuỗi `"null"` thay cho null và **bịa thêm tham số `id`** không có trong schema (bị bỏ qua) → tìm từ khóa "null", 0 kết quả |

  - Bài học: tham số tool do model sinh ra phải coi như input người dùng — có thể sai kiểu, sai giá trị, thừa trường.
</details>

### Bước 5 — Nhìn vào vòng lặp

**Đọc trước:** `DescribeToolCalls` trong `AssistantEndpoints.cs` · log `Microsoft.Extensions.AI` trong console.

Với câu hỏi ở 4b, đối chiếu `ToolCalls` trong response với log: tham số model sinh ra (`from`, `to`, `maxPrice`) có đúng ý câu hỏi không? Kết quả tool gửi lại cho model trông thế nào?

> **Đoán 5:** Nếu `get_event_detail` ném exception (vd model truyền id không tồn tại mà code `throw`), người dùng nhận 500 hay model vẫn trả lời? Model có thấy message của exception không?

<details><summary>Đáp án</summary>

`FunctionInvokingChatClient` bắt exception, gửi cho model một kết quả lỗi **chung chung** (`IncludeDetailedErrors = false`), model thường trả lời kiểu "không tìm thấy". Lỗi 3 lần liền (`MaximumConsecutiveErrorsPerRequest`) mới ném ra ngoài. Đã thử: *(điền khi chạy)*
</details>

### Bước 6 — Việc không có tool để làm

Chạy request "Bước 6" ("Đặt giúp tôi 2 vé…").

> **Đoán 6:** Không có tool đặt vé. Model trả lời thế nào? Có khi nào nó nói "đã đặt xong"?

<details><summary>Đáp án</summary>

Tùy model và system prompt: model tốt + prompt có "không đặt vé hộ" → từ chối, hướng dẫn tự đặt; model nhỏ hoặc prompt lỏng → có thể **bịa** "đã đặt thành công". Vì vậy câu trả lời về việc **đã làm** phải dựa trên kết quả tool thật, và hành động có hậu quả cần xác nhận (#115). Đã thử: *(điền khi chạy)*
</details>

### Bước 7 — So với model nhỏ trên máy

Chạy lại các request bước 2–4 với Ollama (Ollama phải đang mở):

```powershell
dotnet run --project src/TicketHub.Api -- --Assistant:Provider=Ollama
```

> **Đoán 7:** Trong hai việc structured output và tool calling, `llama3.2:3b` làm tốt việc nào hơn? (Gợi ý: bảng ở mục 2.I.)

<details><summary>Đáp án</summary>

Tool calling tốt hơn: tham số tool là JSON nhỏ, phẳng; còn structured output ở Ollama trả ngày sai định dạng / sai năm nên `TryGetResult` = `false`. Đã thử: *(điền khi chạy)*
</details>

## 4. Bẫy (→ README mục 4)

| Bẫy | Hậu quả | Cách tránh |
|---|---|---|
| Tin JSON của model vì "đã có schema" | Ngày sai năm, từ khóa là cả câu, mọi trường `null` — đúng hình dạng, sai nội dung | `TryGetResult` + kiểm tra giá trị bằng code như input người dùng |
| Quên đưa ngày hôm nay vào prompt | "Tháng sau" thành tháng của năm trong dữ liệu huấn luyện | `TimeProvider` → system prompt |
| `DateTime` không có `Kind = Utc` gửi vào `timestamptz` | Npgsql ném lỗi | Đổi từ giờ Việt Nam sang UTC trước khi query |
| Tưởng model tự chạy hàm | Thiếu `UseFunctionInvocation` → response rỗng, `tool_calls` | Thêm middleware, hoặc tự viết vòng lặp |
| Tool nhận `userId` / quyền từ tham số model | Người dùng lái model đọc dữ liệu của người khác | Quyền lấy từ `HttpContext` / token, không từ model |
| Tool trả cả entity lớn | Token đầu vào phình mỗi lượt, chậm và đắt | Trả DTO gọn, giới hạn số dòng |
| Để `MaximumIterationsPerRequest` mặc định 40 | Model lặp gọi tool → một câu hỏi thành vài chục lần gọi tính tiền | Hạ xuống (vd 5) |
| Mô tả tool / tham số mơ hồ | Model không gọi, gọi sai tool, truyền sai đơn vị (800 thay vì 800000) | `[Description]` rõ: làm gì, khi nào dùng, đơn vị, định dạng |

## 5. Câu hỏi tự kiểm tra (→ README mục 5)

1. Structured output và tool calling khác nhau thế nào về "ai cầm lái"? Cho một ví dụ TicketHub nên dùng mỗi loại.
2. "Model gọi hàm của mình" — thực tế bước nào do model làm, bước nào do code làm? Vì sao điều đó quan trọng với bảo mật?
3. Đã có JSON Schema rồi, sao vẫn phải kiểm tra kết quả? Cho hai ví dụ JSON đúng schema mà sai.
4. Một câu hỏi qua `/chat` tốn bao nhiêu lần gọi LLM? Token đầu vào tăng do những phần nào?

## 6. Checklist (→ README mục 6)

- [ ] Bước 1: bật / tắt trợ lý bằng cấu hình, key trong User Secrets của TicketHub
- [ ] Bước 2: `/parse` trả `EventSearchIntent`; thấy `response_format` trong log; so có / không có ngày hôm nay
- [ ] Bước 3: `/search` kiểm tra giá trị, đổi giờ VN → UTC, tìm được sự kiện thật
- [ ] Bước 4–5: `/chat` gọi `search_events` / `get_event_detail`; thấy được vòng lặp và token
- [ ] Bước 6–7: thử việc không có tool; so với Ollama
- [ ] 79 test cũ vẫn xanh (trợ lý tắt khi test); không có key trong git
