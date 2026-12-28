using Lkd.Concorrencia.Api.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;

namespace Lkd.Concorrencia.Tests;

public sealed class MongoWaitQueueTests
{
    [Fact]
    public void Wait_queue_fits_more_than_a_thousand_waiting_requests()
    {
        var services = new ServiceCollection();
        services.AddOptions();
        services.AddMongo(new ConfigurationBuilder().Build());
        using var provider = services.BuildServiceProvider();

        var settings = provider.GetRequiredService<IMongoClient>().Settings;

#pragma warning disable CS0618
        Assert.Equal(MongoServiceCollectionExtensions.WaitQueueSize, settings.WaitQueueSize);
#pragma warning restore CS0618
        Assert.Equal(100, settings.MaxConnectionPoolSize);
    }
}
