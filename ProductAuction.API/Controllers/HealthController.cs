using Microsoft.AspNetCore.Mvc;
using ProductAuction.API.Common;
using ProductAuction.API.Services.Interfaces;

namespace ProductAuction.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class HealthController : ControllerBase
    {
        private readonly IHealthService _healthService;

        public HealthController(IHealthService healthService)
        {
            _healthService = healthService;
        }

        [HttpGet]
        public async Task<IActionResult> GetHealth()
        {
            var result = await _healthService.GetHealthAsync();
            return StatusCode(result.StatusCode, result.Body);
        }
    }
}
