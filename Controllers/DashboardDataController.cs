using FinAlys.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FinAlys.Controllers
{
    [Authorize]
    [ApiController]
    [Route("api/dashboard")]
    public sealed class DashboardDataController : ControllerBase
    {
        private readonly IPageDataService _pageData;

        public DashboardDataController(IPageDataService pageData)
        {
            _pageData = pageData;
        }

        [HttpGet("index")]
        public async Task<IActionResult> GetIndex(CancellationToken cancellationToken)
        {
            var json = await _pageData.GetIndexJsonAsync(cancellationToken);
            return Content(json, "application/json");
        }

        [HttpGet("fis")]
        public async Task<IActionResult> GetFis(CancellationToken cancellationToken)
        {
            var json = await _pageData.GetFisAnaliziJsonAsync(cancellationToken);
            return Content(json, "application/json");
        }
    }
}

