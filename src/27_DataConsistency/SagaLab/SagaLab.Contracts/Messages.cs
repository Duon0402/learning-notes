namespace SagaLab.Contracts;

// ---------------------------------------------------------------- EVENT (đã xảy ra) — Publish, ai quan tâm thì nghe

// Orders: khách vừa đặt đơn
public record OrderSubmitted(Guid OrderId, string Sku, int Quantity, decimal Amount, string CardNumber);

// Inventory: giữ hàng được / không được
public record StockReserved(Guid OrderId, string Sku, int Quantity, decimal Amount, string CardNumber);
public record StockReservationFailed(Guid OrderId, string Reason);

// Payment: trừ tiền được / không được
public record PaymentCompleted(Guid OrderId);
public record PaymentFailed(Guid OrderId, string Sku, int Quantity, string Reason);

// Inventory: đã trả hàng về kho (bước BÙ TRỪ)
public record StockReleased(Guid OrderId);

// Kết quả cuối của đơn (orchestration: saga phát; choreography: Orders tự suy ra)
public record OrderConfirmed(Guid OrderId);
public record OrderCancelled(Guid OrderId, string Reason);

// ---------------------------------------------------------------- COMMAND (hãy làm) — Send tới đúng một queue (orchestration)

public record ReserveStock(Guid OrderId, string Sku, int Quantity);
public record ChargePayment(Guid OrderId, decimal Amount, string CardNumber);
public record ReleaseStock(Guid OrderId, string Sku, int Quantity);
