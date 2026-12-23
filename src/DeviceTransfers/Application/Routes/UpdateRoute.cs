using DeviceTransfers.Domain;
using FluentValidation;
using MediatR;

namespace DeviceTransfers.Application.Routes;

// A field that was not sent keeps its value. A worker or notes sent blank are cleared
public sealed record UpdateRouteDto(int? ToDepartmentId = null, string? ToWorker = null, string? Notes = null);

public static class UpdateRoute
{
    public sealed record Command(int Id, UpdateRouteDto Dto) : IRequest, ITransactionalRequest;

    public sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(x => x.Id).GreaterThan(0);
            RuleFor(x => x.Dto.ToWorker)
                .MaximumLength(InventoryRoute.WorkerMaxLength).WithMessage("Worker name cannot exceed 100 characters");
            RuleFor(x => x.Dto.Notes)
                .MaximumLength(InventoryRoute.NotesMaxLength).WithMessage("Notes cannot exceed 500 characters");
        }
    }

    public sealed class Handler(
        IInventoryRouteRepository repository,
        IUnitOfWork unitOfWork,
        IProductCatalog productCatalog) : IRequestHandler<Command>
    {
        public async Task Handle(Command request, CancellationToken cancellationToken)
        {
            var route = await repository.GetByIdAsync(request.Id, cancellationToken)
                ?? throw new NotFoundException($"Transfer with ID {request.Id} not found");

            if (route.IsCompleted)
            {
                throw new RouteException("Cannot update a completed transfer");
            }

            var dto = request.Dto;
            var destinationBefore = (route.ToDepartmentId, route.ToWorker);

            if (dto.ToWorker != null)
            {
                route.SetToWorker(dto.ToWorker);
            }

            if (dto.Notes != null)
            {
                route.SetNotes(dto.Notes);
            }

            // The name is looked up here, so the stored id and name cannot disagree
            if (dto.ToDepartmentId is { } departmentId && departmentId != route.ToDepartmentId)
            {
                var department = await productCatalog.GetDepartmentAsync(departmentId, cancellationToken)
                    ?? throw new NotFoundException($"Department with ID {departmentId} not found");
                if (!department.IsActive)
                {
                    throw new RouteException($"The department {department.Name} is inactive. Choose an active department.");
                }

                route.UpdateDestination(department.Id, department.Name);
            }

            // An edit must not turn the transfer into one that moves nothing
            if (destinationBefore != (route.ToDepartmentId, route.ToWorker))
            {
                var product = await productCatalog.GetProductAsync(route.ProductSnapshot.ProductId, cancellationToken);
                if (product != null)
                {
                    InventoryRoute.RequireMove(product.DepartmentId, product.Worker, route.ToDepartmentId, route.ToWorker);
                }
            }

            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
    }
}
