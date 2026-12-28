using Lkd.Concorrencia.Api.Configuration;
using Lkd.Concorrencia.Api.Services;
using Lkd.Concorrencia.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Lkd.Concorrencia.Tests;

/// <summary>Configuração inválida = o app não sobe.</summary>
public sealed class StartupTests
{
    [Fact]
    public void App_does_not_start_without_an_api_key()
    {
        using var factory = new ApiFactory();
        using var broken = factory.WithWebHostBuilder(builder => builder.UseSetting("App:ApiKey", "   "));

        // Só o fato de não subir: dependendo do instante, o WebApplicationFactory entrega a exceção original ou um
        // ObjectDisposedException do host que já caiu. A mensagem é conferida no teste de baixo.
        Assert.ThrowsAny<Exception>(() => broken.CreateClient());
    }

    [Fact]
    public void Startup_validation_explains_what_is_wrong()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["App:ApiKey"] = "" })
            .Build();
        using var services = new ServiceCollection().AddAppOptions(configuration).BuildServiceProvider();

        // É o que o host chama antes de iniciar os hosted services e o servidor web.
        var validator = services.GetRequiredService<IStartupValidator>();
        var exception = Assert.ThrowsAny<Exception>(() => validator.Validate());

        Assert.Contains("App:ApiKey é obrigatória", exception.ToString());
    }

    /// <summary>O modo errado só existe se alguém pedir.</summary>
    [Fact]
    public void Default_mode_is_async()
    {
        using var factory = new ApiFactory();

        Assert.Equal("async", factory.Services.GetRequiredService<SimulatedLatency>().Mode);
    }
}
