using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using ProductAuction.API.DTOs.Common;
using ProductAuction.API.DTOs.Wallet;
using ProductAuction.API.Services.Interfaces;
using System.Security.Claims;

namespace ProductAuction.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class WalletController : ControllerBase
    {
        private readonly IWalletService _walletService;

        public WalletController(IWalletService walletService)
        {
            _walletService = walletService;
        }

        [HttpGet("me")]
        public async Task<IActionResult> GetMyWallet()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var result = await _walletService.GetMyWalletAsync(userId!);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpPost("deposit-request")]
        public async Task<IActionResult> CreateDepositRequest([FromForm] CreateDepositRequestDto dto)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var result = await _walletService.CreateDepositRequestAsync(userId!, dto);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpGet("deposit-requests")]
        public async Task<IActionResult> GetMyDepositRequests([FromQuery] PaginationQueryDto query)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var result = await _walletService.GetMyDepositRequestsAsync(userId!, query);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpGet("transactions")]
        public async Task<IActionResult> GetMyTransactions([FromQuery] PaginationQueryDto query)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var result = await _walletService.GetMyTransactionsAsync(userId!, query);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpGet("reservations")]
        public async Task<IActionResult> GetMyReservations([FromQuery] PaginationQueryDto query)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var result = await _walletService.GetMyReservationsAsync(userId!, query);
            return StatusCode(result.StatusCode, result.Body);
        }
    }
}
