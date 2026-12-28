using System.ComponentModel.DataAnnotations;

namespace Lkd.Concorrencia.Api.Configuration;

/// <summary>
/// Seção <c>App</c> do appsettings. Sobrescrevível por variável de ambiente: <c>App__ApiKey</c>. Validada no STARTUP
/// (<see cref="AppOptionsExtensions.AddAppOptions"/>).
/// </summary>
/// <remarks>Java: <c>@ConfigurationProperties("app") @Validated record AppProperties(@NotBlank String apiKey)</c>.</remarks>
public sealed class AppOptions
{
    public const string SectionName = "App";

    [Required(ErrorMessage = "App:ApiKey é obrigatória (env App__ApiKey).")]
    public string ApiKey { get; set; } = string.Empty;

    public ConcurrencyOptions Concurrency { get; set; } = new();
}

public sealed class ConcurrencyOptions
{
    /// <summary>
    /// Peça 2, o MODO ERRADO, só para medir (<c>App__Concurrency__BlockingCalls=true</c>): cada espera prende a thread do
    /// pool, como faz um <c>.Result</c> esquecido no meio do caminho.
    /// </summary>
    /// <remarks>
    /// Java: <c>APP_VIRTUAL_THREADS=false</c>. Lá o modo certo é uma linha de configuração; aqui é o código inteiro ser
    /// <c>async</c>, e por isso o "errado" precisou ser escrito de propósito.
    /// </remarks>
    public bool BlockingCalls { get; set; }
}

public static class AppOptionsExtensions
{
    /// <summary>
    /// Bind + validação. Sem o <c>ValidateOnStart</c>, a configuração errada só apareceria na primeira requisição que
    /// lesse as options; com ele, o app NÃO SOBE.
    /// </summary>
    public static IServiceCollection AddAppOptions(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AppOptions>()
            .Bind(configuration.GetSection(AppOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        return services;
    }
}
