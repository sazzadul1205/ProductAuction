using Microsoft.EntityFrameworkCore;
using ProductAuction.API.Controllers;
using ProductAuction.API.DTOs.Category;
using ProductAuction.API.DTOs.Common;
using ProductAuction.API.Models;
using ProductAuction.API.Tests.Infrastructure;

namespace ProductAuction.API.Tests.Controllers;

public class CategoryControllerTests
{
    [Fact]
    public async Task GetCategories_WithSearch_ReturnsMatchingCategoriesAndTotalCount()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        db.Categories.AddRange(
            new Category { Name = "Electronics" },
            new Category { Name = "Home Appliances" },
            new Category { Name = "Books" });
        await db.SaveChangesAsync();

        var controller = new CategoryController(db);
        var (statusCode, body) = ActionResultHelper.Unwrap(await controller.GetCategories(new PaginationQueryDto { Search = "electron" }));

        Assert.Equal(200, statusCode);
        var json = JsonBody.ToElement(body);
        Assert.Equal(200, json.GetProperty("status").GetInt32());
        Assert.Equal(1, json.GetProperty("pagination").GetProperty("totalCount").GetInt32());
        var data = json.GetProperty("data");
        Assert.Equal(1, data.GetArrayLength());
        Assert.Equal("Electronics", data[0].GetProperty("Name").GetString());
    }

    [Fact]
    public async Task GetCategories_IncludesProductCountPerCategory()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var electronics = new Category { Name = "Electronics" };
        var books = new Category { Name = "Books" };
        db.Categories.AddRange(electronics, books);
        await db.SaveChangesAsync();

        db.Products.AddRange(
            new Product { SellerId = "s1", CategoryId = electronics.Id, Title = "Phone", Description = "d", Condition = "New", StartingPrice = 100m, BuyoutPrice = 200m },
            new Product { SellerId = "s1", CategoryId = electronics.Id, Title = "Laptop", Description = "d", Condition = "Used", StartingPrice = 500m, BuyoutPrice = 900m });
        await db.SaveChangesAsync();

        var controller = new CategoryController(db);
        var (statusCode, body) = ActionResultHelper.Unwrap(await controller.GetCategories(new PaginationQueryDto()));

        Assert.Equal(200, statusCode);
        var data = JsonBody.ToElement(body).GetProperty("data");
        Assert.Equal(2, data.GetArrayLength());
        // Ordered alphabetically: Books, Electronics
        Assert.Equal("Books", data[0].GetProperty("Name").GetString());
        Assert.Equal(0, data[0].GetProperty("ProductCount").GetInt32());
        Assert.Equal("Electronics", data[1].GetProperty("Name").GetString());
        Assert.Equal(2, data[1].GetProperty("ProductCount").GetInt32());
    }

    [Fact]
    public async Task GetCategories_ClampsPageSizeTo100AndNormalizesInvalidPage()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        for (int i = 0; i < 120; i++)
            db.Categories.Add(new Category { Name = $"Cat{i:D3}" });
        await db.SaveChangesAsync();

        var controller = new CategoryController(db);
        var (statusCode, body) = ActionResultHelper.Unwrap(await controller.GetCategories(new PaginationQueryDto { Page = 0, PageSize = 500 }));

        Assert.Equal(200, statusCode);
        var json = JsonBody.ToElement(body);
        Assert.Equal(1, json.GetProperty("pagination").GetProperty("page").GetInt32());
        Assert.Equal(100, json.GetProperty("pagination").GetProperty("pageSize").GetInt32());
        Assert.Equal(120, json.GetProperty("pagination").GetProperty("totalCount").GetInt32());
        Assert.Equal(100, json.GetProperty("data").GetArrayLength());
    }

    [Fact]
    public async Task CreateCategory_WithEmptyName_ReturnsBadRequest()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var controller = new CategoryController(db);

        var (statusCode, body) = ActionResultHelper.Unwrap(await controller.CreateCategory(new CreateCategoryDto { Name = "" }));

        Assert.Equal(400, statusCode);
        Assert.NotNull(body);
    }

    [Fact]
    public async Task CreateCategory_WithWhitespaceName_ReturnsBadRequest()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var controller = new CategoryController(db);

        var (statusCode, _) = ActionResultHelper.Unwrap(await controller.CreateCategory(new CreateCategoryDto { Name = "   " }));
        Assert.Equal(400, statusCode);
    }

    [Fact]
    public async Task CreateCategory_TrimsAndChecksDuplicateCaseInsensitively()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var controller = new CategoryController(db);

        var (createdStatus, _) = ActionResultHelper.Unwrap(await controller.CreateCategory(new CreateCategoryDto { Name = "  Electronics  " }));
        Assert.Equal(200, createdStatus);
        Assert.Equal("Electronics", (await db.Categories.SingleAsync()).Name);

        var (dupStatus, _) = ActionResultHelper.Unwrap(await controller.CreateCategory(new CreateCategoryDto { Name = "electronics" }));
        Assert.Equal(400, dupStatus);
    }

    [Fact]
    public async Task CreateCategory_WithDuplicateName_ReturnsBadRequest()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        db.Categories.Add(new Category { Name = "Electronics" });
        await db.SaveChangesAsync();

        var controller = new CategoryController(db);
        var (statusCode, _) = ActionResultHelper.Unwrap(await controller.CreateCategory(new CreateCategoryDto { Name = "Electronics" }));

        Assert.Equal(400, statusCode);
    }

    [Fact]
    public async Task CreateCategory_WithNewName_SucceedsAndPersists()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var controller = new CategoryController(db);

        var (statusCode, body) = ActionResultHelper.Unwrap(await controller.CreateCategory(new CreateCategoryDto { Name = "Electronics" }));

        Assert.Equal(200, statusCode);
        var saved = await db.Categories.FirstOrDefaultAsync(c => c.Name == "Electronics");
        Assert.NotNull(saved);
        var data = JsonBody.ToElement(body).GetProperty("data");
        Assert.Equal("Electronics", data.GetProperty("Name").GetString());
        Assert.Equal(0, data.GetProperty("ProductCount").GetInt32());
    }

    [Fact]
    public async Task DeleteCategory_WithMissingId_ReturnsNotFound()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var controller = new CategoryController(db);

        var (statusCode, _) = ActionResultHelper.Unwrap(await controller.DeleteCategory(99999));

        Assert.Equal(404, statusCode);
    }

    [Fact]
    public async Task DeleteCategory_WithExistingId_SucceedsAndRemoves()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var category = new Category { Name = "ToDelete" };
        db.Categories.Add(category);
        await db.SaveChangesAsync();
        int id = category.Id;

        var controller = new CategoryController(db);
        var (statusCode, _) = ActionResultHelper.Unwrap(await controller.DeleteCategory(id));

        Assert.Equal(200, statusCode);
        Assert.Null(await db.Categories.FindAsync(id));
    }

    [Fact]
    public async Task DeleteCategory_WithExistingProducts_ReturnsBadRequest()
    {
        using var db = TestDb.CreateContext(Guid.NewGuid().ToString());
        var category = new Category { Name = "InUse" };
        db.Categories.Add(category);
        await db.SaveChangesAsync();
        db.Products.Add(new Product
        {
            SellerId = "s1",
            CategoryId = category.Id,
            Title = "Used Product",
            Description = "d",
            Condition = "New",
            StartingPrice = 100m,
            BuyoutPrice = 200m
        });
        await db.SaveChangesAsync();

        var controller = new CategoryController(db);
        var (statusCode, _) = ActionResultHelper.Unwrap(await controller.DeleteCategory(category.Id));

        Assert.Equal(400, statusCode);
        Assert.NotNull(await db.Categories.FindAsync(category.Id));
    }
}
