using Microsoft.Extensions.Logging.Abstractions;
using ProductAuction.API.Services;
using ProductAuction.API.Tests.Infrastructure;

namespace ProductAuction.API.Tests.Services;

public class HealthServiceTests
{
    [Fact]
    public async Task GetHealthAsync_WithInMemoryDb_ReturnsOkHealthyWithExpectedPayload()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var service = new HealthService(db, NullLogger<HealthService>.Instance);

        var before = DateTime.UtcNow.AddSeconds(-1);
        var result = await service.GetHealthAsync();
        var after = DateTime.UtcNow.AddSeconds(1);

        Assert.Equal(200, result.StatusCode);
        var json = JsonBody.ToElement(result.Body);
        Assert.Equal(200, json.GetProperty("status").GetInt32());
        Assert.Equal("OK", json.GetProperty("message").GetString());
        var data = json.GetProperty("data");
        Assert.True(data.GetProperty("healthy").GetBoolean());
        Assert.Equal("up", data.GetProperty("database").GetString());
        var serverTime = data.GetProperty("serverTime").GetDateTime();
        Assert.InRange(serverTime, before, after);
    }
}
