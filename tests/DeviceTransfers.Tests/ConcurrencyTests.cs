using DeviceTransfers.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DeviceTransfers.Tests;

[Collection(PostgresCollection.Name)]
public class ConcurrencyTests(Database db) : DatabaseTest(db)
{
    private int _accounting;
    private int _it;
    private int _laptop;

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        _accounting = await Department("Mühasibatlıq");
        _it = await Department("İT şöbəsi");
        _laptop = await Product(1042, await Department("Anbar"));
    }

    [Fact]
    public async Task Transfers_of_one_product_started_together_leave_one_pending()
    {
        // The gate stops a request after its check for a pending transfer and before its save. Without the lock on
        // the product both requests would pass the check there, and both would save once the gate opens
        await using var gate = await Db.CloseWriteGate();
        var first = Attempt(() => Transfer(_laptop, _accounting));
        var second = Attempt(() => Transfer(_laptop, _it));
        await gate.WaitFor(2);
        await gate.Open();

        var failures = (await Task.WhenAll(first, second)).OfType<Exception>().ToList();
        Assert.IsType<RouteException>(Assert.Single(failures));
        Assert.Single(await History(_laptop), route => !route.IsCompleted);
    }

    [Fact]
    public async Task Two_people_completing_the_same_transfer_move_the_product_once()
    {
        var route = await Transfer(_laptop, _accounting, "Sevda");

        // Both read the transfer as pending and stop at the gate, each about to save it as completed
        await using var gate = await Db.CloseWriteGate();
        var first = Attempt(() => Complete(route.Id, "zaur"));
        var second = Attempt(() => Complete(route.Id, "elnur"));
        await gate.WaitFor(2);
        await gate.Open();

        var failures = (await Task.WhenAll(first, second)).OfType<Exception>().ToList();
        Assert.IsType<DbUpdateConcurrencyException>(Assert.Single(failures));
        Assert.True((await Route(route.Id)).IsCompleted);
        Assert.Equal(_accounting, (await Stored(_laptop))!.DepartmentId);
    }

    [Fact]
    public async Task A_transfer_changed_by_someone_else_since_it_was_read_cannot_be_saved()
    {
        var route = await Transfer(_laptop, _accounting);

        await using var mine = Db.Scope();
        await using var theirs = Db.Scope();
        var myCopy = await mine.ServiceProvider.GetRequiredService<IInventoryRouteRepository>().GetByIdAsync(route.Id);
        var theirCopy = await theirs.ServiceProvider.GetRequiredService<IInventoryRouteRepository>().GetByIdAsync(route.Id);

        theirCopy!.SetNotes("with the charger");
        await theirs.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync();

        myCopy!.Complete("zaur");
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => mine.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync());
    }
}
