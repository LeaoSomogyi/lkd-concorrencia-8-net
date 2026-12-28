namespace Lkd.Concorrencia.Api.Paging;

/// <summary>Uma página já lida do banco. Java: <c>Page&lt;T&gt;</c>, pronto.</summary>
public sealed record Page<T>(IReadOnlyList<T> Content, PageRequest Request, long TotalElements);

public static class PageTotals
{
    /// <summary>
    /// O total, contando no banco só quando preciso: se a página veio incompleta, ela é a última e o total sai da conta.
    /// Java: <c>PageableExecutionUtils.getPage</c>, pronto.
    /// </summary>
    public static async Task<long> ResolveAsync(PageRequest request, int contentCount, Func<Task<long>> countAsync)
    {
        var isPartialPage = contentCount < request.Size;

        // Página vazia além do fim (offset > 0) não diz nada sobre o total: aí conta.
        return isPartialPage && (request.Offset == 0 || contentCount > 0)
            ? request.Offset + contentCount
            : await countAsync();
    }
}
