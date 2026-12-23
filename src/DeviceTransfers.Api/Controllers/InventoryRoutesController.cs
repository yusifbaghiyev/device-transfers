using DeviceTransfers.Application.Routes;
using DeviceTransfers.Domain;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace DeviceTransfers.Api.Controllers;

[ApiController]
[Route("api/transfers")]
public sealed class InventoryRoutesController(IMediator mediator) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<InventoryRouteDto>> TransferInventory(TransferInventoryDto dto, CancellationToken cancellationToken) =>
        Ok(await mediator.Send(new TransferInventory.Command(dto), cancellationToken));

    [HttpPut("{id:int}")]
    public async Task<IActionResult> UpdateRoute(int id, UpdateRouteDto dto, CancellationToken cancellationToken)
    {
        await mediator.Send(new UpdateRoute.Command(id, dto), cancellationToken);
        return NoContent();
    }

    [HttpPut("{id:int}/complete")]
    public async Task<IActionResult> CompleteRoute(int id, CancellationToken cancellationToken)
    {
        await mediator.Send(new CompleteRoute.Command(id), cancellationToken);
        return NoContent();
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> DeleteRoute(int id, CancellationToken cancellationToken)
    {
        await mediator.Send(new DeleteRoute.Command(id), cancellationToken);
        return NoContent();
    }

    [HttpGet]
    public async Task<ActionResult<PagedResult<InventoryRouteDto>>> GetAllRoutes(
        [FromQuery] RouteListFilter filter,
        CancellationToken cancellationToken,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 30) =>
        Ok(await mediator.Send(new GetAllRoutesQuery(pageNumber, pageSize, filter), cancellationToken));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<InventoryRouteDto>> GetById(int id, CancellationToken cancellationToken)
    {
        var result = await mediator.Send(new GetRouteByIdQuery(id), cancellationToken);
        return result == null ? NotFound() : Ok(result);
    }

    // The transfers and the history of one product, newest first
    [HttpGet("product/{productId:int}")]
    public async Task<ActionResult<IReadOnlyList<InventoryRouteDto>>> GetInventoryByProductId(int productId, CancellationToken cancellationToken) =>
        Ok(await mediator.Send(new GetRoutesByProductQuery(productId), cancellationToken));
}
