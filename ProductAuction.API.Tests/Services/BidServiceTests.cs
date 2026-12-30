using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using ProductAuction.API.Data;
using ProductAuction.API.DTOs.Bid;
using ProductAuction.API.Models;
using ProductAuction.API.Models.Enums;
using ProductAuction.API.Services;
using ProductAuction.API.Tests.Infrastructure;

namespace ProductAuction.API.Tests.Services;

public class BidServiceTests
{
    private static BidService CreateService(AppDbContext db) => new(db, NullLogger<BidService>.Instance);

    private static async Task<(AppDbContext Db, Auction Auction, Product Product)> SeedActiveAuctionAsync(string dbName)
    {
        var db = TestDb.CreateContext(dbName);
        var category = new Category { Name = "Electronics" };
        db.Categories.Add(category);
        await db.SaveChangesAsync();

        var product = new Product
        {
            SellerId = "seller1",
            CategoryId = category.Id,
            Title = "Test Product",
            Description = "desc",
            Condition = "New",
            StartingPrice = 1000m,
            BuyoutPrice = 2000m,
            ApprovalStatus = ProductApprovalStatus.Approved,
            Status = ProductStatus.Available,
            CreatedAt = DateTime.UtcNow
        };
        db.Products.Add(product);
        await db.SaveChangesAsync();

        var auction = new Auction
        {
            ProductId = product.Id,
            SellerId = "seller1",
            Status = AuctionStatus.Active,
            StartTime = DateTime.UtcNow.AddHours(-1),
            EndTime = DateTime.UtcNow.AddHours(1),
            CurrentHighestBid = null,
            BidCount = 0
        };
        db.Auctions.Add(auction);
        await db.SaveChangesAsync();

        return (db, auction, product);
    }

    [Fact]
    public async Task PlaceBidAsync_WithNullUser_ReturnsUnauthorized()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var service = CreateService(db);
        Assert.Equal(401, (await service.PlaceBidAsync(null!, new PlaceBidDto { AuctionId = 1, Amount = 1000m })).StatusCode);
    }

    [Fact]
    public async Task PlaceBidAsync_WithMissingAuction_ReturnsNotFound()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var service = CreateService(db);
        var result = await service.PlaceBidAsync("bidder1", new PlaceBidDto { AuctionId = 99999, Amount = 1500m });
        Assert.Equal(404, result.StatusCode);
    }

    [Fact]
    public async Task PlaceBidAsync_WhenSellerBidsOwnAuction_Returns403()
    {
        var (db, auction, _) = await SeedActiveAuctionAsync(Guid.NewGuid().ToString());
        using (db)
        {
            var service = CreateService(db);
            var result = await service.PlaceBidAsync("seller1", new PlaceBidDto { AuctionId = auction.Id, Amount = 1500m });
            Assert.Equal(403, result.StatusCode);
        }
    }

    [Fact]
    public async Task PlaceBidAsync_WhenAuctionNotActiveOrEnded_ReturnsBadRequest()
    {
        var (db, auction, _) = await SeedActiveAuctionAsync(Guid.NewGuid().ToString());
        using (db)
        {
            var service = CreateService(db);
            auction.Status = AuctionStatus.Upcoming;
            await db.SaveChangesAsync();
            Assert.Equal(400, (await service.PlaceBidAsync("bidder1", new PlaceBidDto { AuctionId = auction.Id, Amount = 1500m })).StatusCode);

            auction.Status = AuctionStatus.Active;
            auction.EndTime = DateTime.UtcNow.AddMinutes(-5);
            await db.SaveChangesAsync();
            Assert.Equal(400, (await service.PlaceBidAsync("bidder1", new PlaceBidDto { AuctionId = auction.Id, Amount = 1500m })).StatusCode);
        }
    }

    [Fact]
    public async Task PlaceBidAsync_WithAmountBelowStarting_ReturnsBadRequest()
    {
        var (db, auction, _) = await SeedActiveAuctionAsync(Guid.NewGuid().ToString());
        using (db)
        {
            db.Wallets.Add(new Wallet { UserId = "bidder1", Balance = 5000m, ReservedBalance = 0m });
            await db.SaveChangesAsync();
            var service = CreateService(db);
            var result = await service.PlaceBidAsync("bidder1", new PlaceBidDto { AuctionId = auction.Id, Amount = 500m });
            Assert.Equal(400, result.StatusCode);
        }
    }

    [Fact]
    public async Task PlaceBidAsync_WithAmountAtOrAboveBuyout_ReturnsBadRequest()
    {
        var (db, auction, _) = await SeedActiveAuctionAsync(Guid.NewGuid().ToString());
        using (db)
        {
            db.Wallets.Add(new Wallet { UserId = "bidder1", Balance = 5000m, ReservedBalance = 0m });
            await db.SaveChangesAsync();
            var service = CreateService(db);
            var result = await service.PlaceBidAsync("bidder1", new PlaceBidDto { AuctionId = auction.Id, Amount = 2000m });
            Assert.Equal(400, result.StatusCode);
        }
    }

    [Fact]
    public async Task PlaceBidAsync_WithInsufficientWallet_ReturnsBadRequest()
    {
        var (db, auction, _) = await SeedActiveAuctionAsync(Guid.NewGuid().ToString());
        using (db)
        {
            db.Wallets.Add(new Wallet { UserId = "bidder1", Balance = 100m, ReservedBalance = 0m });
            await db.SaveChangesAsync();
            var service = CreateService(db);
            var result = await service.PlaceBidAsync("bidder1", new PlaceBidDto { AuctionId = auction.Id, Amount = 1500m });
            Assert.Equal(400, result.StatusCode);
        }
    }

    [Fact]
    public async Task PlaceBidAsync_WithValidBid_CreatesBidAndReserves25Percent()
    {
        var (db, auction, _) = await SeedActiveAuctionAsync(Guid.NewGuid().ToString());
        using (db)
        {
            db.Wallets.Add(new Wallet { UserId = "bidder1", Balance = 5000m, ReservedBalance = 0m });
            await db.SaveChangesAsync();
            var service = CreateService(db);
            var result = await service.PlaceBidAsync("bidder1", new PlaceBidDto { AuctionId = auction.Id, Amount = 1500m });

            Assert.Equal(200, result.StatusCode);
            var updatedAuction = await db.Auctions.FindAsync(auction.Id);
            Assert.Equal(1500m, updatedAuction!.CurrentHighestBid);
            Assert.Equal("bidder1", updatedAuction.CurrentHighestBidderId);
            Assert.Equal(1, updatedAuction.BidCount);
            var bid = await db.Bids.SingleAsync(b => b.AuctionId == auction.Id);
            Assert.Equal(1500m, bid.Amount);
            Assert.Equal("bidder1", bid.BidderId);
            var reservation = await db.WalletReservations.SingleAsync(r => r.AuctionId == auction.Id && r.Type == ReservationType.BuyerFunds);
            Assert.Equal(250m, reservation.Amount);
            var wallet = await db.Wallets.FirstAsync(w => w.UserId == "bidder1");
            Assert.Equal(250m, wallet.ReservedBalance);
        }
    }

    [Fact]
    public async Task PlaceBidAsync_SecondBidMustRespectIncrementAndReusesSameBidderReservation()
    {
        var (db, auction, _) = await SeedActiveAuctionAsync(Guid.NewGuid().ToString());
        using (db)
        {
            db.Wallets.Add(new Wallet { UserId = "bidder1", Balance = 5000m, ReservedBalance = 0m });
            db.Wallets.Add(new Wallet { UserId = "bidder2", Balance = 5000m, ReservedBalance = 0m });
            await db.SaveChangesAsync();
            var service = CreateService(db);

            await service.PlaceBidAsync("bidder1", new PlaceBidDto { AuctionId = auction.Id, Amount = 1000m });

            // increment for lower third is 20, so 1010 is too low
            Assert.Equal(400, (await service.PlaceBidAsync("bidder2", new PlaceBidDto { AuctionId = auction.Id, Amount = 1010m })).StatusCode);

            var valid = await service.PlaceBidAsync("bidder2", new PlaceBidDto { AuctionId = auction.Id, Amount = 1020m });
            Assert.Equal(200, valid.StatusCode);

            // bidder1 bids again without double-reserving
            var rebid = await service.PlaceBidAsync("bidder1", new PlaceBidDto { AuctionId = auction.Id, Amount = 1400m });
            Assert.Equal(200, rebid.StatusCode);
            Assert.Equal(250m, (await db.Wallets.FirstAsync(w => w.UserId == "bidder1")).ReservedBalance);
            Assert.Equal(250m, (await db.Wallets.FirstAsync(w => w.UserId == "bidder2")).ReservedBalance);

            // middle third increment is 50 (range 1000..2000 => 1333.33..1666.66)
            Assert.Equal(400, (await service.PlaceBidAsync("bidder2", new PlaceBidDto { AuctionId = auction.Id, Amount = 1420m })).StatusCode);
            Assert.Equal(200, (await service.PlaceBidAsync("bidder2", new PlaceBidDto { AuctionId = auction.Id, Amount = 1700m })).StatusCode);

            // upper third increment is 100
            Assert.Equal(400, (await service.PlaceBidAsync("bidder1", new PlaceBidDto { AuctionId = auction.Id, Amount = 1750m })).StatusCode);
            Assert.Equal(200, (await service.PlaceBidAsync("bidder1", new PlaceBidDto { AuctionId = auction.Id, Amount = 1800m })).StatusCode);
        }
    }

    [Fact]
    public async Task BuyoutAsync_WithValidAuction_CreatesSaleCompletesAuctionAndReleasesOtherBidders()
    {
        var (db, auction, product) = await SeedActiveAuctionAsync(Guid.NewGuid().ToString());
        using (db)
        {
            var w1 = new Wallet { UserId = "bidder1", Balance = 5000m, ReservedBalance = 0m };
            var w2 = new Wallet { UserId = "bidder2", Balance = 5000m, ReservedBalance = 0m };
            db.Wallets.AddRange(w1, w2);
            await db.SaveChangesAsync();

            var service = CreateService(db);
            // bidder2 places an initial bid first
            Assert.Equal(200, (await service.PlaceBidAsync("bidder2", new PlaceBidDto { AuctionId = auction.Id, Amount = 1100m })).StatusCode);
            Assert.Equal(250m, (await db.Wallets.FindAsync(w2.Id))!.ReservedBalance);

            var result = await service.BuyoutAsync("bidder1", auction.Id);

            Assert.Equal(200, result.StatusCode);
            var updatedAuction = await db.Auctions.FindAsync(auction.Id);
            Assert.Equal(AuctionStatus.Completed, updatedAuction!.Status);
            Assert.Equal(AuctionResult.Sold, updatedAuction.Result);
            Assert.Equal("bidder1", updatedAuction.WinnerId);
            Assert.Equal(ProductStatus.Unavailable, (await db.Products.FindAsync(product.Id))!.Status);

            var sale = await db.Sales.SingleAsync();
            Assert.Equal(product.BuyoutPrice, sale.FinalAmount);
            Assert.Equal(Math.Round(product.BuyoutPrice * 0.10m, 2), sale.CommissionAmount);
            Assert.Equal(product.BuyoutPrice - Math.Round(product.BuyoutPrice * 0.10m, 2), sale.SellerProceeds);
            Assert.Equal(SaleStatus.AwaitingPayment, sale.Status);

            // bidder2 reservation released; bidder1 reservation kept for payment
            Assert.Equal(0m, (await db.Wallets.FindAsync(w2.Id))!.ReservedBalance);
            Assert.Equal(250m, (await db.Wallets.FindAsync(w1.Id))!.ReservedBalance);
            var b2Res = await db.WalletReservations.SingleAsync(r => r.WalletId == w2.Id);
            Assert.Equal(ReservationStatus.Released, b2Res.Status);
        }
    }

    [Fact]
    public async Task BuyoutAsync_ValidationGuards()
    {
        var (db, auction, _) = await SeedActiveAuctionAsync(Guid.NewGuid().ToString());
        using (db)
        {
            var service = CreateService(db);
            Assert.Equal(401, (await service.BuyoutAsync(null!, auction.Id)).StatusCode);
            Assert.Equal(404, (await service.BuyoutAsync("bidder1", 99999)).StatusCode);

            // insufficient wallet
            db.Wallets.Add(new Wallet { UserId = "poor", Balance = 50m, ReservedBalance = 0m });
            await db.SaveChangesAsync();
            Assert.Equal(400, (await service.BuyoutAsync("poor", auction.Id)).StatusCode);

            // seller
            Assert.Equal(403, (await service.BuyoutAsync("seller1", auction.Id)).StatusCode);

            // not active
            auction.Status = AuctionStatus.Upcoming;
            await db.SaveChangesAsync();
            Assert.Equal(400, (await service.BuyoutAsync("bidder1", auction.Id)).StatusCode);
        }
    }

    [Fact]
    public async Task GetAuctionBidHistoryAsync_WithMissingAndExistingAuction()
    {
        var (db, auction, _) = await SeedActiveAuctionAsync(Guid.NewGuid().ToString());
        using (db)
        {
            var service = CreateService(db);
            Assert.Equal(404, (await service.GetAuctionBidHistoryAsync(99999)).StatusCode);

            db.UserProfiles.Add(new UserProfile { UserId = "bidder1", FullName = "Alice Buyer" });
            db.Bids.AddRange(
                new Bid { AuctionId = auction.Id, BidderId = "bidder1", Amount = 1000m, PlacedAt = DateTime.UtcNow.AddMinutes(-10) },
                new Bid { AuctionId = auction.Id, BidderId = "bidder2", Amount = 1200m, PlacedAt = DateTime.UtcNow.AddMinutes(-5) });
            await db.SaveChangesAsync();

            var result = await service.GetAuctionBidHistoryAsync(auction.Id);
            Assert.Equal(200, result.StatusCode);
            var data = JsonBody.ToElement(result.Body).GetProperty("data");
            Assert.Equal(2, data.GetArrayLength());
            Assert.Equal(1200m, data[0].GetProperty("Amount").GetDecimal());
            Assert.Equal("Unknown User", data[0].GetProperty("BidderName").GetString());
            Assert.Equal("Alice Buyer", data[1].GetProperty("BidderName").GetString());
        }
    }

    [Fact]
    public async Task GetAuctionBidHistoryForAdminAsync_WithMissingAndExistingAuction()
    {
        var (db, auction, _) = await SeedActiveAuctionAsync(Guid.NewGuid().ToString());
        using (db)
        {
            var service = CreateService(db);
            Assert.Equal(404, (await service.GetAuctionBidHistoryForAdminAsync(99999)).StatusCode);

            db.Users.Add(new IdentityUser { Id = "bidder1", Email = "alice@test.com", UserName = "alice@test.com" });
            db.UserProfiles.Add(new UserProfile { UserId = "bidder1", FullName = "Alice" });
            db.Bids.Add(new Bid { AuctionId = auction.Id, BidderId = "bidder1", Amount = 1500m, PlacedAt = DateTime.UtcNow });
            auction.CurrentHighestBid = 1500m;
            auction.CurrentHighestBidderId = "bidder1";
            await db.SaveChangesAsync();

            var result = await service.GetAuctionBidHistoryForAdminAsync(auction.Id);
            Assert.Equal(200, result.StatusCode);
            var data = JsonBody.ToElement(result.Body).GetProperty("data");
            Assert.Equal(auction.Id, data.GetProperty("auctionId").GetInt32());
            Assert.Equal(1, data.GetProperty("bidCount").GetInt32());
            var first = data.GetProperty("bids")[0];
            Assert.Equal("alice@test.com", first.GetProperty("bidderEmail").GetString());
            Assert.Equal("Alice", first.GetProperty("bidderName").GetString());
            Assert.True(first.GetProperty("isHighest").GetBoolean());
        }
    }
}
