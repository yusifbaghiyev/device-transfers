namespace DeviceTransfers.Domain;

public interface IInventoryRouteRepository
{
    Task<InventoryRoute?> GetByIdAsync(int id, CancellationToken cancellationToken = default);

    // The product's transfers and history, newest first
    Task<IReadOnlyList<InventoryRoute>> GetByProductIdAsync(int productId, CancellationToken cancellationToken = default);

    // Makes other transfers of this product wait until the current transaction ends
    Task LockProductTransfersAsync(int productId, CancellationToken cancellationToken = default);

    Task<bool> HasPendingRouteForProductAsync(int productId, CancellationToken cancellationToken = default);

    // Tracked, so the caller can change or remove them
    Task<IReadOnlyList<InventoryRoute>> GetPendingTransfersForProductAsync(int productId, CancellationToken cancellationToken = default);

    Task<PagedResult<InventoryRoute>> GetAllAsync(int pageNumber, int pageSize, RouteListFilter filter, CancellationToken cancellationToken = default);

    void Add(InventoryRoute route);

    void Remove(InventoryRoute route);
}

/// <summary>Commands only save. The transaction is opened around them by TransactionBehavior.</summary>
public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
