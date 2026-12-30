using ProductAuction.API.Common;

namespace ProductAuction.API.Services.Interfaces
{
    public interface IHealthService
    {
        Task<ServiceResult> GetHealthAsync();
    }
}
