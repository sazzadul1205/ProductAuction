using ProductAuction.API.Common;
using ProductAuction.API.DTOs.Common;
using ProductAuction.API.DTOs.Sale;

namespace ProductAuction.API.Services.Interfaces
{
    public interface ISaleService
    {
        Task<ServiceResult> GetSalesAsync(SalesQueryDto query);
        Task<ServiceResult> GetMySalesAsync(string userId, PaginationQueryDto query);
        Task<ServiceResult> PayForSaleAsync(int id, string userId);
        Task<ServiceResult> DispatchSaleAsync(int id, string userId, DispatchSaleDto dto);
        Task<ServiceResult> ReportNonDeliveryAsync(int id, string userId);
        Task<ServiceResult> ConfirmReceiptAsync(int id, string userId, ConfirmReceiptDto dto);
    }
}
