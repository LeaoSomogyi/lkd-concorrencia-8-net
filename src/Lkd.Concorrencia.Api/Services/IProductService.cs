using Lkd.Concorrencia.Api.Domain;
using Lkd.Concorrencia.Api.Dtos;
using Lkd.Concorrencia.Api.Paging;

namespace Lkd.Concorrencia.Api.Services;

/// <summary>
/// Regras do catálogo. Os erros saem como exceção de domínio: <see cref="ProductNotFoundException"/> (404),
/// <see cref="DuplicateSkuException"/> e <see cref="VersionConflictException"/> (409). Quem fala HTTP é o
/// <c>GlobalExceptionHandler</c>.
/// </summary>
public interface IProductService
{
    Task<PagedResponse<ProductResponse>> GetPageAsync(PageRequest request, CancellationToken cancellationToken = default);

    Task<ProductResponse> GetByIdAsync(string id, CancellationToken cancellationToken = default);

    Task<ProductResponse> CreateAsync(ProductRequest request, CancellationToken cancellationToken = default);

    Task<ProductResponse> UpdateAsync(string id, ProductUpdateRequest request, CancellationToken cancellationToken = default);

    Task DeleteAsync(string id, CancellationToken cancellationToken = default);
}
