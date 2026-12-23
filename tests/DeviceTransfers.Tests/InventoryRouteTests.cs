using DeviceTransfers.Domain;

namespace DeviceTransfers.Tests;

public class InventoryRouteTests
{
    private const int Warehouse = 1;
    private const int Accounting = 2;

    private static ProductSnapshot Laptop(int productId = 7) => new(productId, 1042, "Latitude 5440", "Dell", "Noutbuk", true);

    // A laptop on its way from the warehouse to accounting
    private static InventoryRoute PendingTransfer(string? toWorker = "Sevda", string? notes = null) =>
        InventoryRoute.CreateTransfer(Laptop(), Warehouse, "Anbar", Accounting, "Mühasibatlıq", "Vüsal", toWorker, notes, "samir");

    [Fact]
    public void A_transfer_to_another_department_needs_no_worker()
    {
        InventoryRoute.RequireMove(Warehouse, "Vüsal", Accounting, null);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void A_transfer_inside_the_department_needs_a_worker(string? toWorker)
    {
        Assert.Throws<RouteException>(() => InventoryRoute.RequireMove(Warehouse, "Vüsal", Warehouse, toWorker));
    }

    [Theory]
    [InlineData("Vüsal")]
    [InlineData("  vüsal ")]
    [InlineData("VÜSAL")]
    public void A_transfer_to_the_worker_who_already_has_the_product_moves_nothing(string toWorker)
    {
        Assert.Throws<RouteException>(() => InventoryRoute.RequireMove(Warehouse, "Vüsal", Warehouse, toWorker));
    }

    [Fact]
    public void A_transfer_inside_the_department_to_another_worker_is_a_move()
    {
        InventoryRoute.RequireMove(Warehouse, "Vüsal", Warehouse, "Sevda");
        InventoryRoute.RequireMove(Warehouse, null, Warehouse, "Sevda");
    }

    [Fact]
    public void A_blank_worker_or_note_is_stored_as_nothing()
    {
        var route = PendingTransfer(toWorker: "  ", notes: "");
        Assert.Null(route.ToWorker);
        Assert.Null(route.Notes);

        route.SetToWorker("  Sevda ");
        route.SetNotes(" with the charger ");
        Assert.Equal("Sevda", route.ToWorker);
        Assert.Equal("with the charger", route.Notes);

        route.SetToWorker("");
        route.SetNotes("   ");
        Assert.Null(route.ToWorker);
        Assert.Null(route.Notes);
    }

    [Fact]
    public void Text_longer_than_its_column_is_cut_and_ends_with_an_ellipsis()
    {
        var route = InventoryRoute.CreateUpdate(
            new ExistingProduct(Warehouse, "Anbar", null), Laptop(), Warehouse, "Anbar", new string('a', 150), new string('n', 600));

        Assert.Equal(InventoryRoute.WorkerMaxLength, route.ToWorker!.Length);
        Assert.Equal(new string('a', 99) + "…", route.ToWorker);
        Assert.Equal(InventoryRoute.NotesMaxLength, route.Notes!.Length);
    }

    [Fact]
    public void The_cut_does_not_split_a_character_made_of_two_code_units()
    {
        // The emoji takes the 99th and 100th places, right where the cut falls
        var worker = new string('a', 98) + "😀" + new string('b', 20);

        var route = InventoryRoute.CreateUpdate(new ExistingProduct(Warehouse, "Anbar", null), Laptop(), Warehouse, "Anbar", worker, "note");

        Assert.Equal(new string('a', 98) + "…", route.ToWorker);
    }

    [Fact]
    public void A_pending_transfer_follows_the_product()
    {
        var route = PendingTransfer();

        route.RefreshSource(new ProductSnapshot(7, 2050, "Latitude 5450", "Dell", "Noutbuk", false), 3, "İT şöbəsi", "Könül");

        Assert.Equal((2050, "Latitude 5450", false), (route.ProductSnapshot.InventoryCode, route.ProductSnapshot.Model, route.ProductSnapshot.IsWorking));
        Assert.Equal((3, "İT şöbəsi", "Könül"), (route.FromDepartmentId, route.FromDepartmentName, route.FromWorker));
        Assert.Equal((Accounting, "Sevda"), (route.ToDepartmentId, route.ToWorker));
    }

    [Fact]
    public void A_completed_transfer_no_longer_follows_the_product()
    {
        var route = PendingTransfer();
        route.Complete("zaur");

        Assert.Throws<InvalidOperationException>(() => route.RefreshSource(Laptop(), 3, "İT şöbəsi", null));
    }

    [Fact]
    public void A_transfer_does_not_take_the_details_of_another_product()
    {
        var route = PendingTransfer();

        Assert.Throws<ArgumentException>(() => route.RefreshSource(Laptop(productId: 8), Warehouse, "Anbar", null));
    }

    [Theory]
    [InlineData(0, "Mühasibatlıq")]
    [InlineData(2, " ")]
    public void A_destination_needs_both_an_id_and_a_name(int departmentId, string departmentName)
    {
        Assert.Throws<ArgumentException>(() => PendingTransfer().UpdateDestination(departmentId, departmentName));
    }

    [Theory]
    [InlineData(true, RouteType.New)]
    [InlineData(false, RouteType.Existing)]
    public void A_product_enters_the_inventory_as_new_or_as_second_hand(bool isNewItem, RouteType expected)
    {
        var route = InventoryRoute.CreateNewInventory(Laptop(), Warehouse, "Anbar", null, isNewItem);

        Assert.Equal(expected, route.RouteType);
        Assert.Null(route.FromDepartmentId);
        Assert.Null(route.FromDepartmentName);
    }

    [Fact]
    public void A_removal_has_no_destination_and_names_who_removed_the_product()
    {
        var route = InventoryRoute.CreateRemoval(Laptop(), Warehouse, "Anbar", "Vüsal", "samir", "Product removed by samir");

        Assert.Equal(RouteType.Removal, route.RouteType);
        Assert.Equal((0, "Removed", "samir"), (route.ToDepartmentId, route.ToDepartmentName, route.ToWorker));
        Assert.Equal((Warehouse, "Vüsal"), (route.FromDepartmentId, route.FromWorker));
    }
}
