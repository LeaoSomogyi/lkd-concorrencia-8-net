using Lkd.Concorrencia.Api.Domain;
using Lkd.Concorrencia.Api.Dtos;
using Lkd.Concorrencia.Api.Paging;
using Lkd.Concorrencia.Api.Repositories;

namespace Lkd.Concorrencia.Api.Services;

/// <summary>Regras do catálogo. <b>Scoped</b> (convenção da série para services no .NET).</summary>
/// <remarks>
/// <c>createdAt</c> e <c>updatedAt</c> saem do <see cref="TimeProvider"/>, o relógio injetável do .NET. Java:
/// <c>@CreatedDate</c> e <c>@LastModifiedDate</c> (post #7).
/// </remarks>
public sealed class ProductService(IProductRepository repository, TimeProvider timeProvider) : IProductService
{
    public async Task<PagedResponse<ProductResponse>> GetPageAsync(
        PageRequest request,
        CancellationToken cancellationToken = default)
    {
        var page = await repository.GetPageAsync(request, cancellationToken);
        return page.ToResponse();
    }

    public async Task<ProductResponse> GetByIdAsync(string id, CancellationToken cancellationToken = default)
    {
        var product = await repository.GetRequiredAsync(id, cancellationToken);
        return product.ToResponse();
    }

    // Os "!" do request, daqui para baixo: a validação já rodou, então nada é nulo de verdade.
    public async Task<ProductResponse> CreateAsync(ProductRequest request, CancellationToken cancellationToken = default)
    {
        var now = UtcNowMillis();

        var created = await repository.AddAsync(
            new Product
            {
                Name = request.Name!,
                Sku = request.Sku!,
                Price = request.Price!.Value,
                Stock = request.Stock!.Value,
                CreatedAt = now,
                UpdatedAt = now,
                Version = 0,
            },
            cancellationToken);

        return created.ToResponse();
    }

    /// <summary>
    /// Não lê antes de gravar: a versão é conferida pelo próprio update. Só quando nada casou é que uma leitura decide
    /// entre "não existe" (404) e "alguém alterou antes" (409).
    /// </summary>
    public async Task<ProductResponse> UpdateAsync(
        string id,
        ProductUpdateRequest request,
        CancellationToken cancellationToken = default)
    {
        var expectedVersion = request.Version!.Value;
        var changes = new ProductChanges(request.Name!, request.Sku!, request.Price!.Value, request.Stock!.Value);

        var updated = await repository.UpdateAsync(id, changes, expectedVersion, UtcNowMillis(), cancellationToken);
        if (updated is null)
        {
            await repository.GetRequiredAsync(id, cancellationToken);
            throw new VersionConflictException(id, expectedVersion);
        }

        return updated.ToResponse();
    }

    public async Task DeleteAsync(string id, CancellationToken cancellationToken = default)
    {
        if (!await repository.DeleteAsync(id, cancellationToken))
        {
            throw new ProductNotFoundException(id);
        }
    }

    /// <summary>
    /// O BSON date do Mongo guarda MILISSEGUNDOS. Truncamos aqui para que a resposta do POST
    /// seja idêntica à de um GET posterior (sem os 7 dígitos de ticks do .NET).
    /// </summary>
    private DateTime UtcNowMillis()
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        return now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMillisecond));
    }
}
