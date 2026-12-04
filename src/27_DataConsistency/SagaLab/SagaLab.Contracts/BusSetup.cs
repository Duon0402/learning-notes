using MassTransit;
using Microsoft.Extensions.Configuration;

namespace SagaLab.Contracts;

// Cấu hình RabbitMQ chung của 3 service
public static class BusSetup
{
    // Mọi queue có tiền tố "saga-lab-" → không đụng queue của TicketHub khi dùng chung RabbitMQ
    // (ReserveStockConsumer → "saga-lab-reserve-stock")
    public const string Prefix = "saga-lab";

    public static readonly Uri ReserveStockQueue = new($"queue:{Prefix}-reserve-stock");
    public static readonly Uri ChargePaymentQueue = new($"queue:{Prefix}-charge-payment");
    public static readonly Uri ReleaseStockQueue = new($"queue:{Prefix}-release-stock");

    public static void UseLabRabbitMq(this IBusRegistrationConfigurator x, IConfiguration configuration)
    {
        x.SetEndpointNameFormatter(new KebabCaseEndpointNameFormatter(Prefix, false));
        x.UsingRabbitMq((context, cfg) =>
        {
            cfg.Host(new Uri(configuration.GetConnectionString("RabbitMq") ?? "amqp://guest:guest@localhost:5672"));
            cfg.ConfigureEndpoints(context);
        });
    }
}
