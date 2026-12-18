namespace FinAlys.Models
{
    public enum PredictiveInsightKind
    {
        Index,
        Gelir,
        Risk
    }

    /// <summary>
    /// Kural tabanlı yapay zeka özetleri için giriş; tutarlar TL (gelir tablosu özetinde binlik K’dan çevrilmiş).
    /// </summary>
    public sealed class PredictiveAnalysisInput
    {
        public PredictiveInsightKind Kind { get; init; }

        /// <summary>monthly, quarterly, yearly</summary>
        public string Period { get; init; } = "monthly";

        public decimal TotalIncome { get; init; }

        public decimal TotalExpense { get; init; }

        public decimal? NetMarginPercent { get; init; }

        public int? HealthScore { get; init; }

        public int AnomalyCount { get; init; }

        public int? RiskPercent0To100 { get; init; }

        public int? BudgetUtilizationPercent { get; init; }

        public int CriticalRiskCount { get; init; }
    }
}
