using System.Security.Claims;

namespace FinAlys.Services
{
    /// <summary>Oturumdaki kullanıcının kimliği (veri izolasyonu için).</summary>
    public interface ICurrentUserService
    {
        /// <summary>Oturum açmış kullanıcının Id değeri; yoksa null.</summary>
        string? UserId { get; }
    }

    public sealed class CurrentUserService : ICurrentUserService
    {
        private readonly IHttpContextAccessor _accessor;

        public CurrentUserService(IHttpContextAccessor accessor) => _accessor = accessor;

        public string? UserId => _accessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier);
    }
}
