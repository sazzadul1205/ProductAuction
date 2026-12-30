using Microsoft.AspNetCore.Mvc;
using Moq;
using ProductAuction.API.Common;
using ProductAuction.API.Controllers;
using ProductAuction.API.DTOs.Common;
using ProductAuction.API.Services.Interfaces;
using ProductAuction.API.Tests.Infrastructure;

namespace ProductAuction.API.Tests.Controllers;

public class BuyerControllerTests
{
    private readonly Mock<IBuyerService> _serviceMock = new();
    private readonly BuyerController _controller;

    public BuyerControllerTests()
    {
        _controller = new BuyerController(_serviceMock.Object);
        ControllerTestHelper.SetUser(_controller, "buyer-1", "b@test.com", "Buyer");
    }

    [Fact]
    public async Task GetDashboard_ForwardsUserId()
    {
        _serviceMock.Setup(s => s.GetDashboardAsync("buyer-1")).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.GetDashboard());
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.GetDashboardAsync("buyer-1"), Times.Once);
    }

    [Fact]
    public async Task GetMyBids_ForwardsBuyerIdAndQuery()
    {
        var q = new PaginationQueryDto { Page = 1, PageSize = 10 };
        _serviceMock.Setup(s => s.GetMyBidsAsync("buyer-1", q)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.GetMyBids(q));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.GetMyBidsAsync("buyer-1", q), Times.Once);
    }

    [Fact]
    public async Task GetWonAuctions_ForwardsBuyerIdAndQuery()
    {
        var q = new PaginationQueryDto { Filter = "Completed" };
        _serviceMock.Setup(s => s.GetWonAuctionsAsync("buyer-1", q)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.GetWonAuctions(q));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.GetWonAuctionsAsync("buyer-1", q), Times.Once);
    }
}
