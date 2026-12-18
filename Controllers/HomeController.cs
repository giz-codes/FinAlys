using FinAlys.Models;
using FinAlys.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Diagnostics;

namespace FinAlys.Controllers
{
    [Authorize]
    public class HomeController : Controller
    {
        private readonly ILogger<HomeController> _logger;
        private readonly IPageDataService _pageData;

        public HomeController(ILogger<HomeController> logger, IPageDataService pageData)
        {
            _logger = logger;
            _pageData = pageData;
        }

        public async Task<IActionResult> Index()
        {
            ViewBag.IncomeSummary = await _pageData.GetIncomeSummaryAsync(HttpContext.RequestAborted);
            ViewBag.PageDataJson = await _pageData.GetIndexJsonAsync(HttpContext.RequestAborted);
            return View();
        }

        /// <summary>Nakit &amp; Gelir-Gider: gelir tablosu, nakit akışı ve KDV/vergi özeti tek ekranda.</summary>
        public async Task<IActionResult> NakitGelirGider()
        {
            var ct = HttpContext.RequestAborted;
            ViewBag.MonthlyExpenses = await _pageData.GetMonthlyExpensesAsync(null, ct);
            ViewBag.VatStatus = await _pageData.GetVatStatusAsync(ct);
            ViewBag.PageDataJsonGelir = await _pageData.GetGelirTablosuJsonAsync(ct);
            ViewBag.PageDataJsonNakit = await _pageData.GetNakitAkisiJsonAsync(ct);
            ViewBag.PageDataJsonVergi = await _pageData.GetVergiUyumlulukJsonAsync(ct);
            return View();
        }

        /// <summary>Bütçe &amp; Risk: bütçe hedefleri, varyans ve anomali/risk analizi tek ekranda.</summary>
        public async Task<IActionResult> ButceRisk()
        {
            var ct = HttpContext.RequestAborted;
            ViewBag.RiskScore = await _pageData.GetRiskScoreAsync(ct);
            ViewBag.PageDataJsonButce = await _pageData.GetButceVaryansJsonAsync(ct);
            ViewBag.PageDataJsonRisk = await _pageData.GetRiskAnaliziJsonAsync(ct);
            return View();
        }

        // ---- Eski sekme URL'leri: yer imleri kırılmasın diye yeni birleşik ekranlara yönlendirilir. ----

        public IActionResult GelirTablosu() => RedirectToActionPermanent(nameof(NakitGelirGider), new { sekme = "gelir" });

        public IActionResult NakitAkisi() => RedirectToActionPermanent(nameof(NakitGelirGider), new { sekme = "nakit" });

        public IActionResult VergiUyumluluk() => RedirectToActionPermanent(nameof(NakitGelirGider), new { sekme = "vergi" });

        public IActionResult ButceVaryans() => RedirectToActionPermanent(nameof(ButceRisk), new { sekme = "butce" });

        public IActionResult RiskAnalizi() => RedirectToActionPermanent(nameof(ButceRisk), new { sekme = "risk" });

        public IActionResult FisAnalizi() => RedirectToActionPermanent("VeriGiris", "Receipt", new { mod = "fis" });

        [AllowAnonymous]
        public IActionResult Privacy()
        {
            return View();
        }

        [AllowAnonymous]
        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}
