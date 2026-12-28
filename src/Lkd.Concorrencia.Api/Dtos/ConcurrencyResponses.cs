namespace Lkd.Concorrencia.Api.Dtos;

/// <summary>Peça 1. <c>Mode</c>: <c>async</c> ou <c>blocking</c> (no Java, <c>virtual</c> ou <c>platform</c>).</summary>
public sealed record ThreadsResponse(string Stack, string Mode, ThreadSnapshot Before, ThreadSnapshot After, bool SameThread);

/// <summary>A thread que está executando AGORA.</summary>
/// <param name="ThreadId">Java: <c>Thread.currentThread().threadId()</c>.</param>
/// <param name="Virtual">Sempre <c>false</c>: o .NET não tem virtual threads; quem cede a thread é o <c>await</c>.</param>
/// <param name="Carrier">Sempre <c>null</c>: só uma virtual thread é "carregada" por outra.</param>
public sealed record ThreadSnapshot(int ThreadId, bool Virtual, string? Carrier)
{
    public static ThreadSnapshot Capture() => new(Environment.CurrentManagedThreadId, Virtual: false, Carrier: null);
}

/// <summary>Chamadas a fornecedores desde o startup.</summary>
public sealed record CountersResponse(long Started, long Completed, long Cancelled);
