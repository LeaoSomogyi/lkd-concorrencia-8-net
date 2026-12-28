namespace Lkd.Concorrencia.Api.Dtos;

/// <summary>Peça 6. <c>Concurrent</c>: impressões em curso, contando com esta. <c>WaitedMs</c>: tempo até chegar a vez.</summary>
public sealed record LabelResponse(string ProductId, string Sku, int Concurrent, long WaitedMs);
