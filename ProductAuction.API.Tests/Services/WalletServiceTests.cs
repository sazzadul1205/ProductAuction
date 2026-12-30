using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ProductAuction.API.Data;
using ProductAuction.API.DTOs.Common;
using ProductAuction.API.DTOs.Wallet;
using ProductAuction.API.Models;
using ProductAuction.API.Models.Enums;
using ProductAuction.API.Services;
using ProductAuction.API.Tests.Infrastructure;

namespace ProductAuction.API.Tests.Services;

public class WalletServiceTests
{
    private static WalletService CreateService(AppDbContext db, Mock<IImageUploadService>? imageMock = null)
    {
        if (imageMock == null)
        {
            imageMock = new Mock<IImageUploadService>();
            imageMock.Setup(x => x.UploadImageAsync(It.IsAny<IFormFile>())).ReturnsAsync("/uploads/receipt.jpg");
        }
        return new WalletService(db, imageMock.Object, NullLogger<WalletService>.Instance);
    }

    [Fact]
    public async Task GetMyWalletAsync_WithNullUserId_ReturnsUnauthorized()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var service = CreateService(db);
        Assert.Equal(401, (await service.GetMyWalletAsync(null!)).StatusCode);
    }

    [Fact]
    public async Task GetMyWalletAsync_WithNoWallet_ReturnsNotFound()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var service = CreateService(db);
        Assert.Equal(404, (await service.GetMyWalletAsync("user1")).StatusCode);
    }

    [Fact]
    public async Task GetMyWalletAsync_WithExistingWallet_ReturnsBalanceReservedAndAvailable()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        db.Wallets.Add(new Wallet { UserId = "user1", Balance = 1000m, ReservedBalance = 250m });
        await db.SaveChangesAsync();
        var service = CreateService(db);

        var result = await service.GetMyWalletAsync("user1");

        Assert.Equal(200, result.StatusCode);
        var data = JsonBody.ToElement(result.Body).GetProperty("data");
        Assert.Equal(1000m, data.GetProperty("balance").GetDecimal());
        Assert.Equal(250m, data.GetProperty("reservedBalance").GetDecimal());
        Assert.Equal(750m, data.GetProperty("availableBalance").GetDecimal());
    }

    [Fact]
    public async Task CreateDepositRequestAsync_ValidationAndSuccess()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var service = CreateService(db);

        Assert.Equal(401, (await service.CreateDepositRequestAsync(null!, new CreateDepositRequestDto { Method = "Bank", Amount = 100m, TransactionReference = "ref", ReceiptImage = TestFiles.CreateFile() })).StatusCode);
        Assert.Equal(400, (await service.CreateDepositRequestAsync("user1", new CreateDepositRequestDto { Method = "Bank", Amount = 100m, TransactionReference = "ref", ReceiptImage = null! })).StatusCode);
        Assert.Equal(404, (await service.CreateDepositRequestAsync("user1", new CreateDepositRequestDto { Method = "Bank", Amount = 100m, TransactionReference = "ref", ReceiptImage = TestFiles.CreateFile() })).StatusCode);

        var wallet = new Wallet { UserId = "user1", Balance = 0m, ReservedBalance = 0m };
        db.Wallets.Add(wallet);
        await db.SaveChangesAsync();

        var result = await service.CreateDepositRequestAsync("user1", new CreateDepositRequestDto { Method = "Bank", Amount = 500m, TransactionReference = "ref-1", ReceiptImage = TestFiles.CreateFile() });
        Assert.Equal(200, result.StatusCode);
        var dr = await db.DepositRequests.SingleAsync();
        Assert.Equal(wallet.Id, dr.WalletId);
        Assert.Equal(500m, dr.Amount);
        Assert.Equal(DepositRequestStatus.PendingVerification, dr.Status);
    }

    [Fact]
    public async Task CreateDepositRequestAsync_WithInvalidImage_ReturnsBadRequest()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        db.Wallets.Add(new Wallet { UserId = "user1", Balance = 0m, ReservedBalance = 0m });
        await db.SaveChangesAsync();

        var imageMock = new Mock<IImageUploadService>();
        imageMock.Setup(x => x.UploadImageAsync(It.IsAny<IFormFile>())).ThrowsAsync(new ArgumentException("Only JPG, JPEG, PNG, and WEBP images are allowed."));
        var service = CreateService(db, imageMock);

        var result = await service.CreateDepositRequestAsync("user1", new CreateDepositRequestDto { Method = "Bank", Amount = 500m, TransactionReference = "ref-bad", ReceiptImage = TestFiles.CreateFile("bad.txt") });
        Assert.Equal(400, result.StatusCode);
    }

    [Fact]
    public async Task GetMyDepositRequestsAsync_FiltersByStatusAndSearch()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var service = CreateService(db);
        Assert.Equal(404, (await service.GetMyDepositRequestsAsync("user1", new PaginationQueryDto())).StatusCode);

        var wallet = new Wallet { UserId = "user1", Balance = 0m, ReservedBalance = 0m };
        db.Wallets.Add(wallet);
        await db.SaveChangesAsync();
        db.DepositRequests.AddRange(
            new DepositRequest { WalletId = wallet.Id, Method = "Bank", Amount = 100m, TransactionReference = "BK-001", ReceiptImageUrl = "", Status = DepositRequestStatus.PendingVerification, CreatedAt = DateTime.UtcNow },
            new DepositRequest { WalletId = wallet.Id, Method = "Card", Amount = 200m, TransactionReference = "CD-002", ReceiptImageUrl = "", Status = DepositRequestStatus.Approved, CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();

        var approved = JsonBody.ToElement((await service.GetMyDepositRequestsAsync("user1", new PaginationQueryDto { Filter = "Approved" })).Body);
        Assert.Equal(1, approved.GetProperty("pagination").GetProperty("totalCount").GetInt32());
        Assert.Equal("CD-002", approved.GetProperty("data")[0].GetProperty("TransactionReference").GetString());

        var bySearch = JsonBody.ToElement((await service.GetMyDepositRequestsAsync("user1", new PaginationQueryDto { Search = "BK-" })).Body);
        Assert.Equal(1, bySearch.GetProperty("data").GetArrayLength());
    }

    [Fact]
    public async Task GetMyTransactionsAsync_FiltersByTypeAndSearch()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var service = CreateService(db);
        Assert.Equal(404, (await service.GetMyTransactionsAsync("user1", new PaginationQueryDto())).StatusCode);

        var wallet = new Wallet { UserId = "user1", Balance = 500m, ReservedBalance = 0m };
        db.Wallets.Add(wallet);
        await db.SaveChangesAsync();
        db.WalletTransactions.AddRange(
            new WalletTransaction { WalletId = wallet.Id, Type = WalletTransactionType.Credit, Amount = 1000m, BalanceAfter = 1000m, Reference = "Deposit #1", CreatedAt = DateTime.UtcNow.AddMinutes(-5) },
            new WalletTransaction { WalletId = wallet.Id, Type = WalletTransactionType.Debit, Amount = 500m, BalanceAfter = 500m, Reference = "Sale #9", CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();

        var credits = JsonBody.ToElement((await service.GetMyTransactionsAsync("user1", new PaginationQueryDto { Filter = "Credit" })).Body);
        Assert.Equal(1, credits.GetProperty("data").GetArrayLength());
        Assert.Equal("Deposit #1", credits.GetProperty("data")[0].GetProperty("Reference").GetString());

        var searched = JsonBody.ToElement((await service.GetMyTransactionsAsync("user1", new PaginationQueryDto { Search = "Sale #9" })).Body);
        Assert.Equal(1, searched.GetProperty("data").GetArrayLength());
    }

    [Fact]
    public async Task GetMyReservationsAsync_FiltersByStatusAndProductTitle()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var service = CreateService(db);
        Assert.Equal(404, (await service.GetMyReservationsAsync("user1", new PaginationQueryDto())).StatusCode);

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

        var reserved = JsonBody.ToElement((await service.GetMyReservationsAsync("user1", new PaginationQueryDto { Filter = "Reserved", Search = "Watch" })).Body);
        Assert.Equal(1, reserved.GetProperty("data").GetArrayLength());
        Assert.Equal("Vintage Watch", reserved.GetProperty("data")[0].GetProperty("ProductTitle").GetString());
        Assert.Equal(100m, reserved.GetProperty("data")[0].GetProperty("Amount").GetDecimal());
    }
}
