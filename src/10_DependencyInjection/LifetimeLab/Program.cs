using DependencyInjectionLab.Services;
using DependencyInjectionLab.Workers;
using Microsoft.AspNetCore.Mvc;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

builder.Services.AddSingleton<ISingletonOperation, Operation>();
builder.Services.AddScoped<IScopedOperation, Operation>();
builder.Services.AddTransient<ITransientOperation, Operation>();

builder.Services.AddScoped<OperationReporter>();

builder.Services.AddSingleton<StatsCache>();

builder.Services.AddHostedService<ReportWorker>();

// Bước 5: kiểm tra scope ở MỌI môi trường (mặc định CreateBuilder chỉ bật khi Development)
builder.Host.UseDefaultServiceProvider(options =>
{
    options.ValidateScopes = true;    // chặn Scoped bị lấy từ root / bị Singleton giữ
    options.ValidateOnBuild = true;   // kiểm tra cả cây phụ thuộc ngay trong Build()
});

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

// Cùng một request: so Guid endpoint nhận trực tiếp với Guid mà OperationReporter nhận
app.MapGet("/lifetimes", (
    [FromServices] ITransientOperation transient,
    [FromServices] IScopedOperation scoped,
    [FromServices] ISingletonOperation singleton,
    [FromServices] OperationReporter reporter) => new
    {
        Transient = new[] { transient.OperationId, reporter.Transient.OperationId },
        Scoped = new[] { scoped.OperationId, reporter.Scoped.OperationId },
        Singleton = new[] { singleton.OperationId, reporter.Singleton.OperationId }
    });

// Guid của IScopedOperation mà StatsCache (Singleton) đang giữ
// [FromServices]: lấy từ DI — chưa đăng ký thì chỉ lỗi khi gọi endpoint này, app vẫn khởi động được
app.MapGet("/cache", ([FromServices] StatsCache cache) => new { OperationId = cache.GetOperationId() });

app.Run();
