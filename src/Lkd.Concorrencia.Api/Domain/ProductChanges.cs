namespace Lkd.Concorrencia.Api.Domain;

/// <summary>Os campos que o PUT substitui. O que não está aqui (id, <c>createdAt</c>) não tem como ser alterado.</summary>
public sealed record ProductChanges(string Name, string Sku, decimal Price, int Stock);
