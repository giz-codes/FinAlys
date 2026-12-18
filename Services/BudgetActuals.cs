using FinAlys.Data;
using Microsoft.EntityFrameworkCore;

namespace FinAlys.Services
{
    /// <summary>Bütçe hedeflerinin gerçekleşen tutarını kullanıcının gider kayıtlarından yeniden hesaplar.</summary>
    public static class BudgetActuals
    {
        /// <summary>
        /// Kullanıcının, verilen tarihi kapsayan bütçe hedeflerinin ActualAmount değerini günceller.
        /// <paramref name="date"/> null ise tüm hedefler yeniden hesaplanır. Değişiklikler kaydedilir.
        /// </summary>
        public static async Task RecalculateAsync(ApplicationDbContext db, string userId, DateTime? date, CancellationToken ct)
        {
            var day = date?.Date;
            var budgets = await db.Budgets
                .Where(b => b.UserId == userId && (day == null || (b.PeriodStart <= day && b.PeriodEnd >= day)))
                .ToListAsync(ct);
            if (budgets.Count == 0) return;

            foreach (var b in budgets)
            {
                var start = b.PeriodStart.Date;
                var endExclusive = b.PeriodEnd.Date.AddDays(1);
                b.ActualAmount = await db.Expenses.AsNoTracking()
                    .Where(e => e.UserId == userId && e.Date >= start && e.Date < endExclusive)
                    .SumAsync(e => (decimal?)e.Amount, ct) ?? 0m;
            }
            await db.SaveChangesAsync(ct);
        }
    }
}
