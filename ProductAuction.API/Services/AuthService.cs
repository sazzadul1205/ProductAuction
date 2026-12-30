using ProductAuction.API.Services.Interfaces;
using Google.Apis.Auth;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using ProductAuction.API.Common;
using ProductAuction.API.Data;
using ProductAuction.API.DTOs.Auth;
using ProductAuction.API.DTOs.Profile;
using ProductAuction.API.Models;
using ProductAuction.API.Services;
using System.Security.Claims;

namespace ProductAuction.API.Services
{
    public class AuthService : IAuthService
    {
        private readonly UserManager<IdentityUser> _userManager;
        private readonly AppDbContext _context;
        private readonly IConfiguration _configuration;
        private readonly IImageUploadService _imageUploadService;
        private readonly IJwtTokenService _jwtTokenService;
        private readonly ILogger<AuthService> _logger;

        public AuthService(UserManager<IdentityUser> userManager, AppDbContext context, IConfiguration configuration, IImageUploadService imageUploadService, IJwtTokenService jwtTokenService, ILogger<AuthService> logger)
        {
            _userManager = userManager;
            _context = context;
            _configuration = configuration;
            _imageUploadService = imageUploadService;
            _jwtTokenService = jwtTokenService;
            _logger = logger;
        }

        public async Task<ServiceResult> RegisterAsync(RegisterDto dto)
        {
            var existingUser = await _userManager.FindByEmailAsync(dto.Email);
            if (existingUser != null)
                return ServiceResult.BadRequest(new { status = 400, message = "Email is already registered." });

            var user = new IdentityUser { UserName = dto.Email, Email = dto.Email };
            var result = await _userManager.CreateAsync(user, dto.Password);
            if (!result.Succeeded)
                return ServiceResult.BadRequest(new { status = 400, message = "Registration failed.", errors = result.Errors.Select(e => e.Description) });

            var claims = new List<Claim> { new Claim(ClaimTypes.NameIdentifier, user.Id), new Claim(ClaimTypes.Email, user.Email!) };
            var tokenString = _jwtTokenService.GenerateAccessToken(claims);
            var refreshToken = _jwtTokenService.GenerateRefreshToken();
            _context.RefreshTokens.Add(new RefreshToken { Token = refreshToken, UserId = user.Id, ExpiresAt = DateTime.UtcNow.AddDays(30) });
            await _context.SaveChangesAsync();

            return ServiceResult.Ok(new { status = 200, message = "Registration successful. Please complete your profile setup.", data = new { email = user.Email, token = tokenString, refreshToken, expiresInMinutes = 120, profileSetupRequired = true } });
        }

        public async Task<ServiceResult> LoginAsync(LoginDto dto)
        {
            var user = await _userManager.FindByEmailAsync(dto.Email);
            if (user == null)
                return ServiceResult.Unauthorized(new { status = 401, message = "Invalid email or password." });

            if (await _userManager.IsLockedOutAsync(user))
                return ServiceResult.Unauthorized(new { status = 401, message = "Account is locked." });

            if (!await _userManager.CheckPasswordAsync(user, dto.Password))
                return ServiceResult.Unauthorized(new { status = 401, message = "Invalid email or password." });

            var roles = await _userManager.GetRolesAsync(user);
            var profile = await _context.UserProfiles.FirstOrDefaultAsync(p => p.UserId == user.Id);
            var isProfileCompleted = profile != null && profile.IsProfileSetupCompleted;
            var isStaff = roles.Contains("Admin") || roles.Contains("Super Admin");
            var profileSetupRequired = !isStaff && !isProfileCompleted;

            var claims = new List<Claim> { new Claim(ClaimTypes.NameIdentifier, user.Id), new Claim(ClaimTypes.Email, user.Email!) };
            foreach (var role in roles) claims.Add(new Claim(ClaimTypes.Role, role));
            var tokenString = _jwtTokenService.GenerateAccessToken(claims);

            string? refreshToken = null;
            if (dto.RememberMe)
            {
                refreshToken = _jwtTokenService.GenerateRefreshToken();
                _context.RefreshTokens.Add(new RefreshToken { Token = refreshToken, UserId = user.Id, ExpiresAt = DateTime.UtcNow.AddDays(30) });
                await _context.SaveChangesAsync();
            }

            return ServiceResult.Ok(new { status = 200, message = "Login successful.", data = new { email = user.Email, roles, token = tokenString, refreshToken, expiresInMinutes = 120, profileSetupRequired } });
        }

        public async Task<ServiceResult> GoogleLoginAsync(GoogleLoginDto dto)
        {
            if (string.IsNullOrWhiteSpace(dto?.Credential))
                return ServiceResult.BadRequest(new { status = 400, message = "Google credential is required." });

            GoogleJsonWebSignature.Payload payload;
            try
            {
                var settings = new GoogleJsonWebSignature.ValidationSettings();
                var clientId = _configuration["Google:ClientId"];
                if (!string.IsNullOrEmpty(clientId)) settings.Audience = new[] { clientId };
                payload = await GoogleJsonWebSignature.ValidateAsync(dto.Credential, settings);
            }
            catch
            {
                return ServiceResult.Unauthorized(new { status = 401, message = "Invalid Google credential." });
            }

            var sub = payload.Subject ?? "";
            var email = payload.Email ?? "";
            var emailVerified = payload.EmailVerified;
            if (string.IsNullOrEmpty(sub) || string.IsNullOrEmpty(email) || !emailVerified)
                return ServiceResult.Unauthorized(new { status = 401, message = "Google credential is invalid or email not verified." });

            var user = await _userManager.FindByLoginAsync("Google", sub);
            if (user == null)
            {
                user = await _userManager.FindByEmailAsync(email);
                if (user != null)
                    await _userManager.AddLoginAsync(user, new UserLoginInfo("Google", sub, "Google"));
                else
                {
                    user = new IdentityUser { UserName = email, Email = email, EmailConfirmed = true };
                    var createResult = await _userManager.CreateAsync(user);
                    if (!createResult.Succeeded)
                        return ServiceResult.BadRequest(new { status = 400, message = "User creation failed.", errors = createResult.Errors.Select(e => e.Description) });
                    await _userManager.AddLoginAsync(user, new UserLoginInfo("Google", sub, "Google"));
                }
            }

            var roles = await _userManager.GetRolesAsync(user);
            var profile = await _context.UserProfiles.FirstOrDefaultAsync(p => p.UserId == user.Id);
            var isProfileCompleted = profile != null && profile.IsProfileSetupCompleted;
            var isStaff = roles.Contains("Admin") || roles.Contains("Super Admin");
            var profileSetupRequired = !isStaff && !isProfileCompleted;

            var claims = new List<Claim> { new Claim(ClaimTypes.NameIdentifier, user.Id), new Claim(ClaimTypes.Email, user.Email!) };
            foreach (var role in roles) claims.Add(new Claim(ClaimTypes.Role, role));
            var tokenString = _jwtTokenService.GenerateAccessToken(claims);
            var refreshToken = _jwtTokenService.GenerateRefreshToken();
            _context.RefreshTokens.Add(new RefreshToken { Token = refreshToken, UserId = user.Id, ExpiresAt = DateTime.UtcNow.AddDays(30) });
            await _context.SaveChangesAsync();

            return ServiceResult.Ok(new { status = 200, message = "Google login successful.", data = new { email = user.Email, roles, token = tokenString, refreshToken, expiresInMinutes = 120, profileSetupRequired } });
        }

        public ServiceResult TestToken(string? userId, string? email, string? role)
        {
            return ServiceResult.Ok(new { status = 200, message = "JWT authentication successful.", data = new { userId, email, role } });
        }

        public async Task<ServiceResult> MeAsync(string userId)
        {
            if (string.IsNullOrEmpty(userId))
                return ServiceResult.Unauthorized(new { status = 401, message = "User identity was not found." });

            var user = await _userManager.FindByIdAsync(userId);
            if (user == null)
                return ServiceResult.Unauthorized(new { status = 401, message = "User account was not found." });

            var profile = await _context.UserProfiles.FirstOrDefaultAsync(p => p.UserId == user.Id);
            var roles = await _userManager.GetRolesAsync(user);

            return ServiceResult.Ok(new
            {
                status = 200,
                message = "Current user retrieved successfully.",
                data = new
                {
                    account = new { userId = user.Id, email = user.Email, emailConfirmed = user.EmailConfirmed, phoneNumber = user.PhoneNumber, roles },
                    profile = new { fullName = profile?.FullName, profilePhotoUrl = profile?.ProfilePhotoUrl, address = profile?.Address, city = profile?.City, nationalIdNumber = profile?.NationalIdNumber, nationalIdFrontImageUrl = profile?.NationalIdFrontImageUrl, nationalIdBackImageUrl = profile?.NationalIdBackImageUrl, verificationStatus = profile?.VerificationStatus, rejectionReason = profile?.RejectionReason, isProfileSetupCompleted = profile?.IsProfileSetupCompleted ?? false, createdAt = profile?.CreatedAt, updatedAt = profile?.UpdatedAt }
                }
            });
        }

        public async Task<ServiceResult> UpdateMeAsync(string userId, UpdateProfileDto dto)
        {
            if (string.IsNullOrEmpty(userId))
                return ServiceResult.Unauthorized(new { status = 401, message = "User identity was not found." });

            var profile = await _context.UserProfiles.FirstOrDefaultAsync(p => p.UserId == userId);
            if (profile == null)
                return ServiceResult.NotFound(new { status = 404, message = "User profile not found." });

            profile.FullName = dto.FullName;
            if (dto.ProfilePhotoUrl != null) profile.ProfilePhotoUrl = dto.ProfilePhotoUrl;
            profile.Address = dto.Address;
            profile.City = dto.City;
            profile.NationalIdNumber = dto.NationalIdNumber;

            try
            {
                if (dto.NationalIdFrontImage != null)
                    profile.NationalIdFrontImageUrl = await _imageUploadService.UploadImageAsync(dto.NationalIdFrontImage);
                if (dto.NationalIdBackImage != null)
                    profile.NationalIdBackImageUrl = await _imageUploadService.UploadImageAsync(dto.NationalIdBackImage);
            }
            catch (ArgumentException ex)
            {
                return ServiceResult.BadRequest(new { status = 400, message = ex.Message });
            }

            profile.UpdatedAt = DateTime.UtcNow;

            if (!string.IsNullOrEmpty(dto.PhoneNumber))
            {
                var user = await _userManager.FindByIdAsync(userId);
                if (user != null)
                {
                    var phoneResult = await _userManager.SetPhoneNumberAsync(user, dto.PhoneNumber);
                    if (!phoneResult.Succeeded)
                        return ServiceResult.BadRequest(new { status = 400, message = "Failed to update phone number." });
                }
            }

            await _context.SaveChangesAsync();
            return ServiceResult.Ok(new { status = 200, message = "Profile updated successfully." });
        }

        public async Task<ServiceResult> ChangePasswordAsync(string userId, ChangePasswordDto dto)
        {
            if (string.IsNullOrEmpty(userId))
                return ServiceResult.Unauthorized(new { status = 401, message = "User identity was not found." });

            var user = await _userManager.FindByIdAsync(userId);
            if (user == null)
                return ServiceResult.NotFound(new { status = 404, message = "User account not found." });

            var result = await _userManager.ChangePasswordAsync(user, dto.CurrentPassword, dto.NewPassword);
            if (!result.Succeeded)
                return ServiceResult.BadRequest(new { status = 400, message = "Password change failed.", errors = result.Errors.Select(e => e.Description) });

            return ServiceResult.Ok(new { status = 200, message = "Password changed successfully." });
        }

        public async Task<ServiceResult> RefreshAsync(RefreshTokenDto dto)
        {
            var refreshToken = await _context.RefreshTokens.FirstOrDefaultAsync(rt => rt.Token == dto.RefreshToken);
            if (refreshToken == null || !refreshToken.IsActive || refreshToken.IsRevoked || refreshToken.IsExpired || refreshToken.ExpiresAt <= DateTime.UtcNow)
                return ServiceResult.Unauthorized(new { status = 401, message = "Invalid or expired refresh token." });

            var user = await _userManager.FindByIdAsync(refreshToken.UserId);
            if (user == null)
                return ServiceResult.Unauthorized(new { status = 401, message = "User not found." });

            refreshToken.IsRevoked = true;
            refreshToken.IsActive = false;
            var roles = await _userManager.GetRolesAsync(user);
            var claims = new List<Claim> { new Claim(ClaimTypes.NameIdentifier, user.Id), new Claim(ClaimTypes.Email, user.Email!) };
            foreach (var role in roles) claims.Add(new Claim(ClaimTypes.Role, role));
            var tokenString = _jwtTokenService.GenerateAccessToken(claims);
            var newRefreshToken = _jwtTokenService.GenerateRefreshToken();
            _context.RefreshTokens.Add(new RefreshToken { Token = newRefreshToken, UserId = user.Id, ExpiresAt = DateTime.UtcNow.AddDays(30) });
            await _context.SaveChangesAsync();

            return ServiceResult.Ok(new { status = 200, message = "Token refreshed successfully.", data = new { token = tokenString, refreshToken = newRefreshToken, expiresInMinutes = 120 } });
        }

        public async Task<ServiceResult> LogoutAsync(string userId, LogoutDto dto)
        {
            if (string.IsNullOrEmpty(userId))
                return ServiceResult.Unauthorized(new { status = 401, message = "User identity was not found." });

            if (dto.RefreshToken == null)
                return ServiceResult.BadRequest(new { status = 400, message = "Refresh token is required." });

            var refreshToken = await _context.RefreshTokens.FirstOrDefaultAsync(rt => rt.Token == dto.RefreshToken && rt.UserId == userId);
            if (refreshToken != null && refreshToken.IsActive)
            {
                refreshToken.IsRevoked = true;
                refreshToken.IsActive = false;
                await _context.SaveChangesAsync();
            }

            return ServiceResult.Ok(new { status = 200, message = "Logged out successfully." });
        }
    }
}



