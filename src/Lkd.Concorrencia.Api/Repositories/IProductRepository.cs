using Lkd.Concorrencia.Api.Domain;
using Lkd.Concorrencia.Api.Paging;

namespace Lkd.Concorrencia.Api.Repositories;

/// <summary>
/// O contrato do repositório, implementado pelo <see cref="MongoProductRepository"/> e, nos testes, por um fake em memória
/// (post #7).
/// </summary>
/// <remarks>
/// <para>Em todos os métodos, um id que não é ObjectId se comporta como "não existe".</para>
/// <para>
/// Tudo devolve <see cref="Task"/> e recebe um <see cref="CancellationToken"/>: o async precisa ir do controller ao driver. No
/// Java o <c>ProductRepository</c> é síncrono e fica como está; quem não prende a thread do sistema é a virtual thread.
/// </para>
/// </remarks>
public interface IProductRepository
{
    Task<Page<Product>> GetPageAsync(PageRequest request, CancellationToken cancellationToken = default);

    Task<Product?> GetByIdAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>O total de produtos da coleção: o "relatório" do <c>ExportService</c>.</summary>
    Task<long> CountAsync(CancellationToken cancellationToken = default);

    /// <exception cref="DuplicateSkuException">Já existe um produto com este SKU.</exception>
    Task<Product> AddAsync(Product product, CancellationToken cancellationToken = default);

    /// <summary>
    /// Altera só se o produto ainda estiver em <paramref name="expectedVersion"/>, e devolve o documento já
    /// alterado. <c>null</c>: nada casou (não existe, ou está em outra versão).
    /// </summary>
    /// <exception cref="DuplicateSkuException">O SKU pertence a OUTRO produto.</exception>
    Task<Product?> UpdateAsync(
        string id,
        ProductChanges changes,
        long expectedVersion,
        DateTime now,
        CancellationToken cancellationToken = default);

    /// <summary><c>false</c> se não encontrou.</summary>
    Task<bool> DeleteAsync(string id, CancellationToken cancellationToken = default);
}
