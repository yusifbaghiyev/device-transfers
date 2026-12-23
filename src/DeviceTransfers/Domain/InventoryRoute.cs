namespace DeviceTransfers.Domain;

/// <summary>
/// A transfer, or one entry in a product's history. The product details and the department names are copied into
/// the row, so it keeps showing them as they were at that moment.
/// </summary>
public class InventoryRoute
{
    public const int WorkerMaxLength = 100;

    public const int NotesMaxLength = 500;

    // For EF Core
    protected InventoryRoute()
    {
    }

    public int Id { get; private set; }

    public RouteType RouteType { get; private set; }

    public ProductSnapshot ProductSnapshot { get; private set; } = null!;

    // Null for a product that enters the inventory
    public int? FromDepartmentId { get; private set; }

    public string? FromDepartmentName { get; private set; }

    public int ToDepartmentId { get; private set; }

    public string ToDepartmentName { get; private set; } = null!;

    public string? FromWorker { get; private set; }

    public string? ToWorker { get; private set; }

    public string? Notes { get; private set; }

    public bool IsCompleted { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public DateTime? CompletedAt { get; private set; }

    // The login names of who started the transfer and who completed it
    public string? StartedBy { get; private set; }

    public string? CompletedBy { get; private set; }

    // A product entering the inventory, new or second-hand
    public static InventoryRoute CreateNewInventory(
        ProductSnapshot productSnapshot, int toDepartmentId, string toDepartmentName, string? toWorker, bool isNewItem, string? notes = null)
    {
        return new InventoryRoute
        {
            RouteType = isNewItem ? RouteType.New : RouteType.Existing,
            ProductSnapshot = productSnapshot,
            ToDepartmentId = toDepartmentId,
            ToDepartmentName = toDepartmentName,
            ToWorker = Fit(toWorker, WorkerMaxLength),
            Notes = Fit(notes, NotesMaxLength),
            CreatedAt = Now()
        };
    }

    // A pending transfer. The product only moves once it is completed
    public static InventoryRoute CreateTransfer(
        ProductSnapshot productSnapshot,
        int fromDepartmentId, string fromDepartmentName, int toDepartmentId, string toDepartmentName,
        string? fromWorker, string? toWorker, string? notes = null, string? startedBy = null)
    {
        return new InventoryRoute
        {
            RouteType = RouteType.Transfer,
            ProductSnapshot = productSnapshot,
            FromDepartmentId = fromDepartmentId,
            FromDepartmentName = fromDepartmentName,
            ToDepartmentId = toDepartmentId,
            ToDepartmentName = toDepartmentName,
            FromWorker = Fit(fromWorker, WorkerMaxLength),
            ToWorker = Fit(Clean(toWorker), WorkerMaxLength),
            Notes = Fit(Clean(notes), NotesMaxLength),
            StartedBy = startedBy,
            CreatedAt = Now()
        };
    }

    // A removal has no destination department. The "to" worker is whoever removed the product
    public static InventoryRoute CreateRemoval(
        ProductSnapshot productSnapshot, int fromDepartmentId, string fromDepartmentName, string fromWorker, string removedBy, string reason)
    {
        return new InventoryRoute
        {
            RouteType = RouteType.Removal,
            ProductSnapshot = productSnapshot,
            FromDepartmentId = fromDepartmentId,
            FromDepartmentName = fromDepartmentName,
            ToDepartmentId = 0,
            ToDepartmentName = "Removed",
            FromWorker = Fit(fromWorker, WorkerMaxLength),
            ToWorker = Fit(removedBy, WorkerMaxLength),
            Notes = Fit(reason, NotesMaxLength),
            CreatedAt = Now()
        };
    }

    // A product edit, with the department and worker before and after it
    public static InventoryRoute CreateUpdate(
        ExistingProduct changedProduct, ProductSnapshot updatedProduct, int departmentId, string departmentName, string? worker, string notes)
    {
        return new InventoryRoute
        {
            RouteType = RouteType.Update,
            ProductSnapshot = updatedProduct,
            FromDepartmentId = changedProduct.DepartmentId,
            FromDepartmentName = changedProduct.DepartmentName,
            ToDepartmentId = departmentId,
            ToDepartmentName = departmentName,
            FromWorker = Fit(changedProduct.Worker, WorkerMaxLength),
            ToWorker = Fit(worker, WorkerMaxLength),
            Notes = Fit(notes, NotesMaxLength),
            CreatedAt = Now()
        };
    }

    /// <summary>
    /// Refuses a transfer that would leave the product in its department with the worker it already has.
    /// </summary>
    public static void RequireMove(int currentDepartmentId, string? currentWorker, int toDepartmentId, string? toWorker)
    {
        if (toDepartmentId != currentDepartmentId)
        {
            return;
        }

        var worker = (toWorker ?? string.Empty).Trim();
        if (worker.Length == 0)
        {
            throw new RouteException("Enter the new worker to transfer within the same department.");
        }

        if (string.Equals(worker, (currentWorker ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase))
        {
            throw new RouteException("The product is already with this worker. Enter another worker or choose another department.");
        }
    }

    public void Complete(string? completedBy = null)
    {
        IsCompleted = true;
        CompletedBy = completedBy;
        CompletedAt = Now();
    }

    /// <summary>Takes the product's current details and place as the start of a pending transfer.</summary>
    public void RefreshSource(ProductSnapshot product, int fromDepartmentId, string fromDepartmentName, string? fromWorker)
    {
        if (IsCompleted || RouteType != RouteType.Transfer)
        {
            throw new InvalidOperationException("Only a pending transfer follows the product");
        }

        if (product.ProductId != ProductSnapshot.ProductId)
        {
            throw new ArgumentException("The details belong to another product", nameof(product));
        }

        ProductSnapshot.CopyFrom(product);
        FromDepartmentId = fromDepartmentId;
        FromDepartmentName = fromDepartmentName;
        FromWorker = Fit(fromWorker, WorkerMaxLength);
    }

    // A blank name means nobody
    public void SetToWorker(string? toWorker) => ToWorker = Clean(toWorker);

    // Blank text removes the notes
    public void SetNotes(string? notes) => Notes = Clean(notes);

    // The id and the name change together, so the stored pair cannot disagree
    public void UpdateDestination(int departmentId, string departmentName)
    {
        if (departmentId <= 0)
        {
            throw new ArgumentException("Destination department id must be positive", nameof(departmentId));
        }

        if (string.IsNullOrWhiteSpace(departmentName))
        {
            throw new ArgumentException("Destination department name is required", nameof(departmentName));
        }

        ToDepartmentId = departmentId;
        ToDepartmentName = departmentName;
    }

    // Local time with no zone attached, the way the columns keep it and give it back
    private static DateTime Now() => DateTime.SpecifyKind(DateTime.Now, DateTimeKind.Unspecified);

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    // History text comes from product fields that may be longer, so it is cut to the column instead of failing the save
    private static string? Fit(string? text, int maxLength)
    {
        if (text == null || text.Length <= maxLength)
        {
            return text;
        }

        // A cut between the two halves of a surrogate pair would leave text the database refuses
        var keep = maxLength - 1;
        if (char.IsHighSurrogate(text[keep - 1]))
        {
            keep--;
        }

        return text[..keep] + "…";
    }
}
