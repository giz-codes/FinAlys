using System.Security.Claims;
using FinAlys.Data;
using FinAlys.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace FinAlys.Controllers
{
    /// <summary>Kullanıcı arayüz tercihleri (yalnızca tarayıcıda çerez olarak tutulur; finansal veri içermez).</summary>
    public static class PreferenceCookies
    {
        public const string EntryModeCookie = "finalys_pref_entry_mode";
        public static readonly string[] EntryModes = { "gider", "gelir", "fis", "butce" };

        public static string ReadEntryMode(HttpRequest request) =>
            request.Cookies.TryGetValue(EntryModeCookie, out var v) && EntryModes.Contains(v) ? v! : "gider";
    }

    [Authorize]
    public sealed class AccountController : Controller
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly SignInManager<ApplicationUser> _signInManager;

        private readonly ApplicationDbContext _db;

        public AccountController(UserManager<ApplicationUser> userManager, SignInManager<ApplicationUser> signInManager, ApplicationDbContext db)
        {
            _db = db;
            _userManager = userManager;
            _signInManager = signInManager;
        }

        public async Task<IActionResult> Profilim(CancellationToken cancellationToken)
        {
            var isAuth = User.Identity?.IsAuthenticated == true;
            var principal = User;

            ApplicationUser? user = await _userManager.GetUserAsync(principal);
            IReadOnlyList<string> roles = user is null
                ? Array.Empty<string>()
                : (await _userManager.GetRolesAsync(user)).ToList();

            var userName = isAuth ? principal?.Identity?.Name : null;
            var email = user?.Email ?? (isAuth ? principal?.FindFirstValue(ClaimTypes.Email) : null);
            var phone = user?.PhoneNumber;
            var fullName = user?.FullName;
            if (string.IsNullOrWhiteSpace(fullName))
                fullName = null;

            var role = NormalizeRoleLabel(
                roles.FirstOrDefault()
                ?? (isAuth ? principal?.FindFirstValue(ClaimTypes.Role) : null));

            var registeredAt = isAuth ? user?.RegistrationDate.ToLocalTime().ToString("dd.MM.yyyy") : null;

            var vm = new ProfileViewModel
            {
                IsAuthenticated = isAuth,
                UserName = userName,
                FirstName = user?.FirstName,
                LastName = user?.LastName,
                FullName = fullName,
                Email = email,
                PhoneNumber = phone,
                Role = string.IsNullOrWhiteSpace(role) ? "Personel" : role,
                RegisteredAtLabel = string.IsNullOrWhiteSpace(registeredAt) ? "—" : registeredAt
            };

            if (user is not null)
            {
                var uid = user.Id;
                ViewData["ExpenseCount"] = await _db.Expenses.AsNoTracking().CountAsync(e => e.UserId == uid, cancellationToken);
                ViewData["IncomeCount"] = await _db.Incomes.AsNoTracking().CountAsync(i => i.UserId == uid, cancellationToken);
                var today = DateTime.Today;
                ViewData["ActiveBudgetCount"] = await _db.Budgets.AsNoTracking()
                    .CountAsync(b => b.UserId == uid && b.PeriodStart <= today && b.PeriodEnd >= today, cancellationToken);
                ViewData["BudgetCount"] = await _db.Budgets.AsNoTracking().CountAsync(b => b.UserId == uid, cancellationToken);
            }
            ViewData["PreferredEntryMode"] = PreferenceCookies.ReadEntryMode(Request);
            ViewData["Title"] = "Profilim";
            ViewData["PageHeading"] = "Profilim";
            ViewData["PageSubheading"] = "Hesap bilgileriniz, rolünüz ve güvenlik ayarları.";
            ViewData["HideToolbar"] = true;
            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ChangePassword(ChangePasswordViewModel model)
        {
            if (!string.Equals(model.NewPassword, model.ConfirmPassword, StringComparison.Ordinal))
            {
                SetPasswordError("Yeni şifreler eşleşmiyor.");
                return RedirectToAction(nameof(Profilim));
            }

            if (!ModelState.IsValid)
            {
                var first = ModelState.Values
                    .SelectMany(v => v.Errors)
                    .Select(e => e.ErrorMessage)
                    .FirstOrDefault(m => !string.IsNullOrWhiteSpace(m));
                SetPasswordError(first ?? "Lütfen şifre alanlarını kontrol edin.");
                return RedirectToAction(nameof(Profilim));
            }

            var user = await _userManager.GetUserAsync(User);
            if (user is null)
            {
                SetPasswordError("Oturum bulunamadı. Lütfen tekrar giriş yapın.");
                return RedirectToAction(nameof(Profilim));
            }

            var result = await _userManager.ChangePasswordAsync(user, model.CurrentPassword, model.NewPassword);
            if (!result.Succeeded)
            {
                SetPasswordError(string.Join(" ", result.Errors.Select(TranslateIdentityError)));
                return RedirectToAction(nameof(Profilim));
            }

            await _signInManager.RefreshSignInAsync(user);
            TempData["OkMessage"] = "Şifreniz başarıyla değiştirildi";
            return RedirectToAction(nameof(Profilim));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateProfile(UpdateProfileViewModel model)
        {
            if (!ModelState.IsValid)
            {
                var first = ModelState.Values
                    .SelectMany(v => v.Errors)
                    .Select(e => e.ErrorMessage)
                    .FirstOrDefault(m => !string.IsNullOrWhiteSpace(m));
                TempData["ProfileError"] = first ?? "Lütfen bilgilerinizi kontrol edin.";
                TempData["OpenProfileModal"] = "1";
                return RedirectToAction(nameof(Profilim));
            }

            var user = await _userManager.GetUserAsync(User);
            if (user is null) return RedirectToAction(nameof(Profilim));

            user.SetFullName(model.FullName);
            user.PhoneNumber = string.IsNullOrWhiteSpace(model.PhoneNumber) ? null : model.PhoneNumber.Trim();

            var result = await _userManager.UpdateAsync(user);
            if (!result.Succeeded)
            {
                TempData["ProfileError"] = "Bilgiler kaydedilemedi. Lütfen tekrar deneyin.";
                TempData["OpenProfileModal"] = "1";
                return RedirectToAction(nameof(Profilim));
            }

            await _signInManager.RefreshSignInAsync(user);
            TempData["OkMessage"] = "Profil bilgileriniz güncellendi.";
            return RedirectToAction(nameof(Profilim));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult SavePreferences(string? entryMode)
        {
            if (!PreferenceCookies.EntryModes.Contains(entryMode ?? string.Empty))
            {
                TempData["ProfileError"] = "Geçersiz tercih değeri.";
                return RedirectToAction(nameof(Profilim));
            }

            Response.Cookies.Append(PreferenceCookies.EntryModeCookie, entryMode!, new CookieOptions
            {
                HttpOnly = true,
                Secure = Request.IsHttps,
                SameSite = SameSiteMode.Lax,
                IsEssential = true,
                Expires = DateTimeOffset.UtcNow.AddYears(1)
            });
            TempData["OkMessage"] = "Tercihleriniz kaydedildi.";
            return RedirectToAction(nameof(Profilim));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await _signInManager.SignOutAsync();
            return RedirectToAction("Index", "Home");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteAccount(string? password, CancellationToken cancellationToken)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user is null) return RedirectToAction("Index", "Home");

            if (string.IsNullOrEmpty(password) || !await _userManager.CheckPasswordAsync(user, password))
            {
                TempData["DeleteError"] = "Parola doğrulanamadı. Hesap silinmedi.";
                TempData["OpenDeleteModal"] = "1";
                return RedirectToAction(nameof(Profilim));
            }

            var result = await _userManager.DeleteAsync(user);
            if (!result.Succeeded)
            {
                TempData["DeleteError"] = "Hesap silinemedi. Lütfen daha sonra tekrar deneyin.";
                TempData["OpenDeleteModal"] = "1";
                return RedirectToAction(nameof(Profilim));
            }

            await _signInManager.SignOutAsync();
            return RedirectToAction("Index", "Home");
        }

        private static string NormalizeRoleLabel(string? role)
        {
            if (string.Equals(role, "Admin", StringComparison.OrdinalIgnoreCase)
                || string.Equals(role, "Yönetici", StringComparison.OrdinalIgnoreCase)
                || string.Equals(role, "Administrator", StringComparison.OrdinalIgnoreCase))
                return "Yönetici";
            return string.IsNullOrWhiteSpace(role) ? "Personel" : role;
        }

        private void SetPasswordError(string message)
        {
            TempData["PasswordError"] = message;
            TempData["OpenPasswordModal"] = "1";
        }

        private static string TranslateIdentityError(IdentityError error)
        {
            return error.Code switch
            {
                "PasswordMismatch" => "Mevcut şifreniz yanlış.",
                "PasswordTooShort" => "Yeni şifre yeterince uzun değil.",
                "PasswordRequiresDigit" => "Yeni şifre en az bir rakam içermelidir.",
                "PasswordRequiresLower" => "Yeni şifre en az bir küçük harf içermelidir.",
                "PasswordRequiresUpper" => "Yeni şifre en az bir büyük harf içermelidir.",
                "PasswordRequiresNonAlphanumeric" => "Yeni şifre en az bir özel karakter içermelidir.",
                "PasswordRequiresUniqueChars" => "Yeni şifre daha fazla farklı karakter içermelidir.",
                _ => string.IsNullOrWhiteSpace(error.Description)
                    ? "Şifre değiştirilemedi. Lütfen bilgilerinizi kontrol edin."
                    : error.Description
            };
        }
    }
}


