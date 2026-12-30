using Microsoft.AspNetCore.Mvc;
using Moq;
using ProductAuction.API.Common;
using ProductAuction.API.Controllers;
using ProductAuction.API.Services.Interfaces;

namespace ProductAuction.API.Tests.Controllers;

public class HealthControllerTests
{
    [Fact]
    public async Task GetHealth_ForwardsAndReturnsStatusCodeAndBody()
    {
        var body = new { status = 200, message = "OK" };
        var serviceMock = new Mock<IHealthService>();
        serviceMock.Setup(s => s.GetHealthAsync()).ReturnsAsync(ServiceResult.Ok(body));
        var controller = new HealthController(serviceMock.Object);

        var res = Assert.IsType<ObjectResult>(await controller.GetHealth());
        Assert.Equal(200, res.StatusCode);
        Assert.Same(body, res.Value);
        serviceMock.Verify(s => s.GetHealthAsync(), Times.Once);
    }
}
