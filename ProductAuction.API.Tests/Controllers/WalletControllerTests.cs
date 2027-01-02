using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ProductAuction.API.Controllers;
using ProductAuction.API.Data;
using ProductAuction.API.DTOs.Common;
using ProductAuction.API.DTOs.Wallet;
using ProductAuction.API.Models;
using ProductAuction.API.Models.Enums;
using ProductAuction.API.Services;
using ProductAuction.API.Tests.Infrastructure;

namespace ProductAuction.API.Tests.Controllers;

public class WalletControllerTests
{
    private static WalletController CreateController(AppDbContext db, string? userId = "user1", Mock<IImageUploadService>? imageMock = null)
    {
        if (imageMock == null)
        {
            imageMock = new Mock<IImageUploadService>();
            imageMock.Setup(x => x.UploadImageAsync(It.IsAny<IFormFile>())).ReturnsAsync("/uploads/receipt.jpg");
        }
        var controller = new WalletController(db, imageMock.Object, NullLogger<WalletController>.Instance);
        ControllerTestHelper.SetUser(controller, userId);
        return controller;
    }

    [Fact]
    public async Task GetMyWallet_WithNullUserId_ReturnsUnauthorized()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var controller = CreateController(db, null);
        Assert.Equal(401, ActionResultHelper.Unwrap(await controller.GetMyWallet()).StatusCode);
    }

    [Fact]
    public async Task GetMyWallet_WithNoWallet_ReturnsNotFound()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var controller = CreateController(db, "user1");
        Assert.Equal(404, ActionResultHelper.Unwrap(await controller.GetMyWallet()).StatusCode);
    }

    [Fact]
    public async Task GetMyWallet_WithExistingWallet_ReturnsBalanceReservedAndAvailable()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        db.Wallets.Add(new Wallet { UserId = "user1", Balance = 1000m, ReservedBalance = 250m });
        await db.SaveChangesAsync();
        var controller = CreateController(db, "user1");

        var (statusCode, body) = ActionResultHelper.Unwrap(await controller.GetMyWallet());

        Assert.Equal(200, statusCode);
        var data = JsonBody.ToElement(body).GetProperty("data");
        Assert.Equal(1000m, data.GetProperty("balance").GetDecimal());
        Assert.Equal(250m, data.GetProperty("reservedBalance").GetDecimal());
        Assert.Equal(750m, data.GetProperty("availableBalance").GetDecimal());
    }

    [Fact]
    public async Task CreateDepositRequest_ValidationAndSuccess()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var controller = CreateController(db, null);

        Assert.Equal(401, ActionResultHelper.Unwrap(await controller.CreateDepositRequest(new CreateDepositRequestDto { Method = "Bank", Amount = 100m, TransactionReference = "ref", ReceiptImage = TestFiles.CreateFile() })).StatusCode);

        ControllerTestHelper.SetUser(controller, "user1");
        Assert.Equal(400, ActionResultHelper.Unwrap(await controller.CreateDepositRequest(new CreateDepositRequestDto { Method = "Bank", Amount = 100m, TransactionReference = "ref", ReceiptImage = null! })).StatusCode);
        Assert.Equal(404, ActionResultHelper.Unwrap(await controller.CreateDepositRequest(new CreateDepositRequestDto { Method = "Bank", Amount = 100m, TransactionReference = "ref", ReceiptImage = TestFiles.CreateFile() })).StatusCode);

        var wallet = new Wallet { UserId = "user1", Balance = 0m, ReservedBalance = 0m };
        db.Wallets.Add(wallet);
        await db.SaveChangesAsync();

        var (statusCode, _) = ActionResultHelper.Unwrap(await controller.CreateDepositRequest(new CreateDepositRequestDto { Method = "Bank", Amount = 500m, TransactionReference = "ref-1", ReceiptImage = TestFiles.CreateFile() }));
        Assert.Equal(200, statusCode);
        var dr = await db.DepositRequests.SingleAsync();
        Assert.Equal(wallet.Id, dr.WalletId);
        Assert.Equal(500m, dr.Amount);
        Assert.Equal(DepositRequestStatus.PendingVerification, dr.Status);
    }

    [Fact]
    public async Task CreateDepositRequest_WithInvalidImage_ReturnsBadRequest()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        db.Wallets.Add(new Wallet { UserId = "user1", Balance = 0m, ReservedBalance = 0m });
        await db.SaveChangesAsync();

        var imageMock = new Mock<IImageUploadService>();
        imageMock.Setup(x => x.UploadImageAsync(It.IsAny<IFormFile>())).ThrowsAsync(new ArgumentException("Only JPG, JPEG, PNG, and WEBP images are allowed."));
        var controller = CreateController(db, "user1", imageMock);

        var (statusCode, _) = ActionResultHelper.Unwrap(await controller.CreateDepositRequest(new CreateDepositRequestDto { Method = "Bank", Amount = 500m, TransactionReference = "ref-bad", ReceiptImage = TestFiles.CreateFile("bad.txt") }));
        Assert.Equal(400, statusCode);
    }

    [Fact]
    public async Task GetMyDepositRequests_FiltersByStatusAndSearch()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var controller = CreateController(db, "user1");
        Assert.Equal(404, ActionResultHelper.Unwrap(await controller.GetMyDepositRequests(new PaginationQueryDto())).StatusCode);

        var wallet = new Wallet { UserId = "user1", Balance = 0m, ReservedBalance = 0m };
        db.Wallets.Add(wallet);
        await db.SaveChangesAsync();
        db.DepositRequests.AddRange(
            new DepositRequest { WalletId = wallet.Id, Method = "Bank", Amount = 100m, TransactionReference = "BK-001", ReceiptImageUrl = "", Status = DepositRequestStatus.PendingVerification, CreatedAt = DateTime.UtcNow },
            new DepositRequest { WalletId = wallet.Id, Method = "Card", Amount = 200m, TransactionReference = "CD-002", ReceiptImageUrl = "", Status = DepositRequestStatus.Approved, CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();

        var approved = JsonBody.ToElement(ActionResultHelper.Unwrap(await controller.GetMyDepositRequests(new PaginationQueryDto { Filter = "Approved" })).Body);
        Assert.Equal(1, approved.GetProperty("pagination").GetProperty("totalCount").GetInt32());
        Assert.Equal("CD-002", approved.GetProperty("data")[0].GetProperty("TransactionReference").GetString());

        var bySearch = JsonBody.ToElement(ActionResultHelper.Unwrap(await controller.GetMyDepositRequests(new PaginationQueryDto { Search = "BK-" })).Body);
        Assert.Equal(1, bySearch.GetProperty("data").GetArrayLength());
    }

    [Fact]
    public async Task GetMyTransactions_FiltersByTypeAndSearch()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var controller = CreateController(db, "user1");
        Assert.Equal(404, ActionResultHelper.Unwrap(await controller.GetMyTransactions(new PaginationQueryDto())).StatusCode);

        var wallet = new Wallet { UserId = "user1", Balance = 500m, ReservedBalance = 0m };
        db.Wallets.Add(wallet);
        await db.SaveChangesAsync();
        db.WalletTransactions.AddRange(
            new WalletTransaction { WalletId = wallet.Id, Type = WalletTransactionType.Credit, Amount = 1000m, BalanceAfter = 1000m, Reference = "Deposit #1", CreatedAt = DateTime.UtcNow.AddMinutes(-5) },
            new WalletTransaction { WalletId = wallet.Id, Type = WalletTransactionType.Debit, Amount = 500m, BalanceAfter = 500m, Reference = "Sale #9", CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();

        var credits = JsonBody.ToElement(ActionResultHelper.Unwrap(await controller.GetMyTransactions(new PaginationQueryDto { Filter = "Credit" })).Body);
        Assert.Equal(1, credits.GetProperty("data").GetArrayLength());
        Assert.Equal("Deposit #1", credits.GetProperty("data")[0].GetProperty("Reference").GetString());

        var searched = JsonBody.ToElement(ActionResultHelper.Unwrap(await controller.GetMyTransactions(new PaginationQueryDto { Search = "Sale #9" })).Body);
        Assert.Equal(1, searched.GetProperty("data").GetArrayLength());
    }

    [Fact]
    public async Task GetMyReservations_FiltersByStatusAndProductTitle()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var controller = CreateController(db, "user1");
        Assert.Equal(404, ActionResultHelper.Unwrap(await controller.GetMyReservations(new PaginationQueryDto())).StatusCode);

        var cat = new Category { Name = "Cat" };
        db.Categories.Add(cat);
        await db.SaveChangesAsync();
        var product = new Product { SellerId = "s1", CategoryId = cat.Id, Title = "Vintage Watch", Description = "d", Condition = "Used", StartingPrice = 100m, BuyoutPrice = 200m };
        db.Products.Add(product);
        var wallet = new Wallet { UserId = "user1", Balance = 500m, ReservedBalance = 100m };
        db.Wallets.Add(wallet);
        await db.SaveChangesAsync();
        db.WalletReservations.AddRange(
            new WalletReservation { WalletId = wallet.Id, ProductId = product.Id, Type = ReservationType.BuyerFunds, Amount = 100m, Status = ReservationStatus.Reserved },
            new WalletReservation { WalletId = wallet.Id, ProductId = product.Id, Type = ReservationType.SellerDeposit, Amount = 50m, Status = ReservationStatus.Released });
        await db.SaveChangesAsync();

        var reserved = JsonBody.ToElement(ActionResultHelper.Unwrap(await controller.GetMyReservations(new PaginationQueryDto { Filter = "Reserved", Search = "Watch" })).Body);
        Assert.Equal(1, reserved.GetProperty("data").GetArrayLength());
        Assert.Equal("Vintage Watch", reserved.GetProperty("data")[0].GetProperty("ProductTitle").GetString());
        Assert.Equal(100m, reserved.GetProperty("data")[0].GetProperty("Amount").GetDecimal());
    }
}
