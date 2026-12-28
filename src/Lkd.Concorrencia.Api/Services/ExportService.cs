using Lkd.Concorrencia.Api.Dtos;
using Lkd.Concorrencia.Api.Repositories;

namespace Lkd.Concorrencia.Api.Services;

/// <summary>
/// Peça 7: finge um relatório pesado. Não sabe que existe um limite: quem segura a porta é o rate limiter
/// (<c>[EnableRateLimiting]</c> no controller).
/// </summary>
public sealed class ExportService(IProductRepository repository, SimulatedLatency latency)
{
    private const int ExportMs = 1000;

    public async Task<ExportResponse> ExportAsync(CancellationToken cancellationToken = default)
    {
        var total = await repository.CountAsync(cancellationToken);
        await latency.WaitAsync(ExportMs, cancellationToken);

        return new ExportResponse(total);
    }
}
