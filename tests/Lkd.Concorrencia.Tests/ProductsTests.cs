using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Lkd.Concorrencia.Api.Domain;
using Lkd.Concorrencia.Tests.Infrastructure;
using static Lkd.Concorrencia.Tests.Infrastructure.ProblemAssertions;

namespace Lkd.Concorrencia.Tests;

/// <summary>
/// CRUD, auditoria e concorrência otimista, herdados do post #7. Cada teste usa os seus SKUs: o repository em memória é da
/// classe inteira.
/// </summary>
public sealed class ProductsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string UnknownId = "000000000000000000000000";

    [Fact]
    public async Task Health_returns_UP()
    {
        var health = await factory.CreateClient().GetFromJsonAsync<HealthDto>("/health");

        Assert.Equal(new HealthDto("UP", "aspnetcore-10"), health);
    }

    [Fact]
    public async Task Post_returns_201_with_the_whole_document()
    {
        var client = factory.CreateClientWithKey();

        var response = await client.PostAsync("/api/products", TestJson.Product("CRUD-1"));

        var created = await response.ReadProductAsync(HttpStatusCode.Created);
        Assert.Equal(24, created.Id.Length); // ObjectId hex
        Assert.EndsWith($"/api/products/{created.Id}", response.Headers.Location?.ToString());

        // Campos e ordem do contrato, a ESCALA do decimal (199.90, não 199.9) e a versão inicial.
        var raw = await client.GetStringAsync($"/api/products/{created.Id}");
        Assert.StartsWith(
            $$"""{"id":"{{created.Id}}","name":"Teclado","sku":"CRUD-1","price":199.90,"stock":10,"createdAt":"2026-12-25T""",
            raw);
        Assert.EndsWith("Z\",\"version\":0}", raw);
        Assert.Equal(await response.Content.ReadAsStringAsync(), raw); // o GET devolve o mesmo que o POST devolveu
    }

    [Fact]
    public async Task Delete_returns_204_and_then_404()
    {
        var client = factory.CreateClientWithKey();
        var product = await client.CreateProductAsync("DELETE-1");

        var deleted = await client.DeleteAsync($"/api/products/{product.Id}");

        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        await AssertProductNotFound(await client.DeleteAsync($"/api/products/{product.Id}"), product.Id);
    }

    [Theory]
    [InlineData(UnknownId)]
    [InlineData("nao-e-objectid")] // id inválido => 404 também
    public async Task Unknown_product_returns_404(string id)
    {
        var client = factory.CreateClientWithKey();

        await AssertProductNotFound(await client.GetAsync($"/api/products/{id}"), id);
        await AssertProductNotFound(await client.PutAsync($"/api/products/{id}", TestJson.Update("UNKNOWN-1", 0)), id);
        await AssertProductNotFound(await client.GetAsync($"/api/products/{id}/availability"), id);
        await AssertProductNotFound(await client.GetAsync($"/api/products/{id}/quote"), id);
        await AssertProductNotFound(await client.PostAsync($"/api/products/{id}/labels", null), id);
        await AssertProductNotFound(await client.DeleteAsync($"/api/products/{id}"), id);
    }

    // --- Auditoria ---------------------------------------------------------------------------------

    [Fact]
    public async Task Audit_dates_follow_the_clock_truncated_to_millis()
    {
        var client = factory.CreateClientWithKey();
        var createdAt = NowInMillis();

        var created = await client.CreateProductAsync("AUDIT-1");
        Assert.Equal(createdAt, created.CreatedAt);
        Assert.Equal(created.CreatedAt, created.UpdatedAt);

        factory.Clock.Advance(TimeSpan.FromSeconds(5));
        var updated = await (await client.PutAsync($"/api/products/{created.Id}", TestJson.Update("AUDIT-1", 0))).ReadProductAsync();
        Assert.Equal(createdAt, updated.CreatedAt);
        Assert.Equal(createdAt.AddSeconds(5), updated.UpdatedAt);
    }

    // --- Concorrência otimista --------------------------------------------------------------------

    [Fact]
    public async Task Put_with_the_current_version_returns_200_and_increments_it()
    {
        var client = factory.CreateClientWithKey();
        var created = await client.CreateProductAsync("PUT-OK");

        var response = await client.PutAsync(
            $"/api/products/{created.Id}",
            TestJson.Update("PUT-OK", 0, "Teclado Mecânico", 349.90m, 5));

        var updated = await response.ReadProductAsync();
        Assert.Equal(
            created with { Name = "Teclado Mecânico", Price = 349.90m, Stock = 5, UpdatedAt = updated.UpdatedAt, Version = 1 },
            updated);
    }

    [Fact]
    public async Task Put_with_a_stale_version_returns_409_and_does_not_write()
    {
        var client = factory.CreateClientWithKey();
        var created = await client.CreateProductAsync("PUT-STALE");

        var first = await client.PutAsync($"/api/products/{created.Id}", TestJson.Update("PUT-STALE", 0, "Primeiro"));
        var second = await client.PutAsync($"/api/products/{created.Id}", TestJson.Update("PUT-STALE", 0, "Segundo"));

        var written = await first.ReadProductAsync();
        await AssertVersionConflict(second, created.Id, 0);
        Assert.Equal(written, await (await client.GetAsync($"/api/products/{created.Id}")).ReadProductAsync());
    }

    [Fact]
    public async Task Put_with_a_future_version_returns_409()
    {
        var client = factory.CreateClientWithKey();
        var created = await client.CreateProductAsync("PUT-FUTURE");

        var response = await client.PutAsync($"/api/products/{created.Id}", TestJson.Update("PUT-FUTURE", 7));

        await AssertVersionConflict(response, created.Id, 7);
    }

    /// <summary>Um documento dos posts #1 a #6: sai com versão 0 e sem <c>updatedAt</c>, e aceita o PUT com versão 0.</summary>
    [Fact]
    public async Task Old_document_without_version_accepts_version_0()
    {
        var client = factory.CreateClientWithKey();
        var old = factory.Store.Seed(new Product
        {
            Name = "Antigo",
            Sku = "OLD-1",
            Price = 10m,
            Stock = 1,
            CreatedAt = new DateTime(2026, 11, 3, 12, 0, 0, DateTimeKind.Utc),
        });

        var raw = await client.GetStringAsync($"/api/products/{old.Id}");
        Assert.EndsWith("\"updatedAt\":null,\"version\":0}", raw);

        await AssertVersionConflict(
            await client.PutAsync($"/api/products/{old.Id}", TestJson.Update("OLD-1", 3)), old.Id!, 3);

        var updated = await (await client.PutAsync($"/api/products/{old.Id}", TestJson.Update("OLD-1", 0))).ReadProductAsync();
        Assert.Equal(1, updated.Version);
        Assert.NotNull(updated.UpdatedAt);
    }

    // --- SKU duplicado ---------------------------------------------------------------------------------------

    [Fact]
    public async Task Post_with_existing_sku_returns_409()
    {
        var client = factory.CreateClientWithKey();
        await client.CreateProductAsync("DUP-POST");

        await AssertDuplicateSku(await client.PostAsync("/api/products", TestJson.Product("DUP-POST", "Outro")), "DUP-POST");
    }

    [Fact]
    public async Task Put_to_the_sku_of_another_product_returns_409()
    {
        var client = factory.CreateClientWithKey();
        await client.CreateProductAsync("DUP-PUT-A");
        var other = await client.CreateProductAsync("DUP-PUT-B");

        await AssertDuplicateSku(
            await client.PutAsync($"/api/products/{other.Id}", TestJson.Update("DUP-PUT-A", 0)), "DUP-PUT-A");
    }

    private DateTime NowInMillis()
    {
        var now = factory.Clock.GetUtcNow().UtcDateTime;
        return new DateTime(now.Ticks - (now.Ticks % TimeSpan.TicksPerMillisecond), DateTimeKind.Utc);
    }

    private static async Task AssertProductNotFound(HttpResponseMessage response, string id)
    {
        var root = await AssertProblem(response, HttpStatusCode.NotFound, "Product not found");
        Assert.Equal($"Product '{id}' was not found.", root.GetProperty("detail").GetString());
    }

    private static async Task AssertVersionConflict(HttpResponseMessage response, string id, long expectedVersion)
    {
        var root = await AssertProblem(response, HttpStatusCode.Conflict, "Version conflict");
        Assert.Equal(
            $"Product '{id}' was modified by another request (expected version {expectedVersion}).",
            root.GetProperty("detail").GetString());
        Assert.Equal(expectedVersion, root.GetProperty("expectedVersion").GetInt64());
    }

    private static async Task AssertDuplicateSku(HttpResponseMessage response, string sku)
    {
        JsonElement root = await AssertProblem(response, HttpStatusCode.Conflict, "SKU already exists");
        Assert.Equal($"A product with SKU '{sku}' already exists.", root.GetProperty("detail").GetString());
        Assert.Equal(sku, root.GetProperty("sku").GetString());
    }
}
