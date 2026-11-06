namespace DependencyInjectionLab.Services
{
    // Service sống cả đời app (Singleton) nhưng mỗi lần làm việc cần một service Scoped
    public class StatsCache
    {
        // Giữ factory (Singleton) chứ không giữ service Scoped
        private readonly IServiceScopeFactory _scopeFactory;

        public StatsCache(IServiceScopeFactory scopeFactory)
        {
            _scopeFactory = scopeFactory;
        }

        public Guid GetOperationId()
        {
            // Mỗi lần gọi một scope mới (như một request riêng); hết khối using → scope dispose
            using var scope = _scopeFactory.CreateScope();
            var operation = scope.ServiceProvider.GetRequiredService<IScopedOperation>();
            return operation.OperationId;
        }
    }
}
