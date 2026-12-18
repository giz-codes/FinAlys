using FinAlys.Models;

namespace FinAlys.Services
{
    public interface IAIService
    {
        /// <summary>
        /// Veritabanından türetilen özet rakamlara göre kural tabanlı finansal yorum üretir (harici LLM yok).
        /// </summary>
        string GetPredictiveAnalysis(PredictiveAnalysisInput data);

        /// <summary>Fiş satırları için kısa anomali açıklaması (IsAnomaly ve tutar).</summary>
        string GetAnomalyReason(decimal amountTL, string category);

        /// <summary>
        /// Son 6 aylık veriye göre kural tabanlı finansal analiz özeti üretir.
        /// </summary>
        Task<ProfessionalAIReviewResult> GetProfessionalAIReviewAsync(CancellationToken cancellationToken = default);
    }
}
