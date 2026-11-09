using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using DistributedCacheDemo.Data;
using DistributedCacheDemo.Models;
using DistributedCacheDemo.Services;
using Microsoft.Extensions.Caching.Distributed;

namespace DistributedCacheDemo.Controllers
{
    // Chỉ dùng khi học: xóa sạch dữ liệu rồi sinh dữ liệu mẫu để đo hiệu năng
    [ApiController]
    [Route("api/[controller]")]
    public class DevController : ControllerBase
    {
        private readonly AppDbContext _db;
        private readonly IDistributedCache _cache;

        public DevController(AppDbContext db, IDistributedCache cache)
        {
            _db = db;
            _cache = cache;
        }

        // POST api/dev/seed?categories=50&todosPerCategory=40
        [HttpPost("seed")]
        public async Task<IActionResult> Seed(int categories = 50, int todosPerCategory = 40)
        {
            await _db.Todos.ExecuteDeleteAsync();
            await _db.Categories.ExecuteDeleteAsync();

            for (var i = 1; i <= categories; i++)
            {
                _db.Categories.Add(new Category
                {
                    Name = $"Category {i}",
                    Todos = Enumerable.Range(1, todosPerCategory)
                        .Select(j => new TodoItem { Title = $"Todo {i}-{j}", IsDone = j % 3 == 0 })
                        .ToList()
                });
            }
            await _db.SaveChangesAsync();
            // Seed cũng ghi vào Categories / Todos → phải xóa cache summary như mọi chỗ ghi khác.
            // Quên thì summary trong cache còn Id category cũ (Id không quay lại 1 sau khi xóa) → POST todo theo Id đó lỗi khóa ngoại
            await _cache.RemoveAsync(CacheKeys.CategorySummary);

            return Ok(new { categories, todos = categories * todosPerCategory });
        }
    }
}
