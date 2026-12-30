using Microsoft.AspNetCore.Mvc;
using Moq;
using ProductAuction.API.Common;
using ProductAuction.API.Controllers;
using ProductAuction.API.DTOs.Common;
using ProductAuction.API.DTOs.Wallet;
using ProductAuction.API.Services.Interfaces;
using ProductAuction.API.Tests.Infrastructure;

namespace ProductAuction.API.Tests.Controllers;

public class WalletControllerTests
{
    private readonly Mock<IWalletService> _serviceMock = new();
    private readonly WalletController _controller;

    public WalletControllerTests()
    {
        _controller = new WalletController(_serviceMock.Object);
        ControllerTestHelper.SetUser(_controller, "user-1", "u@test.com", "Buyer");
    }

    [Fact]
    public async Task GetMyWallet_ForwardsUserId()
    {
        _serviceMock.Setup(s => s.GetMyWalletAsync("user-1")).ReturnsAsync(ServiceResult.Ok(new { balance = 100m }));

        var res = Assert.IsType<ObjectResult>(await _controller.GetMyWallet());
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.GetMyWalletAsync("user-1"), Times.Once);
    }

    [Fact]
    public async Task CreateDepositRequest_ForwardsUserIdAndDto()
    {
        var dto = new CreateDepositRequestDto { Method = "Bank", Amount = 500m, TransactionReference = "REF1" };
        _serviceMock.Setup(s => s.CreateDepositRequestAsync("user-1", dto)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.CreateDepositRequest(dto));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.CreateDepositRequestAsync("user-1", dto), Times.Once);
    }

    [Fact]
    public async Task GetMyDepositRequests_ForwardsUserIdAndQuery()
    {
        var q = new PaginationQueryDto { Filter = "Approved" };
        _serviceMock.Setup(s => s.GetMyDepositRequestsAsync("user-1", q)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.GetMyDepositRequests(q));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.GetMyDepositRequestsAsync("user-1", q), Times.Once);
    }

    [Fact]
    public async Task GetMyTransactions_ForwardsUserIdAndQuery()
    {
        var q = new PaginationQueryDto { Filter = "Credit" };
        _serviceMock.Setup(s => s.GetMyTransactionsAsync("user-1", q)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.GetMyTransactions(q));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.GetMyTransactionsAsync("user-1", q), Times.Once);
    }

    [Fact]
    public async Task GetMyReservations_ForwardsUserIdAndQuery()
    {
        var q = new PaginationQueryDto { Filter = "Reserved" };
        _serviceMock.Setup(s => s.GetMyReservationsAsync("user-1", q)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.GetMyReservations(q));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.GetMyReservationsAsync("user-1", q), Times.Once);
    }
}
