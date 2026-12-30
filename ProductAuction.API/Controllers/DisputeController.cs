using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProductAuction.API.DTOs.Common;
using ProductAuction.API.DTOs.Dispute;
using ProductAuction.API.Services.Interfaces;
using System.Security.Claims;

namespace ProductAuction.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class DisputeController : ControllerBase
    {
        private readonly IDisputeService _disputeService;

        public DisputeController(IDisputeService disputeService)
        {
            _disputeService = disputeService;
        }

        [HttpGet]
        [Authorize(Policy = "StaffAccess")]
        public async Task<IActionResult> GetAllDisputes([FromQuery] PaginationQueryDto query)
        {
            var result = await _disputeService.GetAllDisputesAsync(query);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpPost]
        public async Task<IActionResult> CreateDispute([FromForm] CreateDisputeDto dto)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var result = await _disputeService.CreateDisputeAsync(userId!, dto);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> GetDisputeById(int id)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var isSuperAdmin = User.IsInRole("Super Admin");
            var isAdmin = User.Claims.Any(c => c.Type == ClaimTypes.Role && c.Value != "Buyer" && c.Value != "Seller");
            var result = await _disputeService.GetDisputeByIdAsync(id, userId!, isAdmin, isSuperAdmin);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpGet("{id}/messages")]
        public async Task<IActionResult> GetDisputeMessages(int id)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var isSuperAdmin = User.IsInRole("Super Admin");
            var isAdmin = User.Claims.Any(c => c.Type == ClaimTypes.Role && c.Value != "Buyer" && c.Value != "Seller");
            var result = await _disputeService.GetDisputeMessagesAsync(id, userId!, isAdmin, isSuperAdmin);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpPost("{id}/messages")]
        public async Task<IActionResult> SendDisputeMessage(int id, [FromForm] CreateDisputeMessageDto dto)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var isSuperAdmin = User.IsInRole("Super Admin");
            var isAdmin = User.Claims.Any(c => c.Type == ClaimTypes.Role && c.Value != "Buyer" && c.Value != "Seller");
            var result = await _disputeService.SendDisputeMessageAsync(id, userId!, isAdmin, isSuperAdmin, dto);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpPut("{id}/resolve")]
        [Authorize(Policy = "StaffAccess")]
        public async Task<IActionResult> ResolveDispute(int id, ResolveDisputeDto dto)
        {
            var adminId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var result = await _disputeService.ResolveDisputeAsync(id, adminId!, dto);
            return StatusCode(result.StatusCode, result.Body);
        }
    }
}
