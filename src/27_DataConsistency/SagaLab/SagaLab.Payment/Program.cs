using System.Collections.Concurrent;
using MassTransit;
using SagaLab.Contracts;

var builder = WebApplication.CreateBuilder(args);
var mode = SagaMode.Read(builder.Configuration);

builder.Services.AddSingleton<ChargeStore>();
builder.Services.AddMassTransit(x =>
{
    if (mode == SagaMode.Choreography)
    {
        x.AddConsumer<StockReservedConsumer>();
    }
    else
    {
        x.AddConsumer<ChargePaymentConsumer>();
    }
    x.UseLabRabbitMq(builder.Configuration);
});

var app = builder.Build();
app.MapGet("/", () => $"SagaLab Payment ({mode})");
app.MapGet("/charges", (ChargeStore store) => store.Charges);
app.Run();

// Cổng thanh toán giả: thẻ kết thúc "0000" bị từ chối
public class ChargeStore
{
    public ConcurrentDictionary<Guid, decimal> Charges { get; } = new();

    public bool TryCharge(Guid orderId, decimal amount, string cardNumber, out string reason)
    {
        if (cardNumber.EndsWith("0000"))
        {
            reason = "card_declined";
            return false;
        }
        Charges[orderId] = amount;
        reason = "";
        return true;
    }
}

// ---------------------------------------------------------------- Choreography

public class StockReservedConsumer(ChargeStore store, ILogger<StockReservedConsumer> logger) : IConsumer<StockReserved>
{
    public async Task Consume(ConsumeContext<StockReserved> context)
    {
        var m = context.Message;
        if (store.TryCharge(m.OrderId, m.Amount, m.CardNumber, out var reason))
        {
            logger.LogInformation("Order {OrderId}: charged {Amount}", m.OrderId, m.Amount);
            await context.Publish(new PaymentCompleted(m.OrderId));
        }
        else
        {
            logger.LogWarning("Order {OrderId}: payment failed — {Reason}", m.OrderId, reason);
            // Mang theo Sku / Quantity để Inventory tự trả hàng (bù trừ) mà không phải hỏi ai
            await context.Publish(new PaymentFailed(m.OrderId, m.Sku, m.Quantity, reason));
        }
    }
}

// ---------------------------------------------------------------- Orchestration

public class ChargePaymentConsumer(ChargeStore store, ILogger<ChargePaymentConsumer> logger) : IConsumer<ChargePayment>
{
    public async Task Consume(ConsumeContext<ChargePayment> context)
    {
        var m = context.Message;
        if (store.TryCharge(m.OrderId, m.Amount, m.CardNumber, out var reason))
        {
            logger.LogInformation("Order {OrderId}: charged {Amount} (command)", m.OrderId, m.Amount);
            await context.Publish(new PaymentCompleted(m.OrderId));
        }
        else
        {
            logger.LogWarning("Order {OrderId}: payment failed — {Reason} (command)", m.OrderId, reason);
            await context.Publish(new PaymentFailed(m.OrderId, "", 0, reason));
        }
    }
}
