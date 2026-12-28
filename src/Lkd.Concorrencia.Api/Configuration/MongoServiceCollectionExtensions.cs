using Lkd.Concorrencia.Api.Repositories;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Driver;
using MongoDB.Driver.Core.Events;

namespace Lkd.Concorrencia.Api.Configuration;

public static class MongoServiceCollectionExtensions
{
    /// <summary>Quantas operações podem esperar por uma conexão do pool antes de o driver recusar.</summary>
    public const int WaitQueueSize = 10_000;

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

            // O driver .NET recusa (MongoWaitQueueFullException) quem chega com a fila de espera cheia; por padrão ela tem
            // 5x o pool (500). Com async/await, 1.000 requisições chegam juntas ao banco e o excedente virava erro. O driver
            // Java não tem esse limite. O pool continua em 100 nos dois lados: só a fila cresce.
            // Obsoleta no driver 3.x ("será removida"), mas é o ajuste da fila que existe no 3.14.2. Rever ao atualizar o pacote.
#pragma warning disable CS0618
            settings.WaitQueueSize = WaitQueueSize;
#pragma warning restore CS0618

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
