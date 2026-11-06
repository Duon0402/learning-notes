using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OrmWebApi.Data;

namespace OrmWebApi.Controllers
{
    // Đo thời gian trung bình của từng cách query. Mỗi lần chạy dùng một scope mới (DbContext mới) như một request thật.
    [ApiController]
    [Route("api/[controller]")]
    public class BenchController : ControllerBase
    {
        private readonly IServiceScopeFactory _scopeFactory;

        public BenchController(IServiceScopeFactory scopeFactory)
        {
            _scopeFactory = scopeFactory;
        }

        public record BenchResult(string Scenario, int Rows, double AvgMs, string? Note);

        // GET api/bench?iterations=50
        [HttpGet]
        public async Task<ActionResult<IEnumerable<BenchResult>>> Run(int iterations = 50)
        {
            var firstId = await RunInScope(sp => sp.GetRequiredService<AppDbContext>().Todos.Select(t => t.Id).FirstOrDefaultAsync());

            var scenarios = new (string Name, Func<IServiceProvider, Task<int>> Run)[]
            {
                ("Danh sách todo - EF tracking", async sp => (await sp.GetRequiredService<EfQueries>().GetAllTodosAsync(tracking: true)).Count),
                ("Danh sách todo - EF AsNoTracking", async sp => (await sp.GetRequiredService<EfQueries>().GetAllTodosAsync(tracking: false)).Count),
                ("Danh sách todo - Dapper", async sp => (await sp.GetRequiredService<DapperQueries>().GetAllTodosAsync()).Count),
                ("Todo theo id - EF", async sp => await sp.GetRequiredService<EfQueries>().GetTodoByIdAsync(firstId) is null ? 0 : 1),
                ("Todo theo id - Dapper", async sp => await sp.GetRequiredService<DapperQueries>().GetTodoByIdAsync(firstId) is null ? 0 : 1),
                ("Thống kê category - EF N+1", async sp => (await sp.GetRequiredService<EfQueries>().GetSummaryNPlusOneAsync()).Count),
                ("Thống kê category - EF 1 query", async sp => (await sp.GetRequiredService<EfQueries>().GetSummaryAsync()).Count),
                ("Thống kê category - Dapper", async sp => (await sp.GetRequiredService<DapperQueries>().GetSummaryAsync()).Count),
            };

            var results = new List<BenchResult>();
            foreach (var (name, run) in scenarios)
            {
                try
                {
                    var rows = await RunInScope(run);   // chạy nháp 1 lần: JIT, mở connection pool, EF biên dịch query
                    var sw = Stopwatch.StartNew();
                    for (var i = 0; i < iterations; i++)
                    {
                        await RunInScope(run);
                    }
                    results.Add(new BenchResult(name, rows, Math.Round(sw.Elapsed.TotalMilliseconds / iterations, 3), null));
                }
                catch (NotImplementedException)
                {
                    results.Add(new BenchResult(name, 0, 0, "chưa viết"));
                }
            }
            return results;
        }

        private async Task<T> RunInScope<T>(Func<IServiceProvider, Task<T>> run)
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            return await run(scope.ServiceProvider);
        }
    }
}
