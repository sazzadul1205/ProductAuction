using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProductAuction.API.DTOs.Category;
using ProductAuction.API.DTOs.Common;
using ProductAuction.API.Services.Interfaces;

namespace ProductAuction.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class CategoryController : ControllerBase
    {
        private readonly ICategoryService _categoryService;

        public CategoryController(ICategoryService categoryService)
        {
            _categoryService = categoryService;
        }

        [HttpGet]
        public async Task<IActionResult> GetCategories([FromQuery] PaginationQueryDto query)
        {
            var result = await _categoryService.GetCategoriesAsync(query);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpPost]
        [Authorize(Roles = "Admin,Super Admin")]
        public async Task<IActionResult> CreateCategory(CreateCategoryDto dto)
        {
            var result = await _categoryService.CreateCategoryAsync(dto);
            return StatusCode(result.StatusCode, result.Body);
        }

        [HttpDelete("{id}")]
        [Authorize(Roles = "Admin,Super Admin")]
        public async Task<IActionResult> DeleteCategory(int id)
        {
            var result = await _categoryService.DeleteCategoryAsync(id);
            return StatusCode(result.StatusCode, result.Body);
        }
    }
}
