using Microsoft.AspNetCore.Mvc;
using OrmWebApi.Data;
using OrmWebApi.Models;

namespace OrmWebApi.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class CategoriesController : ControllerBase
    {
        private readonly EfQueries _queries;

        public CategoriesController(EfQueries queries)
        {
            _queries = queries;
        }

        // GET api/categories/summary — endpoint đang bị N+1 (xem log SQL ở console)
        [HttpGet("summary")]
        public async Task<ActionResult<IEnumerable<CategorySummary>>> GetSummary()
        {
            return await _queries.GetSummaryAsync();
        }
    }
}
