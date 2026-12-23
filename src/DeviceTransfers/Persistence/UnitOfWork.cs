using DeviceTransfers.Domain;

namespace DeviceTransfers.Persistence;

public sealed class UnitOfWork(InventoryDbContext context) : IUnitOfWork
{
    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => context.SaveChangesAsync(cancellationToken);
}
