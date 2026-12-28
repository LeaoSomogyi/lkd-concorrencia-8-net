namespace Lkd.Concorrencia.Api.Paging;

/// <summary>
/// O <c>sort</c> tem algo fora da lista branca. O <c>GlobalExceptionHandler</c> devolve o mesmo 400 dos erros de validação,
/// com <c>errors.sort</c>.
/// </summary>
public sealed class InvalidSortException() : Exception("sort must be one of: createdAt, id, name, price, stock");
