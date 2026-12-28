using System.Net;
using Lkd.Concorrencia.Tests.Infrastructure;
using static Lkd.Concorrencia.Tests.Infrastructure.ProblemAssertions;

namespace Lkd.Concorrencia.Tests;

/// <summary>Peça 2: a espera de 200 ms do "serviço de estoque".</summary>
public sealed class AvailabilityTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Theory]
    [InlineData("AVAILABLE-1", 9, "true")]
    [InlineData("AVAILABLE-2", 0, "false")]
    public async Task Availability_follows_the_stock(string sku, int stock, string available)
    {
        var client = factory.CreateClientWithKey();
        var product = await client.CreateProductAsync(sku, stock: stock);

        var raw = await client.GetStringAsync($"/api/products/{product.Id}/availability");

        // Campos e ordem do contrato.
        Assert.Equal($$"""{"productId":"{{product.Id}}","available":{{available}},"stock":{{stock}}}""", raw);
    }

    [Fact]
    public async Task Unknown_product_returns_404() =>
        await AssertProblem(
            await factory.CreateClient().GetAsync("/api/products/000000000000000000000000/availability"),
            HttpStatusCode.NotFound,
            "Product not found");

    /// <summary>O limite da peça 7 é só do <c>export</c>: aqui 6 ao mesmo tempo passam todas.</summary>
    [Fact]
    public async Task Simultaneous_requests_are_not_limited()
    {
        var client = factory.CreateClientWithKey();
        var product = await client.CreateProductAsync("AVAILABLE-3");

        var responses = await Task.WhenAll(Enumerable.Range(0, 6)
            .Select(_ => client.GetAsync($"/api/products/{product.Id}/availability")));

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
    }
}
