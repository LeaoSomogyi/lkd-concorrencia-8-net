using Lkd.Concorrencia.Api.Paging;

namespace Lkd.Concorrencia.Api.Dtos;

/// <summary>
/// O envelope das listagens, igual ao <c>PagedModel</c> do Spring Data:
/// <c>{ "content": [...], "page": { "size", "number", "totalElements", "totalPages" } }</c>.
/// </summary>
public sealed record PagedResponse<T>(IReadOnlyList<T> Content, PageMetadata Page);

public sealed record PageMetadata(int Size, int Number, long TotalElements, long TotalPages)
{
    public static PageMetadata From(PageRequest request, long totalElements) => new(
        request.Size,
        request.Page,
        totalElements,
        (totalElements + request.Size - 1) / request.Size); // teto da divisão; 0 quando não há elementos
}
