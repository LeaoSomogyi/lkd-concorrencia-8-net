namespace Lkd.Concorrencia.Tests.Infrastructure;

/// <summary>Relógio parado, que só anda quando o teste manda: torna <c>createdAt</c> e <c>updatedAt</c> previsíveis.</summary>
public sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    private DateTimeOffset _now = now;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan time) => _now += time;
}
