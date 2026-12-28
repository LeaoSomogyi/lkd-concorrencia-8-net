using Lkd.Concorrencia.Api.Services;
using Lkd.Concorrencia.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace Lkd.Concorrencia.Tests;

/// <summary>
/// Peça 5: o cliente fecha a conexão no meio do trabalho. No Spring MVC ninguém fica sabendo, e os três fornecedores são
/// consultados até o fim; aqui o <c>CancellationToken</c> da action para tudo.
/// </summary>
public sealed class ClientAbortTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Client_that_gives_up_cancels_the_current_supplier_and_the_next_one_never_starts()
    {
        var client = factory.CreateClientWithKey();
        var product = await client.CreateProductAsync("ABORT-1");
        var counters = factory.Services.GetRequiredService<SupplierCounters>();
        using var clientGivesUp = new CancellationTokenSource();

        // ResponseHeadersRead: o HttpClient não tenta ler o corpo, e dá para ver o status que o servidor escolheu.
        var pending = client.GetAsync(
            $"/api/products/{product.Id}/quote?mode=sequential&slow=true",
            HttpCompletionOption.ResponseHeadersRead,
            clientGivesUp.Token);

        await WaitUntilAsync(() => counters.Read().Started == 2); // alfa terminou, beta está nos seus 3 segundos
        await clientGivesUp.CancelAsync();
        var response = await pending;

        var read = counters.Read();
        Assert.Equal((2L, 1L, 1L), (read.Started, read.Completed, read.Cancelled));

        // Numa rede de verdade ninguém recebe este 499: ele serve para o log e para as métricas.
        Assert.Equal(499, (int)response.StatusCode);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!condition())
        {
            await Task.Delay(10, limit.Token);
        }
    }
}
