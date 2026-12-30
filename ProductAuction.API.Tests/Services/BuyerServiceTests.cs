using Microsoft.Extensions.Logging.Abstractions;
using ProductAuction.API.DTOs.Common;
using ProductAuction.API.Models;
using ProductAuction.API.Models.Enums;
using ProductAuction.API.Services;
using ProductAuction.API.Tests.Infrastructure;

namespace ProductAuction.API.Tests.Services;

public class BuyerServiceTests
{
    [Fact]
    public async Task AllMethods_WithNullUserId_ReturnUnauthorized()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var service = new BuyerService(db, NullLogger<BuyerService>.Instance);

        Assert.Equal(401, (await service.GetDashboardAsync("")).StatusCode);
        Assert.Equal(401, (await service.GetMyBidsAsync(null!, new PaginationQueryDto())).StatusCode);
        Assert.Equal(401, (await service.GetWonAuctionsAsync(null!, new PaginationQueryDto())).StatusCode);
    }

    [Fact]
    public async Task GetDashboardAsync_AggregatesBuyerBidsSalesAndWallet()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var cat = new Category { Name = "Electronics" };
        db.Categories.Add(cat);
        await db.SaveChangesAsync();

        var p = new Product { SellerId = "s1", CategoryId = cat.Id, Title = "Phone", Description = "d", Condition = "New", StartingPrice = 500m, BuyoutPrice = 1000m };
        db.Products.Add(p);
        await db.SaveChangesAsync();

        var activeAuction = new Auction { ProductId = p.Id, SellerId = "s1", Status = AuctionStatus.Active, CurrentHighestBidderId = "buyer1", CurrentHighestBid = 600m };
        var wonAuction = new Auction { ProductId = p.Id, SellerId = "s1", Status = AuctionStatus.Completed, WinnerId = "buyer1", CurrentHighestBid = 800m };
        db.Auctions.AddRange(activeAuction, wonAuction);
        await db.SaveChangesAsync();

        db.Bids.AddRange(
            new Bid { AuctionId = activeAuction.Id, BidderId = "buyer1", Amount = 600m, PlacedAt = DateTime.UtcNow },
            new Bid { AuctionId = wonAuction.Id, BidderId = "buyer1", Amount = 800m, PlacedAt = DateTime.UtcNow.AddDays(-1) });
        db.Sales.AddRange(
            new Sale { AuctionId = wonAuction.Id, ProductId = p.Id, BuyerId = "buyer1", SellerId = "s1", FinalAmount = 800m, CommissionAmount = 80m, SellerProceeds = 720m, Status = SaleStatus.Completed },
            new Sale { AuctionId = activeAuction.Id, ProductId = p.Id, BuyerId = "buyer1", SellerId = "s1", FinalAmount = 400m, CommissionAmount = 40m, SellerProceeds = 360m, Status = SaleStatus.AwaitingPayment });
        db.Wallets.Add(new Wallet { UserId = "buyer1", Balance = 2000m, ReservedBalance = 150m });
        await db.SaveChangesAsync();

        var service = new BuyerService(db, NullLogger<BuyerService>.Instance);
        var result = await service.GetDashboardAsync("buyer1");

        Assert.Equal(200, result.StatusCode);
        var data = JsonBody.ToElement(result.Body).GetProperty("data");
        Assert.Equal(1, data.GetProperty("activeBids").GetInt32());
        Assert.Equal(1, data.GetProperty("leadingBids").GetInt32());
        Assert.Equal(2, data.GetProperty("wonCount").GetInt32());
        Assert.Equal(1, data.GetProperty("awaitingPayment").GetInt32());
        Assert.Equal(800m, data.GetProperty("totalSpent").GetDecimal());
        Assert.Equal(1850m, data.GetProperty("availableBalance").GetDecimal());
        Assert.Equal(150m, data.GetProperty("reservedBalance").GetDecimal());
    }

    [Fact]
    public async Task GetMyBidsAsync_FiltersByStatusAndSearchAndExcludesOthers()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var cat = new Category { Name = "Cat" };
        db.Categories.Add(cat);
        await db.SaveChangesAsync();

        var p1 = new Product { SellerId = "s1", CategoryId = cat.Id, Title = "Canon Camera", Description = "d", Condition = "New", StartingPrice = 500m, BuyoutPrice = 1000m };
        var p2 = new Product { SellerId = "s1", CategoryId = cat.Id, Title = "Desk Lamp", Description = "d", Condition = "New", StartingPrice = 100m, BuyoutPrice = 200m };
        db.Products.AddRange(p1, p2);
        await db.SaveChangesAsync();

        var a1 = new Auction { ProductId = p1.Id, SellerId = "s1", Status = AuctionStatus.Active, CurrentHighestBidderId = "buyer1", CurrentHighestBid = 600m };
        var a2 = new Auction { ProductId = p2.Id, SellerId = "s1", Status = AuctionStatus.Completed };
        db.Auctions.AddRange(a1, a2);
        await db.SaveChangesAsync();

        db.Bids.AddRange(
            new Bid { AuctionId = a1.Id, BidderId = "buyer1", Amount = 600m, PlacedAt = DateTime.UtcNow },
            new Bid { AuctionId = a2.Id, BidderId = "buyer1", Amount = 150m, PlacedAt = DateTime.UtcNow.AddDays(-1) },
            new Bid { AuctionId = a1.Id, BidderId = "buyer2", Amount = 550m, PlacedAt = DateTime.UtcNow.AddMinutes(-5) });
        await db.SaveChangesAsync();

        var service = new BuyerService(db, NullLogger<BuyerService>.Instance);
        var active = JsonBody.ToElement((await service.GetMyBidsAsync("buyer1", new PaginationQueryDto { Filter = "Active", Search = "Canon" })).Body);

        Assert.Equal(1, active.GetProperty("pagination").GetProperty("totalCount").GetInt32());
        var data = active.GetProperty("data");
        Assert.Equal(2, data.GetProperty("totalBidsCount").GetInt32());
        Assert.Equal(1, data.GetProperty("activeBidsCount").GetInt32());
        Assert.Equal(1, data.GetProperty("highestBidsCount").GetInt32());
        Assert.True(data.GetProperty("items")[0].GetProperty("isHighest").GetBoolean());
    }

    [Fact]
    public async Task GetWonAuctionsAsync_FiltersByPaymentAndDisputeAndSearch()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var cat = new Category { Name = "Cat" };
        db.Categories.Add(cat);
        await db.SaveChangesAsync();

        var p1 = new Product { SellerId = "s1", CategoryId = cat.Id, Title = "Gold Watch", Description = "d", Condition = "New", StartingPrice = 500m, BuyoutPrice = 1000m };
        var p2 = new Product { SellerId = "s1", CategoryId = cat.Id, Title = "Silver Ring", Description = "d", Condition = "New", StartingPrice = 200m, BuyoutPrice = 500m };
        db.Products.AddRange(p1, p2);
        await db.SaveChangesAsync();

        var a1 = new Auction { ProductId = p1.Id, SellerId = "s1", Status = AuctionStatus.Completed, Result = AuctionResult.Sold, WinnerId = "buyer1", CurrentHighestBid = 800m, EndTime = DateTime.UtcNow.AddDays(-2) };
        var a2 = new Auction { ProductId = p2.Id, SellerId = "s1", Status = AuctionStatus.Completed, Result = AuctionResult.Sold, WinnerId = "buyer1", CurrentHighestBid = 300m, EndTime = DateTime.UtcNow.AddDays(-1) };
        db.Auctions.AddRange(a1, a2);
        await db.SaveChangesAsync();

        var s1 = new Sale { AuctionId = a1.Id, ProductId = p1.Id, BuyerId = "buyer1", SellerId = "s1", FinalAmount = 800m, CommissionAmount = 80m, SellerProceeds = 720m, Status = SaleStatus.Completed };
        var s2 = new Sale { AuctionId = a2.Id, ProductId = p2.Id, BuyerId = "buyer1", SellerId = "s1", FinalAmount = 300m, CommissionAmount = 30m, SellerProceeds = 270m, Status = SaleStatus.AwaitingPayment };
        db.Sales.AddRange(s1, s2);
        await db.SaveChangesAsync();

        db.Disputes.Add(new Dispute { SaleId = s1.Id, RaisedBy = "buyer1", Complaint = "Damaged", EvidenceUrl = "/e.jpg", Status = DisputeStatus.Open, CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();

        var service = new BuyerService(db, NullLogger<BuyerService>.Instance);
        var completed = JsonBody.ToElement((await service.GetWonAuctionsAsync("buyer1", new PaginationQueryDto { Filter = "Completed", Search = "Watch" })).Body);
        Assert.Equal(1, completed.GetProperty("data").GetProperty("items").GetArrayLength());
        Assert.Equal(2, completed.GetProperty("data").GetProperty("totalWon").GetInt32());
        Assert.Equal(1, completed.GetProperty("data").GetProperty("pendingPaymentCount").GetInt32());
        Assert.Equal(800m, completed.GetProperty("data").GetProperty("totalSpent").GetDecimal());

        var awaiting = JsonBody.ToElement((await service.GetWonAuctionsAsync("buyer1", new PaginationQueryDto { Filter = "AwaitingPayment" })).Body);
        Assert.Equal(1, awaiting.GetProperty("data").GetProperty("items").GetArrayLength());

        var disputed = JsonBody.ToElement((await service.GetWonAuctionsAsync("buyer1", new PaginationQueryDto { Filter = "Disputed" })).Body);
        Assert.Equal(1, disputed.GetProperty("data").GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task GetWonAuctionsAsync_FiltersDispatchedAndIncludesItInTotalSpent()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var cat = new Category { Name = "Cat" };
        db.Categories.Add(cat);
        await db.SaveChangesAsync();

        var p1 = new Product { SellerId = "s1", CategoryId = cat.Id, Title = "Shipped Phone", Description = "d", Condition = "New", StartingPrice = 500m, BuyoutPrice = 1000m };
        var p2 = new Product { SellerId = "s1", CategoryId = cat.Id, Title = "Paid Tablet", Description = "d", Condition = "New", StartingPrice = 300m, BuyoutPrice = 600m };
        db.Products.AddRange(p1, p2);
        await db.SaveChangesAsync();

        var a1 = new Auction { ProductId = p1.Id, SellerId = "s1", Status = AuctionStatus.Completed, Result = AuctionResult.Sold, WinnerId = "buyer1", CurrentHighestBid = 600m, EndTime = DateTime.UtcNow.AddDays(-2) };
        var a2 = new Auction { ProductId = p2.Id, SellerId = "s1", Status = AuctionStatus.Completed, Result = AuctionResult.Sold, WinnerId = "buyer1", CurrentHighestBid = 400m, EndTime = DateTime.UtcNow.AddDays(-1) };
        db.Auctions.AddRange(a1, a2);
        await db.SaveChangesAsync();

        var s1 = new Sale { AuctionId = a1.Id, ProductId = p1.Id, BuyerId = "buyer1", SellerId = "s1", FinalAmount = 600m, CommissionAmount = 60m, SellerProceeds = 540m, Status = SaleStatus.Dispatched };
        var s2 = new Sale { AuctionId = a2.Id, ProductId = p2.Id, BuyerId = "buyer1", SellerId = "s1", FinalAmount = 400m, CommissionAmount = 40m, SellerProceeds = 360m, Status = SaleStatus.Paid };
        db.Sales.AddRange(s1, s2);
        await db.SaveChangesAsync();
        db.DeliveryRecords.Add(new DeliveryRecord { SaleId = s2.Id, Status = DeliveryStatus.AwaitingDispatch, DispatchDeadline = DateTime.UtcNow.AddDays(3) });
        await db.SaveChangesAsync();

        var service = new BuyerService(db, NullLogger<BuyerService>.Instance);
        var dispatched = JsonBody.ToElement((await service.GetWonAuctionsAsync("buyer1", new PaginationQueryDto { Filter = "Dispatched" })).Body);
        Assert.Equal(1, dispatched.GetProperty("data").GetProperty("items").GetArrayLength());
        Assert.Equal("Shipped Phone", dispatched.GetProperty("data").GetProperty("items")[0].GetProperty("productTitle").GetString());
        Assert.Equal(1000m, dispatched.GetProperty("data").GetProperty("totalSpent").GetDecimal());
    }
}
