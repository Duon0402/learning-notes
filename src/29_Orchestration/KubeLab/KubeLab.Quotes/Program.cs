// Buổi #73 — KubeLab.Quotes: service "phía sau": trả một câu trích dẫn + tên pod đang trả lời
var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

string[] quotes =
[
    "Talk is cheap. Show me the code.",
    "Premature optimization is the root of all evil.",
    "Make it work, make it right, make it fast.",
    "Simplicity is prerequisite for reliability."
];

// Bật / tắt tay để thấy livenessProbe và readinessProbe làm gì (bước 6)
var live = true;
var ready = true;

app.MapGet("/quotes/random", (IConfiguration config) => new
{
    // Trong container, MachineName = hostname = tên pod
    pod = Environment.MachineName,
    greeting = config["Quotes:Greeting"] ?? "(chưa có Quotes:Greeting)",
    apiKeyLength = config["Quotes:ApiKey"]?.Length ?? 0,
    quote = quotes[Random.Shared.Next(quotes.Length)]
});

app.MapGet("/health/live", () => live ? Results.Ok("live") : Results.StatusCode(503));
app.MapGet("/health/ready", () => ready ? Results.Ok("ready") : Results.StatusCode(503));

app.MapPost("/lab/live/{value:bool}", (bool value) =>
{
    live = value;
    return new { pod = Environment.MachineName, live };
});

app.MapPost("/lab/ready/{value:bool}", (bool value) =>
{
    ready = value;
    return new { pod = Environment.MachineName, ready };
});

app.Run();
