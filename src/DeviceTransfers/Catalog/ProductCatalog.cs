using DeviceTransfers.Application;
using DeviceTransfers.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DeviceTransfers.Catalog;

public sealed class ProductCatalog(InventoryDbContext context) : IProductCatalog, IProductTransfers
{
    public Task<ProductSummary?> GetProductAsync(int productId, CancellationToken cancellationToken = default) =>
        context.Products
            .AsNoTracking()
            .Where(p => p.Id == productId)
            .Select(p => new ProductSummary(
                p.Id, p.InventoryCode, p.Model, p.Vendor, p.CategoryName, p.DepartmentId, p.Department.Name, p.IsWorking, p.Worker, p.IsPresent))
            .FirstOrDefaultAsync(cancellationToken);

    public Task<DepartmentSummary?> GetDepartmentAsync(int departmentId, CancellationToken cancellationToken = default) =>
        context.Departments
            .AsNoTracking()
            .Where(d => d.Id == departmentId)
            .Select(d => new DepartmentSummary(d.Id, d.Name, d.IsActive))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task ApplyTransferAsync(int productId, int toDepartmentId, string? toWorker, CancellationToken cancellationToken = default)
    {
        var product = await context.Products.FirstOrDefaultAsync(p => p.Id == productId, cancellationToken)
            ?? throw new InvalidOperationException($"Product {productId} no longer exists");

        if (!await context.Departments.AnyAsync(d => d.Id == toDepartmentId, cancellationToken))
        {
            throw new InvalidOperationException($"Target department {toDepartmentId} no longer exists");
        }

        product.UpdateAfterRouting(toDepartmentId, toWorker);
        await context.SaveChangesAsync(cancellationToken);
    }
}
