using ProductAuction.API.Common;
using ProductAuction.API.DTOs.Auth;
using ProductAuction.API.DTOs.Profile;

namespace ProductAuction.API.Services.Interfaces
{
    public interface IAuthService
    {
        Task<ServiceResult> RegisterAsync(RegisterDto dto);
        Task<ServiceResult> LoginAsync(LoginDto dto);
        Task<ServiceResult> GoogleLoginAsync(GoogleLoginDto dto);
        ServiceResult TestToken(string? userId, string? email, string? role);
        Task<ServiceResult> MeAsync(string userId);
        Task<ServiceResult> UpdateMeAsync(string userId, UpdateProfileDto dto);
        Task<ServiceResult> ChangePasswordAsync(string userId, ChangePasswordDto dto);
        Task<ServiceResult> RefreshAsync(RefreshTokenDto dto);
        Task<ServiceResult> LogoutAsync(string userId, LogoutDto dto);
    }
}
