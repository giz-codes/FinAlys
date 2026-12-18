using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace FinAlys.Services.Email
{
    public sealed class SmtpEmailSender : IEmailSender
    {
        private readonly SmtpOptions _opt;
        private readonly ILogger<SmtpEmailSender> _logger;

        public SmtpEmailSender(IOptions<SmtpOptions> options, ILogger<SmtpEmailSender> logger)
        {
            _opt = options.Value;
            _logger = logger;
        }

        public async Task SendEmailAsync(string toEmail, string subject, string htmlMessage, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(_opt.Host))
                throw new InvalidOperationException("SMTP Host yapılandırılmamış. appsettings.json -> Smtp:Host");
            if (string.IsNullOrWhiteSpace(_opt.Email))
                throw new InvalidOperationException("SMTP Email yapılandırılmamış. appsettings.json -> Smtp:Email");

            if (string.IsNullOrWhiteSpace(_opt.Password) || _opt.Password == "SET-VIA-USER-SECRETS")
                throw new InvalidOperationException("SMTP şifresi yapılandırılmamış. 'dotnet user-secrets set \"Smtp:Password\" \"<gmail-uygulama-sifresi>\"' ile ayarlayın.");

            var msg = new MimeMessage();
            msg.From.Add(new MailboxAddress(_opt.FromName ?? "FinAlys", _opt.Email));
            msg.To.Add(MailboxAddress.Parse(toEmail));
            msg.Subject = subject;
            msg.Body = new BodyBuilder { HtmlBody = htmlMessage }.ToMessageBody();

            // SMTP konuşmasını belleğe kaydet (MailKit AUTH sırlarını varsayılan olarak maskeler).
            using var logStream = new MemoryStream();
            using var client = new SmtpClient(new ProtocolLogger(logStream) { RedactSecrets = true });
            client.Timeout = 20_000;

            // Gmail: smtp.gmail.com:587 + STARTTLS (465 ise SSL-on-connect).
            var secure = _opt.Port == 465
                ? SecureSocketOptions.SslOnConnect
                : _opt.UseStartTls ? SecureSocketOptions.StartTls : SecureSocketOptions.Auto;

            var stage = "connect";
            try
            {
                await client.ConnectAsync(_opt.Host, _opt.Port, secure, cancellationToken);

                stage = "authenticate";
                // Gmail uygulama şifresi boşluklu gösterilir; boşlukları temizle.
                await client.AuthenticateAsync(_opt.Email, _opt.Password.Replace(" ", ""), cancellationToken);

                stage = "send";
                await client.SendAsync(msg, cancellationToken);
                await client.DisconnectAsync(true, cancellationToken);
            }
            catch (Exception ex)
            {
                var transcript = System.Text.Encoding.UTF8.GetString(logStream.ToArray());
                var statusCode = (ex as SmtpCommandException)?.StatusCode.ToString();
                _logger.LogError(ex,
                    "SMTP hatası. Aşama={Stage} Host={Host}:{Port} Güvenlik={Secure} Hesap={Account} İstisna={Type} SmtpStatus={Status} Iç={Inner}\n--- SMTP konuşması ---\n{Transcript}",
                    stage, _opt.Host, _opt.Port, secure, _opt.Email, ex.GetType().FullName, statusCode,
                    ex.InnerException?.GetType().FullName + ": " + ex.InnerException?.Message, transcript);
                throw;
            }
        }
    }
}

