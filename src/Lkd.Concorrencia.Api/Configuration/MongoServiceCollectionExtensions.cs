using Lkd.Concorrencia.Api.Repositories;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Driver;
using MongoDB.Driver.Core.Events;

namespace Lkd.Concorrencia.Api.Configuration;

public static class MongoServiceCollectionExtensions
{
    /// <summary>
    /// MongoDB: <see cref="IMongoClient"/> e <see cref="IMongoDatabase"/> como <b>singleton</b> (o client mantém o pool de
    /// conexões e é thread-safe), o repository como scoped e a criação dos índices no startup.
    /// </summary>
    public static IServiceCollection AddMongo(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<MongoOptions>(configuration.GetSection(MongoOptions.SectionName));

        services.AddSingleton<IMongoClient>(sp =>
        {
            var connectionString = configuration.GetConnectionString(MongoOptions.ConnectionStringName);
            var settings = MongoClientSettings.FromConnectionString(string.IsNullOrWhiteSpace(connectionString)
                ? MongoOptions.DefaultConnectionString
                : connectionString);

            if (sp.GetRequiredService<IOptions<MongoOptions>>().Value.LogCommands)
            {
                LogCommands(settings, sp.GetRequiredService<ILoggerFactory>().CreateLogger("MongoCommands"));
            }

            return new MongoClient(settings);
        });

        services.AddSingleton<IMongoDatabase>(sp =>
        {
            var options = sp.GetRequiredService<IOptions<MongoOptions>>().Value;
            return sp.GetRequiredService<IMongoClient>().GetDatabase(options.Database);
        });

        services.AddScoped<IProductRepository, MongoProductRepository>();
        services.AddHostedService<IndexInitializer>();

        return services;
    }

    /// <summary>
    /// O evento é publicado pelo driver logo antes de cada comando sair. Desligado, não há custo: ninguém assina.
    /// </summary>
    private static void LogCommands(MongoClientSettings settings, ILogger logger) =>
        settings.ClusterConfigurator = cluster => cluster.Subscribe<CommandStartedEvent>(started =>
            logger.LogInformation("{CommandName}: {Command}", started.CommandName, started.Command.ToJson()));
}
