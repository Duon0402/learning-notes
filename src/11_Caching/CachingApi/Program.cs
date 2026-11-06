using Microsoft.EntityFrameworkCore;
using CachingApi.Extensions;
using CachingApi.Data;
using CachingApi.Middleware;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

builder.Services.AddDbContext<AppDbContext>(options =>
{
    options.UseSqlite(builder.Configuration.GetConnectionString("TodoDb"));
});

// Mọi service của project đăng ký trong Extensions/ServiceCollectionExtensions.cs
builder.Services.AddApplicationServices();

// TODO (bước 1): đăng ký IMemoryCache — CategoryService / TodoService đã nhận IMemoryCache qua constructor

builder.Services.AddControllers();

var app = builder.Build();

// Đo thời gian mỗi request → header X-Elapsed-Ms (đặt đầu pipeline để đo trọn phần phía sau)
app.UseMiddleware<RequestTimingMiddleware>();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

app.MapControllers();

app.Run();
