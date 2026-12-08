// Buổi #73 — KubeLab.Web: service "phía trước": gọi Quotes qua HTTP rồi ghép kết quả
var builder = WebApplication.CreateBuilder(args);

// Quotes:BaseUrl: chạy trên máy = http://localhost:5181; trong cluster = http://quotes (tên Service)
builder.Services.AddHttpClient("quotes", client =>
{
    client.BaseAddress = new Uri(builder.Configuration["Quotes:BaseUrl"] ?? "http://localhost:5181");
    client.Timeout = TimeSpan.FromSeconds(5);
});

var app = builder.Build();

app.MapGet("/", async (IHttpClientFactory factory) =>
{
    var quote = await factory.CreateClient("quotes").GetFromJsonAsync<QuoteResponse>("/quotes/random");
    return new { webPod = Environment.MachineName, quote };
});

// Gọi Quotes n lần, đếm mỗi pod Quotes trả lời bao nhiêu lần
app.MapGet("/spread", async (IHttpClientFactory factory, int n = 20) =>
{
    var client = factory.CreateClient("quotes");
    var pods = new List<string>();
    for (var i = 0; i < n; i++)
    {
        var quote = await client.GetFromJsonAsync<QuoteResponse>("/quotes/random");
        pods.Add(quote!.Pod);
    }

    return new
    {
        webPod = Environment.MachineName,
        calls = n,
        byPod = pods.GroupBy(p => p).ToDictionary(g => g.Key, g => g.Count())
    };
});

app.MapGet("/health/live", () => Results.Ok("live"));

app.Run();

record QuoteResponse(string Pod, string Greeting, int ApiKeyLength, string Quote);
