using Microsoft.AspNetCore.Mvc;
using DistributedCacheDemo.Models;
using DistributedCacheDemo.Services;
using System.Collections.Generic;

namespace DistributedCacheDemo.Controllers
{
    // Chỉ lo HTTP: nghiệp vụ (kể cả quy tắc "còn todo thì không xóa") nằm trong CategoryService
    [ApiController]
    [Route("api/[controller]")]
    public class CategoriesController : ControllerBase
    {
        private readonly ICategoryService _categoryService;

        public CategoriesController(ICategoryService categoryService)
        {
            _categoryService = categoryService;
        }

        [HttpGet]
        public async Task<ActionResult<IReadOnlyList<Category>>> GetAll()
        {
            var result = await _categoryService.GetAllAsync();
            return Ok(result);
        }

        // GET api/categories/summary — mỗi category có bao nhiêu todo, bao nhiêu đã xong
        [HttpGet("summary")]
        public async Task<ActionResult<IReadOnlyList<CategorySummary>>> GetSummary()
        {
            var result = await _categoryService.GetSummaryAsync();
            return Ok(result);
        }

        [HttpPost]
        public async Task<ActionResult<Category>> Add(Category category)
        {
            var created = await _categoryService.CreateAsync(category);
            return Created($"/api/categories/{created.Id}", created);
        }

        [HttpDelete("{id:int}")]
        public async Task<IActionResult> Delete(int id)
        {
            // Đổi kết quả nghiệp vụ sang HTTP
            var result = await _categoryService.DeleteAsync(id);
            return result switch
            {
                DeleteCategoryResult.NotFound => NotFound(),
                DeleteCategoryResult.HasTodos => Conflict(new { message = "Category vẫn còn todo, xóa hoặc chuyển todo trước." }),
                _ => NoContent()
            };
        }
    }
}
