using Lkd.Concorrencia.Api.Domain;
using Lkd.Concorrencia.Api.Paging;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Lkd.Concorrencia.Api.Repositories;

/// <summary>
/// Implementação com o driver oficial <c>MongoDB.Driver</c>: um método por operação, cada um à vista. Scoped; o
/// <see cref="IMongoClient"/> e o <see cref="IMongoDatabase"/> são singleton (pool de conexões, thread-safe).
/// </summary>
/// <remarks>
/// Os <c>try/catch</c> daqui traduzem "chave duplicada" em <see cref="DuplicateSkuException"/>.
/// No Java o Spring Data já entrega <c>DuplicateKeyException</c>, venha de qual operação vier.
/// </remarks>
public sealed class MongoProductRepository(IMongoDatabase database) : IProductRepository
{
    public const string CollectionName = "products";

    // O padrão do driver é Before: sem isto, o PUT responderia o documento ANTIGO. Java: FindAndModifyOptions.returnNew(true).
    private static readonly FindOneAndUpdateOptions<Product> ReturnUpdated = new() { ReturnDocument = ReturnDocument.After };

    private readonly IMongoCollection<Product> _collection = database.GetCollection<Product>(CollectionName);

    public async Task<Page<Product>> GetPageAsync(PageRequest request, CancellationToken cancellationToken = default)
    {
        // O skip do driver é int. Uma página tão distante está vazia de qualquer jeito: nem consulta, só conta.
        var products = request.Offset > int.MaxValue
            ? new List<Product>()
            : await _collection
                .Find(Builders<Product>.Filter.Empty)
                .Sort(ProductQueries.Sort(request.Sort))
                .Skip((int)request.Offset)
                .Limit(request.Size)
                .ToListAsync(cancellationToken);

        var total = await PageTotals.ResolveAsync(
            request,
            products.Count,
            () => CountAsync(cancellationToken));

        return new Page<Product>(products, request, total);
    }

    public async Task<Product?> GetByIdAsync(string id, CancellationToken cancellationToken = default)
    {
        // Id que não é ObjectId => tratamos como "não encontrado" (404), igual ao repo Java.
        if (!ObjectId.TryParse(id, out _))
        {
            return null;
        }

        return await _collection.Find(ProductQueries.ById(id)).FirstOrDefaultAsync(cancellationToken);
    }

    public Task<long> CountAsync(CancellationToken cancellationToken = default) =>
        _collection.CountDocumentsAsync(Builders<Product>.Filter.Empty, cancellationToken: cancellationToken);

    public async Task<Product> AddAsync(Product product, CancellationToken cancellationToken = default)
    {
        // Gera o ObjectId no cliente (explícito, sem depender de convenção do driver).
        product.Id ??= ObjectId.GenerateNewId().ToString();

        try
        {
            await _collection.InsertOneAsync(product, cancellationToken: cancellationToken);
        }
        catch (MongoWriteException ex) when (MongoErrors.IsDuplicateKey(ex))
        {
            throw new DuplicateSkuException(product.Sku, ex);
        }

        return product;
    }

    public async Task<Product?> UpdateAsync(
        string id,
        ProductChanges changes,
        long expectedVersion,
        DateTime now,
        CancellationToken cancellationToken = default)
    {
        if (!ObjectId.TryParse(id, out _))
        {
            return null;
        }

        try
        {
            // Conferir a versão, gravar e devolver o resultado numa ida só. O UpdateOneAsync não devolve o documento.
            return await _collection.FindOneAndUpdateAsync(
                ProductQueries.ByIdAndVersion(id, expectedVersion),
                ProductQueries.Replace(changes, now),
                ReturnUpdated,
                cancellationToken);
        }
        // PEGADINHA: aqui a duplicidade chega como MongoCommandException, e não como MongoWriteException (a do insert):
        // findAndModify é um COMANDO, não uma operação de escrita. Capturar só a outra transformaria o 409 em 500.
        catch (MongoCommandException ex) when (MongoErrors.IsDuplicateKey(ex))
        {
            throw new DuplicateSkuException(changes.Sku, ex);
        }
    }

    public async Task<bool> DeleteAsync(string id, CancellationToken cancellationToken = default)
    {
        if (!ObjectId.TryParse(id, out _))
        {
            return false;
        }

        var result = await _collection.DeleteOneAsync(ProductQueries.ById(id), cancellationToken);

        return result.DeletedCount > 0;
    }
}
