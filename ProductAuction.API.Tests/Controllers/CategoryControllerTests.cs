using Microsoft.AspNetCore.Mvc;
using Moq;
using ProductAuction.API.Common;
using ProductAuction.API.Controllers;
using ProductAuction.API.DTOs.Category;
using ProductAuction.API.DTOs.Common;
using ProductAuction.API.Services.Interfaces;

namespace ProductAuction.API.Tests.Controllers;

public class CategoryControllerTests
{
    private readonly Mock<ICategoryService> _serviceMock = new();
    private readonly CategoryController _controller;

    public CategoryControllerTests()
    {
        _controller = new CategoryController(_serviceMock.Object);
    }

    [Fact]
    public async Task GetCategories_ForwardsQuery()
    {
        var q = new PaginationQueryDto { Search = "elec" };
        _serviceMock.Setup(s => s.GetCategoriesAsync(q)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.GetCategories(q));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.GetCategoriesAsync(q), Times.Once);
    }

    [Fact]
    public async Task CreateCategory_ForwardsDto()
    {
        var dto = new CreateCategoryDto { Name = "Books" };
        _serviceMock.Setup(s => s.CreateCategoryAsync(dto)).ReturnsAsync(ServiceResult.BadRequest(new { err = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.CreateCategory(dto));
        Assert.Equal(400, res.StatusCode);
        _serviceMock.Verify(s => s.CreateCategoryAsync(dto), Times.Once);
    }

    [Fact]
    public async Task DeleteCategory_ForwardsId()
    {
        _serviceMock.Setup(s => s.DeleteCategoryAsync(4)).ReturnsAsync(ServiceResult.NotFound(new { err = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.DeleteCategory(4));
        Assert.Equal(404, res.StatusCode);
        _serviceMock.Verify(s => s.DeleteCategoryAsync(4), Times.Once);
    }
}
