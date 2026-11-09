using Microsoft.EntityFrameworkCore;
using DistributedCacheDemo.Extensions;
using DistributedCacheDemo.Data;
using DistributedCacheDemo.Middleware;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddOpenApi();

builder.Services.AddDbContext<AppDbContext>(options =>
{
    options.UseSqlite(builder.Configuration.GetConnectionString("TodoDb"));
});

// Mọi service của project đăng ký trong Extensions/ServiceCollectionExtensions.cs
builder.Services.AddApplicationServices();

// IDistributedCache bản RAM: mỗi process một cache riêng → chỉ dev / test; nhiều instance thì đổi sang Redis (buổi #32)
builder.Services.AddDistributedMemoryCache();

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