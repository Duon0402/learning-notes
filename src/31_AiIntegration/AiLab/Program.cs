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

app.MapPost("/chat", async (ChatRequest req, IChatClient chat, CancellationToken ct) =>
{
    var stopwatch = Stopwatch.StartNew();

    var chatOptions = new ChatOptions
    {
        Temperature = req.Temperature,
        MaxOutputTokens = req.MaxOutputTokens
    };

    var response = await chat.GetResponseAsync(req.Message, chatOptions, ct);

    return Results.Ok(new
    {
        Content = response.Text,
        FinishReason = response.FinishReason?.Value,
        llm.Provider,
        // Model gửi đi (vd kilo-auto/free) khác model thực sự trả lời — router tự chọn mỗi lần gọi.
        RequestedModel = provider.Model,
        AnsweredBy = response.ModelId,
        InputTokens = response.Usage?.InputTokenCount,
        OutputTokens = response.Usage?.OutputTokenCount,
        TotalTokens = response.Usage?.TotalTokenCount,
        ElapsedMilliseconds = stopwatch.ElapsedMilliseconds
    });
});

app.MapPost("/chat/stream", (ChatRequest req, IChatClient chat, CancellationToken ct) =>
{
    return TypedResults.ServerSentEvents(StreamText(chat, req, ct));
});

async IAsyncEnumerable<string> StreamText(IChatClient chat, ChatRequest req, [EnumeratorCancellation] CancellationToken ct)
{
    var chatOptions = new ChatOptions
    {
        Temperature = req.Temperature,
        MaxOutputTokens = req.MaxOutputTokens
    };

    await foreach (var update in chat.GetStreamingResponseAsync(req.Message, chatOptions, ct))
    {
        // Mảnh đầu (chỉ báo role) và mảnh cuối (FinishReason, Usage) không có chữ → bỏ, khỏi gửi "data: " rỗng.
        if (!string.IsNullOrEmpty(update.Text))
        {
            yield return update.Text;
        }
    }
}

app.MapPost("/chat/conversation", async (ConversationRequest req, IChatClient chat, CancellationToken ct) =>
{
    var messages = new List<ChatMessage>
    {
        new (ChatRole.System, "Bạn là trợ lý AI của hệ thống TicketHub. Hãy hỗ trợ người dùng về vé, sự kiện và đặt chỗ. Chỉ trả lời câu hỏi về sự kiện, vé, thanh toán của TicketHub; câu ngoài phạm vi thì từ chối lịch sự bằng một câu.")
    };

    foreach (var item in req.History)
    {
        messages.Add(new ChatMessage(new ChatRole(item.Role), item.Text));
    }

    // Tin cuối phải là của user: thiếu dòng này model chỉ thấy system + lịch sử → tự chào hoặc viết tiếp câu assistant cũ.
    messages.Add(new ChatMessage(ChatRole.User, req.Message));

    var response = await chat.GetResponseAsync(messages, cancellationToken: ct);

    return Results.Ok(new
    {
        Content = response.Text,
        MessagesSent = messages.Count,
        AnsweredBy = response.ModelId,
        InputTokens = response.Usage?.InputTokenCount,
        OutputTokens = response.Usage?.OutputTokenCount
    });
});

app.Run();

record ChatRequest(string Message, float? Temperature = null, int? MaxOutputTokens = null);

// Role: "user" hoặc "assistant".
record ChatTurn(string Role, string Text);

record ConversationRequest(string Message, List<ChatTurn> History);

class LlmOptions
{
    public string Provider { get; set; } = "Ollama";
    public Dictionary<string, ProviderOptions> Providers { get; set; } = [];
}

class ProviderOptions
{
    public string Endpoint { get; set; } = "";
    public string Model { get; set; } = "";
    public string? ApiKey { get; set; }
}
