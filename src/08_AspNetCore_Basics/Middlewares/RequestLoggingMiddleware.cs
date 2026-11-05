using System.Diagnostics;

namespace AspNetCoreBasics.Middlewares
{
    public class RequestLoggingMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly ILogger<RequestLoggingMiddleware> _logger;

        public RequestLoggingMiddleware(RequestDelegate next, ILogger<RequestLoggingMiddleware> logger)
        {
            _next = next;
            _logger = logger;
        }

        public async Task InvokeAsync(HttpContext context /*, service Scoped nhận ở đây */)
        {
            var sw = Stopwatch.StartNew();

            try
            {
                await _next(context);

                _logger.LogInformation("HTTP {Method} {Path} -> {StatusCode} in {ElapsedMs} ms",
                    context.Request.Method, context.Request.Path, context.Response.StatusCode, sw.ElapsedMilliseconds);
            }
            catch (Exception ex)
            {
                // Exception chưa ai bắt: StatusCode lúc này vẫn là 200, tầng ngoài mới đổi thành 500
                _logger.LogError(ex, "HTTP {Method} {Path} -> 500 in {ElapsedMs} ms",
                    context.Request.Method, context.Request.Path, sw.ElapsedMilliseconds);
                throw;
            }
        }
    }

    public static class RequestLoggingMiddlewareExtensions
    {
        public static IApplicationBuilder UseRequestLogging(this IApplicationBuilder builder)
        {
            return builder.UseMiddleware<RequestLoggingMiddleware>();
        }
    }
}
