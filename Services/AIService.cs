using System.Globalization;
using FinAlys.Data;
using FinAlys.Models;
using Microsoft.EntityFrameworkCore;

namespace FinAlys.Services
{
    public sealed class AIService : IAIService
    {
        private readonly ApplicationDbContext _db;
        private static readonly CultureInfo Tr = new("tr-TR");

        private readonly ICurrentUserService _currentUser;

        public AIService(ApplicationDbContext db, ICurrentUserService currentUser)
        {
            _db = db;
            _currentUser = currentUser;
        }

        public string GetAnomalyReason(decimal amountTL, string category)
        {
            if (amountTL >= 100_000m)
                return $"İstisnai yüksek tutar ({FmtMoney(amountTL)}); kategori: {category}. Veritabanında IsAnomaly ile işaretli.";
            if (amountTL >= 50_000m)
                return $"Yüksek tutar eşiği ({FmtMoney(amountTL)}); {category} — IsAnomaly bayrağı kontrol gerektiriyor.";
            return $"IsAnomaly=true: {category} kaleminde tutar veya örüntü sapması algılandı ({FmtMoney(amountTL)}).";
        }

        public async Task<ProfessionalAIReviewResult> GetProfessionalAIReviewAsync(CancellationToken cancellationToken = default)
        {
            var today = DateTime.Today;
            var start = new DateTime(today.Year, today.Month, 1).AddMonths(-6);
            var end = new DateTime(today.Year, today.Month, 1).AddDays(-1);

            var uid = _currentUser.UserId;
            var expenses = await _db.Expenses.AsNoTracking()
                .Where(x => uid != null && x.UserId == uid && x.Date >= start && x.Date <= end)
                .ToListAsync(cancellationToken);

            var incomes = await _db.Incomes.AsNoTracking()
                .Where(x => uid != null && x.UserId == uid && x.Date >= start && x.Date <= end)
                .ToListAsync(cancellationToken);

            var months = Enumerable.Range(0, 6)
                .Select(i => start.AddMonths(i))
                .Select(d => new DateTime(d.Year, d.Month, 1))
                .ToList();

            decimal SumMonth(IEnumerable<(DateTime dt, decimal amt)> rows, DateTime m) =>
                rows.Where(r => r.dt.Year == m.Year && r.dt.Month == m.Month).Sum(r => r.amt);

            var expRows = expenses.Select(x => (x.Date, x.Amount)).ToList();
            var incRows = incomes.Select(x => (x.Date, x.Amount)).ToList();

            var expByMonth = months.Select(m => SumMonth(expRows, m)).ToList();
            var incByMonth = months.Select(m => SumMonth(incRows, m)).ToList();

            var expTotal = expByMonth.Sum();
            var incTotal = incByMonth.Sum();
            var netTotal = incTotal - expTotal;
            var marginPct = incTotal <= 0 ? (decimal?)null : (netTotal / incTotal * 100m);

            var last3Exp = expByMonth.Skip(3).Sum();
            var first3Exp = expByMonth.Take(3).Sum();
            var expGrowthPct = first3Exp <= 0 ? 0m : (last3Exp - first3Exp) / first3Exp * 100m;

            var last3Inc = incByMonth.Skip(3).Sum();
            var first3Inc = incByMonth.Take(3).Sum();
            var incGrowthPct = first3Inc <= 0 ? 0m : (last3Inc - first3Inc) / first3Inc * 100m;

            var forecastIncome = last3Inc / 3m * (1 + Math.Clamp(incGrowthPct / 100m * 0.35m, -0.12m, 0.18m));
            var forecastExpense = last3Exp / 3m * (1 + Math.Clamp(expGrowthPct / 100m * 0.40m, -0.10m, 0.20m));
            var forecastNet = forecastIncome - forecastExpense;

            var anomalies = expenses.Count(x => x.IsAnomaly);
            var anomalyRate = expenses.Count == 0 ? 0m : (decimal)anomalies / expenses.Count;

            var topCats = expenses
                .GroupBy(x => x.Category)
                .Select(g => new { Cat = g.Key, Sum = g.Sum(x => x.Amount), Cnt = g.Count() })
                .OrderByDescending(x => x.Sum)
                .Take(4)
                .ToList();

            var avgMonthlyExpense = expTotal / 6m;
            var overspendCats = topCats
                .Where(c => c.Sum / 6m > avgMonthlyExpense * 0.22m)
                .ToList();

            var savingsTarget = Math.Round(Math.Min(expTotal * 0.04m, overspendCats.Sum(x => x.Sum) * 0.06m), 0);
            if (savingsTarget < 0) savingsTarget = 0;

            var baseRisk = 22m;
            baseRisk += (decimal)Math.Min(28, Math.Max(0, (double)anomalyRate * 120));
            baseRisk += Math.Min(20, Math.Max(0, expGrowthPct * 0.35m));
            if (marginPct is decimal mp && mp < 10) baseRisk += Math.Min(18, (10 - mp) * 1.6m);
            if (incTotal > 0 && expTotal > incTotal) baseRisk += 18;
            var risk = (int)Math.Clamp(Math.Round(baseRisk, 0), 8, 92);

            var nextMonthLabel = today.AddMonths(1).ToString("MMMM yyyy", Tr);
            var periodLabel = $"{start:MMM yyyy} – {end:MMM yyyy}";

            var forecastText =
                $"Gelecek ay tahmini ({nextMonthLabel}): gelir ≈ ₺{FmtMoney(forecastIncome)}, gider ≈ ₺{FmtMoney(forecastExpense)}, net ≈ ₺{FmtMoney(forecastNet)}. " +
                $"Son 6 ay trendi: gelir %{incGrowthPct:0.#}, gider %{expGrowthPct:0.#} değişim.";

            var savingsText = savingsTarget <= 0
                ? "Tasarruf önerisi: Son 6 ay dağılımı dengeli; hızlı kazanım için satın alma onaylarında (eşik/limit) standardizasyon önerilir."
                : $"Tasarruf önerisi: Aylık bazda ₺{FmtMoney(savingsTarget)} seviyesinde optimizasyon potansiyeli var. " +
                  $"En yüksek payı alan kategoriler: {string.Join(", ", topCats.Select(x => x.Cat))}. " +
                  "Sözleşme yenilemeleri, tedarikçi konsolidasyonu ve abonelik kalemlerinde yeniden pazarlık önerilir.";

            var riskText =
                $"Risk puanı: %{risk}. Anomali oranı %{(anomalyRate * 100m):0.#} (adet: {anomalies}). " +
                (marginPct is decimal m
                    ? $"Net marj ≈ %{m:0.#}; marjı artırmak risk skorunu doğrudan iyileştirir."
                    : "Gelir verisi sınırlı olduğu için marj hesaplaması eksik; risk puanı gider/anomali trendi ile üretildi.");

            var full = string.Join("\n\n", new[]
            {
                $"FİNANSAL ANALİZ ÖZETİ (Son 6 ay verisine dayalı)\nDönem: {periodLabel}",
                forecastText,
                savingsText,
                riskText
            });

            return new ProfessionalAIReviewResult
            {
                PeriodLabel = periodLabel,
                NextMonthForecast = forecastText,
                SavingsSuggestion = savingsText,
                RiskScore0To100 = risk,
                FullText = full
            };
        }

        public string GetPredictiveAnalysis(PredictiveAnalysisInput data)
        {
            return data.Kind switch
            {
                PredictiveInsightKind.Index => BuildIndex(data),
                PredictiveInsightKind.Gelir => BuildGelir(data),
                PredictiveInsightKind.Risk => BuildRisk(data),
                _ => "Özet üretilemedi."
            };
        }

        private static string PeriodWord(string p) => p switch
        {
            "quarterly" => "çeyreklik",
            "yearly" => "yıllık",
            _ => "dönem"
        };

        private static string FmtMoney(decimal n) =>
            Math.Round(n, 0).ToString("N0", Tr).Replace("\u00a0", string.Empty);

        private static string BuildIndex(PredictiveAnalysisInput d)
        {
            var margin = d.NetMarginPercent ?? 0;
            var inc = d.TotalIncome;
            var exp = d.TotalExpense;
            var period = PeriodWord(d.Period);
            var parts = new List<string>();

            if (inc > 0 && exp > inc)
                parts.Add($"Risk: {period} bazında giderler geliri aşıyor (gider ≈ ₺{FmtMoney(exp)}, gelir ≈ ₺{FmtMoney(inc)}). Akış ve maliyetler acilen gözden geçirilmeli.");
            else if (inc > 0 && exp / inc > 0.92m)
                parts.Add($"Dikkat: Giderler gelire çok yaklaşıyor (≈ %{Math.Round(exp / inc * 100, 1)}). Marj baskısı risk oluşturabilir.");
            else if (margin < 5)
                parts.Add($"Brüt marj düşük (≈ %{margin:0.#}). Fiyatlandırma veya gider verimliliği öncelikli analiz edilmeli.");
            else if (margin >= 15)
                parts.Add($"Brüt marj sağlıklı seviyede (≈ %{margin:0.#}). Bu bandı korumak için bütçe disiplinini sürdürün.");

            var budgetPct = d.BudgetUtilizationPercent;
            if (budgetPct is > 105)
                parts.Add($"Bütçe kullanımı %{budgetPct} ile hedefin üzerinde; harcama onay süreçlerini sıkılaştırın.");
            else if (budgetPct is >= 85 and <= 100)
                parts.Add("Bütçe gerçekleşmesi hedefe yakın; kritik kalemleri aylık izlemeye devam edin.");

            if (d.AnomalyCount > 0)
                parts.Add($"{d.AnomalyCount} adet anomali işaretli fiş/gider kaydı var; Fiş Analizi üzerinden doğrulama önerilir.");
            else if (parts.Count == 0)
                parts.Add("Anomali işareti bulunmuyor; özet göstergeler mevcut dönem verileriyle uyumlu görünüyor.");

            if (d.HealthScore is { } h)
                parts.Add($"Genel sağlık skoru ≈ %{h}; trend grafikleri ve likidite paneli ile çapraz kontrol yapın.");

            return string.Join(" ", parts);
        }

        private static string BuildGelir(PredictiveAnalysisInput d)
        {
            var margin = d.NetMarginPercent ?? 0;
            var inc = d.TotalIncome;
            var exp = d.TotalExpense;
            var period = PeriodWord(d.Period);

            if (inc <= 0 && exp > 0)
                return $"{period} özetinde gelir kaydı yok veya sıfır; giderler ₺{FmtMoney(exp)}. Kayıt eksikliği veya dönem seçimini kontrol edin.";

            if (inc > 0 && exp > inc)
                return $"Kritik: Toplam gider (₺{FmtMoney(exp)}) geliri (₺{FmtMoney(inc)}) aşıyor — {period} net sonuç zararda. Gelir artırıcı veya gider kısıcı aksiyon gerekli.";

            var net = inc - exp;
            var sb = new List<string>
            {
                $"{period} gelir ₺{FmtMoney(inc)}, gider ₺{FmtMoney(exp)}, net yaklaşık ₺{FmtMoney(net)}."
            };

            if (margin < 0)
                sb.Add("Marj negatif; kategori bazlı gider dağılımında tasarruf alanları aranmalı.");
            else if (margin < 10)
                sb.Add($"Marj dar (%{margin:0.#}); en yüksek gider kategorilerinde sözleşme ve tedarik gözden geçirilmeli.");
            else if (margin < 25)
                sb.Add($"Marj orta bandta (%{margin:0.#}); operasyonel verimlilik ve fiyat dinamikleri izlenmeli.");
            else
                sb.Add($"Marj güçlü (%{margin:0.#}); büyüme yatırımları için uygun pay ayrılabilir (nakit onayı ile).");

            if (d.AnomalyCount > 0)
                sb.Add($"Raporlarda {d.AnomalyCount} anomali kaydı dikkat çekiyor; ilgili fişlerin KPI’ya etkisini kontrol edin.");

            return string.Join(" ", sb);
        }

        private static string BuildRisk(PredictiveAnalysisInput d)
        {
            var rp = d.RiskPercent0To100 ?? 40;
            var crit = d.CriticalRiskCount;
            var margin = d.NetMarginPercent;
            var parts = new List<string>();

            if (rp >= 75)
                parts.Add($"Risk indeksi yüksek (%{rp}). Stres ve tahsilat senaryoları acil güncellenmeli.");
            else if (rp >= 50)
                parts.Add($"Risk indeksi yükselmiş (%{rp}). Nakit tamponu ve döviz/kredi marjları izlenmeli.");
            else
                parts.Add($"Risk indeksi makul seviyede (%{rp}); yine de erken uyarı eşikleri aktif kalmalı.");

            if (crit > 3)
                parts.Add($"Çok sayıda kritik anomali / yüksek etkili kayıt ({crit}): operasyon ve satın alma incelemesi önerilir.");
            else if (crit > 0)
                parts.Add($"Veritabanında {crit} adet yüksek öncelikli risk satırı listeleniyor; kapatma planı oluşturun.");

            if (margin is decimal mMar && mMar < 8)
                parts.Add($"Düşük marj (%{mMar:0.#}) risk skorunu besliyor; gider optimizasyonu risk azaltır.");
            else if (d.TotalIncome > 0 && d.TotalExpense > d.TotalIncome)
                parts.Add("Giderler toplam geliri aşıyor; likidite ve borç vadeleri üzerinde ekstra stres beklenir.");

            if (parts.Count == 0)
                parts.Add("Risk görünümü dengeli; yine de piyasa koşullarına göre senaryo analizi yapılmalıdır.");

            return string.Join(" ", parts);
        }
    }
}
