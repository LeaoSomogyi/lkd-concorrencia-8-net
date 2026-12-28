using Lkd.Concorrencia.Api.Dtos;
using Lkd.Concorrencia.Api.Repositories;

namespace Lkd.Concorrencia.Api.Services;

/// <summary>
/// Peça 2, o alvo do k6: uma ida ao Mongo e 200 ms esperando outro serviço. Nenhuma das duas esperas prende uma thread,
/// porque TODA a cadeia é <c>await</c>, do controller ao driver.
/// </summary>
/// <remarks>Java: o mesmo código sem <c>async</c> nem <c>await</c>. Quem se solta é a virtual thread.</remarks>
public sealed class AvailabilityService(IProductRepository repository, StockGateway stockGateway)
{
    public async Task<AvailabilityResponse> CheckAsync(string id, CancellationToken cancellationToken = default)
    {
        var product = await repository.GetRequiredAsync(id, cancellationToken);
        var stock = await stockGateway.GetStockAsync(product, cancellationToken);

        return new AvailabilityResponse(id, stock > 0, stock);
    }
}
