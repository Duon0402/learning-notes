using DependencyInjectionLab.Services;

namespace DependencyInjectionLab.Workers
{
    // BackgroundService được host tạo một lần (Singleton) và chạy suốt đời app
    public class ReportWorker : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<ReportWorker> _logger;

        public ReportWorker(ILogger<ReportWorker> logger, IServiceScopeFactory scopeFactory)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                // Mỗi vòng một scope (như một request riêng); dispose ngay khi xong việc, không giữ qua lúc chờ
                await using (var scope = _scopeFactory.CreateAsyncScope())
                {
                    var operation = scope.ServiceProvider.GetRequiredService<IScopedOperation>();
                    _logger.LogInformation("ReportWorker tick {OperationId}", operation.OperationId);
                }

                await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
            }
        }
    }
}
