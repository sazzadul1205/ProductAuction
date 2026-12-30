using ProductAuction.API.Services.Interfaces;
using Microsoft.EntityFrameworkCore;
using ProductAuction.API.Common;
using ProductAuction.API.Data;
using ProductAuction.API.Models.Enums;

namespace ProductAuction.API.Services
{
    public class SellerService : ISellerService
    {
        private readonly AppDbContext _context;
        private readonly ILogger<SellerService> _logger;

        public SellerService(AppDbContext context, ILogger<SellerService> logger)
        {
            _context = context;
            _logger = logger;
        }

        public async Task<ServiceResult> GetDashboardAsync(string userId)
        {
            if (string.IsNullOrEmpty(userId))
            {
                return ServiceResult.Unauthorized(new { status = 401, message = "Unauthorized" });
            }

            var products = await _context.Products
                .Where(p => p.SellerId == userId)
                .AsNoTracking()
                .ToListAsync();

            var totalProducts = products.Count;
            var pendingApproval = products.Count(p => p.ApprovalStatus == ProductApprovalStatus.PendingApproval);
            var approved = products.Count(p => p.ApprovalStatus == ProductApprovalStatus.Approved);
            var rejected = products.Count(p => p.ApprovalStatus == ProductApprovalStatus.Rejected);

            var activeAuctions = await _context.Auctions
                .AsNoTracking()
                .CountAsync(a => a.SellerId == userId && a.Status == AuctionStatus.Active);

            var sales = await _context.Sales
                .Where(s => s.SellerId == userId)
                .AsNoTracking()
                .ToListAsync();

            var soldCount = sales.Count(s => s.Status == SaleStatus.Completed);
            var awaitingDispatch = sales.Count(s => s.Status == SaleStatus.Paid);
            var totalEarnings = sales
                .Where(s => s.Status == SaleStatus.Completed)
                .Sum(s => s.SellerProceeds);

            var wallet = await _context.Wallets
                .AsNoTracking()
                .FirstOrDefaultAsync(w => w.UserId == userId);

            var availableBalance = wallet != null ? (wallet.Balance - wallet.ReservedBalance) : 0;

            return ServiceResult.Ok(new
            {
                status = 200,
                message = "Dashboard retrieved successfully",
                data = new
                {
                    totalProducts,
                    pendingApproval,
                    approved,
                    rejected,
                    activeAuctions,
                    soldCount,
                    awaitingDispatch,
                    totalEarnings,
                    availableBalance
                }
            });
        }
    }
}



