# FinAlys — Kurumsal Finansal Analiz ve Nakit Yönetimi Platformu

FinAlys; KOBİ ve işletmelerin gelir, gider, nakit akışı, bütçe hedefleri, vergi/KDV özeti ve risk/anomali durumlarını
tek bir tutarlı yapıda izlemesini sağlayan **ASP.NET Core 8 MVC + Entity Framework Core + SignalR** web uygulamasıdır.
Az, net ve birbirine bağlı ekranlarla gerçek veri akışı üzerinden finansal analiz sunar.

## Ekranlar (yalnızca 5 üst sekme)

| Sekme | Açıklama |
|-------|----------|
| **Genel Bakış** | Toplam gelir/gider, net nakit farkı, bütçe kullanım oranı, gelir-gider trendi, son işlemler ve mevcut veriden üretilen dinamik analiz özeti. |
| **Nakit & Gelir-Gider** | Gelir/gider kırılımı, aylık-çeyreklik-yıllık karşılaştırma, net nakit akışı ve KDV/vergi özeti (sayfa içi sekmeler). |
| **Bütçe & Risk** | Bütçe hedefi, gerçekleşen tutar, varyans, bütçe aşım uyarıları; risk matrisi,Risk Öncelik / Durum Kartı (tahsilat gecikme senaryosu) ve anormal/yüksek tutarlı işlem listesi. |
| **Fiş & Veri Girişi** | Tek giriş merkezi: **Gider Ekle**, **Gelir Ekle**, **Fiş / Belge Girişi**, **Bütçe Hedefi Belirle**; CSV dışa aktarma ve kayıt silme. |
| **Profilim** | Profil bilgileri, şifre değiştirme, çıkış yapma, hesap silme. |

Kimlik doğrulama sayfaları (`Giriş`, `Kayıt`, `Şifremi Unuttum`, `Şifre Sıfırla`) ASP.NET Core Identity Razor Pages ile gelir.

## Teknoloji

- ASP.NET Core 8 MVC + Razor Pages, ASP.NET Core Identity
- Entity Framework Core 8 (SQL Server) — veritabanı: `FinAlysDb`
- SignalR (`/dashboardHub`) — yeni fiş geldiğinde ekranların canlı yenilenmesi
- MailKit (SMTP, Gmail STARTTLS) — şifre sıfırlama e-postası
- Chart.js, Bootstrap 4 (SB Admin 2 teması), jQuery

## Güvenlik tasarımı

- **Kullanıcı izolasyonu:** `Expense`, `Income`, `Budget`, `TaxPayment` kayıtları `UserId` ile tutulur; tüm okuma/yazma/silme sorguları oturumdaki kullanıcının `UserId` değerine göre filtrelenir. Hesap silindiğinde kullanıcının kayıtları da silinir (cascade).
- **Yetkilendirme:** Tüm controller'lar ve `DashboardHub` `[Authorize]` ile korunur; yalnızca `Login`, `Register`, `ForgotPassword`, `ResetPassword`, `Error`, `Privacy` anonimdir.
- **CSRF:** Tüm form POST'ları `[ValidateAntiForgeryToken]` ile korunur; JSON uçları cookie + `X-Requested-With` başlığı gerektirir.
- **XSS:** İstemci tarafında kullanıcı kaynaklı metinler `finalysEsc` ile kaçışlanır; sayfa verisi JSON olarak güvenli şekilde gömülür.
- **Çerezler:** `HttpOnly`, `SameSite=Lax`, Production'da `Secure`. Girişte hesap kilitleme açıktır.
- **Şifre sıfırlama:** Kullanıcı var/yok bilgisi sızdırılmaz; bağlantı `App:PublicBaseUrl` ile üretilebilir (Host başlığı zehirlenmesine karşı).
- **Başlıklar:** `X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`, `Permissions-Policy`.
- **Gizli bilgiler:** Repoda gerçek şifre/e-posta bulunmaz; SMTP bilgileri `dotnet user-secrets` ile verilir.

## Kurulum

Gereksinimler: .NET 8 SDK, SQL Server (Express/LocalDB olabilir). Varsayılan bağlantı dizesi `(localdb)\MSSQLLocalDB` örneğini kullanır.

```bash
git clone <repo-url>
cd FinAlys

# 1) appsettings.json -> ConnectionStrings:DefaultConnection değerini kendi SQL Server örneğinize göre düzenleyin.

# 2) SMTP (şifre sıfırlama e-postası için; Gmail "Uygulama Şifresi" kullanın)
dotnet user-secrets set "Smtp:Email"    "hesabiniz@gmail.com"
dotnet user-secrets set "Smtp:Password" "<gmail-uygulama-sifresi>"

# 3) Çalıştırma (migration'lar açılışta otomatik uygulanır)
dotnet run
```

Geliştirme ortamında (`appsettings.Development.json`) örnek veri ve demo kullanıcı otomatik oluşturulur
(`demo@finalys.com`). Production'da örnek veri **kapalıdır**; açmak için `Seed:Enabled=true` verin.

### Yapılandırma anahtarları

| Anahtar | Açıklama |
|---------|----------|
| `ConnectionStrings:DefaultConnection` | SQL Server bağlantısı |
| `Smtp:Host / Port / Email / FromName / UseStartTls` | SMTP ayarları (`smtp.gmail.com`, `587`, StartTls) |
| `Smtp:Password` | **Yalnızca user-secrets / ortam değişkeni** |
| `App:PublicBaseUrl` | Şifre sıfırlama bağlantılarında kullanılacak genel adres (Production için önerilir) |
| `AllowedHosts` | İzin verilen host adları — yayına alırken kendi alan adınızla güncelleyin |
| `Seed:Enabled`, `Seed:DemoUser:*`, `Seed:TargetUserEmail` | Örnek veri / demo kullanıcı (yalnızca geliştirme) |

## Mobil entegrasyon

`POST /api/mobile/receipts` (oturum çerezi gerekir) mobil/OCR kaynaklı bir fişi oturumdaki kullanıcıya gider olarak ekler,
bütçe gerçekleşenlerini yeniden hesaplar ve SignalR ile yalnızca o kullanıcıya `ReceiptPosted` olayı gönderir.

## Proje yapısı

```
Controllers/   Home, Receipt (veri girişi), Account (profil), DashboardData (API), MobileIntegration (API)
Services/      PageDataService (raporlama/DTO), AIService (kural tabanlı analiz metni), BudgetActuals, Email/
Models/        Expense, Income, Budget, TaxPayment, ApplicationUser, görünüm modelleri
Data/          ApplicationDbContext, SeedData
Hubs/          DashboardHub
Areas/Identity Giriş / kayıt / şifre sayfaları
Views/         5 ana ekran + Shared/_*Body|Scripts|Styles bölümleri
Migrations/    EF Core migration'ları
```

## Notlar

- Analiz metinleri kural tabanlıdır (harici bir yapay zekâ servisi çağrılmaz); yalnızca kullanıcının kayıtlarından hesaplanır.
- Web formundan girilen giderlerde tutar ≥ 50.000 ₺ veya aynı kategori ortalamasının 3 katından fazlaysa kayıt otomatik olarak *anomali* işaretlenir; "Fiş" ekranından onaylanıp/yoksayılabilir (kalıcı).
- **Kapsam sınırı:** Vergi yükümlülükleri (`TaxPayment`) bu sürümde salt okunurdur; vergi/KDV özeti ekranları veriyi okur ancak vergi kaydı giriş formu yoktur. Kayıtlar yalnızca geliştirme ortamındaki örnek veriyle (`Seed:Enabled`) dolar; Production'da bu bölüm boş durum gösterir. Vergi girişi, 5 sekme sınırı korunarak ileride "Fiş & Veri Girişi" içine sayfa içi mod olarak eklenebilir.
