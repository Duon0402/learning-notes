using System.Diagnostics;

namespace CachingApi.Middleware
{
    // Đo thời gian xử lý mỗi request (tính từ middleware này tới khi bắt đầu gửi response)
    // và trả về header X-Elapsed-Ms → so sánh trước / sau khi cache bằng Postman hoặc file .http.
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

            // Header phải gắn trước khi response bắt đầu gửi → dùng OnStarting
            context.Response.OnStarting(() =>
            {
                context.Response.Headers["X-Elapsed-Ms"] = stopwatch.Elapsed.TotalMilliseconds.ToString("F2");
                return Task.CompletedTask;
            });

            await _next(context);
        }
    }
}
