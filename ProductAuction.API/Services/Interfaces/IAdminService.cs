using ProductAuction.API.Common;
using ProductAuction.API.DTOs.Admin;
using ProductAuction.API.DTOs.Common;
using ProductAuction.API.DTOs.Wallet;

namespace ProductAuction.API.Services.Interfaces
{
    public interface IAdminService
    {
        Task<ServiceResult> GetDashboardAsync();
        Task<ServiceResult> CreateAdminAsync(CreateAdminDto dto, string userId, bool isSuperAdmin);
        Task<ServiceResult> EditUserAsync(string id, AdminEditUserDto dto, string userId, bool isSuperAdmin);
        Task<ServiceResult> ResetUserPasswordAsync(string id, AdminResetPasswordDto dto, bool isSuperAdmin);
        Task<ServiceResult> GetAllUsersAsync(PaginationQueryDto query);
        Task<ServiceResult> SetUserLockAsync(string id, AdminUserLockDto request);
        Task<ServiceResult> GetAllAuctionsForAdminAsync(PaginationQueryDto query);
        Task<ServiceResult> StartDisputeReviewAsync(int id, string adminId);
        Task<ServiceResult> GetDepositRequestsAsync(string status, int page, int pageSize);
        Task<ServiceResult> ReviewDepositRequestAsync(int id, ReviewDepositRequestDto dto);
        Task<ServiceResult> GetAllTransactionsAsync(PaginationQueryDto query);
        Task<ServiceResult> GetAllReservationsAsync(PaginationQueryDto query);
        Task<ServiceResult> GetPlatformWalletAsync(PaginationQueryDto query);
        Task<ServiceResult> GetUserRoleCountsAsync();
    }
}
