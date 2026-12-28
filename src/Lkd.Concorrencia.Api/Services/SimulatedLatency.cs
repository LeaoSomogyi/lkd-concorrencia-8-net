using Lkd.Concorrencia.Api.Configuration;
using Microsoft.Extensions.Options;

namespace Lkd.Concorrencia.Api.Services;

/// <summary>
/// Peça 2: toda espera simulada passa por aqui, e é o ÚNICO lugar que conhece o modo. No lugar da espera, imagine uma chamada
/// HTTP ou uma consulta. Singleton.
/// </summary>
/// <remarks>Java: <c>SimulatedLatency.await(ms)</c>, com <c>Thread.sleep</c> nos dois modos: lá, o que muda é a thread.</remarks>
public sealed class SimulatedLatency(IOptions<AppOptions> options)
{
    public const string AsyncMode = "async";
    public const string BlockingMode = "blocking";

    private readonly bool _blocking = options.Value.Concurrency.BlockingCalls;

    public string Mode => _blocking ? BlockingMode : AsyncMode;

    /// <exception cref="OperationCanceledException">O token foi cancelado durante a espera.</exception>
    public async Task WaitAsync(int milliseconds, CancellationToken cancellationToken = default)
    {
        if (_blocking)
        {
            // O ERRO CLÁSSICO, "sync-over-async": a thread do pool fica parada até o timer acabar. O mesmo vale para .Result e
            // .Wait(). E este método só devolve a Task DEPOIS da espera: para quem chama, ele deixou de ser assíncrono.
            Task.Delay(milliseconds, cancellationToken).GetAwaiter().GetResult();
            return;
        }

        // Aqui o método é cortado em dois. A thread volta para o pool e, quando o timer dispara, qualquer thread livre
        // continua. Não há SynchronizationContext no ASP.NET Core: ConfigureAwait(false) não mudaria nada.
        await Task.Delay(milliseconds, cancellationToken);
    }
}
