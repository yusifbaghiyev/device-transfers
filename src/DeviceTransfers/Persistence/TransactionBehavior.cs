using DeviceTransfers.Application;
using MediatR;

namespace DeviceTransfers.Persistence;

public sealed class TransactionBehavior<TRequest, TResponse>(InventoryDbContext context) : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        // A request sent from inside another one joins the outer transaction
        if (request is not ITransactionalRequest || context.Database.CurrentTransaction is not null)
        {
            return await next();
        }

        // Disposed without a commit when the handler throws, which rolls everything back
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var response = await next();
        await transaction.CommitAsync(cancellationToken);
        return response;
    }
}
