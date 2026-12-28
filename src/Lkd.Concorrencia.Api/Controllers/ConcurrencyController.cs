using Lkd.Concorrencia.Api.Dtos;
using Lkd.Concorrencia.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace Lkd.Concorrencia.Api.Controllers;

/// <summary>Peça 1 (em que thread eu estou?) e os contadores da peça 5.</summary>
[ApiController]
[Route("api/concurrency")]
public sealed class ConcurrencyController(SimulatedLatency latency, SupplierCounters counters) : ControllerBase
{
    private const int DelayMs = 50;

    /// <remarks>
    /// Em modo <c>async</c>, <c>sameThread</c> pode dar <c>true</c> ou <c>false</c>: quem continua depois do <c>await</c> é
    /// qualquer thread livre do pool. No Java é sempre <c>true</c>, porque a requisição tem UMA virtual thread; lá, o que pode
    /// mudar é o carrier.
    /// </remarks>
    [HttpGet("threads")]
    [EndpointSummary("Em que thread a requisição roda, antes e depois de uma espera de 50 ms")]
    [ProducesResponseType<ThreadsResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ThreadsResponse>> GetThreads(CancellationToken cancellationToken)
    {
        var before = ThreadSnapshot.Capture();
        await latency.WaitAsync(DelayMs, cancellationToken);
        var after = ThreadSnapshot.Capture();

        return Ok(new ThreadsResponse(
            HealthController.Stack,
            latency.Mode,
            before,
            after,
            SameThread: before.ThreadId == after.ThreadId));
    }

    [HttpGet("counters")]
    [EndpointSummary("Chamadas a fornecedores desde o startup: iniciadas, concluídas e canceladas")]
    [ProducesResponseType<CountersResponse>(StatusCodes.Status200OK)]
    public ActionResult<CountersResponse> GetCounters() => Ok(counters.Read());
}
