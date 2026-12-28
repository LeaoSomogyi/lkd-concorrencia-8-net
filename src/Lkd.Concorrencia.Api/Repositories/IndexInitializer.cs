using Lkd.Concorrencia.Api.Domain;
using MongoDB.Driver;

namespace Lkd.Concorrencia.Api.Repositories;

/// <summary>
/// Garante no startup os índices da coleção, declarados com expressões tipadas. Java: <c>@Indexed</c> na entidade +
/// <c>MongoPersistentEntityIndexResolver</c>.
/// </summary>
/// <remarks>
/// <para>
/// Um <see cref="IHostedService"/> termina o <c>StartAsync</c> ANTES de o servidor web aceitar conexões: não há janela em
/// que o POST funcione sem o índice único.
/// </para>
/// <para>
/// Criar um índice que já existe com a MESMA definição não faz nada. Nome ou opções diferentes dariam
/// <c>IndexOptionsConflict</c>, e os dois repos podem apontar para o mesmo banco: a definição é idêntica à do Java.
/// </para>
/// </remarks>
public sealed class IndexInitializer(IMongoDatabase database, ILogger<IndexInitializer> logger) : IHostedService
{
    public static IReadOnlyList<CreateIndexModel<Product>> Indexes { get; } =
    [
        new(Builders<Product>.IndexKeys.Ascending(p => p.Sku), new CreateIndexOptions { Name = "sku_unique", Unique = true }),
        new(Builders<Product>.IndexKeys.Ascending(p => p.Price), new CreateIndexOptions { Name = "price_asc" }),
    ];

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var collection = database.GetCollection<Product>(MongoProductRepository.CollectionName);
        var ready = new List<string>();

        // Um comando por índice, e não CreateManyAsync: com ele, SKUs repetidos impediriam também o price_asc.
        foreach (var index in Indexes)
        {
            try
            {
                ready.Add(await collection.Indexes.CreateOneAsync(index, cancellationToken: cancellationToken));
            }
            catch (MongoCommandException ex) when (MongoErrors.IsDuplicateKey(ex))
            {
                // Volume antigo com SKUs repetidos (os posts #1 a #5 não tinham o índice). Avisa e sobe: o resto da API
                // funciona. Qualquer outro erro não é capturado e derruba o startup.
                logger.LogWarning(
                    "Índice {IndexName} NÃO criado: a coleção {Collection} já tem SKUs repetidos, então o 409 de SKU "
                    + "duplicado não vai funcionar. Para começar com o banco limpo: docker compose down -v. Erro: {Error}",
                    index.Options.Name, MongoProductRepository.CollectionName, ex.Message);
            }
        }

        logger.LogInformation("Índices garantidos: {Indexes}", string.Join(", ", ready));
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
