using Microsoft.EntityFrameworkCore;
using OrmWebApi.Models;

namespace OrmWebApi.Data
{
    // Các query viết bằng EF Core — dùng cho CategoriesController và để so sánh với DapperQueries (BenchController)
    public class EfQueries
    {
        private readonly AppDbContext _db;

        public EfQueries(AppDbContext db)
        {
            _db = db;
        }

        public async Task<List<TodoItem>> GetAllTodosAsync(bool tracking)
        {
            var query = tracking ? _db.Todos : _db.Todos.AsNoTracking();
            return await query.OrderBy(t => t.Id).ToListAsync();
        }

        public async Task<TodoItem?> GetTodoByIdAsync(int id)
        {
            return await _db.Todos.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id);
        }

        // Cách viết "ngây thơ": lấy danh sách category, rồi với MỖI category lại query bảng Todos → 1 + N query
        public async Task<List<CategorySummary>> GetSummaryNPlusOneAsync()
        {
            var categories = await _db.Categories.AsNoTracking().OrderBy(c => c.Id).ToListAsync();

            var result = new List<CategorySummary>();
            foreach (var category in categories)
            {
                var todos = await _db.Todos.AsNoTracking().Where(t => t.CategoryId == category.Id).ToListAsync();
                result.Add(new CategorySummary
                {
                    Id = category.Id,
                    Name = category.Name,
                    Total = todos.Count,
                    Done = todos.Count(t => t.IsDone)
                });
            }
            return result;
        }

        public async Task<List<CategorySummary>> GetSummaryAsync()
        {
            // Select ra DTO: EF chỉ lấy đúng các cột / số cần dùng, không có entity nào để track
            var result = await _db.Categories.OrderBy(c => c.Id).Select(c => new CategorySummary
            {
                Id = c.Id,
                Name = c.Name,
                Total = c.Todos.Count,
                Done = c.Todos.Count(t => t.IsDone)
            }).ToListAsync();

            return result;
        }
    }
}
