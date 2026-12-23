using System.Linq.Expressions;
using DeviceTransfers.Domain;
using Microsoft.EntityFrameworkCore;

namespace DeviceTransfers.Persistence;

public sealed class InventoryRouteRepository(InventoryDbContext context) : IInventoryRouteRepository
{
    public const int MaxPageSize = 100;

    // First key of the advisory lock, which keeps it apart from any other lock taken on a product id
    private const int TransferLockSpace = 7001;

    // Each word adds a condition on every searched column, so a pasted page of text must not become the query
    private const int MaxSearchWords = 10;

    public Task<InventoryRoute?> GetByIdAsync(int id, CancellationToken cancellationToken = default) =>
        context.InventoryRoutes.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task<IReadOnlyList<InventoryRoute>> GetByProductIdAsync(int productId, CancellationToken cancellationToken = default) =>
        await context.InventoryRoutes
            .AsNoTracking()
            .Where(r => r.ProductSnapshot.ProductId == productId)
            .OrderByDescending(r => r.CreatedAt)
            .ThenByDescending(r => r.Id)
            .ToListAsync(cancellationToken);

    // The lock belongs to the transaction and is released when it commits or rolls back
    public Task LockProductTransfersAsync(int productId, CancellationToken cancellationToken = default) =>
        context.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({TransferLockSpace}, {productId})", cancellationToken);

    public Task<bool> HasPendingRouteForProductAsync(int productId, CancellationToken cancellationToken = default) =>
        context.InventoryRoutes.AnyAsync(
            r => r.ProductSnapshot.ProductId == productId && !r.IsCompleted && r.RouteType == RouteType.Transfer,
            cancellationToken);

    public async Task<IReadOnlyList<InventoryRoute>> GetPendingTransfersForProductAsync(int productId, CancellationToken cancellationToken = default) =>
        await context.InventoryRoutes
            .Where(r => r.ProductSnapshot.ProductId == productId && !r.IsCompleted && r.RouteType == RouteType.Transfer)
            .ToListAsync(cancellationToken);

    public void Add(InventoryRoute route) => context.InventoryRoutes.Add(route);

    public void Remove(InventoryRoute route) => context.InventoryRoutes.Remove(route);

    public async Task<PagedResult<InventoryRoute>> GetAllAsync(int pageNumber, int pageSize, RouteListFilter filter, CancellationToken cancellationToken = default)
    {
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        // The upper bound keeps the row offset inside an int
        pageNumber = Math.Clamp(pageNumber, 1, int.MaxValue / pageSize);

        var query = Filtered(filter);

        // Counted and paged in the database, so a search never loads more rows than the page shows
        var totalCount = await query.CountAsync(cancellationToken);
        var items = await Sort(query, filter)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<InventoryRoute>(items, totalCount, pageNumber, pageSize);
    }

    // The routes left by the filters and the search, before sorting and paging
    private IQueryable<InventoryRoute> Filtered(RouteListFilter filter)
    {
        var query = context.InventoryRoutes.AsNoTracking();

        if (filter.IsCompleted is { } isCompleted)
        {
            query = query.Where(r => r.IsCompleted == isCompleted);
        }

        // A route touches two departments, so either end matches
        if (filter.DepartmentId is { } departmentId)
        {
            query = query.Where(r => r.FromDepartmentId == departmentId || r.ToDepartmentId == departmentId);
        }

        if (filter.StartDate is { } startDate)
        {
            var from = startDate.ToDateTime(TimeOnly.MinValue);
            query = query.Where(r => r.CreatedAt >= from);
        }

        // The end date counts as the whole day
        if (filter.EndDate is { } endDate)
        {
            var before = endDate.AddDays(1).ToDateTime(TimeOnly.MinValue);
            query = query.Where(r => r.CreatedAt < before);
        }

        // Names are matched as stored on the route, which is what the list shows for a renamed or deleted department
        if (filter.Departments is { Length: > 0 } names)
        {
            query = query.Where(r => (r.FromDepartmentName != null && names.Contains(r.FromDepartmentName)) || names.Contains(r.ToDepartmentName));
        }

        if (filter.Categories is { Length: > 0 } categories)
        {
            query = query.Where(r => categories.Contains(r.ProductSnapshot.CategoryName));
        }

        if (filter.RouteTypes is { Length: > 0 } types)
        {
            query = query.Where(r => types.Contains(r.RouteType));
        }

        // Each word must match some field, since the words of a phrase often sit in different columns
        foreach (var word in Words(filter.Search))
        {
            // One pattern serves every column: the word is folded here and the columns in the query
            var pattern = SearchSql.Contains(word);
            query = query.Where(r =>
                EF.Functions.ILike(r.ProductSnapshot.InventoryCode.ToString(), pattern, SearchSql.Escape) ||
                EF.Functions.ILike(SearchSql.Fold(r.ProductSnapshot.CategoryName), pattern, SearchSql.Escape) ||
                EF.Functions.ILike(SearchSql.Fold(r.ProductSnapshot.Vendor), pattern, SearchSql.Escape) ||
                EF.Functions.ILike(SearchSql.Fold(r.ProductSnapshot.Model), pattern, SearchSql.Escape) ||
                (r.FromDepartmentName != null && EF.Functions.ILike(SearchSql.Fold(r.FromDepartmentName), pattern, SearchSql.Escape)) ||
                EF.Functions.ILike(SearchSql.Fold(r.ToDepartmentName), pattern, SearchSql.Escape) ||
                (r.FromWorker != null && EF.Functions.ILike(SearchSql.Fold(r.FromWorker), pattern, SearchSql.Escape)) ||
                (r.ToWorker != null && EF.Functions.ILike(SearchSql.Fold(r.ToWorker), pattern, SearchSql.Escape)));
        }

        return query;
    }

    private static IEnumerable<string> Words(string? text) =>
        string.IsNullOrWhiteSpace(text) ? [] : text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Take(MaxSearchWords);

    // Orders by the chosen column, newest first within equal values. The id keeps the pages stable
    private static IQueryable<InventoryRoute> Sort(IQueryable<InventoryRoute> query, RouteListFilter filter)
    {
        var desc = filter.Descending;
        if (filter.Sort == "date")
        {
            return desc
                ? query.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)
                : query.OrderBy(r => r.CreatedAt).ThenBy(r => r.Id);
        }

        var ordered = filter.Sort switch
        {
            "product" => Then(By(query, r => r.ProductSnapshot.Model, desc), r => r.ProductSnapshot.InventoryCode, desc),

            // Routes into the inventory have no sending end, and they stay last in both directions
            "from" => Then(Then(query.OrderBy(r => r.FromDepartmentName == null), r => r.FromDepartmentName, desc), r => r.FromWorker, desc),
            "to" => Then(By(query, r => r.ToDepartmentName, desc), r => r.ToWorker, desc),
            "category" => By(query, r => r.ProductSnapshot.CategoryName, desc),

            // The type is stored as its name, so the order follows the life of a product instead of the alphabet
            "type" => By(query, r => r.RouteType == RouteType.New ? 0
                : r.RouteType == RouteType.Existing ? 1
                : r.RouteType == RouteType.Update ? 2
                : r.RouteType == RouteType.Transfer ? 3 : 4, desc),
            "status" => By(query, r => r.IsCompleted, desc),
            _ => null
        };

        if (ordered == null)
        {
            return query
                .OrderByDescending(r => !r.IsCompleted)
                .ThenByDescending(r => r.CompletedAt)
                .ThenByDescending(r => r.CreatedAt)
                .ThenByDescending(r => r.Id);
        }

        return ordered.ThenByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id);
    }

    private static IOrderedQueryable<InventoryRoute> By<TKey>(
        IQueryable<InventoryRoute> query, Expression<Func<InventoryRoute, TKey>> key, bool descending) =>
        descending ? query.OrderByDescending(key) : query.OrderBy(key);

    private static IOrderedQueryable<InventoryRoute> Then<TKey>(
        IOrderedQueryable<InventoryRoute> query, Expression<Func<InventoryRoute, TKey>> key, bool descending) =>
        descending ? query.ThenByDescending(key) : query.ThenBy(key);
}
