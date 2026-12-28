using Lkd.Concorrencia.Api.Dtos;
using Lkd.Concorrencia.Api.Web;

namespace Lkd.Concorrencia.Api.Services;

/// <summary>Um fornecedor de mentira: o nome, quanto demora e quanto cobra em relação ao preço do produto.</summary>
public sealed record Supplier(string Name, int DelayMs, int SlowDelayMs, decimal PriceFactor)
{
    /// <summary>A ordem daqui é a ordem das ofertas na resposta.</summary>
    public static IReadOnlyList<Supplier> All { get; } =
    [
        new("alfa", DelayMs: 100, SlowDelayMs: 100, PriceFactor: 1.00m),
        new("beta", DelayMs: 150, SlowDelayMs: 3000, PriceFactor: 0.97m), // o que atrasa com ?slow=true
        new("gama", DelayMs: 200, SlowDelayMs: 200, PriceFactor: 0.93m),
    ];
}

/// <summary>
/// A chamada a UM fornecedor, SIMULADA dentro do processo: é só uma espera. O repo não faz chamada de rede (HTTP clients são o
/// tema do post #16). Singleton.
/// </summary>
public sealed class SupplierGateway(SimulatedLatency latency, SupplierCounters counters, ILogger<SupplierGateway> logger)
{
    public async Task<SupplierOffer> AskAsync(
        Supplier supplier,
        decimal basePrice,
        bool slow,
        CancellationToken cancellationToken = default)
    {
        counters.Started();
        try
        {
            await latency.WaitAsync(slow ? supplier.SlowDelayMs : supplier.DelayMs, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // Prazo ou cliente que desistiu? Aqui não dá para saber, e não importa: quem chamou decide.
            counters.Cancelled();
            logger.LogDebug("Fornecedor {Supplier} cancelado", supplier.Name);
            throw;
        }

        counters.Completed();

        // Peça 4: ninguém passou o correlation id para cá. No log ele também aparece sozinho (logging scope).
        logger.LogDebug("Fornecedor {Supplier} respondeu", supplier.Name);

        return new SupplierOffer(
            supplier.Name,
            SupplierOffer.Ok,
            Math.Round(basePrice * supplier.PriceFactor, 2), // metade para o par, como o HALF_EVEN do Java
            CorrelationContext.Current);
    }
}
