using Lkd.Concorrencia.Api.Web;

namespace Lkd.Concorrencia.Tests;

/// <summary>
/// Peça 4: o que o <c>AsyncLocal</c> faz sozinho. No repo Java, o <c>MdcDoesNotFollowVirtualThreadsTest</c> mostra o contrário:
/// sem ajuda, o <c>MDC</c> chega vazio à outra thread.
/// </summary>
public sealed class CorrelationContextTests
{
    [Fact]
    public async Task Value_follows_await_Task_Run_and_WhenAll()
    {
        CorrelationContext.Current = "abc";

        await Task.Delay(10);
        Assert.Equal("abc", CorrelationContext.Current);

        Assert.Equal("abc", await Task.Run(() => CorrelationContext.Current));

        var seen = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => Task.Run(async () =>
        {
            await Task.Delay(10);
            return CorrelationContext.Current;
        })));
        Assert.Equal(new[] { "abc", "abc", "abc" }, seen);
    }

    /// <summary>PEGADINHA: um método <c>async</c> chamado não consegue "devolver" valor pelo contexto.</summary>
    [Fact]
    public async Task Value_goes_down_but_not_up()
    {
        CorrelationContext.Current = "pai";

        await SetInsideAsync("filho");

        Assert.Equal("pai", CorrelationContext.Current);
    }

    private static async Task SetInsideAsync(string value)
    {
        CorrelationContext.Current = value;
        await Task.Yield();
        Assert.Equal(value, CorrelationContext.Current);
    }
}
