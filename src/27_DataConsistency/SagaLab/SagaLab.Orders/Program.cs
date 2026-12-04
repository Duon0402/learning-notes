using MassTransit;
using SagaLab.Contracts;
using SagaLab.Orders;

var builder = WebApplication.CreateBuilder(args);
var mode = SagaMode.Read(builder.Configuration);

builder.Services.AddSingleton<OrderStore>();
builder.Services.AddMassTransit(x =>
{
    // Cả hai kiểu: ghi lại dòng thời gian của đơn từ mọi event (để xem saga đi qua những bước nào)
    x.AddConsumer<OrderTimelineConsumer>();

    if (mode == SagaMode.Orchestration)
    {
        // Orchestration: một bộ điều phối (state machine) giữ trạng thái đơn và RA LỆNH cho từng bước.
        // Lab dùng kho trong bộ nhớ — restart Orders là mất saga đang chạy (thật: EF Core / Redis / MongoDB)
        x.AddSagaStateMachine<OrderStateMachine, OrderState>().InMemoryRepository();
    }
    x.UseLabRabbitMq(builder.Configuration);
});

var app = builder.Build();

app.MapGet("/", () => $"SagaLab Orders ({mode})");

// Đặt đơn: trả 202 ngay — kết quả đến sau (eventual consistency), hỏi lại bằng GET
app.MapPost("/orders", async (PlaceOrderRequest request, OrderStore store, IPublishEndpoint publish) =>
{
    var orderId = Guid.NewGuid();
    store.Create(orderId);
    await publish.Publish(new OrderSubmitted(orderId, request.Sku, request.Quantity, request.Amount, request.CardNumber));
    return Results.Accepted($"/orders/{orderId}", new { orderId, status = OrderStatus.Pending });
});

app.MapGet("/orders/{id:guid}", (Guid id, OrderStore store) =>
    store.Find(id) is { } order ? Results.Ok(order) : Results.NotFound());

app.Run();

public record PlaceOrderRequest(string Sku, int Quantity, decimal Amount, string CardNumber);
