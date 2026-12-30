using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProductAuction.API.DTOs.Bid;
using ProductAuction.API.Services.Interfaces;

namespace ProductAuction.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class BidController : ControllerBase
    {
        private readonly IBidService _bidService;

        public BidController(IBidService bidService)
        {
            _bidService = bidService;
        }

        [HttpPost]
        [Authorize(Roles = "Buyer")]
        public async Task<IActionResult> PlaceBid(PlaceBidDto dto)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var result = await _bidService.PlaceBidAsync(userId!, dto);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpGet("auction/{auctionId}/bids")]
        [AllowAnonymous]
        public async Task<IActionResult> GetAuctionBidHistory(int auctionId)
        {
            var result = await _bidService.GetAuctionBidHistoryAsync(auctionId);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpGet("auction/{auctionId}/bids/admin")]
        [Authorize(Policy = "StaffAccess")]
        public async Task<IActionResult> GetAuctionBidHistoryForAdmin(int auctionId)
        {
            var result = await _bidService.GetAuctionBidHistoryForAdminAsync(auctionId);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpPost("{auctionId}/buyout")]
        [Authorize(Roles = "Buyer")]
        public async Task<IActionResult> Buyout(int auctionId)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var result = await _bidService.BuyoutAsync(userId!, auctionId);
            return StatusCode(result.StatusCode, result.Body);
        }
    }
}
