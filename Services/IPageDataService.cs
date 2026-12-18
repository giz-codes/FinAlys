using FinAlys.Models.Dashboards;

namespace FinAlys.Services
{
    public interface IPageDataService
    {
        Task<IncomeSummaryDto> GetIncomeSummaryAsync(CancellationToken cancellationToken = default);
        Task<MonthlyExpenseSeriesDto> GetMonthlyExpensesAsync(int? year = null, CancellationToken cancellationToken = default);
        Task<VatStatusDto> GetVatStatusAsync(CancellationToken cancellationToken = default);
        Task<RiskScoreDto> GetRiskScoreAsync(CancellationToken cancellationToken = default);

        Task<string> GetIndexJsonAsync(CancellationToken cancellationToken = default);
        Task<string> GetGelirTablosuJsonAsync(CancellationToken cancellationToken = default);
        Task<string> GetNakitAkisiJsonAsync(CancellationToken cancellationToken = default);
        Task<string> GetButceVaryansJsonAsync(CancellationToken cancellationToken = default);
        Task<string> GetVergiUyumlulukJsonAsync(CancellationToken cancellationToken = default);
        Task<string> GetRiskAnaliziJsonAsync(CancellationToken cancellationToken = default);
        Task<string> GetFisAnaliziJsonAsync(CancellationToken cancellationToken = default);
    }
}
