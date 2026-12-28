using System.Globalization;
using System.Net.Http.Headers;
using System.Text;

namespace Lkd.Concorrencia.Tests.Infrastructure;

// DTOs do lado do "cliente", independentes dos DTOs da API: os testes validam o CONTRATO JSON, não a classe C#.

public sealed record ProductDto(
    string Id,
    string Name,
    string Sku,
    decimal Price,
    int Stock,
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    long Version);

public sealed record PageDto(ProductDto[] Content, PageInfoDto Page);

public sealed record PageInfoDto(int Size, int Number, long TotalElements, long TotalPages);

public sealed record QuoteDto(
    string ProductId,
    string Mode,
    bool Complete,
    long ElapsedMs,
    BestOfferDto? BestOffer,
    OfferDto[] Offers);

public sealed record BestOfferDto(string Supplier, decimal Price);

public sealed record OfferDto(string Supplier, string Status, decimal? Price, string? CorrelationId);

public sealed record LabelDto(string ProductId, string Sku, int Concurrent, long WaitedMs);

public sealed record ThreadsDto(string Stack, string Mode, ThreadDto Before, ThreadDto After, bool SameThread);

public sealed record ThreadDto(int ThreadId, bool Virtual, string? Carrier);

public sealed record CountersDto(long Started, long Completed, long Cancelled);

public sealed record HealthDto(string Status, string Stack);

public static class TestJson
{
    /// <summary>Corpo CRU (o teste controla cada byte: campo ausente, JSON quebrado, 199.900).</summary>
    public static StringContent Body(string body, string contentType = "application/json")
    {
        var content = new StringContent(body, Encoding.UTF8);
        content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        return content;
    }

    public static StringContent Product(string sku, string name = "Teclado", decimal price = 199.90m, int stock = 10) =>
        Body(string.Create(
            CultureInfo.InvariantCulture,
            $$"""{"name":"{{name}}","sku":"{{sku}}","price":{{price}},"stock":{{stock}}}"""));

    public static StringContent Update(
        string sku,
        long version,
        string name = "Teclado",
        decimal price = 199.90m,
        int stock = 10) =>
        Body(string.Create(
            CultureInfo.InvariantCulture,
            $$"""{"name":"{{name}}","sku":"{{sku}}","price":{{price}},"stock":{{stock}},"version":{{version}}}"""));
}
