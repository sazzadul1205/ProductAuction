using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProductAuction.API.DTOs.Common;
using ProductAuction.API.DTOs.Sale;
using ProductAuction.API.Services.Interfaces;
using System.Security.Claims;

namespace ProductAuction.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class SaleController : ControllerBase
    {
        private readonly ISaleService _saleService;

        public SaleController(ISaleService saleService)
        {
            _saleService = saleService;
        }

        [HttpGet]
        [Authorize(Roles = "Admin,Super Admin")]
        public async Task<IActionResult> GetSales([FromQuery] SalesQueryDto query)
        {
            var result = await _saleService.GetSalesAsync(query);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpGet("my-sales")]
        public async Task<IActionResult> GetMySales([FromQuery] PaginationQueryDto query)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var result = await _saleService.GetMySalesAsync(userId!, query);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpPost("{id}/pay")]
        public async Task<IActionResult> PayForSale(int id)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var result = await _saleService.PayForSaleAsync(id, userId!);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpPost("{id}/dispatch")]
        public async Task<IActionResult> DispatchSale(int id, [FromForm] DispatchSaleDto dto)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var result = await _saleService.DispatchSaleAsync(id, userId!, dto);
            if (result.Forbid) return Forbid();
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpPost("{id}/report-non-delivery")]
        public async Task<IActionResult> ReportNonDelivery(int id)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var result = await _saleService.ReportNonDeliveryAsync(id, userId!);
            if (result.Forbid) return Forbid();
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpPost("{id}/confirm-receipt")]
        public async Task<IActionResult> ConfirmReceipt(int id, [FromForm] ConfirmReceiptDto dto)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var result = await _saleService.ConfirmReceiptAsync(id, userId!, dto);
            if (result.Forbid) return Forbid();
            return StatusCode(result.StatusCode, result.Body);
        }
    }
}
