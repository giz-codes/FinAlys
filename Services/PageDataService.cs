using System.Globalization;
using System.Text.Json;
using FinAlys.Data;
using FinAlys.Models;
using Microsoft.EntityFrameworkCore;

namespace FinAlys.Services
{
    public partial class PageDataService : IPageDataService
    {
        private readonly ApplicationDbContext _db;
        private readonly IAIService _ai;
        private readonly ICurrentUserService _currentUser;

        private static readonly JsonSerializerOptions JsonOpts = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = false
        };

        private static readonly string[] MoAbbr =
            ["Oca", "Şub", "Mar", "Nis", "May", "Haz", "Tem", "Ağu", "Eyl", "Eki", "Kas", "Ara"];

        private static readonly string[] MoFull =
        [
            "Ocak", "Şubat", "Mart", "Nisan", "Mayıs", "Haziran", "Temmuz", "Ağustos", "Eylül", "Ekim", "Kasım", "Aralık"
        ];

        public PageDataService(ApplicationDbContext db, IAIService ai, ICurrentUserService currentUser)
        {
            _db = db;
            _ai = ai;
            _currentUser = currentUser;
        }

        // Tüm raporlama sorguları yalnızca oturumdaki kullanıcının kayıtlarını okur (salt-okunur, izlemesiz).
        // Oturum yoksa UserId null olur ve hiçbir kayıt eşleşmez.
        private IQueryable<Expense> Expenses
        {
            get { var uid = _currentUser.UserId; return _db.Expenses.AsNoTracking().Where(x => x.UserId == uid && uid != null); }
        }

        private IQueryable<Income> Incomes
        {
            get { var uid = _currentUser.UserId; return _db.Incomes.AsNoTracking().Where(x => x.UserId == uid && uid != null); }
        }

        private IQueryable<Budget> Budgets
        {
            get { var uid = _currentUser.UserId; return _db.Budgets.AsNoTracking().Where(x => x.UserId == uid && uid != null); }
        }

        private IQueryable<TaxPayment> TaxPayments
        {
            get { var uid = _currentUser.UserId; return _db.TaxPayments.AsNoTracking().Where(x => x.UserId == uid && uid != null); }
        }

        /// <summary>[from, toExclusive) aralığındaki gider toplamlarını tek sorguda aylara göre gruplar.</summary>
        private async Task<Dictionary<(int Year, int Month), decimal>> MonthlyExpenseSumsAsync(DateTime from, DateTime toExclusive, CancellationToken ct) =>
            (await Expenses
                .Where(x => x.Date >= from && x.Date < toExclusive)
                .GroupBy(x => new { x.Date.Year, x.Date.Month })
                .Select(g => new { g.Key.Year, g.Key.Month, Sum = g.Sum(x => x.Amount) })
                .ToListAsync(ct))
            .ToDictionary(r => (r.Year, r.Month), r => r.Sum);

        /// <summary>[from, toExclusive) aralığındaki gelir toplamlarını tek sorguda aylara göre gruplar.</summary>
        private async Task<Dictionary<(int Year, int Month), decimal>> MonthlyIncomeSumsAsync(DateTime from, DateTime toExclusive, CancellationToken ct) =>
            (await Incomes
                .Where(x => x.Date >= from && x.Date < toExclusive)
                .GroupBy(x => new { x.Date.Year, x.Date.Month })
                .Select(g => new { g.Key.Year, g.Key.Month, Sum = g.Sum(x => x.Amount) })
                .ToListAsync(ct))
            .ToDictionary(r => (r.Year, r.Month), r => r.Sum);

        private async Task<Dictionary<int, decimal>> YearlyExpenseSumsAsync(int fromYear, int toYear, CancellationToken ct) =>
            (await Expenses.Where(x => x.Date.Year >= fromYear && x.Date.Year <= toYear)
                .GroupBy(x => x.Date.Year).Select(g => new { Y = g.Key, Sum = g.Sum(x => x.Amount) }).ToListAsync(ct))
            .ToDictionary(r => r.Y, r => r.Sum);

        private async Task<Dictionary<int, decimal>> YearlyIncomeSumsAsync(int fromYear, int toYear, CancellationToken ct) =>
            (await Incomes.Where(x => x.Date.Year >= fromYear && x.Date.Year <= toYear)
                .GroupBy(x => x.Date.Year).Select(g => new { Y = g.Key, Sum = g.Sum(x => x.Amount) }).ToListAsync(ct))
            .ToDictionary(r => r.Y, r => r.Sum);

        private static decimal SumMonths(Dictionary<(int Year, int Month), decimal> sums, int year, int fromMonth, int toMonth)
        {
            decimal total = 0m;
            for (var m = fromMonth; m <= toMonth; m++)
                total += sums.GetValueOrDefault((year, m));
            return total;
        }

        public Task<string> GetIndexJsonAsync(CancellationToken cancellationToken = default) =>
            BuildIndexAsync(cancellationToken);

        public Task<string> GetGelirTablosuJsonAsync(CancellationToken cancellationToken = default) =>
            BuildGelirAsync(cancellationToken);

        public Task<string> GetNakitAkisiJsonAsync(CancellationToken cancellationToken = default) =>
            BuildNakitAsync(cancellationToken);

        public Task<string> GetButceVaryansJsonAsync(CancellationToken cancellationToken = default) =>
            BuildButceAsync(cancellationToken);

        public Task<string> GetVergiUyumlulukJsonAsync(CancellationToken cancellationToken = default) =>
            BuildVergiAsync(cancellationToken);

        public Task<string> GetRiskAnaliziJsonAsync(CancellationToken cancellationToken = default) =>
            BuildRiskAsync(cancellationToken);

        public Task<string> GetFisAnaliziJsonAsync(CancellationToken cancellationToken = default) =>
            BuildFisAsync(cancellationToken);

        private static string FmtTr(decimal n) =>
            Math.Round(n, 0).ToString("N0", new CultureInfo("tr-TR")).Replace("\u00a0", string.Empty);

        private static string FmtM(decimal millions) =>
            millions.ToString("0.##", new CultureInfo("tr-TR"));

        /// <summary>Binlik (K) özet kartları için tam sayı metni (örn. 870).</summary>
        private static string FmtK(decimal thousands) =>
            Math.Round(thousands, 0).ToString("0", CultureInfo.InvariantCulture);

        private static int ClampInt(int v, int lo, int hi) => Math.Max(lo, Math.Min(hi, v));

        private static int ClampDecimalToInt(decimal v, int lo, int hi)
        {
            var clamped = Math.Clamp(v, (decimal)lo, (decimal)hi);
            return (int)Math.Round(clamped, 0, MidpointRounding.AwayFromZero);
        }

        /// <summary>Kategori toplamlarını yüzde paylarına çevirir; ilk (slots-1) kategori + "Diğer". Etiketler gerçek kategorilerden gelir.</summary>
        private static (List<string> Labels, List<decimal> Values) PieShare(IEnumerable<(string Name, decimal Sum)> cats, int slots)
        {
            var list = cats.Where(c => c.Sum > 0).OrderByDescending(c => c.Sum).ToList();
            var total = list.Sum(c => c.Sum);
            var labels = new List<string>();
            var values = new List<decimal>();
            if (total <= 0) return (labels, values);
            var top = list.Count > slots ? list.Take(slots - 1).ToList() : list;
            foreach (var c in top) { labels.Add(c.Name); values.Add(Math.Round(c.Sum / total * 100m, 1)); }
            var rest = total - top.Sum(c => c.Sum);
            if (rest > 0) { labels.Add("Diğer"); values.Add(Math.Round(rest / total * 100m, 1)); }
            return (labels, values);
        }

        /// <summary>Nakit ekranı için kural tabanlı özet: toplamlar K ₺ cinsinden gelir.</summary>
        private static string NakitInsight(decimal incK, decimal outK, int periods, string unit)
        {
            var tr = new CultureInfo("tr-TR");
            if (incK <= 0 && outK <= 0) return "Henüz gelir veya gider kaydı yok; kayıt ekledikçe nakit analizi burada oluşur.";
            var net = incK - outK;
            var avgOut = periods > 0 ? outK / periods : 0;
            var ratio = outK <= 0 ? (decimal?)null : incK / outK;
            var s = $"Dönem net nakit farkı ₺{(net * 1000m).ToString("N0", tr)} ({(net >= 0 ? "fazla" : "açık")}). ";
            if (ratio.HasValue) s += $"Gelir/gider oranı {ratio.Value.ToString("0.00", tr)}. ";
            s += $"Ortalama {unit} gider ₺{(avgOut * 1000m).ToString("N0", tr)}; bu tutarı nakit tamponu olarak ayırmanız önerilir.";
            return s;
        }

        private static decimal ToK(decimal amount) => amount / 1000m;

        private async Task<string> BuildIndexAsync(CancellationToken ct)
        {
            var today = DateTime.Today;
            var year = today.Year;

            // Kural tabanlı finansal analiz özeti: tek sefer hesaplanıp dashboard’a dağıtılır.
            var proReview = await _ai.GetProfessionalAIReviewAsync(ct);

            var monthly = await BuildIndexMonthlyAsync(today, ct, proReview);
            var quarterly = await BuildIndexQuarterlyAsync(year, ct, proReview);
            var yearly = await BuildIndexYearlyAsync(ct, proReview);

            var payload = new { monthly, quarterly, yearly };
            return JsonSerializer.Serialize(payload, JsonOpts);
        }

        private async Task<object> BuildIndexMonthlyAsync(DateTime today, CancellationToken ct, ProfessionalAIReviewResult proReview)
        {
            var s = await GetIncomeSummaryAsync(ct);
            var labels = s.TrendLabels.ToList();
            var gelir = s.TrendIncomeK.Select(x => Math.Round(x, 1)).ToList();
            var gider = s.TrendExpenseK.Select(x => Math.Round(x, 1)).ToList();
            var liq = s.LiquidityRatio.ToList();

            var totalInc = s.YearToDateIncome;
            var totalExp = s.YearToDateExpense;
            var margin = s.NetMarginPercent;
            var healthRaw = 72m + (decimal)margin * 0.35m + (decimal)(gelir.Zip(gider, (a, b) => a - b).Average()) * 0.08m;
            var health = ClampDecimalToInt(healthRaw, 65, 97);

            var budget = await Budgets.OrderByDescending(b => b.TargetAmount).FirstOrDefaultAsync(ct);
            var budgetTarget = budget?.TargetAmount ?? 1;
            var budgetActual = budget?.ActualAmount ?? totalExp;
            var budgetPct = budgetTarget <= 0 ? 0 : ClampDecimalToInt(budgetActual / budgetTarget * 100m, 55, 100);

            var riskLevel = margin < 8 ? "high" : margin < 15 ? "med" : "low";
            var riskTop = margin < 10
                ? "En kritik: Düşük brüt marj — gider ve gelir dengesi gözden geçirilmeli."
                : "En kritik: Operasyonel gider hızı — bütçe kalemleri izleniyor.";

            var fis = await Expenses
                .OrderByDescending(x => x.Date)
                .Take(3)
                .Select(x => new
                {
                    ad = x.VendorName,
                    tut = "₺" + FmtTr(x.Amount),
                    st = x.IsAnomaly || x.ApprovalStatus != "Onaylandı" ? "warn" : "ok",
                    dur = x.ApprovalStatus
                })
                .ToListAsync(ct);

            var nextTax = await TaxPayments
                .Where(t => t.Status == "Bekliyor" || t.Status == "Gecikmiş")
                .OrderBy(t => t.DueDate)
                .FirstOrDefaultAsync(ct);

            var anom = await Expenses.CountAsync(x => x.IsAnomaly, ct);

            var notifs = new List<object>();
            if (nextTax != null)
            {
                notifs.Add(new
                {
                    tip = "crit",
                    icon = "fa-file-invoice-dollar",
                    bg = "rgba(239,68,68,0.18)",
                    color = "#fca5a5",
                    t = $"Vergi: {nextTax.TaxType} vadesi yaklaşıyor",
                    d = $"{nextTax.PeriodLabel} · {nextTax.DueDate:dd MMM yyyy}",
                    z = "Veritabanı"
                });
            }
            if (anom > 0)
            {
                notifs.Add(new
                {
                    tip = "warn",
                    icon = "fa-receipt",
                    bg = "rgba(245,158,11,0.16)",
                    color = "#fde68a",
                    t = $"{anom} anomali fiş/gider kaydı",
                    d = "Fiş Analizi · IsAnomaly=true",
                    z = "Bugün"
                });
            }
            notifs.Add(new
            {
                tip = "info",
                icon = "fa-info-circle",
                bg = "rgba(59,130,246,0.15)",
                color = "#93c5fd",
                t = "Özet veriler veritabanından üretildi",
                d = $"Yıl {today.Year} gelir/gider toplamları",
                z = "FinAlys"
            });

            var aiText = _ai.GetPredictiveAnalysis(new PredictiveAnalysisInput
            {
                Kind = PredictiveInsightKind.Index,
                Period = "monthly",
                TotalIncome = totalInc,
                TotalExpense = totalExp,
                NetMarginPercent = margin,
                HealthScore = health,
                AnomalyCount = anom,
                BudgetUtilizationPercent = budgetPct
            });

            return new
            {
                health,
                aiText = proReview.FullText,
                proAi = new
                {
                    proReview.PeriodLabel,
                    proReview.NextMonthForecast,
                    proReview.SavingsSuggestion,
                    proReview.RiskScore0To100
                },
                trendLabels = labels,
                gelir,
                gider,
                liqLabels = labels,
                liqRatio = liq,
                budgetPct,
                budgetTarget,
                budgetActual,
                riskLevel,
                riskTop,
                fis,
                fisWarn = anom > 0
                    ? $"Verimlilik: {anom} adet anomali işareti var."
                    : "Verimlilik: Anomali kaydı bulunmuyor.",
                notifs
            };
        }

        private async Task<object> BuildIndexQuarterlyAsync(int year, CancellationToken ct, ProfessionalAIReviewResult proReview)
        {
            var labels = new[] { "Q1", "Q2", "Q3", "Q4" };
            var gelir = new List<decimal>();
            var gider = new List<decimal>();
            var liq = new List<decimal>();
            var qIncSums = await MonthlyIncomeSumsAsync(new DateTime(year, 1, 1), new DateTime(year + 1, 1, 1), ct);
            var qExpSums = await MonthlyExpenseSumsAsync(new DateTime(year, 1, 1), new DateTime(year + 1, 1, 1), ct);
            for (var q = 1; q <= 4; q++)
            {
                var inc = SumMonths(qIncSums, year, (q - 1) * 3 + 1, q * 3);
                var exp = SumMonths(qExpSums, year, (q - 1) * 3 + 1, q * 3);
                gelir.Add(Math.Round(ToK(inc), 0));
                gider.Add(Math.Round(ToK(exp), 0));
                var ratio = inc <= 0 ? 140m : Math.Round(120m + (inc - exp) / inc * 60m, 0);
                liq.Add(ClampDecimalToInt(ratio, 90, 170));
            }

            var budget = await Budgets.OrderByDescending(b => b.TargetAmount).FirstOrDefaultAsync(ct);
            var bT = (budget?.TargetAmount ?? 4_200_000m) * 3;
            var bA = (budget?.ActualAmount ?? 3_654_000m) * 3;

            var gK = gelir.Sum();
            var eK = gider.Sum();
            var totalIncQ = gK * 1000m;
            var totalExpQ = eK * 1000m;
            var marginQ = gK <= 0 ? 0m : (gK - eK) / gK * 100m;
            var anomQ = await Expenses.CountAsync(x => x.IsAnomaly, ct);
            var budgetPctQ = ClampDecimalToInt(bT <= 0 ? 0 : (bA / bT * 100m), 60, 100);
            var healthQ = ClampDecimalToInt(72m + marginQ * 0.35m, 65, 97);
            var aiTextQ = _ai.GetPredictiveAnalysis(new PredictiveAnalysisInput
            {
                Kind = PredictiveInsightKind.Index,
                Period = "quarterly",
                TotalIncome = totalIncQ,
                TotalExpense = totalExpQ,
                NetMarginPercent = marginQ,
                HealthScore = healthQ,
                AnomalyCount = anomQ,
                BudgetUtilizationPercent = budgetPctQ
            });

            return new
            {
                health = healthQ,
                aiText = proReview.FullText,
                proAi = new
                {
                    proReview.PeriodLabel,
                    proReview.NextMonthForecast,
                    proReview.SavingsSuggestion,
                    proReview.RiskScore0To100
                },
                trendLabels = labels,
                gelir,
                gider,
                liqLabels = labels,
                liqRatio = liq,
                budgetPct = ClampDecimalToInt(bT <= 0 ? 0 : (bA / bT * 100m), 60, 100),
                budgetTarget = bT,
                budgetActual = bA,
                riskLevel = "med",
                riskTop = "En kritik: Bütçe ve gerçekleşen harcama farkı — detay Bütçe Varyans’ta.",
                fis = new[]
                {
                    new { ad = "Son giderler", tut = "—", st = "ok", dur = "DB" }
                },
                fisWarn = "FinAlys: Çeyreklik konsolidasyon veritabanı kaynaklı.",
                notifs = new[]
                {
                    new
                    {
                        tip = "info",
                        icon = "fa-percent",
                        bg = "rgba(16,185,129,0.14)",
                        color = "#6ee7b7",
                        t = "Çeyreklik özet güncellendi",
                        d = $"Yıl {year}",
                        z = "Şimdi"
                    }
                }
            };
        }

        private async Task<object> BuildIndexYearlyAsync(CancellationToken ct, ProfessionalAIReviewResult proReview)
        {
            var years = Enumerable.Range(DateTime.Today.Year - 4, 5).ToList();
            var labels = years.Select(y => y.ToString()).ToList();
            var gelir = new List<decimal>();
            var gider = new List<decimal>();
            var liq = new List<decimal>();
            var yIncSums = await YearlyIncomeSumsAsync(years[0], years[^1], ct);
            var yExpSums = await YearlyExpenseSumsAsync(years[0], years[^1], ct);
            foreach (var y in years)
            {
                var inc = yIncSums.GetValueOrDefault(y);
                var exp = yExpSums.GetValueOrDefault(y);
                gelir.Add(Math.Round(ToK(inc), 0));
                gider.Add(Math.Round(ToK(exp), 0));
                var ratio = inc <= 0 ? 135m : Math.Round(118m + (inc - exp) / inc * 70m, 0);
                liq.Add(ClampDecimalToInt(ratio, 95, 185));
            }

            var totalInc = await Incomes.SumAsync(x => x.Amount, ct);
            var totalExp = await Expenses.SumAsync(x => x.Amount, ct);
            var marginY = totalInc <= 0 ? 0m : (totalInc - totalExp) / totalInc * 100m;
            var anomY = await Expenses.CountAsync(x => x.IsAnomaly, ct);
            var healthY = ClampDecimalToInt(72m + marginY * 0.35m, 65, 97);
            var budgetPctY = totalInc <= 0 ? 70 : ClampDecimalToInt(totalExp / totalInc * 85m, 55, 95);
            var aiTextY = _ai.GetPredictiveAnalysis(new PredictiveAnalysisInput
            {
                Kind = PredictiveInsightKind.Index,
                Period = "yearly",
                TotalIncome = totalInc,
                TotalExpense = totalExp,
                NetMarginPercent = marginY,
                HealthScore = healthY,
                AnomalyCount = anomY,
                BudgetUtilizationPercent = budgetPctY
            });

            return new
            {
                health = healthY,
                aiText = proReview.FullText,
                proAi = new
                {
                    proReview.PeriodLabel,
                    proReview.NextMonthForecast,
                    proReview.SavingsSuggestion,
                    proReview.RiskScore0To100
                },
                trendLabels = labels,
                gelir,
                gider,
                liqLabels = labels,
                liqRatio = liq,
                budgetPct = totalInc <= 0 ? 70 : ClampDecimalToInt(totalExp / totalInc * 85m, 55, 95),
                budgetTarget = totalInc,
                budgetActual = totalExp,
                riskLevel = "low",
                riskTop = "En kritik: Uzun vadeli trendler veritabanından — detaylı inceleme için modülleri kullanın.",
                fis = new[]
                {
                    new { ad = "Yıllık konsolidasyon", tut = "—", st = "ok", dur = "Özet" }
                },
                fisWarn = "Yıllık görünüm: tüm fiş ve giderler toplu.",
                notifs = new[]
                {
                    new
                    {
                        tip = "info",
                        icon = "fa-calendar-check",
                        bg = "rgba(59,130,246,0.15)",
                        color = "#93c5fd",
                        t = "Yıllık özet hazır",
                        d = "Gelir ve gider toplamları",
                        z = "Bugün"
                    }
                }
            };
        }

        private async Task<string> BuildGelirAsync(CancellationToken ct)
        {
            var monthly = await BuildGelirPeriodAsync("monthly", ct);
            var quarterly = await BuildGelirPeriodAsync("quarterly", ct);
            var yearly = await BuildGelirPeriodAsync("yearly", ct);
            return JsonSerializer.Serialize(new { monthly, quarterly, yearly }, JsonOpts);
        }

        private async Task<object> BuildGelirPeriodAsync(string mode, CancellationToken ct)
        {
            if (mode == "monthly")
            {
                var labels = MoFull.ToList();
                var incomeBar = new decimal[12];
                var expenseBar = new decimal[12];
                var year = DateTime.Today.Year;
                var incSums = await MonthlyIncomeSumsAsync(new DateTime(year, 1, 1), new DateTime(year + 1, 1, 1), ct);
                var expSums = await MonthlyExpenseSumsAsync(new DateTime(year, 1, 1), new DateTime(year + 1, 1, 1), ct);
                for (var m = 1; m <= 12; m++)
                {
                    incomeBar[m - 1] = Math.Round(ToK(incSums.GetValueOrDefault((year, m))), 1);
                    expenseBar[m - 1] = Math.Round(ToK(expSums.GetValueOrDefault((year, m))), 1);
                }

                var net = incomeBar.Zip(expenseBar, (i, e) => Math.Round(i - e, 1)).ToArray();
                var margin = incomeBar.Zip(expenseBar, (i, e) => i <= 0 ? 0m : Math.Round((i - e) / i * 100m, 1)).ToArray();

                var catExp = await Expenses
                    .Where(x => x.Date.Year == year)
                    .GroupBy(x => x.Category)
                    .Select(g => new { Name = g.Key, Sum = g.Sum(x => x.Amount) })
                    .OrderByDescending(x => x.Sum)
                    .ToListAsync(ct);
                var totalExp = catExp.Sum(x => x.Sum);
                var (doughnutLabels, doughnut) = PieShare(catExp.Select(c => (c.Name, c.Sum)), 6);

                var maxR = Math.Max(incomeBar.Max(), 1);
                var stepM = Math.Clamp(maxR / 8m + 1m, 1m, 1_000_000m);
                var step = (int)stepM;
                var labelsBe = Enumerable.Range(0, 9).Select(i => i * step).ToArray();
                var revenue = labelsBe.Select(v => (decimal)v).ToArray();
                var fixedCost = expenseBar.Average() * 0.42m;
                var cost = labelsBe.Select(v => Math.Round(fixedCost + v * 0.65m, 1)).ToArray();

                var topCats = catExp.Take(5).Select(c => c.Name).ToList();
                var rows = new List<object>
                {
                    new { key = "gelir", name = "Toplam Gelir", values = incomeBar, total = Math.Round(incomeBar.Sum(), 1) }
                };
                var catMonthSums = (await Expenses
                        .Where(x => x.Date >= new DateTime(year, 1, 1) && x.Date < new DateTime(year + 1, 1, 1) && topCats.Contains(x.Category))
                        .GroupBy(x => new { x.Category, x.Date.Month })
                        .Select(g => new { g.Key.Category, g.Key.Month, Sum = g.Sum(x => x.Amount) })
                        .ToListAsync(ct))
                    .ToDictionary(r => (r.Category, r.Month), r => r.Sum);
                foreach (var name in topCats)
                {
                    var vals = new decimal[12];
                    for (var m = 1; m <= 12; m++)
                        vals[m - 1] = Math.Round(-ToK(catMonthSums.GetValueOrDefault((name, m))), 1);
                    rows.Add(new { key = "gider", name, values = vals, total = Math.Round(vals.Sum(), 1) });
                }

                var otherVals = new decimal[12];
                for (var m = 1; m <= 12; m++)
                {
                    var topSum = topCats.Sum(c => catMonthSums.GetValueOrDefault((c, m)));
                    var monthTotal = expSums.GetValueOrDefault((year, m));
                    otherVals[m - 1] = Math.Round(-ToK(monthTotal - topSum), 1);
                }
                rows.Add(new { key = "gider", name = "Diğer", values = otherVals, total = Math.Round(otherVals.Sum(), 1) });
                rows.Add(new { key = "net", name = "Net Kâr / Zarar", values = net, total = Math.Round(net.Sum(), 1) });

                var sumInc = incomeBar.Sum();
                var sumExp = expenseBar.Sum();
                var sumNet = sumInc - sumExp;
                var avgMargin = sumInc <= 0 ? 0 : sumNet / sumInc * 100m;
                var anomGelirM = await Expenses.CountAsync(x => x.IsAnomaly && x.Date.Year == year, ct);
                var aiInsightM = _ai.GetPredictiveAnalysis(new PredictiveAnalysisInput
                {
                    Kind = PredictiveInsightKind.Gelir,
                    Period = "monthly",
                    TotalIncome = sumInc * 1000m,
                    TotalExpense = sumExp * 1000m,
                    NetMarginPercent = avgMargin,
                    AnomalyCount = anomGelirM
                });
                var aiConfidenceM = ClampInt((int)(72 + Math.Min(22, (double)decimal.Abs(avgMargin) * 0.28)), 72, 94);

                return new
                {
                    labels,
                    incomeBar,
                    expenseBar,
                    net,
                    margin,
                    doughnutLabels,
                    doughnut,
                    breakEven = new
                    {
                        labels = labelsBe,
                        revenue,
                        cost
                    },
                    summary = new
                    {
                        incomeM = FmtM(sumInc / 1000m),
                        expenseM = FmtM(sumExp / 1000m),
                        netK = FmtK(sumNet),
                        marginPct = avgMargin.ToString("0.#", new CultureInfo("tr-TR"))
                    },
                    aiInsight = aiInsightM,
                    aiConfidence = aiConfidenceM,
                    table = new { columns = labels, rows }
                };
            }

            if (mode == "quarterly")
            {
                var year = DateTime.Today.Year;
                var labels = new[] { "Q1", "Q2", "Q3", "Q4" };
                var incomeBar = new decimal[4];
                var expenseBar = new decimal[4];
                var incSums = await MonthlyIncomeSumsAsync(new DateTime(year, 1, 1), new DateTime(year + 1, 1, 1), ct);
                var expSums = await MonthlyExpenseSumsAsync(new DateTime(year, 1, 1), new DateTime(year + 1, 1, 1), ct);
                for (var q = 1; q <= 4; q++)
                {
                    incomeBar[q - 1] = Math.Round(ToK(SumMonths(incSums, year, (q - 1) * 3 + 1, q * 3)), 1);
                    expenseBar[q - 1] = Math.Round(ToK(SumMonths(expSums, year, (q - 1) * 3 + 1, q * 3)), 1);
                }
                var net = incomeBar.Zip(expenseBar, (i, e) => Math.Round(i - e, 1)).ToArray();
                var margin = incomeBar.Zip(expenseBar, (i, e) => i <= 0 ? 0m : Math.Round((i - e) / i * 100m, 1)).ToArray();
                var catExp = await Expenses.Where(x => x.Date.Year == year).GroupBy(x => x.Category).Select(g => new { Name = g.Key, Sum = g.Sum(x => x.Amount) }).OrderByDescending(x => x.Sum).ToListAsync(ct);
                var totalExp = catExp.Sum(x => x.Sum);
                var (doughnutLabels, doughnut) = PieShare(catExp.Select(c => (c.Name, c.Sum)), 6);
                var maxR = Math.Max(incomeBar.DefaultIfEmpty(1).Max(), 1);
                var stepQm = Math.Clamp(maxR / 6m + 1m, 1m, 1_000_000m);
                var stepQ = (int)stepQm;
                var labelsBe = Enumerable.Range(0, 8).Select(i => i * stepQ).ToArray();
                var revenue = labelsBe.Select(v => (decimal)v).ToArray();
                var fixedCost = expenseBar.Average() * 0.42m;
                var cost = labelsBe.Select(v => Math.Round(fixedCost + v * 0.65m, 1)).ToArray();
                var rows = new List<object>
                {
                    new { key = "gelir", name = "Toplam Gelir", values = incomeBar, total = Math.Round(incomeBar.Sum(), 1) },
                    new { key = "gider", name = "Toplam Gider", values = expenseBar.Select(x => -x).ToArray(), total = Math.Round(-expenseBar.Sum(), 1) },
                    new { key = "net", name = "Net Kâr / Zarar", values = net, total = Math.Round(net.Sum(), 1) }
                };
                var sumInc = incomeBar.Sum();
                var sumExp = expenseBar.Sum();
                var sumNet = sumInc - sumExp;
                var avgMargin = sumInc <= 0 ? 0 : sumNet / sumInc * 100m;
                var anomGelirQ = await Expenses.CountAsync(x => x.IsAnomaly && x.Date.Year == year, ct);
                var aiInsightQ = _ai.GetPredictiveAnalysis(new PredictiveAnalysisInput
                {
                    Kind = PredictiveInsightKind.Gelir,
                    Period = "quarterly",
                    TotalIncome = sumInc * 1000m,
                    TotalExpense = sumExp * 1000m,
                    NetMarginPercent = avgMargin,
                    AnomalyCount = anomGelirQ
                });
                var aiConfidenceQ = ClampInt((int)(72 + Math.Min(22, (double)decimal.Abs(avgMargin) * 0.28)), 72, 94);
                return new
                {
                    labels,
                    incomeBar,
                    expenseBar,
                    net,
                    margin,
                    doughnutLabels,
                    doughnut,
                    breakEven = new { labels = labelsBe, revenue, cost },
                    summary = new
                    {
                        incomeM = FmtM(sumInc / 1000m),
                        expenseM = FmtM(sumExp / 1000m),
                        netK = FmtK(sumNet),
                        marginPct = avgMargin.ToString("0.#", new CultureInfo("tr-TR"))
                    },
                    aiInsight = aiInsightQ,
                    aiConfidence = aiConfidenceQ,
                    table = new { columns = labels.ToList(), rows }
                };
            }

            {
                var years = Enumerable.Range(DateTime.Today.Year - 4, 5).ToList();
                var labels = years.Select(y => y.ToString()).ToList();
                var incomeBar = new List<decimal>();
                var expenseBar = new List<decimal>();
                var yIncSums = await YearlyIncomeSumsAsync(years[0], years[^1], ct);
                var yExpSums = await YearlyExpenseSumsAsync(years[0], years[^1], ct);
                foreach (var y in years)
                {
                    incomeBar.Add(Math.Round(ToK(yIncSums.GetValueOrDefault(y)), 1));
                    expenseBar.Add(Math.Round(ToK(yExpSums.GetValueOrDefault(y)), 1));
                }
                var net = incomeBar.Zip(expenseBar, (i, e) => Math.Round(i - e, 1)).ToList();
                var margin = incomeBar.Zip(expenseBar, (i, e) => i <= 0 ? 0m : Math.Round((i - e) / i * 100m, 1)).ToList();
                var catExp = await Expenses.GroupBy(x => x.Category).Select(g => new { Name = g.Key, Sum = g.Sum(x => x.Amount) }).OrderByDescending(x => x.Sum).ToListAsync(ct);
                var totalExp = catExp.Sum(x => x.Sum);
                var (doughnutLabels, doughnut) = PieShare(catExp.Select(c => (c.Name, c.Sum)), 6);
                var maxR = Math.Max(incomeBar.DefaultIfEmpty(1).Max(), 1);
                var stepYm = Math.Clamp(maxR / 5m + 1m, 1m, 1_000_000m);
                var stepY = (int)stepYm;
                var labelsBe = Enumerable.Range(0, 6).Select(i => i * stepY).ToArray();
                var revenue = labelsBe.Select(v => (decimal)v).ToArray();
                var fixedCost = expenseBar.Average() * 0.42m;
                var cost = labelsBe.Select(v => Math.Round(fixedCost + v * 0.65m, 1)).ToArray();
                var rows = new List<object>
                {
                    new { key = "gelir", name = "Toplam Gelir", values = incomeBar.ToArray(), total = Math.Round(incomeBar.Sum(), 1) },
                    new { key = "gider", name = "Toplam Gider", values = expenseBar.Select(x => -x).ToArray(), total = Math.Round(-expenseBar.Sum(), 1) },
                    new { key = "net", name = "Net Kâr / Zarar", values = net.ToArray(), total = Math.Round(net.Sum(), 1) }
                };
                var sumInc = incomeBar.Sum();
                var sumExp = expenseBar.Sum();
                var sumNet = sumInc - sumExp;
                var avgMargin = sumInc <= 0 ? 0 : sumNet / sumInc * 100m;
                var anomGelirY = await Expenses.CountAsync(x => x.IsAnomaly, ct);
                var aiInsightY = _ai.GetPredictiveAnalysis(new PredictiveAnalysisInput
                {
                    Kind = PredictiveInsightKind.Gelir,
                    Period = "yearly",
                    TotalIncome = sumInc * 1000m,
                    TotalExpense = sumExp * 1000m,
                    NetMarginPercent = avgMargin,
                    AnomalyCount = anomGelirY
                });
                var aiConfidenceY = ClampInt((int)(72 + Math.Min(22, (double)decimal.Abs(avgMargin) * 0.28)), 72, 94);
                return new
                {
                    labels,
                    incomeBar,
                    expenseBar,
                    net,
                    margin,
                    doughnutLabels,
                    doughnut,
                    breakEven = new { labels = labelsBe, revenue, cost },
                    summary = new
                    {
                        incomeM = FmtM(sumInc / 1000m),
                        expenseM = FmtM(sumExp / 1000m),
                        netK = FmtK(sumNet),
                        marginPct = avgMargin.ToString("0.#", new CultureInfo("tr-TR"))
                    },
                    aiInsight = aiInsightY,
                    aiConfidence = aiConfidenceY,
                    table = new { columns = labels, rows }
                };
            }
        }

        private async Task<string> BuildNakitAsync(CancellationToken ct)
        {
            var monthly = await BuildNakitPeriodAsync("monthly", ct);
            var quarterly = await BuildNakitPeriodAsync("quarterly", ct);
            var yearly = await BuildNakitPeriodAsync("yearly", ct);
            return JsonSerializer.Serialize(new { monthly, quarterly, yearly }, JsonOpts);
        }

        private async Task<object> BuildNakitPeriodAsync(string mode, CancellationToken ct)
        {
            if (mode == "monthly")
            {
                var year = DateTime.Today.Year;
                var labels = MoAbbr.ToList();
                var inflow = new decimal[12];
                var outflow = new decimal[12];
                var incSums = await MonthlyIncomeSumsAsync(new DateTime(year, 1, 1), new DateTime(year + 1, 1, 1), ct);
                var expSums = await MonthlyExpenseSumsAsync(new DateTime(year, 1, 1), new DateTime(year + 1, 1, 1), ct);
                for (var m = 1; m <= 12; m++)
                {
                    inflow[m - 1] = Math.Round(ToK(incSums.GetValueOrDefault((year, m))), 1);
                    outflow[m - 1] = Math.Round(ToK(expSums.GetValueOrDefault((year, m))), 1);
                }
                var totalInc = inflow.Sum();
                var totalOut = outflow.Sum();
                var ratio = totalOut <= 0 ? 2.2m : Math.Round(totalInc / totalOut, 2);
                var catOut = await Expenses.Where(x => x.Date.Year == year).GroupBy(x => x.Category).Select(g => new { g.Key, Sum = g.Sum(x => x.Amount) }).OrderByDescending(x => x.Sum).ToListAsync(ct);
                var (outPieLabels, outPie) = PieShare(catOut.Select(c => (c.Key, c.Sum)), 5);
                var catIn = await Incomes.Where(x => x.Date.Year == year).GroupBy(x => x.Category).Select(g => new { g.Key, Sum = g.Sum(x => x.Amount) }).ToListAsync(ct);
                var (inPieLabels, inPie) = PieShare(catIn.Select(c => (c.Key, c.Sum)), 4);
                return new
                {
                    labels,
                    inflow,
                    outflow,
                    currentRatio = ratio,
                    summary = new
                    {
                        inM = FmtM(totalInc / 1000m),
                        outM = FmtM(totalOut / 1000m),
                        netK = FmtK(totalInc - totalOut),
                        cashK = FmtK(totalInc - totalOut)
                    },
                    outPieLabels,
                    outPie,
                    inPieLabels,
                    inPie,
                    insight = NakitInsight(totalInc, totalOut, 12, "ay"),
                    movements = await BuildNakitMovementsAsync(ct)
                };
            }
            if (mode == "quarterly")
            {
                var year = DateTime.Today.Year;
                var labels = new[] { "Q1", "Q2", "Q3", "Q4" };
                var inflow = new decimal[4];
                var outflow = new decimal[4];
                var incSums = await MonthlyIncomeSumsAsync(new DateTime(year, 1, 1), new DateTime(year + 1, 1, 1), ct);
                var expSums = await MonthlyExpenseSumsAsync(new DateTime(year, 1, 1), new DateTime(year + 1, 1, 1), ct);
                for (var q = 1; q <= 4; q++)
                {
                    inflow[q - 1] = Math.Round(ToK(SumMonths(incSums, year, (q - 1) * 3 + 1, q * 3)), 1);
                    outflow[q - 1] = Math.Round(ToK(SumMonths(expSums, year, (q - 1) * 3 + 1, q * 3)), 1);
                }
                var totalInc = inflow.Sum();
                var totalOut = outflow.Sum();
                var ratio = totalOut <= 0 ? 2m : Math.Round(totalInc / totalOut, 2);
                var catOutQ = await Expenses.Where(x => x.Date.Year == year).GroupBy(x => x.Category).Select(g => new { g.Key, Sum = g.Sum(x => x.Amount) }).ToListAsync(ct);
                var (outPieLabels, outPie) = PieShare(catOutQ.Select(c => (c.Key, c.Sum)), 5);
                var catInQ = await Incomes.Where(x => x.Date.Year == year).GroupBy(x => x.Category).Select(g => new { g.Key, Sum = g.Sum(x => x.Amount) }).ToListAsync(ct);
                var (inPieLabels, inPie) = PieShare(catInQ.Select(c => (c.Key, c.Sum)), 4);
                return new
                {
                    labels,
                    inflow,
                    outflow,
                    currentRatio = ratio,
                    summary = new
                    {
                        inM = FmtM(totalInc / 1000m),
                        outM = FmtM(totalOut / 1000m),
                        netK = FmtK(totalInc - totalOut),
                        cashK = FmtK(totalInc - totalOut)
                    },
                    outPieLabels,
                    outPie,
                    inPieLabels,
                    inPie,
                    insight = NakitInsight(totalInc, totalOut, 4, "çeyrek"),
                    movements = await BuildNakitMovementsAsync(ct)
                };
            }

            {
                var years = Enumerable.Range(DateTime.Today.Year - 4, 5).ToList();
                var labels = years.Select(y => y.ToString()).ToList();
                var inflow = new List<decimal>();
                var outflow = new List<decimal>();
                var yIncSums = await YearlyIncomeSumsAsync(years[0], years[^1], ct);
                var yExpSums = await YearlyExpenseSumsAsync(years[0], years[^1], ct);
                foreach (var y in years)
                {
                    inflow.Add(Math.Round(ToK(yIncSums.GetValueOrDefault(y)), 1));
                    outflow.Add(Math.Round(ToK(yExpSums.GetValueOrDefault(y)), 1));
                }
                var totalInc = inflow.Sum();
                var totalOut = outflow.Sum();
                var ratio = totalOut <= 0 ? 2.3m : Math.Round(totalInc / totalOut, 2);
                var catOutY = await Expenses.GroupBy(x => x.Category).Select(g => new { g.Key, Sum = g.Sum(x => x.Amount) }).ToListAsync(ct);
                var (outPieLabels, outPie) = PieShare(catOutY.Select(c => (c.Key, c.Sum)), 5);
                var catInY = await Incomes.GroupBy(x => x.Category).Select(g => new { g.Key, Sum = g.Sum(x => x.Amount) }).ToListAsync(ct);
                var (inPieLabels, inPie) = PieShare(catInY.Select(c => (c.Key, c.Sum)), 4);
                return new
                {
                    labels,
                    inflow,
                    outflow,
                    currentRatio = ratio,
                    summary = new
                    {
                        inM = FmtM(totalInc / 1000m),
                        outM = FmtM(totalOut / 1000m),
                        netK = FmtK(totalInc - totalOut),
                        cashK = FmtK(totalInc - totalOut)
                    },
                    outPieLabels,
                    outPie,
                    inPieLabels,
                    inPie,
                    insight = NakitInsight(totalInc, totalOut, inflow.Count, "yıl"),
                    movements = await BuildNakitMovementsAsync(ct)
                };
            }
        }

        private async Task<List<object>> BuildNakitMovementsAsync(CancellationToken ct)
        {
            // DB'den ham veri çek — string birleştirmeyi EF'e bırakma, bellekte yap.
            var rawExp = await Expenses
                .OrderByDescending(x => x.Date)
                .ThenByDescending(x => x.Id)
                .Take(200)
                .Select(x => new
                {
                    x.Id,
                    x.Date,
                    x.Category,
                    x.VendorName,   // Açıklama sütununda gösterilecek asıl ad
                    x.Description,  // ek not (ödeme yöntemi vb.)
                    x.Amount
                })
                .ToListAsync(ct);

            // Bellekte projection: VendorName daima önce — EF translation riski yok.
            var exp = rawExp.Select(x => new
            {
                id = x.Id,
                type = "expense",
                date = x.Date.ToString("yyyy-MM-dd"),
                category = x.Category,
                description = BuildExpenseDescription(x.VendorName, x.Description),
                amount = -x.Amount
            }).ToList();

            var rawInc = await Incomes
                .OrderByDescending(x => x.Date)
                .ThenByDescending(x => x.Id)
                .Take(100)
                .Select(x => new
                {
                    x.Id,
                    x.Date,
                    x.Category,
                    x.SourceName,
                    x.Amount
                })
                .ToListAsync(ct);

            var inc = rawInc.Select(x => new
            {
                id = x.Id,
                type = "income",
                date = x.Date.ToString("yyyy-MM-dd"),
                category = x.Category,
                description = x.SourceName,
                amount = x.Amount
            }).ToList();

            return exp.Cast<object>()
                .Concat(inc.Cast<object>())
                .OrderByDescending(x => ((dynamic)x).date)
                .ThenByDescending(x => ((dynamic)x).id)
                .Take(300)
                .ToList();
        }

        /// <summary>
        /// Tablo Açıklama sütunu: VendorName her zaman önce gelir.
        /// Description sadece "Nakit", "Kredi Kartı" gibi kısa notlarsa gösterme;
        /// gerçek bir kullanıcı notu varsa yanına ekle.
        /// </summary>
        private static string BuildExpenseDescription(string vendorName, string? description)
        {
            // Description yoksa ya da sadece ödeme yöntemi kısaltmasıysa sadece VendorName döndür.
            if (string.IsNullOrWhiteSpace(description))
                return vendorName;

            var d = description.Trim();

            // "Ödeme: Nakit", "Ödeme: Kredi Kartı" vb. eski format — sadece VendorName göster
            if (d.StartsWith("Ödeme:", StringComparison.OrdinalIgnoreCase))
                return vendorName;

            // "Nakit", "Kredi Kartı", "Havale" tek başınaysa — sadece VendorName göster
            if (d is "Nakit" or "Kredi Kartı" or "Havale" or "—")
                return vendorName;

            // Gerçek bir not varsa: "Migros (Haftalık alışveriş)"
            return $"{vendorName} ({d})";
        }

        private async Task<string> BuildButceAsync(CancellationToken ct)
        {
            var budgets = await Budgets.OrderBy(b => b.Name).ToListAsync(ct);
            var year = DateTime.Today.Year;

            var monthly = await BuildButceModeAsync(budgets, year, "monthly", ct);
            var quarterly = await BuildButceModeAsync(budgets, year, "quarterly", ct);
            var yearly = await BuildButceModeAsync(budgets, year, "yearly", ct);

            return JsonSerializer.Serialize(new { monthly, quarterly, yearly }, JsonOpts);
        }

        private async Task<object> BuildButceModeAsync(List<Budget> budgets, int year, string mode, CancellationToken ct)
        {
            // Bütçe hedefleri kullanıcının girdiği haliyle (ad, dönem, tutar) yansıtılır; dönem seçimine göre bölünmez/çarpılmaz.
            var distLabels = budgets.Select(b => b.Name).ToList();
            var distValues = budgets.Select(b => b.TargetAmount).ToList();
            var sapma = budgets.Take(8).Select(b =>
            {
                var pct = b.TargetAmount <= 0 ? 0 : (int)Math.Round(b.ActualAmount / b.TargetAmount * 100m);
                return new { name = b.Name, pct };
            }).ToList();
            var rows = budgets.OrderByDescending(b => b.PeriodStart).Select(b => new
            {
                k = b.Name,
                s = b.PeriodStart.ToString("dd.MM.yyyy", System.Globalization.CultureInfo.InvariantCulture),
                e = b.PeriodEnd.ToString("dd.MM.yyyy", System.Globalization.CultureInfo.InvariantCulture),
                p = b.TargetAmount,
                a = b.ActualAmount
            }).ToList();

            if (mode == "monthly")
            {
                var labels = MoFull.ToList();
                var planned = new decimal[12];
                var actual = new decimal[12];
                var monthlyTarget = budgets.Count == 0 ? 0 : budgets.Sum(b => b.TargetAmount) / 12m;
                var expSums = await MonthlyExpenseSumsAsync(new DateTime(year, 1, 1), new DateTime(year + 1, 1, 1), ct);
                for (var m = 1; m <= 12; m++)
                {
                    planned[m - 1] = Math.Round(ToK(monthlyTarget), 1);
                    actual[m - 1] = Math.Round(ToK(expSums.GetValueOrDefault((year, m))), 1);
                }



                return new { labels, planned, actual, distLabels, distValues, sapma, rows };
            }

            if (mode == "quarterly")
            {
                var labels = new[] { "Q1", "Q2", "Q3", "Q4" };
                var planned = new decimal[4];
                var actual = new decimal[4];
                var qTarget = budgets.Count == 0 ? 0 : budgets.Sum(b => b.TargetAmount) / 4m;
                var expSums = await MonthlyExpenseSumsAsync(new DateTime(year, 1, 1), new DateTime(year + 1, 1, 1), ct);
                for (var q = 1; q <= 4; q++)
                {
                    planned[q - 1] = Math.Round(ToK(qTarget), 1);
                    actual[q - 1] = Math.Round(ToK(SumMonths(expSums, year, (q - 1) * 3 + 1, q * 3)), 1);
                }



                return new { labels, planned, actual, distLabels, distValues, sapma, rows };
            }

            {
                var labels = Enumerable.Range(year - 4, 5).Select(y => y.ToString()).ToList();
                var planned = new List<decimal>();
                var actual = new List<decimal>();
                var yExpSums = await YearlyExpenseSumsAsync(year - 4, year, ct);
                foreach (var y in Enumerable.Range(year - 4, 5))
                {
                    var py = budgets.Where(b => b.PeriodStart.Year <= y && b.PeriodEnd.Year >= y).Sum(b => b.TargetAmount);
                    if (py == 0) py = budgets.Sum(b => b.TargetAmount);
                    planned.Add(Math.Round(ToK(py), 1));
                    actual.Add(Math.Round(ToK(yExpSums.GetValueOrDefault(y)), 1));
                }



                return new { labels, planned, actual, distLabels, distValues, sapma, rows };
            }
        }

        private async Task<string> BuildVergiAsync(CancellationToken ct)
        {
            var taxes = await TaxPayments.OrderBy(t => t.DueDate).ToListAsync(ct);
            var totalAcc = taxes.Sum(t => t.Accrued);
            var totalPaid = taxes.Sum(t => t.Paid);
            var next = taxes.FirstOrDefault(t => t.Remaining > 0 && t.Status != "Ödendi");
            var score = totalAcc <= 0 ? 96 : ClampDecimalToInt(100m - (totalAcc - totalPaid) / totalAcc * 25m, 88, 99);

            var timelineLabels = Enumerable.Range(-8, 9).Select(i => MoAbbr[(DateTime.Today.AddMonths(i).Month - 1 + 12) % 12]).ToList();
            var kdvArr = new decimal[9];
            var muhtasarArr = new decimal[9];
            var geciciArr = new decimal[9];
            var kurumlarArr = new decimal[9];
            foreach (var t in taxes)
            {
                for (var idx = 0; idx < 9; idx++)
                {
                    var month = DateTime.Today.AddMonths(-8 + idx);
                    var start = new DateTime(month.Year, month.Month, 1);
                    var end = start.AddMonths(1).AddDays(-1);
                    if (t.DueDate < start || t.DueDate > end) continue;
                    var amt = Math.Round(ToK(t.Accrued), 1);
                    if (t.TaxType.Contains("KDV", StringComparison.OrdinalIgnoreCase)) kdvArr[idx] += amt;
                    else if (t.TaxType.Contains("Muhtasar", StringComparison.OrdinalIgnoreCase)) muhtasarArr[idx] += amt;
                    else if (t.TaxType.Contains("Geçici", StringComparison.OrdinalIgnoreCase)) geciciArr[idx] += amt;
                    else if (t.TaxType.Contains("Kurum", StringComparison.OrdinalIgnoreCase)) kurumlarArr[idx] += amt;
                }
            }

            var kdvTotal = taxes.Where(t => t.TaxType.Contains("KDV", StringComparison.OrdinalIgnoreCase)).Sum(t => t.Accrued);
            var muTotal = taxes.Where(t => t.TaxType.Contains("Muhtasar", StringComparison.OrdinalIgnoreCase)).Sum(t => t.Accrued);
            var geTotal = taxes.Where(t => t.TaxType.Contains("Geçici", StringComparison.OrdinalIgnoreCase)).Sum(t => t.Accrued);
            var kuTotal = taxes.Where(t => t.TaxType.Contains("Kurum", StringComparison.OrdinalIgnoreCase)).Sum(t => t.Accrued);
            var pieTotal = kdvTotal + muTotal + geTotal + kuTotal;
            decimal[] pie;
            if (pieTotal <= 0)
                pie = new[] { 0m, 0m, 0m, 0m };
            else
                pie = new[]
                {
                    Math.Round(kdvTotal / pieTotal * 100m, 1),
                    Math.Round(muTotal / pieTotal * 100m, 1),
                    Math.Round(geTotal / pieTotal * 100m, 1),
                    Math.Round(kuTotal / pieTotal * 100m, 1)
                };

            var today = DateTime.Today;
            var openTaxes = taxes.Where(t => t.Remaining > 0 && t.Status != "Ödendi").ToList();
            var taxCard = new
            {
                accrued = totalAcc,
                paid = totalPaid,
                remaining = taxes.Sum(t => t.Remaining),
                overdueCount = openTaxes.Count(t => t.DueDate.Date < today),
                upcomingCount = openTaxes.Count(t => t.DueDate.Date >= today && t.DueDate.Date <= today.AddDays(30)),
                recordCount = taxes.Count
            };

            var monthly = new
            {
                taxCard,
                pieLabels = new[] { "KDV", "Muhtasar", "Geçici Vergi", "Kurumlar Vergisi" },
                timelineLabels,
                kdv = kdvArr.ToList(),
                muhtasar = muhtasarArr.ToList(),
                gecici = geciciArr.ToList(),
                kurumlar = kurumlarArr.ToList(),
                pie,
                summary = new
                {
                    liability = totalAcc,
                    paid = totalPaid,
                    nextAmt = next?.Remaining ?? 0,
                    nextLabel = next == null ? "—" : $"{next.DueDate:dd MMM yyyy} · {next.TaxType}",
                    score
                },
                rows = taxes.Select(t => new
                {
                    t = t.TaxType,
                    d = t.PeriodLabel,
                    tah = t.Accrued,
                    ode = t.Paid,
                    kal = t.Remaining,
                    son = t.DueDate.ToString("yyyy-MM-dd"),
                    st = t.Status
                }).ToList()
            };

            // Vergi verileri dönemden bağımsız, TaxPayment kayıtlarından hesaplanır.
            var quarterly = monthly;
            var yearly = monthly;

            return JsonSerializer.Serialize(new { monthly, quarterly, yearly }, JsonOpts);
        }

        private async Task<string> BuildRiskAsync(CancellationToken ct)
        {
            var rs = await GetRiskScoreAsync(ct);
            var riskPct = rs.RiskPercent0To100;
            var anom = rs.AnomalyCount;

            var anomExp = await Expenses
                .Where(x => x.IsAnomaly)
                .OrderByDescending(x => x.Amount)
                .Take(5)
                .ToListAsync(ct);

            var rowsDb = new List<object>();
            foreach (var x in anomExp)
            {
                rowsDb.Add(new
                {
                    ad = $"Anomali: {x.VendorName}",
                    kat = x.Category,
                    etki = "Yüksek",
                    aks = "Satın alma incelemesi",
                    son = x.Date.ToString("yyyy-MM-dd")
                });
            }

            var totalIncR = await Incomes.SumAsync(x => x.Amount, ct);
            var totalExpR = await Expenses.SumAsync(x => x.Amount, ct);
            var marginR = totalIncR <= 0 ? (decimal?)null : (totalIncR - totalExpR) / totalIncR * 100m;

            string MakeRiskAiText(int rp, int criticalForDisplay) =>
                _ai.GetPredictiveAnalysis(new PredictiveAnalysisInput
                {
                    Kind = PredictiveInsightKind.Risk,
                    Period = "monthly",
                    TotalIncome = totalIncR,
                    TotalExpense = totalExpR,
                    NetMarginPercent = marginR,
                    RiskPercent0To100 = rp,
                    AnomalyCount = anom,
                    CriticalRiskCount = criticalForDisplay
                });

            // Risk matrisi: kurallara ve kullanıcının kayıtlarına dayalı oranlar (X = etki, Y = olasılık; ikisi de %).
            var tr = new CultureInfo("tr-TR");
            var expCount = await Expenses.CountAsync(ct);
            var anomAmt = await Expenses.Where(x => x.IsAnomaly).SumAsync(x => (decimal?)x.Amount, ct) ?? 0m;
            var budgetList = await Budgets.ToListAsync(ct);
            var overBudgets = budgetList.Where(b => b.TargetAmount > 0 && b.ActualAmount > b.TargetAmount).ToList();
            var todayR = DateTime.Today;
            var taxList = await TaxPayments.ToListAsync(ct);
            var overdueTax = taxList.Where(t => t.Remaining > 0 && t.Status != "Ödendi" && t.DueDate.Date < todayR).ToList();
            var taxAccrued = taxList.Sum(t => t.Accrued);

            static double Pct(decimal part, decimal whole) => whole <= 0 ? 0 : (double)Math.Min(100m, Math.Round(part / whole * 100m, 1));
            var bubbles = new List<object>();
            var riskItems = new List<(string label, int score, string detail, string color)>();
            void Bubble(string label, double x, double y, string detail, string fill, string stroke)
            {
                riskItems.Add((label, (int)Math.Round((x + y) / 2), detail, stroke));
                if (x <= 0 && y <= 0) return;
                bubbles.Add(new { label, x, y, r = 10 + (int)Math.Round((x + y) / 10), detail, fill, stroke });
            }
            Bubble("Anormal Harcama", Pct(anomAmt, totalExpR), Pct(anom, expCount),
                $"{anom} işaretli işlem, toplam ₺{anomAmt.ToString("N0", tr)}", "rgba(239, 68, 68, 0.5)", "#ef4444");
            var overshoot = overBudgets.Sum(b => b.ActualAmount - b.TargetAmount);
            Bubble("Bütçe Aşımı", Pct(overshoot, budgetList.Sum(b => b.TargetAmount)), Pct(overBudgets.Count, budgetList.Count),
                $"{budgetList.Count} hedefin {overBudgets.Count} tanesi aşıldı, aşım ₺{overshoot.ToString("N0", tr)}", "rgba(245, 158, 11, 0.5)", "#f59e0b");
            var deficit = Math.Max(0, totalExpR - totalIncR);
            Bubble("Nakit Açığı", Pct(deficit, totalExpR), totalIncR <= 0 && totalExpR > 0 ? 100 : Pct(totalExpR, totalIncR),
                $"Gider ₺{totalExpR.ToString("N0", tr)}, gelir ₺{totalIncR.ToString("N0", tr)}", "rgba(59, 130, 246, 0.45)", "#3b82f6");
            var overdueRemain = overdueTax.Sum(t => t.Remaining);
            Bubble("Vergi Gecikmesi", Pct(overdueRemain, taxAccrued), Pct(overdueTax.Count, taxList.Count),
                $"{overdueTax.Count} gecikmiş ödeme, kalan ₺{overdueRemain.ToString("N0", tr)}", "rgba(168, 85, 247, 0.45)", "#a855f7");

            var monthly = new
            {
                summary = new { riskPct, critical = anom },
                riskAiText = MakeRiskAiText(riskPct, rs.CriticalSignals),
                bubbles,
                priorities = riskItems.OrderByDescending(i => i.score)
                    .Select(i => new { label = i.label, score = i.score, detail = i.detail, color = i.color }).ToList(),
                rows = rowsDb
            };

            // Risk göstergeleri dönemden bağımsız, gerçek kayıtlardan hesaplanır.
            var quarterly = monthly;
            var yearly = monthly;

            return JsonSerializer.Serialize(new { monthly, quarterly, yearly }, JsonOpts);
        }

        private async Task<string> BuildFisAsync(CancellationToken ct)
        {
            var list = await Expenses.OrderByDescending(x => x.Date).Take(40).ToListAsync(ct);
            var count = await Expenses.CountAsync(ct);
            var sum = await Expenses.SumAsync(x => x.Amount, ct);
            var anomalies = await Expenses.CountAsync(x => x.IsAnomaly, ct);

            string Icon(string cat) => cat switch
            {
                "Lojistik" => "fa-truck",
                "Gıda" => "fa-shopping-basket",
                "Akaryakıt" => "fa-gas-pump",
                "Ofis" or "Kırtasiye" => "fa-laptop",
                _ => "fa-receipt"
            };

            var receipts = list.Take(7).Select(x => new
            {
                id = string.IsNullOrEmpty(x.ReceiptRef) ? ("FŞ-" + x.Id) : x.ReceiptRef,
                isletme = x.VendorName,
                tarih = x.Date.ToString("yyyy-MM-dd"),
                kat = x.Category,
                icon = Icon(x.Category),
                tutar = x.Amount
            }).ToList();

            var anomalyList = list.Where(x => x.IsAnomaly).Take(3).Select(x => new
            {
                sev = "warn",
                baslik = $"Anomali: {x.VendorName}",
                metin = $"Tutar {FmtTr(x.Amount)} TL — kategori {x.Category}.",
                neden = _ai.GetAnomalyReason(x.Amount, x.Category),
                oneri = "İnceleme ve onay sürecini tamamlayın.",
                id = "a" + x.Id
            }).ToList();

            var rows = list.Take(12).Select(x =>
            {
                var mat = x.Amount - x.VatAmount;
                var kdvPct = mat <= 0 ? 0 : (int)Math.Round(x.VatAmount / mat * 100m);
                return new
                {
                    dbId = x.Id,
                    id = string.IsNullOrEmpty(x.ReceiptRef) ? ("FŞ-" + x.Id) : x.ReceiptRef,
                    ted = x.VendorName,
                    kat = x.Category,
                    kdv = kdvPct,
                    mat,
                    top = x.Amount,
                    st = x.ApprovalStatus,
                    isAnomaly = x.IsAnomaly,
                    anomalyReason = x.IsAnomaly ? _ai.GetAnomalyReason(x.Amount, x.Category) : null
                };
            }).ToList();

            // Radar eksenleri: yalnızca kullanıcının gider kayıtlarından kural tabanlı hesaplanır.
            var radarLabels = new List<string>();
            var radar = new List<int>();
            var radarDetail = new List<string>();
            void Axis(string label, int ok, int total)
            {
                if (total <= 0) return;
                radarLabels.Add(label);
                radar.Add((int)Math.Round(ok * 100m / total));
                radarDetail.Add($"{ok}/{total} kayıt");
            }
            Axis("Belge Kalitesi", await Expenses.CountAsync(x => x.ReceiptRef != null && x.ReceiptRef != "", ct), count);
            Axis("Onay Oranı", await Expenses.CountAsync(x => x.ApprovalStatus == "Onaylandı", ct), count);
            Axis("Anomalisiz İşlem", count - anomalies, count);
            Axis("KDV Kaydı", await Expenses.CountAsync(x => x.VatAmount > 0, ct), count);
            Axis("Açıklama Doluluğu", await Expenses.CountAsync(x => x.Description != null && x.Description != "", ct), count);
            var budgetsAll = await Budgets.ToListAsync(ct);
            Axis("Bütçe Uyumu", budgetsAll.Count(b => b.TargetAmount <= 0 || b.ActualAmount <= b.TargetAmount), budgetsAll.Count);
            // Tasarruf senaryosu: en yüksek 4 gider kategorisinde %10 azaltım (bin ₺, kümülatif).
            var topCats = await Expenses.GroupBy(x => x.Category).Select(g => new { Name = g.Key, Sum = g.Sum(x => x.Amount) }).OrderByDescending(x => x.Sum).Take(4).ToListAsync(ct);
            var savingsLabels = new List<string> { "Başlangıç" };
            var savingsCumulative = new List<decimal> { 0m };
            var cum = 0m;
            foreach (var c in topCats)
            {
                cum += Math.Round(ToK(c.Sum * 0.10m), 1);
                savingsLabels.Add(c.Name);
                savingsCumulative.Add(cum);
            }
            if (topCats.Count > 0) { savingsLabels.Add("Toplam Potansiyel"); savingsCumulative.Add(cum); }
            var score = radar.Count == 0 ? 0 : (int)Math.Round(radar.Average());

            var monthly = new
            {
                summary = new { count, amount = sum, anomalies, score },
                radarLabels,
                radar,
                radarDetail,
                savingsLabels,
                savingsCumulative,
                receipts,
                anomalies = anomalyList,
                rows
            };

            // Veriler dönemden bağımsız, gerçek kayıtlardan hesaplanır.
            var quarterly = monthly;
            var yearly = monthly;

            return JsonSerializer.Serialize(new { monthly, quarterly, yearly }, JsonOpts);
        }
    }
}
