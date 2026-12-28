using System.Net.Http.Json;
using Lkd.Concorrencia.Tests.Infrastructure;

namespace Lkd.Concorrencia.Tests;

/// <summary>
/// Peça 1. O valor de <c>sameThread</c> NÃO é testado: em modo <c>async</c>, a requisição pode voltar em qualquer thread do
/// pool, inclusive na mesma. É loteria.
/// </summary>
public sealed class ThreadsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Threads_before_and_after_the_wait()
    {
        var threads = (await factory.CreateClient().GetFromJsonAsync<ThreadsDto>("/api/concurrency/threads"))!;

        Assert.Equal("aspnetcore-10", threads.Stack);
        Assert.Equal("async", threads.Mode);
        Assert.Equal(threads.Before.ThreadId == threads.After.ThreadId, threads.SameThread);
        Assert.All(new[] { threads.Before, threads.After }, thread =>
        {
            Assert.True(thread.ThreadId > 0);
            Assert.False(thread.Virtual);
            Assert.Null(thread.Carrier);
        });
    }

    [Fact]
    public async Task Json_has_the_fields_of_the_contract_in_order()
    {
        var raw = await factory.CreateClient().GetStringAsync("/api/concurrency/threads");

        Assert.Matches(
            """^\{"stack":"aspnetcore-10","mode":"async","before":\{"threadId":\d+,"virtual":false,"carrier":null\},"after":\{"threadId":\d+,"virtual":false,"carrier":null\},"sameThread":(true|false)\}$""",
            raw);
    }
}
