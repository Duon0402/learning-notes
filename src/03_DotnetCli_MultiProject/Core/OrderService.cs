namespace Core
{
    public class Order
    {
        public int Id { get; set; }
        public decimal TotalAmount { get; set; }
        public bool IsVipCustomer { get; set; }
    }

    public interface IOrderService
    {
        decimal CalculateFinalAmount(Order order);
    }

    public class OrderService : IOrderService
    {
        public decimal CalculateFinalAmount(Order order)
        {
            if (order.TotalAmount <= 0)
            {
                throw new ArgumentException("Tổng giá trị đơn hàng phải lớn hơn 0.");
            }

            // Khách VIP được giảm giá 10%
            if (order.IsVipCustomer)
            {
                return order.TotalAmount * 0.9m;
            }

            return order.TotalAmount;
        }
    }
}
