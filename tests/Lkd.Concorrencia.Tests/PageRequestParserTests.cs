using Lkd.Concorrencia.Api.Paging;

namespace Lkd.Concorrencia.Tests;

/// <summary>
/// As regras do resolver do Spring Data, uma a uma. O repo Java roda os MESMOS casos contra o <c>Pageable</c> pronto.
/// </summary>
public sealed class PageRequestParserTests
{
    [Theory]
    [InlineData(null, 0)]
    [InlineData("", 0)]
    [InlineData("abc", 0)]
    [InlineData("-1", 0)]
    [InlineData("1.5", 0)]
    [InlineData(" 3", 0)]           // o Integer.parseInt também não aceita espaço
    [InlineData("1,000", 0)]
    [InlineData("99999999999", 0)]  // não cabe num int
    [InlineData("0", 0)]
    [InlineData("+3", 3)]
    [InlineData("7", 7)]
    [InlineData("2147483647", int.MaxValue)]
    public void Page(string? value, int expected) =>
        Assert.Equal(expected, PageRequestParser.Parse(value, null, null).Page);

    [Theory]
    [InlineData(null, 20)]
    [InlineData("", 20)]
    [InlineData("abc", 20)]
    [InlineData("0", 20)]
    [InlineData("-5", 20)]
    [InlineData("99999999999", 20)] // não cabe num int: vale como inválido, e não como "muito grande"
    [InlineData("1", 1)]
    [InlineData("100", 100)]
    [InlineData("101", 100)]
    [InlineData("500", 100)]
    public void Size(string? value, int expected) =>
        Assert.Equal(expected, PageRequestParser.Parse(null, value, null).Size);

    /// <summary><paramref name="sort"/>: os valores do parâmetro repetido, separados por "&amp;" só neste teste.</summary>
    [Theory]
    // A tabela do contrato.
    [InlineData("price,desc", "price desc")]
    [InlineData("price,name,desc", "price desc, name desc")]
    [InlineData("price,desc&name", "price desc, name asc")]
    [InlineData("price,DESC", "price desc")]
    [InlineData("price,Asc", "price asc")]
    [InlineData("", "id asc")]
    [InlineData(",", "id asc")]
    // Bordas lidas no SortHandlerMethodArgumentResolverSupport.
    [InlineData("&", "id asc")]                      // sort=&sort=
    [InlineData("&price", "price asc")]              // sort=&sort=price
    [InlineData(" ", "id asc")]
    [InlineData("price,desc,", "price desc")]        // vírgula sobrando no fim
    [InlineData(",price,,desc", "price desc")]
    [InlineData("price,.,desc", "price desc")]       // elemento só com pontos é descartado
    [InlineData("desc", "id asc")]                   // direção sem propriedade: ignorada
    [InlineData("ignorecase", "id asc")]
    [InlineData("price%2Cdesc", "price desc")]       // codificado duas vezes na URL
    [InlineData("price,desc&price", "price asc")]    // repetida: posição da primeira, direção da última
    [InlineData("price,desc&name&price", "price asc, name asc")]
    [InlineData("id,desc", "id desc")]
    public void Sort(string sort, string expected)
    {
        var request = PageRequestParser.Parse(null, null, sort.Split('&'));

        Assert.Equal(expected, string.Join(", ", request.Sort.Select(o => $"{o.Property} {(o.Descending ? "desc" : "asc")}")));
    }

    [Fact]
    public void Absent_sort_is_id_ascending()
    {
        var id = new SortOrder("id");

        Assert.Equal(id, Assert.Single(PageRequestParser.Parse(null, null, null).Sort));
        Assert.Equal(id, Assert.Single(PageRequestParser.Parse(null, null, []).Sort));
        Assert.Equal(id, Assert.Single(PageRequestParser.Parse(null, null, [null]).Sort)); // o MVC entrega "sort=" assim
    }

    [Theory]
    [InlineData("preco")]
    [InlineData("price,sideways")]   // não é direção, então é propriedade
    [InlineData("price, desc")]      // sem trim: " desc" também é propriedade
    [InlineData(" price")]
    [InlineData("Price")]            // a propriedade diferencia maiúsculas; a direção, não
    [InlineData("price.")]
    [InlineData("_id")]
    [InlineData("sku")]
    [InlineData("price,asc,desc")]
    [InlineData("name,ignorecase")]
    [InlineData("name,desc,ignorecase")]
    [InlineData("price%")]
    [InlineData("price&preco")]
    public void Property_outside_the_whitelist_is_rejected(string sort)
    {
        var exception = Assert.Throws<InvalidSortException>(() => PageRequestParser.Parse(null, null, sort.Split('&')));

        Assert.Equal("sort must be one of: createdAt, id, name, price, stock", exception.Message);
    }

    [Fact]
    public void The_message_lists_exactly_the_whitelist() =>
        Assert.Equal(
            "sort must be one of: " + string.Join(", ", ProductSort.Fields.Keys.Order(StringComparer.Ordinal)),
            new InvalidSortException().Message);
}
