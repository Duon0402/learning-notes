using MassTransit;
using SagaLab.Contracts;
using System.Collections.Concurrent;

var builder = WebApplication.CreateBuilder(args);
var mode = SagaMode.Read(builder.Configuration);

builder.Services.AddSingleton<StockStore>();
builder.Services.AddMassTransit(x =>
{
    if (mode == SagaMode.Choreography)
    {
        // Choreography: tự NGHE event và tự quyết bước tiếp theo
        x.AddConsumer<OrderSubmittedConsumer>();
        x.AddConsumer<PaymentFailedConsumer>();
    }
    else
    {
        // Orchestration: chỉ làm theo LỆNH của saga
        x.AddConsumer<ReserveStockConsumer>();
        x.AddConsumer<ReleaseStockConsumer>();
    }
    x.UseLabRabbitMq(builder.Configuration);
});

var app = builder.Build();
app.MapGet("/", () => $"SagaLab Inventory ({mode})");
app.MapGet("/stock", (StockStore store) => store.Snapshot());
app.Run();

// Kho trong bộ nhớ: VIP còn 5, STANDARD còn 100
public class StockStore
{
    private readonly ConcurrentDictionary<string, int> _available = new() { ["VIP"] = 5, ["STANDARD"] = 100 };
    private readonly ConcurrentDictionary<Guid, (string Sku, int Quantity)> _reserved = new();
    private readonly Lock _lock = new();

    public bool TryReserve(Guid orderId, string sku, int quantity, out string reason)
    {
        lock (_lock)
        {
            if (!_available.TryGetValue(sku, out var left) || left < quantity)
            {
                reason = $"out_of_stock ({sku}: còn {left}, cần {quantity})";
                return false;
            }
            _available[sku] = left - quantity;
            _reserved[orderId] = (sku, quantity);
            reason = "";
            return true;
        }
    }

    // Idempotent: trả hàng của đơn đã trả rồi (hoặc chưa từng giữ) thì không cộng lần hai
    public bool Release(Guid orderId)
    {
        lock (_lock)
        {
            if (!_reserved.TryRemove(orderId, out var item)) return false;
            _available[item.Sku] += item.Quantity;
            return true;
        }
    }

    public object Snapshot() => new { available = _available, reserved = _reserved.Count };
}

// ---------------------------------------------------------------- Choreography

public class OrderSubmittedConsumer(StockStore store, ILogger<OrderSubmittedConsumer> logger) : IConsumer<OrderSubmitted>
{
    public async Task Consume(ConsumeContext<OrderSubmitted> context)
    {
        var m = context.Message;
        if (store.TryReserve(m.OrderId, m.Sku, m.Quantity, out var reason))
        {
            logger.LogInformation("Order {OrderId}: reserved {Quantity} {Sku}", m.OrderId, m.Quantity, m.Sku);
            // Mang theo dữ liệu Payment cần (event-carried state) — Payment không phải hỏi lại Orders
            await context.Publish(new StockReserved(m.OrderId, m.Sku, m.Quantity, m.Amount, m.CardNumber));
        }
        else
        {
            logger.LogWarning("Order {OrderId}: cannot reserve — {Reason}", m.OrderId, reason);
            await context.Publish(new StockReservationFailed(m.OrderId, reason));
        }
    }
}

// Bước BÙ TRỪ (compensating transaction): thanh toán hỏng → trả hàng về kho
public class PaymentFailedConsumer(StockStore store, ILogger<PaymentFailedConsumer> logger) : IConsumer<PaymentFailed>
{
    public async Task Consume(ConsumeContext<PaymentFailed> context)
    {
        // Release idempotent: PaymentFailed giao lại (at-least-once) thì không cộng hàng lần hai
        var orderId = context.Message.OrderId;
        var released = store.Release(orderId);
        logger.LogInformation("Order {OrderId}: compensation — stock released {Released}", orderId, released);
        await context.Publish(new StockReleased(orderId));
    }
}

// ---------------------------------------------------------------- Orchestration

public class ReserveStockConsumer(StockStore store, ILogger<ReserveStockConsumer> logger) : IConsumer<ReserveStock>
{
    public async Task Consume(ConsumeContext<ReserveStock> context)
    {
        var m = context.Message;
        if (store.TryReserve(m.OrderId, m.Sku, m.Quantity, out var reason))
        {
            logger.LogInformation("Order {OrderId}: reserved {Quantity} {Sku} (command)", m.OrderId, m.Quantity, m.Sku);
            // Saga đã giữ số tiền / thẻ → event không cần mang theo
            await context.Publish(new StockReserved(m.OrderId, m.Sku, m.Quantity, 0, ""));
        }
        else
        {
            logger.LogWarning("Order {OrderId}: cannot reserve — {Reason} (command)", m.OrderId, reason);
            await context.Publish(new StockReservationFailed(m.OrderId, reason));
        }
    }
}

public class ReleaseStockConsumer(StockStore store, ILogger<ReleaseStockConsumer> logger) : IConsumer<ReleaseStock>
{
    public async Task Consume(ConsumeContext<ReleaseStock> context)
    {
        var released = store.Release(context.Message.OrderId);
        logger.LogInformation("Order {OrderId}: compensation — stock released {Released} (command)", context.Message.OrderId, released);
        await context.Publish(new StockReleased(context.Message.OrderId));
    }
}
