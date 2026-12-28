// Buổi #82 — Gọi LLM từ ASP.NET Core bằng Microsoft.Extensions.AI (IChatClient).
// Đã tạo sẵn: cấu hình nhà cung cấp (LlmOptions), các endpoint rỗng, record request.
// Bạn viết các chỗ TODO theo thứ tự bước trong drafts/buoi-82.md.
using Microsoft.Extensions.AI;
using OpenAI;
using System.ClientModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;

Console.OutputEncoding = Encoding.UTF8;

var builder = WebApplication.CreateBuilder(args);

// Llm:Provider chọn nhà cung cấp đang dùng; Llm:Providers:<tên>:ApiKey nằm trong User Secrets.
var llm = builder.Configuration.GetSection("Llm").Get<LlmOptions>() ?? new LlmOptions();
var provider = llm.Providers.GetValueOrDefault(llm.Provider)
    ?? throw new InvalidOperationException($"Không có cấu hình cho Llm:Providers:{llm.Provider}");

// Fail fast: thiếu / rỗng thì app không khởi động, thông báo chỉ rõ cách sửa.
var configPrefix = $"Llm:Providers:{llm.Provider}";

var apiKey = string.IsNullOrWhiteSpace(provider.ApiKey)
    ? throw new InvalidOperationException(
        $"Thiếu {configPrefix}:ApiKey — chạy: dotnet user-secrets set \"{configPrefix}:ApiKey\" \"<key>\"")
    : provider.ApiKey;

var endpoint = string.IsNullOrWhiteSpace(provider.Endpoint)
    ? throw new InvalidOperationException($"Thiếu {configPrefix}:Endpoint trong appsettings.json")
    : new Uri(provider.Endpoint);

if (string.IsNullOrWhiteSpace(provider.Model))
{
    throw new InvalidOperationException($"Thiếu {configPrefix}:Model trong appsettings.json");
}

var openAIClientOptions = new OpenAIClientOptions
{
    Endpoint = endpoint
};

var openAIClient = new OpenAIClient(
    new ApiKeyCredential(apiKey),
    openAIClientOptions
);

var chatClient = openAIClient
    .GetChatClient(provider.Model)
    .AsIChatClient();

builder.Services.AddChatClient(chatClient).UseLogging();

var app = builder.Build();

app.MapGet("/provider", () => new { llm.Provider, provider.Endpoint, provider.Model, HasKey = !string.IsNullOrEmpty(provider.ApiKey) });

// TODO (bước 3): gọi LLM một lần, trả về câu trả lời kèm số liệu để quan sát.
//   - Nhận IChatClient qua tham số của handler.
//   - GetResponseAsync(req.Message, new ChatOptions { Temperature = ..., MaxOutputTokens = ... }, ct).
//   - Trả: Text, FinishReason, Usage.InputTokenCount, Usage.OutputTokenCount, ModelId, ElapsedMs (Stopwatch).

app.MapPost("/chat", (ChatRequest req) => Results.Problem("TODO (bước 3)", statusCode: 501));

// TODO (bước 4): stream câu trả lời về client bằng Server-Sent Events.
//   - Viết hàm async IAsyncEnumerable<string> duyệt GetStreamingResponseAsync, yield từng update.Text (bỏ chuỗi rỗng).
//   - Trả TypedResults.ServerSentEvents(...).
app.MapPost("/chat/stream", (ChatRequest req) => Results.Problem("TODO (bước 4)", statusCode: 501));

// TODO (bước 5): hội thoại nhiều lượt. LLM không nhớ gì giữa các lần gọi — client gửi lại lịch sử.
//   - Dựng List<ChatMessage>: 1 tin ChatRole.System (vai trò trợ lý TicketHub), các lượt trong req.History, cuối cùng là req.Message.
//   - Gọi GetResponseAsync(messages, ...); trả Text và Usage.InputTokenCount để thấy lịch sử làm tăng token.
app.MapPost("/chat/conversation", (ConversationRequest req) => Results.Problem("TODO (bước 5)", statusCode: 501));

app.Run();

record ChatRequest(string Message, float? Temperature = null, int? MaxOutputTokens = null);

// Role: "user" hoặc "assistant".
record ChatTurn(string Role, string Text);

record ConversationRequest(string Message, List<ChatTurn> History);

class LlmOptions
{
    public string Provider { get; set; } = "GitHubModels";
    public Dictionary<string, ProviderOptions> Providers { get; set; } = [];
}

class ProviderOptions
{
    public string Endpoint { get; set; } = "";
    public string Model { get; set; } = "";
    public string? ApiKey { get; set; }
}
