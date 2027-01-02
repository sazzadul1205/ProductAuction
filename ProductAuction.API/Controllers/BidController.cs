using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ProductAuction.API.Data;
using ProductAuction.API.DTOs.Bid;
using ProductAuction.API.Models;
using ProductAuction.API.Models.Enums;
using System.Security.Claims;

namespace ProductAuction.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class BidController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly ILogger<BidController> _logger;

        public BidController(AppDbContext context, ILogger<BidController> logger)
        {
            _context = context;
            _logger = logger;
        }

        [HttpPost]
        [Authorize(Roles = "Buyer")]
        public async Task<IActionResult> PlaceBid(PlaceBidDto dto)
        {
            var userId = User?.FindFirstValue(ClaimTypes.NameIdentifier);
            if (userId == null)
                return Unauthorized(new { status = 401, message = "Please log in first." });

            var auction = await _context.Auctions.FirstOrDefaultAsync(a => a.Id == dto.AuctionId);
            if (auction == null)
                return NotFound(new { status = 404, message = "Auction not found." });

            var product = await _context.Products.FirstOrDefaultAsync(p => p.Id == auction.ProductId);
            if (product == null)
                return NotFound(new { status = 404, message = "Product not found." });

            if (product.SellerId == userId)
                return StatusCode(403, new { status = 403, message = "Sellers cannot bid on or buy their own auction." });

            if (auction.Status != AuctionStatus.Active)
                return BadRequest(new { status = 400, message = "Bids can only be placed on active auctions." });

            if (auction.EndTime == null || auction.EndTime <= DateTime.UtcNow)
                return BadRequest(new { status = 400, message = "This auction has ended." });

            if (product.ApprovalStatus != ProductApprovalStatus.Approved || product.Status != ProductStatus.Available)
                return BadRequest(new { status = 400, message = "This product is not approved or available for bidding." });

            if (product.BuyoutPrice > 0 && dto.Amount >= product.BuyoutPrice)
                return BadRequest(new { status = 400, message = "Your bid must be below the buyout price. Use the buyout Button." });

            if (dto.Amount < product.StartingPrice)
                return BadRequest(new { status = 400, message = $"Minimum bid is {product.StartingPrice:F2}." });

            if (auction.CurrentHighestBid.HasValue)
            {
                var highestBid = auction.CurrentHighestBid.Value;
                var increment = GetBidIncrement(highestBid, product.StartingPrice, product.BuyoutPrice);
                var minimumBid = highestBid + increment;
                if (dto.Amount < minimumBid)
                    return BadRequest(new { status = 400, message = $"Minimum bid is {minimumBid:F2}." });
            }

            var wallet = await _context.Wallets.FirstOrDefaultAsync(w => w.UserId == userId);
            if (wallet == null)
                return BadRequest(new { status = 400, message = "Wallet not found." });

            var reservation = await _context.WalletReservations.FirstOrDefaultAsync(r => r.AuctionId == auction.Id && r.WalletId == wallet.Id && r.Type == ReservationType.BuyerFunds && r.Status == ReservationStatus.Reserved);

            if (reservation == null)
            {
                var requiredAmount = product.StartingPrice * 0.25m;
                var availableBalance = wallet.Balance - wallet.ReservedBalance;
                if (availableBalance < requiredAmount)
                    return BadRequest(new { status = 400, message = "You need at least 25% of the starting price available in your wallet to participate." });

                wallet.ReservedBalance += requiredAmount;
                reservation = new WalletReservation
                {
                    WalletId = wallet.Id,
                    ProductId = auction.ProductId,
                    AuctionId = auction.Id,
                    Type = ReservationType.BuyerFunds,
                    Amount = requiredAmount,
                    Status = ReservationStatus.Reserved
                };
                _context.WalletReservations.Add(reservation);
            }

            var bid = new Bid { AuctionId = auction.Id, BidderId = userId, Amount = dto.Amount, PlacedAt = DateTime.UtcNow };
            _context.Bids.Add(bid);

            auction.CurrentHighestBid = dto.Amount;
            auction.CurrentHighestBidderId = userId;
            auction.BidCount++;

            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException ex)
            {
                _logger.LogWarning(ex, "Concurrency conflict while placing bid on auction {AuctionId}.", auction.Id);
                return Conflict(new { status = 409, message = "Another bid or buyout was placed at the same time. Please refresh and try again." });
            }

            return Ok(new { status = 200, message = "Bid placed successfully.", data = new { bid.Id, bid.AuctionId, bid.Amount, bid.PlacedAt, auction.CurrentHighestBid, auction.BidCount } });
        }

        [HttpGet("auction/{auctionId}/bids")]
        [AllowAnonymous]
        public async Task<IActionResult> GetAuctionBidHistory(int auctionId)
        {
            var auction = await _context.Auctions.AsNoTracking().FirstOrDefaultAsync(a => a.Id == auctionId);
            if (auction == null)
                return NotFound(new { status = 404, message = "Auction not found." });

            var bids = await _context.Bids.Where(b => b.AuctionId == auctionId).OrderByDescending(b => b.PlacedAt).AsNoTracking().Select(b => new BidHistoryDto
            {
                BidderId = b.BidderId,
                BidderName = _context.UserProfiles.AsNoTracking().Where(p => p.UserId == b.BidderId).Select(p => p.FullName).FirstOrDefault() ?? "Unknown User",
                Amount = b.Amount,
                PlacedAt = b.PlacedAt
            }).ToListAsync();

            return Ok(new { status = 200, message = "Bids for this Auction Returned Successfully", data = bids });
        }

        [HttpGet("auction/{auctionId}/bids/admin")]
        [Authorize(Policy = "StaffAccess")]
        public async Task<IActionResult> GetAuctionBidHistoryForAdmin(int auctionId)
        {
            var auction = await _context.Auctions.Include(a => a.Product).AsNoTracking().FirstOrDefaultAsync(a => a.Id == auctionId);
            if (auction == null)
                return NotFound(new { status = 404, message = "Auction not found." });

            var bids = await _context.Bids.Where(b => b.AuctionId == auctionId).OrderByDescending(b => b.PlacedAt).AsNoTracking().Select(b => new
            {
                bidId = b.Id,
                bidderId = b.BidderId,
                bidderEmail = _context.Users.AsNoTracking().Where(u => u.Id == b.BidderId).Select(u => u.Email).FirstOrDefault() ?? "",
                bidderName = _context.UserProfiles.AsNoTracking().Where(p => p.UserId == b.BidderId).Select(p => p.FullName).FirstOrDefault() ?? "Unknown User",
                amount = b.Amount,
                isBuyout = b.IsBuyout,
                placedAt = b.PlacedAt,
                isHighest = b.Auction.CurrentHighestBidderId == b.BidderId && b.Auction.CurrentHighestBid == b.Amount
            }).ToListAsync();

            return Ok(new
            {
                status = 200,
                message = "Auction bid history retrieved successfully.",
                data = new { auctionId = auction.Id, productTitle = auction.Product?.Title, auctionStatus = auction.Status.ToString(), currentHighestBid = auction.CurrentHighestBid, currentHighestBidderId = auction.CurrentHighestBidderId, bidCount = bids.Count, bids }
            });
        }

        [HttpPost("{auctionId}/buyout")]
        [Authorize(Roles = "Buyer")]
        public async Task<IActionResult> Buyout(int auctionId)
        {
            var userId = User?.FindFirstValue(ClaimTypes.NameIdentifier);
            if (userId == null)
                return Unauthorized(new { status = 401, message = "Please log in first." });

            var auction = await _context.Auctions.FirstOrDefaultAsync(a => a.Id == auctionId);
            if (auction == null)
                return NotFound(new { status = 404, message = "Auction not found." });

            if (auction.Status != AuctionStatus.Active)
                return BadRequest(new { status = 400, message = "This auction is not active." });

            if (!auction.EndTime.HasValue || auction.EndTime.Value <= DateTime.UtcNow)
                return BadRequest(new { status = 400, message = "This auction has ended." });

            var product = await _context.Products.FirstOrDefaultAsync(p => p.Id == auction.ProductId);
            if (product == null)
                return NotFound(new { status = 404, message = "Product not found." });

            if (product.SellerId == userId)
                return StatusCode(403, new { status = 403, message = "Sellers cannot bid on or buy their own auction." });

            if (product.ApprovalStatus != ProductApprovalStatus.Approved || product.Status != ProductStatus.Available)
                return BadRequest(new { status = 400, message = "This product is not approved or available for purchase." });

            var existingSale = await _context.Sales.AnyAsync(s => s.AuctionId == auctionId);
            if (existingSale)
                return BadRequest(new { status = 400, message = "A sale already exists for this auction." });

            if (auction.CurrentHighestBid.HasValue && product.BuyoutPrice > 0 && auction.CurrentHighestBid.Value >= product.BuyoutPrice)
                return BadRequest(new { status = 400, message = "Current highest bid already meets or exceeds the buyout price." });

            await using var transaction = await _context.Database.BeginTransactionAsync();

            var wallet = await _context.Wallets.FirstOrDefaultAsync(w => w.UserId == userId);
            if (wallet == null)
                return BadRequest(new { status = 400, message = "Wallet not found." });

            var reservation = await _context.WalletReservations.FirstOrDefaultAsync(r => r.WalletId == wallet.Id && r.AuctionId == auctionId && r.Type == ReservationType.BuyerFunds && r.Status == ReservationStatus.Reserved);

            if (reservation == null)
            {
                decimal requiredAmount = product.StartingPrice * 0.25m;
                decimal availableBalance = wallet.Balance - wallet.ReservedBalance;
                if (availableBalance < requiredAmount)
                    return BadRequest(new { status = 400, message = "You do not have enough available balance to participate." });

                wallet.ReservedBalance += requiredAmount;
                reservation = new WalletReservation { WalletId = wallet.Id, ProductId = product.Id, AuctionId = auction.Id, Type = ReservationType.BuyerFunds, Amount = requiredAmount, Status = ReservationStatus.Reserved };
                _context.WalletReservations.Add(reservation);
            }

            var buyoutBid = new Bid { AuctionId = auction.Id, BidderId = userId, Amount = product.BuyoutPrice, IsBuyout = true, PlacedAt = DateTime.UtcNow };
            _context.Bids.Add(buyoutBid);

            auction.Status = AuctionStatus.Completed;
            auction.Result = AuctionResult.Sold;
            auction.WinnerId = userId;
            auction.CurrentHighestBid = product.BuyoutPrice;
            auction.CurrentHighestBidderId = userId;
            auction.BidCount++;

            product.Status = ProductStatus.Unavailable;

            decimal commissionAmount = Math.Round(product.BuyoutPrice * 0.10m, 2);
            decimal sellerProceeds = product.BuyoutPrice - commissionAmount;
            var now = DateTime.UtcNow;

            var sale = new Sale
            {
                AuctionId = auction.Id,
                ProductId = product.Id,
                BuyerId = userId,
                SellerId = product.SellerId,
                FinalAmount = product.BuyoutPrice,
                CommissionAmount = commissionAmount,
                SellerProceeds = sellerProceeds,
                Status = SaleStatus.AwaitingPayment,
                PaymentDeadline = now.AddDays(3),
                CreatedAt = now
            };
            _context.Sales.Add(sale);

            var reservations = await _context.WalletReservations.Where(r => r.AuctionId == auction.Id && r.Type == ReservationType.BuyerFunds && r.Status == ReservationStatus.Reserved).ToListAsync();
            foreach (var buyerReservation in reservations)
            {
                if (buyerReservation.WalletId == wallet.Id) continue;
                var otherWallet = await _context.Wallets.FirstOrDefaultAsync(w => w.Id == buyerReservation.WalletId);
                if (otherWallet == null) continue;
                otherWallet.ReservedBalance -= buyerReservation.Amount;
                buyerReservation.Status = ReservationStatus.Released;
            }

            try
            {
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            catch (DbUpdateConcurrencyException ex)
            {
                _logger.LogWarning(ex, "Concurrency conflict during buyout on auction {AuctionId}.", auction.Id);
                return Conflict(new { status = 409, message = "Another bid or buyout was placed at the same time. Please refresh and try again." });
            }

            return Ok(new { status = 200, message = "Buyout successful. Please complete payment within 3 days.", data = new { auction.Id, product.BuyoutPrice, WinnerId = userId, SaleStatus = sale.Status.ToString(), sale.PaymentDeadline } });
        }

        private decimal GetBidIncrement(decimal currentBid, decimal startingPrice, decimal buyoutPrice)
        {
            var range = buyoutPrice - startingPrice;
            if (currentBid < startingPrice + range / 3m) return 20m;
            if (currentBid < startingPrice + range * 2m / 3m) return 50m;
            return 100m;
        }
    }
}
