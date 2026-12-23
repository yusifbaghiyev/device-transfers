using DeviceTransfers.Domain;
using MediatR;

namespace DeviceTransfers.Application.Routes;

/// <summary>Withdraws a pending transfer. The product stays where it is.</summary>
public static class DeleteRoute
{
    public sealed record Command(int Id) : IRequest, ITransactionalRequest;

    public sealed class Handler(IInventoryRouteRepository repository, IUnitOfWork unitOfWork) : IRequestHandler<Command>
    {
        public async Task Handle(Command request, CancellationToken cancellationToken)
        {
            var route = await repository.GetByIdAsync(request.Id, cancellationToken)
                ?? throw new NotFoundException($"Transfer with ID {request.Id} not found");

            if (route.IsCompleted)
            {
                throw new RouteException("Cannot delete a completed transfer. Completed transfers are the product's history.");
            }

            repository.Remove(route);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
    }
}
