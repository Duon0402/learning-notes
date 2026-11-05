using AspNetCoreBasics.Filters;
using AspNetCoreBasics.Models;
using AspNetCoreBasics.Services;
using Microsoft.AspNetCore.Mvc;

namespace AspNetCoreBasics.Controllers
{
    [ApiController]                      // bật các hành vi dành cho API (bảng dưới)
    [Route("api/[controller]")]
    [LogActionArguments]
    public class TodosController : ControllerBase
    {
        private readonly TodoStore _store;

        // DI truyền vào TodoStore Singleton đã đăng ký trong Program.cs → mọi request dùng chung một store
        public TodosController(TodoStore store)
        {
            _store = store;
        }

        [HttpGet]
        public ActionResult<IEnumerable<TodoItem>> GetAll()
        {
            return Ok(_store.GetAll());
        }

        [HttpGet("{id:int}")]
        public ActionResult<TodoItem> GetById(int id)
        {
            var todo = _store.GetById(id);
            if (todo == null)
            {
                return NotFound();
            }
            return todo;
        }

        [HttpPost]
        public ActionResult<TodoItem> Add(TodoItem todo)
        {
            var created = _store.Add(todo);
            return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
        }

        [HttpPut("{id:int}")]
        public IActionResult Update(int id, TodoItem todo)
        {
            if (!_store.Update(id, todo))
            {
                return NotFound();
            }
            return NoContent();
        }

        [HttpDelete("{id:int}")]
        public IActionResult Delete(int id)
        {
            if (!_store.Delete(id))
            {
                return NotFound();
            }
            return NoContent();
        }
    }
}
