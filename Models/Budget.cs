using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace FinAlys.Models
{
    public class Budget
    {
        public int Id { get; set; }

        [Required, MaxLength(120)]
        public string Name { get; set; } = string.Empty;

        public DateTime PeriodStart { get; set; }

        public DateTime PeriodEnd { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal TargetAmount { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal ActualAmount { get; set; }

        [MaxLength(300)]
        public string? Notes { get; set; }

        /// <summary>Kaydın sahibi (AspNetUsers.Id). Tüm sorgular bu alana göre izole edilir.</summary>
        [MaxLength(450)]
        public string? UserId { get; set; }

        public ApplicationUser? User { get; set; }
    }
}

