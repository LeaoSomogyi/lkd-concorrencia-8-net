namespace Lkd.Concorrencia.Api.Paging;

/// <summary>
/// A página pedida, já normalizada pelo <see cref="PageRequestParser"/>. Java: <c>Pageable</c>, pronto.
/// </summary>
/// <param name="Page">Começa em 0.</param>
/// <param name="Size">De 1 a 100.</param>
/// <param name="Sort">Só propriedades da lista branca, cada uma no máximo uma vez.</param>
public sealed record PageRequest(int Page, int Size, IReadOnlyList<SortOrder> Sort)
{
    /// <summary><c>long</c>: <c>page=2147483647</c> é uma entrada válida e estouraria um <c>int</c>.</summary>
    public long Offset => (long)Page * Size;
}

/// <summary>Java: <c>Sort.Order</c>.</summary>
public sealed record SortOrder(string Property, bool Descending = false);
