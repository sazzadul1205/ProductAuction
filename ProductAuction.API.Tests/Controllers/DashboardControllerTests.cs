using ProductAuction.API.Controllers;
using ProductAuction.API.Models;
using ProductAuction.API.Models.Enums;
using ProductAuction.API.Tests.Infrastructure;

namespace ProductAuction.API.Tests.Controllers;

public class DashboardControllerTests
{
    [Theory]
    [InlineData("7days", 7)]
    [InlineData("30days", 30)]
    [InlineData("6months", 180)]
    [InlineData("12months", 365)]
    [InlineData("unknown", 30)]
    public async Task AdminAnalytics_ReturnsExpectedDateSeriesForPeriod(string period, int expectedDays)
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var now = DateTime.UtcNow;
        db.UserProfiles.Add(new UserProfile { UserId = "u1", FullName = "U1", CreatedAt = now });
        var cat = new Category { Name = "Cat" };
        db.Categories.Add(cat);
        await db.SaveChangesAsync();
        var product = new Product { SellerId = "u1", CategoryId = cat.Id, Title = "P", Description = "d", Condition = "New", StartingPrice = 100m, BuyoutPrice = 200m };
        db.Products.Add(product);
        await db.SaveChangesAsync();
        var auction = new Auction { ProductId = product.Id, SellerId = "u1", Status = AuctionStatus.Active };
        db.Auctions.Add(auction);
        await db.SaveChangesAsync();
        db.Sales.Add(new Sale { AuctionId = auction.Id, ProductId = product.Id, BuyerId = "b1", SellerId = "u1", FinalAmount = 1000m, CommissionAmount = 100m, SellerProceeds = 900m, Status = SaleStatus.Completed, CreatedAt = now });
        await db.SaveChangesAsync();

        var controller = new DashboardController(db);
        var (statusCode, body) = ActionResultHelper.Unwrap(await controller.AdminAnalytics(period));

        Assert.Equal(200, statusCode);
        var data = JsonBody.ToElement(body).GetProperty("data");
        var userGrowth = data.GetProperty("userGrowth");
        Assert.Equal(expectedDays, userGrowth.GetArrayLength());
        Assert.Equal(1, userGrowth[expectedDays - 1].GetProperty("count").GetInt32());

        var statuses = data.GetProperty("auctionStatuses");
        Assert.Equal(1, statuses.GetArrayLength());
        Assert.Equal("Active", statuses[0].GetProperty("status").GetString());

        var financial = data.GetProperty("monthlyFinancialActivity");
        Assert.True(financial.GetArrayLength() >= 1);
        Assert.Equal(1000m, financial[financial.GetArrayLength() - 1].GetProperty("transactionVolume").GetDecimal());
        Assert.Equal(100m, financial[financial.GetArrayLength() - 1].GetProperty("platformFees").GetDecimal());
    }
}
