using Microsoft.AspNetCore.Mvc;
using Moq;
using ProductAuction.API.Common;
using ProductAuction.API.Controllers;
using ProductAuction.API.DTOs.Profile;
using ProductAuction.API.Services.Interfaces;
using ProductAuction.API.Tests.Infrastructure;

namespace ProductAuction.API.Tests.Controllers;

public class ProfileControllerTests
{
    private readonly Mock<IProfileService> _serviceMock = new();
    private readonly ProfileController _controller;

    public ProfileControllerTests()
    {
        _controller = new ProfileController(_serviceMock.Object);
        ControllerTestHelper.SetUser(_controller, "user-1", "u@test.com", "Buyer");
    }

    [Fact]
    public async Task Setup_ForwardsUserIdAndDto()
    {
        var dto = new SetupProfileDto { Role = "Buyer", FullName = "Test" };
        _serviceMock.Setup(s => s.SetupAsync("user-1", dto)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.Setup(dto));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.SetupAsync("user-1", dto), Times.Once);
    }

    [Fact]
    public async Task SubmitVerification_ForwardsUserId()
    {
        _serviceMock.Setup(s => s.SubmitVerificationAsync("user-1")).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.SubmitVerification());
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.SubmitVerificationAsync("user-1"), Times.Once);
    }

    [Fact]
    public async Task GetPendingVerificationProfiles_ForwardsToService()
    {
        _serviceMock.Setup(s => s.GetPendingVerificationProfilesAsync()).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.GetPendingVerificationProfiles());
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.GetPendingVerificationProfilesAsync(), Times.Once);
    }

    [Fact]
    public async Task VerifyProfile_ForwardsIdDtoAndAdminId()
    {
        ControllerTestHelper.SetUser(_controller, "admin-1", "a@test.com", "Admin");
        var dto = new VerifyProfileDto { Status = "Verified" };
        _serviceMock.Setup(s => s.VerifyProfileAsync(12, dto, "admin-1")).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.VerifyProfile(12, dto));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.VerifyProfileAsync(12, dto, "admin-1"), Times.Once);
    }
}
