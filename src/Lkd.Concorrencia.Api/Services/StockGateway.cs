using Lkd.Concorrencia.Api.Domain;

namespace Lkd.Concorrencia.Api.Services;

/// <summary>O "serviço de estoque": SIMULADO dentro do processo, são só 200 ms de espera. Singleton.</summary>
public sealed class StockGateway(SimulatedLatency latency)
{
    private const int DelayMs = 200;

    public async Task<int> GetStockAsync(Product product, CancellationToken cancellationToken = default)
    {
        await latency.WaitAsync(DelayMs, cancellationToken);
        return product.Stock;
    }
}
