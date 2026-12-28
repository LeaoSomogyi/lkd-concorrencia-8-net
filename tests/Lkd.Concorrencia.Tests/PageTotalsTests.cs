using Lkd.Concorrencia.Api.Dtos;
using Lkd.Concorrencia.Api.Paging;

namespace Lkd.Concorrencia.Tests;

/// <summary>Quando o <c>count</c> no banco é dispensável, e a conta das páginas.</summary>
public sealed class PageTotalsTests
{
    [Theory]
    [InlineData(0, 20, 0, 0)]    // vazia na primeira página: não há nada
    [InlineData(0, 20, 7, 7)]    // incompleta na primeira
    [InlineData(2, 20, 13, 53)]  // incompleta no meio: 40 antes + 13
    public async Task Partial_page_skips_the_count(int page, int size, int contentCount, long expected)
    {
        var total = await PageTotals.ResolveAsync(
            Request(page, size),
            contentCount,
            () => throw new InvalidOperationException("Não deveria contar."));

        Assert.Equal(expected, total);
    }

    [Theory]
    [InlineData(0, 20, 20)]  // cheia: pode haver mais
    [InlineData(1, 20, 20)]
    [InlineData(9, 20, 0)]   // além do fim
    public async Task Full_page_or_page_beyond_the_end_counts(int page, int size, int contentCount)
    {
        var total = await PageTotals.ResolveAsync(Request(page, size), contentCount, () => Task.FromResult(53L));

        Assert.Equal(53, total);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(20, 1)]
    [InlineData(21, 2)]
    [InlineData(53, 3)]
    public void Total_pages_is_rounded_up(long totalElements, long expected) =>
        Assert.Equal(expected, PageMetadata.From(Request(0, 20), totalElements).TotalPages);

    [Fact]
    public void Offset_does_not_overflow() =>
        Assert.Equal(214_748_364_700, Request(int.MaxValue, 100).Offset);

    private static PageRequest Request(int page, int size) => new(page, size, [new SortOrder("id")]);
}
