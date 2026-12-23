using DeviceTransfers.Domain;
using MediatR;

namespace DeviceTransfers.Application.Routes;

public static class CompleteRoute
{
    public sealed record Command(int Id) : IRequest, ITransactionalRequest;

    public sealed class Handler(
        IInventoryRouteRepository repository,
        IUnitOfWork unitOfWork,
        IProductCatalog productCatalog,
        IProductTransfers productTransfers,
        ICurrentUser currentUser) : IRequestHandler<Command>
    {
        public async Task Handle(Command request, CancellationToken cancellationToken)
        {
            var route = await repository.GetByIdAsync(request.Id, cancellationToken)
                ?? throw new NotFoundException($"Transfer with ID {request.Id} not found");

            if (route.IsCompleted)
            {
                throw new RouteException("Transfer is already completed");
            }

            // The destination may have been deactivated or deleted since the transfer was made
            var destination = await productCatalog.GetDepartmentAsync(route.ToDepartmentId, cancellationToken);
            if (destination is not { IsActive: true })
            {
                throw new RouteException($"The department {route.ToDepartmentName} is no longer available. Change the transfer's destination before completing it.");
            }

            // The history shows the product as it is now, not as it was when the transfer was made
            var product = await productCatalog.GetProductAsync(route.ProductSnapshot.ProductId, cancellationToken)
                ?? throw new RouteException("The product of this transfer has been deleted. Delete the transfer instead.");
            if (!product.IsPresent)
            {
                throw new RouteException($"Product {product.InventoryCode} is marked as not present and cannot be transferred.");
            }

            route.RefreshSource(
                new ProductSnapshot(product.Id, product.InventoryCode, product.Model, product.Vendor, product.CategoryName, product.IsWorking),
                product.DepartmentId, product.DepartmentName, product.Worker);
            InventoryRoute.RequireMove(product.DepartmentId, product.Worker, route.ToDepartmentId, route.ToWorker);

            route.Complete(currentUser.Login);

            // The row version makes a second completion that runs at the same time fail here, so the product never
            // moves twice
            await unitOfWork.SaveChangesAsync(cancellationToken);

            // Same transaction, so the transfer is never marked complete without the product moving
            await productTransfers.ApplyTransferAsync(route.ProductSnapshot.ProductId, route.ToDepartmentId, route.ToWorker, cancellationToken);
        }
    }
}
