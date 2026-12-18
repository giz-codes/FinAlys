using System.ComponentModel.DataAnnotations;

namespace FinAlys.Models.Receipts
{
    public enum PaymentMethod
    {
        Cash = 0,
        CreditCard = 1,
        BankTransfer = 2
    }

    public sealed class ManualExpenseCreateViewModel : IValidatableObject
    {
        [Required(ErrorMessage = "Harcama adı zorunludur."), MaxLength(200)]
        [Display(Name = "Harcama Adı")]
        public string VendorName { get; set; } = string.Empty;

        [Required(ErrorMessage = "Tutar zorunludur.")]
        [Range(0.01, 1_000_000_000, ErrorMessage = "Geçerli bir tutar girin.")]
        [Display(Name = "Tutar")]
        public decimal Amount { get; set; }

        public static readonly string[] CategoryOptions =
        {
            "Mutfak & Gıda",
            "Akaryakıt & Ulaşım",
            "Demirbaş & Ofis",
            "Teknoloji & Yazılım",
            "Genel Harcamalar"
        };

        [Required(ErrorMessage = "Kategori zorunludur."), MaxLength(80)]
        [Display(Name = "Kategori")]
        public string Category { get; set; } = "Genel Harcamalar";

        [Required(ErrorMessage = "Tarih zorunludur.")]
        [DataType(DataType.Date)]
        [Display(Name = "Tarih")]
        public DateTime Date { get; set; } = DateTime.Today;

        [MaxLength(400)]
        [Display(Name = "Açıklama")]
        public string? Description { get; set; }

        [Display(Name = "Ödeme Yöntemi")]
        public PaymentMethod PaymentMethod { get; set; } = PaymentMethod.CreditCard;

        /// <summary>Seçilebilir KDV oranları (%). Tutar KDV dahil kabul edilir.</summary>
        public static readonly decimal[] VatRateOptions = { 0m, 1m, 10m, 20m };

        [Display(Name = "KDV Oranı (%)")]
        public decimal VatRate { get; set; } = 20m;

        /// <summary>KDV dahil tutardan KDV bedelini hesaplar: tutar × oran / (100 + oran).</summary>
        public decimal CalculateVatAmount() =>
            Math.Round(Amount * VatRate / (100m + VatRate), 2, MidpointRounding.AwayFromZero);

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (string.IsNullOrWhiteSpace(VendorName))
                yield return new ValidationResult("Harcama adı boş olamaz.", new[] { nameof(VendorName) });

            if (decimal.Round(Amount, 2) != Amount)
                yield return new ValidationResult("Tutar en fazla 2 ondalık basamak içerebilir.", new[] { nameof(Amount) });

            if (!VatRateOptions.Contains(VatRate))
                yield return new ValidationResult("Geçerli bir KDV oranı seçin (0, 1, 10 veya 20).", new[] { nameof(VatRate) });

            if (!CategoryOptions.Contains(Category?.Trim(), StringComparer.Ordinal))
                yield return new ValidationResult("Geçerli bir kategori seçin.", new[] { nameof(Category) });

            if (Date.Year < 2000 || Date.Date > DateTime.Today)
                yield return new ValidationResult("Tarih 01.01.2000 ile bugün arasında olmalıdır.", new[] { nameof(Date) });

            if (!Enum.IsDefined(PaymentMethod))
                yield return new ValidationResult("Geçerli bir ödeme yöntemi seçin.", new[] { nameof(PaymentMethod) });
        }
    }

    public sealed class ManualExpenseRecentItem
    {
        public int Id { get; init; }
        public DateTime Date { get; init; }
        public string VendorName { get; init; } = string.Empty;
        public string Category { get; init; } = string.Empty;
        public decimal Amount { get; init; }
    }
}

namespace FinAlys.Models.Receipts
{
    public sealed class IncomeRecentItem
    {
        public int Id { get; init; }
        public DateTime Date { get; init; }
        public string SourceName { get; init; } = string.Empty;
        public string Category { get; init; } = string.Empty;
        public decimal Amount { get; init; }
    }
}
