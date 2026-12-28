using Lkd.Concorrencia.Api.Domain;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;

namespace Lkd.Concorrencia.Tests;

/// <summary>O documento gravado: mesmos nomes, tipos e ordem do repo Java. E a leitura dos documentos antigos.</summary>
public sealed class ProductDocumentTests
{
    private static readonly DateTime Now = new(2026, 12, 25, 12, 0, 0, 123, DateTimeKind.Utc);

    [Fact]
    public void Document_has_the_fields_of_the_series_in_order()
    {
        var document = new Product
        {
            Id = "665f1f77bcf86cd799439011",
            Name = "Teclado",
            Sku = "KB-001",
            Price = 199.90m,
            Stock = 10,
            CreatedAt = Now,
            UpdatedAt = Now,
        }.ToBsonDocument();

        Assert.Equal(
            "_id: ObjectId, name: String, sku: String, price: Decimal128, stock: Int32, "
            + "createdAt: DateTime, updatedAt: DateTime, "
            + "version: Int64", // gravado mesmo valendo 0: o [BsonDefaultValue] só age na leitura
            string.Join(", ", document.Elements.Select(element => $"{element.Name}: {element.Value.BsonType}")));
        Assert.Equal("199.90", document["price"].AsDecimal128.ToString());
    }

    /// <summary>Um documento dos posts #1 a #6, com o <c>_class</c> que o Spring Data gravaria por padrão.</summary>
    [Fact]
    public void Old_document_without_version_and_updatedAt_is_readable()
    {
        var product = BsonSerializer.Deserialize<Product>(new BsonDocument
        {
            { "_id", ObjectId.Parse("665f1f77bcf86cd799439011") },
            { "name", "Teclado" },
            { "sku", "KB-001" },
            { "price", new BsonDecimal128(199.90m) },
            { "stock", 10 },
            { "createdAt", Now },
            { "_class", "br.com.leaosomogyi.lkd.Product" },
        });

        Assert.Equal(0, product.Version);
        Assert.Null(product.UpdatedAt);
        Assert.Equal(Now, product.CreatedAt);
        Assert.Equal(DateTimeKind.Utc, product.CreatedAt.Kind); // sem isso o JSON sairia sem o "Z"
    }
}
