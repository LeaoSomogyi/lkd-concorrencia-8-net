using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Lkd.Concorrencia.Api.Domain;
using Lkd.Concorrencia.Api.Dtos;
using Lkd.Concorrencia.Api.Paging;
using Lkd.Concorrencia.Api.Services;
using Lkd.Concorrencia.Api.Web;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Lkd.Concorrencia.Api.Controllers;

/// <summary>
/// O catálogo. Nenhum <c>try/catch</c> aqui: cada erro nasce no lugar certo e vira ProblemDetails no caminho de volta
/// (post #6).
/// </summary>
/// <remarks>
/// O parâmetro <see cref="CancellationToken"/> de cada action é o <c>HttpContext.RequestAborted</c>: o MVC o preenche sozinho, e
/// ele cancela quando o cliente fecha a conexão. Só funciona se for repassado até o fim.
/// </remarks>
[ApiController]
[Route("api/products")]
public sealed class ProductsController(
    IProductService productService,
    AvailabilityService availabilityService,
    QuoteService quoteService,
    LabelService labelService,
    ExportService exportService) : ControllerBase
{
    private const string PageDescription = "Página, a partir de 0. Inválida ou negativa: 0.";
    private const string SizeDescription = "Itens por página, até 100. Inválido ou menor que 1: 20.";
    private const string SortDescription =
        "Campo e direção, como price,desc. Pode repetir. Campos: createdAt, id, name, price, stock. Padrão: id.";

    /// <summary>
    /// Java: um único parâmetro <c>Pageable</c>. Aqui são três textos, que o <see cref="PageRequestParser"/> interpreta.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<PagedResponse<ProductResponse>>(StatusCodes.Status200OK)]
    [ProducesValidationProblem]
    public async Task<ActionResult<PagedResponse<ProductResponse>>> GetPage(
        [FromQuery, Description(PageDescription)] string? page,
        [FromQuery, Description(SizeDescription)] string? size,
        [FromQuery, Description(SortDescription)] string?[]? sort,
        CancellationToken cancellationToken)
    {
        var request = PageRequestParser.Parse(page, size, sort);
        return Ok(await productService.GetPageAsync(request, cancellationToken));
    }

    [HttpGet("{id}")]
    [ProducesResponseType<ProductResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProductResponse>> GetById(string id, CancellationToken cancellationToken) =>
        Ok(await productService.GetByIdAsync(id, cancellationToken));

    [HttpPost]
    [RequireApiKey]
    [ProducesResponseType<ProductResponse>(StatusCodes.Status201Created)]
    [ProducesValidationProblem]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    [ProducesProblem(StatusCodes.Status415UnsupportedMediaType)]
    public async Task<ActionResult<ProductResponse>> Create(
        [FromBody] ProductRequest request,
        CancellationToken cancellationToken)
    {
        var created = await productService.CreateAsync(request, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    /// <summary>Só grava se a <c>version</c> do corpo ainda for a atual.</summary>
    [HttpPut("{id}")]
    [RequireApiKey]
    [ProducesResponseType<ProductResponse>(StatusCodes.Status200OK)]
    [ProducesValidationProblem]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    [ProducesProblem(StatusCodes.Status415UnsupportedMediaType)]
    public async Task<ActionResult<ProductResponse>> Update(
        string id,
        [FromBody] ProductUpdateRequest request,
        CancellationToken cancellationToken) =>
        Ok(await productService.UpdateAsync(id, request, cancellationToken));

    [HttpDelete("{id}")]
    [RequireApiKey]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(string id, CancellationToken cancellationToken)
    {
        await productService.DeleteAsync(id, cancellationToken);
        return NoContent();
    }

    // --- O tema deste post --------------------------------------------------------------------------------

    /// <summary>Peça 2: a espera que não prende uma thread.</summary>
    [HttpGet("{id}/availability")]
    [EndpointSummary("Consulta o estoque num serviço simulado (200 ms de espera)")]
    [ProducesResponseType<AvailabilityResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AvailabilityResponse>> GetAvailability(string id, CancellationToken cancellationToken) =>
        Ok(await availabilityService.CheckAsync(id, cancellationToken));

    /// <summary>Peças 3, 4 e 5: fan-out, contexto e prazo.</summary>
    /// <remarks>Os parâmetros são anuláveis para <c>?mode=</c> e <c>?slow=</c> vazios valerem como ausentes.</remarks>
    [HttpGet("{id}/quote")]
    [EndpointSummary("Cota o preço em três fornecedores simulados")]
    [ProducesResponseType<QuoteResponse>(StatusCodes.Status200OK)]
    [ProducesValidationProblem]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<QuoteResponse>> GetQuote(
        string id,
        [FromQuery, Description("parallel (padrão): os três juntos, com prazo de 500 ms. sequential: um depois do outro, sem prazo.")]
        [RegularExpression(QuoteMode.Pattern, ErrorMessage = QuoteMode.PatternMessage)]
        string? mode,
        [FromQuery, Description("true: o fornecedor beta demora 3 segundos. Padrão: false.")] bool? slow,
        CancellationToken cancellationToken) =>
        Ok(await quoteService.QuoteAsync(id, mode, slow ?? false, cancellationToken));

    /// <summary>Peça 6: no máximo 2 por vez, e o resto espera.</summary>
    [HttpPost("{id}/labels")]
    [RequireApiKey]
    [EndpointSummary("Imprime a etiqueta do produto (no máximo 2 por vez; o resto espera)")]
    [ProducesResponseType<LabelResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<LabelResponse>> PrintLabel(string id, CancellationToken cancellationToken) =>
        Ok(await labelService.PrintAsync(id, cancellationToken));

    /// <summary>Peça 7: 2 rodando, 2 na fila, e 503 para o resto. A regra está no <see cref="ExportLimiter"/>.</summary>
    /// <remarks>Rota literal: o roteamento a prefere ao <c>{id}</c>, seja qual for a ordem dos métodos.</remarks>
    [HttpGet("export")]
    [EnableRateLimiting(ExportLimiter.PolicyName)]
    [EndpointSummary("Exporta o catálogo (2 por vez, 2 na fila; acima disso, 503 com Retry-After)")]
    [ProducesResponseType<ExportResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<ExportResponse>> Export(CancellationToken cancellationToken) =>
        Ok(await exportService.ExportAsync(cancellationToken));
}
