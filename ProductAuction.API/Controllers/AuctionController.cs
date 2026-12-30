using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProductAuction.API.DTOs.Auction;
using ProductAuction.API.DTOs.Common;
using ProductAuction.API.DTOs.Product;
using ProductAuction.API.Services.Interfaces;
using System.Security.Claims;

namespace ProductAuction.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class AuctionController : ControllerBase
    {
        private readonly IAuctionService _auctionService;

        public AuctionController(IAuctionService auctionService)
        {
            _auctionService = auctionService;
        }

        [HttpGet]
        public async Task<IActionResult> GetAuctions([FromQuery] PaginationQueryDto query)
        {
            var result = await _auctionService.GetAuctionsAsync(query);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpGet("home")]
        public async Task<IActionResult> GetHomeAuctions([FromQuery] string? search, [FromQuery] int? categoryId)
        {
            var result = await _auctionService.GetHomeAuctionsAsync(search, categoryId);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> GetAuctionById(int id)
        {
            var result = await _auctionService.GetAuctionByIdAsync(id);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpGet("{id}/seller")]
        [Authorize]
        public async Task<IActionResult> GetAuctionByIdForSeller(int id)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var result = await _auctionService.GetAuctionByIdForSellerAsync(id, userId!);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpPut("{id}/configure")]
        [Authorize(Policy = "StaffAccess")]
        public async Task<IActionResult> ConfigureAuction(int id, UpdateAuctionScheduleDto dto)
        {
            var result = await _auctionService.ConfigureAuctionAsync(id, dto);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpPut("{id}/cancel")]
        [Authorize]
        public async Task<IActionResult> CancelAuction(int id, CancelAuctionDto dto)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var isAdmin = User.Claims.Any(c => c.Type == ClaimTypes.Role && c.Value != "Buyer" && c.Value != "Seller");
            var result = await _auctionService.CancelAuctionAsync(id, dto, userId!, isAdmin);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpPost("product/{productId}/reset-for-reauction")]
        [Authorize(Roles = "Seller")]
        public async Task<IActionResult> ResetForReAuction(int productId)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var result = await _auctionService.ResetForReAuctionAsync(productId, userId!);
            return StatusCode(result.StatusCode, result.Body);
        }
    }
}
