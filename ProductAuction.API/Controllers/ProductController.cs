using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ProductAuction.API.Data;
using ProductAuction.API.DTOs.Common;
using ProductAuction.API.DTOs.Product;
using ProductAuction.API.Models;
using ProductAuction.API.Models.Enums;
using ProductAuction.API.Services;
using System.Security.Claims;

namespace ProductAuction.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class ProductController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly IImageUploadService _imageUploadService;
        private readonly ILogger<ProductController> _logger;

        public ProductController(AppDbContext context, IImageUploadService imageUploadService, ILogger<ProductController> logger)
        {
            _context = context;
            _imageUploadService = imageUploadService;
            _logger = logger;
        }

        [HttpGet("my-products")]
        [Authorize(Roles = "Seller")]
        public async Task<IActionResult> GetMyProducts([FromQuery] PaginationQueryDto query)
        {
            var userId = User?.FindFirstValue(ClaimTypes.NameIdentifier);
            if (userId == null) return Unauthorized(new { status = 401, message = "User identity was not found in the token." });

            var page = query.Page < 1 ? 1 : query.Page;
            var pageSize = query.PageSize < 1 ? 20 : (query.PageSize > 100 ? 100 : query.PageSize);
            var search = query.Search;
            var approvalStatus = query.ApprovalStatus ?? query.Filter ?? query.Status;
            var auctionStatus = query.AuctionStatus;

            var productsQuery = _context.Products.Where(p => p.SellerId == userId).AsNoTracking().AsQueryable();

            if (!string.IsNullOrWhiteSpace(approvalStatus) && approvalStatus != "All" && Enum.TryParse<ProductApprovalStatus>(approvalStatus, ignoreCase: true, out var parsedApproval))
                productsQuery = productsQuery.Where(p => p.ApprovalStatus == parsedApproval);

            if (!string.IsNullOrWhiteSpace(search)) { var term = search.Trim(); productsQuery = productsQuery.Where(p => p.Title.Contains(term)); }

            if (!string.IsNullOrWhiteSpace(auctionStatus) && auctionStatus != "All")
            {
                if (auctionStatus == "No Auction") productsQuery = productsQuery.Where(p => !_context.Auctions.Any(a => a.ProductId == p.Id));
                else if (auctionStatus == "NoWinner") productsQuery = productsQuery.Where(p => _context.Auctions.Where(a => a.ProductId == p.Id).OrderByDescending(a => a.Id).Select(a => a.Result).FirstOrDefault() == AuctionResult.NoWinner);
                else if (Enum.TryParse<AuctionStatus>(auctionStatus, ignoreCase: true, out var parsedAuctionStatus)) productsQuery = productsQuery.Where(p => _context.Auctions.Where(a => a.ProductId == p.Id).OrderByDescending(a => a.Id).Select(a => (AuctionStatus?)a.Status).FirstOrDefault() == parsedAuctionStatus);
            }

            var totalCount = await productsQuery.CountAsync();

            var products = await productsQuery.OrderByDescending(p => p.CreatedAt).Skip((page - 1) * pageSize).Take(pageSize).Select(p => new ProductListResponseDto
            {
                Id = p.Id, Title = p.Title, ShortSummary = p.ShortSummary, StartingPrice = p.StartingPrice, BuyoutPrice = p.BuyoutPrice, ApprovalStatus = p.ApprovalStatus.ToString(), RejectionReason = p.RejectionReason, Status = p.Status.ToString(),
                MainImageUrl = _context.ProductImages.Where(i => i.ProductId == p.Id && i.IsMain).AsNoTracking().Select(i => i.ImageUrl).FirstOrDefault(),
                CreatedAt = p.CreatedAt,
                AuctionStatus = _context.Auctions.Where(a => a.ProductId == p.Id).OrderByDescending(a => a.Id).AsNoTracking().Select(a => a.Status.ToString()).FirstOrDefault(),
                AuctionStartTime = _context.Auctions.Where(a => a.ProductId == p.Id).OrderByDescending(a => a.Id).AsNoTracking().Select(a => a.StartTime).FirstOrDefault(),
                AuctionEndTime = _context.Auctions.Where(a => a.ProductId == p.Id).OrderByDescending(a => a.Id).AsNoTracking().Select(a => a.EndTime).FirstOrDefault(),
                AuctionId = _context.Auctions.Where(a => a.ProductId == p.Id).OrderByDescending(a => a.Id).AsNoTracking().Select(a => (int?)a.Id).FirstOrDefault(),
                AuctionBidCount = _context.Auctions.Where(a => a.ProductId == p.Id).OrderByDescending(a => a.Id).AsNoTracking().Select(a => (int?)a.BidCount).FirstOrDefault(),
                AuctionCurrentHighestBid = _context.Auctions.Where(a => a.ProductId == p.Id).OrderByDescending(a => a.Id).AsNoTracking().Select(a => a.CurrentHighestBid).FirstOrDefault(),
                AuctionCancellationReason = _context.Auctions.Where(a => a.ProductId == p.Id).OrderByDescending(a => a.Id).AsNoTracking().Select(a => a.CancellationReason).FirstOrDefault(),
                CanResetForReAuction = p.ApprovalStatus == ProductApprovalStatus.Approved
                    && !_context.Auctions.Any(a => a.ProductId == p.Id && (a.Status == AuctionStatus.Active || a.Status == AuctionStatus.Upcoming))
                    && _context.Auctions.Where(a => a.ProductId == p.Id).OrderByDescending(a => a.Id)
                        .Select(a => a.Result == AuctionResult.NoWinner
                            || (a.Result == AuctionResult.Sold && _context.Sales.Any(s => s.AuctionId == a.Id && s.Status == SaleStatus.PaymentOverdue)))
                        .FirstOrDefault()
            }).ToListAsync();

            return Ok(new { status = 200, message = "Products retrieved successfully.", data = products, pagination = new { page, pageSize, totalCount } });
        }

        [HttpGet("my-products/{id}")]
        [Authorize(Roles = "Seller")]
        public async Task<IActionResult> GetMyProductById(int id)
        {
            var userId = User?.FindFirstValue(ClaimTypes.NameIdentifier);
            if (userId == null) return Unauthorized(new { status = 401, message = "User identity was not found in the token." });

            var product = await _context.Products.Where(p => p.Id == id && p.SellerId == userId).Select(p => new ProductResponseDto
            {
                Id = p.Id, SellerId = p.SellerId, CategoryId = p.CategoryId, CategoryName = p.Category.Name, Title = p.Title, ShortSummary = p.ShortSummary, Description = p.Description, Brand = p.Brand, ModelNumber = p.ModelNumber, Condition = p.Condition, PurchaseDate = p.PurchaseDate, UsageHistory = p.UsageHistory, ReasonForSelling = p.ReasonForSelling, KnownIssues = p.KnownIssues, StartingPrice = p.StartingPrice, BuyoutPrice = p.BuyoutPrice, ApprovalStatus = p.ApprovalStatus.ToString(), RejectionReason = p.RejectionReason, Status = p.Status.ToString(), CreatedAt = p.CreatedAt,
                Images = _context.ProductImages.Where(i => i.ProductId == p.Id).Select(i => new ProductImageResponseDto { Id = i.Id, ImageUrl = i.ImageUrl, IsMain = i.IsMain }).ToList()
            }).FirstOrDefaultAsync();

            if (product == null) return NotFound(new { status = 404, message = "Product not found." });
            return Ok(new { status = 200, message = "Product retrieved successfully.", data = product });
        }

        [HttpPost]
        [Authorize(Roles = "Seller")]
        public async Task<IActionResult> CreateProduct([FromForm] CreateProductDto dto)
        {
            var userId = User?.FindFirstValue(ClaimTypes.NameIdentifier);
            if (userId == null) return Unauthorized(new { status = 401, message = "User identity was not found in the token." });

            if (dto.Images == null || dto.Images.Count == 0) return BadRequest(new { status = 400, message = "At least one product image is required." });
            if (dto.BuyoutPrice < dto.StartingPrice) return BadRequest(new { status = 400, message = "Buyout price must be greater than or equal to starting price." });

            var categoryExists = await _context.Categories.AnyAsync(c => c.Id == dto.CategoryId);
            if (!categoryExists) return BadRequest(new { status = 400, message = "Selected category does not exist." });

            var uploadedUrls = new List<string>();
            try
            {
                for (int i = 0; i < dto.Images.Count; i++)
                {
                    var imageUrl = await _imageUploadService.UploadImageAsync(dto.Images[i]);
                    uploadedUrls.Add(imageUrl);
                }
            }
            catch (ArgumentException ex)
            {
                foreach (var url in uploadedUrls)
                    await _imageUploadService.DeleteImageAsync(url);
                return BadRequest(new { status = 400, message = ex.Message });
            }

            var product = new Product
            {
                SellerId = userId, CategoryId = dto.CategoryId, Title = dto.Title, ShortSummary = dto.ShortSummary ?? string.Empty, Description = dto.Description, Brand = dto.Brand, ModelNumber = dto.ModelNumber, Condition = dto.Condition, PurchaseDate = dto.PurchaseDate, UsageHistory = dto.UsageHistory ?? string.Empty, ReasonForSelling = dto.ReasonForSelling ?? string.Empty, KnownIssues = dto.KnownIssues ?? string.Empty, StartingPrice = dto.StartingPrice, BuyoutPrice = dto.BuyoutPrice, ApprovalStatus = ProductApprovalStatus.Draft, CreatedAt = DateTime.UtcNow
            };
            _context.Products.Add(product);
            await _context.SaveChangesAsync();

            for (int i = 0; i < uploadedUrls.Count; i++)
            {
                _context.ProductImages.Add(new ProductImage { ProductId = product.Id, ImageUrl = uploadedUrls[i], IsMain = dto.MainImageIndex == i });
            }
            await _context.SaveChangesAsync();

            return Ok(new { status = 200, message = "Draft product created successfully." });
        }

        [HttpPut("{id}")]
        [Authorize(Roles = "Seller")]
        public async Task<IActionResult> UpdateProduct(int id, [FromForm] UpdateProductDto dto)
        {
            var userId = User?.FindFirstValue(ClaimTypes.NameIdentifier);
            if (userId == null) return Unauthorized(new { status = 401, message = "User identity was not found in the token." });

            var product = await _context.Products.FirstOrDefaultAsync(p => p.Id == id);
            if (product == null) return NotFound(new { status = 404, message = "Product not found." });

            if (product.SellerId != userId) return StatusCode(403, new { status = 403, message = "You are not authorized to update this product." });

            if (product.ApprovalStatus != ProductApprovalStatus.Draft && product.ApprovalStatus != ProductApprovalStatus.Rejected)
                return BadRequest(new { status = 400, message = "Only draft & Rejected products can be updated." });

            if (dto.BuyoutPrice < dto.StartingPrice) return BadRequest(new { status = 400, message = "Buyout price must be greater than or equal to starting price." });

            var categoryExists = await _context.Categories.AnyAsync(c => c.Id == dto.CategoryId);
            if (!categoryExists) return BadRequest(new { status = 400, message = "Selected category does not exist." });

            product.CategoryId = dto.CategoryId;
            product.Title = dto.Title;
            product.ShortSummary = dto.ShortSummary ?? string.Empty;
            product.Description = dto.Description;
            product.Brand = dto.Brand;
            product.ModelNumber = dto.ModelNumber;
            product.Condition = dto.Condition;
            product.PurchaseDate = dto.PurchaseDate;
            product.UsageHistory = dto.UsageHistory ?? string.Empty;
            product.ReasonForSelling = dto.ReasonForSelling ?? string.Empty;
            product.KnownIssues = dto.KnownIssues ?? string.Empty;
            product.StartingPrice = dto.StartingPrice;
            product.BuyoutPrice = dto.BuyoutPrice;

            var images = await _context.ProductImages.Where(i => i.ProductId == id).ToListAsync();

            if (dto.DeleteImageIds != null && dto.DeleteImageIds.Count > 0)
            {
                var imagesToDelete = images.Where(i => dto.DeleteImageIds.Contains(i.Id)).ToList();
                if (imagesToDelete.Count != dto.DeleteImageIds.Distinct().Count())
                    return BadRequest(new { status = 400, message = "One or more image IDs do not belong to this product." });

                foreach (var image in imagesToDelete)
                {
                    await _imageUploadService.DeleteImageAsync(image.ImageUrl);
                    _context.ProductImages.Remove(image);
                    images.Remove(image);
                }
            }

            var newImagesList = new List<ProductImage>();
            if (dto.NewImages != null && dto.NewImages.Count > 0)
            {
                var uploadedUrls = new List<string>();
                try
                {
                    foreach (var file in dto.NewImages)
                    {
                        var imageUrl = await _imageUploadService.UploadImageAsync(file);
                        uploadedUrls.Add(imageUrl);
                        var newImage = new ProductImage { ProductId = product.Id, ImageUrl = imageUrl, IsMain = false };
                        _context.ProductImages.Add(newImage);
                        images.Add(newImage);
                        newImagesList.Add(newImage);
                    }
                }
                catch (ArgumentException ex)
                {
                    foreach (var url in uploadedUrls)
                        await _imageUploadService.DeleteImageAsync(url);
                    return BadRequest(new { status = 400, message = ex.Message });
                }
            }

            if (dto.MainImageIndex.HasValue && dto.MainImageIndex.Value >= 0 && dto.MainImageIndex.Value < newImagesList.Count)
            {
                foreach (var img in images) img.IsMain = false;
                newImagesList[dto.MainImageIndex.Value].IsMain = true;
            }
            else if (dto.MainImageId.HasValue)
            {
                var chosen = images.FirstOrDefault(i => i.Id == dto.MainImageId.Value);
                if (chosen == null) return BadRequest(new { status = 400, message = "The selected main image does not belong to this product." });
                foreach (var img in images) img.IsMain = false;
                chosen.IsMain = true;
            }
            else if (images.Count > 0 && !images.Any(i => i.IsMain))
            {
                images[0].IsMain = true;
            }

            if (product.ApprovalStatus == ProductApprovalStatus.Rejected)
            {
                product.ApprovalStatus = ProductApprovalStatus.Draft;
                product.RejectionReason = null;
            }

            await _context.SaveChangesAsync();
            return Ok(new { status = 200, message = "Draft product and images updated successfully." });
        }

        [HttpPost("{id}/submit-for-approval")]
        public async Task<IActionResult> SubmitForApproval(int id)
        {
            var userId = User?.FindFirstValue(ClaimTypes.NameIdentifier);
            if (userId == null) return Unauthorized(new { status = 401, message = "User identity was not found in the token." });

            var product = await _context.Products.FirstOrDefaultAsync(p => p.Id == id);
            if (product == null) return NotFound(new { status = 404, message = "Product not found." });

            if (product.SellerId != userId) return StatusCode(403, new { status = 403, message = "You are not authorized to submit this product." });

            if (product.ApprovalStatus != ProductApprovalStatus.Draft) return BadRequest(new { status = 400, message = "Only draft products can be submitted for approval." });

            var wallet = await _context.Wallets.FirstOrDefaultAsync(w => w.UserId == userId);
            if (wallet == null) return BadRequest(new { status = 400, message = "Seller wallet not found." });

            decimal reservationAmount = product.StartingPrice * 0.25m;
            decimal availableBalance = wallet.Balance - wallet.ReservedBalance;
            if (availableBalance < reservationAmount) return BadRequest(new { status = 400, message = "Insufficient available wallet balance.", data = new { requiredAmount = reservationAmount, availableBalance } });

            wallet.ReservedBalance += reservationAmount;
            _context.WalletReservations.Add(new WalletReservation { WalletId = wallet.Id, ProductId = product.Id, Type = ReservationType.SellerDeposit, Amount = reservationAmount, Status = ReservationStatus.Reserved });
            product.ApprovalStatus = ProductApprovalStatus.PendingApproval;

            await _context.SaveChangesAsync();
            return Ok(new { status = 200, message = "Product submitted for approval successfully." });
        }

        [HttpPost("{id}/withdraw")]
        public async Task<IActionResult> WithdrawSubmission(int id)
        {
            var userId = User?.FindFirstValue(ClaimTypes.NameIdentifier);
            if (userId == null) return Unauthorized(new { status = 401, message = "User identity was not found in the token." });

            var product = await _context.Products.FirstOrDefaultAsync(p => p.Id == id);
            if (product == null) return NotFound(new { status = 404, message = "Product not found." });

            if (product.SellerId != userId) return StatusCode(403, new { status = 403, message = "You are not authorized to withdraw this product." });

            if (product.ApprovalStatus != ProductApprovalStatus.PendingApproval) return BadRequest(new { status = 400, message = "Only products pending approval can be withdrawn." });

            var reservation = await _context.WalletReservations.FirstOrDefaultAsync(r => r.ProductId == product.Id && r.Type == ReservationType.SellerDeposit && r.Status == ReservationStatus.Reserved);
            if (reservation != null)
            {
                var wallet = await _context.Wallets.FirstOrDefaultAsync(w => w.Id == reservation.WalletId);
                if (wallet == null) return BadRequest(new { status = 400, message = "Wallet linked to the reservation was not found." });
                if (wallet.ReservedBalance < reservation.Amount) return BadRequest(new { status = 400, message = "Wallet reservation balance is inconsistent." });

                wallet.ReservedBalance -= reservation.Amount;
                reservation.Status = ReservationStatus.Released;
            }

            product.ApprovalStatus = ProductApprovalStatus.Draft;
            product.RejectionReason = null;
            await _context.SaveChangesAsync();
            return Ok(new { status = 200, message = "Product withdrawn and moved back to draft." });
        }

        [HttpDelete("{id}")]
        [Authorize(Roles = "Seller")]
        public async Task<IActionResult> DeleteProduct(int id)
        {
            var userId = User?.FindFirstValue(ClaimTypes.NameIdentifier);
            if (userId == null) return Unauthorized(new { status = 401, message = "User identity was not found in the token." });

            var product = await _context.Products.FirstOrDefaultAsync(p => p.Id == id);
            if (product == null) return NotFound(new { status = 404, message = "Product not found." });

            if (product.SellerId != userId) return StatusCode(403, new { status = 403, message = "You are not authorized to delete this product." });

            if (product.ApprovalStatus != ProductApprovalStatus.Draft && product.ApprovalStatus != ProductApprovalStatus.Rejected)
                return BadRequest(new { status = 400, message = "Only draft or rejected products can be deleted." });

            var images = await _context.ProductImages.Where(i => i.ProductId == product.Id).ToListAsync();
            _context.ProductImages.RemoveRange(images);
            _context.Products.Remove(product);
            await _context.SaveChangesAsync();

            foreach (var image in images) await _imageUploadService.DeleteImageAsync(image.ImageUrl);

            return Ok(new { status = 200, message = "Draft product deleted successfully." });
        }

        [HttpGet("pending-approval")]
        [Authorize(Policy = "StaffAccess")]
        public async Task<IActionResult> GetPendingApprovalProducts([FromQuery] PaginationQueryDto query)
        {
            var page = query.Page < 1 ? 1 : query.Page;
            var pageSize = query.PageSize < 1 ? 20 : (query.PageSize > 100 ? 100 : query.PageSize);
            var search = query.Search;

            var productsQuery = _context.Products.Where(p => p.ApprovalStatus == ProductApprovalStatus.PendingApproval).AsNoTracking().AsQueryable();

            if (!string.IsNullOrWhiteSpace(search)) { var term = search.Trim().ToLower(); productsQuery = productsQuery.Where(p => p.Title.ToLower().Contains(term) || (p.Category != null && p.Category.Name.ToLower().Contains(term))); }

            var totalCount = await productsQuery.CountAsync();
            var products = await productsQuery.OrderByDescending(p => p.CreatedAt).Skip((page - 1) * pageSize).Take(pageSize).Select(p => new ProductListResponseDto
            {
                Id = p.Id, Title = p.Title, ShortSummary = p.ShortSummary, StartingPrice = p.StartingPrice, BuyoutPrice = p.BuyoutPrice, Status = p.Status.ToString(), ApprovalStatus = p.ApprovalStatus.ToString(), CategoryName = p.Category.Name, CategoryId = p.CategoryId, Condition = p.Condition, RejectionReason = p.RejectionReason,
                MainImageUrl = _context.ProductImages.Where(i => i.ProductId == p.Id && i.IsMain).AsNoTracking().Select(i => i.ImageUrl).FirstOrDefault(),
                CreatedAt = p.CreatedAt
            }).ToListAsync();

            return Ok(new { status = 200, message = "Pending approval products retrieved successfully.", data = products, pagination = new { page, pageSize, totalCount } });
        }

        [HttpGet("pending-approval/{id}")]
        [Authorize(Policy = "StaffAccess")]
        public async Task<IActionResult> GetPendingApprovalProductById(int id)
        {
            var product = await _context.Products.Where(p => p.Id == id && p.ApprovalStatus == ProductApprovalStatus.PendingApproval).Select(p => new ProductResponseDto
            {
                Id = p.Id, SellerId = p.SellerId, CategoryId = p.CategoryId, CategoryName = p.Category.Name, Title = p.Title, ShortSummary = p.ShortSummary, Description = p.Description, Brand = p.Brand, ModelNumber = p.ModelNumber, Condition = p.Condition, PurchaseDate = p.PurchaseDate, UsageHistory = p.UsageHistory, ReasonForSelling = p.ReasonForSelling, KnownIssues = p.KnownIssues, StartingPrice = p.StartingPrice, BuyoutPrice = p.BuyoutPrice, ApprovalStatus = p.ApprovalStatus.ToString(), RejectionReason = p.RejectionReason, CreatedAt = p.CreatedAt,
                Images = _context.ProductImages.Where(i => i.ProductId == p.Id).Select(i => new ProductImageResponseDto { Id = i.Id, ImageUrl = i.ImageUrl, IsMain = i.IsMain }).ToList()
            }).FirstOrDefaultAsync();

            if (product == null) return NotFound(new { status = 404, message = "Pending approval product not found." });
            return Ok(new { status = 200, message = "Pending approval product retrieved successfully.", data = product });
        }

        [HttpPut("{id}/approval")]
        [Authorize(Policy = "StaffAccess")]
        public async Task<IActionResult> ReviewProduct(int id, [FromBody] ProductApprovalDto dto)
        {
            var product = await _context.Products.FirstOrDefaultAsync(p => p.Id == id);
            if (product == null) return NotFound(new { status = 404, message = "Product not found." });
            if (product.ApprovalStatus != ProductApprovalStatus.PendingApproval) return BadRequest(new { status = 400, message = "This product has already been reviewed." });
            if (dto.Status != "Approved" && dto.Status != "Rejected") return BadRequest(new { status = 400, message = "Status must be Approved or Rejected." });
            if (dto.Status == "Rejected" && string.IsNullOrEmpty(dto.RejectionReason)) return BadRequest(new { status = 400, message = "A rejection reason is required." });

            if (dto.Status == "Approved")
            {
                var reservation = await _context.WalletReservations.FirstOrDefaultAsync(r => r.ProductId == product.Id && r.Type == ReservationType.SellerDeposit && r.Status == ReservationStatus.Reserved);
                decimal requiredDeposit = product.StartingPrice * 0.25m;
                if (reservation == null || reservation.Amount != requiredDeposit) return BadRequest(new { status = 400, message = "The required seller deposit has not been reserved." });

                var wallet = await _context.Wallets.FirstOrDefaultAsync(w => w.Id == reservation.WalletId && w.UserId == product.SellerId);
                if (wallet == null || wallet.ReservedBalance < reservation.Amount || wallet.Balance < reservation.Amount)
                    return BadRequest(new { status = 400, message = "The seller's reserved deposit is invalid or insufficient." });
            }

            product.ApprovalStatus = dto.Status == "Approved" ? ProductApprovalStatus.Approved : ProductApprovalStatus.Rejected;

            if (dto.Status == "Rejected")
            {
                product.RejectionReason = dto.RejectionReason;
                var reservation = await _context.WalletReservations.FirstOrDefaultAsync(r => r.ProductId == product.Id && r.Type == ReservationType.SellerDeposit && r.Status == ReservationStatus.Reserved);
                if (reservation != null && reservation.Status == ReservationStatus.Reserved)
                {
                    var wallet = await _context.Wallets.FirstOrDefaultAsync(w => w.Id == reservation.WalletId);
                    if (wallet == null) return BadRequest(new { status = 400, message = "Wallet linked to the reservation was not found." });
                    if (wallet.ReservedBalance < reservation.Amount) return BadRequest(new { status = 400, message = "Wallet reservation balance is inconsistent." });
                    wallet.ReservedBalance -= reservation.Amount;
                    reservation.Status = ReservationStatus.Released;
                }
            }
            else
            {
                product.RejectionReason = null;
                product.Status = ProductStatus.Available;
                var hasLiveAuction = await _context.Auctions.AnyAsync(a => a.ProductId == product.Id && (a.Status == AuctionStatus.Active || a.Status == AuctionStatus.Upcoming));
                if (!hasLiveAuction)
                {
                    _context.Auctions.Add(new Auction { ProductId = product.Id, SellerId = product.SellerId, Status = AuctionStatus.Upcoming });
                }
            }

            await _context.SaveChangesAsync();
            return Ok(new { status = 200, message = dto.Status == "Approved" ? "Product approved successfully." : "Product rejected successfully." });
        }
    }
}
