using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using ProductAuction.API.Controllers;
using ProductAuction.API.Data;
using ProductAuction.API.DTOs.Auction;
using ProductAuction.API.DTOs.Common;
using ProductAuction.API.Models;
using ProductAuction.API.Models.Enums;
using ProductAuction.API.Tests.Infrastructure;

namespace ProductAuction.API.Tests.Controllers;

public class AuctionControllerTests
{
    private static AuctionController CreateController(AppDbContext db) =>
        new(db, NullLogger<AuctionController>.Instance);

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
    public async Task GetAuctions_WithEmptyDb_ReturnsOkWithEmptyList()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var controller = CreateController(db);
        var (statusCode, body) = ActionResultHelper.Unwrap(await controller.GetAuctions(new PaginationQueryDto()));
        Assert.Equal(200, statusCode);
        var json = JsonBody.ToElement(body);
        Assert.Equal(0, json.GetProperty("data").GetArrayLength());
        Assert.Equal(0, json.GetProperty("pagination").GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public async Task GetAuctions_FiltersByStatusSearchAndCategory()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var now = DateTime.UtcNow;
        var (elec, _, activeCam) = await SeedAuctionAsync(db, title: "Sony Camera", categoryName: "Electronics", status: AuctionStatus.Active, startTime: now.AddHours(-1), endTime: now.AddHours(2));
        await SeedAuctionAsync(db, title: "Vintage Lamp", categoryName: "Home", status: AuctionStatus.Upcoming, startTime: now.AddHours(2), endTime: now.AddHours(5));
        await SeedAuctionAsync(db, title: "Old Phone", categoryName: "Electronics", status: AuctionStatus.Completed, startTime: now.AddDays(-2), endTime: now.AddDays(-1));

        var controller = CreateController(db);

        var liveData = JsonBody.ToElement(ActionResultHelper.Unwrap(await controller.GetAuctions(new PaginationQueryDto { Filter = "Live" })).Body).GetProperty("data");
        Assert.Equal(1, liveData.GetArrayLength());
        Assert.Equal(activeCam.Id, liveData[0].GetProperty("Id").GetInt32());

        var searchData = JsonBody.ToElement(ActionResultHelper.Unwrap(await controller.GetAuctions(new PaginationQueryDto { Search = "Lamp" })).Body).GetProperty("data");
        Assert.Equal(1, searchData.GetArrayLength());
        Assert.Equal("Vintage Lamp", searchData[0].GetProperty("ProductTitle").GetString());

        var catData = JsonBody.ToElement(ActionResultHelper.Unwrap(await controller.GetAuctions(new PaginationQueryDto { CategoryId = elec.Id, Filter = "Ended" })).Body).GetProperty("data");
        Assert.Equal(1, catData.GetArrayLength());
        Assert.Equal("Old Phone", catData[0].GetProperty("ProductTitle").GetString());
    }

    [Fact]
    public async Task GetHomeAuctions_ReturnsBannerAndExcludesBannerFromActiveAndUpcoming()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var now = DateTime.UtcNow;
        var (_, _, active1) = await SeedAuctionAsync(db, title: "Active Soonest", categoryName: "Electronics", status: AuctionStatus.Active, startTime: now.AddHours(-1), endTime: now.AddHours(1));
        await SeedAuctionAsync(db, title: "Active Later", categoryName: "Electronics", status: AuctionStatus.Active, startTime: now.AddHours(-1), endTime: now.AddHours(3));
        await SeedAuctionAsync(db, title: "Upcoming Item", categoryName: "Home", status: AuctionStatus.Upcoming, startTime: now.AddHours(2), endTime: now.AddHours(6));

        var controller = CreateController(db);
        var (statusCode, body) = ActionResultHelper.Unwrap(await controller.GetHomeAuctions(null, null));

        Assert.Equal(200, statusCode);
        var data = JsonBody.ToElement(body).GetProperty("data");
        Assert.Equal(active1.Id, data.GetProperty("banner").GetProperty("Id").GetInt32());
        Assert.Equal(1, data.GetProperty("active").GetArrayLength());
        Assert.Equal("Active Later", data.GetProperty("active")[0].GetProperty("ProductTitle").GetString());
        Assert.Equal(1, data.GetProperty("upcoming").GetArrayLength());
        Assert.Equal("Upcoming Item", data.GetProperty("upcoming")[0].GetProperty("ProductTitle").GetString());
    }

    [Fact]
    public async Task GetHomeAuctions_FiltersActiveAndUpcomingBySearchAndCategory()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var now = DateTime.UtcNow;
        var (elec, _, _) = await SeedAuctionAsync(db, title: "Banner Active", categoryName: "Electronics", status: AuctionStatus.Active, startTime: now.AddHours(-1), endTime: now.AddHours(1));
        await SeedAuctionAsync(db, title: "Canon Lens", categoryName: "Electronics", status: AuctionStatus.Active, startTime: now.AddHours(-1), endTime: now.AddHours(3));
        await SeedAuctionAsync(db, title: "Garden Chair", categoryName: "Garden", status: AuctionStatus.Upcoming, startTime: now.AddHours(2), endTime: now.AddHours(5));

        var controller = CreateController(db);
        var (statusCode, body) = ActionResultHelper.Unwrap(await controller.GetHomeAuctions("Canon", elec.Id));

        Assert.Equal(200, statusCode);
        var data = JsonBody.ToElement(body).GetProperty("data");
        Assert.Equal(1, data.GetProperty("active").GetArrayLength());
        Assert.Equal(0, data.GetProperty("upcoming").GetArrayLength());
    }

    [Fact]
    public async Task GetAuctionById_WithMissingId_ReturnsNotFound()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var controller = CreateController(db);
        Assert.Equal(404, ActionResultHelper.Unwrap(await controller.GetAuctionById(99999)).StatusCode);
    }

    [Fact]
    public async Task GetAuctionById_WithExistingId_ReturnsDetailsAndImages()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var (_, _, auction) = await SeedAuctionAsync(db, title: "Detailed Item");
        var controller = CreateController(db);

        var (statusCode, body) = ActionResultHelper.Unwrap(await controller.GetAuctionById(auction.Id));

        Assert.Equal(200, statusCode);
        var data = JsonBody.ToElement(body).GetProperty("data");
        Assert.Equal("Detailed Item", data.GetProperty("ProductTitle").GetString());
        Assert.Equal("/uploads/main.jpg", data.GetProperty("MainImageUrl").GetString());
        Assert.Equal(1, data.GetProperty("Images").GetArrayLength());
    }

    [Fact]
    public async Task GetAuctionByIdForSeller_WithEmptyUserId_ReturnsUnauthorized()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var controller = CreateController(db);
        ControllerTestHelper.SetUser(controller, "");
        Assert.Equal(401, ActionResultHelper.Unwrap(await controller.GetAuctionByIdForSeller(1)).StatusCode);
    }

    [Fact]
    public async Task GetAuctionByIdForSeller_WithMissingOrOtherSeller_ReturnsNotFound()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var (_, _, auction) = await SeedAuctionAsync(db, sellerId: "owner1");
        var controller = CreateController(db);

        ControllerTestHelper.SetUser(controller, "owner1", roles: "Seller");
        Assert.Equal(404, ActionResultHelper.Unwrap(await controller.GetAuctionByIdForSeller(99999)).StatusCode);

        ControllerTestHelper.SetUser(controller, "other", roles: "Seller");
        Assert.Equal(404, ActionResultHelper.Unwrap(await controller.GetAuctionByIdForSeller(auction.Id)).StatusCode);
    }

    [Fact]
    public async Task GetAuctionByIdForSeller_WithOwner_ReturnsDetails()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var (_, _, auction) = await SeedAuctionAsync(db, sellerId: "owner1", title: "My Item");
        auction.CancellationReason = "None";
        await db.SaveChangesAsync();
        var controller = CreateController(db);
        ControllerTestHelper.SetUser(controller, "owner1", roles: "Seller");

        var (statusCode, body) = ActionResultHelper.Unwrap(await controller.GetAuctionByIdForSeller(auction.Id));

        Assert.Equal(200, statusCode);
        Assert.Equal("My Item", JsonBody.ToElement(body).GetProperty("data").GetProperty("ProductTitle").GetString());
    }

    [Fact]
    public async Task ConfigureAuction_ValidatesExistenceStatusAndTimes()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var controller = CreateController(db);
        Assert.Equal(404, ActionResultHelper.Unwrap(await controller.ConfigureAuction(99999, new UpdateAuctionScheduleDto())).StatusCode);

        var (_, _, activeAuction) = await SeedAuctionAsync(db, status: AuctionStatus.Active);
        Assert.Equal(400, ActionResultHelper.Unwrap(await controller.ConfigureAuction(activeAuction.Id, new UpdateAuctionScheduleDto
        {
            StartTime = DateTime.UtcNow.AddHours(1),
            EndTime = DateTime.UtcNow.AddHours(2)
        })).StatusCode);

        var (_, _, upcomingAuction) = await SeedAuctionAsync(db, status: AuctionStatus.Upcoming);
        Assert.Equal(400, ActionResultHelper.Unwrap(await controller.ConfigureAuction(upcomingAuction.Id, new UpdateAuctionScheduleDto
        {
            StartTime = DateTime.UtcNow.AddHours(-1),
            EndTime = DateTime.UtcNow.AddHours(2)
        })).StatusCode);

        Assert.Equal(400, ActionResultHelper.Unwrap(await controller.ConfigureAuction(upcomingAuction.Id, new UpdateAuctionScheduleDto
        {
            StartTime = DateTime.UtcNow.AddHours(3),
            EndTime = DateTime.UtcNow.AddHours(2)
        })).StatusCode);
    }

    [Fact]
    public async Task ConfigureAuction_WithValidSchedule_UpdatesTimes()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var (_, _, auction) = await SeedAuctionAsync(db, status: AuctionStatus.Upcoming);
        var controller = CreateController(db);
        var start = DateTime.UtcNow.AddHours(2);
        var end = DateTime.UtcNow.AddHours(6);

        var (statusCode, _) = ActionResultHelper.Unwrap(await controller.ConfigureAuction(auction.Id, new UpdateAuctionScheduleDto { StartTime = start, EndTime = end }));

        Assert.Equal(200, statusCode);
        var updated = await db.Auctions.FindAsync(auction.Id);
        Assert.Equal(start, updated!.StartTime);
        Assert.Equal(end, updated.EndTime);
    }

    [Fact]
    public async Task CancelAuction_UnauthorizedOrMissingReason_Fails()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var (_, _, auction) = await SeedAuctionAsync(db, sellerId: "seller1", status: AuctionStatus.Upcoming);
        var controller = CreateController(db);

        ControllerTestHelper.SetUser(controller, "");
        Assert.Equal(401, ActionResultHelper.Unwrap(await controller.CancelAuction(auction.Id, new CancelAuctionDto { Reason = "r" })).StatusCode);

        ControllerTestHelper.SetUser(controller, "seller1", roles: "Seller");
        Assert.Equal(400, ActionResultHelper.Unwrap(await controller.CancelAuction(auction.Id, new CancelAuctionDto { Reason = "" })).StatusCode);
        Assert.Equal(404, ActionResultHelper.Unwrap(await controller.CancelAuction(99999, new CancelAuctionDto { Reason = "r" })).StatusCode);

        ControllerTestHelper.SetUser(controller, "stranger", roles: "Buyer");
        Assert.Equal(403, ActionResultHelper.Unwrap(await controller.CancelAuction(auction.Id, new CancelAuctionDto { Reason = "r" })).StatusCode);
    }

    [Fact]
    public async Task CancelAuction_SellerCancelsUpcoming_ForfeitsDepositToPlatform()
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

        var controller = CreateController(db);
        ControllerTestHelper.SetUser(controller, "seller1", roles: "Seller");
        var (statusCode, _) = ActionResultHelper.Unwrap(await controller.CancelAuction(auction.Id, new CancelAuctionDto { Reason = "Changed mind" }));

        Assert.Equal(200, statusCode);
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
    public async Task CancelAuction_SellerCannotCancelActiveAuction()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var (_, _, auction) = await SeedAuctionAsync(db, sellerId: "seller1", status: AuctionStatus.Active);
        var controller = CreateController(db);
        ControllerTestHelper.SetUser(controller, "seller1", roles: "Seller");

        Assert.Equal(400, ActionResultHelper.Unwrap(await controller.CancelAuction(auction.Id, new CancelAuctionDto { Reason = "No longer selling" })).StatusCode);
    }

    [Fact]
    public async Task CancelAuction_AdminOrCustomStaffCancelsActive_ReleasesSellerAndBuyerReservations()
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

        var controller = CreateController(db);
        ControllerTestHelper.SetUser(controller, "mod1", roles: "Moderator");
        var (statusCode, _) = ActionResultHelper.Unwrap(await controller.CancelAuction(auction.Id, new CancelAuctionDto { Reason = "Policy issue" }));

        Assert.Equal(200, statusCode);
        Assert.Equal(AuctionStatus.Cancelled, (await db.Auctions.FindAsync(auction.Id))!.Status);
        Assert.Equal(0m, (await db.Wallets.FindAsync(sellerWallet.Id))!.ReservedBalance);
        Assert.Equal(0m, (await db.Wallets.FindAsync(buyerWallet.Id))!.ReservedBalance);
        Assert.All(await db.WalletReservations.ToListAsync(), r => Assert.Equal(ReservationStatus.Released, r.Status));
    }

    [Fact]
    public async Task ResetForReAuction_HandlesMissingOwnerAndIneligibleStates()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var controller = CreateController(db);
        ControllerTestHelper.SetUser(controller, null);
        Assert.Equal(401, ActionResultHelper.Unwrap(await controller.ResetForReAuction(1)).StatusCode);

        ControllerTestHelper.SetUser(controller, "user1", roles: "Seller");
        Assert.Equal(404, ActionResultHelper.Unwrap(await controller.ResetForReAuction(99999)).StatusCode);

        var (_, product, _) = await SeedAuctionAsync(db, sellerId: "seller1", status: AuctionStatus.Active);
        ControllerTestHelper.SetUser(controller, "other", roles: "Seller");
        Assert.Equal(404, ActionResultHelper.Unwrap(await controller.ResetForReAuction(product.Id)).StatusCode);

        ControllerTestHelper.SetUser(controller, "seller1", roles: "Seller");
        Assert.Equal(400, ActionResultHelper.Unwrap(await controller.ResetForReAuction(product.Id)).StatusCode);
    }

    [Fact]
    public async Task ResetForReAuction_EligibleNoWinnerOrPaymentOverdue_MovesProductToDraft()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var (_, product1, _) = await SeedAuctionAsync(db, sellerId: "seller1", status: AuctionStatus.Completed, result: AuctionResult.NoWinner, productStatus: ProductStatus.Unavailable);
        var (_, product2, auction2) = await SeedAuctionAsync(db, sellerId: "seller1", status: AuctionStatus.Completed, result: AuctionResult.Sold, productStatus: ProductStatus.Unavailable);
        db.Sales.Add(new Sale { AuctionId = auction2.Id, ProductId = product2.Id, BuyerId = "b1", SellerId = "seller1", FinalAmount = 1000m, CommissionAmount = 100m, SellerProceeds = 900m, Status = SaleStatus.PaymentOverdue, PaymentDeadline = DateTime.UtcNow.AddDays(-1) });
        await db.SaveChangesAsync();

        var controller = CreateController(db);
        ControllerTestHelper.SetUser(controller, "seller1", roles: "Seller");
        var r1 = ActionResultHelper.Unwrap(await controller.ResetForReAuction(product1.Id));
        var r2 = ActionResultHelper.Unwrap(await controller.ResetForReAuction(product2.Id));

        Assert.Equal(200, r1.StatusCode);
        Assert.Equal(200, r2.StatusCode);
        Assert.Equal(ProductApprovalStatus.Draft, (await db.Products.FindAsync(product1.Id))!.ApprovalStatus);
        Assert.Equal(ProductStatus.Available, (await db.Products.FindAsync(product1.Id))!.Status);
        Assert.Equal(ProductApprovalStatus.Draft, (await db.Products.FindAsync(product2.Id))!.ApprovalStatus);
        Assert.Equal(ProductStatus.Available, (await db.Products.FindAsync(product2.Id))!.Status);
    }
}
