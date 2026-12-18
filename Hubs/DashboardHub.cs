using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace FinAlys.Hubs
{
    /// <summary>
    /// Yalnızca oturum açmış kullanıcılar bağlanabilir. Olaylar kullanıcı bazlı
    /// (<c>Clients.User(userId)</c>, NameIdentifier claim'i) gönderilir; başka kullanıcıların verisi sızmaz.
    /// </summary>
    [Authorize]
    public sealed class DashboardHub : Hub
    {
        public const string HubPath = "/dashboardHub";

        public static class Events
        {
            public const string ReceiptPosted = "ReceiptPosted";
        }
    }
}
