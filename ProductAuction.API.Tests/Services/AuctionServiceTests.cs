using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using ProductAuction.API.Data;
using ProductAuction.API.DTOs.Auction;
using ProductAuction.API.DTOs.Common;
using ProductAuction.API.Models;
using ProductAuction.API.Models.Enums;
using ProductAuction.API.Services;
using ProductAuction.API.Tests.Infrastructure;

namespace ProductAuction.API.Tests.Services;

public class AuctionServiceTests
{
    private static AuctionService CreateService(AppDbContext db) => new(db, NullLogger<AuctionService>.Instance);

    private static async Task<(Category Cat, Product Product, Auction Auction)> SeedAuctionAsync(
        AppDbContext db,
        string sellerId = "seller1",
        string title = "Test Camera",
        string categoryName = "Electronics",
        AuctionStatus status = AuctionStatus.Active,
        DateTime? startTime = null,
        DateTime? endTime = null,
        AuctionResult? result = null,
        ProductApprovalStatus approvalStatus = ProductApprovalStatus.Approved,
        ProductStatus productStatus = ProductStatus.Available)
    {
        var category = await db.Categories.FirstOrDefaultAsync(c => c.Name == categoryName);
        if (category == null)
        {
            category = new Category { Name = categoryName };
            db.Categories.Add(category);
            await db.SaveChangesAsync();
        }

        var product = new Product
        {
            SellerId = sellerId,
            CategoryId = category.Id,
            Title = title,
            Description = "Description",
            Condition = "New",
            StartingPrice = 1000m,
            BuyoutPrice = 2000m,
            ApprovalStatus = approvalStatus,
            Status = productStatus,
            CreatedAt = DateTime.UtcNow
        };
        db.Products.Add(product);
        await db.SaveChangesAsync();

        db.ProductImages.Add(new ProductImage { ProductId = product.Id, ImageUrl = "/uploads/main.jpg", IsMain = true });

        var auction = new Auction
        {
            ProductId = product.Id,
            SellerId = sellerId,
            Status = status,
            StartTime = startTime,
            EndTime = endTime,
            Result = result
        };
        db.Auctions.Add(auction);
        await db.SaveChangesAsync();

        return (category, product, auction);
    }

    [Fact]
    public async Task GetAuctionsAsync_WithEmptyDb_ReturnsOkWithEmptyList()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var service = CreateService(db);
        var result = await service.GetAuctionsAsync(new PaginationQueryDto());
        Assert.Equal(200, result.StatusCode);
        var json = JsonBody.ToElement(result.Body);
        Assert.Equal(0, json.GetProperty("data").GetArrayLength());
        Assert.Equal(0, json.GetProperty("pagination").GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public async Task GetAuctionsAsync_FiltersByStatusSearchAndCategory()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var now = DateTime.UtcNow;
        var (elec, _, activeCam) = await SeedAuctionAsync(db, title: "Sony Camera", categoryName: "Electronics", status: AuctionStatus.Active, startTime: now.AddHours(-1), endTime: now.AddHours(2));
        await SeedAuctionAsync(db, title: "Vintage Lamp", categoryName: "Home", status: AuctionStatus.Upcoming, startTime: now.AddHours(2), endTime: now.AddHours(5));
        await SeedAuctionAsync(db, title: "Old Phone", categoryName: "Electronics", status: AuctionStatus.Completed, startTime: now.AddDays(-2), endTime: now.AddDays(-1));

        var service = CreateService(db);

        var liveResult = await service.GetAuctionsAsync(new PaginationQueryDto { Filter = "Live" });
        var liveData = JsonBody.ToElement(liveResult.Body).GetProperty("data");
        Assert.Equal(1, liveData.GetArrayLength());
        Assert.Equal(activeCam.Id, liveData[0].GetProperty("Id").GetInt32());

        var searchResult = await service.GetAuctionsAsync(new PaginationQueryDto { Search = "Lamp" });
        var searchData = JsonBody.ToElement(searchResult.Body).GetProperty("data");
        Assert.Equal(1, searchData.GetArrayLength());
        Assert.Equal("Vintage Lamp", searchData[0].GetProperty("ProductTitle").GetString());

        var catResult = await service.GetAuctionsAsync(new PaginationQueryDto { CategoryId = elec.Id, Filter = "Ended" });
        var catData = JsonBody.ToElement(catResult.Body).GetProperty("data");
        Assert.Equal(1, catData.GetArrayLength());
        Assert.Equal("Old Phone", catData[0].GetProperty("ProductTitle").GetString());
    }

    [Fact]
    public async Task GetHomeAuctionsAsync_ReturnsBannerAndExcludesBannerFromActiveAndUpcoming()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var now = DateTime.UtcNow;
        var (_, _, active1) = await SeedAuctionAsync(db, title: "Active Soonest", categoryName: "Electronics", status: AuctionStatus.Active, startTime: now.AddHours(-1), endTime: now.AddHours(1));
        await SeedAuctionAsync(db, title: "Active Later", categoryName: "Electronics", status: AuctionStatus.Active, startTime: now.AddHours(-1), endTime: now.AddHours(3));
        await SeedAuctionAsync(db, title: "Upcoming Item", categoryName: "Home", status: AuctionStatus.Upcoming, startTime: now.AddHours(2), endTime: now.AddHours(6));

        var service = CreateService(db);
        var result = await service.GetHomeAuctionsAsync(null, null);

        Assert.Equal(200, result.StatusCode);
        var data = JsonBody.ToElement(result.Body).GetProperty("data");
        Assert.Equal(active1.Id, data.GetProperty("banner").GetProperty("Id").GetInt32());
        Assert.Equal(1, data.GetProperty("active").GetArrayLength());
        Assert.Equal("Active Later", data.GetProperty("active")[0].GetProperty("ProductTitle").GetString());
        Assert.Equal(1, data.GetProperty("upcoming").GetArrayLength());
        Assert.Equal("Upcoming Item", data.GetProperty("upcoming")[0].GetProperty("ProductTitle").GetString());
    }

    [Fact]
    public async Task GetHomeAuctionsAsync_FiltersActiveAndUpcomingBySearchAndCategory()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var now = DateTime.UtcNow;
        var (elec, _, _) = await SeedAuctionAsync(db, title: "Banner Active", categoryName: "Electronics", status: AuctionStatus.Active, startTime: now.AddHours(-1), endTime: now.AddHours(1));
        await SeedAuctionAsync(db, title: "Canon Lens", categoryName: "Electronics", status: AuctionStatus.Active, startTime: now.AddHours(-1), endTime: now.AddHours(3));
        await SeedAuctionAsync(db, title: "Garden Chair", categoryName: "Garden", status: AuctionStatus.Upcoming, startTime: now.AddHours(2), endTime: now.AddHours(5));

        var service = CreateService(db);
        var result = await service.GetHomeAuctionsAsync("Canon", elec.Id);

        Assert.Equal(200, result.StatusCode);
        var data = JsonBody.ToElement(result.Body).GetProperty("data");
        Assert.Equal(1, data.GetProperty("active").GetArrayLength());
        Assert.Equal(0, data.GetProperty("upcoming").GetArrayLength());
    }

    [Fact]
    public async Task GetAuctionByIdAsync_WithMissingId_ReturnsNotFound()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var service = CreateService(db);
        var result = await service.GetAuctionByIdAsync(99999);
        Assert.Equal(404, result.StatusCode);
    }

    [Fact]
    public async Task GetAuctionByIdAsync_WithExistingId_ReturnsDetailsAndImages()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var (_, _, auction) = await SeedAuctionAsync(db, title: "Detailed Item");
        var service = CreateService(db);

        var result = await service.GetAuctionByIdAsync(auction.Id);

        Assert.Equal(200, result.StatusCode);
        var data = JsonBody.ToElement(result.Body).GetProperty("data");
        Assert.Equal("Detailed Item", data.GetProperty("ProductTitle").GetString());
        Assert.Equal("/uploads/main.jpg", data.GetProperty("MainImageUrl").GetString());
        Assert.Equal(1, data.GetProperty("Images").GetArrayLength());
    }

    [Fact]
    public async Task GetAuctionByIdForSellerAsync_WithEmptyUserId_ReturnsUnauthorized()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var service = CreateService(db);
        var result = await service.GetAuctionByIdForSellerAsync(1, "");
        Assert.Equal(401, result.StatusCode);
    }

    [Fact]
    public async Task GetAuctionByIdForSellerAsync_WithMissingOrOtherSeller_ReturnsNotFound()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var (_, _, auction) = await SeedAuctionAsync(db, sellerId: "owner1");
        var service = CreateService(db);

        Assert.Equal(404, (await service.GetAuctionByIdForSellerAsync(99999, "owner1")).StatusCode);
        Assert.Equal(404, (await service.GetAuctionByIdForSellerAsync(auction.Id, "other")).StatusCode);
    }

    [Fact]
    public async Task GetAuctionByIdForSellerAsync_WithOwner_ReturnsDetails()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var (_, _, auction) = await SeedAuctionAsync(db, sellerId: "owner1", title: "My Item");
        auction.CancellationReason = "None";
        await db.SaveChangesAsync();
        var service = CreateService(db);

        var result = await service.GetAuctionByIdForSellerAsync(auction.Id, "owner1");

        Assert.Equal(200, result.StatusCode);
        Assert.Equal("My Item", JsonBody.ToElement(result.Body).GetProperty("data").GetProperty("ProductTitle").GetString());
    }

    [Fact]
    public async Task ConfigureAuctionAsync_ValidatesExistenceStatusAndTimes()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var service = CreateService(db);
        Assert.Equal(404, (await service.ConfigureAuctionAsync(99999, new UpdateAuctionScheduleDto())).StatusCode);

        var (_, _, activeAuction) = await SeedAuctionAsync(db, status: AuctionStatus.Active);
        Assert.Equal(400, (await service.ConfigureAuctionAsync(activeAuction.Id, new UpdateAuctionScheduleDto
        {
            StartTime = DateTime.UtcNow.AddHours(1),
            EndTime = DateTime.UtcNow.AddHours(2)
        })).StatusCode);

        var (_, _, upcomingAuction) = await SeedAuctionAsync(db, status: AuctionStatus.Upcoming);
        Assert.Equal(400, (await service.ConfigureAuctionAsync(upcomingAuction.Id, new UpdateAuctionScheduleDto
        {
            StartTime = DateTime.UtcNow.AddHours(-1),
            EndTime = DateTime.UtcNow.AddHours(2)
        })).StatusCode);

        Assert.Equal(400, (await service.ConfigureAuctionAsync(upcomingAuction.Id, new UpdateAuctionScheduleDto
        {
            StartTime = DateTime.UtcNow.AddHours(3),
            EndTime = DateTime.UtcNow.AddHours(2)
        })).StatusCode);
    }

    [Fact]
    public async Task ConfigureAuctionAsync_WithValidSchedule_UpdatesTimes()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var (_, _, auction) = await SeedAuctionAsync(db, status: AuctionStatus.Upcoming);
        var service = CreateService(db);
        var start = DateTime.UtcNow.AddHours(2);
        var end = DateTime.UtcNow.AddHours(6);

        var result = await service.ConfigureAuctionAsync(auction.Id, new UpdateAuctionScheduleDto { StartTime = start, EndTime = end });

        Assert.Equal(200, result.StatusCode);
        var updated = await db.Auctions.FindAsync(auction.Id);
        Assert.Equal(start, updated!.StartTime);
        Assert.Equal(end, updated.EndTime);
    }

    [Fact]
    public async Task CancelAuctionAsync_UnauthorizedOrMissingReason_Fails()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var (_, _, auction) = await SeedAuctionAsync(db, sellerId: "seller1", status: AuctionStatus.Upcoming);
        var service = CreateService(db);

        Assert.Equal(401, (await service.CancelAuctionAsync(auction.Id, new CancelAuctionDto { Reason = "r" }, "", false)).StatusCode);
        Assert.Equal(400, (await service.CancelAuctionAsync(auction.Id, new CancelAuctionDto { Reason = "" }, "seller1", false)).StatusCode);
        Assert.Equal(404, (await service.CancelAuctionAsync(99999, new CancelAuctionDto { Reason = "r" }, "seller1", false)).StatusCode);
        Assert.Equal(403, (await service.CancelAuctionAsync(auction.Id, new CancelAuctionDto { Reason = "r" }, "stranger", false)).StatusCode);
    }

    [Fact]
    public async Task CancelAuctionAsync_SellerCancelsUpcoming_ForfeitsDepositToPlatform()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var (_, product, auction) = await SeedAuctionAsync(db, sellerId: "seller1", status: AuctionStatus.Upcoming);
        var platformUser = new IdentityUser { Id = "platform-id", UserName = "platform-system-account" };
        db.Users.Add(platformUser);
        var sellerWallet = new Wallet { UserId = "seller1", Balance = 1000m, ReservedBalance = 250m };
        var platformWallet = new Wallet { UserId = platformUser.Id, Balance = 100m, ReservedBalance = 0m };
        db.Wallets.AddRange(sellerWallet, platformWallet);
        await db.SaveChangesAsync();

        db.WalletReservations.Add(new WalletReservation
        {
            WalletId = sellerWallet.Id,
            ProductId = product.Id,
            Type = ReservationType.SellerDeposit,
            Amount = 250m,
            Status = ReservationStatus.Reserved
        });
        await db.SaveChangesAsync();

        var service = CreateService(db);
        var result = await service.CancelAuctionAsync(auction.Id, new CancelAuctionDto { Reason = "Changed mind" }, "seller1", false);

        Assert.Equal(200, result.StatusCode);
        var updatedAuction = await db.Auctions.FindAsync(auction.Id);
        Assert.Equal(AuctionStatus.Cancelled, updatedAuction!.Status);
        Assert.Equal("Changed mind", updatedAuction.CancellationReason);
        Assert.Equal(750m, (await db.Wallets.FindAsync(sellerWallet.Id))!.Balance);
        Assert.Equal(0m, (await db.Wallets.FindAsync(sellerWallet.Id))!.ReservedBalance);
        Assert.Equal(350m, (await db.Wallets.FindAsync(platformWallet.Id))!.Balance);
        Assert.Equal(ReservationStatus.Forfeited, (await db.WalletReservations.SingleAsync()).Status);
        Assert.Equal(2, await db.WalletTransactions.CountAsync());
    }

    [Fact]
    public async Task CancelAuctionAsync_SellerCannotCancelActiveAuction()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var (_, _, auction) = await SeedAuctionAsync(db, sellerId: "seller1", status: AuctionStatus.Active);
        var service = CreateService(db);

        var result = await service.CancelAuctionAsync(auction.Id, new CancelAuctionDto { Reason = "No longer selling" }, "seller1", false);
        Assert.Equal(400, result.StatusCode);
    }

    [Fact]
    public async Task CancelAuctionAsync_AdminCancelsActive_ReleasesSellerAndBuyerReservations()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var (_, product, auction) = await SeedAuctionAsync(db, sellerId: "seller1", status: AuctionStatus.Active);
        var sellerWallet = new Wallet { UserId = "seller1", Balance = 1000m, ReservedBalance = 250m };
        var buyerWallet = new Wallet { UserId = "buyer1", Balance = 2000m, ReservedBalance = 250m };
        db.Wallets.AddRange(sellerWallet, buyerWallet);
        await db.SaveChangesAsync();

        db.WalletReservations.AddRange(
            new WalletReservation { WalletId = sellerWallet.Id, ProductId = product.Id, Type = ReservationType.SellerDeposit, Amount = 250m, Status = ReservationStatus.Reserved },
            new WalletReservation { WalletId = buyerWallet.Id, ProductId = product.Id, AuctionId = auction.Id, Type = ReservationType.BuyerFunds, Amount = 250m, Status = ReservationStatus.Reserved });
        await db.SaveChangesAsync();

        var service = CreateService(db);
        var result = await service.CancelAuctionAsync(auction.Id, new CancelAuctionDto { Reason = "Policy issue" }, "admin1", true);

        Assert.Equal(200, result.StatusCode);
        Assert.Equal(AuctionStatus.Cancelled, (await db.Auctions.FindAsync(auction.Id))!.Status);
        Assert.Equal(0m, (await db.Wallets.FindAsync(sellerWallet.Id))!.ReservedBalance);
        Assert.Equal(0m, (await db.Wallets.FindAsync(buyerWallet.Id))!.ReservedBalance);
        Assert.All(await db.WalletReservations.ToListAsync(), r => Assert.Equal(ReservationStatus.Released, r.Status));
    }

    [Fact]
    public async Task ResetForReAuctionAsync_HandlesMissingOwnerAndIneligibleStates()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var service = CreateService(db);
        Assert.Equal(401, (await service.ResetForReAuctionAsync(1, null!)).StatusCode);
        Assert.Equal(404, (await service.ResetForReAuctionAsync(99999, "user1")).StatusCode);

        var (_, product, _) = await SeedAuctionAsync(db, sellerId: "seller1", status: AuctionStatus.Active);
        Assert.Equal(404, (await service.ResetForReAuctionAsync(product.Id, "other")).StatusCode);
        Assert.Equal(400, (await service.ResetForReAuctionAsync(product.Id, "seller1")).StatusCode);
    }

    [Fact]
    public async Task ResetForReAuctionAsync_EligibleNoWinnerOrPaymentOverdue_MovesProductToDraft()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var (_, product1, _) = await SeedAuctionAsync(db, sellerId: "seller1", status: AuctionStatus.Completed, result: AuctionResult.NoWinner, productStatus: ProductStatus.Unavailable);
        var (_, product2, auction2) = await SeedAuctionAsync(db, sellerId: "seller1", status: AuctionStatus.Completed, result: AuctionResult.Sold, productStatus: ProductStatus.Unavailable);
        db.Sales.Add(new Sale { AuctionId = auction2.Id, ProductId = product2.Id, BuyerId = "b1", SellerId = "seller1", FinalAmount = 1000m, CommissionAmount = 100m, SellerProceeds = 900m, Status = SaleStatus.PaymentOverdue, PaymentDeadline = DateTime.UtcNow.AddDays(-1) });
        await db.SaveChangesAsync();

        var service = CreateService(db);
        var r1 = await service.ResetForReAuctionAsync(product1.Id, "seller1");
        var r2 = await service.ResetForReAuctionAsync(product2.Id, "seller1");

        Assert.Equal(200, r1.StatusCode);
        Assert.Equal(200, r2.StatusCode);
        Assert.Equal(ProductApprovalStatus.Draft, (await db.Products.FindAsync(product1.Id))!.ApprovalStatus);
        Assert.Equal(ProductStatus.Available, (await db.Products.FindAsync(product1.Id))!.Status);
        Assert.Equal(ProductApprovalStatus.Draft, (await db.Products.FindAsync(product2.Id))!.ApprovalStatus);
        Assert.Equal(ProductStatus.Available, (await db.Products.FindAsync(product2.Id))!.Status);
    }
}
