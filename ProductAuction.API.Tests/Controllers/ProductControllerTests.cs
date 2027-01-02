using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ProductAuction.API.Controllers;
using ProductAuction.API.Data;
using ProductAuction.API.DTOs.Common;
using ProductAuction.API.DTOs.Product;
using ProductAuction.API.Models;
using ProductAuction.API.Models.Enums;
using ProductAuction.API.Services;
using ProductAuction.API.Tests.Infrastructure;

namespace ProductAuction.API.Tests.Controllers;

public class ProductControllerTests
{
    private static ProductController CreateController(AppDbContext db, string? userId = "seller1", Mock<IImageUploadService>? imageMock = null)
    {
        if (imageMock == null)
        {
            imageMock = new Mock<IImageUploadService>();
            imageMock.Setup(x => x.UploadImageAsync(It.IsAny<IFormFile>())).ReturnsAsync((IFormFile f) => $"/uploads/{f.FileName}");
            imageMock.Setup(x => x.DeleteImageAsync(It.IsAny<string>())).ReturnsAsync(true);
        }
        var controller = new ProductController(db, imageMock.Object, NullLogger<ProductController>.Instance);
        ControllerTestHelper.SetUser(controller, userId, roles: "Seller");
        return controller;
    }

    private static async Task<(AppDbContext Db, Product Product, Category Category)> SeedProductWithCategoryAsync(
        string dbName,
        ProductApprovalStatus approval = ProductApprovalStatus.Draft,
        string sellerId = "seller1")
    {
        var db = TestDb.CreateContext(dbName);
        var category = new Category { Name = "Electronics" };
        db.Categories.Add(category);
        await db.SaveChangesAsync();
        var product = new Product
        {
            SellerId = sellerId,
            CategoryId = category.Id,
            Title = "Test Product",
            Description = "desc",
            Condition = "New",
            StartingPrice = 1000m,
            BuyoutPrice = 2000m,
            ApprovalStatus = approval,
            CreatedAt = DateTime.UtcNow
        };
        db.Products.Add(product);
        await db.SaveChangesAsync();
        return (db, product, category);
    }

    [Fact]
    public async Task GetMyProducts_FiltersByOwnerApprovalSearchAndAuctionStatus()
    {
        var (db, draft, cat) = await SeedProductWithCategoryAsync(Guid.NewGuid().ToString(), ProductApprovalStatus.Draft, "seller1");
        using (db)
        {
            var approved = new Product { SellerId = "seller1", CategoryId = cat.Id, Title = "Phone", Description = "d", Condition = "New", StartingPrice = 500m, BuyoutPrice = 900m, ApprovalStatus = ProductApprovalStatus.Approved, CreatedAt = DateTime.UtcNow };
            var otherSeller = new Product { SellerId = "seller2", CategoryId = cat.Id, Title = "Secret", Description = "d", Condition = "New", StartingPrice = 500m, BuyoutPrice = 900m, ApprovalStatus = ProductApprovalStatus.Draft, CreatedAt = DateTime.UtcNow };
            db.Products.AddRange(approved, otherSeller);
            await db.SaveChangesAsync();
            db.Auctions.Add(new Auction { ProductId = approved.Id, SellerId = "seller1", Status = AuctionStatus.Active });
            await db.SaveChangesAsync();

            var controller = CreateController(db, null);
            Assert.Equal(401, ActionResultHelper.Unwrap(await controller.GetMyProducts(new PaginationQueryDto())).StatusCode);

            ControllerTestHelper.SetUser(controller, "seller1", roles: "Seller");
            var all = JsonBody.ToElement(ActionResultHelper.Unwrap(await controller.GetMyProducts(new PaginationQueryDto())).Body);
            Assert.Equal(2, all.GetProperty("pagination").GetProperty("totalCount").GetInt32());

            var draftOnly = JsonBody.ToElement(ActionResultHelper.Unwrap(await controller.GetMyProducts(new PaginationQueryDto { ApprovalStatus = "Draft" })).Body);
            Assert.Equal(1, draftOnly.GetProperty("data").GetArrayLength());
            Assert.Equal(draft.Id, draftOnly.GetProperty("data")[0].GetProperty("Id").GetInt32());

            var noAuction = JsonBody.ToElement(ActionResultHelper.Unwrap(await controller.GetMyProducts(new PaginationQueryDto { AuctionStatus = "No Auction" })).Body);
            Assert.Equal(1, noAuction.GetProperty("data").GetArrayLength());

            var bySearch = JsonBody.ToElement(ActionResultHelper.Unwrap(await controller.GetMyProducts(new PaginationQueryDto { Search = "Phone" })).Body);
            Assert.Equal(1, bySearch.GetProperty("data").GetArrayLength());
        }
    }

    [Fact]
    public async Task GetMyProductById_ReturnsOwnerProductAndBlocksOthers()
    {
        var (db, product, _) = await SeedProductWithCategoryAsync(Guid.NewGuid().ToString(), sellerId: "seller1");
        using (db)
        {
            db.ProductImages.Add(new ProductImage { ProductId = product.Id, ImageUrl = "/uploads/a.jpg", IsMain = true });
            await db.SaveChangesAsync();
            var controller = CreateController(db, null);

            Assert.Equal(401, ActionResultHelper.Unwrap(await controller.GetMyProductById(product.Id)).StatusCode);

            ControllerTestHelper.SetUser(controller, "other", roles: "Seller");
            Assert.Equal(404, ActionResultHelper.Unwrap(await controller.GetMyProductById(product.Id)).StatusCode);

            ControllerTestHelper.SetUser(controller, "seller1", roles: "Seller");
            Assert.Equal(404, ActionResultHelper.Unwrap(await controller.GetMyProductById(99999)).StatusCode);

            var ok = ActionResultHelper.Unwrap(await controller.GetMyProductById(product.Id));
            Assert.Equal(200, ok.StatusCode);
            Assert.Equal("Test Product", JsonBody.ToElement(ok.Body).GetProperty("data").GetProperty("Title").GetString());
        }
    }

    [Fact]
    public async Task CreateProduct_WithNoImages_ReturnsBadRequest()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var category = new Category { Name = "Cat" };
        db.Categories.Add(category);
        await db.SaveChangesAsync();

        var controller = CreateController(db);
        var (statusCode, _) = ActionResultHelper.Unwrap(await controller.CreateProduct(new CreateProductDto
        {
            Title = "T", Description = "D", Condition = "New", StartingPrice = 100m, BuyoutPrice = 200m, CategoryId = category.Id, Images = new List<IFormFile>()
        }));

        Assert.Equal(400, statusCode);
    }

    [Fact]
    public async Task CreateProduct_WithBuyoutBelowStarting_ReturnsBadRequest()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var category = new Category { Name = "Cat" };
        db.Categories.Add(category);
        await db.SaveChangesAsync();

        var controller = CreateController(db);
        var (statusCode, _) = ActionResultHelper.Unwrap(await controller.CreateProduct(new CreateProductDto
        {
            Title = "T", Description = "D", Condition = "New", StartingPrice = 200m, BuyoutPrice = 100m, CategoryId = category.Id,
            Images = new List<IFormFile> { TestFiles.CreateFile() }
        }));

        Assert.Equal(400, statusCode);
    }

    [Fact]
    public async Task CreateProduct_WithNonexistentCategory_ReturnsBadRequest()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var controller = CreateController(db);
        var (statusCode, _) = ActionResultHelper.Unwrap(await controller.CreateProduct(new CreateProductDto
        {
            Title = "T", Description = "D", Condition = "New", StartingPrice = 100m, BuyoutPrice = 200m, CategoryId = 99999,
            Images = new List<IFormFile> { TestFiles.CreateFile() }
        }));

        Assert.Equal(400, statusCode);
    }

    [Fact]
    public async Task CreateProduct_WithValidData_CreatesProductAndImages()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var category = new Category { Name = "Cat" };
        db.Categories.Add(category);
        await db.SaveChangesAsync();

        var controller = CreateController(db);
        var (statusCode, _) = ActionResultHelper.Unwrap(await controller.CreateProduct(new CreateProductDto
        {
            Title = "T", Description = "D", Condition = "New", StartingPrice = 100m, BuyoutPrice = 200m, CategoryId = category.Id,
            Images = new List<IFormFile> { TestFiles.CreateFile("a.jpg"), TestFiles.CreateFile("b.jpg") }, MainImageIndex = 1
        }));

        Assert.Equal(200, statusCode);
        var product = await db.Products.FirstOrDefaultAsync(p => p.SellerId == "seller1");
        Assert.NotNull(product);
        Assert.Equal(ProductApprovalStatus.Draft, product!.ApprovalStatus);
        var images = await db.ProductImages.Where(i => i.ProductId == product.Id).ToListAsync();
        Assert.Equal(2, images.Count);
        Assert.EndsWith("b.jpg", images.Single(i => i.IsMain).ImageUrl);
    }

    [Fact]
    public async Task CreateProduct_WhenSecondImageFailsUpload_Returns400DeletesFirstAndLeavesNoOrphanProduct()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var category = new Category { Name = "Cat" };
        db.Categories.Add(category);
        await db.SaveChangesAsync();

        var imageMock = new Mock<IImageUploadService>();
        imageMock.SetupSequence(x => x.UploadImageAsync(It.IsAny<IFormFile>()))
            .ReturnsAsync("/uploads/first.jpg")
            .ThrowsAsync(new ArgumentException("Only JPG, JPEG, PNG, and WEBP images are allowed."));
        imageMock.Setup(x => x.DeleteImageAsync("/uploads/first.jpg")).ReturnsAsync(true);

        var controller = CreateController(db, "seller1", imageMock);
        var (statusCode, _) = ActionResultHelper.Unwrap(await controller.CreateProduct(new CreateProductDto
        {
            Title = "Orphan?", Description = "D", Condition = "New", StartingPrice = 100m, BuyoutPrice = 200m, CategoryId = category.Id,
            Images = new List<IFormFile> { TestFiles.CreateFile("a.jpg"), TestFiles.CreateFile("bad.exe") }
        }));

        Assert.Equal(400, statusCode);
        Assert.Empty(await db.Products.ToListAsync());
        imageMock.Verify(x => x.DeleteImageAsync("/uploads/first.jpg"), Times.Once);
    }

    [Fact]
    public async Task UpdateProduct_ValidationErrors()
    {
        var (db, product, cat) = await SeedProductWithCategoryAsync(Guid.NewGuid().ToString(), approval: ProductApprovalStatus.PendingApproval, sellerId: "owner");
        using (db)
        {
            var controller = CreateController(db, "owner");
            var dto = new UpdateProductDto { Title = "T", Description = "D", Condition = "New", StartingPrice = 100m, BuyoutPrice = 200m, CategoryId = cat.Id };

            Assert.Equal(404, ActionResultHelper.Unwrap(await controller.UpdateProduct(99999, dto)).StatusCode);

            ControllerTestHelper.SetUser(controller, "other", roles: "Seller");
            Assert.Equal(403, ActionResultHelper.Unwrap(await controller.UpdateProduct(product.Id, dto)).StatusCode);

            ControllerTestHelper.SetUser(controller, "owner", roles: "Seller");
            Assert.Equal(400, ActionResultHelper.Unwrap(await controller.UpdateProduct(product.Id, dto)).StatusCode);
        }
    }

    [Fact]
    public async Task UpdateProduct_RejectedProduct_UpdatesFieldsImagesAndMovesBackToDraft()
    {
        var (db, product, cat) = await SeedProductWithCategoryAsync(Guid.NewGuid().ToString(), approval: ProductApprovalStatus.Rejected, sellerId: "seller1");
        using (db)
        {
            product.RejectionReason = "Blurry photos";
            var oldImg = new ProductImage { ProductId = product.Id, ImageUrl = "/uploads/old.jpg", IsMain = true };
            var keepImg = new ProductImage { ProductId = product.Id, ImageUrl = "/uploads/keep.jpg", IsMain = false };
            db.ProductImages.AddRange(oldImg, keepImg);
            await db.SaveChangesAsync();

            var imageMock = new Mock<IImageUploadService>();
            imageMock.Setup(x => x.UploadImageAsync(It.IsAny<IFormFile>())).ReturnsAsync("/uploads/new.jpg");
            imageMock.Setup(x => x.DeleteImageAsync("/uploads/old.jpg")).ReturnsAsync(true);
            var controller = CreateController(db, "seller1", imageMock);

            var (statusCode, _) = ActionResultHelper.Unwrap(await controller.UpdateProduct(product.Id, new UpdateProductDto
            {
                Title = "Updated Title",
                Description = "Updated Desc",
                Condition = "Like New",
                StartingPrice = 1200m,
                BuyoutPrice = 2500m,
                CategoryId = cat.Id,
                DeleteImageIds = new List<int> { oldImg.Id },
                NewImages = new List<IFormFile> { TestFiles.CreateFile("new.jpg") },
                MainImageId = keepImg.Id
            }));

            Assert.Equal(200, statusCode);
            var updated = await db.Products.FindAsync(product.Id);
            Assert.Equal("Updated Title", updated!.Title);
            Assert.Equal(ProductApprovalStatus.Draft, updated.ApprovalStatus);
            Assert.Null(updated.RejectionReason);
            var images = await db.ProductImages.Where(i => i.ProductId == product.Id).ToListAsync();
            Assert.Equal(2, images.Count);
            Assert.True(images.Single(i => i.Id == keepImg.Id).IsMain);
            imageMock.Verify(x => x.DeleteImageAsync("/uploads/old.jpg"), Times.Once);
        }
    }

    [Fact]
    public async Task SubmitForApproval_ValidationAndSuccess()
    {
        var (db, product, _) = await SeedProductWithCategoryAsync(Guid.NewGuid().ToString(), ProductApprovalStatus.Draft, "seller1");
        using (db)
        {
            var controller = CreateController(db, "seller1");
            Assert.Equal(404, ActionResultHelper.Unwrap(await controller.SubmitForApproval(99999)).StatusCode);

            ControllerTestHelper.SetUser(controller, "other", roles: "Seller");
            Assert.Equal(403, ActionResultHelper.Unwrap(await controller.SubmitForApproval(product.Id)).StatusCode);

            // insufficient balance
            ControllerTestHelper.SetUser(controller, "seller1", roles: "Seller");
            db.Wallets.Add(new Wallet { UserId = "seller1", Balance = 100m, ReservedBalance = 0m });
            await db.SaveChangesAsync();
            Assert.Equal(400, ActionResultHelper.Unwrap(await controller.SubmitForApproval(product.Id)).StatusCode);

            // top up wallet and succeed
            var wallet = await db.Wallets.FirstAsync(w => w.UserId == "seller1");
            wallet.Balance = 1000m;
            await db.SaveChangesAsync();

            var (statusCode, _) = ActionResultHelper.Unwrap(await controller.SubmitForApproval(product.Id));
            Assert.Equal(200, statusCode);
            Assert.Equal(ProductApprovalStatus.PendingApproval, (await db.Products.FindAsync(product.Id))!.ApprovalStatus);
            Assert.Equal(250m, (await db.Wallets.FindAsync(wallet.Id))!.ReservedBalance);

            // cannot submit again
            Assert.Equal(400, ActionResultHelper.Unwrap(await controller.SubmitForApproval(product.Id)).StatusCode);
        }
    }

    [Fact]
    public async Task WithdrawSubmission_ValidationAndSuccess()
    {
        var (db, product, _) = await SeedProductWithCategoryAsync(Guid.NewGuid().ToString(), ProductApprovalStatus.PendingApproval, "seller1");
        using (db)
        {
            var wallet = new Wallet { UserId = "seller1", Balance = 1000m, ReservedBalance = 250m };
            db.Wallets.Add(wallet);
            await db.SaveChangesAsync();
            db.WalletReservations.Add(new WalletReservation { WalletId = wallet.Id, ProductId = product.Id, Type = ReservationType.SellerDeposit, Amount = 250m, Status = ReservationStatus.Reserved });
            await db.SaveChangesAsync();

            var controller = CreateController(db, "seller1");
            Assert.Equal(404, ActionResultHelper.Unwrap(await controller.WithdrawSubmission(99999)).StatusCode);

            ControllerTestHelper.SetUser(controller, "other", roles: "Seller");
            Assert.Equal(403, ActionResultHelper.Unwrap(await controller.WithdrawSubmission(product.Id)).StatusCode);

            ControllerTestHelper.SetUser(controller, "seller1", roles: "Seller");
            var (statusCode, _) = ActionResultHelper.Unwrap(await controller.WithdrawSubmission(product.Id));
            Assert.Equal(200, statusCode);
            Assert.Equal(ProductApprovalStatus.Draft, (await db.Products.FindAsync(product.Id))!.ApprovalStatus);
            Assert.Equal(0m, (await db.Wallets.FindAsync(wallet.Id))!.ReservedBalance);

            // cannot withdraw draft
            Assert.Equal(400, ActionResultHelper.Unwrap(await controller.WithdrawSubmission(product.Id)).StatusCode);
        }
    }

    [Fact]
    public async Task DeleteProduct_WhenNotOwner_Returns403_AndOwnedDraftDeletes()
    {
        var (db, product, _) = await SeedProductWithCategoryAsync(Guid.NewGuid().ToString(), sellerId: "seller1");
        using (db)
        {
            db.ProductImages.Add(new ProductImage { ProductId = product.Id, ImageUrl = "/uploads/a.jpg", IsMain = true });
            await db.SaveChangesAsync();
            var imageMock = new Mock<IImageUploadService>();
            imageMock.Setup(x => x.DeleteImageAsync("/uploads/a.jpg")).ReturnsAsync(true);
            var controller = CreateController(db, "other", imageMock);

            Assert.Equal(403, ActionResultHelper.Unwrap(await controller.DeleteProduct(product.Id)).StatusCode);

            ControllerTestHelper.SetUser(controller, "seller1", roles: "Seller");
            var (statusCode, _) = ActionResultHelper.Unwrap(await controller.DeleteProduct(product.Id));
            Assert.Equal(200, statusCode);
            Assert.Null(await db.Products.FindAsync(product.Id));
            Assert.Empty(await db.ProductImages.Where(i => i.ProductId == product.Id).ToListAsync());
            imageMock.Verify(x => x.DeleteImageAsync("/uploads/a.jpg"), Times.Once);
        }
    }

    [Fact]
    public async Task GetPendingApprovalProductsAndById_ReturnOnlyPendingProducts()
    {
        var (db, pending, cat) = await SeedProductWithCategoryAsync(Guid.NewGuid().ToString(), ProductApprovalStatus.PendingApproval, "seller1");
        using (db)
        {
            var draft = new Product { SellerId = "seller1", CategoryId = cat.Id, Title = "Draft Item", Description = "d", Condition = "New", StartingPrice = 100m, BuyoutPrice = 200m, ApprovalStatus = ProductApprovalStatus.Draft };
            db.Products.Add(draft);
            await db.SaveChangesAsync();

            var controller = CreateController(db, "admin1");
            var list = JsonBody.ToElement(ActionResultHelper.Unwrap(await controller.GetPendingApprovalProducts(new PaginationQueryDto { Search = "Test" })).Body);
            Assert.Equal(1, list.GetProperty("pagination").GetProperty("totalCount").GetInt32());
            Assert.Equal(pending.Id, list.GetProperty("data")[0].GetProperty("Id").GetInt32());

            Assert.Equal(200, ActionResultHelper.Unwrap(await controller.GetPendingApprovalProductById(pending.Id)).StatusCode);
            Assert.Equal(404, ActionResultHelper.Unwrap(await controller.GetPendingApprovalProductById(draft.Id)).StatusCode);
            Assert.Equal(404, ActionResultHelper.Unwrap(await controller.GetPendingApprovalProductById(99999)).StatusCode);
        }
    }

    [Fact]
    public async Task ReviewProduct_RejectAndApproveFlows()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var category = new Category { Name = "Cat" };
        db.Categories.Add(category);
        await db.SaveChangesAsync();

        var pReject = new Product { SellerId = "seller1", CategoryId = category.Id, Title = "R", Description = "D", Condition = "New", StartingPrice = 1000m, BuyoutPrice = 2000m, ApprovalStatus = ProductApprovalStatus.PendingApproval, CreatedAt = DateTime.UtcNow };
        var pApprove = new Product { SellerId = "seller1", CategoryId = category.Id, Title = "A", Description = "D", Condition = "New", StartingPrice = 1000m, BuyoutPrice = 2000m, ApprovalStatus = ProductApprovalStatus.PendingApproval, CreatedAt = DateTime.UtcNow };
        db.Products.AddRange(pReject, pApprove);
        var wallet = new Wallet { UserId = "seller1", Balance = 1000m, ReservedBalance = 500m };
        db.Wallets.Add(wallet);
        await db.SaveChangesAsync();

        db.WalletReservations.AddRange(
            new WalletReservation { WalletId = wallet.Id, ProductId = pReject.Id, Type = ReservationType.SellerDeposit, Amount = 250m, Status = ReservationStatus.Reserved },
            new WalletReservation { WalletId = wallet.Id, ProductId = pApprove.Id, Type = ReservationType.SellerDeposit, Amount = 250m, Status = ReservationStatus.Reserved });
        await db.SaveChangesAsync();

        var controller = CreateController(db, "admin1");
        Assert.Equal(400, ActionResultHelper.Unwrap(await controller.ReviewProduct(pReject.Id, new ProductApprovalDto { Status = "Rejected", RejectionReason = "" })).StatusCode);

        Assert.Equal(200, ActionResultHelper.Unwrap(await controller.ReviewProduct(pReject.Id, new ProductApprovalDto { Status = "Rejected", RejectionReason = "Bad quality" })).StatusCode);
        Assert.Equal(ProductApprovalStatus.Rejected, (await db.Products.FindAsync(pReject.Id))!.ApprovalStatus);
        Assert.Equal("Bad quality", (await db.Products.FindAsync(pReject.Id))!.RejectionReason);
        Assert.Equal(250m, (await db.Wallets.FindAsync(wallet.Id))!.ReservedBalance);

        Assert.Equal(200, ActionResultHelper.Unwrap(await controller.ReviewProduct(pApprove.Id, new ProductApprovalDto { Status = "Approved" })).StatusCode);
        Assert.Equal(ProductApprovalStatus.Approved, (await db.Products.FindAsync(pApprove.Id))!.ApprovalStatus);
        Assert.Equal(ProductStatus.Available, (await db.Products.FindAsync(pApprove.Id))!.Status);
        Assert.NotNull(await db.Auctions.FirstOrDefaultAsync(a => a.ProductId == pApprove.Id));
    }

    [Fact]
    public async Task UpdateProduct_WithMainImageIndex_SetsNewImageAsMain()
    {
        var (db, product, cat) = await SeedProductWithCategoryAsync(Guid.NewGuid().ToString(), approval: ProductApprovalStatus.Draft, sellerId: "seller1");
        using (db)
        {
            var oldImg = new ProductImage { ProductId = product.Id, ImageUrl = "/uploads/old.jpg", IsMain = true };
            db.ProductImages.Add(oldImg);
            await db.SaveChangesAsync();

            var controller = CreateController(db, "seller1");
            var (statusCode, _) = ActionResultHelper.Unwrap(await controller.UpdateProduct(product.Id, new UpdateProductDto
            {
                Title = "Updated",
                Description = "Desc",
                Condition = "New",
                StartingPrice = 1000m,
                BuyoutPrice = 2000m,
                CategoryId = cat.Id,
                NewImages = new List<IFormFile> { TestFiles.CreateFile("first.jpg"), TestFiles.CreateFile("second.jpg") },
                MainImageIndex = 1
            }));

            Assert.Equal(200, statusCode);
            var images = await db.ProductImages.Where(i => i.ProductId == product.Id).ToListAsync();
            Assert.Single(images, i => i.IsMain);
            Assert.EndsWith("second.jpg", images.Single(i => i.IsMain).ImageUrl);
        }
    }

    [Fact]
    public async Task GetMyProducts_ReturnsRejectionReasonLatestAuctionAndCanResetForReAuction()
    {
        var (db, rejected, cat) = await SeedProductWithCategoryAsync(Guid.NewGuid().ToString(), ProductApprovalStatus.Rejected, "seller1");
        using (db)
        {
            rejected.RejectionReason = "Missing photo";
            var reauctioned = new Product
            {
                SellerId = "seller1",
                CategoryId = cat.Id,
                Title = "ReAuctioned",
                Description = "d",
                Condition = "New",
                StartingPrice = 100m,
                BuyoutPrice = 200m,
                ApprovalStatus = ProductApprovalStatus.Approved,
                CreatedAt = DateTime.UtcNow
            };
            var overdueProduct = new Product
            {
                SellerId = "seller1",
                CategoryId = cat.Id,
                Title = "OverdueItem",
                Description = "d",
                Condition = "New",
                StartingPrice = 100m,
                BuyoutPrice = 200m,
                ApprovalStatus = ProductApprovalStatus.Approved,
                CreatedAt = DateTime.UtcNow
            };
            db.Products.AddRange(reauctioned, overdueProduct);
            await db.SaveChangesAsync();

            var oldAuction = new Auction { ProductId = reauctioned.Id, SellerId = "seller1", Status = AuctionStatus.Completed, Result = AuctionResult.NoWinner };
            db.Auctions.Add(oldAuction);
            await db.SaveChangesAsync();
            var latestAuction = new Auction { ProductId = reauctioned.Id, SellerId = "seller1", Status = AuctionStatus.Active };
            db.Auctions.Add(latestAuction);

            var overdueAuction = new Auction { ProductId = overdueProduct.Id, SellerId = "seller1", Status = AuctionStatus.Completed, Result = AuctionResult.Sold, BidCount = 2 };
            db.Auctions.Add(overdueAuction);
            await db.SaveChangesAsync();
            db.Sales.Add(new Sale { AuctionId = overdueAuction.Id, ProductId = overdueProduct.Id, BuyerId = "b1", SellerId = "seller1", FinalAmount = 150m, CommissionAmount = 15m, SellerProceeds = 135m, Status = SaleStatus.PaymentOverdue });
            await db.SaveChangesAsync();

            var controller = CreateController(db, "seller1");
            var json = JsonBody.ToElement(ActionResultHelper.Unwrap(await controller.GetMyProducts(new PaginationQueryDto())).Body);
            var items = json.GetProperty("data").EnumerateArray().ToList();

            var rejItem = items.Single(i => i.GetProperty("Id").GetInt32() == rejected.Id);
            Assert.Equal("Missing photo", rejItem.GetProperty("RejectionReason").GetString());

            var reItem = items.Single(i => i.GetProperty("Id").GetInt32() == reauctioned.Id);
            Assert.Equal(latestAuction.Id, reItem.GetProperty("AuctionId").GetInt32());
            Assert.Equal("Active", reItem.GetProperty("AuctionStatus").GetString());
            Assert.False(reItem.GetProperty("CanResetForReAuction").GetBoolean());

            var odItem = items.Single(i => i.GetProperty("Id").GetInt32() == overdueProduct.Id);
            Assert.True(odItem.GetProperty("CanResetForReAuction").GetBoolean());
        }
    }
}
