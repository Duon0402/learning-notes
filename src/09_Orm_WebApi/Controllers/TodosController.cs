using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OrmWebApi.Data;
using OrmWebApi.Models;

namespace OrmWebApi.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class TodosController : ControllerBase
    {
        private readonly AppDbContext _db;

        // AppDbContext là Scoped: mỗi request một instance, hết request thì DI dispose
        public TodosController(AppDbContext db)
        {
            _db = db;
        }

        [HttpGet]
        public async Task<ActionResult<IEnumerable<TodoItem>>> GetAll()
        {
            var todos = await _db.Todos.AsNoTracking().OrderBy(t => t.Id).ToListAsync();
            return todos;
        }

        [HttpGet("{id:int}")]
        public async Task<ActionResult<TodoItem>> GetById(int id)
        {
            var todo = await _db.Todos.FirstOrDefaultAsync(x => x.Id == id);

            if (todo == null)
            {
                return NotFound();
            }

            return todo;
        }

        [HttpPost]
        public async Task<ActionResult<TodoItem>> Add(TodoItem todo)
        {
            // Client gửi kèm "id" thì EF INSERT đúng Id đó (trùng → 500) → luôn để database tự sinh
            todo.Id = 0;
            _db.Todos.Add(todo);
            await _db.SaveChangesAsync();   // xong lệnh này todo.Id đã có giá trị (INSERT ... RETURNING "Id")
            return CreatedAtAction(nameof(GetById), new { id = todo.Id }, todo);
        }

        [HttpPut("{id:int}")]
        public async Task<IActionResult> Update(int id, TodoItem todo)
        {
            var existing = await _db.Todos.FirstOrDefaultAsync(x => x.Id == id);
            if (existing == null)
            {
                return NotFound();
            }

            existing.Title = todo.Title;
            existing.IsDone = todo.IsDone;
            await _db.SaveChangesAsync();
            return NoContent();
        }

        [HttpDelete("{id:int}")]
        public async Task<IActionResult> Delete(int id)
        {
            // Một lệnh DELETE chạy ngay, trả số dòng bị xóa — không cần nạp entity trước
            var deleted = await _db.Todos.Where(x => x.Id == id).ExecuteDeleteAsync();
            if (deleted == 0)
            {
                return NotFound();
            }
            return NoContent();
        }
    }
}
