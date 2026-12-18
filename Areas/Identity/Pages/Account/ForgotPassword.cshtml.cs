using System.ComponentModel.DataAnnotations;
using System.Text;
using FinAlys.Models;
using FinAlys.Services.Email;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;

namespace FinAlys.Areas.Identity.Pages.Account
{
    public sealed class ForgotPasswordModel : PageModel
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IEmailSender _emailSender;
        private readonly ILogger<ForgotPasswordModel> _logger;
        private readonly IConfiguration _config;
        private readonly IHostEnvironment _env;

        public ForgotPasswordModel(
            UserManager<ApplicationUser> userManager,
            IEmailSender emailSender,
            ILogger<ForgotPasswordModel> logger,
            IConfiguration config,
            IHostEnvironment env)
        {
            _config      = config;
            _env         = env;
            _userManager = userManager;
            _emailSender = emailSender;
            _logger      = logger;
        }

        [BindProperty]
        public InputModel Input { get; set; } = new();

        public sealed class InputModel
        {
            [Required(ErrorMessage = "E-posta zorunludur.")]
            [EmailAddress(ErrorMessage = "Geçerli bir e-posta adresi girin.")]
            [Display(Name = "E-posta")]
            public string Email { get; set; } = string.Empty;
        }

        /// <summary>Yalnızca e-posta başarıyla gönderildiğinde (veya güvenlik gereği kullanıcı bulunamadığında) dolar.</summary>
        public string? OkMessage { get; private set; }

        public void OnGet() { }

        /// <summary>
        /// Gönderim hatası ayrıntısı yalnızca Development'ta gösterilir; aksi halde yanıt, kayıtlı/kayıtsız
        /// adresler arasında fark yaratmaması için genel başarı mesajıyla aynı kalır (hata günlüğe yazılmıştır).
        /// </summary>
        private IActionResult Fail(string devMessage, string okText)
        {
            if (_env.IsDevelopment())
                ModelState.AddModelError(string.Empty, devMessage);
            else
                OkMessage = okText;
            return Page();
        }

        public async Task<IActionResult> OnPostAsync()
        {
            if (!ModelState.IsValid)
                return Page();

            var user = await _userManager.FindByEmailAsync(Input.Email);

            const string okText = "Şifre sıfırlama bağlantısı e-postanıza gönderildi. Gelen kutunuzu (ve spam klasörünü) kontrol edin.";

            // Güvenlik: kullanıcı var/yok bilgisi sızdırılmaz.
            if (user is null)
            {
                _logger.LogInformation("Şifre sıfırlama: kayıtlı olmayan bir adres için talep geldi; e-posta gönderilmedi.");
                OkMessage = okText;
                return Page();
            }

            // ★ Token'ı Base64Url ile encode et → + / = gibi karakterler URL'de bozulmasın
            var rawToken = await _userManager.GeneratePasswordResetTokenAsync(user);
            var code     = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(rawToken));

            // Host başlığı zehirlenmesine karşı: App:PublicBaseUrl tanımlıysa bağlantı o adresle üretilir.
            var baseUrl = _config["App:PublicBaseUrl"]?.TrimEnd('/');
            var path = Url.Page("/Account/ResetPassword", pageHandler: null,
                values: new { area = "Identity", code, email = Input.Email });
            var url = string.IsNullOrEmpty(path)
                ? null
                : !string.IsNullOrEmpty(baseUrl) ? baseUrl + path : $"{Request.Scheme}://{Request.Host}{path}";

            if (string.IsNullOrEmpty(url))
            {
                _logger.LogError("Şifre sıfırlama bağlantısı üretilemedi (Url.Page null).");
                return Fail("Sıfırlama bağlantısı oluşturulamadı. Lütfen daha sonra tekrar deneyin.", okText);
            }

            var link    = url;
            var subject = "FinAlys — Şifre Sıfırlama";
            var body    = $@"
<div style=""font-family:Segoe UI,Arial,sans-serif;line-height:1.6;"">
  <h2 style=""margin:0 0 12px 0;color:#1e293b;"">Şifre Sıfırlama Talebi</h2>
  <p>Aşağıdaki butona tıklayarak şifrenizi sıfırlayabilirsiniz:</p>
  <p style=""margin:20px 0;"">
    <a href=""{System.Net.WebUtility.HtmlEncode(link)}""
       style=""display:inline-block;background:linear-gradient(135deg,#f59e0b,#d97706);
              color:#fff;padding:12px 28px;border-radius:10px;
              text-decoration:none;font-weight:700;"">
      Şifremi Sıfırla
    </a>
  </p>
  <p style=""color:#64748b;font-size:12px;"">
    Bu talebi siz yapmadıysanız bu e-postayı yok sayabilirsiniz.
  </p>
</div>";

            try
            {
                await _emailSender.SendEmailAsync(Input.Email, subject, body, HttpContext.RequestAborted);
            }
            catch (AuthenticationException ex)
            {
                _logger.LogWarning(ex, "SMTP auth failed");
                return Fail("E-posta gönderilemedi: Gmail 'Uygulama Şifresi' kullandığınızdan emin olun.", okText);
            }
            catch (SslHandshakeException ex)
            {
                _logger.LogWarning(ex, "SMTP TLS handshake failed");
                return Fail("E-posta gönderilemedi: TLS bağlantısı kurulamadı (antivirüs/güvenlik duvarı SSL taraması olabilir).", okText);
            }
            catch (SmtpCommandException ex)
            {
                _logger.LogWarning(ex, "SMTP command error");
                return Fail("E-posta gönderilemedi: SMTP hatası. Host/Port/Şifre ayarlarınızı kontrol edin.", okText);
            }
            catch (SmtpProtocolException ex)
            {
                _logger.LogWarning(ex, "SMTP protocol error");
                return Fail("E-posta gönderilemedi: SMTP protokol hatası. Gmail için Port 587 + STARTTLS kullanın.", okText);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected email error");
                return Fail("E-posta gönderilemedi. Lütfen daha sonra tekrar deneyin.", okText);
            }

            _logger.LogInformation("Şifre sıfırlama e-postası SMTP sunucusuna teslim edildi: {Email}", Input.Email);

            // Başarı mesajı yalnızca gönderim hatasız tamamlandıysa gösterilir.
            OkMessage = okText;
            return Page();
        }
    }
}
