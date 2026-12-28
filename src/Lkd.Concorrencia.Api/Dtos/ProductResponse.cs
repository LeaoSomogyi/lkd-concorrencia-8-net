namespace Lkd.Concorrencia.Api.Dtos;

/// <summary>
/// Representação pública do produto, em camelCase e nesta ordem:
/// <c>{ "id", "name", "sku", "price", "stock", "createdAt", "updatedAt", "version" }</c>. Num documento dos posts
/// anteriores, <c>updatedAt</c> sai <c>null</c> e <c>version</c> sai 0.
/// </summary>
public sealed record ProductResponse(
    string Id,
    string Name,
    string Sku,
    decimal Price,
    int Stock,
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    long Version);
