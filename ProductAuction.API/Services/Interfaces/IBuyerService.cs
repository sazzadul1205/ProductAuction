using ProductAuction.API.Common;
using ProductAuction.API.DTOs.Common;

namespace ProductAuction.API.Services.Interfaces
{
    public interface IBuyerService
    {
        Task<ServiceResult> GetDashboardAsync(string userId);
        Task<ServiceResult> GetMyBidsAsync(string buyerId, PaginationQueryDto query);
        Task<ServiceResult> GetWonAuctionsAsync(string buyerId, PaginationQueryDto query);
    }
}
