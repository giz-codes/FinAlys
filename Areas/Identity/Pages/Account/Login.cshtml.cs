using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using FinAlys.Models;

namespace FinAlys.Areas.Identity.Pages.Account
{
    public sealed class LoginModel : PageModel
    {
        private readonly SignInManager<ApplicationUser> _signInManager;

        private readonly FinAlys.Data.ApplicationDbContext _db;
        private readonly ILogger<LoginModel> _logger;
        private readonly IConfiguration _config;
        private readonly IHostEnvironment _env;

        public LoginModel(SignInManager<ApplicationUser> signInManager, FinAlys.Data.ApplicationDbContext db, ILogger<LoginModel> logger,
            IConfiguration config, IHostEnvironment env)
        {
            _config = config;
            _env = env;
            _signInManager = signInManager;
            _db = db;
            _logger = logger;
        }

        [BindProperty]
        public InputModel Input { get; set; } = new();

        public string? ReturnUrl { get; set; }

        [TempData]
        public string? ErrorMessage { get; set; }

        public sealed class InputModel
        {
            [Required(ErrorMessage = "E-posta zorunludur.")]
            [EmailAddress(ErrorMessage = "Geçerli bir e-posta adresi girin.")]
            [Display(Name = "E-posta")]
            public string Email { get; set; } = string.Empty;

            [Required(ErrorMessage = "Şifre zorunludur.")]
            [DataType(DataType.Password)]
            [Display(Name = "Şifre")]
            public string Password { get; set; } = string.Empty;

            [Display(Name = "Beni hatırla")]
            public bool RememberMe { get; set; }
        }

        public async Task OnGetAsync(string? returnUrl = null)
        {
            // Zaten oturum açıksa doğrudan Genel Bakış'a yönlendir
            if (User.Identity?.IsAuthenticated == true)
            {
                Response.Redirect(Url.IsLocalUrl(returnUrl) ? returnUrl! : Url.Action("Index", "Home") ?? "/");
                return;
            }

            if (!string.IsNullOrEmpty(ErrorMessage))
                ModelState.AddModelError(string.Empty, ErrorMessage);

            await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
            ReturnUrl = returnUrl;
        }

        public async Task<IActionResult> OnPostAsync(string? returnUrl = null)
        {
            // ★ Zaten kimliği doğrulanmış bir kullanıcı POST gönderirse → yönlendir, işleme
            if (User.Identity?.IsAuthenticated == true)
                return RedirectToAction("Index", "Home");

            if (!ModelState.IsValid)
                return Page();

            var result = await _signInManager.PasswordSignInAsync(
                Input.Email,
                Input.Password,
                Input.RememberMe,
                lockoutOnFailure: true); // ★ Brute-force koruması: 5 başarısız denemede kilitle

            // ★ Sadece Succeeded ise yönlendir; diğer tüm durumlar hata sayfasında kalır
            if (result.Succeeded)
            {
                // İlk giriş kontrolü: finansal verisi olmayan (ör. eski) hesaplara örnek veri eklenir.
                try
                {
                    if (FinAlys.Data.SeedData.IsEnabled(_config, _env))
                    {
                    var signedIn = await _signInManager.UserManager.FindByNameAsync(Input.Email);
                    if (signedIn is not null)
                        await FinAlys.Data.SeedData.InitializeAsync(_db, signedIn.Id);
                    }
                }
                catch (Exception ex) { _logger.LogError(ex, "Giriş sonrası örnek veri kontrolü başarısız."); }

                return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl!) : RedirectToAction("Index", "Home");
            }

            if (result.IsLockedOut)
            {
                ModelState.AddModelError(string.Empty,
                    "Çok fazla başarısız deneme yapıldı. Hesabınız 5 dakika kilitlendi.");
                return Page();
            }

            if (result.RequiresTwoFactor)
            {
                ModelState.AddModelError(string.Empty,
                    "İki faktörlü doğrulama gereklidir.");
                return Page();
            }

            // Succeeded, IsLockedOut, RequiresTwoFactor dışındaki her durum = hatalı kimlik bilgisi
            ModelState.AddModelError(string.Empty, "E-posta veya şifre hatalı.");
            return Page();
        }
    }
}
