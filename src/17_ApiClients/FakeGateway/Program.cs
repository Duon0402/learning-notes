// Buổi 41: cổng thanh toán GIẢ để thử resilience — trục trặc theo ý mình qua POST /chaos/{mode}
// Mode: ok · fail (luôn 500) · flaky (2 lần đầu mỗi key 503, lần 3 ok) · slow (chậm 15 giây) · throttle (lần đầu mỗi key 429 + Retry-After: 3)
// · decline (402 — thẻ bị từ chối: thất bại RÕ RÀNG, không trừ tiền; thêm ở buổi 110 của TicketHub)
using System.Collections.Concurrent;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

var mode = "ok";
var calls = 0;
var charges = new ConcurrentDictionary<string, ChargeResponse>();      // key → lần trừ tiền duy nhất
var attemptsByKey = new ConcurrentDictionary<string, int>();

app.MapPost("/chaos/{newMode}", (string newMode) =>
{
    mode = newMode;
    calls = 0;
    attemptsByKey.Clear();
    return Results.Ok(new { mode });
});

// Đã nhận bao nhiêu request, đã trừ tiền bao nhiêu lần
app.MapGet("/stats", () => new { mode, calls, charges = charges.Count });

app.MapPost("/charges", async (HttpRequest request, ChargeRequest body, ILogger<Program> logger) =>
{
    Interlocked.Increment(ref calls);
    var key = request.Headers["Idempotency-Key"].ToString();
    if (string.IsNullOrWhiteSpace(key))
    {
        return Results.Problem(statusCode: 400, title: "Idempotency-Key header is required");
    }

    var attempt = attemptsByKey.AddOrUpdate(key, 1, (_, n) => n + 1);
    logger.LogInformation("Charge {Key} attempt {Attempt} (mode {Mode})", key, attempt, mode);

    switch (mode)
    {
        case "fail":
            return Results.StatusCode(500);
        case "decline":
            return Results.Json(new { error = "card_declined" }, statusCode: 402);
        case "flaky" when attempt <= 2:
            return Results.StatusCode(503);
        case "slow":
            await Task.Delay(TimeSpan.FromSeconds(15));   // client bỏ cuộc trước — nhưng cổng VẪN trừ tiền
            break;
        case "throttle" when attempt <= 1:
            request.HttpContext.Response.Headers.RetryAfter = "3";
            return Results.StatusCode(429);
    }

    // Cùng key → trả lại đúng lần trừ tiền cũ, không trừ lần hai
    var charge = charges.GetOrAdd(key, _ => new ChargeResponse(Guid.NewGuid(), body.Amount, body.Reference, "succeeded"));
    return Results.Ok(charge);
});

app.Run();

record ChargeRequest(decimal Amount, string Reference);

record ChargeResponse(Guid ChargeId, decimal Amount, string Reference, string Status);
