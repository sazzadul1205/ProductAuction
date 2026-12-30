using Microsoft.AspNetCore.Http;
using ProductAuction.API.Common;
using ProductAuction.API.DTOs.Common;
using ProductAuction.API.DTOs.Wallet;

namespace ProductAuction.API.Services.Interfaces
{
    public interface IWalletService
    {
        Task<ServiceResult> GetMyWalletAsync(string userId);
        Task<ServiceResult> CreateDepositRequestAsync(string userId, CreateDepositRequestDto dto);
        Task<ServiceResult> GetMyDepositRequestsAsync(string userId, PaginationQueryDto query);
        Task<ServiceResult> GetMyTransactionsAsync(string userId, PaginationQueryDto query);
        Task<ServiceResult> GetMyReservationsAsync(string userId, PaginationQueryDto query);
    }
}
