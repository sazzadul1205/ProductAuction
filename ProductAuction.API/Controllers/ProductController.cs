using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProductAuction.API.DTOs.Common;
using ProductAuction.API.DTOs.Product;
using ProductAuction.API.Services.Interfaces;
using System.Security.Claims;

namespace ProductAuction.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class ProductController : ControllerBase
    {
        private readonly IProductService _productService;

        public ProductController(IProductService productService)
        {
            _productService = productService;
        }

        [HttpGet("my-products")]
        [Authorize(Roles = "Seller")]
        public async Task<IActionResult> GetMyProducts([FromQuery] PaginationQueryDto query)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var result = await _productService.GetMyProductsAsync(userId!, query);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpGet("my-products/{id}")]
        [Authorize(Roles = "Seller")]
        public async Task<IActionResult> GetMyProductById(int id)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var result = await _productService.GetMyProductByIdAsync(id, userId!);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpPost]
        [Authorize(Roles = "Seller")]
        public async Task<IActionResult> CreateProduct([FromForm] CreateProductDto dto)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var result = await _productService.CreateProductAsync(userId!, dto);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpPut("{id}")]
        [Authorize(Roles = "Seller")]
        public async Task<IActionResult> UpdateProduct(int id, [FromForm] UpdateProductDto dto)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var result = await _productService.UpdateProductAsync(id, userId!, dto);
            if (result.Forbid) return Forbid();
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpPost("{id}/submit-for-approval")]
        public async Task<IActionResult> SubmitForApproval(int id)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var result = await _productService.SubmitForApprovalAsync(id, userId!);
            if (result.Forbid) return Forbid();
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpPost("{id}/withdraw")]
        public async Task<IActionResult> WithdrawSubmission(int id)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var result = await _productService.WithdrawSubmissionAsync(id, userId!);
            if (result.Forbid) return Forbid();
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpDelete("{id}")]
        [Authorize(Roles = "Seller")]
        public async Task<IActionResult> DeleteProduct(int id)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var result = await _productService.DeleteProductAsync(id, userId!);
            if (result.Forbid) return Forbid();
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpGet("pending-approval")]
        [Authorize(Roles = "Admin,Super Admin")]
        public async Task<IActionResult> GetPendingApprovalProducts([FromQuery] PaginationQueryDto query)
        {
            var result = await _productService.GetPendingApprovalProductsAsync(query);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpGet("pending-approval/{id}")]
        [Authorize(Roles = "Admin,Super Admin")]
        public async Task<IActionResult> GetPendingApprovalProductById(int id)
        {
            var result = await _productService.GetPendingApprovalProductByIdAsync(id);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpPut("{id}/approval")]
        [Authorize(Roles = "Admin,Super Admin")]
        public async Task<IActionResult> ReviewProduct(int id, [FromBody] ProductApprovalDto dto)
        {
            var result = await _productService.ReviewProductAsync(id, dto);
            return StatusCode(result.StatusCode, result.Body);
        }
    }
}
