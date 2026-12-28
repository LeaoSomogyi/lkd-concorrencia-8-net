using System.Net;
using Lkd.Concorrencia.Tests.Infrastructure;
using static Lkd.Concorrencia.Tests.Infrastructure.ProblemAssertions;

namespace Lkd.Concorrencia.Tests;

/// <summary>As regras do post #6 no POST e no PUT (que as herda), mais a <c>version</c>.</summary>
public sealed class ValidationTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string AnyId = "665f1f77bcf86cd799439011";
    private const string SkuFormat = "sku must be 3 to 20 characters: A-Z, 0-9 or '-'";
    private const string PriceDigits = "price must have at most 6 integer digits and 2 decimals";

    [Theory]
    [InlineData(
        """{"name":"","sku":"","price":0,"stock":-1}""",
        """{"name":["name is required"],"price":["price must be greater than 0"],"sku":["sku is required"],"stock":["stock must be between 0 and 100000"]}""")]
    [InlineData(
        "{}",
        """{"name":["name is required"],"price":["price is required"],"sku":["sku is required"],"stock":["stock is required"]}""")]
    [InlineData(
        """{"name":"   ","sku":"   ","price":-0.001,"stock":100001}""",
        $$"""{"name":["name is required"],"price":["price must be greater than 0","{{PriceDigits}}"],"sku":["sku is required","{{SkuFormat}}"],"stock":["stock must be between 0 and 100000"]}""")]
    public async Task Post_with_invalid_body_returns_400(string body, string errors) =>
        await AssertValidationProblem(
            await factory.CreateClientWithKey().PostAsync("/api/products", TestJson.Body(body)), errors);

    [Fact]
    public async Task Name_has_at_most_100_characters() =>
        await AssertValidationProblem(
            await factory.CreateClientWithKey().PostAsync("/api/products", TestJson.Product("NAME-101", new string('a', 101))),
            """{"name":["name must have at most 100 characters"]}""");

    [Fact]
    public async Task Trailing_zeros_are_valid()
    {
        var response = await factory.CreateClientWithKey().PostAsync(
            "/api/products",
            TestJson.Body("""{"name":"Teclado","sku":"ZEROS-1","price":199.900,"stock":0}"""));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    /// <summary>O produto nem existe: a validação vem antes da busca, e a resposta é 400, não 404.</summary>
    [Theory]
    [InlineData(
        "{}",
        """{"name":["name is required"],"price":["price is required"],"sku":["sku is required"],"stock":["stock is required"],"version":["version is required"]}""")]
    [InlineData(
        """{"name":"X","sku":"XYZ-1","price":1,"stock":1}""",
        """{"version":["version is required"]}""")]
    [InlineData(
        """{"name":"X","sku":"x","price":1,"stock":1,"version":-1}""",
        $$"""{"sku":["{{SkuFormat}}"],"version":["version must be greater than or equal to 0"]}""")]
    public async Task Put_with_invalid_body_returns_400(string body, string errors) =>
        await AssertValidationProblem(
            await factory.CreateClientWithKey().PutAsync($"/api/products/{AnyId}", TestJson.Body(body)), errors);

    [Theory]
    [InlineData("""{"name":""")]
    [InlineData("""{"name":"Teclado","sku":"KB-001","price":"abc","stock":1}""")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("")]
    public async Task Unreadable_body_returns_Invalid_JSON_without_errors(string body) =>
        await AssertInvalidJson(await factory.CreateClientWithKey().PostAsync("/api/products", TestJson.Body(body)));
}
