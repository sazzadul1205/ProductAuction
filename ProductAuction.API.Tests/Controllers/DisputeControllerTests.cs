using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ProductAuction.API.Controllers;
using ProductAuction.API.Data;
using ProductAuction.API.DTOs.Common;
using ProductAuction.API.DTOs.Dispute;
using ProductAuction.API.Models;
using ProductAuction.API.Models.Enums;
using ProductAuction.API.Services;
using ProductAuction.API.Tests.Infrastructure;

namespace ProductAuction.API.Tests.Controllers;

public class DisputeControllerTests
{
    private static DisputeController CreateController(AppDbContext db, string? userId = "buyer1", Mock<IImageUploadService>? imageMock = null, params string[] roles)
    {
        if (imageMock == null)
        {
            imageMock = new Mock<IImageUploadService>();
            imageMock.Setup(x => x.UploadImageAsync(It.IsAny<IFormFile>())).ReturnsAsync("/uploads/evidence.jpg");
        }
        var controller = new DisputeController(db, imageMock.Object, NullLogger<DisputeController>.Instance);
        ControllerTestHelper.SetUser(controller, userId, roles: roles);
        return controller;
    }

    private static async Task<(Product Product, Auction Auction, Sale Sale, Wallet BuyerWallet, Wallet SellerWallet, Wallet PlatformWallet)> SeedDisputeScenarioAsync(
        AppDbContext db,
        SaleStatus saleStatus = SaleStatus.Paid,
        DateTime? paymentDeadline = null,
        DateTime? paymentSubmittedAt = null)
    {
        var cat = new Category { Name = "Electronics" };
        db.Categories.Add(cat);
        await db.SaveChangesAsync();

        var product = new Product { SellerId = "seller1", CategoryId = cat.Id, Title = "Camera", Description = "d", Condition = "Used", StartingPrice = 1000m, BuyoutPrice = 2000m, ApprovalStatus = ProductApprovalStatus.Approved, Status = ProductStatus.Unavailable };
        db.Products.Add(product);
        await db.SaveChangesAsync();

        var auction = new Auction { ProductId = product.Id, SellerId = "seller1", Status = AuctionStatus.Completed, Result = AuctionResult.Sold, WinnerId = "buyer1" };
        db.Auctions.Add(auction);
        await db.SaveChangesAsync();

        var platformUser = new IdentityUser { Id = "platform-id", UserName = "platform-system-account" };
        db.Users.Add(platformUser);

        var buyerWallet = new Wallet { UserId = "buyer1", Balance = 1000m, ReservedBalance = 0m };
        var sellerWallet = new Wallet { UserId = "seller1", Balance = 1000m, ReservedBalance = 250m };
        var platformWallet = new Wallet { UserId = platformUser.Id, Balance = 0m, ReservedBalance = 0m };
        db.Wallets.AddRange(buyerWallet, sellerWallet, platformWallet);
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
            PaymentSubmittedAt = paymentSubmittedAt,
            CreatedAt = DateTime.UtcNow
        };
        db.Sales.Add(sale);
        await db.SaveChangesAsync();

        return (product, auction, sale, buyerWallet, sellerWallet, platformWallet);
    }

    [Fact]
    public async Task GetAllDisputes_FiltersByStatusAndSearchAndReturnsSummary()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var (_, _, sale, _, _, _) = await SeedDisputeScenarioAsync(db);
        db.Disputes.AddRange(
            new Dispute { SaleId = sale.Id, ProductId = sale.ProductId, RaisedBy = "buyer1", Complaint = "Damaged lens", Status = DisputeStatus.Open, CreatedAt = DateTime.UtcNow },
            new Dispute { SaleId = sale.Id, ProductId = sale.ProductId, RaisedBy = "seller1", Complaint = "Late pickup", Status = DisputeStatus.UnderReview, CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();

        var controller = CreateController(db, "admin1", roles: "Admin");
        var (statusCode, body) = ActionResultHelper.Unwrap(await controller.GetAllDisputes(new PaginationQueryDto { Filter = "Open", Search = "damaged" }));

        Assert.Equal(200, statusCode);
        var json = JsonBody.ToElement(body);
        Assert.Equal(1, json.GetProperty("pagination").GetProperty("totalCount").GetInt32());
        Assert.Equal(1, json.GetProperty("summary").GetProperty("openCount").GetInt32());
        Assert.Equal(1, json.GetProperty("summary").GetProperty("underReviewCount").GetInt32());
    }

    [Fact]
    public async Task CreateDispute_ValidatesAndCreatesDisputeWithEvidence()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var (_, _, sale, _, _, _) = await SeedDisputeScenarioAsync(db, SaleStatus.AwaitingPayment, DateTime.UtcNow.AddDays(2));
        var controller = CreateController(db, null);

        Assert.Equal(401, ActionResultHelper.Unwrap(await controller.CreateDispute(new CreateDisputeDto())).StatusCode);

        ControllerTestHelper.SetUser(controller, "buyer1", roles: "Buyer");
        Assert.Equal(400, ActionResultHelper.Unwrap(await controller.CreateDispute(null!)).StatusCode);
        Assert.Equal(404, ActionResultHelper.Unwrap(await controller.CreateDispute(new CreateDisputeDto { SaleId = 99999 })).StatusCode);

        ControllerTestHelper.SetUser(controller, "stranger", roles: "Buyer");
        Assert.Equal(403, ActionResultHelper.Unwrap(await controller.CreateDispute(new CreateDisputeDto { SaleId = sale.Id })).StatusCode);

        ControllerTestHelper.SetUser(controller, "buyer1", roles: "Buyer");
        Assert.Equal(400, ActionResultHelper.Unwrap(await controller.CreateDispute(new CreateDisputeDto { SaleId = sale.Id })).StatusCode);

        sale.Status = SaleStatus.Paid;
        await db.SaveChangesAsync();
        // seller cannot raise before payment deadline
        ControllerTestHelper.SetUser(controller, "seller1", roles: "Seller");
        Assert.Equal(400, ActionResultHelper.Unwrap(await controller.CreateDispute(new CreateDisputeDto { SaleId = sale.Id, Complaint = "Issue" })).StatusCode);

        ControllerTestHelper.SetUser(controller, "buyer1", roles: "Buyer");
        var ok = ActionResultHelper.Unwrap(await controller.CreateDispute(new CreateDisputeDto { SaleId = sale.Id, Complaint = "Broken screen", EvidenceImage = TestFiles.CreateFile("e.jpg") }));
        Assert.Equal(200, ok.StatusCode);
        var dispute = await db.Disputes.SingleAsync();
        Assert.Equal("/uploads/evidence.jpg", dispute.EvidenceUrl);
        Assert.Equal(SaleStatus.Disputed, (await db.Sales.FindAsync(sale.Id))!.Status);

        // duplicate blocked
        Assert.Equal(400, ActionResultHelper.Unwrap(await controller.CreateDispute(new CreateDisputeDto { SaleId = sale.Id, Complaint = "Again" })).StatusCode);
    }

    [Fact]
    public async Task GetDisputeByIdAndMessages_AndSendDisputeMessage_EnforcePartyAccessAndStatus()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var (_, _, sale, _, _, _) = await SeedDisputeScenarioAsync(db, SaleStatus.Disputed);
        var dispute = new Dispute { SaleId = sale.Id, ProductId = sale.ProductId, RaisedBy = "buyer1", Complaint = "C", Status = DisputeStatus.Open, CreatedAt = DateTime.UtcNow };
        db.Disputes.Add(dispute);
        await db.SaveChangesAsync();

        var controller = CreateController(db, "buyer1", roles: "Buyer");
        Assert.Equal(404, ActionResultHelper.Unwrap(await controller.GetDisputeById(99999)).StatusCode);
        Assert.Equal(200, ActionResultHelper.Unwrap(await controller.GetDisputeById(dispute.Id)).StatusCode);
        Assert.Equal(400, ActionResultHelper.Unwrap(await controller.SendDisputeMessage(dispute.Id, new CreateDisputeMessageDto { Body = "Hi" })).StatusCode);

        ControllerTestHelper.SetUser(controller, "stranger", roles: "Buyer");
        Assert.Equal(403, ActionResultHelper.Unwrap(await controller.GetDisputeById(dispute.Id)).StatusCode);
        Assert.Equal(403, ActionResultHelper.Unwrap(await controller.GetDisputeMessages(dispute.Id)).StatusCode);

        dispute.Status = DisputeStatus.UnderReview;
        await db.SaveChangesAsync();

        Assert.Equal(403, ActionResultHelper.Unwrap(await controller.SendDisputeMessage(dispute.Id, new CreateDisputeMessageDto { Body = "Hi" })).StatusCode);

        ControllerTestHelper.SetUser(controller, "buyer1", roles: "Buyer");
        var sent = ActionResultHelper.Unwrap(await controller.SendDisputeMessage(dispute.Id, new CreateDisputeMessageDto { Body = "Here is proof", Attachment = TestFiles.CreateFile("a.jpg") }));
        Assert.Equal(200, sent.StatusCode);

        ControllerTestHelper.SetUser(controller, "seller1", roles: "Seller");
        var msgs = JsonBody.ToElement(ActionResultHelper.Unwrap(await controller.GetDisputeMessages(dispute.Id)).Body).GetProperty("data");
        Assert.Equal(1, msgs.GetArrayLength());
        Assert.Equal("Buyer", msgs[0].GetProperty("senderRole").GetString());
        Assert.Equal("/uploads/evidence.jpg", msgs[0].GetProperty("attachmentUrl").GetString());
    }

    [Fact]
    public async Task AdminStaffAndSuperAdminAccess_EnforcesAssignmentAndAutoAssignsOnFirstMessage()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var (_, _, sale, _, _, _) = await SeedDisputeScenarioAsync(db, SaleStatus.Disputed);
        var dispute = new Dispute { SaleId = sale.Id, ProductId = sale.ProductId, RaisedBy = "buyer1", Complaint = "C", Status = DisputeStatus.UnderReview, CreatedAt = DateTime.UtcNow };
        db.Disputes.Add(dispute);
        await db.SaveChangesAsync();

        var controller = CreateController(db, "mod1", roles: "Moderator");

        // Unassigned dispute: any staff role can view and message; first staff message auto-assigns
        Assert.Equal(200, ActionResultHelper.Unwrap(await controller.GetDisputeById(dispute.Id)).StatusCode);
        Assert.Equal(200, ActionResultHelper.Unwrap(await controller.GetDisputeMessages(dispute.Id)).StatusCode);
        Assert.Equal(200, ActionResultHelper.Unwrap(await controller.SendDisputeMessage(dispute.Id, new CreateDisputeMessageDto { Body = "Looking into it" })).StatusCode);
        Assert.Equal("mod1", (await db.Disputes.FindAsync(dispute.Id))!.AssignedAdminId);
        Assert.Contains(await db.DisputeMessages.ToListAsync(), m => m.SenderRole == "System");

        // Another regular admin is blocked (403)
        ControllerTestHelper.SetUser(controller, "admin2", roles: "Admin");
        Assert.Equal(403, ActionResultHelper.Unwrap(await controller.GetDisputeById(dispute.Id)).StatusCode);
        Assert.Equal(403, ActionResultHelper.Unwrap(await controller.GetDisputeMessages(dispute.Id)).StatusCode);
        Assert.Equal(403, ActionResultHelper.Unwrap(await controller.SendDisputeMessage(dispute.Id, new CreateDisputeMessageDto { Body = "Hijack" })).StatusCode);

        // Super Admin can always view and message
        ControllerTestHelper.SetUser(controller, "super1", roles: "Super Admin");
        Assert.Equal(200, ActionResultHelper.Unwrap(await controller.GetDisputeById(dispute.Id)).StatusCode);
        Assert.Equal(200, ActionResultHelper.Unwrap(await controller.GetDisputeMessages(dispute.Id)).StatusCode);
        Assert.Equal(200, ActionResultHelper.Unwrap(await controller.SendDisputeMessage(dispute.Id, new CreateDisputeMessageDto { Body = "Override" })).StatusCode);
    }

    [Fact]
    public async Task CreateDisputeAndSendMessage_WithInvalidImage_Returns400()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var (_, _, sale, _, _, _) = await SeedDisputeScenarioAsync(db, SaleStatus.Paid);
        var imageMock = new Mock<IImageUploadService>();
        imageMock.Setup(x => x.UploadImageAsync(It.IsAny<IFormFile>())).ThrowsAsync(new ArgumentException("Invalid file type."));
        var controller = CreateController(db, "buyer1", imageMock, "Buyer");

        var createRes = ActionResultHelper.Unwrap(await controller.CreateDispute(new CreateDisputeDto { SaleId = sale.Id, Complaint = "Issue", EvidenceImage = TestFiles.CreateFile("bad.txt") }));
        Assert.Equal(400, createRes.StatusCode);

        var dispute = new Dispute { SaleId = sale.Id, ProductId = sale.ProductId, RaisedBy = "buyer1", Complaint = "C", Status = DisputeStatus.UnderReview, CreatedAt = DateTime.UtcNow };
        db.Disputes.Add(dispute);
        await db.SaveChangesAsync();

        var msgRes = ActionResultHelper.Unwrap(await controller.SendDisputeMessage(dispute.Id, new CreateDisputeMessageDto { Body = "Proof", Attachment = TestFiles.CreateFile("bad.txt") }));
        Assert.Equal(400, msgRes.StatusCode);
    }

    [Fact]
    public async Task ResolveDispute_SellerFaultWithPenalty_RefundsEscrowAndAppliesPenalty()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var (product, _, sale, buyerWallet, sellerWallet, platformWallet) = await SeedDisputeScenarioAsync(db, SaleStatus.Disputed, paymentSubmittedAt: DateTime.UtcNow.AddDays(-1));
        var dispute = new Dispute { SaleId = sale.Id, ProductId = product.Id, RaisedBy = "buyer1", Complaint = "Not sent", Status = DisputeStatus.UnderReview, CreatedAt = DateTime.UtcNow };
        db.Disputes.Add(dispute);
        db.WalletReservations.AddRange(
            new WalletReservation { WalletId = buyerWallet.Id, ProductId = product.Id, AuctionId = sale.AuctionId, SaleId = sale.Id, Type = ReservationType.SaleEscrow, Amount = 1000m, Status = ReservationStatus.Reserved },
            new WalletReservation { WalletId = sellerWallet.Id, ProductId = product.Id, Type = ReservationType.SellerDeposit, Amount = 250m, Status = ReservationStatus.Reserved });
        await db.SaveChangesAsync();

        var controller = CreateController(db, "admin1", roles: "Admin");

        // validation guards
        Assert.Equal(400, ActionResultHelper.Unwrap(await controller.ResolveDispute(dispute.Id, new ResolveDisputeDto { FaultType = "Bad", AdminDecision = "d" })).StatusCode);
        Assert.Equal(400, ActionResultHelper.Unwrap(await controller.ResolveDispute(dispute.Id, new ResolveDisputeDto { FaultType = "System", AdminDecision = "d", ApplyPenalty = true })).StatusCode);
        Assert.Equal(400, ActionResultHelper.Unwrap(await controller.ResolveDispute(dispute.Id, new ResolveDisputeDto { FaultType = "Seller", AdminDecision = "" })).StatusCode);

        var ok = ActionResultHelper.Unwrap(await controller.ResolveDispute(dispute.Id, new ResolveDisputeDto { FaultType = "Seller", AdminDecision = "Seller failed to ship", ApplyPenalty = true }));

        Assert.Equal(200, ok.StatusCode);
        Assert.Equal(DisputeStatus.Resolved, (await db.Disputes.FindAsync(dispute.Id))!.Status);
        Assert.Equal(SaleStatus.Refunded, (await db.Sales.FindAsync(sale.Id))!.Status);
        // buyer: 1000 initial + 1000 escrow refund + 200 (80% of 250 penalty) = 2200
        Assert.Equal(2200m, (await db.Wallets.FindAsync(buyerWallet.Id))!.Balance);
        // seller: 1000 initial - 250 penalty = 750; reserved 0
        Assert.Equal(750m, (await db.Wallets.FindAsync(sellerWallet.Id))!.Balance);
        Assert.Equal(0m, (await db.Wallets.FindAsync(sellerWallet.Id))!.ReservedBalance);
        // platform: 50 (20% of 250 penalty)
        Assert.Equal(50m, (await db.Wallets.FindAsync(platformWallet.Id))!.Balance);
        Assert.Single(await db.Penalties.ToListAsync());
    }

    [Fact]
    public async Task ResolveDispute_BuyerFaultWithPenalty_SplitsBuyerDeposit()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var (product, auction, sale, buyerWallet, sellerWallet, platformWallet) = await SeedDisputeScenarioAsync(db, SaleStatus.Disputed, paymentSubmittedAt: null);
        buyerWallet.ReservedBalance = 250m;
        db.WalletReservations.Add(new WalletReservation { WalletId = buyerWallet.Id, ProductId = product.Id, AuctionId = auction.Id, Type = ReservationType.BuyerFunds, Amount = 250m, Status = ReservationStatus.Reserved });
        var dispute = new Dispute { SaleId = sale.Id, ProductId = product.Id, RaisedBy = "seller1", Complaint = "Buyer ghosted", Status = DisputeStatus.UnderReview, CreatedAt = DateTime.UtcNow };
        db.Disputes.Add(dispute);
        await db.SaveChangesAsync();

        var controller = CreateController(db, "admin1", roles: "Admin");
        var ok = ActionResultHelper.Unwrap(await controller.ResolveDispute(dispute.Id, new ResolveDisputeDto { FaultType = "Buyer", AdminDecision = "Buyer did not pay", ApplyPenalty = true }));

        Assert.Equal(200, ok.StatusCode);
        Assert.Equal(750m, (await db.Wallets.FindAsync(buyerWallet.Id))!.Balance);
        Assert.Equal(0m, (await db.Wallets.FindAsync(buyerWallet.Id))!.ReservedBalance);
        Assert.Equal(1200m, (await db.Wallets.FindAsync(sellerWallet.Id))!.Balance);
        Assert.Equal(50m, (await db.Wallets.FindAsync(platformWallet.Id))!.Balance);
        Assert.Equal(DisputeStatus.Resolved, (await db.Disputes.FindAsync(dispute.Id))!.Status);
    }

    [Fact]
    public async Task ResolveDispute_SystemFault_RefundsEscrowWithoutPenalty()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var (product, _, sale, buyerWallet, _, _) = await SeedDisputeScenarioAsync(db, SaleStatus.Disputed, paymentSubmittedAt: DateTime.UtcNow.AddDays(-1));
        db.WalletReservations.Add(new WalletReservation { WalletId = buyerWallet.Id, ProductId = product.Id, AuctionId = sale.AuctionId, SaleId = sale.Id, Type = ReservationType.SaleEscrow, Amount = 1000m, Status = ReservationStatus.Reserved });
        var dispute = new Dispute { SaleId = sale.Id, ProductId = product.Id, RaisedBy = "buyer1", Complaint = "Glitch", Status = DisputeStatus.UnderReview, CreatedAt = DateTime.UtcNow };
        db.Disputes.Add(dispute);
        await db.SaveChangesAsync();

        var controller = CreateController(db, "admin1", roles: "Admin");
        var ok = ActionResultHelper.Unwrap(await controller.ResolveDispute(dispute.Id, new ResolveDisputeDto { FaultType = "System", AdminDecision = "Refund issued", ApplyPenalty = false }));

        Assert.Equal(200, ok.StatusCode);
        Assert.Equal(2000m, (await db.Wallets.FindAsync(buyerWallet.Id))!.Balance);
        Assert.Empty(await db.Penalties.ToListAsync());
    }

    [Fact]
    public async Task SendDisputeMessage_AllowsImageOnlyAndRejectsEmptyBodyWithoutAttachment()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var (_, _, sale, _, _, _) = await SeedDisputeScenarioAsync(db, SaleStatus.Disputed);
        var dispute = new Dispute { SaleId = sale.Id, ProductId = sale.ProductId, RaisedBy = "buyer1", Complaint = "C", Status = DisputeStatus.UnderReview, CreatedAt = DateTime.UtcNow };
        db.Disputes.Add(dispute);
        await db.SaveChangesAsync();

        var controller = CreateController(db, "buyer1", roles: "Buyer");

        var emptyRes = ActionResultHelper.Unwrap(await controller.SendDisputeMessage(dispute.Id, new CreateDisputeMessageDto { Body = "   ", Attachment = null }));
        Assert.Equal(400, emptyRes.StatusCode);

        var imgOnlyRes = ActionResultHelper.Unwrap(await controller.SendDisputeMessage(dispute.Id, new CreateDisputeMessageDto { Body = "", Attachment = TestFiles.CreateFile("proof.jpg") }));
        Assert.Equal(200, imgOnlyRes.StatusCode);
    }
}
