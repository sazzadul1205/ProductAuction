using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using ProductAuction.API.Data;
using ProductAuction.API.Models;
using ProductAuction.API.Services.Background;
using ProductAuction.API.Tests.Infrastructure;

namespace ProductAuction.API.Tests.Background;

public class RefreshTokenCleanupBackgroundServiceTests
{
    [Fact]
    public async Task ExecuteAsync_DeactivatesExpiredAndRevokedTokensAndKeepsValid()
    {
        var dbName = Guid.NewGuid().ToString();
        var services = new ServiceCollection();
        services.AddDbContext<AppDbContext>(o =>
            o.UseInMemoryDatabase(dbName)
             .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)));
        using var provider = services.BuildServiceProvider();

        using (var seedScope = provider.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<AppDbContext>();
            var now = DateTime.UtcNow;
            db.RefreshTokens.AddRange(
                new RefreshToken { Token = "expired", UserId = "u1", ExpiresAt = now.AddMinutes(-5), IsActive = true, IsExpired = false, IsRevoked = false },
                new RefreshToken { Token = "revoked", UserId = "u1", ExpiresAt = now.AddDays(5), IsActive = true, IsExpired = false, IsRevoked = true },
                new RefreshToken { Token = "valid", UserId = "u1", ExpiresAt = now.AddDays(5), IsActive = true, IsExpired = false, IsRevoked = false });
            await db.SaveChangesAsync();
        }

        var scopeFactory = new SignalingScopeFactory(provider.GetRequiredService<IServiceScopeFactory>());
        var worker = new RefreshTokenCleanupBackgroundService(scopeFactory, NullLogger<RefreshTokenCleanupBackgroundService>.Instance);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await worker.StartAsync(cts.Token);
        await scopeFactory.FirstCycleCompleted.WaitAsync(cts.Token);
        cts.Cancel();
        await worker.StopAsync(CancellationToken.None);

        using var verifyScope = provider.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var expired = await verifyDb.RefreshTokens.SingleAsync(t => t.Token == "expired");
        var revoked = await verifyDb.RefreshTokens.SingleAsync(t => t.Token == "revoked");
        var valid = await verifyDb.RefreshTokens.SingleAsync(t => t.Token == "valid");

        Assert.True(expired.IsExpired);
        Assert.False(expired.IsActive);
        Assert.False(revoked.IsActive);
        Assert.True(valid.IsActive);
        Assert.False(valid.IsExpired);
    }
}
