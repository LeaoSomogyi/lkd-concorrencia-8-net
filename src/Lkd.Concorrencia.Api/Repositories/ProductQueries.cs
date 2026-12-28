using Lkd.Concorrencia.Api.Domain;
using Lkd.Concorrencia.Api.Paging;
using MongoDB.Driver;

namespace Lkd.Concorrencia.Api.Repositories;

/// <summary>
/// Todas as consultas do catálogo, separadas de quem as executa: os testes transformam cada uma em BSON e conferem o que
/// iria para o Mongo, sem servidor nenhum.
/// </summary>
/// <remarks>O tema é do post #7.</remarks>
public static class ProductQueries
{
    private static readonly FilterDefinitionBuilder<Product> Filter = Builders<Product>.Filter;

    public static FilterDefinition<Product> ById(string id) => Filter.Eq(p => p.Id, id);

    /// <summary>A ordem pedida, com o desempate por <c>_id</c>.</summary>
    public static SortDefinition<Product> Sort(IReadOnlyList<SortOrder> sort) =>
        Builders<Product>.Sort.Combine(ProductSort.WithTieBreaker(sort).Select(order => order.Descending
            ? Builders<Product>.Sort.Descending(ProductSort.Fields[order.Property])
            : Builders<Product>.Sort.Ascending(ProductSort.Fields[order.Property])));

    /// <summary>
    /// Concorrência otimista: o que o <c>@Version</c> do Spring Data faz sozinho no <c>save()</c>. Só casa se o documento ainda
    /// estiver na versão que o cliente leu.
    /// </summary>
    /// <remarks>
    /// PEGADINHA: um documento dos posts #1 a #6 não tem <c>version</c>. Na leitura ela vira 0, mas o filtro
    /// <c>{ version: 0 }</c> não casa com campo ausente, e o PUT daria 409 para sempre.
    /// </remarks>
    public static FilterDefinition<Product> ByIdAndVersion(string id, long expectedVersion)
    {
        var version = Filter.Eq(p => p.Version, expectedVersion);
        if (expectedVersion == 0)
        {
            version |= Filter.Exists(p => p.Version, false);
        }

        return ById(id) & version;
    }

    public static UpdateDefinition<Product> Replace(ProductChanges changes, DateTime now) =>
        Builders<Product>.Update
            .Set(p => p.Name, changes.Name)
            .Set(p => p.Sku, changes.Sku)
            .Set(p => p.Price, changes.Price)
            .Set(p => p.Stock, changes.Stock)
            .Set(p => p.UpdatedAt, now)
            .Inc(p => p.Version, 1L);
}
