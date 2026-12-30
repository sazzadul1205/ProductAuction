using ProductAuction.API.Common;
using ProductAuction.API.DTOs.Common;
using ProductAuction.API.DTOs.Product;

namespace ProductAuction.API.Services.Interfaces
{
    public interface IProductService
    {
        Task<ServiceResult> GetMyProductsAsync(string userId, PaginationQueryDto query);
        Task<ServiceResult> GetMyProductByIdAsync(int id, string userId);
        Task<ServiceResult> CreateProductAsync(string userId, CreateProductDto dto);
        Task<ServiceResult> UpdateProductAsync(int id, string userId, UpdateProductDto dto);
        Task<ServiceResult> SubmitForApprovalAsync(int id, string userId);
        Task<ServiceResult> WithdrawSubmissionAsync(int id, string userId);
        Task<ServiceResult> DeleteProductAsync(int id, string userId);
        Task<ServiceResult> GetPendingApprovalProductsAsync(PaginationQueryDto query);
        Task<ServiceResult> GetPendingApprovalProductByIdAsync(int id);
        Task<ServiceResult> ReviewProductAsync(int id, ProductApprovalDto dto);
    }
}
