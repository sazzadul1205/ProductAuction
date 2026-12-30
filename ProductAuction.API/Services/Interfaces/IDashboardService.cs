using ProductAuction.API.Common;

namespace ProductAuction.API.Services.Interfaces
{
    public interface IDashboardService
    {
        Task<ServiceResult> AdminAnalyticsAsync(string period);
    }
}
