using System.ComponentModel.DataAnnotations;

namespace FinAlys.Models.Mobile
{
    public sealed class PostReceiptRequest : IValidatableObject
    {
        [Required, MaxLength(200)]
        public string VendorName { get; init; } = string.Empty;

        [Range(0.01, 1_000_000_000)]
        public decimal Amount { get; init; }

        public DateTime Date { get; init; } = DateTime.UtcNow;

        [Required, MaxLength(80)]
        public string Category { get; init; } = "Genel";

        [Range(0, 1_000_000_000, ErrorMessage = "KDV tutarı negatif olamaz.")]
        public decimal VatAmount { get; init; }

        [MaxLength(40)]
        public string? ReceiptRef { get; init; }

        [MaxLength(40)]
        public string ApprovalStatus { get; init; } = "Bekliyor";

        public bool IsAnomaly { get; init; }

        /// <summary>OCR metni (opsiyonel, saklanmıyor; log/analiz için kullanılabilir).</summary>
        public string? OcrText { get; init; }

        /// <summary>Base64 görsel (opsiyonel, şimdilik saklanmıyor).</summary>
        public string? ImageBase64 { get; init; }

        private static readonly string[] AllowedStatuses = { "Bekliyor", "Onaylandı", "İnceleme", "Şüpheli" };

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (string.IsNullOrWhiteSpace(VendorName))
                yield return new ValidationResult("Firma adı boş olamaz.", new[] { nameof(VendorName) });

            if (string.IsNullOrWhiteSpace(Category))
                yield return new ValidationResult("Kategori boş olamaz.", new[] { nameof(Category) });

            if (decimal.Round(Amount, 2) != Amount)
                yield return new ValidationResult("Tutar en fazla 2 ondalık basamak içerebilir.", new[] { nameof(Amount) });

            if (VatAmount > Amount)
                yield return new ValidationResult("KDV tutarı toplam tutarı aşamaz.", new[] { nameof(VatAmount) });

            if (decimal.Round(VatAmount, 2) != VatAmount)
                yield return new ValidationResult("KDV tutarı en fazla 2 ondalık basamak içerebilir.", new[] { nameof(VatAmount) });

            if (Date.Year < 2000 || Date.Date > DateTime.Today.AddDays(1))
                yield return new ValidationResult("Tarih 2000 ile bugün arasında olmalıdır.", new[] { nameof(Date) });

            if (!AllowedStatuses.Contains(ApprovalStatus?.Trim(), StringComparer.Ordinal))
                yield return new ValidationResult("Geçersiz onay durumu.", new[] { nameof(ApprovalStatus) });
        }
    }
}

