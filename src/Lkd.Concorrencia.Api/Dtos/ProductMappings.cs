using Lkd.Concorrencia.Api.Domain;
using Lkd.Concorrencia.Api.Paging;

namespace Lkd.Concorrencia.Api.Dtos;

/// <summary>Mapeamento entidade -> DTO, à mão de propósito: mapeadores são o tema do post #4.</summary>
public static class ProductMappings
{
    public static ProductResponse ToResponse(this Product product) => new(
        product.Id ?? string.Empty,
        product.Name,
        product.Sku,
        product.Price,
        product.Stock,
        product.CreatedAt,
        product.UpdatedAt,
        product.Version);

    public static PagedResponse<ProductResponse> ToResponse(this Page<Product> page) => new(
        page.Content.Select(product => product.ToResponse()).ToList(),
        PageMetadata.From(page.Request, page.TotalElements));
}
