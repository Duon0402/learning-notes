// Buổi 38: API versioning bằng Asp.Versioning.Http — ba cách đọc version (URL, query, header)
using Asp.Versioning;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddProblemDetails();

builder.Services.AddApiVersioning(options =>
{
    options.DefaultApiVersion = new ApiVersion(1, 0);
    // Analyzer AV0016: chỉ nên bật cho API CŨ chưa từng có version; ở đây bật để thử "không gửi version"
#pragma warning disable AV0016
    options.AssumeDefaultVersionWhenUnspecified = true;   // không gửi version → coi là 1.0
#pragma warning restore AV0016
    options.ReportApiVersions = true;                     // header api-supported-versions / api-deprecated-versions
    options.ApiVersionReader = ApiVersionReader.Combine(
        new UrlSegmentApiVersionReader(),                 // /api/v2/events/7
        new QueryStringApiVersionReader("api-version"),   // ?api-version=2.0
        new HeaderApiVersionReader("X-Api-Version"));     // X-Api-Version: 2.0
});

var app = builder.Build();

var events = app.NewVersionedApi("Events");

// Cách 1 — version trong URL: mỗi version một group, response khác hình dạng (breaking change)
var v1 = events.MapGroup("/api/v{version:apiVersion}/events").HasApiVersion(1.0).HasDeprecatedApiVersion(1.0);
v1.MapGet("/{id:int}", (int id) => new { id, title = "Concert", startsAt = "2027-01-15T12:00:00Z" });

var v2 = events.MapGroup("/api/v{version:apiVersion}/events").HasApiVersion(2.0);
v2.MapGet("/{id:int}", (int id) => new
{
    id,
    title = "Concert",
    schedule = new { startsAt = "2027-01-15T12:00:00Z", endsAt = "2027-01-15T15:00:00Z" }
});

// Cách 2, 3 — URL giữ nguyên, version đọc từ query string hoặc header
var unversionedUrl = events.MapGroup("/api/events").HasApiVersion(1.0).HasApiVersion(2.0);
unversionedUrl.MapGet("/{id:int}", (int id, HttpContext http) => new
{
    id,
    version = http.Features.Get<IApiVersioningFeature>()?.RequestedApiVersion?.ToString()
});

app.Run();
