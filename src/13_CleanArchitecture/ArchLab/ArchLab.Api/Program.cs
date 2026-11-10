using ArchLab.Application.Events;
using ArchLab.Domain;
using ArchLab.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

// Composition root: tầng ngoài cùng, nơi duy nhất biết mọi tầng để ghép interface với cài đặt
builder.Services.AddInfrastructure();
builder.Services.AddScoped<ReserveSeatsHandler>();

var app = builder.Build();

// POST /events/{id}/reserve?quantity=2 — Api chỉ lo HTTP: gọi use case, đổi kết quả / lỗi nghiệp vụ thành status code
app.MapPost("/events/{id:guid}/reserve", async (Guid id, int quantity, ReserveSeatsHandler handler) =>
{
    try
    {
        var left = await handler.HandleAsync(id, quantity);
        return left == null ? Results.NotFound() : Results.Ok(new { availableSeats = left });
    }
    catch (DomainException ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});

app.Run();
