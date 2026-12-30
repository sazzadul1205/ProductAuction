using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProductAuction.API.DTOs.Admin;
using ProductAuction.API.DTOs.Common;
using ProductAuction.API.DTOs.Wallet;
using ProductAuction.API.Services.Interfaces;
using System.Security.Claims;

namespace ProductAuction.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize(Roles = "Admin,Super Admin")]
    public class AdminController : ControllerBase
    {
        private readonly IAdminService _adminService;

        public AdminController(IAdminService adminService)
        {
            _adminService = adminService;
        }

        [HttpGet("dashboard")]
        public async Task<IActionResult> GetDashboard()
        {
            var result = await _adminService.GetDashboardAsync();
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpPost("create-admin")]
        public async Task<IActionResult> CreateAdmin([FromBody] CreateAdminDto dto)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var isSuperAdmin = User.IsInRole("Super Admin");
            var result = await _adminService.CreateAdminAsync(dto, userId!, isSuperAdmin);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpPut("user/{id}")]
        public async Task<IActionResult> EditUser(string id, [FromBody] AdminEditUserDto dto)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var isSuperAdmin = User.IsInRole("Super Admin");
            var result = await _adminService.EditUserAsync(id, dto, userId!, isSuperAdmin);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpPut("user/{id}/reset-password")]
        public async Task<IActionResult> ResetUserPassword(string id, [FromBody] AdminResetPasswordDto dto)
        {
            var isSuperAdmin = User.IsInRole("Super Admin");
            var result = await _adminService.ResetUserPasswordAsync(id, dto, isSuperAdmin);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpGet("user")]
        public async Task<IActionResult> GetAllUsers([FromQuery] PaginationQueryDto query)
        {
            var result = await _adminService.GetAllUsersAsync(query);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpPut("user/{id}/lock")]
        public async Task<IActionResult> SetUserLock(string id, [FromBody] AdminUserLockDto request)
        {
            var result = await _adminService.SetUserLockAsync(id, request);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpGet("auctions")]
        public async Task<IActionResult> GetAllAuctionsForAdmin([FromQuery] PaginationQueryDto query)
        {
            var result = await _adminService.GetAllAuctionsForAdminAsync(query);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpPost("disputes/{id}/start-review")]
        public async Task<IActionResult> StartDisputeReview(int id)
        {
            var adminId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var result = await _adminService.StartDisputeReviewAsync(id, adminId!);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpGet("deposit-requests")]
        public async Task<IActionResult> GetDepositRequests([FromQuery] string status = "PendingVerification", [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
        {
            var result = await _adminService.GetDepositRequestsAsync(status, page, pageSize);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpPut("deposit-requests/{id}/review")]
        public async Task<IActionResult> ReviewDepositRequest(int id, [FromBody] ReviewDepositRequestDto dto)
        {
            var result = await _adminService.ReviewDepositRequestAsync(id, dto);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpGet("transactions")]
        public async Task<IActionResult> GetAllTransactions([FromQuery] PaginationQueryDto query)
        {
            var result = await _adminService.GetAllTransactionsAsync(query);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpGet("reservations")]
        public async Task<IActionResult> GetAllReservations([FromQuery] PaginationQueryDto query)
        {
            var result = await _adminService.GetAllReservationsAsync(query);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpGet("platform-wallet")]
        public async Task<IActionResult> GetPlatformWallet([FromQuery] PaginationQueryDto query)
        {
            var result = await _adminService.GetPlatformWalletAsync(query);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpGet("user/role-counts")]
        public async Task<IActionResult> GetUserRoleCounts()
        {
            var result = await _adminService.GetUserRoleCountsAsync();
            return StatusCode(result.StatusCode, result.Body);
        }
    }
}
