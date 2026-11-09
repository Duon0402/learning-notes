using System.Diagnostics;

namespace DistributedCacheDemo.Middleware
{
    public class RequestTimingMiddleware
    {
        private readonly RequestDelegate _next;

        public RequestTimingMiddleware(RequestDelegate next)
        {
            _next = next;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            var stopwatch = Stopwatch.StartNew();

            context.Response.OnStarting(() =>
            {
                context.Response.Headers["X-Elapsed-Ms"] = stopwatch.Elapsed.TotalMilliseconds.ToString("F2");
                return Task.CompletedTask;
            });

            await _next(context);
        }
    }
}