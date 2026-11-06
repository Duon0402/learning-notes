using Dapper;
using Microsoft.Data.Sqlite;
using OrmWebApi.Models;

namespace OrmWebApi.Data
{
    // Cùng các query của EfQueries nhưng tự viết SQL, Dapper chỉ lo map kết quả thành object
    public class DapperQueries
    {
        private readonly string _connectionString;

        public DapperQueries(IConfiguration configuration)
        {
            _connectionString = configuration.GetConnectionString("TodoDb")!;
        }

        // Mỗi lần gọi một connection mới; dùng xong dispose (await using) → trả về connection pool
        private SqliteConnection CreateConnection() => new(_connectionString);

        public async Task<List<TodoItem>> GetAllTodosAsync()
        {
            var sql = "SELECT Id, Title, IsDone, CategoryId FROM Todos ORDER BY Id";
            await using var conn = CreateConnection();
            return (await conn.QueryAsync<TodoItem>(sql)).ToList();
        }

        public async Task<TodoItem?> GetTodoByIdAsync(int id)
        {
            var sql = "SELECT Id, Title, IsDone, CategoryId FROM Todos WHERE Id = @Id";
            await using var conn = CreateConnection();
            return await conn.QuerySingleOrDefaultAsync<TodoItem>(sql, new { Id = id });
        }

        public async Task<List<CategorySummary>> GetSummaryAsync()
        {
            var sql = @"
                SELECT 
                    c.Id,
                    c.Name,
                    COUNT(t.Id) AS Total,
                    SUM(CASE WHEN t.IsDone = 1 THEN 1 ELSE 0 END) AS Done
                FROM Categories c
                LEFT JOIN Todos t ON c.Id = t.CategoryId
                GROUP BY c.Id, c.Name
                ORDER BY c.Id";
            await using var conn = CreateConnection();
            return (await conn.QueryAsync<CategorySummary>(sql)).ToList();
        }
    }
}
