using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProductAuction.API.DTOs.Common;
using ProductAuction.API.Services.Interfaces;
using System.Security.Claims;

namespace ProductAuction.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize(Roles = "Buyer")]
    public class BuyerController : ControllerBase
    {
        private readonly IBuyerService _buyerService;

        public BuyerController(IBuyerService buyerService)
        {
            _buyerService = buyerService;
        }

        [HttpGet("dashboard")]
        public async Task<IActionResult> GetDashboard()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var result = await _buyerService.GetDashboardAsync(userId!);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpGet("my-bids")]
        public async Task<IActionResult> GetMyBids([FromQuery] PaginationQueryDto query)
        {
            var buyerId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var result = await _buyerService.GetMyBidsAsync(buyerId!, query);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpGet("won-auctions")]
        public async Task<IActionResult> GetWonAuctions([FromQuery] PaginationQueryDto query)
        {
            var buyerId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var result = await _buyerService.GetWonAuctionsAsync(buyerId!, query);
            return StatusCode(result.StatusCode, result.Body);
        }
    }
}
