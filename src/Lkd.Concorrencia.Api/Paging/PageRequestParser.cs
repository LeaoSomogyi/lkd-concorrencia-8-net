using System.Globalization;

namespace Lkd.Concorrencia.Api.Paging;

/// <summary>
/// À MÃO (post #7): lê <c>page</c>, <c>size</c> e <c>sort</c> da query string com as MESMAS regras do
/// <c>PageableHandlerMethodArgumentResolver</c> do Spring Data. Lá, basta declarar um parâmetro <c>Pageable</c>.
/// </summary>
/// <remarks>
/// Os três chegam como TEXTO de propósito. Com <c>int? page</c>, um <c>?page=abc</c> seria erro de binding (400) antes de
/// chegar aqui; o resolver do Spring também recebe texto e perdoa o que não é número.
/// </remarks>
public static class PageRequestParser
{
    public const int DefaultSize = 20;
    public const int MaxSize = 100;

    /// <exception cref="InvalidSortException">Propriedade fora da lista branca.</exception>
    public static PageRequest Parse(string? page, string? size, IReadOnlyList<string?>? sort)
    {
        var requestedSize = ParseNumber(size);

        return new PageRequest(
            Page: Math.Max(ParseNumber(page), 0),
            Size: requestedSize < 1 ? DefaultSize : Math.Min(requestedSize, MaxSize), // acima do teto, ajusta sem erro
            Sort: ParseSort(sort ?? []));
    }

    /// <summary>
    /// Ausente, vazio, "abc" ou grande demais para um <c>int</c>: 0, como o <c>NumberFormatException</c> que o Spring engole.
    /// Só o sinal é tolerado (<see cref="NumberStyles.AllowLeadingSign"/>), como no <c>Integer.parseInt</c>.
    /// </summary>
    private static int ParseNumber(string? value) =>
        int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) ? number : 0;

    private static IReadOnlyList<SortOrder> ParseSort(IReadOnlyList<string?> values)
    {
        var orders = new List<SortOrder>();

        foreach (var value in values)
        {
            foreach (var order in ParseSortValue(value ?? string.Empty))
            {
                // Propriedade repetida: fica no lugar da primeira, com a direção da última (é o que o Spring envia ao Mongo).
                var existing = orders.FindIndex(o => o.Property == order.Property);
                if (existing >= 0)
                {
                    orders[existing] = order;
                }
                else
                {
                    orders.Add(order);
                }
            }
        }

        return orders.Count > 0 ? orders : [new SortOrder(ProductSort.Id)];
    }

    /// <summary>Um parâmetro: <c>price,name,desc</c>. A direção, se houver, é o último elemento e vale para todos.</summary>
    private static List<SortOrder> ParseSortValue(string value)
    {
        // O Spring decodifica o valor uma segunda vez (price%252Cdesc funciona lá) e descarta elementos vazios ou só com
        // pontos. Não faz trim: em "price, desc", " desc" não é direção, é uma propriedade desconhecida.
        var elements = Uri.UnescapeDataString(value)
            .Split(',')
            .Where(element => !string.IsNullOrWhiteSpace(element.Replace(".", string.Empty)))
            .ToList();

        var ignoreCase = RemoveLast(elements, "ignorecase");
        var descending = RemoveLast(elements, "desc");
        if (!descending)
        {
            RemoveLast(elements, "asc");
        }

        // "ignorecase" é sintaxe do Spring Data, mas o Spring Data MongoDB não a suporta. Aqui também é um sort inválido.
        if (elements.Any(property => ignoreCase || !ProductSort.Fields.ContainsKey(property)))
        {
            throw new InvalidSortException();
        }

        return elements.ConvertAll(property => new SortOrder(property, descending));
    }

    private static bool RemoveLast(List<string> elements, string keyword)
    {
        if (elements.Count == 0 || !elements[^1].Equals(keyword, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        elements.RemoveAt(elements.Count - 1);
        return true;
    }
}
