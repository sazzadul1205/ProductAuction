using Microsoft.AspNetCore.Mvc;
using Moq;
using ProductAuction.API.Common;
using ProductAuction.API.Controllers;
using ProductAuction.API.DTOs.Common;
using ProductAuction.API.DTOs.Dispute;
using ProductAuction.API.Services.Interfaces;
using ProductAuction.API.Tests.Infrastructure;

namespace ProductAuction.API.Tests.Controllers;

public class DisputeControllerTests
{
    private readonly Mock<IDisputeService> _serviceMock = new();
    private readonly DisputeController _controller;

    public DisputeControllerTests()
    {
        _controller = new DisputeController(_serviceMock.Object);
        ControllerTestHelper.SetUser(_controller, "user-1", "u@test.com", "Buyer");
    }

    [Fact]
    public async Task GetAllDisputes_ForwardsQuery()
    {
        var q = new PaginationQueryDto { Filter = "Open" };
        _serviceMock.Setup(s => s.GetAllDisputesAsync(q)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.GetAllDisputes(q));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.GetAllDisputesAsync(q), Times.Once);
    }

    [Fact]
    public async Task CreateDispute_ForwardsUserIdAndDto()
    {
        var dto = new CreateDisputeDto { SaleId = 2, Complaint = "Broken" };
        _serviceMock.Setup(s => s.CreateDisputeAsync("user-1", dto)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.CreateDispute(dto));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.CreateDisputeAsync("user-1", dto), Times.Once);
    }

    [Fact]
    public async Task GetDisputeById_ForwardsIdAndUserId()
    {
        _serviceMock.Setup(s => s.GetDisputeByIdAsync(2, "user-1")).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.GetDisputeById(2));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.GetDisputeByIdAsync(2, "user-1"), Times.Once);
    }

    [Fact]
    public async Task GetDisputeMessages_ForwardsIdAndUserId()
    {
        _serviceMock.Setup(s => s.GetDisputeMessagesAsync(2, "user-1")).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.GetDisputeMessages(2));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.GetDisputeMessagesAsync(2, "user-1"), Times.Once);
    }

    [Fact]
    public async Task SendDisputeMessage_ReturnsForbidResultWhenServiceSetsForbid()
    {
        var dto = new CreateDisputeMessageDto { Body = "hi" };
        _serviceMock.Setup(s => s.SendDisputeMessageAsync(2, "user-1", dto)).ReturnsAsync(ServiceResult.Forbidden(noBody: true));

        Assert.IsType<ForbidResult>(await _controller.SendDisputeMessage(2, dto));
    }

    [Fact]
    public async Task SendDisputeMessage_ReturnsObjectResultOtherwise()
    {
        var dto = new CreateDisputeMessageDto { Body = "hi" };
        _serviceMock.Setup(s => s.SendDisputeMessageAsync(2, "user-1", dto)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.SendDisputeMessage(2, dto));
        Assert.Equal(200, res.StatusCode);
    }

    [Fact]
    public async Task ResolveDispute_ForwardsIdAdminIdAndDto()
    {
        ControllerTestHelper.SetUser(_controller, "admin-9", "a@test.com", "Admin");
        var dto = new ResolveDisputeDto { FaultType = "Seller", AdminDecision = "Refund", ApplyPenalty = true };
        _serviceMock.Setup(s => s.ResolveDisputeAsync(2, "admin-9", dto)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.ResolveDispute(2, dto));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.ResolveDisputeAsync(2, "admin-9", dto), Times.Once);
    }
}
