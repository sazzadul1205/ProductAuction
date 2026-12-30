using Microsoft.AspNetCore.Mvc;
using Moq;
using ProductAuction.API.Common;
using ProductAuction.API.Controllers;
using ProductAuction.API.DTOs.Admin;
using ProductAuction.API.DTOs.Common;
using ProductAuction.API.DTOs.Wallet;
using ProductAuction.API.Services.Interfaces;
using ProductAuction.API.Tests.Infrastructure;

namespace ProductAuction.API.Tests.Controllers;

public class AdminControllerTests
{
    private readonly Mock<IAdminService> _serviceMock = new();
    private readonly AdminController _controller;

    public AdminControllerTests()
    {
        _controller = new AdminController(_serviceMock.Object);
        ControllerTestHelper.SetUser(_controller, "admin-1", "admin@test.com", "Admin");
    }

    [Fact]
    public async Task GetDashboard_ForwardsAndReturnsStatusCode()
    {
        var expected = new { status = 200 };
        _serviceMock.Setup(s => s.GetDashboardAsync()).ReturnsAsync(ServiceResult.Ok(expected));

        var res = Assert.IsType<ObjectResult>(await _controller.GetDashboard());
        Assert.Equal(200, res.StatusCode);
        Assert.Same(expected, res.Value);
    }

    [Theory]
    [InlineData("Super Admin", true)]
    [InlineData("Admin", false)]
    public async Task CreateAdmin_ForwardsUserIdAndIsSuperAdmin(string role, bool expectedSuper)
    {
        ControllerTestHelper.SetUser(_controller, "u-1", "u1@test.com", role);
        var dto = new CreateAdminDto { Email = "new@test.com", FullName = "New", Password = "Password@123!", Role = "Admin" };
        _serviceMock.Setup(s => s.CreateAdminAsync(dto, "u-1", expectedSuper)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.CreateAdmin(dto));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.CreateAdminAsync(dto, "u-1", expectedSuper), Times.Once);
    }

    [Theory]
    [InlineData("Super Admin", true)]
    [InlineData("Admin", false)]
    public async Task EditUser_ForwardsIdDtoUserIdAndIsSuperAdmin(string role, bool expectedSuper)
    {
        ControllerTestHelper.SetUser(_controller, "u-1", "u1@test.com", role);
        var dto = new AdminEditUserDto { Email = "e@test.com", FullName = "E", Role = "Admin" };
        _serviceMock.Setup(s => s.EditUserAsync("target-1", dto, "u-1", expectedSuper)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.EditUser("target-1", dto));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.EditUserAsync("target-1", dto, "u-1", expectedSuper), Times.Once);
    }

    [Theory]
    [InlineData("Super Admin", true)]
    [InlineData("Admin", false)]
    public async Task ResetUserPassword_ForwardsIdDtoAndIsSuperAdmin(string role, bool expectedSuper)
    {
        ControllerTestHelper.SetUser(_controller, "u-1", "u1@test.com", role);
        var dto = new AdminResetPasswordDto { NewPassword = "Password@123!" };
        _serviceMock.Setup(s => s.ResetUserPasswordAsync("target-1", dto, expectedSuper)).ReturnsAsync(ServiceResult.BadRequest(new { err = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.ResetUserPassword("target-1", dto));
        Assert.Equal(400, res.StatusCode);
        _serviceMock.Verify(s => s.ResetUserPasswordAsync("target-1", dto, expectedSuper), Times.Once);
    }

    [Fact]
    public async Task GetAllUsers_ForwardsQuery()
    {
        var q = new PaginationQueryDto { Page = 2, PageSize = 10 };
        _serviceMock.Setup(s => s.GetAllUsersAsync(q)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.GetAllUsers(q));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.GetAllUsersAsync(q), Times.Once);
    }

    [Fact]
    public async Task SetUserLock_ForwardsIdAndRequest()
    {
        var dto = new AdminUserLockDto { IsLocked = true, IsPermanent = true };
        _serviceMock.Setup(s => s.SetUserLockAsync("target-1", dto)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.SetUserLock("target-1", dto));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.SetUserLockAsync("target-1", dto), Times.Once);
    }

    [Fact]
    public async Task GetAllAuctionsForAdmin_ForwardsQuery()
    {
        var q = new PaginationQueryDto { Filter = "Active" };
        _serviceMock.Setup(s => s.GetAllAuctionsForAdminAsync(q)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.GetAllAuctionsForAdmin(q));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.GetAllAuctionsForAdminAsync(q), Times.Once);
    }

    [Fact]
    public async Task StartDisputeReview_ForwardsIdAndAdminId()
    {
        _serviceMock.Setup(s => s.StartDisputeReviewAsync(7, "admin-1")).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.StartDisputeReview(7));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.StartDisputeReviewAsync(7, "admin-1"), Times.Once);
    }

    [Fact]
    public async Task GetDepositRequests_ForwardsStatusAndPaging()
    {
        _serviceMock.Setup(s => s.GetDepositRequestsAsync("Approved", 2, 15)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.GetDepositRequests("Approved", 2, 15));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.GetDepositRequestsAsync("Approved", 2, 15), Times.Once);
    }

    [Fact]
    public async Task ReviewDepositRequest_ForwardsIdAndDto()
    {
        var dto = new ReviewDepositRequestDto { Status = "Approved" };
        _serviceMock.Setup(s => s.ReviewDepositRequestAsync(5, dto)).ReturnsAsync(ServiceResult.NotFound(new { err = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.ReviewDepositRequest(5, dto));
        Assert.Equal(404, res.StatusCode);
        _serviceMock.Verify(s => s.ReviewDepositRequestAsync(5, dto), Times.Once);
    }

    [Fact]
    public async Task GetAllTransactions_ForwardsQuery()
    {
        var q = new PaginationQueryDto { Search = "dep" };
        _serviceMock.Setup(s => s.GetAllTransactionsAsync(q)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.GetAllTransactions(q));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.GetAllTransactionsAsync(q), Times.Once);
    }

    [Fact]
    public async Task GetAllReservations_ForwardsQuery()
    {
        var q = new PaginationQueryDto { Search = "ring" };
        _serviceMock.Setup(s => s.GetAllReservationsAsync(q)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.GetAllReservations(q));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.GetAllReservationsAsync(q), Times.Once);
    }

    [Fact]
    public async Task GetPlatformWallet_ForwardsQuery()
    {
        var q = new PaginationQueryDto { Filter = "Commission" };
        _serviceMock.Setup(s => s.GetPlatformWalletAsync(q)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.GetPlatformWallet(q));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.GetPlatformWalletAsync(q), Times.Once);
    }

    [Fact]
    public async Task GetUserRoleCounts_ForwardsAndReturnsResult()
    {
        _serviceMock.Setup(s => s.GetUserRoleCountsAsync()).ReturnsAsync(ServiceResult.Ok(new { admin = 1 }));

        var res = Assert.IsType<ObjectResult>(await _controller.GetUserRoleCounts());
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.GetUserRoleCountsAsync(), Times.Once);
    }
}
