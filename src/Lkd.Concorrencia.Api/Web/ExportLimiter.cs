using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Lkd.Concorrencia.Api.Web;

/// <summary>
/// Peça 7: 2 exportações rodando, 2 na fila (por ordem de chegada) e 503 para o resto. PRONTO no ASP.NET Core: o limite age
/// na porta, antes do controller, e a fila tem tamanho.
/// </summary>
/// <remarks>
/// Java: o <c>@ConcurrencyLimit</c> do Spring espera ou rejeita, mas não tem "até M na fila". No repo irmão é o
/// <c>ExportLimitInterceptor</c>, com um <c>Semaphore</c> justo e um contador de espera.
/// </remarks>
public static class ExportLimiter
{
    public const string PolicyName = "export";
    public const int PermitLimit = 2;
    public const int QueueLimit = 2;
    public const string BusyTitle = "Too many concurrent requests";
    public const string BusyDetail = "The export is busy. Try again in a moment.";

    private const int RetryAfterSeconds = 1;

    public static IServiceCollection AddExportLimiter(this IServiceCollection services) =>
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status503ServiceUnavailable; // já é o padrão; fica à vista
            options.OnRejected = WriteBusyAsync;

            options.AddConcurrencyLimiter(PolicyName, limiter =>
            {
                limiter.PermitLimit = PermitLimit;
                limiter.QueueLimit = QueueLimit;
                limiter.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
            });
        });

    /// <summary>
    /// Sem isto o 503 sairia sem corpo, e o <c>UseStatusCodePages</c> o completaria com o texto genérico "Service
    /// Unavailable". O <c>type</c>, o <c>instance</c> e o <c>correlationId</c> saem do mesmo caminho dos outros erros.
    /// </summary>
    private static async ValueTask WriteBusyAsync(OnRejectedContext context, CancellationToken cancellationToken)
    {
        var httpContext = context.HttpContext;

        httpContext.Response.Headers.RetryAfter = RetryAfterSeconds.ToString(CultureInfo.InvariantCulture);

        await httpContext.RequestServices.GetRequiredService<IProblemDetailsService>().TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status503ServiceUnavailable,
                Title = BusyTitle,
                Detail = BusyDetail,
            },
        });
    }
}
