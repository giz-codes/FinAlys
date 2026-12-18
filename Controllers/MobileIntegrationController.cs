using FinAlys.Data;
using FinAlys.Hubs;
using FinAlys.Models;
using FinAlys.Models.Mobile;
using FinAlys.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;

namespace FinAlys.Controllers
{
    [Authorize]
    [ApiController]
    [Route("api/mobile")]
    public sealed class MobileIntegrationController : ControllerBase
    {
        private readonly ApplicationDbContext _db;
        private readonly IHubContext<DashboardHub> _hub;
        private readonly ICurrentUserService _currentUser;

        public MobileIntegrationController(ApplicationDbContext db, IHubContext<DashboardHub> hub, ICurrentUserService currentUser)
        {
            _db = db;
            _hub = hub;
            _currentUser = currentUser;
        }

        [HttpPost("receipts")]
        public async Task<IActionResult> PostReceipt([FromBody] PostReceiptRequest request, CancellationToken cancellationToken)
        {
            var userId = _currentUser.UserId;
            if (string.IsNullOrEmpty(userId))
                return Unauthorized();

            var expense = new Expense
            {
                UserId = userId,
                VendorName = request.VendorName.Trim(),
                Amount = request.Amount,
                Date = request.Date.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(request.Date, DateTimeKind.Local) : request.Date,
                Category = request.Category.Trim(),
                VatAmount = request.VatAmount,
                ReceiptRef = string.IsNullOrWhiteSpace(request.ReceiptRef) ? null : request.ReceiptRef.Trim(),
                ApprovalStatus = string.IsNullOrWhiteSpace(request.ApprovalStatus) ? "Bekliyor" : request.ApprovalStatus.Trim(),
                IsAnomaly = request.IsAnomaly
            };

            _db.Expenses.Add(expense);
            await _db.SaveChangesAsync(cancellationToken);
            await BudgetActuals.RecalculateAsync(_db, userId, expense.Date, cancellationToken);

            await _hub.Clients.User(userId).SendAsync(DashboardHub.Events.ReceiptPosted, new
            {
                id = expense.Id,
                vendor = expense.VendorName,
                amount = expense.Amount,
                date = expense.Date.ToString("yyyy-MM-dd"),
                isAnomaly = expense.IsAnomaly
            }, cancellationToken);

            return Ok(new { expense.Id });
        }
    }
}

