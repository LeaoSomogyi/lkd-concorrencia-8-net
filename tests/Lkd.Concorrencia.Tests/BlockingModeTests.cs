using System.Net.Http.Json;
using Lkd.Concorrencia.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Lkd.Concorrencia.Tests;

/// <summary>O modo errado (<c>App:Concurrency:BlockingCalls=true</c>): o que muda quando a espera prende a thread.</summary>
public sealed class BlockingModeTests : IDisposable
{
    private readonly ApiFactory _factory = new();
    private readonly WebApplicationFactory<Program> _blocking;

    public BlockingModeTests() =>
        _blocking = _factory.WithWebHostBuilder(builder => builder.UseSetting("App:Concurrency:BlockingCalls", "true"));

    public void Dispose()
    {
        _blocking.Dispose();
        _factory.Dispose();
    }

    /// <summary>
    /// A pegadinha do <c>Task.WhenAll</c>: ele não cria paralelismo. Cada chamada só devolve a <c>Task</c> depois de terminar,
    /// então a segunda só começa quando a primeira acaba.
    /// </summary>
    [Fact]
    public async Task Parallel_quote_takes_the_sum()
    {
        var client = _blocking.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", ApiFactory.ApiKey);
        var product = await client.CreateProductAsync("BLOCKING-1");

        var quote = (await client.GetFromJsonAsync<QuoteDto>($"/api/products/{product.Id}/quote"))!;

        // "complete" não é conferido: a soma (450 ms) passa perto do prazo de 500, e uma máquina lenta estoura.
        Assert.Equal("parallel", quote.Mode);
        Assert.True(quote.ElapsedMs >= 440, $"{quote.ElapsedMs} ms");
    }

    /// <summary>Aqui o <c>sameThread</c> é previsível: a thread ficou parada, esperando.</summary>
    [Fact]
    public async Task The_request_never_leaves_its_thread()
    {
        var threads = (await _blocking.CreateClient().GetFromJsonAsync<ThreadsDto>("/api/concurrency/threads"))!;

        Assert.Equal("blocking", threads.Mode);
        Assert.True(threads.SameThread);
    }
}
