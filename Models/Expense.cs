using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace FinAlys.Models
{
    public class Expense
    {
        public int Id { get; set; }

        [Required, MaxLength(200)]
        public string VendorName { get; set; } = string.Empty;

        [Column(TypeName = "decimal(18,2)")]
        public decimal Amount { get; set; }

        public DateTime Date { get; set; }

        [Required, MaxLength(80)]
        public string Category { get; set; } = string.Empty;

        [MaxLength(400)]
        public string? Description { get; set; }

        public bool IsAnomaly { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal VatAmount { get; set; }

        [MaxLength(40)]
        public string? ReceiptRef { get; set; }

        [Required, MaxLength(40)]
        public string ApprovalStatus { get; set; } = "Onaylandı";

        /// <summary>Kaydın sahibi (AspNetUsers.Id). Tüm sorgular bu alana göre izole edilir.</summary>
        [MaxLength(450)]
        public string? UserId { get; set; }

        public ApplicationUser? User { get; set; }
    }
}

