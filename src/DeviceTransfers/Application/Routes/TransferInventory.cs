using DeviceTransfers.Domain;
using FluentValidation;
using MediatR;

namespace DeviceTransfers.Application.Routes;

public sealed record TransferInventoryDto(int ProductId, int ToDepartmentId, string? ToWorker = null, string? Notes = null);

public static class TransferInventory
{
    public sealed record Command(TransferInventoryDto Dto) : IRequest<InventoryRouteDto>, ITransactionalRequest;

    public sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(x => x.Dto.ProductId).GreaterThan(0);
            RuleFor(x => x.Dto.ToDepartmentId).GreaterThan(0);
            RuleFor(x => x.Dto.ToWorker)
                .MaximumLength(InventoryRoute.WorkerMaxLength).WithMessage("Worker name cannot exceed 100 characters");
            RuleFor(x => x.Dto.Notes)
                .MaximumLength(InventoryRoute.NotesMaxLength).WithMessage("Notes cannot exceed 500 characters");
        }
    }

    public sealed class Handler(
        IInventoryRouteRepository repository,
        IProductCatalog productCatalog,
        IUnitOfWork unitOfWork,
        ICurrentUser currentUser) : IRequestHandler<Command, InventoryRouteDto>
    {
        public async Task<InventoryRouteDto> Handle(Command request, CancellationToken cancellationToken)
        {
            var dto = request.Dto;

            // Transfers of one product started together wait here for each other, so the later one sees the earlier
            // as pending
            await repository.LockProductTransfersAsync(dto.ProductId, cancellationToken);

            var product = await productCatalog.GetProductAsync(dto.ProductId, cancellationToken)
                ?? throw new NotFoundException($"Product {dto.ProductId} not found");

            // An item nobody can find cannot be handed over
            if (!product.IsPresent)
            {
                throw new RouteException($"Product {product.InventoryCode} is marked as not present and cannot be transferred.");
            }

            var toDepartment = await productCatalog.GetDepartmentAsync(dto.ToDepartmentId, cancellationToken)
                ?? throw new NotFoundException($"Department {dto.ToDepartmentId} not found");
            if (!toDepartment.IsActive)
            {
                throw new RouteException($"The department {toDepartment.Name} is inactive. Choose an active department.");
            }

            // Two open transfers could complete in either order and leave the product in the wrong place
            if (await repository.HasPendingRouteForProductAsync(product.Id, cancellationToken))
            {
                throw new RouteException("This product already has a pending transfer. Complete or delete it first.");
            }

            InventoryRoute.RequireMove(product.DepartmentId, product.Worker, toDepartment.Id, dto.ToWorker);

            var route = InventoryRoute.CreateTransfer(
                new ProductSnapshot(product.Id, product.InventoryCode, product.Model, product.Vendor, product.CategoryName, product.IsWorking),
                product.DepartmentId, product.DepartmentName, toDepartment.Id, toDepartment.Name,
                product.Worker, dto.ToWorker, dto.Notes, currentUser.Login);

            repository.Add(route);
            await unitOfWork.SaveChangesAsync(cancellationToken);

            return route.ToDto();
        }
    }
}
