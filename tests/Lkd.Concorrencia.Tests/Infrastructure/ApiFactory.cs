using Lkd.Concorrencia.Api.Repositories;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using MongoDB.Driver;

namespace Lkd.Concorrencia.Tests.Infrastructure;

/// <summary>
/// Sobe a API inteira em memória (TestServer) a partir do <c>Program</c> real, com <c>ValidateScopes</c>,
/// <c>ValidateOnBuild</c> e <c>ValidateOnStart</c> ligados, trocando só o que encosta no Mongo.
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>
{
    public const string ApiKey = "test-api-key";

    /// <summary>Hora inicial dos testes, com fração de milissegundo de propósito: a API tem de truncar em ms.</summary>
    public static readonly DateTimeOffset Start = new DateTimeOffset(2026, 12, 25, 12, 0, 0, 123, TimeSpan.Zero).AddTicks(4567);

    /// <summary>O relógio que a aplicação enxerga.</summary>
    public FixedTimeProvider Clock { get; } = new(Start);

    /// <summary>O "banco" desta factory.</summary>
    public InMemoryProductRepository Store { get; } = new();

    /// <summary>Um cliente com a chave certa.</summary>
    public HttpClient CreateClientWithKey()
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", ApiKey);
        return client;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        // Chega ao Program como argumento de linha de comando: vence o appsettings.json.
        builder.UseSetting("App:ApiKey", ApiKey);

        builder.ConfigureTestServices(services =>
        {
            // 1) Sem Mongo: nem o client, nem o database, nem o repository, nem a criação dos índices no startup.
            //    Se sobrasse alguém dependendo deles, o ValidateOnBuild derrubaria a factory.
            services.RemoveAll<IMongoClient>();
            services.RemoveAll<IMongoDatabase>();
            services.RemoveAll<IProductRepository>();
            foreach (var descriptor in services
                .Where(d => d.ServiceType == typeof(IHostedService) && d.ImplementationType == typeof(IndexInitializer))
                .ToList())
            {
                services.Remove(descriptor);
            }

            // 2) O fake em memória e o relógio (último registro vence).
            services.AddSingleton<IProductRepository>(Store);
            services.AddSingleton<TimeProvider>(Clock);
        });
    }
}
