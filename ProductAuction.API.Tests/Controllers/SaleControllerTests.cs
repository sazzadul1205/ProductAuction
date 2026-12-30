using Microsoft.AspNetCore.Mvc;
using Moq;
using ProductAuction.API.Common;
using ProductAuction.API.Controllers;
using ProductAuction.API.DTOs.Common;
using ProductAuction.API.DTOs.Sale;
using ProductAuction.API.Services.Interfaces;
using ProductAuction.API.Tests.Infrastructure;

namespace ProductAuction.API.Tests.Controllers;

public class SaleControllerTests
{
    private readonly Mock<ISaleService> _serviceMock = new();
    private readonly SaleController _controller;

    public SaleControllerTests()
    {
        _controller = new SaleController(_serviceMock.Object);
        ControllerTestHelper.SetUser(_controller, "user-1", "u@test.com", "Buyer");
    }

    [Fact]
    public async Task GetSales_ForwardsQuery()
    {
        var q = new SalesQueryDto { Filter = "Completed" };
        _serviceMock.Setup(s => s.GetSalesAsync(q)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.GetSales(q));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.GetSalesAsync(q), Times.Once);
    }

    [Fact]
    public async Task GetMySales_ForwardsUserIdAndQuery()
    {
        var q = new PaginationQueryDto { Page = 1 };
        _serviceMock.Setup(s => s.GetMySalesAsync("user-1", q)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.GetMySales(q));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.GetMySalesAsync("user-1", q), Times.Once);
    }

    [Fact]
    public async Task PayForSale_ForwardsIdAndUserId()
    {
        _serviceMock.Setup(s => s.PayForSaleAsync(6, "user-1")).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.PayForSale(6));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.PayForSaleAsync(6, "user-1"), Times.Once);
    }

    [Fact]
    public async Task DispatchSale_HandlesForbidAndObjectResult()
    {
        var dto = new DispatchSaleDto { DispatchInfo = "Courier" };
        _serviceMock.Setup(s => s.DispatchSaleAsync(6, "user-1", dto)).ReturnsAsync(ServiceResult.Forbidden(noBody: true));
        Assert.IsType<ForbidResult>(await _controller.DispatchSale(6, dto));

        _serviceMock.Setup(s => s.DispatchSaleAsync(6, "user-1", dto)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));
        var res = Assert.IsType<ObjectResult>(await _controller.DispatchSale(6, dto));
        Assert.Equal(200, res.StatusCode);
    }

    [Fact]
    public async Task ReportNonDelivery_HandlesForbidAndObjectResult()
    {
        _serviceMock.Setup(s => s.ReportNonDeliveryAsync(6, "user-1")).ReturnsAsync(ServiceResult.Forbidden(noBody: true));
        Assert.IsType<ForbidResult>(await _controller.ReportNonDelivery(6));

        _serviceMock.Setup(s => s.ReportNonDeliveryAsync(6, "user-1")).ReturnsAsync(ServiceResult.Ok(new { ok = true }));
        var res = Assert.IsType<ObjectResult>(await _controller.ReportNonDelivery(6));
        Assert.Equal(200, res.StatusCode);
    }

    [Fact]
    public async Task ConfirmReceipt_HandlesForbidAndObjectResult()
    {
        var dto = new ConfirmReceiptDto { ReceiptNotes = "Good" };
        _serviceMock.Setup(s => s.ConfirmReceiptAsync(6, "user-1", dto)).ReturnsAsync(ServiceResult.Forbidden(noBody: true));
        Assert.IsType<ForbidResult>(await _controller.ConfirmReceipt(6, dto));

        _serviceMock.Setup(s => s.ConfirmReceiptAsync(6, "user-1", dto)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));
        var res = Assert.IsType<ObjectResult>(await _controller.ConfirmReceipt(6, dto));
        Assert.Equal(200, res.StatusCode);
    }
}
