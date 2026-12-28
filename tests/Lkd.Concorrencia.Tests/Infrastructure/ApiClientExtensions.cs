using System.Net;
using System.Net.Http.Json;

namespace Lkd.Concorrencia.Tests.Infrastructure;

public static class ApiClientExtensions
{
    public static async Task<ProductDto> CreateProductAsync(
        this HttpClient client,
        string sku,
        string name = "Teclado",
        decimal price = 199.90m,
        int stock = 10)
    {
        var response = await client.PostAsync("/api/products", TestJson.Product(sku, name, price, stock));
        return await response.ReadProductAsync(HttpStatusCode.Created);
    }

    public static async Task<ProductDto> ReadProductAsync(
        this HttpResponseMessage response,
        HttpStatusCode expected = HttpStatusCode.OK)
    {
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(expected == response.StatusCode, $"Esperado {(int)expected}, veio {(int)response.StatusCode}: {raw}");
        return (await response.Content.ReadFromJsonAsync<ProductDto>())!;
    }

    public static async Task<PageDto> GetPageAsync(this HttpClient client, string path)
    {
        var response = await client.GetAsync(path);
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"GET {path}: {(int)response.StatusCode} {raw}");
        return (await response.Content.ReadFromJsonAsync<PageDto>())!;
    }
}
