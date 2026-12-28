using System.Linq.Expressions;
using Lkd.Concorrencia.Api.Domain;

namespace Lkd.Concorrencia.Api.Paging;

/// <summary>
/// A lista branca do <c>sort</c>: nome público -> propriedade. O valor é uma EXPRESSÃO, então renomear a propriedade sem
/// ajustar aqui não compila, e o driver traduz <c>p.Id</c> para <c>_id</c> sozinho.
/// </summary>
/// <remarks>Sem lista branca, <c>?sort=qualquerCoisa</c> ordenaria por um campo inexistente, em silêncio.</remarks>
public static class ProductSort
{
    public const string Id = "id";

    public static IReadOnlyDictionary<string, Expression<Func<Product, object?>>> Fields { get; } =
        new Dictionary<string, Expression<Func<Product, object?>>>(StringComparer.Ordinal)
        {
            ["createdAt"] = p => p.CreatedAt,
            [Id] = p => p.Id,
            ["name"] = p => p.Name,
            ["price"] = p => p.Price,
            ["stock"] = p => p.Stock,
        };

    /// <summary>
    /// Desempate estável: sem um campo único no fim, produtos de mesmo preço podem se repetir ou sumir entre uma página e
    /// outra. O Spring também não faz isso sozinho.
    /// </summary>
    public static IEnumerable<SortOrder> WithTieBreaker(IReadOnlyList<SortOrder> sort) =>
        sort.Any(order => order.Property == Id) ? sort : sort.Append(new SortOrder(Id));
}
