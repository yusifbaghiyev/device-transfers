namespace DeviceTransfers.Domain;

/// <summary>The product's details at the time of the route, stored in the route's own columns.</summary>
public class ProductSnapshot
{
    public ProductSnapshot(int productId, int inventoryCode, string model, string vendor, string categoryName, bool isWorking)
    {
        ProductId = productId;
        InventoryCode = inventoryCode;
        Model = model;
        Vendor = vendor;
        CategoryName = categoryName;
        IsWorking = isWorking;
    }

    public int ProductId { get; private set; }

    public int InventoryCode { get; private set; }

    public string Model { get; private set; }

    public string Vendor { get; private set; }

    public string CategoryName { get; private set; }

    public bool IsWorking { get; private set; }

    // Changed in place, since EF Core would track a new instance of an owned type as a delete and an insert
    internal void CopyFrom(ProductSnapshot other)
    {
        InventoryCode = other.InventoryCode;
        Model = other.Model;
        Vendor = other.Vendor;
        CategoryName = other.CategoryName;
        IsWorking = other.IsWorking;
    }
}

/// <summary>The product as it was before an edit, which gives an update entry its "from" side.</summary>
public sealed record ExistingProduct(int? DepartmentId, string? DepartmentName, string? Worker);
