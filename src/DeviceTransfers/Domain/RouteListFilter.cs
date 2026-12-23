namespace DeviceTransfers.Domain;

/// <summary>Filters and sort of the route list. A null or empty field means no filter.</summary>
public sealed record RouteListFilter
{
    // Every word has to be found in the code, model, vendor, category, a department or a worker
    public string? Search { get; init; }

    public bool? IsCompleted { get; init; }

    public DateOnly? StartDate { get; init; }

    public DateOnly? EndDate { get; init; }

    // A route with this department at either end
    public int? DepartmentId { get; init; }

    // Department names as stored on the routes, at either end
    public string[]? Departments { get; init; }

    public string[]? Categories { get; init; }

    public RouteType[]? RouteTypes { get; init; }

    // date, product, from, to, category, type or status. Null keeps the pending-first order
    public string? Sort { get; init; }

    public bool Descending { get; init; }
}

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int TotalCount, int PageNumber, int PageSize)
{
    public int TotalPages => (int)Math.Ceiling(TotalCount / (double)PageSize);
}
