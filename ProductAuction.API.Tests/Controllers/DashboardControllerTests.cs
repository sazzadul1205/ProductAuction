using Microsoft.AspNetCore.Mvc;
using Moq;
using ProductAuction.API.Common;
using ProductAuction.API.Controllers;
using ProductAuction.API.Services.Interfaces;

namespace ProductAuction.API.Tests.Controllers;

public class DashboardControllerTests
{
    [Theory]
    [InlineData("7days")]
    [InlineData("30days")]
    public async Task AdminAnalytics_ForwardsPeriod(string period)
    {
        var serviceMock = new Mock<IDashboardService>();
        serviceMock.Setup(s => s.AdminAnalyticsAsync(period)).ReturnsAsync(ServiceResult.Ok(new { period }));
        var controller = new DashboardController(serviceMock.Object);

        var res = Assert.IsType<ObjectResult>(await controller.AdminAnalytics(period));
        Assert.Equal(200, res.StatusCode);
        serviceMock.Verify(s => s.AdminAnalyticsAsync(period), Times.Once);
    }
}
