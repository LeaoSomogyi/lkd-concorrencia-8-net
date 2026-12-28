using Lkd.Concorrencia.Api.Domain;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;

namespace Lkd.Concorrencia.Tests.Infrastructure;

/// <summary>
/// Transforma filtros, updates e ordenações no BSON que iria para o Mongo, sem servidor nenhum. O <c>RenderArgs</c> leva o
/// serializer do <see cref="Product"/> (com os atributos da classe) e o registro global, os mesmos que a coleção usa.
/// </summary>
public static class BsonRendering
{
    private static readonly RenderArgs<Product> Args =
        new(BsonSerializer.LookupSerializer<Product>(), BsonSerializer.SerializerRegistry);

    public static BsonDocument Render(this FilterDefinition<Product> filter) => filter.Render(Args);

    public static BsonDocument Render(this SortDefinition<Product> sort) => sort.Render(Args);

    public static BsonDocument Render(this UpdateDefinition<Product> update) => update.Render(Args).AsBsonDocument;

    public static BsonDocument Render(this IndexKeysDefinition<Product> keys) => keys.Render(Args);
}
