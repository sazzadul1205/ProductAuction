using Microsoft.AspNetCore.Mvc;
using Moq;
using ProductAuction.API.Common;
using ProductAuction.API.Controllers;
using ProductAuction.API.DTOs.Common;
using ProductAuction.API.DTOs.Product;
using ProductAuction.API.Services.Interfaces;
using ProductAuction.API.Tests.Infrastructure;

namespace ProductAuction.API.Tests.Controllers;

public class ProductControllerTests
{
    private readonly Mock<IProductService> _serviceMock = new();
    private readonly ProductController _controller;

    public ProductControllerTests()
    {
        _controller = new ProductController(_serviceMock.Object);
        ControllerTestHelper.SetUser(_controller, "seller-1", "s@test.com", "Seller");
    }

    [Fact]
    public async Task GetMyProducts_ForwardsUserIdAndQuery()
    {
        var q = new PaginationQueryDto { Search = "phone" };
        _serviceMock.Setup(s => s.GetMyProductsAsync("seller-1", q)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.GetMyProducts(q));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.GetMyProductsAsync("seller-1", q), Times.Once);
    }

    [Fact]
    public async Task GetMyProductById_ForwardsIdAndUserId()
    {
        _serviceMock.Setup(s => s.GetMyProductByIdAsync(8, "seller-1")).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.GetMyProductById(8));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.GetMyProductByIdAsync(8, "seller-1"), Times.Once);
    }

    [Fact]
    public async Task CreateProduct_ForwardsUserIdAndDto()
    {
        var dto = new CreateProductDto { Title = "Item" };
        _serviceMock.Setup(s => s.CreateProductAsync("seller-1", dto)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.CreateProduct(dto));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.CreateProductAsync("seller-1", dto), Times.Once);
    }

    [Fact]
    public async Task UpdateProduct_Propagates403And200ObjectResult()
    {
        var dto = new UpdateProductDto { Title = "Item" };
        _serviceMock.Setup(s => s.UpdateProductAsync(8, "seller-1", dto)).ReturnsAsync(ServiceResult.Forbidden(new { status = 403 }));
        var forbidden = Assert.IsType<ObjectResult>(await _controller.UpdateProduct(8, dto));
        Assert.Equal(403, forbidden.StatusCode);

        _serviceMock.Setup(s => s.UpdateProductAsync(8, "seller-1", dto)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));
        var res = Assert.IsType<ObjectResult>(await _controller.UpdateProduct(8, dto));
        Assert.Equal(200, res.StatusCode);
    }

    [Fact]
    public async Task SubmitForApproval_Propagates403And200ObjectResult()
    {
        _serviceMock.Setup(s => s.SubmitForApprovalAsync(8, "seller-1")).ReturnsAsync(ServiceResult.Forbidden(new { status = 403 }));
        var forbidden = Assert.IsType<ObjectResult>(await _controller.SubmitForApproval(8));
        Assert.Equal(403, forbidden.StatusCode);

        _serviceMock.Setup(s => s.SubmitForApprovalAsync(8, "seller-1")).ReturnsAsync(ServiceResult.Ok(new { ok = true }));
        var res = Assert.IsType<ObjectResult>(await _controller.SubmitForApproval(8));
        Assert.Equal(200, res.StatusCode);
    }

    [Fact]
    public async Task WithdrawSubmission_Propagates403And200ObjectResult()
    {
        _serviceMock.Setup(s => s.WithdrawSubmissionAsync(8, "seller-1")).ReturnsAsync(ServiceResult.Forbidden(new { status = 403 }));
        var forbidden = Assert.IsType<ObjectResult>(await _controller.WithdrawSubmission(8));
        Assert.Equal(403, forbidden.StatusCode);

        _serviceMock.Setup(s => s.WithdrawSubmissionAsync(8, "seller-1")).ReturnsAsync(ServiceResult.Ok(new { ok = true }));
        var res = Assert.IsType<ObjectResult>(await _controller.WithdrawSubmission(8));
        Assert.Equal(200, res.StatusCode);
    }

    [Fact]
    public async Task DeleteProduct_Propagates403And200ObjectResult()
    {
        _serviceMock.Setup(s => s.DeleteProductAsync(8, "seller-1")).ReturnsAsync(ServiceResult.Forbidden(new { status = 403 }));
        var forbidden = Assert.IsType<ObjectResult>(await _controller.DeleteProduct(8));
        Assert.Equal(403, forbidden.StatusCode);

        _serviceMock.Setup(s => s.DeleteProductAsync(8, "seller-1")).ReturnsAsync(ServiceResult.Ok(new { ok = true }));
        var res = Assert.IsType<ObjectResult>(await _controller.DeleteProduct(8));
        Assert.Equal(200, res.StatusCode);
    }

    [Fact]
    public async Task GetPendingApprovalProducts_ForwardsQuery()
    {
        var q = new PaginationQueryDto { Page = 2 };
        _serviceMock.Setup(s => s.GetPendingApprovalProductsAsync(q)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.GetPendingApprovalProducts(q));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.GetPendingApprovalProductsAsync(q), Times.Once);
    }

    [Fact]
    public async Task GetPendingApprovalProductById_ForwardsId()
    {
        _serviceMock.Setup(s => s.GetPendingApprovalProductByIdAsync(8)).ReturnsAsync(ServiceResult.NotFound(new { err = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.GetPendingApprovalProductById(8));
        Assert.Equal(404, res.StatusCode);
    }

    [Fact]
    public async Task ReviewProduct_ForwardsIdAndDto()
    {
        var dto = new ProductApprovalDto { Status = "Approved" };
        _serviceMock.Setup(s => s.ReviewProductAsync(8, dto)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.ReviewProduct(8, dto));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.ReviewProductAsync(8, dto), Times.Once);
    }
}
