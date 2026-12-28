using System.Net;
using Lkd.Concorrencia.Tests.Infrastructure;
using static Lkd.Concorrencia.Tests.Infrastructure.ProblemAssertions;

namespace Lkd.Concorrencia.Tests;

/// <summary>
/// A paginação pela porta da frente: o model binding, o envelope e o 400 do <c>sort</c>. A tabela completa das regras está em
/// <see cref="PageRequestParserTests"/>.
/// </summary>
public sealed class PagingTests(PagingTests.Catalog catalog) : IClassFixture<PagingTests.Catalog>
{
    /// <summary>25 produtos: preços 10, 20, 30, 10, 20... (muitos empates).</summary>
    public sealed class Catalog : ApiFactory, IAsyncLifetime
    {
        public async Task InitializeAsync()
        {
            var client = CreateClientWithKey();
            for (var i = 0; i < 25; i++)
            {
                await client.CreateProductAsync($"PAGE-{i:00}", $"Produto {i:00}", 10m * ((i % 3) + 1), i);
            }
        }

        Task IAsyncLifetime.DisposeAsync() => Task.CompletedTask;
    }

    [Fact]
    public async Task Envelope_is_the_same_as_the_PagedModel_of_Spring()
    {
        var raw = await catalog.CreateClient().GetStringAsync("/api/products?size=10&page=1");

        Assert.StartsWith("{\"content\":[{\"id\":\"", raw);
        Assert.EndsWith("],\"page\":{\"size\":10,\"number\":1,\"totalElements\":25,\"totalPages\":3}}", raw);
    }

    /// <summary>
    /// Com <c>int? page</c>, "abc" seria 400 do model binding antes de chegar ao parser. É por isso que os parâmetros são texto.
    /// </summary>
    [Theory]
    [InlineData("", 20, 0, 20)]
    [InlineData("?page=&size=&sort=", 20, 0, 20)]
    [InlineData("?page=abc&size=abc", 20, 0, 20)]
    [InlineData("?page=-1&size=0", 20, 0, 20)]
    [InlineData("?size=500", 100, 0, 25)]
    [InlineData("?page=1", 20, 1, 5)]
    [InlineData("?page=1&page=7", 20, 1, 5)]       // repetido: vale o primeiro
    [InlineData("?page=9", 20, 9, 0)]
    [InlineData("?page=2147483647&size=100", 100, int.MaxValue, 0)]
    public async Task Page_and_size(string query, int size, int number, int contentLength)
    {
        var page = await catalog.CreateClient().GetPageAsync("/api/products" + query);

        Assert.Equal(new PageInfoDto(size, number, 25, size == 100 ? 1 : 2), page.Page);
        Assert.Equal(contentLength, page.Content.Length);
    }

    /// <summary>O caminho da query string até o parser: parâmetro repetido, vazio e codificado.</summary>
    [Theory]
    [InlineData("", "id asc")]
    [InlineData("?sort=", "id asc")]
    [InlineData("?sort=&sort=", "id asc")]
    [InlineData("?sort", "id asc")]
    [InlineData("?sort=&sort=price", "price asc")]
    [InlineData("?sort=price,desc&sort=name", "price desc, name asc")]
    [InlineData("?sort=price%2Cdesc", "price desc")]
    [InlineData("?sort=price%252Cdesc", "price desc")]
    public async Task Sort_from_the_query_string(string query, string expected)
    {
        await catalog.CreateClient().GetPageAsync("/api/products" + query);

        var sort = catalog.Store.LastRequest!.Sort;
        Assert.Equal(expected, string.Join(", ", sort.Select(o => $"{o.Property} {(o.Descending ? "desc" : "asc")}")));
    }

    [Theory]
    [InlineData("/api/products?sort=preco")]
    [InlineData("/api/products?sort=price,sideways")]
    [InlineData("/api/products?sort=price,%20desc")]
    [InlineData("/api/products?sort=name,ignorecase")]
    [InlineData("/api/products?sort=price&sort=preco")]
    public async Task Invalid_sort_returns_the_validation_400(string path)
    {
        var response = await catalog.CreateClient().GetAsync(path);

        await AssertValidationProblem(response, """{"sort":["sort must be one of: createdAt, id, name, price, stock"]}""");
    }

    /// <summary>Sem o desempate por id, os produtos de mesmo preço poderiam se repetir entre as páginas.</summary>
    [Fact]
    public async Task Walking_the_pages_returns_every_product_exactly_once()
    {
        var client = catalog.CreateClient();
        var ids = new List<string>();

        for (var i = 0; i < 4; i++)
        {
            var page = await client.GetPageAsync($"/api/products?sort=price,desc&size=7&page={i}");
            ids.AddRange(page.Content.Select(product => product.Id));
        }

        Assert.Equal(25, ids.Count);
        Assert.Equal(25, ids.Distinct().Count());
    }

    [Fact]
    public async Task Default_order_is_id_ascending()
    {
        var page = await catalog.CreateClient().GetPageAsync("/api/products?size=100");

        var ids = page.Content.Select(product => product.Id).ToArray();
        Assert.Equal(ids.Order(StringComparer.Ordinal), ids);
        Assert.Equal(HttpStatusCode.OK, (await catalog.CreateClient().GetAsync($"/api/products/{ids[0]}")).StatusCode);
    }
}
