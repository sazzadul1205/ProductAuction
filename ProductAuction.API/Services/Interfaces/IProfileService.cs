using ProductAuction.API.Common;
using ProductAuction.API.DTOs.Profile;

namespace ProductAuction.API.Services.Interfaces
{
    public interface IProfileService
    {
        Task<ServiceResult> SetupAsync(string userId, SetupProfileDto dto);
        Task<ServiceResult> SubmitVerificationAsync(string userId);
        Task<ServiceResult> GetPendingVerificationProfilesAsync();
        Task<ServiceResult> VerifyProfileAsync(int id, VerifyProfileDto dto, string adminId);
    }
}
