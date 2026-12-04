namespace SagaLab.Contracts;

// Cả ba service đọc Saga:Mode → đăng ký consumer của đúng một kiểu (chạy cùng lúc hai kiểu thì một message bị xử lý hai lần)
public static class SagaMode
{
    public const string Choreography = "Choreography";
    public const string Orchestration = "Orchestration";

    public static string Read(Microsoft.Extensions.Configuration.IConfiguration configuration) =>
        configuration["Saga:Mode"] ?? Choreography;
}
