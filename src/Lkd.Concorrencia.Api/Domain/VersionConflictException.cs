namespace Lkd.Concorrencia.Api.Domain;

/// <summary>
/// O produto existe, mas não está mais na versão que o cliente leu. Vira 409 com a extensão <c>expectedVersion</c>.
/// </summary>
/// <remarks>
/// Java: o Spring Data já lança <c>OptimisticLockingFailureException</c> no <c>save()</c>. O driver do .NET não tem o
/// conceito; aqui a exceção é nossa do começo ao fim.
/// </remarks>
public sealed class VersionConflictException(string id, long expectedVersion)
    : Exception($"Product '{id}' was modified by another request (expected version {expectedVersion}).")
{
    public long ExpectedVersion { get; } = expectedVersion;
}
