using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using ProductAuction.API.DTOs.Admin;
using ProductAuction.API.DTOs.Common;
using ProductAuction.API.DTOs.Wallet;
using ProductAuction.API.Models;
using ProductAuction.API.Models.Enums;
using ProductAuction.API.Services;
using ProductAuction.API.Tests.Infrastructure;

namespace ProductAuction.API.Tests.Services;

public class AdminServiceTests
{
    private static AdminService CreateService(IdentityTestHarness harness) =>
        new(harness.UserManager, harness.Db, NullLogger<AdminService>.Instance);

    [Fact]
    public async Task GetDashboardAsync_AggregatesCountsAndPlatformBalance()
    {
        using var harness = new IdentityTestHarness();
        var platform = await harness.CreateUserAsync("platform@sys.local", userName: "platform-system-account");
        await harness.CreateUserAsync("buyer@test.com", roles: "Buyer");
        harness.Db.Wallets.Add(new Wallet { UserId = platform.Id, Balance = 750m, ReservedBalance = 0m });

        var cat = new Category { Name = "Cat" };
        harness.Db.Categories.Add(cat);
        await harness.Db.SaveChangesAsync();
        var p = new Product { SellerId = "s1", CategoryId = cat.Id, Title = "P", Description = "d", Condition = "New", StartingPrice = 100m, BuyoutPrice = 200m, ApprovalStatus = ProductApprovalStatus.PendingApproval };
        harness.Db.Products.Add(p);
        harness.Db.DepositRequests.Add(new DepositRequest { WalletId = 1, Method = "Bank", Amount = 100m, TransactionReference = "r", ReceiptImageUrl = "", Status = DepositRequestStatus.PendingVerification, CreatedAt = DateTime.UtcNow });
        harness.Db.UserProfiles.Add(new UserProfile { UserId = "u1", FullName = "U1", VerificationStatus = VerificationStatus.PendingReview });
        harness.Db.Auctions.Add(new Auction { ProductId = p.Id, SellerId = "s1", Status = AuctionStatus.Active });
        harness.Db.Disputes.Add(new Dispute { SaleId = 1, ProductId = p.Id, RaisedBy = "b1", Complaint = "C", Status = DisputeStatus.Open, CreatedAt = DateTime.UtcNow });
        await harness.Db.SaveChangesAsync();

        var service = CreateService(harness);
        var result = await service.GetDashboardAsync();

        Assert.Equal(200, result.StatusCode);
        var data = JsonBody.ToElement(result.Body).GetProperty("data");
        Assert.Equal(1, data.GetProperty("totalUsers").GetInt32());
        Assert.Equal(1, data.GetProperty("pendingProducts").GetInt32());
        Assert.Equal(1, data.GetProperty("pendingDeposits").GetInt32());
        Assert.Equal(1, data.GetProperty("pendingVerifications").GetInt32());
        Assert.Equal(1, data.GetProperty("activeAuctions").GetInt32());
        Assert.Equal(1, data.GetProperty("openDisputes").GetInt32());
        Assert.Equal(750m, data.GetProperty("platformBalance").GetDecimal());
    }

    [Fact]
    public async Task CreateAdminAsync_EnforcesRoleGuardsAndCreatesStaff()
    {
        using var harness = new IdentityTestHarness();
        await harness.EnsureRoleAsync("Admin");
        await harness.EnsureRoleAsync("Super Admin");
        await harness.EnsureRoleAsync("Support");
        var service = CreateService(harness);

        Assert.Equal(400, (await service.CreateAdminAsync(new CreateAdminDto { Role = "Buyer", Email = "a@t.com", Password = "Password@123!", FullName = "A" }, "sa", true)).StatusCode);
        Assert.Equal(403, (await service.CreateAdminAsync(new CreateAdminDto { Role = "Admin", Email = "a@t.com", Password = "Password@123!", FullName = "A" }, "ad", false)).StatusCode);

        var ok = await service.CreateAdminAsync(new CreateAdminDto { Role = "Admin", Email = "newadmin@test.com", Password = "Password@123!", FullName = "New Admin" }, "sa", true);
        Assert.Equal(200, ok.StatusCode);
        var created = await harness.UserManager.FindByEmailAsync("newadmin@test.com");
        Assert.NotNull(created);
        Assert.True(await harness.UserManager.IsInRoleAsync(created!, "Admin"));

        Assert.Equal(400, (await service.CreateAdminAsync(new CreateAdminDto { Role = "Admin", Email = "newadmin@test.com", Password = "Password@123!", FullName = "Dup" }, "sa", true)).StatusCode);
    }

    [Fact]
    public async Task EditUserAsync_EnforcesGuardsAndLastAdminProtection()
    {
        using var harness = new IdentityTestHarness();
        await harness.EnsureRoleAsync("Support");
        var buyer = await harness.CreateUserAsync("buyer@test.com", roles: "Buyer");
        var onlyAdmin = await harness.CreateUserAsync("admin@test.com", roles: "Admin");
        var service = CreateService(harness);

        Assert.Equal(404, (await service.EditUserAsync("missing", new AdminEditUserDto { Email = "x@t.com", FullName = "X", Role = "Support" }, "sa", true)).StatusCode);
        Assert.Equal(400, (await service.EditUserAsync(buyer.Id, new AdminEditUserDto { Email = "buyer@test.com", FullName = "B", Role = "Support" }, "sa", true)).StatusCode);
        Assert.Equal(403, (await service.EditUserAsync(onlyAdmin.Id, new AdminEditUserDto { Email = "admin@test.com", FullName = "A", Role = "Support" }, "ad", false)).StatusCode);
        // last admin cannot be demoted
        Assert.Equal(400, (await service.EditUserAsync(onlyAdmin.Id, new AdminEditUserDto { Email = "admin@test.com", FullName = "A", Role = "Support" }, "sa", true)).StatusCode);

        var ok = await service.EditUserAsync(onlyAdmin.Id, new AdminEditUserDto { Email = "admin2@test.com", FullName = "Admin Updated", Role = "Admin" }, "sa", true);
        Assert.Equal(200, ok.StatusCode);
        Assert.Equal("admin2@test.com", (await harness.UserManager.FindByIdAsync(onlyAdmin.Id))!.Email);
    }

    [Fact]
    public async Task ResetUserPasswordAsync_GuardsPlatformBuyerSellerAndRequiresSuperAdminForStaffAdmins()
    {
        using var harness = new IdentityTestHarness();
        var platform = await harness.CreateUserAsync("platform@sys.local", userName: "platform-system-account");
        var buyer = await harness.CreateUserAsync("buyer@test.com", roles: "Buyer");
        var admin = await harness.CreateUserAsync("admin@test.com", "OldPass@123!", roles: "Admin");
        var superAdmin = await harness.CreateUserAsync("super@test.com", "OldPass@123!", roles: "Super Admin");
        var service = CreateService(harness);

        Assert.Equal(404, (await service.ResetUserPasswordAsync("missing", new AdminResetPasswordDto { NewPassword = "NewPass@123!" }, true)).StatusCode);
        Assert.Equal(400, (await service.ResetUserPasswordAsync(platform.Id, new AdminResetPasswordDto { NewPassword = "NewPass@123!" }, true)).StatusCode);
        Assert.Equal(400, (await service.ResetUserPasswordAsync(buyer.Id, new AdminResetPasswordDto { NewPassword = "NewPass@123!" }, true)).StatusCode);

        // Regular Admin cannot reset Admin or Super Admin password
        Assert.Equal(403, (await service.ResetUserPasswordAsync(admin.Id, new AdminResetPasswordDto { NewPassword = "NewPass@123!" }, false)).StatusCode);
        Assert.Equal(403, (await service.ResetUserPasswordAsync(superAdmin.Id, new AdminResetPasswordDto { NewPassword = "NewPass@123!" }, false)).StatusCode);

        // Super Admin can reset Admin password
        var ok = await service.ResetUserPasswordAsync(admin.Id, new AdminResetPasswordDto { NewPassword = "NewPass@123!" }, true);
        Assert.Equal(200, ok.StatusCode);
        Assert.True(await harness.UserManager.CheckPasswordAsync(admin, "NewPass@123!"));
    }

    [Fact]
    public async Task GetAllUsersAsync_ExcludesPlatformAccountAndFiltersByRoleAndSearch()
    {
        using var harness = new IdentityTestHarness();
        await harness.CreateUserAsync("platform@sys.local", userName: "platform-system-account");
        var buyer = await harness.CreateUserAsync("alice@test.com", roles: "Buyer");
        await harness.CreateUserAsync("bob@test.com", roles: "Seller");
        harness.Db.UserProfiles.Add(new UserProfile { UserId = buyer.Id, FullName = "Alice Wonderland", City = "Dhaka" });
        harness.Db.Wallets.Add(new Wallet { UserId = buyer.Id, Balance = 300m, ReservedBalance = 50m });
        await harness.Db.SaveChangesAsync();

        var service = CreateService(harness);
        var all = JsonBody.ToElement((await service.GetAllUsersAsync(new PaginationQueryDto())).Body);
        Assert.Equal(2, all.GetProperty("pagination").GetProperty("totalCount").GetInt32());

        var filtered = JsonBody.ToElement((await service.GetAllUsersAsync(new PaginationQueryDto { Filter = "Buyer", Search = "Wonderland" })).Body);
        Assert.Equal(1, filtered.GetProperty("pagination").GetProperty("totalCount").GetInt32());
        Assert.Equal(250m, filtered.GetProperty("data")[0].GetProperty("wallet").GetProperty("availableBalance").GetDecimal());
    }

    [Fact]
    public async Task SetUserLockAsync_ValidatesAndAppliesTempPermAndUnlock()
    {
        using var harness = new IdentityTestHarness();
        var user = await harness.CreateUserAsync("lock@test.com", roles: "Buyer");
        var service = CreateService(harness);

        Assert.Equal(404, (await service.SetUserLockAsync("missing", new AdminUserLockDto { IsLocked = true, IsPermanent = true })).StatusCode);
        Assert.Equal(400, (await service.SetUserLockAsync(user.Id, new AdminUserLockDto { IsLocked = true, IsPermanent = false, DurationMinutes = 0 })).StatusCode);
        Assert.Equal(400, (await service.SetUserLockAsync(user.Id, new AdminUserLockDto { IsLocked = true, IsPermanent = true, DurationMinutes = 10 })).StatusCode);

        var tempLock = await service.SetUserLockAsync(user.Id, new AdminUserLockDto { IsLocked = true, IsPermanent = false, DurationMinutes = 30 });
        Assert.Equal(200, tempLock.StatusCode);
        Assert.True(await harness.UserManager.IsLockedOutAsync(user));

        var permLock = await service.SetUserLockAsync(user.Id, new AdminUserLockDto { IsLocked = true, IsPermanent = true });
        Assert.Equal(200, permLock.StatusCode);
        Assert.Equal(DateTimeOffset.MaxValue, (await harness.UserManager.FindByIdAsync(user.Id))!.LockoutEnd);

        var unlock = await service.SetUserLockAsync(user.Id, new AdminUserLockDto { IsLocked = false });
        Assert.Equal(200, unlock.StatusCode);
        Assert.False(await harness.UserManager.IsLockedOutAsync(user));
    }

    [Fact]
    public async Task GetAllAuctionsForAdminAsync_FiltersNeedsScheduleAndSearch()
    {
        using var harness = new IdentityTestHarness();
        var cat = new Category { Name = "Cat" };
        harness.Db.Categories.Add(cat);
        await harness.Db.SaveChangesAsync();
        var p1 = new Product { SellerId = "s1", CategoryId = cat.Id, Title = "Needs Time", Description = "d", Condition = "New", StartingPrice = 100m, BuyoutPrice = 200m };
        var p2 = new Product { SellerId = "s1", CategoryId = cat.Id, Title = "Done Item", Description = "d", Condition = "New", StartingPrice = 100m, BuyoutPrice = 200m };
        harness.Db.Products.AddRange(p1, p2);
        await harness.Db.SaveChangesAsync();
        harness.Db.Auctions.AddRange(
            new Auction { ProductId = p1.Id, SellerId = "s1", Status = AuctionStatus.Upcoming, StartTime = null },
            new Auction { ProductId = p2.Id, SellerId = "s1", Status = AuctionStatus.Completed, StartTime = DateTime.UtcNow.AddDays(-2), EndTime = DateTime.UtcNow.AddDays(-1) });
        await harness.Db.SaveChangesAsync();

        var service = CreateService(harness);
        var res = JsonBody.ToElement((await service.GetAllAuctionsForAdminAsync(new PaginationQueryDto { Filter = "NeedsSchedule", Search = "Needs" })).Body);
        Assert.Equal(1, res.GetProperty("pagination").GetProperty("totalCount").GetInt32());
        Assert.Equal("Needs Time", res.GetProperty("data")[0].GetProperty("productTitle").GetString());
    }

    [Fact]
    public async Task StartDisputeReviewAsync_TransitionsOpenDisputeToUnderReview()
    {
        using var harness = new IdentityTestHarness();
        var d = new Dispute { SaleId = 1, ProductId = 1, RaisedBy = "b1", Complaint = "Issue", Status = DisputeStatus.Open, CreatedAt = DateTime.UtcNow };
        harness.Db.Disputes.Add(d);
        await harness.Db.SaveChangesAsync();
        var service = CreateService(harness);

        Assert.Equal(401, (await service.StartDisputeReviewAsync(d.Id, null!)).StatusCode);
        Assert.Equal(404, (await service.StartDisputeReviewAsync(99999, "admin1")).StatusCode);

        var ok = await service.StartDisputeReviewAsync(d.Id, "admin1");
        Assert.Equal(200, ok.StatusCode);
        var updated = await harness.Db.Disputes.FindAsync(d.Id);
        Assert.Equal(DisputeStatus.UnderReview, updated!.Status);
        Assert.Equal("admin1", updated.AssignedAdminId);

        Assert.Equal(400, (await service.StartDisputeReviewAsync(d.Id, "admin1")).StatusCode);
    }

    [Fact]
    public async Task GetDepositRequestsAndReviewDepositRequest_ApproveAndReject()
    {
        using var harness = new IdentityTestHarness();
        var user = await harness.CreateUserAsync("dep@test.com", roles: "Buyer");
        harness.Db.UserProfiles.Add(new UserProfile { UserId = user.Id, FullName = "Dep User" });
        var wallet = new Wallet { UserId = user.Id, Balance = 100m, ReservedBalance = 0m };
        harness.Db.Wallets.Add(wallet);
        await harness.Db.SaveChangesAsync();

        var dApprove = new DepositRequest { WalletId = wallet.Id, Method = "Bank", Amount = 500m, TransactionReference = "R1", ReceiptImageUrl = "", Status = DepositRequestStatus.PendingVerification, CreatedAt = DateTime.UtcNow };
        var dReject = new DepositRequest { WalletId = wallet.Id, Method = "Bank", Amount = 200m, TransactionReference = "R2", ReceiptImageUrl = "", Status = DepositRequestStatus.PendingVerification, CreatedAt = DateTime.UtcNow };
        harness.Db.DepositRequests.AddRange(dApprove, dReject);
        await harness.Db.SaveChangesAsync();

        var service = CreateService(harness);
        var list = JsonBody.ToElement((await service.GetDepositRequestsAsync("PendingVerification", 1, 20)).Body);
        Assert.Equal(2, list.GetProperty("pagination").GetProperty("totalCount").GetInt32());

        Assert.Equal(404, (await service.ReviewDepositRequestAsync(99999, new ReviewDepositRequestDto { Status = "Approved" })).StatusCode);
        Assert.Equal(400, (await service.ReviewDepositRequestAsync(dReject.Id, new ReviewDepositRequestDto { Status = "Rejected", RejectionReason = "" })).StatusCode);

        var rej = await service.ReviewDepositRequestAsync(dReject.Id, new ReviewDepositRequestDto { Status = "Rejected", RejectionReason = "Invalid slip" });
        Assert.Equal(200, rej.StatusCode);
        Assert.Equal(DepositRequestStatus.Rejected, (await harness.Db.DepositRequests.FindAsync(dReject.Id))!.Status);

        var app = await service.ReviewDepositRequestAsync(dApprove.Id, new ReviewDepositRequestDto { Status = "Approved" });
        Assert.Equal(200, app.StatusCode);
        Assert.Equal(600m, (await harness.Db.Wallets.FindAsync(wallet.Id))!.Balance);
        Assert.Single(await harness.Db.WalletTransactions.Where(t => t.Type == WalletTransactionType.Credit).ToListAsync());

        // already reviewed
        Assert.Equal(400, (await service.ReviewDepositRequestAsync(dApprove.Id, new ReviewDepositRequestDto { Status = "Approved" })).StatusCode);
    }

    [Fact]
    public async Task GetAllTransactionsAndReservations_ReturnSeededRecordsAndTotals()
    {
        using var harness = new IdentityTestHarness();
        var user = await harness.CreateUserAsync("tx@test.com", roles: "Buyer");
        harness.Db.UserProfiles.Add(new UserProfile { UserId = user.Id, FullName = "Tx User" });
        var wallet = new Wallet { UserId = user.Id, Balance = 1000m, ReservedBalance = 200m };
        harness.Db.Wallets.Add(wallet);
        var cat = new Category { Name = "Cat" };
        harness.Db.Categories.Add(cat);
        await harness.Db.SaveChangesAsync();
        var p = new Product { SellerId = "s1", CategoryId = cat.Id, Title = "Ring", Description = "d", Condition = "New", StartingPrice = 100m, BuyoutPrice = 200m };
        harness.Db.Products.Add(p);
        await harness.Db.SaveChangesAsync();

        harness.Db.WalletTransactions.Add(new WalletTransaction { WalletId = wallet.Id, Type = WalletTransactionType.Credit, Amount = 1000m, BalanceAfter = 1000m, Reference = "Deposit-1", CreatedAt = DateTime.UtcNow });
        harness.Db.WalletReservations.Add(new WalletReservation { WalletId = wallet.Id, ProductId = p.Id, Type = ReservationType.BuyerFunds, Amount = 200m, Status = ReservationStatus.Reserved });
        await harness.Db.SaveChangesAsync();

        var service = CreateService(harness);
        var txRes = JsonBody.ToElement((await service.GetAllTransactionsAsync(new PaginationQueryDto { Filter = "Credit", Search = "Tx User" })).Body);
        Assert.Equal(1, txRes.GetProperty("pagination").GetProperty("totalCount").GetInt32());
        Assert.Equal(1000m, txRes.GetProperty("data").GetProperty("totalVolume").GetDecimal());
        Assert.Equal(200m, txRes.GetProperty("data").GetProperty("totalBuyerDeposits").GetDecimal());

        var resv = JsonBody.ToElement((await service.GetAllReservationsAsync(new PaginationQueryDto { Search = "Ring" })).Body);
        Assert.Equal(1, resv.GetProperty("pagination").GetProperty("totalCount").GetInt32());
        Assert.Equal("Ring", resv.GetProperty("data")[0].GetProperty("ProductTitle").GetString());
    }

    [Fact]
    public async Task GetPlatformWalletAsync_HandlesMissingAndReturnsAggregatedBalances()
    {
        using var harness = new IdentityTestHarness();
        var service = CreateService(harness);
        Assert.Equal(404, (await service.GetPlatformWalletAsync(new PaginationQueryDto())).StatusCode);

        var platform = await harness.CreateUserAsync("platform@sys.local", userName: "platform-system-account");
        Assert.Equal(404, (await service.GetPlatformWalletAsync(new PaginationQueryDto())).StatusCode);

        var seller = await harness.CreateUserAsync("seller@test.com", roles: "Seller");
        var buyer = await harness.CreateUserAsync("buyer@test.com", roles: "Buyer");
        var pWallet = new Wallet { UserId = platform.Id, Balance = 500m, ReservedBalance = 0m };
        harness.Db.Wallets.AddRange(
            pWallet,
            new Wallet { UserId = seller.Id, Balance = 1000m, ReservedBalance = 100m },
            new Wallet { UserId = buyer.Id, Balance = 2000m, ReservedBalance = 200m });
        await harness.Db.SaveChangesAsync();
        harness.Db.WalletTransactions.Add(new WalletTransaction { WalletId = pWallet.Id, Type = WalletTransactionType.Commission, Amount = 500m, BalanceAfter = 500m, Reference = "Comm-1", CreatedAt = DateTime.UtcNow });
        await harness.Db.SaveChangesAsync();

        var ok = await service.GetPlatformWalletAsync(new PaginationQueryDto { Filter = "Commission" });
        Assert.Equal(200, ok.StatusCode);
        var data = JsonBody.ToElement(ok.Body).GetProperty("data");
        Assert.Equal(500m, data.GetProperty("wallet").GetProperty("Balance").GetDecimal());
        Assert.Equal(900m, data.GetProperty("sellerBalances").GetProperty("balance").GetDecimal());
        Assert.Equal(1000m, data.GetProperty("sellerBalances").GetProperty("total").GetDecimal());
        Assert.Equal(1800m, data.GetProperty("buyerBalances").GetProperty("balance").GetDecimal());
        Assert.Equal(2000m, data.GetProperty("buyerBalances").GetProperty("total").GetDecimal());
        Assert.Equal(1, data.GetProperty("transactions").GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task GetUserRoleCountsAsync_CountsRolesExcludingPlatformAccount()
    {
        using var harness = new IdentityTestHarness();
        await harness.CreateUserAsync("platform@sys.local", userName: "platform-system-account", roles: "Admin");
        await harness.CreateUserAsync("a@test.com", roles: "Admin");
        await harness.CreateUserAsync("s@test.com", roles: "Seller");
        await harness.CreateUserAsync("b1@test.com", roles: "Buyer");
        await harness.CreateUserAsync("b2@test.com", roles: "Buyer");
        await harness.CreateUserAsync("mod@test.com", roles: "Moderator");

        var service = CreateService(harness);
        var result = await service.GetUserRoleCountsAsync();

        Assert.Equal(200, result.StatusCode);
        var data = JsonBody.ToElement(result.Body).GetProperty("data");
        Assert.Equal(1, data.GetProperty("admin").GetInt32());
        Assert.Equal(2, data.GetProperty("staff").GetInt32());
        Assert.Equal(1, data.GetProperty("seller").GetInt32());
        Assert.Equal(2, data.GetProperty("buyer").GetInt32());
    }
}
