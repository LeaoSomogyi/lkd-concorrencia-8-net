using System.Net;
using System.Net.Http.Json;
using Lkd.Concorrencia.Tests.Infrastructure;
using static Lkd.Concorrencia.Tests.Infrastructure.ProblemAssertions;

namespace Lkd.Concorrencia.Tests;

/// <summary>
/// Peças 3, 4 e 5 pela porta da frente: fan-out, contexto e prazo. As esperas são 100, 150 e 200 ms: em paralelo dá uns 200, em
/// sequência uns 450. As faixas são largas de propósito: a máquina do CI oscila.
/// </summary>
public sealed class QuoteTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Parallel_takes_about_the_slowest_supplier()
    {
        var client = factory.CreateClientWithKey();
        var product = await client.CreateProductAsync("QUOTE-PAR");
        await QuoteAsync(client, product.Id); // aquece o caminho antes de medir

        var quote = await QuoteAsync(client, product.Id);

        Assert.Equal(product.Id, quote.ProductId);
        Assert.Equal("parallel", quote.Mode);
        Assert.True(quote.Complete);
        Assert.InRange(quote.ElapsedMs, 190, 439);
        Assert.Equal(new BestOfferDto("gama", 185.91m), quote.BestOffer);
        AssertOffers(quote, ("alfa", 199.90m), ("beta", 193.90m), ("gama", 185.91m));
    }

    [Fact]
    public async Task Sequential_takes_the_sum()
    {
        var client = factory.CreateClientWithKey();
        var product = await client.CreateProductAsync("QUOTE-SEQ");

        var quote = await QuoteAsync(client, product.Id, "?mode=sequential");

        Assert.Equal("sequential", quote.Mode);
        Assert.True(quote.Complete);
        Assert.True(quote.ElapsedMs >= 440, $"{quote.ElapsedMs} ms");
        AssertOffers(quote, ("alfa", 199.90m), ("beta", 193.90m), ("gama", 185.91m));
    }

    /// <summary>0,50 x 0,97 = 0,485 e 0,50 x 0,93 = 0,465: metade para o par, como o <c>HALF_EVEN</c> do Java.</summary>
    [Fact]
    public async Task Prices_are_rounded_half_to_even()
    {
        var client = factory.CreateClientWithKey();
        var product = await client.CreateProductAsync("QUOTE-ROUND", price: 0.5m);

        var raw = await client.GetStringAsync($"/api/products/{product.Id}/quote");

        // O texto, e não o valor: a ESCALA (0.50, não 0.5) faz parte do contrato.
        Assert.Contains("\"bestOffer\":{\"supplier\":\"gama\",\"price\":0.46}", raw);
        Assert.Contains("\"supplier\":\"alfa\",\"status\":\"OK\",\"price\":0.50,", raw);
        Assert.Contains("\"supplier\":\"beta\",\"status\":\"OK\",\"price\":0.48,", raw);
    }

    [Theory]
    [InlineData("?mode=")]
    [InlineData("?mode=parallel&slow=")]
    [InlineData("?slow=false")]
    public async Task Absent_or_empty_parameters_use_the_defaults(string query)
    {
        var client = factory.CreateClientWithKey();
        var product = await client.CreateProductAsync($"QUOTE-DEF-{query.Length}");

        var quote = await QuoteAsync(client, product.Id, query);

        Assert.Equal("parallel", quote.Mode);
        Assert.Equal(3, quote.Offers.Length);
    }

    /// <summary>O produto nem existe: a validação vem antes da busca, e a resposta é 400, não 404.</summary>
    [Theory]
    [InlineData("turbo")]
    [InlineData("PARALLEL")]
    [InlineData("parallel,sequential")]
    public async Task Invalid_mode_returns_400(string mode) =>
        await AssertValidationProblem(
            await factory.CreateClient().GetAsync($"/api/products/000000000000000000000000/quote?mode={mode}"),
            """{"mode":["mode must be one of: parallel, sequential"]}""");

    [Fact]
    public async Task Invalid_slow_returns_400() =>
        await AssertProblem(
            await factory.CreateClient().GetAsync("/api/products/000000000000000000000000/quote?slow=talvez"),
            HttpStatusCode.BadRequest,
            ValidationTitle);

    // --- Peça 4: contexto ----------------------------------------------------------------------------------

    /// <summary>O <c>SupplierGateway</c> não recebe o id por parâmetro: lê do <c>AsyncLocal</c>.</summary>
    [Theory]
    [InlineData("parallel")]
    [InlineData("sequential")]
    public async Task Correlation_id_reaches_every_supplier(string mode)
    {
        var client = factory.CreateClientWithKey();
        var product = await client.CreateProductAsync($"QUOTE-CTX-{mode[..3].ToUpperInvariant()}");
        client.DefaultRequestHeaders.Add("X-Correlation-Id", "test-ctx");

        var quote = await QuoteAsync(client, product.Id, $"?mode={mode}");

        Assert.Equal(new[] { "test-ctx", "test-ctx", "test-ctx" }, quote.Offers.Select(offer => offer.CorrelationId));
    }

    [Fact]
    public async Task Simultaneous_requests_do_not_mix_their_correlation_ids()
    {
        var client = factory.CreateClientWithKey();
        var product = await client.CreateProductAsync("QUOTE-CTX-MIX");

        await Task.WhenAll(Enumerable.Range(0, 10).Select(async i =>
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/products/{product.Id}/quote");
            request.Headers.Add("X-Correlation-Id", $"req-{i}");

            var response = await client.SendAsync(request);

            var quote = (await response.Content.ReadFromJsonAsync<QuoteDto>())!;
            Assert.All(quote.Offers, offer => Assert.Equal($"req-{i}", offer.CorrelationId));
        }));
    }

    // --- Peça 5: prazo -------------------------------------------------------------------------------------

    [Fact]
    public async Task Slow_supplier_is_cancelled_and_the_answer_is_partial()
    {
        var client = factory.CreateClientWithKey();
        var product = await client.CreateProductAsync("QUOTE-SLOW");
        var before = await CountersAsync(client);

        var response = await client.GetAsync($"/api/products/{product.Id}/quote?slow=true");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode); // resposta parcial é decisão de negócio, não erro
        Assert.Contains(
            """{"supplier":"beta","status":"TIMEOUT","price":null,"correlationId":null}""",
            await response.Content.ReadAsStringAsync());

        var quote = (await response.Content.ReadFromJsonAsync<QuoteDto>())!;
        Assert.False(quote.Complete);
        Assert.Equal(new[] { "OK", "TIMEOUT", "OK" }, quote.Offers.Select(offer => offer.Status));
        Assert.Equal("gama", quote.BestOffer?.Supplier);
        Assert.InRange(quote.ElapsedMs, 480, 2500); // o prazo, e não os 3000 ms do beta

        // O Task.WhenAll só volta quando TODAS terminaram, inclusive a cancelada: não precisa esperar o contador.
        Assert.Equal(
            new CountersDto(before.Started + 3, before.Completed + 2, before.Cancelled + 1),
            await CountersAsync(client));
    }

    private static async Task<QuoteDto> QuoteAsync(HttpClient client, string id, string query = "") =>
        (await client.GetFromJsonAsync<QuoteDto>($"/api/products/{id}/quote{query}"))!;

    private static async Task<CountersDto> CountersAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<CountersDto>("/api/concurrency/counters"))!;

    private static void AssertOffers(QuoteDto quote, params (string Supplier, decimal Price)[] expected)
    {
        Assert.All(quote.Offers, offer => Assert.Equal("OK", offer.Status));
        Assert.Equal(expected, quote.Offers.Select(offer => (offer.Supplier, offer.Price!.Value)));
    }
}
