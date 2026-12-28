using System.Net;
using System.Text.Json;
using Lkd.Concorrencia.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Lkd.Concorrencia.Tests;

public sealed class OpenApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Theory]
    [InlineData("/openapi/v1.json")]
    [InlineData("/swagger/index.html")]
    [InlineData("/swagger/swagger-ui.css")]
    [InlineData("/swagger/swagger-ui-bundle.js")]
    [InlineData("/swagger/index.js")]
    public async Task Swagger_routes_respond_without_api_key(string path)
    {
        var response = await factory.CreateClient().GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Swagger_redirects_to_the_ui()
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.GetAsync("/swagger");

        Assert.Equal(HttpStatusCode.MovedPermanently, response.StatusCode);
        Assert.Equal("swagger/index.html", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Document_has_info_and_api_key_scheme()
    {
        using var document = await GetDocumentAsync();
        var root = document.RootElement;

        var info = root.GetProperty("info");
        Assert.Equal("lkd-concorrencia-8-net", info.GetProperty("title").GetString());
        Assert.Equal("v1", info.GetProperty("version").GetString());
        Assert.Contains(
            "https://github.com/LeaoSomogyi/lkd-concorrencia-8-java",
            info.GetProperty("description").GetString());

        var scheme = root.GetProperty("components").GetProperty("securitySchemes").GetProperty("ApiKey");
        Assert.Equal("apiKey", scheme.GetProperty("type").GetString());
        Assert.Equal("header", scheme.GetProperty("in").GetString());
        Assert.Equal("X-Api-Key", scheme.GetProperty("name").GetString());

        Assert.False(root.TryGetProperty("security", out _), "Não pode haver segurança global.");
    }

    [Fact]
    public async Task Only_operations_with_RequireApiKey_have_security()
    {
        using var document = await GetDocumentAsync();

        var secured = new List<string>();
        foreach (var path in document.RootElement.GetProperty("paths").EnumerateObject())
        {
            foreach (var operation in path.Value.EnumerateObject())
            {
                if (!operation.Value.TryGetProperty("security", out var security))
                {
                    continue;
                }

                // Confere o CONTEÚDO: uma referência não resolvida vira "security": [{}].
                var requirement = Assert.Single(security.EnumerateArray());
                Assert.True(requirement.TryGetProperty("ApiKey", out _), $"security vazio em {path.Name}");
                secured.Add($"{operation.Name.ToUpperInvariant()} {path.Name}");
            }
        }

        Assert.Equal(
            new[]
            {
                "DELETE /api/products/{id}",
                "POST /api/products",
                "POST /api/products/{id}/labels",
                "PUT /api/products/{id}",
            },
            secured.Order(StringComparer.Ordinal));
    }

    /// <summary>Cada operação documenta os seus erros, e todo erro é <c>application/problem+json</c>.</summary>
    [Theory]
    [InlineData("/api/products", "get", "200 400")]
    [InlineData("/api/products", "post", "201 400 401 409 415")]
    [InlineData("/api/products/{id}", "get", "200 404")]
    [InlineData("/api/products/{id}", "put", "200 400 401 404 409 415")]
    [InlineData("/api/products/{id}", "delete", "204 401 404")]
    [InlineData("/api/products/{id}/availability", "get", "200 404")]
    [InlineData("/api/products/{id}/quote", "get", "200 400 404")]
    [InlineData("/api/products/{id}/labels", "post", "200 401 404")]
    [InlineData("/api/products/export", "get", "200 503")]
    [InlineData("/api/concurrency/threads", "get", "200")]
    [InlineData("/api/concurrency/counters", "get", "200")]
    public async Task Operations_document_their_errors(string path, string method, string expected)
    {
        using var document = await GetDocumentAsync();
        var responses = document.RootElement
            .GetProperty("paths").GetProperty(path).GetProperty(method).GetProperty("responses")
            .EnumerateObject()
            .ToList();

        Assert.Equal(expected.Split(' '), responses.Select(r => r.Name).Order(StringComparer.Ordinal));

        foreach (var response in responses.Where(r => r.Name != "204"))
        {
            var isError = string.CompareOrdinal(response.Name, "400") >= 0;
            var content = Assert.Single(response.Value.GetProperty("content").EnumerateObject());
            Assert.Equal(isError ? "application/problem+json" : "application/json", content.Name);

            if (isError)
            {
                var schema = content.Value.GetProperty("schema").GetProperty("$ref").GetString();
                Assert.EndsWith(response.Name == "400" ? "/ValidationProblemDetails" : "/ProblemDetails", schema);
            }
        }
    }

    /// <summary>As regras chegam ao documento sem configuração, e o PUT leva também as que ele herda.</summary>
    [Theory]
    [InlineData("ProductRequest", false)]
    [InlineData("ProductUpdateRequest", true)]
    public async Task Request_schemas_carry_the_validation_rules(string schema, bool hasVersion)
    {
        using var document = await GetDocumentAsync();
        var properties = GetSchemaProperties(document, schema);

        AssertProperty(properties, "name", "string", "\"Teclado\"");
        AssertProperty(properties, "sku", "string", "\"KB-001\"");
        AssertProperty(properties, "price", "number", "199.90");
        AssertProperty(properties, "stock", "integer", "10");

        Assert.Equal(100, properties.GetProperty("name").GetProperty("maxLength").GetInt32());
        Assert.Equal("^[A-Z0-9-]{3,20}$", properties.GetProperty("sku").GetProperty("pattern").GetString());
        Assert.Equal(0m, properties.GetProperty("price").GetProperty("exclusiveMinimum").GetDecimal());
        Assert.Equal(100000, properties.GetProperty("stock").GetProperty("maximum").GetInt32());

        Assert.Equal(hasVersion, properties.TryGetProperty("version", out var version));
        if (hasVersion)
        {
            AssertProperty(properties, "version", "integer", "0");
            Assert.Equal(0m, version.GetProperty("minimum").GetDecimal());
        }
    }

    [Fact]
    public async Task Quote_documents_the_possible_modes()
    {
        using var document = await GetDocumentAsync();
        var mode = document.RootElement
            .GetProperty("paths").GetProperty("/api/products/{id}/quote").GetProperty("get").GetProperty("parameters")
            .EnumerateArray()
            .Single(parameter => parameter.GetProperty("name").GetString() == "mode");

        Assert.Equal(
            new[] { "parallel", "sequential" },
            mode.GetProperty("schema").GetProperty("enum").EnumerateArray().Select(value => value.GetString()));
    }

    [Fact]
    public async Task Labels_has_no_request_body()
    {
        using var document = await GetDocumentAsync();
        var labels = document.RootElement.GetProperty("paths").GetProperty("/api/products/{id}/labels").GetProperty("post");

        Assert.False(labels.TryGetProperty("requestBody", out _));
    }

    [Theory]
    [InlineData("/api/products", "page size sort")]
    [InlineData("/api/products/{id}/quote", "mode slow")]
    public async Task Query_strings_document_their_parameters(string path, string expected)
    {
        using var document = await GetDocumentAsync();
        var parameters = document.RootElement
            .GetProperty("paths").GetProperty(path).GetProperty("get").GetProperty("parameters")
            .EnumerateArray()
            .Where(parameter => parameter.GetProperty("in").GetString() == "query")
            .ToList();

        Assert.Equal(
            expected.Split(' '),
            parameters.Select(p => p.GetProperty("name").GetString()!).Order(StringComparer.Ordinal));
        Assert.All(parameters, parameter =>
        {
            Assert.NotEmpty(parameter.GetProperty("description").GetString()!);
            Assert.False(parameter.TryGetProperty("required", out var required) && required.GetBoolean());
        });
    }

    [Fact]
    public async Task Document_lists_the_api_endpoints_but_not_swagger_itself()
    {
        using var document = await GetDocumentAsync();

        Assert.Equal(
            new[]
            {
                "/api/concurrency/counters",
                "/api/concurrency/threads",
                "/api/products",
                "/api/products/export",
                "/api/products/{id}",
                "/api/products/{id}/availability",
                "/api/products/{id}/labels",
                "/api/products/{id}/quote",
                "/health",
            },
            document.RootElement.GetProperty("paths").EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
    }

    private static JsonElement GetSchemaProperties(JsonDocument document, string schema) =>
        document.RootElement.GetProperty("components").GetProperty("schemas").GetProperty(schema).GetProperty("properties");

    private static void AssertProperty(JsonElement properties, string name, string type, string rawExample)
    {
        var property = properties.GetProperty(name);
        Assert.Equal(type, property.GetProperty("type").GetString());
        Assert.Equal(rawExample, Assert.Single(property.GetProperty("examples").EnumerateArray()).GetRawText());
    }

    private async Task<JsonDocument> GetDocumentAsync() =>
        JsonDocument.Parse(await factory.CreateClient().GetStringAsync("/openapi/v1.json"));
}
