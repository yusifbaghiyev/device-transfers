using MediatR;

namespace DeviceTransfers.Application;

public sealed record ProductSummary(
    int Id, int InventoryCode, string Model, string Vendor, string CategoryName,
    int DepartmentId, string DepartmentName, bool IsWorking, string? Worker, bool IsPresent = true);

public sealed record DepartmentSummary(int Id, string Name, bool IsActive = true);

/// <summary>What the transfers read of products and departments. They own neither table.</summary>
public interface IProductCatalog
{
    Task<ProductSummary?> GetProductAsync(int productId, CancellationToken cancellationToken = default);

    Task<DepartmentSummary?> GetDepartmentAsync(int departmentId, CancellationToken cancellationToken = default);
}

/// <summary>The one write the transfers make to a product: the move of a completed transfer.</summary>
public interface IProductTransfers
{
    // Runs in the caller's transaction
    Task ApplyTransferAsync(int productId, int toDepartmentId, string? toWorker, CancellationToken cancellationToken = default);
}

/// <summary>A product's state as the product events carry it.</summary>
public sealed record ProductState(
    int ProductId, int InventoryCode, string Model, string Vendor, string CategoryName,
    int DepartmentId, string DepartmentName, string? Worker, bool IsWorking, bool IsNewItem);

// All three are published inside the product command's transaction, so the history row commits with the product
public sealed record ProductCreatedEvent(ProductState Product) : INotification;

// Changes is a readable summary for the notes of the history entry
public sealed record ProductUpdatedEvent(ProductState Before, ProductState After, string Changes) : INotification;

public sealed record ProductDeletedEvent(ProductState Product, string RemovedBy) : INotification;
