using FinAlys.Models;
using FinAlys.Services.Email;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllersWithViews();
builder.Services.AddRazorPages();
builder.Services.AddSignalR();
builder.Services.AddHttpContextAccessor();

builder.Services.AddDbContext<FinAlys.Data.ApplicationDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services
    .AddIdentity<ApplicationUser, IdentityRole>(options =>
    {
        options.SignIn.RequireConfirmedAccount = false;
        options.User.RequireUniqueEmail = true;
    })
    .AddEntityFrameworkStores<FinAlys.Data.ApplicationDbContext>()
    .AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Identity/Account/Login";
    options.AccessDeniedPath = "/Home/Error";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = true;

    // API/SignalR uçları için tarayıcı yönlendirmesi yerine 401/403 döndür.
    options.Events.OnRedirectToLogin = ctx =>
    {
        if (IsApiRequest(ctx.Request))
            ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
        else
            ctx.Response.Redirect(ctx.RedirectUri);
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = ctx =>
    {
        if (IsApiRequest(ctx.Request))
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
        else
            ctx.Response.Redirect(ctx.RedirectUri);
        return Task.CompletedTask;
    };
});

builder.Services.Configure<SmtpOptions>(builder.Configuration.GetSection("Smtp"));
builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();

builder.Services.AddScoped<FinAlys.Services.ICurrentUserService, FinAlys.Services.CurrentUserService>();
builder.Services.AddScoped<FinAlys.Services.IAIService, FinAlys.Services.AIService>();
builder.Services.AddScoped<FinAlys.Services.IPageDataService, FinAlys.Services.PageDataService>();

var app = builder.Build();

// Başlangıç: migration tek yerde uygulanır; hata durumunda süreç çökertilmez, günlüğe yazılır.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<FinAlys.Data.ApplicationDbContext>();
    try
    {
        await db.Database.MigrateAsync();

        // Örnek veri yalnızca Development'ta veya "Seed:Enabled=true" ile açıkça istenirse üretilir.
        var seedEnabled = app.Configuration.GetValue<bool?>("Seed:Enabled") ?? app.Environment.IsDevelopment();
        if (seedEnabled)
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            // Demo kullanıcı: yalnızca "Seed:DemoUser:Enabled=true" ise (appsettings.Development.json) idempotent olarak oluşturulur.
            var demoEnabled = app.Configuration.GetValue<bool>("Seed:DemoUser:Enabled");
            var demoEmail = app.Configuration["Seed:DemoUser:Email"];
            var demoPassword = app.Configuration["Seed:DemoUser:Password"];
            if (demoEnabled && !string.IsNullOrWhiteSpace(demoEmail) && !string.IsNullOrWhiteSpace(demoPassword))
            {
                var demo = await userManager.FindByEmailAsync(demoEmail);
                if (demo is null)
                {
                    demo = new ApplicationUser { UserName = demoEmail, Email = demoEmail, EmailConfirmed = true, FirstName = "Demo", LastName = "Kullanıcı" };
                    var created = await userManager.CreateAsync(demo, demoPassword);
                    if (!created.Succeeded)
                    {
                        app.Logger.LogWarning("Demo kullanıcı oluşturulamadı: {Errors}", string.Join("; ", created.Errors.Select(e => e.Description)));
                        demo = null;
                    }
                }
                if (demo is not null)
                    await FinAlys.Data.SeedData.InitializeAsync(db, demo.Id);
            }

            var targetEmail = app.Configuration["Seed:TargetUserEmail"];
            var normalizedDemo = demoEnabled && !string.IsNullOrWhiteSpace(demoEmail) ? demoEmail.ToUpperInvariant() : null;
            var target = string.IsNullOrWhiteSpace(targetEmail)
                ? await userManager.Users.Where(u => normalizedDemo == null || u.NormalizedEmail != normalizedDemo)
                    .OrderBy(u => u.RegistrationDate).FirstOrDefaultAsync()
                : await userManager.FindByEmailAsync(targetEmail);

            if (target is null)
                app.Logger.LogInformation("Örnek veri atlandı: hedef kullanıcı yok (önce kayıt olun veya Seed:TargetUserEmail ayarlayın).");
            else
                await FinAlys.Data.SeedData.InitializeAsync(db, target.Id);
        }
    }
    catch (Exception ex)
    {
        app.Logger.LogCritical(ex, "Veritabanı migration/seed işlemi başarısız oldu. Bağlantı ve migration durumunu kontrol edin.");
        if (app.Environment.IsDevelopment())
            throw;
    }
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.Use(async (ctx, next) =>
{
    var h = ctx.Response.Headers;
    h["X-Content-Type-Options"] = "nosniff";
    h["X-Frame-Options"] = "DENY";
    h["Referrer-Policy"] = "strict-origin-when-cross-origin";
    h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
    await next();
});

app.UseStatusCodePagesWithReExecute("/Home/Error");
// Yerelde "http" profili HTTPS portu tanımlamaz; yönlendirme yalnızca Development dışında etkin (uyarıyı önler).
if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}
app.UseStaticFiles();

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.MapRazorPages();
app.MapHub<FinAlys.Hubs.DashboardHub>(FinAlys.Hubs.DashboardHub.HubPath);

app.Run();

static bool IsApiRequest(HttpRequest request) =>
    request.Path.StartsWithSegments("/api")
    || request.Path.StartsWithSegments(FinAlys.Hubs.DashboardHub.HubPath)
    || string.Equals(request.Headers.XRequestedWith, "XMLHttpRequest", StringComparison.OrdinalIgnoreCase);
