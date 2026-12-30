using Microsoft.AspNetCore.Mvc;
using Moq;
using ProductAuction.API.Common;
using ProductAuction.API.Controllers;
using ProductAuction.API.Services.Interfaces;
using ProductAuction.API.Tests.Infrastructure;

namespace ProductAuction.API.Tests.Controllers;

public class SellerControllerTests
{
    [Fact]
    public async Task GetDashboard_ForwardsSellerUserId()
    {
        var serviceMock = new Mock<ISellerService>();
        serviceMock.Setup(s => s.GetDashboardAsync("seller-1")).ReturnsAsync(ServiceResult.Ok(new { totalProducts = 3 }));
        var controller = new SellerController(serviceMock.Object);
        ControllerTestHelper.SetUser(controller, "seller-1", "s@test.com", "Seller");

        var res = Assert.IsType<ObjectResult>(await controller.GetDashboard());
        Assert.Equal(200, res.StatusCode);
        serviceMock.Verify(s => s.GetDashboardAsync("seller-1"), Times.Once);
    }
}
