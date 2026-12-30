using ProductAuction.API.Common;
using ProductAuction.API.DTOs.Category;
using ProductAuction.API.DTOs.Common;

namespace ProductAuction.API.Services.Interfaces
{
    public interface ICategoryService
    {
        Task<ServiceResult> GetCategoriesAsync(PaginationQueryDto query);
        Task<ServiceResult> CreateCategoryAsync(CreateCategoryDto dto);
        Task<ServiceResult> DeleteCategoryAsync(int id);
    }
}
