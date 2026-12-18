using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace FinAlys.Models
{
    /// <summary>
    /// Vergi yükümlülükleri ve ödeme takibi (Vergi Uyumluluk ekranı).
    /// </summary>
    public class TaxPayment
    {
        public int Id { get; set; }

        [Required, MaxLength(80)]
        public string TaxType { get; set; } = string.Empty;

        [Required, MaxLength(120)]
        public string PeriodLabel { get; set; } = string.Empty;

        [Column(TypeName = "decimal(18,2)")]
        public decimal Accrued { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal Paid { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal Remaining { get; set; }

        public DateTime DueDate { get; set; }

        [Required, MaxLength(40)]
        public string Status { get; set; } = "Bekliyor";

        /// <summary>Kaydın sahibi (AspNetUsers.Id). Tüm sorgular bu alana göre izole edilir.</summary>
        [MaxLength(450)]
        public string? UserId { get; set; }

        public ApplicationUser? User { get; set; }
    }
}
