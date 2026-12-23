using DeviceTransfers.Application.Routes;
using DeviceTransfers.Catalog;
using DeviceTransfers.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DeviceTransfers.Tests;

[Collection(PostgresCollection.Name)]
public class HistoryTests(Database db) : DatabaseTest(db)
{
    private int _warehouse;
    private int _accounting;

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        _warehouse = await Department("Anbar");
        _accounting = await Department("Mühasibatlıq");
    }

    [Fact]
    public async Task Adding_a_product_writes_the_first_entry_of_its_history()
    {
        var laptop = await Product(1042, _warehouse, "Vüsal");

        var entry = Assert.Single(await History(laptop));
        Assert.Equal(RouteType.New, entry.RouteType);
        Assert.True(entry.IsCompleted);
        Assert.Null(entry.FromDepartmentName);
        Assert.Equal(("Anbar", "Vüsal"), (entry.ToDepartmentName, entry.ToWorker));
        Assert.Equal((1042, "Latitude 5440", "Dell", "Noutbuk"), (entry.InventoryCode, entry.Model, entry.Vendor, entry.CategoryName));
    }

    [Fact]
    public async Task A_second_hand_product_enters_as_existing()
    {
        var laptop = await Product(1042, _warehouse, isNewItem: false);

        Assert.Equal(RouteType.Existing, Assert.Single(await History(laptop)).RouteType);
    }

    [Fact]
    public async Task An_edit_is_recorded_with_what_changed_and_where_the_product_was_before()
    {
        var laptop = await Product(1042, _warehouse, "Vüsal");

        await Db.Send(new UpdateProduct.Command(laptop, new ProductDetails("Latitude 5450", "Dell", "Noutbuk", _accounting, "Sevda")));

        var entry = (await History(laptop))[0];
        Assert.Equal(RouteType.Update, entry.RouteType);
        Assert.Equal(("Anbar", "Vüsal"), (entry.FromDepartmentName, entry.FromWorker));
        Assert.Equal(("Mühasibatlıq", "Sevda"), (entry.ToDepartmentName, entry.ToWorker));
        Assert.Equal("Product updated: Model: Latitude 5440 → Latitude 5450, Department: Anbar → Mühasibatlıq, Worker: Vüsal → Sevda", entry.Notes);
    }

    [Fact]
    public async Task A_pending_transfer_follows_an_edit_of_its_product()
    {
        var laptop = await Product(1042, _warehouse, "Vüsal");
        var route = await Transfer(laptop, _accounting);

        await Db.Send(new UpdateProduct.Command(laptop, new ProductDetails("Latitude 5450", "Dell", "Noutbuk", _warehouse, "Könül")));

        var pending = await Route(route.Id);
        Assert.False(pending.IsCompleted);
        Assert.Equal(("Latitude 5450", "Könül"), (pending.Model, pending.FromWorker));
    }

    [Fact]
    public async Task Removing_a_product_writes_a_removal_and_withdraws_its_pending_transfer()
    {
        var laptop = await Product(1042, _warehouse, "Vüsal");
        var route = await Transfer(laptop, _accounting);

        await Db.Send(new DeleteProduct.Command(laptop), "elnur");

        var history = await History(laptop);
        Assert.Equal([RouteType.Removal, RouteType.New], history.Select(entry => entry.RouteType));
        Assert.Equal(("Anbar", "Vüsal", "elnur"), (history[0].FromDepartmentName, history[0].FromWorker, history[0].ToWorker));
        Assert.Equal("Product removed by elnur", history[0].Notes);
        Assert.Null(await Db.Send(new GetRouteByIdQuery(route.Id)));
    }

    [Fact]
    public async Task Old_entries_keep_the_names_as_they_were()
    {
        var laptop = await Product(1042, _warehouse, "Vüsal");
        var route = await Transfer(laptop, _accounting, "Sevda");
        await Complete(route.Id);

        await Db.Change(async context => (await context.Departments.FindAsync(_warehouse))!.Rename("Mərkəzi anbar"));
        await Db.Send(new UpdateProduct.Command(laptop, new ProductDetails("Latitude 5450", "Dell", "Noutbuk", _accounting, "Sevda")));

        var history = await History(laptop);
        Assert.Equal([RouteType.Update, RouteType.Transfer, RouteType.New], history.Select(entry => entry.RouteType));
        Assert.Equal(("Latitude 5440", "Anbar"), (history[1].Model, history[1].FromDepartmentName));
        Assert.Equal(("Latitude 5440", "Anbar"), (history[2].Model, history[2].ToDepartmentName));
    }

    [Fact]
    public async Task A_product_is_not_saved_when_its_history_entry_cannot_be()
    {
        await using var services = Db.Services(s => s.AddScoped<IUnitOfWork, NoHistory>());
        var command = new CreateProduct.Command(1042, new ProductDetails("Latitude 5440", "Dell", "Noutbuk", _warehouse));

        await Assert.ThrowsAsync<InvalidOperationException>(() => Db.Send(command, services: services));

        Assert.Equal(0, await Db.Read(context => context.Products.CountAsync()));
    }

    private sealed class NoHistory : IUnitOfWork
    {
        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("The history could not be written");
    }
}
