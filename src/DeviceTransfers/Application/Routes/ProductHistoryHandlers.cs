using DeviceTransfers.Domain;
using MediatR;

namespace DeviceTransfers.Application.Routes;

/// <summary>
/// Records every product change as a completed route. It runs inside the product command's transaction, so a
/// product is never saved without its history entry.
/// </summary>
public sealed class ProductHistoryHandlers(IInventoryRouteRepository repository, IUnitOfWork unitOfWork) :
    INotificationHandler<ProductCreatedEvent>,
    INotificationHandler<ProductUpdatedEvent>,
    INotificationHandler<ProductDeletedEvent>
{
    public async Task Handle(ProductCreatedEvent notification, CancellationToken cancellationToken)
    {
        var product = notification.Product;

        var route = InventoryRoute.CreateNewInventory(
            Snapshot(product), product.DepartmentId, product.DepartmentName, product.Worker, product.IsNewItem, "Added to the inventory");

        await SaveAsync(route, cancellationToken);
    }

    public async Task Handle(ProductUpdatedEvent notification, CancellationToken cancellationToken)
    {
        var before = notification.Before;
        var after = notification.After;

        // A pending transfer shows and completes under the product's current details and place
        foreach (var pending in await repository.GetPendingTransfersForProductAsync(after.ProductId, cancellationToken))
        {
            pending.RefreshSource(Snapshot(after), after.DepartmentId, after.DepartmentName, after.Worker);
        }

        var route = InventoryRoute.CreateUpdate(
            new ExistingProduct(before.DepartmentId, before.DepartmentName, before.Worker),
            Snapshot(after), after.DepartmentId, after.DepartmentName, after.Worker,
            $"Product updated: {notification.Changes}");

        await SaveAsync(route, cancellationToken);
    }

    public async Task Handle(ProductDeletedEvent notification, CancellationToken cancellationToken)
    {
        var product = notification.Product;

        // A transfer of a deleted product could never be completed, so it goes with the product
        await repository.LockProductTransfersAsync(product.ProductId, cancellationToken);
        foreach (var pending in await repository.GetPendingTransfersForProductAsync(product.ProductId, cancellationToken))
        {
            repository.Remove(pending);
        }

        var route = InventoryRoute.CreateRemoval(
            Snapshot(product), product.DepartmentId, product.DepartmentName, product.Worker ?? "No Worker",
            notification.RemovedBy, $"Product removed by {notification.RemovedBy}");

        await SaveAsync(route, cancellationToken);
    }

    private static ProductSnapshot Snapshot(ProductState product) =>
        new(product.ProductId, product.InventoryCode, product.Model, product.Vendor, product.CategoryName, product.IsWorking);

    private async Task SaveAsync(InventoryRoute route, CancellationToken cancellationToken)
    {
        route.Complete();
        repository.Add(route);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
