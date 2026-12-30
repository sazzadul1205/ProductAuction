using ProductAuction.API.Common;
using ProductAuction.API.DTOs.Bid;

namespace ProductAuction.API.Services.Interfaces
{
    public interface IBidService
    {
        Task<ServiceResult> PlaceBidAsync(string userId, PlaceBidDto dto);
        Task<ServiceResult> GetAuctionBidHistoryAsync(int auctionId);
        Task<ServiceResult> GetAuctionBidHistoryForAdminAsync(int auctionId);
        Task<ServiceResult> BuyoutAsync(string userId, int auctionId);
    }
}
