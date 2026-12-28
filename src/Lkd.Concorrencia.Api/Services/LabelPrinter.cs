using System.Diagnostics;

namespace Lkd.Concorrencia.Api.Services;

/// <summary>
/// Peça 6, À MÃO: a impressora aguenta 2 etiquetas por vez, e o resto ESPERA a vez, sem erro. Java: uma anotação,
/// <c>@ConcurrencyLimit(2)</c>.
/// </summary>
/// <remarks>
/// <para>
/// SINGLETON, e isto é essencial: um semáforo por requisição não limitaria nada. O limite vale para esta instância do app, não
/// para o cluster (o do Java também).
/// </para>
/// <para>
/// Por que não <c>lock</c>? Ele só deixa passar UM, e o compilador proíbe <c>await</c> dentro dele. O
/// <see cref="SemaphoreSlim.WaitAsync(CancellationToken)"/> espera sem prender a thread.
/// </para>
/// </remarks>
public sealed class LabelPrinter(SimulatedLatency latency) : IDisposable
{
    public const int MaxConcurrent = 2;

    private const int PrintMs = 200;

    private readonly SemaphoreSlim _slots = new(MaxConcurrent, MaxConcurrent);
    private int _printing;

    public async Task<PrintedLabel> PrintAsync(CancellationToken cancellationToken = default)
    {
        var arrival = Stopwatch.GetTimestamp();

        // PEGADINHA: FORA do try. Se a espera for cancelada, não pegamos vaga nenhuma; com o WaitAsync lá dentro, o finally
        // devolveria uma vaga que não era nossa, e o limite de 2 viraria 3 (ou SemaphoreFullException).
        await _slots.WaitAsync(cancellationToken);
        try
        {
            var waited = Stopwatch.GetElapsedTime(arrival);
            var concurrent = Interlocked.Increment(ref _printing);
            try
            {
                await latency.WaitAsync(PrintMs, cancellationToken);
            }
            finally
            {
                Interlocked.Decrement(ref _printing);
            }

            return new PrintedLabel(concurrent, (long)waited.TotalMilliseconds);
        }
        finally
        {
            _slots.Release();
        }
    }

    public void Dispose() => _slots.Dispose();
}

/// <param name="Concurrent">Impressões em curso logo depois de esta começar, contando com ela.</param>
/// <param name="WaitedMs">Tempo na fila.</param>
public sealed record PrintedLabel(int Concurrent, long WaitedMs);
