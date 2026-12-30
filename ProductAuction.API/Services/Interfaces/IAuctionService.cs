using ProductAuction.API.Common;
using ProductAuction.API.DTOs.Auction;
using ProductAuction.API.DTOs.Common;
using ProductAuction.API.DTOs.Product;

namespace ProductAuction.API.Services.Interfaces
{
    public interface IAuctionService
    {
        Task<ServiceResult> GetAuctionsAsync(PaginationQueryDto query);
        Task<ServiceResult> GetHomeAuctionsAsync(string? search, int? categoryId);
        Task<ServiceResult> GetAuctionByIdAsync(int id);
        Task<ServiceResult> GetAuctionByIdForSellerAsync(int id, string userId);
        Task<ServiceResult> ConfigureAuctionAsync(int id, UpdateAuctionScheduleDto dto);
        Task<ServiceResult> CancelAuctionAsync(int id, CancelAuctionDto dto, string userId, bool isAdmin);
        Task<ServiceResult> ResetForReAuctionAsync(int productId, string userId);
    }
}
