using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ProductAuction.API.Controllers;
using ProductAuction.API.DTOs.Auth;
using ProductAuction.API.DTOs.Profile;
using ProductAuction.API.Models;
using ProductAuction.API.Services;
using ProductAuction.API.Tests.Infrastructure;
using System.Security.Claims;

namespace ProductAuction.API.Tests.Controllers;

public class AuthControllerTests
{
    private static IConfiguration CreateConfig() =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Key"] = "ThisIsASecretKeyForTestingPurposesOnly123456!",
                ["Jwt:Issuer"] = "TestIssuer",
                ["Jwt:Audience"] = "TestAudience",
                ["Google:ClientId"] = "test-google-client-id"
            })
            .Build();

    private static AuthController CreateController(
        IdentityTestHarness harness,
        Mock<IImageUploadService>? imageMock = null,
        Mock<IJwtTokenService>? jwtMock = null)
    {
        if (imageMock == null)
        {
            imageMock = new Mock<IImageUploadService>();
            imageMock.Setup(x => x.UploadImageAsync(It.IsAny<IFormFile>())).ReturnsAsync((IFormFile f) => $"/uploads/{f.FileName}");
        }
        jwtMock ??= new Mock<IJwtTokenService>();
        jwtMock.Setup(x => x.GenerateAccessToken(It.IsAny<IEnumerable<Claim>>())).Returns("access-token");
        jwtMock.Setup(x => x.GenerateRefreshToken()).Returns(() => $"refresh-{Guid.NewGuid():N}");

        return new AuthController(
            harness.UserManager,
            harness.Db,
            CreateConfig(),
            imageMock.Object,
            jwtMock.Object,
            NullLogger<AuthController>.Instance);
    }

    [Fact]
    public async Task Register_WithInvalidModelState_Returns400WithErrors()
    {
        using var harness = new IdentityTestHarness();
        var controller = CreateController(harness);
        controller.ModelState.AddModelError("Email", "Required");

        var res = Assert.IsType<BadRequestObjectResult>(await controller.Register(new RegisterDto()));
        Assert.Equal(400, res.StatusCode);
        var json = JsonBody.ToElement(res.Value);
        Assert.Equal(1, json.GetProperty("errors").GetArrayLength());
    }

    [Fact]
    public async Task Register_ValidDuplicateAndWeakPassword()
    {
        using var harness = new IdentityTestHarness();
        var controller = CreateController(harness);

        var weak = ActionResultHelper.Unwrap(await controller.Register(new RegisterDto { Email = "weak@test.com", Password = "123" }));
        Assert.Equal(400, weak.StatusCode);

        var ok = ActionResultHelper.Unwrap(await controller.Register(new RegisterDto { Email = "new@test.com", Password = "Password@123!" }));
        Assert.Equal(200, ok.StatusCode);
        var data = JsonBody.ToElement(ok.Body).GetProperty("data");
        Assert.Equal("access-token", data.GetProperty("token").GetString());
        Assert.True(data.GetProperty("profileSetupRequired").GetBoolean());
        Assert.Single(await harness.Db.RefreshTokens.ToListAsync());

        var dup = ActionResultHelper.Unwrap(await controller.Register(new RegisterDto { Email = "new@test.com", Password = "Password@123!" }));
        Assert.Equal(400, dup.StatusCode);
    }

    [Fact]
    public async Task Login_HandlesInvalidLockedAndValidUsers()
    {
        using var harness = new IdentityTestHarness();
        var user = await harness.CreateUserAsync("alice@test.com", "Password@123!", roles: "Buyer");
        var controller = CreateController(harness);

        Assert.Equal(401, ActionResultHelper.Unwrap(await controller.Login(new LoginDto { Email = "missing@test.com", Password = "Password@123!" })).StatusCode);
        Assert.Equal(401, ActionResultHelper.Unwrap(await controller.Login(new LoginDto { Email = "alice@test.com", Password = "Wrong@123!" })).StatusCode);

        await harness.UserManager.SetLockoutEnabledAsync(user, true);
        await harness.UserManager.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddHours(1));
        Assert.Equal(401, ActionResultHelper.Unwrap(await controller.Login(new LoginDto { Email = "alice@test.com", Password = "Password@123!" })).StatusCode);

        await harness.UserManager.SetLockoutEndDateAsync(user, null);
        var okNoRemember = ActionResultHelper.Unwrap(await controller.Login(new LoginDto { Email = "alice@test.com", Password = "Password@123!", RememberMe = false }));
        Assert.Equal(200, okNoRemember.StatusCode);
        Assert.Equal(System.Text.Json.JsonValueKind.Null, JsonBody.ToElement(okNoRemember.Body).GetProperty("data").GetProperty("refreshToken").ValueKind);

        var okRemember = ActionResultHelper.Unwrap(await controller.Login(new LoginDto { Email = "alice@test.com", Password = "Password@123!", RememberMe = true }));
        Assert.Equal(200, okRemember.StatusCode);
        Assert.Single(await harness.Db.RefreshTokens.ToListAsync());
    }

    [Fact]
    public async Task GoogleLogin_MissingOrInvalidCredential_ReturnsErrorOffline()
    {
        using var harness = new IdentityTestHarness();
        var controller = CreateController(harness);

        Assert.Equal(400, ActionResultHelper.Unwrap(await controller.GoogleLogin(new GoogleLoginDto { Credential = "" })).StatusCode);
        Assert.Equal(401, ActionResultHelper.Unwrap(await controller.GoogleLogin(new GoogleLoginDto { Credential = "not-a-valid-google-jwt" })).StatusCode);
    }

    [Fact]
    public void TestToken_ExtractsAndReturnsUserClaims()
    {
        using var harness = new IdentityTestHarness();
        var controller = CreateController(harness);
        ControllerTestHelper.SetUser(controller, "u-1", "u1@test.com", "Buyer");

        var (statusCode, body) = ActionResultHelper.Unwrap(controller.TestToken());

        Assert.Equal(200, statusCode);
        var data = JsonBody.ToElement(body).GetProperty("data");
        Assert.Equal("u-1", data.GetProperty("userId").GetString());
        Assert.Equal("u1@test.com", data.GetProperty("email").GetString());
        Assert.Equal("Buyer", data.GetProperty("role").GetString());
    }

    [Fact]
    public async Task Me_HandlesEmptyMissingAndValidUser()
    {
        using var harness = new IdentityTestHarness();
        var user = await harness.CreateUserAsync("me@test.com", roles: "Seller");
        harness.Db.UserProfiles.Add(new UserProfile { UserId = user.Id, FullName = "Me User", IsProfileSetupCompleted = true });
        await harness.Db.SaveChangesAsync();
        var controller = CreateController(harness);

        ControllerTestHelper.SetUser(controller, "");
        Assert.Equal(401, ActionResultHelper.Unwrap(await controller.Me()).StatusCode);

        ControllerTestHelper.SetUser(controller, "missing-id");
        Assert.Equal(401, ActionResultHelper.Unwrap(await controller.Me()).StatusCode);

        ControllerTestHelper.SetUser(controller, user.Id, "me@test.com", "Seller");
        var ok = ActionResultHelper.Unwrap(await controller.Me());
        Assert.Equal(200, ok.StatusCode);
        var data = JsonBody.ToElement(ok.Body).GetProperty("data");
        Assert.Equal("me@test.com", data.GetProperty("account").GetProperty("email").GetString());
        Assert.Equal("Me User", data.GetProperty("profile").GetProperty("fullName").GetString());
    }

    [Fact]
    public async Task UpdateMe_UpdatesProfileUploadsNidAndSetsPhone()
    {
        using var harness = new IdentityTestHarness();
        var user = await harness.CreateUserAsync("upd@test.com");
        var profile = new UserProfile { UserId = user.Id, FullName = "Old Name" };
        harness.Db.UserProfiles.Add(profile);
        await harness.Db.SaveChangesAsync();

        var imageMock = new Mock<IImageUploadService>();
        imageMock.Setup(x => x.UploadImageAsync(It.IsAny<IFormFile>())).ReturnsAsync((IFormFile f) => $"/uploads/{f.FileName}");
        var controller = CreateController(harness, imageMock);

        ControllerTestHelper.SetUser(controller, "");
        Assert.Equal(401, ActionResultHelper.Unwrap(await controller.UpdateMe(new UpdateProfileDto())).StatusCode);

        ControllerTestHelper.SetUser(controller, "no-profile");
        Assert.Equal(404, ActionResultHelper.Unwrap(await controller.UpdateMe(new UpdateProfileDto())).StatusCode);

        ControllerTestHelper.SetUser(controller, user.Id);
        var ok = ActionResultHelper.Unwrap(await controller.UpdateMe(new UpdateProfileDto
        {
            FullName = "New Name",
            Address = "123 St",
            City = "Dhaka",
            PhoneNumber = "01700000000",
            NationalIdNumber = "123456",
            NationalIdFrontImage = TestFiles.CreateFile("front.jpg"),
            NationalIdBackImage = TestFiles.CreateFile("back.jpg")
        }));

        Assert.Equal(200, ok.StatusCode);
        var updated = await harness.Db.UserProfiles.FindAsync(profile.Id);
        Assert.Equal("New Name", updated!.FullName);
        Assert.Equal("/uploads/front.jpg", updated.NationalIdFrontImageUrl);
        Assert.Equal("/uploads/back.jpg", updated.NationalIdBackImageUrl);
        Assert.Equal("01700000000", (await harness.UserManager.FindByIdAsync(user.Id))!.PhoneNumber);
    }

    [Fact]
    public async Task ChangePassword_ValidatesAndUpdatesPassword()
    {
        using var harness = new IdentityTestHarness();
        var user = await harness.CreateUserAsync("cp@test.com", "OldPass@123!");
        var controller = CreateController(harness);

        ControllerTestHelper.SetUser(controller, "");
        Assert.Equal(401, ActionResultHelper.Unwrap(await controller.ChangePassword(new ChangePasswordDto())).StatusCode);

        ControllerTestHelper.SetUser(controller, "missing");
        Assert.Equal(404, ActionResultHelper.Unwrap(await controller.ChangePassword(new ChangePasswordDto())).StatusCode);

        ControllerTestHelper.SetUser(controller, user.Id);
        Assert.Equal(400, ActionResultHelper.Unwrap(await controller.ChangePassword(new ChangePasswordDto { CurrentPassword = "Wrong@123!", NewPassword = "NewPass@123!" })).StatusCode);

        var ok = ActionResultHelper.Unwrap(await controller.ChangePassword(new ChangePasswordDto { CurrentPassword = "OldPass@123!", NewPassword = "NewPass@123!" }));
        Assert.Equal(200, ok.StatusCode);
        Assert.True(await harness.UserManager.CheckPasswordAsync(user, "NewPass@123!"));
    }

    [Fact]
    public async Task Refresh_RotatesActiveTokenRejectsReplayAndRejectsExpired()
    {
        using var harness = new IdentityTestHarness();
        var user = await harness.CreateUserAsync("ref@test.com", roles: "Buyer");
        var active = new RefreshToken { Token = "valid-rt", UserId = user.Id, ExpiresAt = DateTime.UtcNow.AddDays(10), IsActive = true };
        var inactive = new RefreshToken { Token = "dead-rt", UserId = user.Id, ExpiresAt = DateTime.UtcNow.AddDays(-1), IsActive = false };
        var expiredButActive = new RefreshToken { Token = "exp-rt", UserId = user.Id, ExpiresAt = DateTime.UtcNow.AddMinutes(-1), IsActive = true };
        var revokedButActive = new RefreshToken { Token = "rev-rt", UserId = user.Id, ExpiresAt = DateTime.UtcNow.AddDays(5), IsActive = true, IsRevoked = true };
        harness.Db.RefreshTokens.AddRange(active, inactive, expiredButActive, revokedButActive);
        await harness.Db.SaveChangesAsync();
        var controller = CreateController(harness);

        Assert.Equal(401, ActionResultHelper.Unwrap(await controller.Refresh(new RefreshTokenDto { RefreshToken = "missing" })).StatusCode);
        Assert.Equal(401, ActionResultHelper.Unwrap(await controller.Refresh(new RefreshTokenDto { RefreshToken = "dead-rt" })).StatusCode);
        Assert.Equal(401, ActionResultHelper.Unwrap(await controller.Refresh(new RefreshTokenDto { RefreshToken = "exp-rt" })).StatusCode);
        Assert.Equal(401, ActionResultHelper.Unwrap(await controller.Refresh(new RefreshTokenDto { RefreshToken = "rev-rt" })).StatusCode);

        var ok = ActionResultHelper.Unwrap(await controller.Refresh(new RefreshTokenDto { RefreshToken = "valid-rt" }));
        Assert.Equal(200, ok.StatusCode);

        var rotated = await harness.Db.RefreshTokens.FindAsync(active.Id);
        Assert.True(rotated!.IsRevoked);
        Assert.False(rotated.IsActive);

        // Immediate replay of rotated token must fail
        Assert.Equal(401, ActionResultHelper.Unwrap(await controller.Refresh(new RefreshTokenDto { RefreshToken = "valid-rt" })).StatusCode);
        Assert.Equal(5, await harness.Db.RefreshTokens.CountAsync());
    }

    [Fact]
    public async Task UpdateMe_WithInvalidImage_ReturnsBadRequest()
    {
        using var harness = new IdentityTestHarness();
        var user = await harness.CreateUserAsync("badimg@test.com");
        harness.Db.UserProfiles.Add(new UserProfile { UserId = user.Id, FullName = "User" });
        await harness.Db.SaveChangesAsync();

        var imageMock = new Mock<IImageUploadService>();
        imageMock.Setup(x => x.UploadImageAsync(It.IsAny<IFormFile>())).ThrowsAsync(new ArgumentException("Invalid image format."));
        var controller = CreateController(harness, imageMock);
        ControllerTestHelper.SetUser(controller, user.Id);

        var (statusCode, _) = ActionResultHelper.Unwrap(await controller.UpdateMe(new UpdateProfileDto
        {
            FullName = "User",
            NationalIdFrontImage = TestFiles.CreateFile("bad.exe")
        }));

        Assert.Equal(400, statusCode);
    }

    [Fact]
    public async Task Logout_ValidatesAndRevokesToken()
    {
        using var harness = new IdentityTestHarness();
        var token = new RefreshToken { Token = "rt-1", UserId = "u1", ExpiresAt = DateTime.UtcNow.AddDays(5), IsActive = true };
        harness.Db.RefreshTokens.Add(token);
        await harness.Db.SaveChangesAsync();
        var controller = CreateController(harness);

        ControllerTestHelper.SetUser(controller, "");
        Assert.Equal(401, ActionResultHelper.Unwrap(await controller.Logout(new LogoutDto { RefreshToken = "rt-1" })).StatusCode);

        ControllerTestHelper.SetUser(controller, "u1");
        Assert.Equal(400, ActionResultHelper.Unwrap(await controller.Logout(new LogoutDto { RefreshToken = null! })).StatusCode);

        var ok = ActionResultHelper.Unwrap(await controller.Logout(new LogoutDto { RefreshToken = "rt-1" }));
        Assert.Equal(200, ok.StatusCode);
        var updated = await harness.Db.RefreshTokens.FindAsync(token.Id);
        Assert.True(updated!.IsRevoked);
        Assert.False(updated.IsActive);
    }
}
