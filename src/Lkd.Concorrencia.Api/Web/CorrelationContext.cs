namespace Lkd.Concorrencia.Api.Web;

/// <summary>
/// Peça 4: o correlation id da requisição, acessível de qualquer lugar sem passar parâmetro. Quem preenche é o
/// <see cref="CorrelationIdMiddleware"/>; quem lê é o <c>SupplierGateway</c>, dentro das tarefas paralelas.
/// </summary>
/// <remarks>
/// <para>
/// O <see cref="AsyncLocal{T}"/> acompanha o fluxo ASSÍNCRONO, e não a thread: atravessa <c>await</c>, <c>Task.Run</c> e
/// <c>Task.WhenAll</c> sozinho. No Java, o <c>MDC</c> é um <c>ThreadLocal</c>: não segue para outra thread, e o repo irmão o
/// copia à mão (<c>MdcPropagation.wrap</c>).
/// </para>
/// <para>
/// PEGADINHA: o valor DESCE, não sobe. O que um método <c>async</c> chamado põe aqui não volta para quem chamou.
/// </para>
/// </remarks>
public static class CorrelationContext
{
    private static readonly AsyncLocal<string?> CurrentId = new();

    public static string? Current
    {
        get => CurrentId.Value;
        set => CurrentId.Value = value;
    }
}
