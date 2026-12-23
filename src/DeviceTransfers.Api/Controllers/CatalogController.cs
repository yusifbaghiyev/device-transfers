using DeviceTransfers.Application;
using DeviceTransfers.Catalog;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace DeviceTransfers.Api.Controllers;

/// <summary>Just enough of departments and products to have something to transfer.</summary>
[ApiController]
[Route("api")]
public sealed class CatalogController(IMediator mediator) : ControllerBase
{
    [HttpPost("departments")]
    public async Task<ActionResult<DepartmentSummary>> CreateDepartment(CreateDepartment.Command command, CancellationToken cancellationToken) =>
        Ok(await mediator.Send(command, cancellationToken));

    [HttpPost("products/{inventoryCode:int}")]
    public async Task<ActionResult<ProductState>> CreateProduct(int inventoryCode, ProductDetails details, CancellationToken cancellationToken) =>
        Ok(await mediator.Send(new CreateProduct.Command(inventoryCode, details), cancellationToken));

    [HttpPut("products/{id:int}")]
    public async Task<IActionResult> UpdateProduct(int id, ProductDetails details, CancellationToken cancellationToken)
    {
        await mediator.Send(new UpdateProduct.Command(id, details), cancellationToken);
        return NoContent();
    }

    [HttpDelete("products/{id:int}")]
    public async Task<IActionResult> DeleteProduct(int id, CancellationToken cancellationToken)
    {
        await mediator.Send(new DeleteProduct.Command(id), cancellationToken);
        return NoContent();
    }
}
