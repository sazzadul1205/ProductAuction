using Microsoft.AspNetCore.Mvc;
using Moq;
using ProductAuction.API.Common;
using ProductAuction.API.Controllers;
using ProductAuction.API.DTOs.Auth;
using ProductAuction.API.DTOs.Profile;
using ProductAuction.API.Services.Interfaces;
using ProductAuction.API.Tests.Infrastructure;

namespace ProductAuction.API.Tests.Controllers;

public class AuthControllerTests
{
    private readonly Mock<IAuthService> _serviceMock = new();
    private readonly AuthController _controller;

    public AuthControllerTests()
    {
        _controller = new AuthController(_serviceMock.Object);
        ControllerTestHelper.SetUser(_controller, "u-1", "u1@test.com", "Buyer");
    }

    [Fact]
    public async Task Register_WithInvalidModelState_Returns400WithoutCallingService()
    {
        _controller.ModelState.AddModelError("Email", "Required");

        var res = Assert.IsType<BadRequestObjectResult>(await _controller.Register(new RegisterDto()));
        Assert.Equal(400, res.StatusCode);
        _serviceMock.Verify(s => s.RegisterAsync(It.IsAny<RegisterDto>()), Times.Never);
    }

    [Fact]
    public async Task Register_WithValidModelState_ForwardsDto()
    {
        var dto = new RegisterDto { Email = "a@b.com", Password = "Password@123!" };
        _serviceMock.Setup(s => s.RegisterAsync(dto)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.Register(dto));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.RegisterAsync(dto), Times.Once);
    }

    [Fact]
    public async Task Login_ForwardsDtoAndPropagatesUnauthorized()
    {
        var dto = new LoginDto { Email = "a@b.com", Password = "bad" };
        _serviceMock.Setup(s => s.LoginAsync(dto)).ReturnsAsync(ServiceResult.Unauthorized(new { err = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.Login(dto));
        Assert.Equal(401, res.StatusCode);
        _serviceMock.Verify(s => s.LoginAsync(dto), Times.Once);
    }

    [Fact]
    public async Task GoogleLogin_ForwardsDto()
    {
        var dto = new GoogleLoginDto { Credential = "cred" };
        _serviceMock.Setup(s => s.GoogleLoginAsync(dto)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.GoogleLogin(dto));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.GoogleLoginAsync(dto), Times.Once);
    }

    [Fact]
    public void TestToken_ExtractsClaimsAndForwardsToService()
    {
        _serviceMock.Setup(s => s.TestToken("u-1", "u1@test.com", "Buyer")).Returns(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(_controller.TestToken());
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.TestToken("u-1", "u1@test.com", "Buyer"), Times.Once);
    }

    [Fact]
    public async Task Me_ForwardsUserId()
    {
        _serviceMock.Setup(s => s.MeAsync("u-1")).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.Me());
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.MeAsync("u-1"), Times.Once);
    }

    [Fact]
    public async Task UpdateMe_ForwardsUserIdAndDto()
    {
        var dto = new UpdateProfileDto { FullName = "Updated" };
        _serviceMock.Setup(s => s.UpdateMeAsync("u-1", dto)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.UpdateMe(dto));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.UpdateMeAsync("u-1", dto), Times.Once);
    }

    [Fact]
    public async Task ChangePassword_ForwardsUserIdAndDto()
    {
        var dto = new ChangePasswordDto { CurrentPassword = "old", NewPassword = "new" };
        _serviceMock.Setup(s => s.ChangePasswordAsync("u-1", dto)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.ChangePassword(dto));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.ChangePasswordAsync("u-1", dto), Times.Once);
    }

    [Fact]
    public async Task Refresh_ForwardsDto()
    {
        var dto = new RefreshTokenDto { RefreshToken = "rt" };
        _serviceMock.Setup(s => s.RefreshAsync(dto)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.Refresh(dto));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.RefreshAsync(dto), Times.Once);
    }

    [Fact]
    public async Task Logout_ForwardsUserIdAndDto()
    {
        var dto = new LogoutDto { RefreshToken = "rt" };
        _serviceMock.Setup(s => s.LogoutAsync("u-1", dto)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.Logout(dto));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.LogoutAsync("u-1", dto), Times.Once);
    }
}
