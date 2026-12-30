using Microsoft.AspNetCore.Mvc;
using Moq;
using ProductAuction.API.Common;
using ProductAuction.API.Controllers;
using ProductAuction.API.DTOs.Auction;
using ProductAuction.API.DTOs.Common;
using ProductAuction.API.Services.Interfaces;
using ProductAuction.API.Tests.Infrastructure;

namespace ProductAuction.API.Tests.Controllers;

public class AuctionControllerTests
{
    private readonly Mock<IAuctionService> _serviceMock = new();
    private readonly AuctionController _controller;

    public AuctionControllerTests()
    {
        _controller = new AuctionController(_serviceMock.Object);
        ControllerTestHelper.SetUser(_controller, "seller-1", "s@test.com", "Seller");
    }

    [Fact]
    public async Task GetAuctions_ForwardsQuery()
    {
        var q = new PaginationQueryDto { Filter = "Live" };
        _serviceMock.Setup(s => s.GetAuctionsAsync(q)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.GetAuctions(q));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.GetAuctionsAsync(q), Times.Once);
    }

    [Fact]
    public async Task GetHomeAuctions_ForwardsSearchAndCategoryId()
    {
        _serviceMock.Setup(s => s.GetHomeAuctionsAsync("cam", 3)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.GetHomeAuctions("cam", 3));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.GetHomeAuctionsAsync("cam", 3), Times.Once);
    }

    [Fact]
    public async Task GetAuctionById_ForwardsId()
    {
        _serviceMock.Setup(s => s.GetAuctionByIdAsync(10)).ReturnsAsync(ServiceResult.NotFound(new { err = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.GetAuctionById(10));
        Assert.Equal(404, res.StatusCode);
    }

    [Fact]
    public async Task GetAuctionByIdForSeller_ForwardsIdAndUserId()
    {
        _serviceMock.Setup(s => s.GetAuctionByIdForSellerAsync(10, "seller-1")).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.GetAuctionByIdForSeller(10));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.GetAuctionByIdForSellerAsync(10, "seller-1"), Times.Once);
    }

    [Fact]
    public async Task ConfigureAuction_ForwardsIdAndDto()
    {
        var dto = new UpdateAuctionScheduleDto { StartTime = DateTime.UtcNow.AddHours(1), EndTime = DateTime.UtcNow.AddHours(2) };
        _serviceMock.Setup(s => s.ConfigureAuctionAsync(10, dto)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.ConfigureAuction(10, dto));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.ConfigureAuctionAsync(10, dto), Times.Once);
    }

    [Theory]
    [InlineData("Admin", true)]
    [InlineData("Super Admin", true)]
    [InlineData("Seller", false)]
    public async Task CancelAuction_ForwardsIsAdminFlagBasedOnRole(string role, bool expectedIsAdmin)
    {
        ControllerTestHelper.SetUser(_controller, "u-1", "u@test.com", role);
        var dto = new CancelAuctionDto { Reason = "reason" };
        _serviceMock.Setup(s => s.CancelAuctionAsync(10, dto, "u-1", expectedIsAdmin)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.CancelAuction(10, dto));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.CancelAuctionAsync(10, dto, "u-1", expectedIsAdmin), Times.Once);
    }

    [Fact]
    public async Task ResetForReAuction_ForwardsProductIdAndUserId()
    {
        _serviceMock.Setup(s => s.ResetForReAuctionAsync(5, "seller-1")).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.ResetForReAuction(5));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.ResetForReAuctionAsync(5, "seller-1"), Times.Once);
    }
}
