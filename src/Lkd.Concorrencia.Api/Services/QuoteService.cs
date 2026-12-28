using System.Diagnostics;
using Lkd.Concorrencia.Api.Dtos;
using Lkd.Concorrencia.Api.Repositories;

namespace Lkd.Concorrencia.Api.Services;

/// <summary>Peças 3 e 5: consulta os três fornecedores, em paralelo com prazo ou um depois do outro.</summary>
public sealed class QuoteService(IProductRepository repository, SupplierGateway gateway)
{
    public static readonly TimeSpan Deadline = TimeSpan.FromMilliseconds(500);

    /// <param name="requestAborted">Cancelado quando o cliente fecha a conexão.</param>
    public async Task<QuoteResponse> QuoteAsync(
        string id,
        string? mode,
        bool slow,
        CancellationToken requestAborted = default)
    {
        var product = await repository.GetRequiredAsync(id, requestAborted);
        var effectiveMode = string.IsNullOrEmpty(mode) ? QuoteMode.Parallel : mode;

        // Relógio monotônico: DateTime.UtcNow pode andar para trás num acerto de relógio. Java: System.nanoTime().
        var start = Stopwatch.GetTimestamp();
        var offers = effectiveMode == QuoteMode.Sequential
            ? await AskOneByOneAsync(product.Price, slow, requestAborted)
            : await AskAllAsync(product.Price, slow, requestAborted);
        var elapsed = Stopwatch.GetElapsedTime(start);

        return new QuoteResponse(
            id,
            effectiveMode,
            Complete: offers.All(offer => offer.Status == SupplierOffer.Ok),
            (long)elapsed.TotalMilliseconds,
            FindBest(offers),
            offers);
    }

    /// <summary>
    /// O fan-out: as três chamadas começam juntas, e o <c>Task.WhenAll</c> espera todas e devolve NA ORDEM. Java:
    /// <c>invokeAll(tasks, 500, MILLISECONDS)</c> num executor de virtual threads.
    /// </summary>
    /// <remarks>
    /// PEGADINHA: o <c>Task.WhenAll</c> não cria paralelismo, só espera tarefas que JÁ começaram. Se cada chamada bloquear antes
    /// de devolver a <see cref="Task"/> (<c>BlockingCalls=true</c>), o "paralelo" leva a soma dos tempos.
    /// </remarks>
    private async Task<IReadOnlyList<SupplierOffer>> AskAllAsync(decimal price, bool slow, CancellationToken requestAborted)
    {
        // Um token com dois motivos para cancelar: o prazo, ou o cliente que desistiu.
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(requestAborted);
        deadline.CancelAfter(Deadline);

        return await Task.WhenAll(Supplier.All.Select(supplier =>
            AskUntilDeadlineAsync(supplier, price, slow, deadline.Token, requestAborted)));
    }

    private async Task<SupplierOffer> AskUntilDeadlineAsync(
        Supplier supplier,
        decimal price,
        bool slow,
        CancellationToken deadline,
        CancellationToken requestAborted)
    {
        try
        {
            return await gateway.AskAsync(supplier, price, slow, deadline);
        }
        // PEGADINHA: a OperationCanceledException tem DOIS donos. Prazo: a resposta sai parcial, e isso é decisão de negócio.
        // Cliente: não há para quem responder; ela sobe, e o UseExceptionHandler encerra com 499, sem chamar o
        // GlobalExceptionHandler.
        catch (OperationCanceledException) when (!requestAborted.IsCancellationRequested)
        {
            return SupplierOffer.TimedOut(supplier.Name);
        }
    }

    /// <summary>
    /// A régua de comparação: sem prazo, os tempos se somam. Mas o token continua indo junto: se o cliente desiste no meio, a
    /// espera atual para e o próximo fornecedor nem começa. O Spring MVC não avisa, e lá o trabalho vai até o fim.
    /// </summary>
    private async Task<IReadOnlyList<SupplierOffer>> AskOneByOneAsync(decimal price, bool slow, CancellationToken requestAborted)
    {
        var offers = new List<SupplierOffer>();
        foreach (var supplier in Supplier.All)
        {
            offers.Add(await gateway.AskAsync(supplier, price, slow, requestAborted));
        }

        return offers;
    }

    private static BestOffer? FindBest(IReadOnlyList<SupplierOffer> offers)
    {
        BestOffer? best = null;
        foreach (var offer in offers)
        {
            if (offer.Price is { } price && (best is null || price < best.Price))
            {
                best = new BestOffer(offer.Supplier, price);
            }
        }

        return best;
    }
}
