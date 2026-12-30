using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using ProductAuction.API.Data;
using ProductAuction.API.Models;
using ProductAuction.API.Models.Enums;
using ProductAuction.API.Services.Background;
using ProductAuction.API.Tests.Infrastructure;

namespace ProductAuction.API.Tests.Background;

public class AuctionStatusBackgroundServiceTests
{
    [Fact]
    public async Task ExecuteAsync_ActivatesOnlyDueUpcomingAuctions()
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
            db.Auctions.AddRange(
                new Auction { ProductId = 1, SellerId = "s1", Status = AuctionStatus.Upcoming, StartTime = now.AddMinutes(-5), EndTime = now.AddHours(1) },
                new Auction { ProductId = 2, SellerId = "s1", Status = AuctionStatus.Upcoming, StartTime = now.AddHours(2), EndTime = now.AddHours(4) },
                new Auction { ProductId = 3, SellerId = "s1", Status = AuctionStatus.Completed, StartTime = now.AddDays(-2), EndTime = now.AddDays(-1) });
            await db.SaveChangesAsync();
        }

        var scopeFactory = new SignalingScopeFactory(provider.GetRequiredService<IServiceScopeFactory>());
        var worker = new AuctionStatusBackgroundService(scopeFactory, NullLogger<AuctionStatusBackgroundService>.Instance);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await worker.StartAsync(cts.Token);
        await scopeFactory.FirstCycleCompleted.WaitAsync(cts.Token);
        cts.Cancel();
        await worker.StopAsync(CancellationToken.None);

        using var verifyScope = provider.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var auctions = await verifyDb.Auctions.OrderBy(a => a.ProductId).ToListAsync();
        Assert.Equal(AuctionStatus.Active, auctions[0].Status);
        Assert.Equal(AuctionStatus.Upcoming, auctions[1].Status);
        Assert.Equal(AuctionStatus.Completed, auctions[2].Status);
    }
}
