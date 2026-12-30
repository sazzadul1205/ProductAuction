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

public class PaymentOverdueBackgroundServiceTests
{
    [Fact]
    public async Task ExecuteAsync_MarksOnlyPastDeadlineAwaitingPaymentSalesAsOverdue()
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
            db.Sales.AddRange(
                new Sale { AuctionId = 1, ProductId = 1, BuyerId = "b1", SellerId = "s1", FinalAmount = 100m, CommissionAmount = 10m, SellerProceeds = 90m, Status = SaleStatus.AwaitingPayment, PaymentDeadline = now.AddMinutes(-10) },
                new Sale { AuctionId = 2, ProductId = 2, BuyerId = "b1", SellerId = "s1", FinalAmount = 100m, CommissionAmount = 10m, SellerProceeds = 90m, Status = SaleStatus.AwaitingPayment, PaymentDeadline = now.AddHours(2) },
                new Sale { AuctionId = 3, ProductId = 3, BuyerId = "b1", SellerId = "s1", FinalAmount = 100m, CommissionAmount = 10m, SellerProceeds = 90m, Status = SaleStatus.Paid, PaymentDeadline = now.AddDays(-1) });
            await db.SaveChangesAsync();
        }

        var scopeFactory = new SignalingScopeFactory(provider.GetRequiredService<IServiceScopeFactory>());
        var worker = new PaymentOverdueBackgroundService(scopeFactory, NullLogger<PaymentOverdueBackgroundService>.Instance);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await worker.StartAsync(cts.Token);
        await scopeFactory.FirstCycleCompleted.WaitAsync(cts.Token);
        cts.Cancel();
        await worker.StopAsync(CancellationToken.None);

        using var verifyScope = provider.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var sales = await verifyDb.Sales.OrderBy(s => s.AuctionId).ToListAsync();
        Assert.Equal(SaleStatus.PaymentOverdue, sales[0].Status);
        Assert.Equal(SaleStatus.AwaitingPayment, sales[1].Status);
        Assert.Equal(SaleStatus.Paid, sales[2].Status);
    }
}
