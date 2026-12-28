namespace Lkd.Concorrencia.Api.Dtos;

/// <summary>
/// Peça 3. <c>Complete</c> é <c>false</c> quando algum fornecedor passou do prazo; <c>ElapsedMs</c> mede só a consulta aos
/// fornecedores.
/// </summary>
public sealed record QuoteResponse(
    string ProductId,
    string Mode,
    bool Complete,
    long ElapsedMs,
    BestOffer? BestOffer,
    IReadOnlyList<SupplierOffer> Offers);

public sealed record BestOffer(string Supplier, decimal Price);

/// <summary><c>Status</c>: <see cref="Ok"/> ou <see cref="Timeout"/>. No timeout, o preço e o correlation id são nulos.</summary>
public sealed record SupplierOffer(string Supplier, string Status, decimal? Price, string? CorrelationId)
{
    public const string Ok = "OK";
    public const string Timeout = "TIMEOUT";

    public static SupplierOffer TimedOut(string supplier) => new(supplier, Timeout, null, null);
}

/// <summary>Os valores de <c>?mode=</c>. Ausente ou vazio vale <see cref="Parallel"/>.</summary>
public static class QuoteMode
{
    public const string Parallel = "parallel";
    public const string Sequential = "sequential";
    public const string Pattern = "^(parallel|sequential)$";
    public const string PatternMessage = "mode must be one of: parallel, sequential";
}
