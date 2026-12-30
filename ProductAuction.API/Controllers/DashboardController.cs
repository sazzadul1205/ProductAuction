using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProductAuction.API.Services.Interfaces;

namespace ProductAuction.API.Controllers
{
    [Route("api/dashboard")]
    [ApiController]
    [Authorize(Roles = "Admin,Super Admin")]
    public class DashboardController : ControllerBase
    {
        private readonly IDashboardService _dashboardService;

        public DashboardController(IDashboardService dashboardService)
        {
            _dashboardService = dashboardService;
        }

        [HttpGet("admin/analytics")]
        public async Task<IActionResult> AdminAnalytics([FromQuery] string period = "30days")
        {
            var result = await _dashboardService.AdminAnalyticsAsync(period);
            return StatusCode(result.StatusCode, result.Body);
        }
    }
}
