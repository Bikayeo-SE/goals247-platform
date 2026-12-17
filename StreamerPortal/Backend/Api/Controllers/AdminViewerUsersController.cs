using System.Threading.Tasks;
using Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers
{
    [ApiController]
    [Route("api/admin/viewers")]
    [Authorize(Roles = "Admin")]
    public sealed class AdminViewerUsersController : ControllerBase
    {
        private readonly Goals247ViewerUserStore _store;

        public AdminViewerUsersController(Goals247ViewerUserStore store)
        {
            _store = store;
        }

        [HttpGet]
        public async Task<IActionResult> Search([FromQuery] string? q = null, [FromQuery] bool? active = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 50)
        {
            var (items, total) = await _store.SearchAsync(q, active, page, pageSize);
            return Ok(new { items, total, page = page < 1 ? 1 : page, pageSize = pageSize });
        }

        [HttpPut("{id}/active")]
        public async Task<IActionResult> SetActive(string id, [FromBody] SetActiveRequest request)
        {
            var updated = await _store.SetActiveAsync(id, request.IsActive);
            return updated == null ? NotFound(new { message = "not_found" }) : Ok(updated);
        }

        public sealed class SetActiveRequest
        {
            public bool IsActive { get; set; }
        }
    }
}

