using System.ComponentModel.DataAnnotations;

namespace FinAlys.Models.Receipts
{
    /// <summary>"Gelir Ekle" formu.</summary>
    public sealed class IncomeCreateViewModel
    {
        public static readonly string[] CategoryOptions =
        {
            "Satış Geliri",
            "Hizmet Geliri",
            "Abonelik / Lisans",
            "Faiz & Finansal Gelir",
            "Diğer Gelirler"
        };

        [Required(ErrorMessage = "Gelir kaynağı zorunludur."), MaxLength(200)]
        public string SourceName { get; set; } = string.Empty;

        [Range(0.01, 1_000_000_000, ErrorMessage = "Geçerli bir gelir tutarı girin.")]
        public decimal Amount { get; set; }

        [Required(ErrorMessage = "Tarih zorunludur.")]
        public DateTime Date { get; set; } = DateTime.Today;

        [Required(ErrorMessage = "Kategori zorunludur."), MaxLength(80)]
        public string Category { get; set; } = CategoryOptions[0];

        public decimal VatRate { get; set; } = 20m;

        /// <summary>Tutar KDV dahil kabul edilir.</summary>
        public decimal CalculateVatAmount() =>
            Math.Round(Amount * VatRate / (100m + VatRate), 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>"Bütçe Hedefi Belirle" formu.</summary>
    public sealed class BudgetGoalCreateViewModel
    {
        [Required(ErrorMessage = "Hedef adı zorunludur."), MaxLength(120)]
        public string Name { get; set; } = string.Empty;

        [Range(0.01, 1_000_000_000, ErrorMessage = "Geçerli bir hedef tutarı girin.")]
        public decimal TargetAmount { get; set; }

        [Required(ErrorMessage = "Başlangıç tarihi zorunludur.")]
        public DateTime PeriodStart { get; set; }

        [Required(ErrorMessage = "Bitiş tarihi zorunludur.")]
        public DateTime PeriodEnd { get; set; }

        [MaxLength(300)]
        public string? Notes { get; set; }
    }
}

namespace FinAlys.Models.Receipts
{
    /// <summary>Kayıtlı bütçe hedefleri panelindeki satır.</summary>
    public sealed class BudgetGoalListItem
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public DateTime PeriodStart { get; set; }
        public DateTime PeriodEnd { get; set; }
        public decimal TargetAmount { get; set; }
        public decimal ActualAmount { get; set; }
    }
}
