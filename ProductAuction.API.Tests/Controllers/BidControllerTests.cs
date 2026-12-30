using Microsoft.AspNetCore.Mvc;
using Moq;
using ProductAuction.API.Common;
using ProductAuction.API.Controllers;
using ProductAuction.API.DTOs.Bid;
using ProductAuction.API.Services.Interfaces;
using ProductAuction.API.Tests.Infrastructure;

namespace ProductAuction.API.Tests.Controllers;

public class BidControllerTests
{
    private readonly Mock<IBidService> _serviceMock = new();
    private readonly BidController _controller;

    public BidControllerTests()
    {
        _controller = new BidController(_serviceMock.Object);
        ControllerTestHelper.SetUser(_controller, "buyer-1", "b@test.com", "Buyer");
    }

    [Fact]
    public async Task PlaceBid_ForwardsUserIdAndDto()
    {
        var dto = new PlaceBidDto { AuctionId = 3, Amount = 1500m };
        _serviceMock.Setup(s => s.PlaceBidAsync("buyer-1", dto)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.PlaceBid(dto));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.PlaceBidAsync("buyer-1", dto), Times.Once);
    }

    [Fact]
    public async Task GetAuctionBidHistory_ForwardsAuctionId()
    {
        _serviceMock.Setup(s => s.GetAuctionBidHistoryAsync(3)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.GetAuctionBidHistory(3));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.GetAuctionBidHistoryAsync(3), Times.Once);
    }

    [Fact]
    public async Task GetAuctionBidHistoryForAdmin_ForwardsAuctionId()
    {
        _serviceMock.Setup(s => s.GetAuctionBidHistoryForAdminAsync(3)).ReturnsAsync(ServiceResult.NotFound(new { err = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.GetAuctionBidHistoryForAdmin(3));
        Assert.Equal(404, res.StatusCode);
        _serviceMock.Verify(s => s.GetAuctionBidHistoryForAdminAsync(3), Times.Once);
    }

    [Fact]
    public async Task Buyout_ForwardsUserIdAndAuctionId()
    {
        _serviceMock.Setup(s => s.BuyoutAsync("buyer-1", 3)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.Buyout(3));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.BuyoutAsync("buyer-1", 3), Times.Once);
    }
}
