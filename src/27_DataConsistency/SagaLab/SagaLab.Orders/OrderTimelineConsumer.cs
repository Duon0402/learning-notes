using MassTransit;
using SagaLab.Contracts;

namespace SagaLab.Orders;

// Nghe MỌI event của luồng đặt đơn → ghi dòng thời gian.
// Choreography: không ai điều phối → Orders tự suy ra trạng thái cuối từ event của service khác.
// Orchestration: trạng thái cuối do saga quyết (OrderConfirmed / OrderCancelled); ở đây chỉ ghi lại.
public class OrderTimelineConsumer(OrderStore store, IConfiguration configuration) :
    IConsumer<StockReserved>,
    IConsumer<StockReservationFailed>,
    IConsumer<PaymentCompleted>,
    IConsumer<PaymentFailed>,
    IConsumer<StockReleased>,
    IConsumer<OrderConfirmed>,
    IConsumer<OrderCancelled>
{
    private bool Choreography => SagaMode.Read(configuration) == SagaMode.Choreography;

    public Task Consume(ConsumeContext<StockReserved> context)
    {
        store.Record(context.Message.OrderId, "StockReserved");
        return Task.CompletedTask;
    }

    public Task Consume(ConsumeContext<StockReservationFailed> context)
    {
        var m = context.Message;
        store.Record(m.OrderId, "StockReservationFailed", Choreography ? OrderStatus.Cancelled : null, Choreography ? m.Reason : null);
        return Task.CompletedTask;
    }

    public Task Consume(ConsumeContext<PaymentCompleted> context)
    {
        store.Record(context.Message.OrderId, "PaymentCompleted", Choreography ? OrderStatus.Confirmed : null);
        return Task.CompletedTask;
    }

    public Task Consume(ConsumeContext<PaymentFailed> context)
    {
        var m = context.Message;
        store.Record(m.OrderId, "PaymentFailed", Choreography ? OrderStatus.Cancelled : null, Choreography ? m.Reason : null);
        return Task.CompletedTask;
    }

    public Task Consume(ConsumeContext<StockReleased> context)
    {
        store.Record(context.Message.OrderId, "StockReleased");
        return Task.CompletedTask;
    }

    public Task Consume(ConsumeContext<OrderConfirmed> context)
    {
        store.Record(context.Message.OrderId, "OrderConfirmed (saga)", OrderStatus.Confirmed);
        return Task.CompletedTask;
    }

    public Task Consume(ConsumeContext<OrderCancelled> context)
    {
        store.Record(context.Message.OrderId, "OrderCancelled (saga)", OrderStatus.Cancelled, context.Message.Reason);
        return Task.CompletedTask;
    }
}
