using AspNetCoreBasics.Services;
using Microsoft.Extensions.Options;
using System.ComponentModel.DataAnnotations;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

builder.Services.AddOptions<GreetingOptions>()
    .Bind(builder.Configuration.GetSection(GreetingOptions.SectionName))
    .ValidateDataAnnotations()   // dùng [Required], [Range(1, 100)]... đặt trên property
    .ValidateOnStart();          // kiểm tra lúc khởi động, không đợi lần dùng đầu tiên

builder.Services.AddSingleton<TodoStore>();

builder.Services.AddControllers();   // đăng ký service của MVC (model binding, validation, JSON...)

var app = builder.Build();

app.Use(async (context, next) =>
{
    Console.WriteLine($"[A] -> {context.Request.Path}");
    await next(); // chuyển request cho middleware kế tiếp
    Console.WriteLine("[A] <-");
});

app.Use(async (context, next) =>
{
    Console.WriteLine("[B] ->");
    await next();
    Console.WriteLine("[B] <-");
});

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

var summaries = new[]
{
    "Freezing", "Bracing", "Chilly", "Cool", "Mild", "Warm", "Balmy", "Hot", "Sweltering", "Scorching"
};

app.MapGet("/weatherforecast", () =>
{
    var forecast = Enumerable.Range(1, 5).Select(index =>
        new WeatherForecast
        (
            DateOnly.FromDateTime(DateTime.Now.AddDays(index)),
            Random.Shared.Next(-20, 55),
            summaries[Random.Shared.Next(summaries.Length)]
        ))
        .ToArray();
    return forecast;
})
.WithName("GetWeatherForecast");

app.MapGet("/config", (IConfiguration config) => new
{
    Message = config["Greeting:Message"],
    MaxItems = config.GetValue<int>("Greeting:MaxItems")
});

app.MapGet("/options", (
    IOptions<GreetingOptions> options,
    IOptionsSnapshot<GreetingOptions> snapshot,
    IOptionsMonitor<GreetingOptions> monitor) => new
    {
        Options = options.Value.MaxItems,
        Snapshot = snapshot.Value.MaxItems,
        Monitor = monitor.CurrentValue.MaxItems
    });

app.MapControllers();                // quét các controller, đăng ký mỗi action thành một endpoint

app.Run();

record WeatherForecast(DateOnly Date, int TemperatureC, string? Summary)
{
    public int TemperatureF => 32 + (int)(TemperatureC / 0.5556);
}


class GreetingOptions
{
    public const string SectionName = "Greeting";

    [Required]
    public string Message { get; set; } = string.Empty;

    [Range(1, 100)]
    public int MaxItems { get; set; }
}