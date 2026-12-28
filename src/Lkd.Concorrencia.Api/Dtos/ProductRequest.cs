using System.ComponentModel.DataAnnotations;
using Lkd.Concorrencia.Api.Validation;

namespace Lkd.Concorrencia.Api.Dtos;

/// <summary>
/// Corpo do POST em <c>/api/products</c>. Regras e mensagens são as do post #6, que explica cada uma. O PUT herda tudo
/// isto e acrescenta a <c>version</c>: ver <see cref="ProductUpdateRequest"/>.
/// </summary>
/// <remarks>
/// Tudo é anulável de propósito: num <c>decimal Price</c>, o campo ausente viraria 0 em silêncio e o <c>[Required]</c>
/// nunca falharia.
/// </remarks>
public class ProductRequest
{
    // [Required] já recusa null, "" e "   " (é o @NotBlank do Java; o @NotNull seria outro).
    [Required(ErrorMessage = "name is required")]
    [MaxLength(100, ErrorMessage = "name must have at most 100 characters")]
    public string? Name { get; init; }

    // [RegularExpression] ignora "" e exige casar com o texto INTEIRO: "" dá só o "required" e "   " dá as duas mensagens.
    [Required(ErrorMessage = "sku is required")]
    [RegularExpression("^[A-Z0-9-]{3,20}$", ErrorMessage = "sku must be 3 to 20 characters: A-Z, 0-9 or '-'")]
    public string? Sku { get; init; }

    // Java: @NotNull + @DecimalMin(value = "0", inclusive = false) + @Digits(integer = 6, fraction = 2).
    [Required(ErrorMessage = "price is required")]
    [Range(0d, double.MaxValue, MinimumIsExclusive = true, ErrorMessage = "price must be greater than 0")]
    [DecimalDigits(6, 2, ErrorMessage = "price must have at most 6 integer digits and 2 decimals")]
    public decimal? Price { get; init; }

    [Required(ErrorMessage = "stock is required")]
    [Range(0, 100000, ErrorMessage = "stock must be between 0 and 100000")]
    public int? Stock { get; init; }
}
