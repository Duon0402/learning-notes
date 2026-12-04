using MassTransit;
using SagaLab.Contracts;

namespace SagaLab.Orders;

// Trạng thái của MỘT đơn trong saga — MassTransit lưu / nạp theo CorrelationId (= OrderId)
public class OrderState : SagaStateMachineInstance
{
    public Guid CorrelationId { get; set; }
    public string CurrentState { get; set; } = null!;
    public string Sku { get; set; } = "";
    public int Quantity { get; set; }
    public decimal Amount { get; set; }
    public string CardNumber { get; set; } = "";
    public string? FailureReason { get; set; }
}

// Orchestration: bộ điều phối biết TOÀN BỘ luồng — nhận event, quyết bước tiếp, gửi LỆNH (Send) cho đúng service
//   Initial ──OrderSubmitted──► Reserving ──StockReserved──► Charging ──PaymentCompleted──► (xong: OrderConfirmed)
//                                   │                            │
//                     StockReservationFailed                PaymentFailed
//                                   ▼                            ▼
//                        (xong: OrderCancelled)       Releasing ──StockReleased──► (xong: OrderCancelled)   ← bù trừ
public class OrderStateMachine : MassTransitStateMachine<OrderState>
{
    public State Reserving { get; private set; } = null!;
    public State Charging { get; private set; } = null!;
    public State Releasing { get; private set; } = null!;

    public Event<OrderSubmitted> Submitted { get; private set; } = null!;
    public Event<StockReserved> StockReservedEvent { get; private set; } = null!;
    public Event<StockReservationFailed> StockReservationFailedEvent { get; private set; } = null!;
    public Event<PaymentCompleted> PaymentCompletedEvent { get; private set; } = null!;
    public Event<PaymentFailed> PaymentFailedEvent { get; private set; } = null!;
    public Event<StockReleased> StockReleasedEvent { get; private set; } = null!;

    public OrderStateMachine()
    {
        InstanceState(x => x.CurrentState);

        // Mọi event tìm đúng saga theo OrderId
        Event(() => Submitted, x => x.CorrelateById(m => m.Message.OrderId));
        Event(() => StockReservedEvent, x => x.CorrelateById(m => m.Message.OrderId));
        Event(() => StockReservationFailedEvent, x => x.CorrelateById(m => m.Message.OrderId));
        Event(() => PaymentCompletedEvent, x => x.CorrelateById(m => m.Message.OrderId));
        Event(() => PaymentFailedEvent, x => x.CorrelateById(m => m.Message.OrderId));
        Event(() => StockReleasedEvent, x => x.CorrelateById(m => m.Message.OrderId));

        // Đơn mới: lưu dữ liệu cần cho các bước sau vào saga (lệnh sau không phải mang theo), ra lệnh giữ hàng
        Initially(
            When(Submitted)
                .Then(context =>
                {
                    context.Saga.Sku = context.Message.Sku;
                    context.Saga.Quantity = context.Message.Quantity;
                    context.Saga.Amount = context.Message.Amount;
                    context.Saga.CardNumber = context.Message.CardNumber;
                })
                .Send(BusSetup.ReserveStockQueue, context => new ReserveStock(context.Saga.CorrelationId, context.Saga.Sku, context.Saga.Quantity))
                .TransitionTo(Reserving));

        During(Reserving,
            When(StockReservedEvent)
                .Send(BusSetup.ChargePaymentQueue, context => new ChargePayment(context.Saga.CorrelationId, context.Saga.Amount, context.Saga.CardNumber))
                .TransitionTo(Charging),
            // Chưa trừ tiền → không có gì để bù, hủy luôn
            When(StockReservationFailedEvent)
                .Publish(context => new OrderCancelled(context.Saga.CorrelationId, context.Message.Reason))
                .Finalize());

        During(Charging,
            When(PaymentCompletedEvent)
                .Publish(context => new OrderConfirmed(context.Saga.CorrelationId))
                .Finalize(),
            // Bù trừ: đã giữ hàng mà thanh toán hỏng → ra lệnh trả hàng, chờ xác nhận rồi mới hủy đơn
            When(PaymentFailedEvent)
                .Then(context => context.Saga.FailureReason = context.Message.Reason)
                .Send(BusSetup.ReleaseStockQueue, context => new ReleaseStock(context.Saga.CorrelationId, context.Saga.Sku, context.Saga.Quantity))
                .TransitionTo(Releasing));

        During(Releasing,
            When(StockReleasedEvent)
                .Publish(context => new OrderCancelled(context.Saga.CorrelationId, context.Saga.FailureReason ?? "payment_failed"))
                .Finalize());

        // Xong (Final) → xóa saga khỏi kho
        SetCompletedWhenFinalized();
    }
}
