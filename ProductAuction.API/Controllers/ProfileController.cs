using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProductAuction.API.DTOs.Profile;
using ProductAuction.API.Services.Interfaces;
using System.Security.Claims;

namespace ProductAuction.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class ProfileController : ControllerBase
    {
        private readonly IProfileService _profileService;

        public ProfileController(IProfileService profileService)
        {
            _profileService = profileService;
        }

        [HttpPost("setup")]
        public async Task<IActionResult> Setup(SetupProfileDto dto)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var result = await _profileService.SetupAsync(userId!, dto);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpPut("submit-verification")]
        public async Task<IActionResult> SubmitVerification()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var result = await _profileService.SubmitVerificationAsync(userId!);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpGet("pending-verification")]
        [Authorize(Roles = "Admin,Super Admin")]
        public async Task<IActionResult> GetPendingVerificationProfiles()
        {
            var result = await _profileService.GetPendingVerificationProfilesAsync();
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpPut("{id}/verify")]
        [Authorize(Roles = "Admin,Super Admin")]
        public async Task<IActionResult> VerifyProfile(int id, VerifyProfileDto dto)
        {
            var adminId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var result = await _profileService.VerifyProfileAsync(id, dto, adminId!);
            return StatusCode(result.StatusCode, result.Body);
        }
    }
}
