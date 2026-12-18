using FinAlys.Models.Dashboards;
using Microsoft.EntityFrameworkCore;

namespace FinAlys.Services
{
    /// <summary>
    /// Dashboard için EF Core + LINQ ile DTO üretimi; değerler doğrudan kullanıcının kayıtlarından hesaplanır.
    /// </summary>
    public partial class PageDataService
    {
        public async Task<IncomeSummaryDto> GetIncomeSummaryAsync(CancellationToken cancellationToken = default)
        {
            var today = DateTime.Today;
            var labels = new List<string>();
            var gelirRaw = new List<decimal>();
            var giderRaw = new List<decimal>();
            var liq = new List<int>();

            var rangeStart = new DateTime(today.Year, today.Month, 1).AddMonths(-5);
            var rangeEnd = new DateTime(today.Year, today.Month, 1).AddMonths(1);
            var incSums = await MonthlyIncomeSumsAsync(rangeStart, rangeEnd, cancellationToken);
            var expSums = await MonthlyExpenseSumsAsync(rangeStart, rangeEnd, cancellationToken);

            for (var i = -5; i <= 0; i++)
            {
                var m = today.AddMonths(i);
                var inc = incSums.GetValueOrDefault((m.Year, m.Month));
                var exp = expSums.GetValueOrDefault((m.Year, m.Month));
                labels.Add(MoAbbr[m.Month - 1]);
                gelirRaw.Add(Math.Round(ToK(inc), 2));
                giderRaw.Add(Math.Round(ToK(exp), 2));
                var ratio = inc <= 0 ? 130m : Math.Round(115m + (inc - exp) / inc * 55m, 0);
                // OverflowException önleme: önce aralığa sıkıştır, sonra int'e çevir.
                var ratioClamped = Math.Clamp(ratio, 85m, 175m);
                liq.Add((int)ratioClamped);
            }

            var gelir = gelirRaw;
            var gider = giderRaw;

            // YıL bazlı özet: son 12 ay kapsanır (başlangıç-6ay döngüsüyle zaten geriye gidiyoruz)
            // Ek olarak: mevcut takvim yılı verisi de dahil edilir.
            var yearStart = new DateTime(today.Year, 1, 1);
            var totalInc = await Incomes
                .Where(x => x.Date >= yearStart)
                .SumAsync(x => x.Amount, cancellationToken);
            var totalExp = await Expenses
                .Where(x => x.Date >= yearStart)
                .SumAsync(x => x.Amount, cancellationToken);
            var margin = totalInc <= 0 ? 0m : (totalInc - totalExp) / totalInc * 100m;

            return new IncomeSummaryDto(
                labels,
                gelir,
                gider,
                liq,
                totalInc,
                totalExp,
                margin);
        }

        public async Task<MonthlyExpenseSeriesDto> GetMonthlyExpensesAsync(int? year = null, CancellationToken cancellationToken = default)
        {
            var y = year ?? DateTime.Today.Year;
            var monthLabels = MoFull.ToList();
            var incK = new List<decimal>();
            var expK = new List<decimal>();

            var incSums = await MonthlyIncomeSumsAsync(new DateTime(y, 1, 1), new DateTime(y + 1, 1, 1), cancellationToken);
            var expSums = await MonthlyExpenseSumsAsync(new DateTime(y, 1, 1), new DateTime(y + 1, 1, 1), cancellationToken);

            for (var month = 1; month <= 12; month++)
            {
                var inc = incSums.GetValueOrDefault((y, month));
                var exp = expSums.GetValueOrDefault((y, month));
                incK.Add(Math.Round(ToK(inc), 2));
                expK.Add(Math.Round(ToK(exp), 2));
            }

            return new MonthlyExpenseSeriesDto(y, monthLabels, incK, expK);
        }

        public async Task<VatStatusDto> GetVatStatusAsync(CancellationToken cancellationToken = default)
        {
            var taxes = await TaxPayments.ToListAsync(cancellationToken);
            var totalAcc = taxes.Sum(t => t.Accrued);
            var totalPaid = taxes.Sum(t => t.Paid);
            var outstanding = taxes.Sum(t => t.Remaining);
            var score = totalAcc <= 0
                ? 96
                : ClampDecimalToInt(100m - (totalAcc - totalPaid) / totalAcc * 25m, 88, 99);
            var next = taxes
                .Where(t => t.Remaining > 0 && t.Status != "Ödendi")
                .OrderBy(t => t.DueDate)
                .FirstOrDefault();
            var label = next == null ? null : $"{next.DueDate:dd MMM yyyy} · {next.TaxType}";

            return new VatStatusDto(totalAcc, totalPaid, outstanding, score, label);
        }

        public async Task<RiskScoreDto> GetRiskScoreAsync(CancellationToken cancellationToken = default)
        {
            var anom = await Expenses.CountAsync(x => x.IsAnomaly, cancellationToken);
            var totalE = await Expenses.CountAsync(cancellationToken);
            var riskPct = totalE == 0 ? 12 : ClampDecimalToInt(8m + (decimal)anom / totalE * 85m, 5, 92);
            var critical = await Expenses
                .CountAsync(x => x.IsAnomaly && x.Amount > 50_000m, cancellationToken);

            return new RiskScoreDto(riskPct, anom, totalE, critical);
        }
    }
}
