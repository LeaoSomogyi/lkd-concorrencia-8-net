using System.Net;
using System.Net.Http.Json;
using Lkd.Concorrencia.Api.Configuration;
using Lkd.Concorrencia.Api.Services;
using Lkd.Concorrencia.Tests.Infrastructure;
using Microsoft.Extensions.Options;

namespace Lkd.Concorrencia.Tests;

/// <summary>Peça 6: no máximo 2 impressões por vez, e o resto espera. O 401 está em <see cref="ErrorTests"/>.</summary>
public sealed class LabelsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Six_at_once_are_all_served_two_by_two()
    {
        var client = factory.CreateClientWithKey();
        var product = await client.CreateProductAsync("LABEL-1");

        var labels = await Task.WhenAll(Enumerable.Range(0, 6).Select(async _ =>
        {
            var response = await client.PostAsync($"/api/products/{product.Id}/labels", null);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<LabelDto>())!;
        }));

        Assert.All(labels, label =>
        {
            Assert.Equal((product.Id, "LABEL-1"), (label.ProductId, label.Sku));
            Assert.InRange(label.Concurrent, 1, 2);
        });
        Assert.Contains(labels, label => label.Concurrent == 2);

        // Três levas de 200 ms: quem entrou na última esperou umas duas.
        Assert.True(labels.Max(label => label.WaitedMs) >= 350, string.Join(", ", labels.Select(label => label.WaitedMs)));
    }

    /// <summary>
    /// A pegadinha do <c>WaitAsync</c> dentro do <c>try</c>: quem desiste na fila devolveria uma vaga que nunca pegou, e o
    /// limite passaria de 2.
    /// </summary>
    [Fact]
    public async Task Giving_up_in_the_queue_does_not_return_a_slot()
    {
        using var printer = NewPrinter();
        using var givesUp = new CancellationTokenSource();
        var printing = new[] { printer.PrintAsync(), printer.PrintAsync() };
        var waiting = printer.PrintAsync(givesUp.Token);

        await givesUp.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
        await Task.WhenAll(printing);
        await AssertLimitIsStillTwo(printer);
    }

    [Fact]
    public async Task Giving_up_while_printing_returns_the_slot()
    {
        using var printer = NewPrinter();
        using var givesUp = new CancellationTokenSource();
        var printing = new[] { printer.PrintAsync(givesUp.Token), printer.PrintAsync(givesUp.Token) };

        await givesUp.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Task.WhenAll(printing));
        await AssertLimitIsStillTwo(printer);
    }

    private static LabelPrinter NewPrinter() => new(new SimulatedLatency(Options.Create(new AppOptions())));

    private static async Task AssertLimitIsStillTwo(LabelPrinter printer)
    {
        // O WaitAsync do lado de fora: se uma vaga tivesse sumido, o teste falharia em vez de travar.
        var labels = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => printer.PrintAsync()))
            .WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(2, labels.Max(label => label.Concurrent));
    }
}
