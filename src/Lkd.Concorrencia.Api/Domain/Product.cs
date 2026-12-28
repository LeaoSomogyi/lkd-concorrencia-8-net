using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace Lkd.Concorrencia.Api.Domain;

/// <summary>
/// Entidade persistida na coleção <c>products</c> do banco <c>lkd</c>. O documento é IDÊNTICO ao do repo Java
/// (lkd-concorrencia-8-java), inclusive na ordem dos campos, que aqui é a ordem das propriedades:
/// <c>{ _id: ObjectId, name, sku, price: decimal128, stock: int32, createdAt: date, updatedAt: date, version: int64 }</c>.
/// </summary>
/// <remarks>
/// <see cref="BsonIgnoreExtraElementsAttribute"/> deixa o .NET tolerar campos extras
/// (ex.: o <c>_class</c> que o Spring Data grava por padrão).
/// </remarks>
[BsonIgnoreExtraElements]
public sealed class Product
{
    [BsonId]
    [BsonRepresentation(BsonType.ObjectId)]
    public string? Id { get; set; }

    [BsonElement("name")]
    public string Name { get; set; } = string.Empty;

    [BsonElement("sku")]
    public string Sku { get; set; } = string.Empty;

    /// <summary>
    /// decimal128 no Mongo: compara e soma como número e guarda a ESCALA (<c>199.90</c> volta como <c>199.90</c>).
    /// O atributo fica explícito para o formato não depender da versão do driver (post #7).
    /// </summary>
    [BsonElement("price")]
    [BsonRepresentation(BsonType.Decimal128)]
    public decimal Price { get; set; }

    [BsonElement("stock")]
    public int Stock { get; set; }

    /// <summary>Java: <c>@CreatedDate</c>. Aqui quem preenche é o <c>ProductService</c>.</summary>
    [BsonElement("createdAt")]
    [BsonDateTimeOptions(Kind = DateTimeKind.Utc)]
    public DateTime CreatedAt { get; set; }

    /// <summary>
    /// Java: <c>@LastModifiedDate</c>. Anulável por causa dos documentos dos posts #1 a #6, que não têm o campo.
    /// </summary>
    [BsonElement("updatedAt")]
    [BsonDateTimeOptions(Kind = DateTimeKind.Utc)]
    public DateTime? UpdatedAt { get; set; }

    /// <summary>
    /// Concorrência otimista. Java: <c>@Version Long version</c>, que o <c>save()</c> confere e incrementa sozinho. Aqui
    /// é um campo comum: quem confere e incrementa é o <c>MongoProductRepository</c>.
    /// </summary>
    /// <remarks>
    /// <para><c>long</c> e não <c>int</c>: o <c>@Version</c> do Java grava int64, e o tipo no banco tem de ser o mesmo.</para>
    /// <para>
    /// O <c>[BsonDefaultValue]</c> vale só na LEITURA de documento antigo, sem o campo. A gravação sempre escreve a
    /// versão, e o FILTRO <c>version == 0</c> não casa com campo ausente: ver <c>ProductQueries.ByIdAndVersion</c>.
    /// </para>
    /// </remarks>
    [BsonElement("version")]
    [BsonDefaultValue(0L)]
    public long Version { get; set; }
}
