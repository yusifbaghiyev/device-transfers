using DeviceTransfers.Domain;

namespace DeviceTransfers.Application.Routes;

public sealed record InventoryRouteDto(
    int Id,
    RouteType RouteType,
    int ProductId,
    int InventoryCode,
    string Model,
    string Vendor,
    string CategoryName,
    bool IsWorking,
    int? FromDepartmentId,
    string? FromDepartmentName,
    int ToDepartmentId,
    string ToDepartmentName,
    string? FromWorker,
    string? ToWorker,
    string? Notes,
    bool IsCompleted,
    DateTime CreatedAt,
    DateTime? CompletedAt,
    string? StartedBy,
    string? CompletedBy);

public static class RouteMappings
{
    public static InventoryRouteDto ToDto(this InventoryRoute route)
    {
        var product = route.ProductSnapshot;
        return new InventoryRouteDto(
            route.Id, route.RouteType,
            product.ProductId, product.InventoryCode, product.Model, product.Vendor, product.CategoryName, product.IsWorking,
            route.FromDepartmentId, route.FromDepartmentName, route.ToDepartmentId, route.ToDepartmentName,
            route.FromWorker, route.ToWorker, route.Notes,
            route.IsCompleted, route.CreatedAt, route.CompletedAt, route.StartedBy, route.CompletedBy);
    }
}
