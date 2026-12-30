using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ProductAuction.API.DTOs.Profile;
using ProductAuction.API.Models;
using ProductAuction.API.Models.Enums;
using ProductAuction.API.Services;
using ProductAuction.API.Tests.Infrastructure;
using System.Security.Claims;

namespace ProductAuction.API.Tests.Services;

public class ProfileServiceTests
{
    private static ProfileService CreateService(IdentityTestHarness harness, Mock<IJwtTokenService>? jwtMock = null)
    {
        jwtMock ??= new Mock<IJwtTokenService>();
        jwtMock.Setup(j => j.GenerateAccessToken(It.IsAny<IEnumerable<Claim>>())).Returns("jwt-access-token");
        jwtMock.Setup(j => j.GenerateRefreshToken()).Returns("jwt-refresh-token");
        return new ProfileService(harness.Db, harness.UserManager, harness.RoleManager, jwtMock.Object, NullLogger<ProfileService>.Instance);
    }

    [Fact]
    public async Task SetupAsync_ValidatesRoleAndUserAndAlreadyCompleted()
    {
        using var harness = new IdentityTestHarness();
        await harness.EnsureRoleAsync("Buyer");
        var user = await harness.CreateUserAsync("u1@test.com");
        var service = CreateService(harness);

        var dto = new SetupProfileDto { Role = "Admin", FullName = "U1", PhoneNumber = "123", Address = "Addr", City = "City" };
        Assert.Equal(401, (await service.SetupAsync("", dto)).StatusCode);
        Assert.Equal(400, (await service.SetupAsync(user.Id, dto)).StatusCode);

        dto.Role = "Buyer";
        Assert.Equal(404, (await service.SetupAsync("missing", dto)).StatusCode);

        var ok = await service.SetupAsync(user.Id, dto);
        Assert.Equal(200, ok.StatusCode);
        Assert.NotNull(await harness.Db.Wallets.FirstOrDefaultAsync(w => w.UserId == user.Id));
        Assert.NotNull(await harness.Db.RefreshTokens.FirstOrDefaultAsync(rt => rt.UserId == user.Id && rt.Token == "jwt-refresh-token"));
        Assert.True(await harness.UserManager.IsInRoleAsync(user, "Buyer"));

        // already completed
        Assert.Equal(400, (await service.SetupAsync(user.Id, dto)).StatusCode);
    }

    [Fact]
    public async Task SubmitVerificationAsync_ValidatesMissingProfileAndIncompleteNidAndSucceeds()
    {
        using var harness = new IdentityTestHarness();
        var service = CreateService(harness);

        Assert.Equal(401, (await service.SubmitVerificationAsync(null!)).StatusCode);
        Assert.Equal(404, (await service.SubmitVerificationAsync("u1")).StatusCode);

        var profile = new UserProfile { UserId = "u1", FullName = "Test" };
        harness.Db.UserProfiles.Add(profile);
        await harness.Db.SaveChangesAsync();
        Assert.Equal(400, (await service.SubmitVerificationAsync("u1")).StatusCode);

        profile.NationalIdNumber = "1234567890";
        profile.NationalIdFrontImageUrl = "/uploads/front.jpg";
        profile.NationalIdBackImageUrl = "/uploads/back.jpg";
        await harness.Db.SaveChangesAsync();

        var ok = await service.SubmitVerificationAsync("u1");
        Assert.Equal(200, ok.StatusCode);
        Assert.Equal(VerificationStatus.PendingReview, (await harness.Db.UserProfiles.FindAsync(profile.Id))!.VerificationStatus);
    }

    [Fact]
    public async Task GetPendingVerificationProfilesAsync_ReturnsOnlyPendingReview()
    {
        using var harness = new IdentityTestHarness();
        var user = await harness.CreateUserAsync("pending@test.com", roles: "Seller");
        harness.Db.UserProfiles.AddRange(
            new UserProfile { UserId = user.Id, FullName = "Pending User", VerificationStatus = VerificationStatus.PendingReview, CreatedAt = DateTime.UtcNow },
            new UserProfile { UserId = "other", FullName = "Verified User", VerificationStatus = VerificationStatus.Verified, CreatedAt = DateTime.UtcNow });
        await harness.Db.SaveChangesAsync();

        var service = CreateService(harness);
        var result = await service.GetPendingVerificationProfilesAsync();

        Assert.Equal(200, result.StatusCode);
        var data = JsonBody.ToElement(result.Body).GetProperty("data");
        Assert.Equal(1, data.GetArrayLength());
        Assert.Equal("Pending User", data[0].GetProperty("FullName").GetString());
        Assert.Equal("Seller", data[0].GetProperty("Role").GetString());
    }

    [Fact]
    public async Task VerifyProfileAsync_HandlesValidationRejectAndApprove()
    {
        using var harness = new IdentityTestHarness();
        var p1 = new UserProfile { UserId = "u1", FullName = "U1", VerificationStatus = VerificationStatus.PendingReview };
        var p2 = new UserProfile { UserId = "u2", FullName = "U2", VerificationStatus = VerificationStatus.PendingReview };
        harness.Db.UserProfiles.AddRange(p1, p2);
        await harness.Db.SaveChangesAsync();

        var service = CreateService(harness);
        Assert.Equal(400, (await service.VerifyProfileAsync(p1.Id, new VerifyProfileDto { Status = "Invalid" }, "admin1")).StatusCode);
        Assert.Equal(400, (await service.VerifyProfileAsync(p1.Id, new VerifyProfileDto { Status = "Rejected", RejectionReason = "" }, "admin1")).StatusCode);
        Assert.Equal(404, (await service.VerifyProfileAsync(99999, new VerifyProfileDto { Status = "Verified" }, "admin1")).StatusCode);

        var rej = await service.VerifyProfileAsync(p1.Id, new VerifyProfileDto { Status = "Rejected", RejectionReason = "Unreadable ID" }, "admin1");
        Assert.Equal(200, rej.StatusCode);
        Assert.Equal(VerificationStatus.Rejected, (await harness.Db.UserProfiles.FindAsync(p1.Id))!.VerificationStatus);
        Assert.Equal("Unreadable ID", (await harness.Db.UserProfiles.FindAsync(p1.Id))!.RejectionReason);

        var app = await service.VerifyProfileAsync(p2.Id, new VerifyProfileDto { Status = "Verified" }, "admin1");
        Assert.Equal(200, app.StatusCode);
        Assert.Equal(VerificationStatus.Verified, (await harness.Db.UserProfiles.FindAsync(p2.Id))!.VerificationStatus);
        Assert.Equal("admin1", (await harness.Db.UserProfiles.FindAsync(p2.Id))!.VerifiedBy);
        Assert.Null((await harness.Db.UserProfiles.FindAsync(p2.Id))!.RejectionReason);
    }
}
