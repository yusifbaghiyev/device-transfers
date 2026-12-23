using DeviceTransfers.Application;
using DeviceTransfers.Application.Routes;
using DeviceTransfers.Catalog;
using DeviceTransfers.Persistence;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;

namespace DeviceTransfers.Tests;

[CollectionDefinition(Name)]
public sealed class PostgresCollection : ICollectionFixture<Database>
{
    public const string Name = "PostgreSQL";
}

/// <summary>
/// One PostgreSQL container for all the database tests. They run one after another, and each starts from empty tables.
/// </summary>
public sealed class Database : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18-alpine").Build();
    private ServiceProvider _services = null!;

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        _services = Services();
        await Change(context => context.Database.MigrateAsync());
    }

    public async Task DisposeAsync()
    {
        await _services.DisposeAsync();
        await _container.DisposeAsync();
    }

    // The same registrations as the sample host, with a login the test sets
    public ServiceProvider Services(Action<IServiceCollection>? replace = null)
    {
        var services = new ServiceCollection();
        services.AddDeviceTransfers(_container.GetConnectionString());
        services.AddScoped<TestUser>();
        services.AddScoped<ICurrentUser>(provider => provider.GetRequiredService<TestUser>());
        replace?.Invoke(services);
        return services.BuildServiceProvider();
    }

    // One call is one request: its own scope, DbContext and transaction
    public async Task<TResponse> Send<TResponse>(IRequest<TResponse> request, string login = "samir", IServiceProvider? services = null)
    {
        await using var scope = (services ?? _services).CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TestUser>().Login = login;
        return await scope.ServiceProvider.GetRequiredService<IMediator>().Send(request);
    }

    public async Task Send(IRequest request, string login = "samir", IServiceProvider? services = null)
    {
        await using var scope = (services ?? _services).CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TestUser>().Login = login;
        await scope.ServiceProvider.GetRequiredService<IMediator>().Send(request);
    }

    public async Task<T> Read<T>(Func<InventoryDbContext, Task<T>> read)
    {
        await using var scope = _services.CreateAsyncScope();
        return await read(scope.ServiceProvider.GetRequiredService<InventoryDbContext>());
    }

    // For what the sample has no command for, like renaming a department
    public async Task Change(Func<InventoryDbContext, Task> change)
    {
        await using var scope = _services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        await change(context);
        await context.SaveChangesAsync();
    }

    public AsyncServiceScope Scope() => _services.CreateAsyncScope();

    public Task Reset() => Change(context => context.Database.ExecuteSqlRawAsync(
        """TRUNCATE "InventoryRoutes", "Products", "Departments" RESTART IDENTITY CASCADE"""));

    public async Task<WriteGate> CloseWriteGate()
    {
        var connection = new NpgsqlConnection(_container.GetConnectionString());
        await connection.OpenAsync();
        var transaction = await connection.BeginTransactionAsync();
        await using var command = new NpgsqlCommand("""LOCK TABLE "InventoryRoutes" IN SHARE MODE""", connection, transaction);
        await command.ExecuteNonQueryAsync();
        return new WriteGate(connection, transaction);
    }
}

public sealed class TestUser : ICurrentUser
{
    public string? Login { get; set; }
}

/// <summary>
/// Holds a lock that lets other sessions read the routes and makes every write to them wait. With it a test can
/// bring two requests to the same point before either of them saves.
/// </summary>
public sealed class WriteGate(NpgsqlConnection connection, NpgsqlTransaction transaction) : IAsyncDisposable
{
    public async Task WaitFor(int waiting)
    {
        // Inside a transaction PostgreSQL keeps showing the sessions it listed first. Without the refresh a session
        // that connected later would never be counted
        await using var refresh = new NpgsqlCommand("SELECT pg_stat_clear_snapshot()", connection, transaction);
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM pg_stat_activity WHERE wait_event_type = 'Lock' AND backend_type = 'client backend'", connection, transaction);
        for (var attempt = 0; attempt < 200; attempt++)
        {
            await refresh.ExecuteNonQueryAsync();
            if ((long)(await command.ExecuteScalarAsync())! == waiting)
            {
                return;
            }

            await Task.Delay(50);
        }

        Assert.Fail($"{waiting} sessions were expected to wait for a lock");
    }

    public Task Open() => transaction.CommitAsync();

    public async ValueTask DisposeAsync()
    {
        await transaction.DisposeAsync();
        await connection.DisposeAsync();
    }
}

/// <summary>What the database tests share: empty tables at the start and short ways to make the usual rows.</summary>
public abstract class DatabaseTest(Database db) : IAsyncLifetime
{
    protected Database Db { get; } = db;

    public virtual Task InitializeAsync() => Db.Reset();

    public Task DisposeAsync() => Task.CompletedTask;

    protected async Task<int> Department(string name) => (await Db.Send(new CreateDepartment.Command(name))).Id;

    // Returns the id of the new product
    protected async Task<int> Product(
        int code, int departmentId, string? worker = null, string model = "Latitude 5440", string vendor = "Dell", string category = "Noutbuk", bool isNewItem = true)
    {
        var product = new ProductDetails(model, vendor, category, departmentId, worker, IsNewItem: isNewItem);
        return (await Db.Send(new CreateProduct.Command(code, product))).ProductId;
    }

    protected Task<InventoryRouteDto> Transfer(int productId, int toDepartmentId, string? toWorker = null, string? notes = null, string login = "samir") =>
        Db.Send(new TransferInventory.Command(new TransferInventoryDto(productId, toDepartmentId, toWorker, notes)), login);

    protected Task Complete(int routeId, string login = "zaur") => Db.Send(new CompleteRoute.Command(routeId), login);

    protected async Task<InventoryRouteDto> Route(int id) => (await Db.Send(new GetRouteByIdQuery(id)))!;

    protected Task<IReadOnlyList<InventoryRouteDto>> History(int productId) => Db.Send(new GetRoutesByProductQuery(productId));

    protected Task<ProductSummary?> Stored(int productId) => Db.Read(context => new ProductCatalog(context).GetProductAsync(productId));

    protected static async Task<Exception?> Attempt(Func<Task> request)
    {
        try
        {
            await request();
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }
}
