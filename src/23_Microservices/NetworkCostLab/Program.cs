using System.Diagnostics;
using System.Net.Http.Json;

Console.OutputEncoding = System.Text.Encoding.UTF8;

// "Booking" hỏi "Events" giá hạng vé: cùng process (gọi method) vs qua mạng (HTTP + JSON)
var catalog = new Catalog();

var builder = WebApplication.CreateSlimBuilder();
builder.Logging.ClearProviders();
builder.WebHost.UseUrls("http://localhost:5401");
var app = builder.Build();
app.MapGet("/ticket-types/{id:guid}", (Guid id) => catalog.GetTicketType(id));
await app.StartAsync();

var http = new HttpClient { BaseAddress = new Uri("http://localhost:5401") };
var id = Guid.NewGuid();
const int N = 2000;

// làm nóng
catalog.GetTicketType(id);
await http.GetFromJsonAsync<TicketType>($"/ticket-types/{id}");

var sw = Stopwatch.StartNew();
for (var i = 0; i < N; i++) catalog.GetTicketType(id);
sw.Stop();
Console.WriteLine($"In-process : {sw.Elapsed.TotalMicroseconds / N,10:F3} µs / lần");

sw.Restart();
for (var i = 0; i < N; i++) await http.GetFromJsonAsync<TicketType>($"/ticket-types/{id}");
sw.Stop();
Console.WriteLine($"HTTP local : {sw.Elapsed.TotalMicroseconds / N,10:F3} µs / lần");

// Service bên kia tắt
await app.StopAsync();
try
{
    await http.GetFromJsonAsync<TicketType>($"/ticket-types/{id}");
}
catch (Exception ex)
{
    Console.WriteLine($"Khi Events tắt: {ex.GetType().Name}: {ex.Message}");
}

record TicketType(Guid Id, string Name, decimal Price);

class Catalog
{
    public TicketType GetTicketType(Guid id) => new(id, "VIP", 500_000);
}
