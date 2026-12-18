using System.ComponentModel.DataAnnotations;
using FinAlys.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FinAlys.Areas.Identity.Pages.Account
{
    public sealed class RegisterModel : PageModel
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly FinAlys.Data.ApplicationDbContext _db;
        private readonly ILogger<RegisterModel> _logger;
        private readonly IConfiguration _config;
        private readonly IHostEnvironment _env;

        public RegisterModel(UserManager<ApplicationUser> userManager, FinAlys.Data.ApplicationDbContext db, ILogger<RegisterModel> logger,
            IConfiguration config, IHostEnvironment env)
        {
            _config = config;
            _env = env;
            _userManager = userManager;
            _db = db;
            _logger = logger;
        }

        [BindProperty]
        public InputModel Input { get; set; } = new();

        public string? ReturnUrl { get; set; }

        public sealed class InputModel
        {
            [Required(ErrorMessage = "Ad soyad zorunludur.")]
            [MaxLength(160, ErrorMessage = "Ad soyad en fazla 160 karakter olabilir.")]
            [Display(Name = "Ad Soyad")]
            public string FullName { get; set; } = string.Empty;

            [Required(ErrorMessage = "E-posta zorunludur.")]
            [EmailAddress(ErrorMessage = "Geçerli bir e-posta adresi girin.")]
            [Display(Name = "E-posta")]
            public string Email { get; set; } = string.Empty;

            [Required(ErrorMessage = "Şifre zorunludur.")]
            [StringLength(100, ErrorMessage = "Şifre en az {2} karakter olmalıdır.", MinimumLength = 6)]
            [DataType(DataType.Password)]
            [Display(Name = "Şifre")]
            public string Password { get; set; } = string.Empty;

            [Required(ErrorMessage = "Şifre onayı zorunludur.")]
            [DataType(DataType.Password)]
            [Compare("Password", ErrorMessage = "Şifreler eşleşmiyor.")]
            [Display(Name = "Şifre Onayı")]
            public string ConfirmPassword { get; set; } = string.Empty;
        }

        public void OnGet(string? returnUrl = null)
        {
            ReturnUrl = returnUrl ?? Url.Content("~/");
        }

        public async Task<IActionResult> OnPostAsync(string? returnUrl = null)
        {
            returnUrl ??= Url.Content("~/");

            if (!ModelState.IsValid)
                return Page();

            var (firstName, lastName) = ApplicationUser.SplitFullName(Input.FullName);
            var user = new ApplicationUser
            {
                UserName = Input.Email,
                Email = Input.Email,
                FirstName = firstName,
                LastName = lastName,
                RegistrationDate = DateTime.UtcNow
            };
            var result = await _userManager.CreateAsync(user, Input.Password);

            if (result.Succeeded)
            {
                // Yeni hesapta dashboard'ların boş görünmemesi için kullanıcıya özel örnek veri.
                try { if (FinAlys.Data.SeedData.IsEnabled(_config, _env)) await FinAlys.Data.SeedData.InitializeAsync(_db, user.Id); }
                catch (Exception ex) { _logger.LogError(ex, "Yeni kullanıcı için örnek veri oluşturulamadı ({UserId}).", user.Id); }

                return RedirectToPage("./Login");
            }

            foreach (var error in result.Errors)
                ModelState.AddModelError(string.Empty, error.Description);

            return Page();
        }
    }
}
