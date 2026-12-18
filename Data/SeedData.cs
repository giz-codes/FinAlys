using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FinAlys.Models;
using Microsoft.EntityFrameworkCore;

namespace FinAlys.Data
{
    public static class SeedData
    {
        /// <summary>
        /// Belirtilen kullanıcı için örnek (demo) veri üretir. Yalnızca o kullanıcının hiç geliri yoksa
        /// tam şablon, vergi kaydı yoksa yalnızca vergi şablonu eklenir. Migration çağrılmaz (Program.cs sorumlu).
        /// </summary>
        /// <summary>Örnek veri yalnızca Development'ta veya "Seed:Enabled=true" ile açıkça istenirse üretilir (gerçek kullanıcılara sahte veri eklenmez).</summary>
        public static bool IsEnabled(Microsoft.Extensions.Configuration.IConfiguration config, Microsoft.Extensions.Hosting.IHostEnvironment env) =>
            config.GetValue<bool?>("Seed:Enabled") ?? env.IsDevelopment();

        public static async Task InitializeAsync(ApplicationDbContext db, string userId)
        {
            if (string.IsNullOrWhiteSpace(userId))
                throw new ArgumentException("Örnek veri için kullanıcı Id gerekli.", nameof(userId));

            if (!await db.Incomes.AnyAsync(x => x.UserId == userId))
            {
                await SeedFullAsync(db, userId);
            }
            else
            {
                // Geliri olan ama bütçe/vergi kaydı eksik kullanıcıya yalnızca eksik şablonlar eklenir.
                var y = DateTime.Today.Year;
                if (!await db.Budgets.AnyAsync(x => x.UserId == userId))
                    AddBudgets(db, userId, y);
                if (!await db.TaxPayments.AnyAsync(x => x.UserId == userId))
                    AddTaxes(db, userId, y);
            }

            if (await db.Incomes.AnyAsync(x => x.UserId == userId))
                await EnsureMinimumMonthSpanAsync(db, userId);

            await db.SaveChangesAsync();
        }

        /// <summary>En az 12 takvim ayı veri yoksa, en eski aydan geriye doğru ek kayıt üretir.</summary>
        private static async Task EnsureMinimumMonthSpanAsync(ApplicationDbContext db, string userId)
        {
            var min = await db.Incomes.Where(x => x.UserId == userId).MinAsync(x => x.Date);
            var max = await db.Incomes.Where(x => x.UserId == userId).MaxAsync(x => x.Date);
            var spanMonths = (max.Year - min.Year) * 12 + max.Month - min.Month + 1;
            if (spanMonths >= 12)
                return;

            var rnd = new Random(20260421);
            var incomes = new List<Income>();
            var expenses = new List<Expense>();
            var cursor = new DateTime(min.Year, min.Month, 1);
            for (var i = 0; i < 12 - spanMonths; i++)
            {
                cursor = cursor.AddMonths(-1);
                AppendMonthTemplate(incomes, expenses, cursor, rnd);
            }

            incomes.ForEach(x => x.UserId = userId);
            expenses.ForEach(x => x.UserId = userId);
            db.Incomes.AddRange(incomes);
            db.Expenses.AddRange(expenses);
        }

        private static async Task SeedFullAsync(ApplicationDbContext db, string userId)
        {
            var rnd = new Random(20260420);
            var start = new DateTime(2024, 1, 1);
            var end = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(1).AddDays(-1);
            if (end < start.AddMonths(11))
                end = start.AddMonths(14);

            var incomes = new List<Income>();
            var expenses = new List<Expense>();

            for (var d = start; d <= end; d = d.AddMonths(1))
                AppendMonthTemplate(incomes, expenses, d, rnd);

            incomes.ForEach(x => x.UserId = userId);
            expenses.ForEach(x => x.UserId = userId);
            db.Incomes.AddRange(incomes);
            db.Expenses.AddRange(expenses);

            var y = DateTime.Today.Year;
            AddBudgets(db, userId, y);
            AddTaxes(db, userId, y);
        }

        private static void AddBudgets(ApplicationDbContext db, string userId, int y)
        {
            var yearStart = new DateTime(y, 1, 1);
            var yearEnd = new DateTime(y, 12, 31);
            var budgets = new[]
            {
                new Budget { Name = "Pazarlama", PeriodStart = yearStart, PeriodEnd = yearEnd, TargetAmount = 960_000m, ActualAmount = 1_075_000m, Notes = "Kampanya yoğunluğu" },
                new Budget { Name = "Ar-Ge", PeriodStart = yearStart, PeriodEnd = yearEnd, TargetAmount = 1_230_000m, ActualAmount = 1_156_000m, Notes = "Proje fazı" },
                new Budget { Name = "Operasyon", PeriodStart = yearStart, PeriodEnd = yearEnd, TargetAmount = 1_620_000m, ActualAmount = 1_701_000m, Notes = "Lojistik artışı" },
                new Budget { Name = "Personel (İK)", PeriodStart = yearStart, PeriodEnd = yearEnd, TargetAmount = 2_940_000m, ActualAmount = 2_673_000m, Notes = "İK optimizasyonu" },
                new Budget { Name = "Kira ve Demirbaş", PeriodStart = yearStart, PeriodEnd = yearEnd, TargetAmount = 540_000m, ActualAmount = 540_000m, Notes = "Sabit" },
                new Budget { Name = "Vergi ve SSK", PeriodStart = yearStart, PeriodEnd = yearEnd, TargetAmount = 660_000m, ActualAmount = 675_000m, Notes = "SSK tarifesi" },
                new Budget { Name = "Teknoloji", PeriodStart = yearStart, PeriodEnd = yearEnd, TargetAmount = 285_000m, ActualAmount = 293_550m, Notes = "SaaS lisansları" }
            };
            foreach (var b in budgets) b.UserId = userId;
            db.Budgets.AddRange(budgets);

        }

        private static void AddTaxes(ApplicationDbContext db, string userId, int y)
        {
            var taxes = BuildTaxPayments(y).ToList();
            taxes.ForEach(t => t.UserId = userId);
            db.TaxPayments.AddRange(taxes);
        }

        private static void AppendMonthTemplate(List<Income> incomes, List<Expense> expenses, DateTime d, Random rnd)
        {
            var monthIndex = (d.Year - 2024) * 12 + d.Month;
            var baseIncome = 165_000m + monthIndex * 2_800m + rnd.Next(-8_000, 12_000);
            var baseExpense = baseIncome * 0.78m + rnd.Next(-15_000, 18_000);

            incomes.Add(new Income
            {
                SourceName = "E-Ticaret Satış",
                Category = "Satış",
                Date = new DateTime(d.Year, d.Month, 5),
                Amount = Math.Round(baseIncome * 0.42m, 2),
                VatAmount = Math.Round(baseIncome * 0.42m * 0.2m / 1.2m, 2)
            });
            incomes.Add(new Income
            {
                SourceName = "Kurumsal Abonelik",
                Category = "Hizmet",
                Date = new DateTime(d.Year, d.Month, 12),
                Amount = Math.Round(baseIncome * 0.33m, 2),
                VatAmount = Math.Round(baseIncome * 0.33m * 0.2m / 1.2m, 2)
            });
            incomes.Add(new Income
            {
                SourceName = "Perakende Satış",
                Category = "Satış",
                Date = new DateTime(d.Year, d.Month, 20),
                Amount = Math.Round(baseIncome * 0.25m, 2),
                VatAmount = Math.Round(baseIncome * 0.25m * 0.2m / 1.2m, 2)
            });

            void AddEx(string vendor, string cat, int day, decimal amt, bool anomaly, string? receipt, string approval)
            {
                var vat = Math.Round(amt * 0.2m / 1.2m, 2);
                expenses.Add(new Expense
                {
                    VendorName = vendor,
                    Category = cat,
                    Date = new DateTime(d.Year, d.Month, Math.Min(day, DateTime.DaysInMonth(d.Year, d.Month))),
                    Amount = amt,
                    VatAmount = vat,
                    IsAnomaly = anomaly,
                    ReceiptRef = receipt,
                    ApprovalStatus = approval
                });
            }

            AddEx("Shell", "Akaryakıt", 4, Math.Round(baseExpense * 0.06m, 2), false, $"FŞ-{d:yyyyMM}-AK{rnd.Next(100, 999)}", "Onaylandı");
            AddEx("Migros MMM", "Gıda", 7, Math.Round(baseExpense * 0.05m, 2), false, $"FŞ-{d:yyyyMM}-GD{rnd.Next(100, 999)}", "Onaylandı");
            AddEx("Elektrik Dağıtım", "Enerji", 9, Math.Round(baseExpense * 0.12m, 2), false, $"FŞ-{d:yyyyMM}-EN{rnd.Next(100, 999)}", "Onaylandı");
            AddEx("ABC Lojistik", "Lojistik", 11, Math.Round(baseExpense * 0.14m, 2), monthIndex % 7 == 0, $"FŞ-{d:yyyyMM}-LJ{rnd.Next(100, 999)}", monthIndex % 7 == 0 ? "İnceleme" : "Onaylandı");
            AddEx("Pazarlama Ajansı", "Pazarlama", 14, Math.Round(baseExpense * 0.11m, 2), false, null, "Onaylandı");
            AddEx("Personel Ltd.", "İK", 16, Math.Round(baseExpense * 0.22m, 2), false, null, "Onaylandı");
            AddEx("Ar-Ge Lab", "Ar-Ge", 18, Math.Round(baseExpense * 0.08m, 2), false, null, "Onaylandı");
            AddEx("Ofis Kiralama A.Ş.", "Kira ve Demirbaş", 21, Math.Round(baseExpense * 0.10m, 2), false, null, "Onaylandı");
            AddEx("Bulut SaaS", "Teknoloji", 23, Math.Round(baseExpense * 0.07m, 2), false, $"FŞ-{d:yyyyMM}-TK{rnd.Next(100, 999)}", "Onaylandı");
            AddEx("Vergi Dairesi — Damga", "Vergi ve SSK", 25, Math.Round(2400m + rnd.Next(0, 400), 2), false, $"RES-{d:yyyyMM}", "Onaylandı");

            if (monthIndex % 5 == 0)
                AddEx("Kırtasiye Dünyası", "Kırtasiye", 26, Math.Round(baseExpense * 0.18m, 2), true, $"FŞ-{d:yyyyMM}-KR{rnd.Next(100, 999)}", "Şüpheli");
            if (monthIndex % 9 == 0)
                AddEx("Teknosa", "Ofis", 27, Math.Round(baseExpense * 0.09m, 2), true, $"FŞ-{d:yyyyMM}-OF{rnd.Next(100, 999)}", "İnceleme");
        }

        private static IEnumerable<TaxPayment> BuildTaxPayments(int year)
        {
            return new[]
            {
                new TaxPayment { TaxType = "KDV", PeriodLabel = $"{year} / Nisan", Accrued = 42_000m, Paid = 0m, Remaining = 42_000m, DueDate = new DateTime(year, 4, 26), Status = "Bekliyor" },
                new TaxPayment { TaxType = "KDV", PeriodLabel = $"{year} / Mart", Accrued = 39_800m, Paid = 39_800m, Remaining = 0m, DueDate = new DateTime(year, 3, 26), Status = "Ödendi" },
                new TaxPayment { TaxType = "Muhtasar", PeriodLabel = $"{year} / Kasım", Accrued = 95_000m, Paid = 0m, Remaining = 95_000m, DueDate = new DateTime(year, 11, 17), Status = "Bekliyor" },
                new TaxPayment { TaxType = "Geçici Vergi", PeriodLabel = $"{year} / Temmuz", Accrued = 120_000m, Paid = 120_000m, Remaining = 0m, DueDate = new DateTime(year, 7, 17), Status = "Ödendi" },
                new TaxPayment { TaxType = "Kurumlar Vergisi", PeriodLabel = $"{year - 1} / Aralık", Accrued = 210_000m, Paid = 0m, Remaining = 210_000m, DueDate = new DateTime(year, 12, 31), Status = "Bekliyor" },
                new TaxPayment { TaxType = "ÖTV", PeriodLabel = $"{year} / Mart", Accrued = 18_500m, Paid = 18_500m, Remaining = 0m, DueDate = new DateTime(year, 3, 15), Status = "Ödendi" },
                new TaxPayment { TaxType = "Gelir Vergisi (Stopaj)", PeriodLabel = $"{year} / Şubat", Accrued = 12_000m, Paid = 12_000m, Remaining = 0m, DueDate = new DateTime(year, 2, 26), Status = "Ödendi" },
                new TaxPayment { TaxType = "Damga Vergisi", PeriodLabel = $"{year} / Ocak", Accrued = 2_400m, Paid = 0m, Remaining = 2_400m, DueDate = new DateTime(year, 1, 31), Status = "Gecikmiş" }
            };
        }
    }
}
