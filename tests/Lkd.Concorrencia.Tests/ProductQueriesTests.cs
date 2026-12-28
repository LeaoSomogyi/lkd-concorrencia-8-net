using Lkd.Concorrencia.Api.Domain;
using Lkd.Concorrencia.Api.Paging;
using Lkd.Concorrencia.Api.Repositories;
using Lkd.Concorrencia.Tests.Infrastructure;
using MongoDB.Bson;

namespace Lkd.Concorrencia.Tests;

/// <summary>
/// O que cada consulta vira no Mongo. Nenhum servidor: o driver sabe transformar filtro, update e ordenação em BSON sem
/// conectar.
/// </summary>
public sealed class ProductQueriesTests
{
    private const string Id = "665f1f77bcf86cd799439011";

    private static readonly DateTime Now = new(2026, 12, 25, 12, 0, 0, 123, DateTimeKind.Utc);

    // --- Ordenação ---------------------------------------------------------------------------

    [Theory]
    [InlineData("price,desc", """{ "price" : -1, "_id" : 1 }""")]             // desempate acrescentado
    [InlineData("stock,name", """{ "stock" : 1, "name" : 1, "_id" : 1 }""")]
    [InlineData("id,desc", """{ "_id" : -1 }""")]                             // id -> _id, sem desempate repetido
    [InlineData("id,price", """{ "_id" : 1, "price" : 1 }""")]
    [InlineData("createdAt", """{ "createdAt" : 1, "_id" : 1 }""")]
    [InlineData(null, """{ "_id" : 1 }""")]
    public void Sort_uses_bson_names_and_a_stable_tie_breaker(string? sort, string expected)
    {
        var request = PageRequestParser.Parse(null, null, [sort]);

        Assert.Equal(BsonDocument.Parse(expected), ProductQueries.Sort(request.Sort).Render());
    }

    // --- Concorrência otimista ---------------------------------------------------------------

    [Fact]
    public void Update_filter_checks_the_version() =>
        Assert.Equal(
            new BsonDocument { { "_id", ObjectId.Parse(Id) }, { "version", 3L } },
            ProductQueries.ByIdAndVersion(Id, 3).Render());

    /// <summary>Documento dos posts #1 a #6: <c>{ version: 0 }</c> não casa com campo ausente.</summary>
    [Fact]
    public void Update_filter_for_version_0_also_matches_documents_without_the_field()
    {
        var expected = new BsonDocument
        {
            { "_id", ObjectId.Parse(Id) },
            {
                "$or", new BsonArray
                {
                    new BsonDocument("version", 0L),
                    new BsonDocument("version", new BsonDocument("$exists", false)),
                }
            },
        };
        Assert.Equal(expected, ProductQueries.ByIdAndVersion(Id, 0).Render());
    }

    [Fact]
    public void Update_sets_the_fields_and_increments_the_version()
    {
        var update = ProductQueries.Replace(new ProductChanges("Teclado", "KB-001", 199.90m, 10), Now).Render();

        var expected = new BsonDocument
        {
            {
                "$set", new BsonDocument
                {
                    { "name", "Teclado" },
                    { "sku", "KB-001" },
                    { "price", new BsonDecimal128(199.90m) },
                    { "stock", 10 },
                    { "updatedAt", Now },
                }
            },
            { "$inc", new BsonDocument("version", 1L) },
        };
        Assert.Equal(expected, update);
        AssertVersionIsInt64(update);
    }

    // Um $inc com int32 num campo ausente criaria um int32, e o @Version do Java grava int64.
    private static void AssertVersionIsInt64(BsonDocument update) =>
        Assert.Equal(BsonType.Int64, update["$inc"]["version"].BsonType);
}
