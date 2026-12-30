using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ProductAuction.API.Data;
using ProductAuction.API.DTOs.Common;
using ProductAuction.API.DTOs.Sale;
using ProductAuction.API.Models;
using ProductAuction.API.Models.Enums;
using ProductAuction.API.Services;
using ProductAuction.API.Tests.Infrastructure;

namespace ProductAuction.API.Tests.Services;

public class SaleServiceTests
{
    private static SaleService CreateService(AppDbContext db, Mock<IImageUploadService>? imageMock = null)
    {
        if (imageMock == null)
        {
            imageMock = new Mock<IImageUploadService>();
            imageMock.Setup(x => x.UploadImageAsync(It.IsAny<IFormFile>())).ReturnsAsync("/uploads/proof.jpg");
        }
        return new SaleService(db, imageMock.Object, NullLogger<SaleService>.Instance);
    }

    private static async Task<(Product Product, Auction Auction, Sale Sale, Wallet BuyerWallet, Wallet SellerWallet)> SeedSaleAsync(
        AppDbContext db,
        SaleStatus saleStatus = SaleStatus.AwaitingPayment,
        DateTime? paymentDeadline = null,
        decimal buyerBalance = 2000m,
        decimal buyerReserved = 250m)
    {
        var category = new Category { Name = "Electronics" };
        db.Categories.Add(category);
        await db.SaveChangesAsync();

        var product = new Product { SellerId = "seller1", CategoryId = category.Id, Title = "Laptop", Description = "d", Condition = "New", StartingPrice = 1000m, BuyoutPrice = 2000m, ApprovalStatus = ProductApprovalStatus.Approved, Status = ProductStatus.Unavailable };
        db.Products.Add(product);
        await db.SaveChangesAsync();

        var auction = new Auction { ProductId = product.Id, SellerId = "seller1", Status = AuctionStatus.Completed, Result = AuctionResult.Sold, WinnerId = "buyer1" };
        db.Auctions.Add(auction);
        await db.SaveChangesAsync();

        var buyerWallet = new Wallet { UserId = "buyer1", Balance = buyerBalance, ReservedBalance = buyerReserved };
        var sellerWallet = new Wallet { UserId = "seller1", Balance = 500m, ReservedBalance = 250m };
        db.Wallets.AddRange(buyerWallet, sellerWallet);
        await db.SaveChangesAsync();

        var sale = new Sale
        {
            AuctionId = auction.Id,
            ProductId = product.Id,
            BuyerId = "buyer1",
            SellerId = "seller1",
            FinalAmount = 1000m,
            CommissionAmount = 100m,
            SellerProceeds = 900m,
            Status = saleStatus,
            PaymentDeadline = paymentDeadline ?? DateTime.UtcNow.AddDays(2),
            CreatedAt = DateTime.UtcNow
        };
        db.Sales.Add(sale);
        await db.SaveChangesAsync();

        return (product, auction, sale, buyerWallet, sellerWallet);
    }

    [Fact]
    public async Task GetSalesAsync_WithEmptyAndSeededSales_FiltersAndAggregatesCounts()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var service = CreateService(db);
        Assert.Equal(200, (await service.GetSalesAsync(new SalesQueryDto())).StatusCode);

        var (_, _, paidSale, _, _) = await SeedSaleAsync(db, SaleStatus.Paid);
        db.UserProfiles.AddRange(
            new UserProfile { UserId = "buyer1", FullName = "Bob Buyer" },
            new UserProfile { UserId = "seller1", FullName = "Sam Seller" });
        db.DeliveryRecords.Add(new DeliveryRecord { SaleId = paidSale.Id, Status = DeliveryStatus.AwaitingDispatch, DispatchDeadline = DateTime.UtcNow.AddDays(5) });
        await db.SaveChangesAsync();

        var result = await service.GetSalesAsync(new SalesQueryDto { Filter = "InProgress", DeliveryStatus = "AwaitingDispatch", Search = "Bob" });
        Assert.Equal(200, result.StatusCode);
        var json = JsonBody.ToElement(result.Body);
        var data = json.GetProperty("data");
        Assert.Equal(1, data.GetProperty("items").GetArrayLength());
        Assert.Equal(1, data.GetProperty("totalSalesCount").GetInt32());
        Assert.Equal(1, data.GetProperty("activeDeliveriesCount").GetInt32());
    }

    [Fact]
    public async Task GetMySalesAsync_ReturnsSalesForBuyerOrSellerOnly()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var service = CreateService(db);
        Assert.Equal(401, (await service.GetMySalesAsync(null!, new PaginationQueryDto())).StatusCode);

        await SeedSaleAsync(db, SaleStatus.Completed);

        var buyerSales = JsonBody.ToElement((await service.GetMySalesAsync("buyer1", new PaginationQueryDto { Filter = "Completed" })).Body);
        var sellerSales = JsonBody.ToElement((await service.GetMySalesAsync("seller1", new PaginationQueryDto { Search = "Laptop" })).Body);
        var otherSales = JsonBody.ToElement((await service.GetMySalesAsync("other", new PaginationQueryDto())).Body);

        Assert.Equal(1, buyerSales.GetProperty("data").GetProperty("items").GetArrayLength());
        Assert.Equal(1, sellerSales.GetProperty("data").GetProperty("items").GetArrayLength());
        Assert.Equal(900m, sellerSales.GetProperty("data").GetProperty("totalRevenue").GetDecimal());
        Assert.Equal(0, otherSales.GetProperty("data").GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task PayForSaleAsync_WithMissingOrInvalidOrOverdueOrInsufficientFunds()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var service = CreateService(db);
        Assert.Equal(401, (await service.PayForSaleAsync(1, null!)).StatusCode);
        Assert.Equal(404, (await service.PayForSaleAsync(99999, "buyer1")).StatusCode);

        var (_, _, sale, buyerWallet, _) = await SeedSaleAsync(db, SaleStatus.AwaitingPayment, DateTime.UtcNow.AddDays(-1));
        Assert.Equal(404, (await service.PayForSaleAsync(sale.Id, "other")).StatusCode);

        // overdue marks PaymentOverdue and returns 400
        Assert.Equal(400, (await service.PayForSaleAsync(sale.Id, "buyer1")).StatusCode);
        Assert.Equal(SaleStatus.PaymentOverdue, (await db.Sales.FindAsync(sale.Id))!.Status);

        // wrong status
        Assert.Equal(400, (await service.PayForSaleAsync(sale.Id, "buyer1")).StatusCode);

        // insufficient balance
        sale.Status = SaleStatus.AwaitingPayment;
        sale.PaymentDeadline = DateTime.UtcNow.AddDays(2);
        buyerWallet.Balance = 500m;
        buyerWallet.ReservedBalance = 0m;
        await db.SaveChangesAsync();
        Assert.Equal(400, (await service.PayForSaleAsync(sale.Id, "buyer1")).StatusCode);
    }

    [Fact]
    public async Task PayForSaleAsync_HappyPath_DeductsBalanceReleasesBuyerFundsCreatesEscrowAndDelivery()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var (product, auction, sale, buyerWallet, _) = await SeedSaleAsync(db, SaleStatus.AwaitingPayment, buyerBalance: 1500m, buyerReserved: 250m);
        db.WalletReservations.Add(new WalletReservation
        {
            WalletId = buyerWallet.Id,
            ProductId = product.Id,
            AuctionId = auction.Id,
            Type = ReservationType.BuyerFunds,
            Amount = 250m,
            Status = ReservationStatus.Reserved
        });
        await db.SaveChangesAsync();

        var service = CreateService(db);
        var result = await service.PayForSaleAsync(sale.Id, "buyer1");

        Assert.Equal(200, result.StatusCode);
        Assert.Equal(SaleStatus.Paid, (await db.Sales.FindAsync(sale.Id))!.Status);
        var updatedWallet = await db.Wallets.FindAsync(buyerWallet.Id);
        Assert.Equal(500m, updatedWallet!.Balance);
        Assert.Equal(0m, updatedWallet.ReservedBalance);

        var buyerFunds = await db.WalletReservations.SingleAsync(r => r.Type == ReservationType.BuyerFunds);
        Assert.Equal(ReservationStatus.Released, buyerFunds.Status);
        var escrow = await db.WalletReservations.SingleAsync(r => r.Type == ReservationType.SaleEscrow);
        Assert.Equal(1000m, escrow.Amount);
        Assert.Equal(ReservationStatus.Reserved, escrow.Status);
        Assert.NotNull(await db.DeliveryRecords.SingleOrDefaultAsync(d => d.SaleId == sale.Id && d.Status == DeliveryStatus.AwaitingDispatch));
        Assert.Single(await db.WalletTransactions.Where(t => t.Type == WalletTransactionType.Debit).ToListAsync());
    }

    [Fact]
    public async Task DispatchSaleAsync_GuardsAndHappyPath()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var (_, _, sale, _, _) = await SeedSaleAsync(db, SaleStatus.Paid);
        sale.PaymentSubmittedAt = DateTime.UtcNow.AddHours(-1);
        sale.SellerNotifiedAt = DateTime.UtcNow.AddHours(-1);
        await db.SaveChangesAsync();

        var service = CreateService(db);
        var validDto = new DispatchSaleDto { DispatchInfo = "Courier #123", TrackingEvidenceImage = TestFiles.CreateFile("track.jpg") };

        Assert.Equal(401, (await service.DispatchSaleAsync(sale.Id, null!, validDto)).StatusCode);
        Assert.Equal(404, (await service.DispatchSaleAsync(99999, "seller1", validDto)).StatusCode);

        var forbid = await service.DispatchSaleAsync(sale.Id, "buyer1", validDto);
        Assert.Equal(403, forbid.StatusCode);
        Assert.True(forbid.Forbid);

        Assert.Equal(400, (await service.DispatchSaleAsync(sale.Id, "seller1", new DispatchSaleDto { DispatchInfo = "" })).StatusCode);

        var ok = await service.DispatchSaleAsync(sale.Id, "seller1", validDto);
        Assert.Equal(200, ok.StatusCode);
        Assert.Equal(SaleStatus.Dispatched, (await db.Sales.FindAsync(sale.Id))!.Status);
        var delivery = await db.DeliveryRecords.SingleAsync(d => d.SaleId == sale.Id);
        Assert.Equal(DeliveryStatus.Dispatched, delivery.Status);
        Assert.Equal("/uploads/proof.jpg", delivery.TrackingEvidence);
    }

    [Fact]
    public async Task DispatchSaleAsync_WithInvalidImage_ReturnsBadRequest()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var (_, _, sale, _, _) = await SeedSaleAsync(db, SaleStatus.Paid);
        sale.PaymentSubmittedAt = DateTime.UtcNow.AddHours(-1);
        sale.SellerNotifiedAt = DateTime.UtcNow.AddHours(-1);
        await db.SaveChangesAsync();

        var imageMock = new Mock<IImageUploadService>();
        imageMock.Setup(x => x.UploadImageAsync(It.IsAny<IFormFile>())).ThrowsAsync(new ArgumentException("Image size cannot exceed 5 MB."));
        var service = CreateService(db, imageMock);

        var res = await service.DispatchSaleAsync(sale.Id, "seller1", new DispatchSaleDto { DispatchInfo = "Courier #1", TrackingEvidenceImage = TestFiles.CreateFile("huge.jpg") });
        Assert.Equal(400, res.StatusCode);
    }

    [Fact]
    public async Task ReportNonDeliveryAsync_GuardsAndHappyPath()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var (_, _, sale, _, _) = await SeedSaleAsync(db, SaleStatus.Dispatched);
        var delivery = new DeliveryRecord { SaleId = sale.Id, Status = DeliveryStatus.Dispatched, DispatchDeadline = DateTime.UtcNow.AddDays(-12), DispatchedAt = DateTime.UtcNow.AddDays(-2) };
        db.DeliveryRecords.Add(delivery);
        await db.SaveChangesAsync();

        var service = CreateService(db);
        Assert.Equal(404, (await service.ReportNonDeliveryAsync(99999, "seller1")).StatusCode);

        var forbid = await service.ReportNonDeliveryAsync(sale.Id, "buyer1");
        Assert.Equal(403, forbid.StatusCode);
        Assert.True(forbid.Forbid);

        // pickup window (10 days) not passed yet
        Assert.Equal(400, (await service.ReportNonDeliveryAsync(sale.Id, "seller1")).StatusCode);

        // after 10 days
        delivery.DispatchedAt = DateTime.UtcNow.AddDays(-11);
        await db.SaveChangesAsync();
        var ok = await service.ReportNonDeliveryAsync(sale.Id, "seller1");
        Assert.Equal(200, ok.StatusCode);
        Assert.Equal(DeliveryStatus.NonDeliveryReported, (await db.DeliveryRecords.FindAsync(delivery.Id))!.Status);
        Assert.Equal(SaleStatus.Disputed, (await db.Sales.FindAsync(sale.Id))!.Status);
        var dispute = await db.Disputes.SingleOrDefaultAsync(d => d.SaleId == sale.Id);
        Assert.NotNull(dispute);
        Assert.Equal(DisputeStatus.Open, dispute!.Status);
    }

    [Fact]
    public async Task ConfirmReceiptAsync_GuardsAndHappyPath_ReleasesDepositCreditsSellerAndPlatform()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var (product, auction, sale, buyerWallet, sellerWallet) = await SeedSaleAsync(db, SaleStatus.Dispatched);
        var platformUser = new IdentityUser { Id = "platform-id", UserName = "platform-system-account" };
        db.Users.Add(platformUser);
        var platformWallet = new Wallet { UserId = platformUser.Id, Balance = 0m, ReservedBalance = 0m };
        db.Wallets.Add(platformWallet);
        db.DeliveryRecords.Add(new DeliveryRecord { SaleId = sale.Id, Status = DeliveryStatus.Dispatched, DispatchDeadline = DateTime.UtcNow.AddDays(3), DispatchedAt = DateTime.UtcNow.AddDays(-1) });
        await db.SaveChangesAsync();

        db.WalletReservations.AddRange(
            new WalletReservation { WalletId = buyerWallet.Id, ProductId = product.Id, AuctionId = auction.Id, SaleId = sale.Id, Type = ReservationType.SaleEscrow, Amount = 1000m, Status = ReservationStatus.Reserved },
            new WalletReservation { WalletId = sellerWallet.Id, ProductId = product.Id, Type = ReservationType.SellerDeposit, Amount = 250m, Status = ReservationStatus.Reserved });
        await db.SaveChangesAsync();

        var service = CreateService(db);
        var dto = new ConfirmReceiptDto { ReceiptProofImage = TestFiles.CreateFile("receipt.jpg"), ReceiptNotes = "Received in great shape" };

        Assert.Equal(400, (await service.ConfirmReceiptAsync(sale.Id, "buyer1", new ConfirmReceiptDto())).StatusCode);
        Assert.Equal(404, (await service.ConfirmReceiptAsync(99999, "buyer1", dto)).StatusCode);

        var forbid = await service.ConfirmReceiptAsync(sale.Id, "seller1", dto);
        Assert.Equal(403, forbid.StatusCode);
        Assert.True(forbid.Forbid);

        var ok = await service.ConfirmReceiptAsync(sale.Id, "buyer1", dto);
        Assert.Equal(200, ok.StatusCode);
        Assert.Equal(SaleStatus.Completed, (await db.Sales.FindAsync(sale.Id))!.Status);
        var delivery = await db.DeliveryRecords.SingleAsync(d => d.SaleId == sale.Id);
        Assert.Equal(DeliveryStatus.ReceiptConfirmed, delivery.Status);
        Assert.Equal("Received in great shape", delivery.ReceiptNotes);
        Assert.Equal(1400m, (await db.Wallets.FindAsync(sellerWallet.Id))!.Balance);
        Assert.Equal(0m, (await db.Wallets.FindAsync(sellerWallet.Id))!.ReservedBalance);
        Assert.Equal(100m, (await db.Wallets.FindAsync(platformWallet.Id))!.Balance);
        Assert.All(await db.WalletReservations.ToListAsync(), r => Assert.Equal(ReservationStatus.Released, r.Status));
    }
}
