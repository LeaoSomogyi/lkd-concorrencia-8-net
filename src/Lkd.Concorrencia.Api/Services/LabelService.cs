using Lkd.Concorrencia.Api.Dtos;
using Lkd.Concorrencia.Api.Repositories;

namespace Lkd.Concorrencia.Api.Services;

/// <summary>Peça 6: busca o produto e manda imprimir. Quem limita é o <see cref="LabelPrinter"/>.</summary>
public sealed class LabelService(IProductRepository repository, LabelPrinter printer)
{
    public async Task<LabelResponse> PrintAsync(string id, CancellationToken cancellationToken = default)
    {
        var product = await repository.GetRequiredAsync(id, cancellationToken);
        var label = await printer.PrintAsync(cancellationToken);

        return new LabelResponse(id, product.Sku, label.Concurrent, label.WaitedMs);
    }
}
