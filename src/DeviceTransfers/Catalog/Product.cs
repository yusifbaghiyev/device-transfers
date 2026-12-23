namespace DeviceTransfers.Catalog;

/// <summary>
/// A device. In the full system products are a module of their own, with categories, photos and specifications.
/// This is the least of it that a transfer needs.
/// </summary>
public class Product
{
    public const int NameMaxLength = 100;

    // For EF Core
    protected Product()
    {
    }

    public Product(int inventoryCode, ProductDetails details, Department department)
    {
        InventoryCode = inventoryCode;
        Update(details, department);
    }

    public int Id { get; private set; }

    public int InventoryCode { get; private set; }

    public string Model { get; private set; } = string.Empty;

    public string Vendor { get; private set; } = string.Empty;

    public string CategoryName { get; private set; } = string.Empty;

    public int DepartmentId { get; private set; }

    public Department Department { get; private set; } = null!;

    public string? Worker { get; private set; }

    public bool IsWorking { get; private set; } = true;

    // False when nobody can find the device. Such a device is not handed over
    public bool IsPresent { get; private set; } = true;

    // Bought new, or taken into the inventory second-hand
    public bool IsNewItem { get; private set; }

    public void Update(ProductDetails details, Department department)
    {
        Model = details.Model.Trim();
        Vendor = details.Vendor.Trim();
        CategoryName = details.CategoryName.Trim();
        Department = department;
        Worker = string.IsNullOrWhiteSpace(details.Worker) ? null : details.Worker.Trim();
        IsWorking = details.IsWorking;
        IsPresent = details.IsPresent;
        IsNewItem = details.IsNewItem;
    }

    // Moves the product to a completed transfer's destination
    public void UpdateAfterRouting(int departmentId, string? worker)
    {
        DepartmentId = departmentId;
        Worker = worker;
    }
}

public class Department
{
    // For EF Core
    protected Department()
    {
    }

    public Department(string name) => Name = name.Trim();

    public int Id { get; private set; }

    public string Name { get; private set; } = string.Empty;

    // A transfer cannot go to an inactive department
    public bool IsActive { get; private set; } = true;

    public void Rename(string name) => Name = name.Trim();

    public void Deactivate() => IsActive = false;
}
