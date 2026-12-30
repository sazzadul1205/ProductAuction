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

public class AuctionResultBackgroundServiceTests
{
    [Fact]
    public async Task ExecuteAsync_FinalizesNoWinnerAndSoldAuctionsCorrectly()
    {
        var dbName = Guid.NewGuid().ToString();
        var services = new ServiceCollection();
        services.AddDbContext<AppDbContext>(o =>
            o.UseInMemoryDatabase(dbName)
             .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)));
        using var provider = services.BuildServiceProvider();

        int noWinnerAuctionId, soldAuctionId, pNoWinnerId, pSoldId, sellerWalletId, winnerWalletId, loserWalletId;
        using (var seedScope = provider.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<AppDbContext>();
            var cat = new Category { Name = "Electronics" };
            db.Categories.Add(cat);
            await db.SaveChangesAsync();

            var pNoWinner = new Product { SellerId = "seller1", CategoryId = cat.Id, Title = "NoBid", Description = "d", Condition = "New", StartingPrice = 500m, BuyoutPrice = 1000m, Status = ProductStatus.Available };
            var pSold = new Product { SellerId = "seller1", CategoryId = cat.Id, Title = "HasBids", Description = "d", Condition = "New", StartingPrice = 1000m, BuyoutPrice = 2000m, Status = ProductStatus.Available };
            db.Products.AddRange(pNoWinner, pSold);
            await db.SaveChangesAsync();
            pNoWinnerId = pNoWinner.Id;
            pSoldId = pSold.Id;

            var sellerWallet = new Wallet { UserId = "seller1", Balance = 1000m, ReservedBalance = 125m };
            var winnerWallet = new Wallet { UserId = "winner", Balance = 2000m, ReservedBalance = 250m };
            var loserWallet = new Wallet { UserId = "loser", Balance = 2000m, ReservedBalance = 250m };
            db.Wallets.AddRange(sellerWallet, winnerWallet, loserWallet);
            await db.SaveChangesAsync();
            sellerWalletId = sellerWallet.Id;
            winnerWalletId = winnerWallet.Id;
            loserWalletId = loserWallet.Id;

            var now = DateTime.UtcNow;
            var aNoWinner = new Auction { ProductId = pNoWinner.Id, SellerId = "seller1", Status = AuctionStatus.Active, StartTime = now.AddHours(-2), EndTime = now.AddMinutes(-1) };
            var aSold = new Auction { ProductId = pSold.Id, SellerId = "seller1", Status = AuctionStatus.Active, StartTime = now.AddHours(-2), EndTime = now.AddMinutes(-1) };
            db.Auctions.AddRange(aNoWinner, aSold);
            await db.SaveChangesAsync();
            noWinnerAuctionId = aNoWinner.Id;
            soldAuctionId = aSold.Id;

            db.WalletReservations.AddRange(
                new WalletReservation { WalletId = sellerWallet.Id, ProductId = pNoWinner.Id, Type = ReservationType.SellerDeposit, Amount = 125m, Status = ReservationStatus.Reserved },
                new WalletReservation { WalletId = winnerWallet.Id, ProductId = pSold.Id, AuctionId = aSold.Id, Type = ReservationType.BuyerFunds, Amount = 250m, Status = ReservationStatus.Reserved },
                new WalletReservation { WalletId = loserWallet.Id, ProductId = pSold.Id, AuctionId = aSold.Id, Type = ReservationType.BuyerFunds, Amount = 250m, Status = ReservationStatus.Reserved });
            db.Bids.AddRange(
                new Bid { AuctionId = aSold.Id, BidderId = "loser", Amount = 1200m, PlacedAt = now.AddMinutes(-30) },
                new Bid { AuctionId = aSold.Id, BidderId = "winner", Amount = 1500m, PlacedAt = now.AddMinutes(-20) });
            await db.SaveChangesAsync();
        }

        var scopeFactory = new SignalingScopeFactory(provider.GetRequiredService<IServiceScopeFactory>());
        var worker = new AuctionResultBackgroundService(scopeFactory, NullLogger<AuctionResultBackgroundService>.Instance);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await worker.StartAsync(cts.Token);
        await scopeFactory.FirstCycleCompleted.WaitAsync(cts.Token);
        cts.Cancel();
        await worker.StopAsync(CancellationToken.None);

        using var verifyScope = provider.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();

        var aNoWin = await verifyDb.Auctions.FindAsync(noWinnerAuctionId);
        Assert.Equal(AuctionStatus.Completed, aNoWin!.Status);
        Assert.Equal(AuctionResult.NoWinner, aNoWin.Result);
        Assert.Null(aNoWin.WinnerId);
        Assert.Equal(ProductStatus.Available, (await verifyDb.Products.FindAsync(pNoWinnerId))!.Status);
        Assert.Equal(0m, (await verifyDb.Wallets.FindAsync(sellerWalletId))!.ReservedBalance);

        var aWin = await verifyDb.Auctions.FindAsync(soldAuctionId);
        Assert.Equal(AuctionStatus.Completed, aWin!.Status);
        Assert.Equal(AuctionResult.Sold, aWin.Result);
        Assert.Equal("winner", aWin.WinnerId);
        Assert.Equal(1500m, aWin.CurrentHighestBid);
        Assert.Equal(ProductStatus.Unavailable, (await verifyDb.Products.FindAsync(pSoldId))!.Status);

        var sale = await verifyDb.Sales.SingleAsync(s => s.AuctionId == soldAuctionId);
        Assert.Equal("winner", sale.BuyerId);
        Assert.Equal(1500m, sale.FinalAmount);
        Assert.Equal(150m, sale.CommissionAmount);
        Assert.Equal(1350m, sale.SellerProceeds);
        Assert.Equal(SaleStatus.AwaitingPayment, sale.Status);

        // loser released, winner kept
        Assert.Equal(0m, (await verifyDb.Wallets.FindAsync(loserWalletId))!.ReservedBalance);
        Assert.Equal(250m, (await verifyDb.Wallets.FindAsync(winnerWalletId))!.ReservedBalance);
    }
}
