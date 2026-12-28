using Lkd.Concorrencia.Api.Dtos;

namespace Lkd.Concorrencia.Api.Services;

/// <summary>
/// Quantas chamadas a fornecedores começaram, terminaram e foram canceladas. <c>_started++</c> perderia contagens com várias
/// threads; <see cref="Interlocked"/> é atômico. Java: <c>AtomicLong</c>. Singleton.
/// </summary>
public sealed class SupplierCounters
{
    private long _started;
    private long _completed;
    private long _cancelled;

    public void Started() => Interlocked.Increment(ref _started);

    public void Completed() => Interlocked.Increment(ref _completed);

    public void Cancelled() => Interlocked.Increment(ref _cancelled);

    public CountersResponse Read() => new(
        Interlocked.Read(ref _started),
        Interlocked.Read(ref _completed),
        Interlocked.Read(ref _cancelled));
}
