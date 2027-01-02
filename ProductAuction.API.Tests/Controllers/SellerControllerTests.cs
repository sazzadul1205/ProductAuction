using Microsoft.Extensions.Logging.Abstractions;
using ProductAuction.API.Controllers;
using ProductAuction.API.Models;
using ProductAuction.API.Models.Enums;
using ProductAuction.API.Tests.Infrastructure;

namespace ProductAuction.API.Tests.Controllers;

public class SellerControllerTests
{
    [Fact]
    public async Task GetDashboard_WithEmptyUserId_ReturnsUnauthorized()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var controller = new SellerController(db, NullLogger<SellerController>.Instance);

        ControllerTestHelper.SetUser(controller, "");
        Assert.Equal(401, ActionResultHelper.Unwrap(await controller.GetDashboard()).StatusCode);

        ControllerTestHelper.SetUser(controller, null);
        Assert.Equal(401, ActionResultHelper.Unwrap(await controller.GetDashboard()).StatusCode);
    }

    [Fact]
    public async Task GetDashboard_WithNoData_ReturnsZeros()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var controller = new SellerController(db, NullLogger<SellerController>.Instance);
        ControllerTestHelper.SetUser(controller, "seller1", roles: "Seller");

        var (statusCode, body) = ActionResultHelper.Unwrap(await controller.GetDashboard());

        Assert.Equal(200, statusCode);
        var data = JsonBody.ToElement(body).GetProperty("data");
        Assert.Equal(0, data.GetProperty("totalProducts").GetInt32());
        Assert.Equal(0, data.GetProperty("activeAuctions").GetInt32());
        Assert.Equal(0m, data.GetProperty("totalEarnings").GetDecimal());
        Assert.Equal(0m, data.GetProperty("availableBalance").GetDecimal());
    }

    [Fact]
    public async Task GetDashboard_AggregatesSellerMetricsCorrectly()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var cat = new Category { Name = "Electronics" };
        db.Categories.Add(cat);
        await db.SaveChangesAsync();

        var p1 = new Product { SellerId = "seller1", CategoryId = cat.Id, Title = "P1", Description = "d", Condition = "New", StartingPrice = 100m, BuyoutPrice = 200m, ApprovalStatus = ProductApprovalStatus.PendingApproval };
        var p2 = new Product { SellerId = "seller1", CategoryId = cat.Id, Title = "P2", Description = "d", Condition = "New", StartingPrice = 100m, BuyoutPrice = 200m, ApprovalStatus = ProductApprovalStatus.Approved };
        var p3 = new Product { SellerId = "seller1", CategoryId = cat.Id, Title = "P3", Description = "d", Condition = "New", StartingPrice = 100m, BuyoutPrice = 200m, ApprovalStatus = ProductApprovalStatus.Rejected };
        var other = new Product { SellerId = "seller2", CategoryId = cat.Id, Title = "Other", Description = "d", Condition = "New", StartingPrice = 100m, BuyoutPrice = 200m, ApprovalStatus = ProductApprovalStatus.Approved };
        db.Products.AddRange(p1, p2, p3, other);
        await db.SaveChangesAsync();

        var a1 = new Auction { ProductId = p2.Id, SellerId = "seller1", Status = AuctionStatus.Active };
        var a2 = new Auction { ProductId = p2.Id, SellerId = "seller1", Status = AuctionStatus.Completed };
        db.Auctions.AddRange(a1, a2);
        await db.SaveChangesAsync();

        db.Sales.AddRange(
            new Sale { AuctionId = a1.Id, ProductId = p2.Id, BuyerId = "b1", SellerId = "seller1", FinalAmount = 1000m, CommissionAmount = 100m, SellerProceeds = 900m, Status = SaleStatus.Completed },
            new Sale { AuctionId = a2.Id, ProductId = p2.Id, BuyerId = "b2", SellerId = "seller1", FinalAmount = 500m, CommissionAmount = 50m, SellerProceeds = 450m, Status = SaleStatus.Paid });
        db.Wallets.Add(new Wallet { UserId = "seller1", Balance = 1200m, ReservedBalance = 200m });
        await db.SaveChangesAsync();

        var controller = new SellerController(db, NullLogger<SellerController>.Instance);
        ControllerTestHelper.SetUser(controller, "seller1", roles: "Seller");
        var (statusCode, body) = ActionResultHelper.Unwrap(await controller.GetDashboard());

        Assert.Equal(200, statusCode);
        var data = JsonBody.ToElement(body).GetProperty("data");
        Assert.Equal(3, data.GetProperty("totalProducts").GetInt32());
        Assert.Equal(1, data.GetProperty("pendingApproval").GetInt32());
        Assert.Equal(1, data.GetProperty("approved").GetInt32());
        Assert.Equal(1, data.GetProperty("rejected").GetInt32());
        Assert.Equal(1, data.GetProperty("activeAuctions").GetInt32());
        Assert.Equal(1, data.GetProperty("soldCount").GetInt32());
        Assert.Equal(1, data.GetProperty("awaitingDispatch").GetInt32());
        Assert.Equal(900m, data.GetProperty("totalEarnings").GetDecimal());
        Assert.Equal(1000m, data.GetProperty("availableBalance").GetDecimal());
    }
}
