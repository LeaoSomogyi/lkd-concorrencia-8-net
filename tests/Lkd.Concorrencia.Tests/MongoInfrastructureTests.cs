using System.Net;
using Lkd.Concorrencia.Api.Repositories;
using Lkd.Concorrencia.Tests.Infrastructure;
using MongoDB.Bson;
using MongoDB.Driver;
using MongoDB.Driver.Core.Clusters;
using MongoDB.Driver.Core.Connections;
using MongoDB.Driver.Core.Servers;

namespace Lkd.Concorrencia.Tests;

/// <summary>A definição dos índices e o classificador "é duplicidade?". O caminho real fica com o smoke, no Docker.</summary>
public sealed class MongoInfrastructureTests
{
    [Fact]
    public void Indexes_are_the_same_as_in_the_Java_repo()
    {
        Assert.Collection(
            IndexInitializer.Indexes,
            sku =>
            {
                Assert.Equal(new BsonDocument("sku", 1), sku.Keys.Render());
                Assert.Equal("sku_unique", sku.Options.Name);
                Assert.True(sku.Options.Unique);
            },
            price =>
            {
                Assert.Equal(new BsonDocument("price", 1), price.Keys.Render());
                Assert.Equal("price_asc", price.Options.Name);
                Assert.Null(price.Options.Unique);
            });

        // Opção explícita, mesmo com o valor padrão, já é outra definição: IndexOptionsConflict no banco compartilhado.
        Assert.All(IndexInitializer.Indexes, index =>
        {
            Assert.Null(index.Options.Sparse);
            Assert.Null(index.Options.Collation);
            Assert.Null(index.Options.ExpireAfter);
        });
    }

    [Fact]
    public void Only_the_DuplicateKey_category_is_a_duplicate()
    {
        Assert.True(MongoErrors.IsDuplicateKey(ServerErrorCategory.DuplicateKey));
        Assert.False(MongoErrors.IsDuplicateKey(ServerErrorCategory.Uncategorized));
        Assert.False(MongoErrors.IsDuplicateKey(ServerErrorCategory.ExecutionTimeout));
        Assert.False(MongoErrors.IsDuplicateKey((ServerErrorCategory?)null)); // só writeConcernError, sem writeError
    }

    [Theory]
    [InlineData("findAndModify", 11000, "E11000 duplicate key error collection: lkd.products index: sku_unique", true)]
    [InlineData("createIndexes", 11000, "Index build failed: E11000 duplicate key error collection: lkd.products", true)]
    [InlineData("createIndexes", 85, "Index already exists with a different name: outro", false)]   // IndexOptionsConflict
    [InlineData("createIndexes", 86, "An existing index has the same name as the requested index", false)]
    public void Command_error_is_classified_by_code(string command, int code, string message, bool duplicate)
    {
        var exception = new MongoCommandException(
            new ConnectionId(new ServerId(new ClusterId(1), new DnsEndPoint("localhost", 27017))),
            $"Command {command} failed: {message}.",
            new BsonDocument(command, "products"),
            new BsonDocument { { "ok", 0 }, { "code", code }, { "errmsg", message } });

        Assert.Equal(duplicate, MongoErrors.IsDuplicateKey(exception));
    }
}
