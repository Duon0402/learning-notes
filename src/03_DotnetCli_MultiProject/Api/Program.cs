using Core;

var builder = WebApplication.CreateBuilder(args);

// Đăng ký dịch vụ từ Core vào Dependency Injection Container
builder.Services.AddScoped<IOrderService, OrderService>();

var app = builder.Build();

app.MapGet("/", () => "API đang chạy bình thường.");

// Endpoint kiểm tra tính toán đơn hàng
app.MapPost("/api/orders/calculate", (Order order, IOrderService orderService) =>
{
    try
    {
        var finalAmount = orderService.CalculateFinalAmount(order);
        return Results.Ok(new
        {
            OriginalAmount = order.TotalAmount,
            IsVip = order.IsVipCustomer,
            FinalAmount = finalAmount
        });
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { Error = ex.Message });
    }
});

app.Run();