using ProductAuction.API.Services.Interfaces;
using Microsoft.EntityFrameworkCore;
using ProductAuction.API.Common;
using ProductAuction.API.Data;
using ProductAuction.API.DTOs.Category;
using ProductAuction.API.DTOs.Common;
using ProductAuction.API.Models;

namespace ProductAuction.API.Services
{
    public class CategoryService : ICategoryService
    {
        private readonly AppDbContext _context;

        public CategoryService(AppDbContext context)
        {
            _context = context;
        }

        public async Task<ServiceResult> GetCategoriesAsync(PaginationQueryDto query)
        {
            var page = query.Page < 1 ? 1 : query.Page;
            var pageSize = query.PageSize < 1 ? 20 : (query.PageSize > 100 ? 100 : query.PageSize);
            var search = query.Search;

            var categoriesQuery = _context.Categories.AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                categoriesQuery = categoriesQuery.Where(c => c.Name.ToLower().Contains(term));
            }

            var totalCount = await categoriesQuery.CountAsync();

            var categories = await categoriesQuery
                .OrderBy(c => c.Name)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(c => new
                {
                    c.Id,
                    c.Name,
                    ProductCount = _context.Products.Count(p => p.CategoryId == c.Id)
                })
                .ToListAsync();

            return ServiceResult.Ok(new
            {
                status = 200,
                message = "Categories retrieved successfully.",
                data = categories,
                pagination = new
                {
                    page,
                    pageSize,
                    totalCount
                }
            });
        }

        public async Task<ServiceResult> CreateCategoryAsync(CreateCategoryDto dto)
        {
            var name = dto.Name?.Trim() ?? string.Empty;

            if (string.IsNullOrWhiteSpace(name))
            {
                return ServiceResult.BadRequest(new
                {
                    status = 400,
                    message = "Category name is required."
                });
            }

            bool exists = await _context.Categories.AnyAsync(c => c.Name.ToLower() == name.ToLower());
            if (exists)
            {
                return ServiceResult.BadRequest(new
                {
                    status = 400,
                    message = "This category already exists."
                });
            }

            var category = new Category
            {
                Name = name
            };

            _context.Categories.Add(category);
            await _context.SaveChangesAsync();

            return ServiceResult.Ok(new
            {
                status = 200,
                message = "Category created successfully.",
                data = new { category.Id, category.Name, ProductCount = 0 }
            });
        }

        public async Task<ServiceResult> DeleteCategoryAsync(int id)
        {
            var category = await _context.Categories.FirstOrDefaultAsync(c => c.Id == id);

            if (category == null)
            {
                return ServiceResult.NotFound(new
                {
                    status = 404,
                    message = "Category not found."
                });
            }

            if (await _context.Products.AnyAsync(p => p.CategoryId == id))
            {
                return ServiceResult.BadRequest(new
                {
                    status = 400,
                    message = "Cannot delete category because products are currently using it."
                });
            }

            _context.Categories.Remove(category);
            await _context.SaveChangesAsync();

            return ServiceResult.Ok(new
            {
                status = 200,
                message = "Category deleted successfully."
            });
        }
    }
}



