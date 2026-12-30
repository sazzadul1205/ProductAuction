using ProductAuction.API.Common;
using ProductAuction.API.DTOs.Common;
using ProductAuction.API.DTOs.Dispute;

namespace ProductAuction.API.Services.Interfaces
{
    public interface IDisputeService
    {
        Task<ServiceResult> GetAllDisputesAsync(PaginationQueryDto query);
        Task<ServiceResult> CreateDisputeAsync(string userId, CreateDisputeDto dto);
        Task<ServiceResult> GetDisputeByIdAsync(int id, string userId);
        Task<ServiceResult> GetDisputeMessagesAsync(int id, string userId);
        Task<ServiceResult> SendDisputeMessageAsync(int id, string userId, CreateDisputeMessageDto dto);
        Task<ServiceResult> ResolveDisputeAsync(int id, string adminId, ResolveDisputeDto dto);
    }
}
