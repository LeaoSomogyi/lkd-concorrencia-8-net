using Lkd.Concorrencia.Api.Domain;

namespace Lkd.Concorrencia.Api.Repositories;

public static class ProductRepositoryExtensions
{
    /// <summary>O produto, ou o 404. Todos os services deste post começam por aqui.</summary>
    /// <exception cref="ProductNotFoundException">O produto não existe.</exception>
    public static async Task<Product> GetRequiredAsync(
        this IProductRepository repository,
        string id,
        CancellationToken cancellationToken = default) =>
        await repository.GetByIdAsync(id, cancellationToken) ?? throw new ProductNotFoundException(id);
}
