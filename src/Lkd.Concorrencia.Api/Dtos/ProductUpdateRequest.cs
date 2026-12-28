using System.ComponentModel.DataAnnotations;

namespace Lkd.Concorrencia.Api.Dtos;

/// <summary>
/// Corpo do PUT. As mesmas regras do <see cref="ProductRequest"/> (herdadas, com os atributos) mais a
/// <c>version</c> que o cliente leu. No Java são dois records com as regras repetidas: record não herda.
/// </summary>
public sealed class ProductUpdateRequest : ProductRequest
{
    [Required(ErrorMessage = "version is required")]
    [Range(0d, double.MaxValue, ErrorMessage = "version must be greater than or equal to 0")]
    public long? Version { get; init; }
}
