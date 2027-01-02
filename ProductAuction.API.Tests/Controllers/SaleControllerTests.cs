using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ProductAuction.API.Controllers;
using ProductAuction.API.Data;
using ProductAuction.API.DTOs.Common;
using ProductAuction.API.DTOs.Sale;
using ProductAuction.API.Models;
using ProductAuction.API.Models.Enums;
using ProductAuction.API.Services;
using ProductAuction.API.Tests.Infrastructure;

namespace ProductAuction.API.Tests.Controllers;

public class SaleControllerTests
{
    private static SaleController CreateController(AppDbContext db, string? userId = "buyer1", Mock<IImageUploadService>? imageMock = null)
    {
        if (imageMock == null)
        {
            imageMock = new Mock<IImageUploadService>();
            imageMock.Setup(x => x.UploadImageAsync(It.IsAny<IFormFile>())).ReturnsAsync("/uploads/proof.jpg");
        }
        var controller = new SaleController(db, imageMock.Object, NullLogger<SaleController>.Instance);
        ControllerTestHelper.SetUser(controller, userId);
        return controller;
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
    public async Task GetSales_WithEmptyAndSeededSales_FiltersAndAggregatesCounts()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var controller = CreateController(db, "admin1");
        Assert.Equal(200, ActionResultHelper.Unwrap(await controller.GetSales(new SalesQueryDto())).StatusCode);

        var (_, _, paidSale, _, _) = await SeedSaleAsync(db, SaleStatus.Paid);
        db.UserProfiles.AddRange(
            new UserProfile { UserId = "buyer1", FullName = "Bob Buyer" },
            new UserProfile { UserId = "seller1", FullName = "Sam Seller" });
        db.DeliveryRecords.Add(new DeliveryRecord { SaleId = paidSale.Id, Status = DeliveryStatus.AwaitingDispatch, DispatchDeadline = DateTime.UtcNow.AddDays(5) });
        await db.SaveChangesAsync();

        var (statusCode, body) = ActionResultHelper.Unwrap(await controller.GetSales(new SalesQueryDto { Filter = "InProgress", DeliveryStatus = "AwaitingDispatch", Search = "Bob" }));
        Assert.Equal(200, statusCode);
        var data = JsonBody.ToElement(body).GetProperty("data");
        Assert.Equal(1, data.GetProperty("items").GetArrayLength());
        Assert.Equal(1, data.GetProperty("totalSalesCount").GetInt32());
        Assert.Equal(1, data.GetProperty("activeDeliveriesCount").GetInt32());
    }

    [Fact]
    public async Task GetMySales_ReturnsSalesForBuyerOrSellerOnly()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var controller = CreateController(db, null);
        Assert.Equal(401, ActionResultHelper.Unwrap(await controller.GetMySales(new PaginationQueryDto())).StatusCode);

        await SeedSaleAsync(db, SaleStatus.Completed);

        ControllerTestHelper.SetUser(controller, "buyer1");
        var buyerSales = JsonBody.ToElement(ActionResultHelper.Unwrap(await controller.GetMySales(new PaginationQueryDto { Filter = "Completed" })).Body);

        ControllerTestHelper.SetUser(controller, "seller1");
        var sellerSales = JsonBody.ToElement(ActionResultHelper.Unwrap(await controller.GetMySales(new PaginationQueryDto { Search = "Laptop" })).Body);

        ControllerTestHelper.SetUser(controller, "other");
        var otherSales = JsonBody.ToElement(ActionResultHelper.Unwrap(await controller.GetMySales(new PaginationQueryDto())).Body);

        Assert.Equal(1, buyerSales.GetProperty("data").GetProperty("items").GetArrayLength());
        Assert.Equal(1, sellerSales.GetProperty("data").GetProperty("items").GetArrayLength());
        Assert.Equal(900m, sellerSales.GetProperty("data").GetProperty("totalRevenue").GetDecimal());
        Assert.Equal(0, otherSales.GetProperty("data").GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task PayForSale_WithMissingOrInvalidOrOverdueOrInsufficientFunds()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var controller = CreateController(db, null);
        Assert.Equal(401, ActionResultHelper.Unwrap(await controller.PayForSale(1)).StatusCode);

        ControllerTestHelper.SetUser(controller, "buyer1");
        Assert.Equal(404, ActionResultHelper.Unwrap(await controller.PayForSale(99999)).StatusCode);

        var (_, _, sale, buyerWallet, _) = await SeedSaleAsync(db, SaleStatus.AwaitingPayment, DateTime.UtcNow.AddDays(-1));
        ControllerTestHelper.SetUser(controller, "other");
        Assert.Equal(404, ActionResultHelper.Unwrap(await controller.PayForSale(sale.Id)).StatusCode);

        // overdue marks PaymentOverdue and returns 400
        ControllerTestHelper.SetUser(controller, "buyer1");
        Assert.Equal(400, ActionResultHelper.Unwrap(await controller.PayForSale(sale.Id)).StatusCode);
        Assert.Equal(SaleStatus.PaymentOverdue, (await db.Sales.FindAsync(sale.Id))!.Status);

        // wrong status
        Assert.Equal(400, ActionResultHelper.Unwrap(await controller.PayForSale(sale.Id)).StatusCode);

        // insufficient balance
        sale.Status = SaleStatus.AwaitingPayment;
        sale.PaymentDeadline = DateTime.UtcNow.AddDays(2);
        buyerWallet.Balance = 500m;
        buyerWallet.ReservedBalance = 0m;
        await db.SaveChangesAsync();
        Assert.Equal(400, ActionResultHelper.Unwrap(await controller.PayForSale(sale.Id)).StatusCode);
    }

    [Fact]
    public async Task PayForSale_HappyPath_DeductsBalanceReleasesBuyerFundsCreatesEscrowAndDelivery()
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

        var controller = CreateController(db, "buyer1");
        var (statusCode, _) = ActionResultHelper.Unwrap(await controller.PayForSale(sale.Id));

        Assert.Equal(200, statusCode);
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
    public async Task DispatchSale_GuardsReturnsForbidAndHappyPath()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var (_, _, sale, _, _) = await SeedSaleAsync(db, SaleStatus.Paid);
        sale.PaymentSubmittedAt = DateTime.UtcNow.AddHours(-1);
        sale.SellerNotifiedAt = DateTime.UtcNow.AddHours(-1);
        await db.SaveChangesAsync();

        var controller = CreateController(db, null);
        var validDto = new DispatchSaleDto { DispatchInfo = "Courier #123", TrackingEvidenceImage = TestFiles.CreateFile("track.jpg") };

        Assert.Equal(401, ActionResultHelper.Unwrap(await controller.DispatchSale(sale.Id, validDto)).StatusCode);

        ControllerTestHelper.SetUser(controller, "seller1");
        Assert.Equal(404, ActionResultHelper.Unwrap(await controller.DispatchSale(99999, validDto)).StatusCode);

        ControllerTestHelper.SetUser(controller, "buyer1");
        Assert.IsType<ForbidResult>(await controller.DispatchSale(sale.Id, validDto));

        ControllerTestHelper.SetUser(controller, "seller1");
        Assert.Equal(400, ActionResultHelper.Unwrap(await controller.DispatchSale(sale.Id, new DispatchSaleDto { DispatchInfo = "" })).StatusCode);

        var (statusCode, _) = ActionResultHelper.Unwrap(await controller.DispatchSale(sale.Id, validDto));
        Assert.Equal(200, statusCode);
        Assert.Equal(SaleStatus.Dispatched, (await db.Sales.FindAsync(sale.Id))!.Status);
        var delivery = await db.DeliveryRecords.SingleAsync(d => d.SaleId == sale.Id);
        Assert.Equal(DeliveryStatus.Dispatched, delivery.Status);
        Assert.Equal("/uploads/proof.jpg", delivery.TrackingEvidence);
    }

    [Fact]
    public async Task DispatchSale_WithInvalidImage_ReturnsBadRequest()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var (_, _, sale, _, _) = await SeedSaleAsync(db, SaleStatus.Paid);
        sale.PaymentSubmittedAt = DateTime.UtcNow.AddHours(-1);
        sale.SellerNotifiedAt = DateTime.UtcNow.AddHours(-1);
        await db.SaveChangesAsync();

        var imageMock = new Mock<IImageUploadService>();
        imageMock.Setup(x => x.UploadImageAsync(It.IsAny<IFormFile>())).ThrowsAsync(new ArgumentException("Image size cannot exceed 5 MB."));
        var controller = CreateController(db, "seller1", imageMock);

        var (statusCode, _) = ActionResultHelper.Unwrap(await controller.DispatchSale(sale.Id, new DispatchSaleDto { DispatchInfo = "Courier #1", TrackingEvidenceImage = TestFiles.CreateFile("huge.jpg") }));
        Assert.Equal(400, statusCode);
    }

    [Fact]
    public async Task ReportNonDelivery_GuardsReturnsForbidAndHappyPath()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var (_, _, sale, _, _) = await SeedSaleAsync(db, SaleStatus.Dispatched);
        var delivery = new DeliveryRecord { SaleId = sale.Id, Status = DeliveryStatus.Dispatched, DispatchDeadline = DateTime.UtcNow.AddDays(-12), DispatchedAt = DateTime.UtcNow.AddDays(-2) };
        db.DeliveryRecords.Add(delivery);
        await db.SaveChangesAsync();

        var controller = CreateController(db, "seller1");
        Assert.Equal(404, ActionResultHelper.Unwrap(await controller.ReportNonDelivery(99999)).StatusCode);

        ControllerTestHelper.SetUser(controller, "buyer1");
        Assert.IsType<ForbidResult>(await controller.ReportNonDelivery(sale.Id));

        // pickup window (10 days) not passed yet
        ControllerTestHelper.SetUser(controller, "seller1");
        Assert.Equal(400, ActionResultHelper.Unwrap(await controller.ReportNonDelivery(sale.Id)).StatusCode);

        // after 10 days
        delivery.DispatchedAt = DateTime.UtcNow.AddDays(-11);
        await db.SaveChangesAsync();
        var (statusCode, _) = ActionResultHelper.Unwrap(await controller.ReportNonDelivery(sale.Id));
        Assert.Equal(200, statusCode);
        Assert.Equal(DeliveryStatus.NonDeliveryReported, (await db.DeliveryRecords.FindAsync(delivery.Id))!.Status);
        Assert.Equal(SaleStatus.Disputed, (await db.Sales.FindAsync(sale.Id))!.Status);
        var dispute = await db.Disputes.SingleOrDefaultAsync(d => d.SaleId == sale.Id);
        Assert.NotNull(dispute);
        Assert.Equal(DisputeStatus.Open, dispute!.Status);
    }

    [Fact]
    public async Task ConfirmReceipt_GuardsReturnsForbidAndHappyPath_ReleasesDepositCreditsSellerAndPlatform()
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

        var controller = CreateController(db, "buyer1");
        var dto = new ConfirmReceiptDto { ReceiptProofImage = TestFiles.CreateFile("receipt.jpg"), ReceiptNotes = "Received in great shape" };

        Assert.Equal(400, ActionResultHelper.Unwrap(await controller.ConfirmReceipt(sale.Id, new ConfirmReceiptDto())).StatusCode);
        Assert.Equal(404, ActionResultHelper.Unwrap(await controller.ConfirmReceipt(99999, dto)).StatusCode);

        ControllerTestHelper.SetUser(controller, "seller1");
        Assert.IsType<ForbidResult>(await controller.ConfirmReceipt(sale.Id, dto));

        ControllerTestHelper.SetUser(controller, "buyer1");
        var (statusCode, _) = ActionResultHelper.Unwrap(await controller.ConfirmReceipt(sale.Id, dto));
        Assert.Equal(200, statusCode);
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
