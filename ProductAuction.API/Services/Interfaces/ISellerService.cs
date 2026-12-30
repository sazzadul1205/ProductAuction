using ProductAuction.API.Common;
using ProductAuction.API.Data;
using ProductAuction.API.Models.Enums;

namespace ProductAuction.API.Services.Interfaces
{
    public interface ISellerService
    {
        Task<ServiceResult> GetDashboardAsync(string userId);
    }
}
