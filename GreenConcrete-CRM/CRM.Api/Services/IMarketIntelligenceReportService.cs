using CRM.Shared.DTOs;

namespace CRM.Api.Services;

public interface IMarketIntelligenceReportService
{
    Task<MarketIntelligenceReportDto> GetReportDataAsync(int? year = null);
    Task<byte[]> GeneratePdfAsync(int? year = null);
}
