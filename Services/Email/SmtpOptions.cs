namespace FinAlys.Services.Email
{
    public sealed class SmtpOptions
    {
        public string Host { get; init; } = "";
        public int Port { get; init; } = 587;
        public string Email { get; init; } = "";
        public string Password { get; init; } = "";
        public string? FromName { get; init; }
        public bool UseStartTls { get; init; } = true;
    }
}

