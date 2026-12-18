using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace FinAlys.Models
{
    public class Income
    {
        public int Id { get; set; }

        [Required, MaxLength(200)]
        public string SourceName { get; set; } = string.Empty;

        [Column(TypeName = "decimal(18,2)")]
        public decimal Amount { get; set; }

        public DateTime Date { get; set; }

        [Required, MaxLength(80)]
        public string Category { get; set; } = string.Empty;

        [Column(TypeName = "decimal(18,2)")]
        public decimal VatAmount { get; set; }

        /// <summary>Kaydın sahibi (AspNetUsers.Id). Tüm sorgular bu alana göre izole edilir.</summary>
        [MaxLength(450)]
        public string? UserId { get; set; }

        public ApplicationUser? User { get; set; }
    }
}

