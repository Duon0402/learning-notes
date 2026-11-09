using Microsoft.AspNetCore.Mvc;
using DistributedCacheDemo.Models;
using DistributedCacheDemo.Services;

namespace DistributedCacheDemo.Controllers
{
    // Chỉ lo HTTP: nhận request, gọi service, đổi kết quả sang status code
    [ApiController]
    [Route("api/[controller]")]
    public class TodosController : ControllerBase
    {
        private readonly ITodoService _todoService;

        public TodosController(ITodoService todoService)
        {
            _todoService = todoService;
        }

        [HttpGet]
        public async Task<ActionResult<IEnumerable<TodoItem>>> GetAll()
        {
            return await _todoService.GetAllAsync();
        }

        [HttpGet("{id:int}")]
        public async Task<ActionResult<TodoItem>> GetById(int id)
        {
            var todo = await _todoService.GetByIdAsync(id);
            if (todo == null)
            {
                return NotFound();
            }
            return todo;
        }

        [HttpPost]
        public async Task<ActionResult<TodoItem>> Add(TodoItem todo)
        {
            var created = await _todoService.CreateAsync(todo);
            return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
        }

        [HttpPut("{id:int}")]
        public async Task<IActionResult> Update(int id, TodoItem todo)
        {
            if (!await _todoService.UpdateAsync(id, todo))
            {
                return NotFound();
            }
            return NoContent();
        }

        [HttpDelete("{id:int}")]
        public async Task<IActionResult> Delete(int id)
        {
            if (!await _todoService.DeleteAsync(id))
            {
                return NotFound();
            }
            return NoContent();
        }
    }
}
