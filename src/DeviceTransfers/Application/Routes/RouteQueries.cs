using DeviceTransfers.Domain;
using MediatR;

namespace DeviceTransfers.Application.Routes;

public sealed record GetAllRoutesQuery(int PageNumber = 1, int PageSize = 30, RouteListFilter? Filter = null)
    : IRequest<PagedResult<InventoryRouteDto>>;

public sealed class GetAllRoutesHandler(IInventoryRouteRepository repository)
    : IRequestHandler<GetAllRoutesQuery, PagedResult<InventoryRouteDto>>
{
    public async Task<PagedResult<InventoryRouteDto>> Handle(GetAllRoutesQuery request, CancellationToken cancellationToken)
    {
        var routes = await repository.GetAllAsync(
            request.PageNumber, request.PageSize, request.Filter ?? new RouteListFilter(), cancellationToken);

        return new PagedResult<InventoryRouteDto>(
            [.. routes.Items.Select(route => route.ToDto())], routes.TotalCount, routes.PageNumber, routes.PageSize);
    }
}

public sealed record GetRouteByIdQuery(int Id) : IRequest<InventoryRouteDto?>;

public sealed class GetRouteByIdHandler(IInventoryRouteRepository repository) : IRequestHandler<GetRouteByIdQuery, InventoryRouteDto?>
{
    public async Task<InventoryRouteDto?> Handle(GetRouteByIdQuery request, CancellationToken cancellationToken) =>
        (await repository.GetByIdAsync(request.Id, cancellationToken))?.ToDto();
}

public sealed record GetRoutesByProductQuery(int ProductId) : IRequest<IReadOnlyList<InventoryRouteDto>>;

public sealed class GetRoutesByProductHandler(IInventoryRouteRepository repository)
    : IRequestHandler<GetRoutesByProductQuery, IReadOnlyList<InventoryRouteDto>>
{
    public async Task<IReadOnlyList<InventoryRouteDto>> Handle(GetRoutesByProductQuery request, CancellationToken cancellationToken)
    {
        var routes = await repository.GetByProductIdAsync(request.ProductId, cancellationToken);
        return [.. routes.Select(route => route.ToDto())];
    }
}
