using System.Net;
using Lkd.Concorrencia.Tests.Infrastructure;
using static Lkd.Concorrencia.Tests.Infrastructure.ProblemAssertions;

namespace Lkd.Concorrencia.Tests;

/// <summary>Peça 7: 2 rodando, 2 na fila, e 503 para o resto. Cada teste sobe a sua factory: o limite é do app inteiro.</summary>
public sealed class ExportTests : IDisposable
{
    private const string Path = "/api/products/export";

    private readonly ApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Six_at_once_are_four_200_and_two_503()
    {
        var client = await CreateClientWithOneProductAsync();

        var responses = await BurstAsync(client);

        foreach (var response in responses.Where(r => r.StatusCode == HttpStatusCode.OK))
        {
            // Rota literal: se caísse no {id}, seria 404 "Product 'export' was not found.".
            Assert.Equal("""{"totalProducts":1}""", await response.Content.ReadAsStringAsync());
        }

        var rejected = responses.Where(r => r.StatusCode != HttpStatusCode.OK).ToList();
        Assert.Equal(2, rejected.Count);
        foreach (var response in rejected)
        {
            var root = await AssertProblem(response, HttpStatusCode.ServiceUnavailable, "Too many concurrent requests");
            Assert.Equal("The export is busy. Try again in a moment.", root.GetProperty("detail").GetString());
            Assert.Equal("1", Assert.Single(response.Headers.GetValues("Retry-After")));
        }
    }

    [Fact]
    public async Task Slots_come_back_after_success()
    {
        var client = await CreateClientWithOneProductAsync();

        AssertFourAndTwo(await BurstAsync(client));
        await Task.Delay(200); // a vaga é devolvida logo DEPOIS de a resposta sair
        AssertFourAndTwo(await BurstAsync(client));
    }

    [Fact]
    public async Task Slots_come_back_after_an_exception()
    {
        var client = await CreateClientWithOneProductAsync();

        // Uma a mais que as 4 posições (2 rodando + 2 na fila): se a exceção não devolvesse a vaga, travaria aqui.
        _factory.Store.CountFailure = new InvalidOperationException("banco fora do ar");
        for (var i = 0; i < 5; i++)
        {
            var response = await client.GetAsync(Path).WaitAsync(TimeSpan.FromSeconds(10));
            await AssertProblem(response, HttpStatusCode.InternalServerError, "Internal Server Error");
        }

        _factory.Store.CountFailure = null;
        await Task.Delay(200);
        AssertFourAndTwo(await BurstAsync(client));
    }

    private async Task<HttpClient> CreateClientWithOneProductAsync()
    {
        var client = _factory.CreateClientWithKey();
        await client.CreateProductAsync("EXPORT-1"); // também aquece o app antes da rajada
        return client;
    }

    private static async Task<HttpResponseMessage[]> BurstAsync(HttpClient client) =>
        await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => client.GetAsync(Path))).WaitAsync(TimeSpan.FromSeconds(20));

    private static void AssertFourAndTwo(HttpResponseMessage[] responses) =>
        Assert.Equal(
            new[] { 200, 200, 200, 200, 503, 503 },
            responses.Select(response => (int)response.StatusCode).Order());
}
