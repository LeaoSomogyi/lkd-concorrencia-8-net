namespace Lkd.Concorrencia.Api.Dtos;

/// <summary>Peça 2: <c>{ "productId", "available", "stock" }</c>, nesta ordem.</summary>
public sealed record AvailabilityResponse(string ProductId, bool Available, int Stock);
