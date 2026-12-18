namespace FinAlys.Models
{
    public sealed class ProfessionalAIReviewResult
    {
        public string PeriodLabel { get; init; } = string.Empty;
        public string NextMonthForecast { get; init; } = string.Empty;
        public string SavingsSuggestion { get; init; } = string.Empty;
        public int RiskScore0To100 { get; init; }
        public string FullText { get; init; } = string.Empty;
    }
}

