using Core;

namespace Tests
{
    public class OrderServiceTests
    {
        private readonly IOrderService _orderService;

        public OrderServiceTests()
        {
            _orderService = new OrderService();
        }

        [Fact]
        public void CalculateFinalAmount_VipCustomer_ShouldDiscount10Percent()
        {
            // 1. Arrange (Chuẩn bị)
            var order = new Order { Id = 1, TotalAmount = 1000m, IsVipCustomer = true };

            // 2. Act (Hành động)
            var result = _orderService.CalculateFinalAmount(order);

            // 3. Assert (Xác minh kết quả)
            Assert.Equal(900m, result);
        }

        [Fact]
        public void CalculateFinalAmount_NormalCustomer_ShouldNotDiscount()
        {
            // 1. Arrange (Chuẩn bị)
            var order = new Order { Id = 2, TotalAmount = 1000m, IsVipCustomer = false };

            // 2. Act (Hành động)
            var result = _orderService.CalculateFinalAmount(order);

            // 3. Assert (Xác minh kết quả)
            Assert.Equal(1000m, result);
        }

        [Fact]
        public void CalculateFinalAmount_ZeroOrNegativeAmount_ShouldThrowArgumentException()
        {
            // 1. Arrange
            var invalidOrder = new Order { Id = 3, TotalAmount = -50m, IsVipCustomer = false };

            // 2. Act & Assert
            Assert.Throws<ArgumentException>(() => _orderService.CalculateFinalAmount(invalidOrder));
        }
    }
}