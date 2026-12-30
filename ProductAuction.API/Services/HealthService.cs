using ProductAuction.API.Services.Interfaces;
using Microsoft.EntityFrameworkCore;
using ProductAuction.API.Common;
using ProductAuction.API.Data;

namespace ProductAuction.API.Services
{
    public class HealthService : IHealthService
    {
        private readonly AppDbContext _context;
        private readonly ILogger<HealthService> _logger;

        public HealthService(AppDbContext context, ILogger<HealthService> logger)
        {
            _context = context;
            _logger = logger;
        }

        public async Task<ServiceResult> GetHealthAsync()
        {
            bool dbOk;
            try
            {
                dbOk = await _context.Database.CanConnectAsync();
            }
            catch (Exception ex)
            {
                dbOk = false;
                _logger.LogWarning(ex, "Health check database probe failed.");
            }

            var healthy = dbOk;

            return ServiceResult.Ok(new
            {
                status = 200,
                message = healthy ? "OK" : "Degraded",
                data = new
                {
                    healthy,
                    database = dbOk ? "up" : "down",
                    serverTime = DateTime.UtcNow
                }
            });
        }
    }
}



