namespace FinAlys.Models.Dashboards
{
    /// <summary>Gelir/gider özeti ve son dönem trend (bin TL).</summary>
    public sealed record IncomeSummaryDto(
        IReadOnlyList<string> TrendLabels,
        IReadOnlyList<decimal> TrendIncomeK,
        IReadOnlyList<decimal> TrendExpenseK,
        IReadOnlyList<int> LiquidityRatio,
        decimal YearToDateIncome,
        decimal YearToDateExpense,
        decimal NetMarginPercent);

    /// <summary>Seçilen yıl için aylık gelir/gider serisi (grafikler, K ₺).</summary>
    public sealed record MonthlyExpenseSeriesDto(
        int Year,
        IReadOnlyList<string> MonthLabels,
        IReadOnlyList<decimal> IncomeThousands,
        IReadOnlyList<decimal> ExpenseThousands);

    /// <summary>Vergi yükümlülükleri ve uyumluluk özeti.</summary>
    public sealed record VatStatusDto(
        decimal TotalAccrued,
        decimal TotalPaid,
        decimal Outstanding,
        int ComplianceScore0To100,
        string? NextDueLabel);

    /// <summary>Risk skoru ve anomali sinyalleri.</summary>
    public sealed record RiskScoreDto(
        int RiskPercent0To100,
        int AnomalyCount,
        int TotalExpenseCount,
        int CriticalSignals);
}
