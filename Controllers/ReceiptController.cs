using FinAlys.Data;
using FinAlys.Models;
using FinAlys.Models.Receipts;
using FinAlys.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Globalization;
using System.Linq.Expressions;

namespace FinAlys.Controllers
{
    [Authorize]
    public sealed class ReceiptController : Controller
    {
        private readonly ApplicationDbContext _db;
        private readonly ILogger<ReceiptController> _logger;
        private readonly ICurrentUserService _currentUser;
        private readonly IPageDataService _pageData;

        public ReceiptController(ApplicationDbContext db, ILogger<ReceiptController> logger, ICurrentUserService currentUser, IPageDataService pageData)
        {
            _db          = db;
            _logger      = logger;
            _currentUser = currentUser;
            _pageData    = pageData;
        }

        private const string ManualReceiptRef = "MANUEL";

        // GET: /Receipt/VeriGiris
        [HttpGet]
        public async Task<IActionResult> VeriGiris(string? mod, CancellationToken cancellationToken)
        {
            SetViewData(string.IsNullOrEmpty(mod) ? PreferenceCookies.ReadEntryMode(Request) : mod);
            await LoadManualDashboardAsync(cancellationToken);
            return View(new ManualExpenseCreateViewModel());
        }

        // POST: /Receipt/VeriGiris
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> VeriGiris(
            ManualExpenseCreateViewModel model,
            CancellationToken cancellationToken)
        {
            SetViewData("gider");
            await LoadManualDashboardAsync(cancellationToken);

            // Türkçe virgüllü decimal ("150,50") düzeltmesi:
            // type="number" gönderirse nokta gelir; text gelirse virgülü noktaya çevir.
            if (ModelState["Amount"]?.Errors.Count > 0 && Request.Form.TryGetValue("Amount", out var rawAmt))
            {
                var normalised = rawAmt.ToString().Replace(',', '.');
                if (decimal.TryParse(normalised, NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed)
                    && parsed >= 0.01m && parsed <= 1_000_000_000m)
                {
                    model.Amount = parsed;
                    ModelState["Amount"]!.Errors.Clear();
                    ModelState["Amount"]!.RawValue   = normalised;
                    ModelState["Amount"]!.AttemptedValue = normalised;
                    ModelState.Remove("Amount");
                    ModelState.SetModelValue("Amount",
                        new Microsoft.AspNetCore.Mvc.ModelBinding.ValueProviderResult(normalised));
                }
            }

            if (!ModelState.IsValid)
                return View(model);

            var userId = _currentUser.UserId;
            if (string.IsNullOrEmpty(userId))
                return Challenge();

            var pm = model.PaymentMethod switch
            {
                PaymentMethod.Cash         => "Nakit",
                PaymentMethod.CreditCard   => "Kredi Kartı",
                PaymentMethod.BankTransfer => "Havale",
                _                          => "—"
            };

            // Description: kullanıcının ek notu + ödeme yöntemi bilgisi.
            // VendorName zaten ayrı sütunda saklı; Description'a yazmaya gerek yok.
            var description = string.IsNullOrWhiteSpace(model.Description)
                ? pm                                                  // sadece ödeme yöntemi
                : $"{model.Description.Trim()} ({pm})";               // not + ödeme yöntemi

            var category = model.Category.Trim();
            var isAnomaly = await IsAnomalousAsync(userId, category, model.Amount, cancellationToken);

            var exp = new Expense
            {
                VendorName     = model.VendorName.Trim(),
                Amount         = model.Amount,
                Category       = category,
                Date           = model.Date,
                Description    = description,
                ApprovalStatus = isAnomaly ? "İnceleme" : "Bekliyor",
                IsAnomaly      = isAnomaly,
                VatAmount      = model.CalculateVatAmount(),
                ReceiptRef     = ManualReceiptRef,
                UserId         = userId,
            };

            try
            {
                _db.Expenses.Add(exp);
                await _db.SaveChangesAsync(cancellationToken);
                await BudgetActuals.RecalculateAsync(_db, userId, exp.Date, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Manuel harcama kaydedilemedi (kullanıcı {UserId}).", userId);
                ModelState.AddModelError(string.Empty,
                    "Harcama kaydedilemedi. Lütfen tekrar deneyin; sorun sürerse yöneticinize başvurun.");
                return View(model);
            }

            TempData["OkMessage"] = $"Harcama kaydedildi — {exp.VendorName} · ₺{exp.Amount:N2} · {exp.Date:dd.MM.yyyy}"
                + (isAnomaly ? " · Olağandışı tutar nedeniyle inceleme için işaretlendi." : string.Empty);

            return RedirectToAction(nameof(VeriGiris));
        }

        /// <summary>
        /// Kural tabanlı anomali: tutar 50.000 ₺ ve üstü ya da aynı kategorideki kullanıcı ortalamasının 3 katından fazla
        /// (en az 3 önceki kayıt varsa).
        /// </summary>
        private async Task<bool> IsAnomalousAsync(string userId, string category, decimal amount, CancellationToken ct)
        {
            if (amount >= 50_000m) return true;

            var stats = await _db.Expenses.AsNoTracking()
                .Where(e => e.UserId == userId && e.Category == category)
                .GroupBy(e => 1)
                .Select(g => new { Count = g.Count(), Avg = g.Average(e => e.Amount) })
                .FirstOrDefaultAsync(ct);
            return stats is { Count: >= 3 } && amount > stats.Avg * 3m;
        }

        // POST: /Receipt/AnomaliCoz — anomali kaydını kalıcı olarak onayla / yoksay.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AnomaliCoz(int id, string? action, CancellationToken cancellationToken)
        {
            var userId = _currentUser.UserId;
            if (string.IsNullOrEmpty(userId))
                return Unauthorized();
            if (action is not ("confirm" or "dismiss"))
                return BadRequest(new { error = "Geçersiz işlem." });

            var expense = await _db.Expenses.FirstOrDefaultAsync(e => e.Id == id && e.UserId == userId, cancellationToken);
            if (expense is null)
                return NotFound(new { error = "Kayıt bulunamadı." });

            expense.IsAnomaly = false;
            expense.ApprovalStatus = action == "confirm" ? "Onaylandı" : "İnceleme";
            try
            {
                await _db.SaveChangesAsync(cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Anomali kaydı güncellenemedi (kullanıcı {UserId}).", userId);
                return StatusCode(500, new { error = "Kayıt güncellenemedi." });
            }
            return Ok(new { id, status = expense.ApprovalStatus });
        }

        // POST: /Receipt/GelirEkle
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> GelirEkle(IncomeCreateViewModel model, CancellationToken cancellationToken)
        {
            var userId = _currentUser.UserId;
            if (string.IsNullOrEmpty(userId))
                return Challenge();

            var error = ValidateIncome(model);
            if (error is not null)
            {
                TempData["ErrMessage"] = error;
                return RedirectToAction(nameof(VeriGiris), new { mod = "gelir" });
            }

            _db.Incomes.Add(new Income
            {
                SourceName = model.SourceName.Trim(),
                Amount     = model.Amount,
                Date       = model.Date,
                Category   = model.Category.Trim(),
                VatAmount  = model.CalculateVatAmount(),
                UserId     = userId,
            });

            if (!await TrySaveAsync(userId, "Gelir", cancellationToken))
                return RedirectToAction(nameof(VeriGiris), new { mod = "gelir" });

            TempData["OkMessage"] = $"Gelir kaydedildi — {model.SourceName.Trim()} · ₺{model.Amount:N2} · {model.Date:dd.MM.yyyy}";
            return RedirectToAction(nameof(VeriGiris), new { mod = "gelir" });
        }

        // POST: /Receipt/ButceHedefiEkle
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ButceHedefiEkle(BudgetGoalCreateViewModel model, CancellationToken cancellationToken)
        {
            var userId = _currentUser.UserId;
            if (string.IsNullOrEmpty(userId))
                return Challenge();

            var error = ValidateBudget(model);
            if (error is not null)
            {
                TempData["ErrMessage"] = error;
                return RedirectToAction(nameof(VeriGiris), new { mod = "butce" });
            }

            var start = model.PeriodStart.Date;
            var endExclusive = model.PeriodEnd.Date.AddDays(1);

            // Gerçekleşen tutar: dönem içindeki kullanıcıya ait giderlerin toplamı.
            var actual = await _db.Expenses.AsNoTracking()
                .Where(e => e.UserId == userId && e.Date >= start && e.Date < endExclusive)
                .SumAsync(e => (decimal?)e.Amount, cancellationToken) ?? 0m;

            _db.Budgets.Add(new Budget
            {
                Name         = model.Name.Trim(),
                TargetAmount = model.TargetAmount,
                ActualAmount = actual,
                PeriodStart  = start,
                PeriodEnd    = model.PeriodEnd.Date,
                Notes        = string.IsNullOrWhiteSpace(model.Notes) ? null : model.Notes.Trim(),
                UserId       = userId,
            });

            if (!await TrySaveAsync(userId, "Bütçe hedefi", cancellationToken))
                return RedirectToAction(nameof(VeriGiris), new { mod = "butce" });

            TempData["OkMessage"] = $"Bütçe hedefi kaydedildi — {model.Name.Trim()} · ₺{model.TargetAmount:N2}";
            return RedirectToAction(nameof(VeriGiris), new { mod = "butce" });
        }

        // POST: /Receipt/ButceHedefiSil
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ButceHedefiSil(int id, CancellationToken cancellationToken)
        {
            var userId = _currentUser.UserId;
            if (string.IsNullOrEmpty(userId))
                return Challenge();

            var budget = await _db.Budgets.FirstOrDefaultAsync(b => b.Id == id && b.UserId == userId, cancellationToken);
            if (budget is null)
            {
                TempData["ErrMessage"] = "Bütçe hedefi bulunamadı.";
                return RedirectToAction(nameof(VeriGiris), new { mod = "butce" });
            }

            _db.Budgets.Remove(budget);
            if (!await TrySaveAsync(userId, "Bütçe hedefi silme işlemi", cancellationToken))
                return RedirectToAction(nameof(VeriGiris), new { mod = "butce" });

            TempData["OkMessage"] = $"Bütçe hedefi silindi — {budget.Name}";
            return RedirectToAction(nameof(VeriGiris), new { mod = "butce" });
        }

        private static string? ValidateIncome(IncomeCreateViewModel m)
        {
            if (string.IsNullOrWhiteSpace(m.SourceName)) return "Gelir kaynağı boş olamaz.";
            if (m.Amount < 0.01m || m.Amount > 1_000_000_000m) return "Geçerli bir gelir tutarı girin.";
            if (decimal.Round(m.Amount, 2) != m.Amount) return "Tutar en fazla 2 ondalık basamak içerebilir.";
            if (m.Date.Year < 2000 || m.Date.Date > DateTime.Today) return "Tarih 01.01.2000 ile bugün arasında olmalıdır.";
            if (!IncomeCreateViewModel.CategoryOptions.Contains(m.Category?.Trim(), StringComparer.Ordinal)) return "Geçerli bir kategori seçin.";
            if (!ManualExpenseCreateViewModel.VatRateOptions.Contains(m.VatRate)) return "Geçerli bir KDV oranı seçin (0, 1, 10 veya 20).";
            return null;
        }

        private static string? ValidateBudget(BudgetGoalCreateViewModel m)
        {
            if (string.IsNullOrWhiteSpace(m.Name)) return "Hedef adı boş olamaz.";
            if (m.TargetAmount < 0.01m || m.TargetAmount > 1_000_000_000m) return "Geçerli bir hedef tutarı girin.";
            if (decimal.Round(m.TargetAmount, 2) != m.TargetAmount) return "Tutar en fazla 2 ondalık basamak içerebilir.";
            if (m.PeriodStart.Year < 2000 || m.PeriodEnd.Year > 2100) return "Dönem tarihleri geçerli aralıkta olmalıdır.";
            if (m.PeriodEnd.Date < m.PeriodStart.Date) return "Bitiş tarihi başlangıç tarihinden önce olamaz.";
            return null;
        }

        private async Task<bool> TrySaveAsync(string userId, string what, CancellationToken cancellationToken)
        {
            try
            {
                await _db.SaveChangesAsync(cancellationToken);
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "{What} kaydedilemedi (kullanıcı {UserId}).", what, userId);
                TempData["ErrMessage"] = $"{what} kaydedilemedi. Lütfen tekrar deneyin; sorun sürerse yöneticinize başvurun.";
                return false;
            }
        }

        // DELETE: /api/receipt/expense/{id}
        [HttpDelete("api/receipt/expense/{id:int}")]
        public async Task<IActionResult> DeleteExpense(int id, CancellationToken cancellationToken)
        {
            // CSRF: özel başlık cross-site isteklerde CORS preflight gerektirir (CORS tanımlı değil → engellenir).
            if (!string.Equals(Request.Headers.XRequestedWith, "XMLHttpRequest", StringComparison.OrdinalIgnoreCase))
                return BadRequest(new { error = "Geçersiz istek." });

            var userId = _currentUser.UserId;
            if (string.IsNullOrEmpty(userId))
                return Unauthorized();

            var expense = await _db.Expenses
                .FirstOrDefaultAsync(e => e.Id == id && e.UserId == userId, cancellationToken);

            if (expense is null)
                return NotFound(new { error = "Kayıt bulunamadı." });

            _db.Expenses.Remove(expense);
            await _db.SaveChangesAsync(cancellationToken);
            await BudgetActuals.RecalculateAsync(_db, userId, expense.Date, cancellationToken);
            return Ok(new { deleted = id });
        }

        // POST: /Receipt/GiderSil
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> GiderSil(int id, CancellationToken cancellationToken)
        {
            var userId = _currentUser.UserId;
            if (string.IsNullOrEmpty(userId))
                return Challenge();

            var expense = await _db.Expenses.FirstOrDefaultAsync(e => e.Id == id && e.UserId == userId, cancellationToken);
            if (expense is null)
            {
                TempData["ErrMessage"] = "Kayıt bulunamadı.";
                return RedirectToAction(nameof(VeriGiris), new { mod = "gider" });
            }

            _db.Expenses.Remove(expense);
            await _db.SaveChangesAsync(cancellationToken);
            await BudgetActuals.RecalculateAsync(_db, userId, expense.Date, cancellationToken);
            TempData["OkMessage"] = "Gider kaydı silindi.";
            return RedirectToAction(nameof(VeriGiris), new { mod = "gider" });
        }

        // POST: /Receipt/GelirSil
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> GelirSil(int id, CancellationToken cancellationToken)
        {
            var userId = _currentUser.UserId;
            if (string.IsNullOrEmpty(userId))
                return Challenge();

            var income = await _db.Incomes.FirstOrDefaultAsync(i => i.Id == id && i.UserId == userId, cancellationToken);
            if (income is null)
            {
                TempData["ErrMessage"] = "Kayıt bulunamadı.";
                return RedirectToAction(nameof(VeriGiris), new { mod = "gelir" });
            }

            _db.Incomes.Remove(income);
            await _db.SaveChangesAsync(cancellationToken);
            TempData["OkMessage"] = "Gelir kaydı silindi.";
            return RedirectToAction(nameof(VeriGiris), new { mod = "gelir" });
        }

        // GET: /Receipt/ExportCsv?tur=gider|gelir
        [HttpGet]
        public async Task<IActionResult> ExportCsv(string? tur, CancellationToken cancellationToken)
        {
            var userId = _currentUser.UserId;
            if (string.IsNullOrEmpty(userId))
                return Challenge();

            var inv = CultureInfo.InvariantCulture;
            var sb = new System.Text.StringBuilder();
            string fileName;

            if (string.Equals(tur, "gelir", StringComparison.OrdinalIgnoreCase))
            {
                fileName = $"finalys-gelirler-{DateTime.Today:yyyyMMdd}.csv";
                sb.AppendLine("Tarih;Kaynak;Kategori;Tutar;KDV");
                var rows = await _db.Incomes.AsNoTracking()
                    .Where(i => i.UserId == userId)
                    .OrderByDescending(i => i.Date).ThenByDescending(i => i.Id)
                    .ToListAsync(cancellationToken);
                foreach (var r in rows)
                    sb.AppendLine(string.Join(';', r.Date.ToString("yyyy-MM-dd"), CsvCell(r.SourceName), CsvCell(r.Category),
                        r.Amount.ToString("0.00", inv), r.VatAmount.ToString("0.00", inv)));
            }
            else
            {
                fileName = $"finalys-giderler-{DateTime.Today:yyyyMMdd}.csv";
                sb.AppendLine("Tarih;Harcama;Kategori;Tutar;KDV;Açıklama;Onay Durumu;Anomali");
                var rows = await _db.Expenses.AsNoTracking()
                    .Where(e => e.UserId == userId)
                    .OrderByDescending(e => e.Date).ThenByDescending(e => e.Id)
                    .ToListAsync(cancellationToken);
                foreach (var r in rows)
                    sb.AppendLine(string.Join(';', r.Date.ToString("yyyy-MM-dd"), CsvCell(r.VendorName), CsvCell(r.Category),
                        r.Amount.ToString("0.00", inv), r.VatAmount.ToString("0.00", inv), CsvCell(r.Description),
                        CsvCell(r.ApprovalStatus), r.IsAnomaly ? "Evet" : "Hayır"));
            }

            var preamble = new System.Text.UTF8Encoding(true).GetPreamble();
            var body = new System.Text.UTF8Encoding(false).GetBytes(sb.ToString());
            return File(preamble.Concat(body).ToArray(), "text/csv; charset=utf-8", fileName);
        }

        /// <summary>CSV hücresini kaçışlar; formül enjeksiyonunu (=, +, -, @) engeller.</summary>
        private static string CsvCell(string? value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            var v = value.Replace("\r", " ").Replace("\n", " ");
            if (v[0] is '=' or '+' or '-' or '@' or '\t') v = "'" + v;
            return "\"" + v.Replace("\"", "\"\"") + "\"";
        }

        private void SetViewData(string? mod)
        {
            ViewData["Title"]          = "Fiş & Veri Girişi";
            ViewData["PageHeading"]    = "Fiş & Veri Girişi";
            ViewData["PageSubheading"] = null;
            ViewData["HideToolbar"]    = true;
            ViewData["ActiveMode"]     = mod is "gelir" or "fis" or "butce" ? mod : "gider";
        }

        private static readonly Expression<Func<Expense, bool>> ManualExpenseFilter = x =>
            x.ReceiptRef == ManualReceiptRef
            || (x.ReceiptRef != null && x.ReceiptRef.StartsWith("MN-"))
            || (x.ReceiptRef == null && x.ApprovalStatus == "Bekliyor");

        private async Task LoadManualDashboardAsync(CancellationToken cancellationToken)
        {
            var today = DateTime.Today;
            var monthStart = new DateTime(today.Year, today.Month, 1);
            var monthEnd = monthStart.AddMonths(1);

            ViewBag.PageDataJsonFis = await _pageData.GetFisAnaliziJsonAsync(cancellationToken);

            var userId = _currentUser.UserId;
            ViewBag.RecentIncomes = await _db.Incomes.AsNoTracking()
                .Where(i => userId != null && i.UserId == userId)
                .OrderByDescending(i => i.Date).ThenByDescending(i => i.Id)
                .Take(10)
                .Select(i => new IncomeRecentItem { Id = i.Id, Date = i.Date, SourceName = i.SourceName, Category = i.Category, Amount = i.Amount })
                .ToListAsync(cancellationToken);

            var manual = _db.Expenses.AsNoTracking()
                .Where(x => userId != null && x.UserId == userId)
                .Where(ManualExpenseFilter);

            ViewBag.SavedBudgets = await _db.Budgets.AsNoTracking()
                .Where(b => userId != null && b.UserId == userId)
                .OrderByDescending(b => b.PeriodEnd).ThenByDescending(b => b.Id)
                .Take(50)
                .Select(b => new BudgetGoalListItem
                {
                    Id = b.Id,
                    Name = b.Name,
                    PeriodStart = b.PeriodStart,
                    PeriodEnd = b.PeriodEnd,
                    TargetAmount = b.TargetAmount,
                    ActualAmount = b.ActualAmount
                })
                .ToListAsync(cancellationToken);

            ViewBag.RecentManual = await manual
                .OrderByDescending(x => x.Id)
                .Take(5)
                .Select(x => new ManualExpenseRecentItem
                {
                    Id = x.Id,
                    Date = x.Date,
                    VendorName = x.VendorName,
                    Category = x.Category,
                    Amount = x.Amount
                })
                .ToListAsync(cancellationToken);

            ViewBag.TodayTotal = await manual
                .Where(x => x.Date >= today && x.Date < today.AddDays(1))
                .SumAsync(x => (decimal?)x.Amount, cancellationToken) ?? 0m;

            ViewBag.MonthCount = await manual
                .Where(x => x.Date >= monthStart && x.Date < monthEnd)
                .CountAsync(cancellationToken);
        }
    }
}
