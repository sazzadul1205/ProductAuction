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

public class DispatchOverdueBackgroundServiceTests
{
    [Fact]
    public async Task ExecuteAsync_MarksOnlyPastDeadlineAwaitingDispatchDeliveriesAsOverdue()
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
            db.DeliveryRecords.AddRange(
                new DeliveryRecord { SaleId = 1, Status = DeliveryStatus.AwaitingDispatch, DispatchDeadline = now.AddMinutes(-10) },
                new DeliveryRecord { SaleId = 2, Status = DeliveryStatus.AwaitingDispatch, DispatchDeadline = now.AddHours(2) },
                new DeliveryRecord { SaleId = 3, Status = DeliveryStatus.Dispatched, DispatchDeadline = now.AddDays(-1) });
            await db.SaveChangesAsync();
        }

        var scopeFactory = new SignalingScopeFactory(provider.GetRequiredService<IServiceScopeFactory>());
        var worker = new DispatchOverdueBackgroundService(scopeFactory, NullLogger<DispatchOverdueBackgroundService>.Instance);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await worker.StartAsync(cts.Token);
        await scopeFactory.FirstCycleCompleted.WaitAsync(cts.Token);
        cts.Cancel();
        await worker.StopAsync(CancellationToken.None);

        using var verifyScope = provider.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var deliveries = await verifyDb.DeliveryRecords.OrderBy(d => d.SaleId).ToListAsync();
        Assert.Equal(DeliveryStatus.DispatchOverdue, deliveries[0].Status);
        Assert.Equal(DeliveryStatus.AwaitingDispatch, deliveries[1].Status);
        Assert.Equal(DeliveryStatus.Dispatched, deliveries[2].Status);
    }
}
