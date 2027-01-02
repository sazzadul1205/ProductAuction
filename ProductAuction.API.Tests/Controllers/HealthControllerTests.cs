using Microsoft.Extensions.Logging.Abstractions;
using ProductAuction.API.Controllers;
using ProductAuction.API.Tests.Infrastructure;

namespace ProductAuction.API.Tests.Controllers;

public class HealthControllerTests
{
    [Fact]
    public async Task GetHealth_WithInMemoryDb_ReturnsOkHealthyWithExpectedPayload()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var controller = new HealthController(db, NullLogger<HealthController>.Instance);

        var before = DateTime.UtcNow.AddSeconds(-1);
        var (statusCode, body) = ActionResultHelper.Unwrap(await controller.GetHealth());
        var after = DateTime.UtcNow.AddSeconds(1);

        Assert.Equal(200, statusCode);
        var json = JsonBody.ToElement(body);
        Assert.Equal(200, json.GetProperty("status").GetInt32());
        Assert.Equal("OK", json.GetProperty("message").GetString());
        var data = json.GetProperty("data");
        Assert.True(data.GetProperty("healthy").GetBoolean());
        Assert.Equal("up", data.GetProperty("database").GetString());
        var serverTime = data.GetProperty("serverTime").GetDateTime();
        Assert.InRange(serverTime, before, after);
    }
}
