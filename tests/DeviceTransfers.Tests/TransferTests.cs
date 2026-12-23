using DeviceTransfers.Application;
using DeviceTransfers.Application.Routes;
using DeviceTransfers.Catalog;
using DeviceTransfers.Domain;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace DeviceTransfers.Tests;

[Collection(PostgresCollection.Name)]
public class TransferTests(Database db) : DatabaseTest(db)
{
    private int _warehouse;
    private int _accounting;
    private int _laptop;

    // A laptop in the warehouse with Vüsal, and accounting to send it to
    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        _warehouse = await Department("Anbar");
        _accounting = await Department("Mühasibatlıq");
        _laptop = await Product(1042, _warehouse, "Vüsal");
    }

    private ProductDetails Laptop(int? departmentId = null, string? worker = "Vüsal", string model = "Latitude 5440", bool isPresent = true) =>
        new(model, "Dell", "Noutbuk", departmentId ?? _warehouse, worker, IsPresent: isPresent);

    private Task Edit(int routeId, UpdateRouteDto dto) => Db.Send(new UpdateRoute.Command(routeId, dto));

    [Fact]
    public async Task A_new_transfer_waits_and_the_product_stays_where_it_is()
    {
        var route = await Transfer(_laptop, _accounting, "Sevda", "with the charger");

        Assert.False(route.IsCompleted);
        Assert.Equal(("Anbar", "Vüsal"), (route.FromDepartmentName, route.FromWorker));
        Assert.Equal(("Mühasibatlıq", "Sevda", "with the charger"), (route.ToDepartmentName, route.ToWorker, route.Notes));
        Assert.Equal("samir", route.StartedBy);

        var product = await Stored(_laptop);
        Assert.Equal((_warehouse, "Vüsal"), (product!.DepartmentId, product.Worker));
    }

    [Fact]
    public async Task Completing_a_transfer_moves_the_product()
    {
        var route = await Transfer(_laptop, _accounting, "Sevda");

        await Complete(route.Id, "zaur");

        var product = await Stored(_laptop);
        Assert.Equal((_accounting, "Sevda"), (product!.DepartmentId, product.Worker));

        var completed = await Route(route.Id);
        Assert.True(completed.IsCompleted);
        Assert.NotNull(completed.CompletedAt);
        Assert.Equal(("samir", "zaur"), (completed.StartedBy, completed.CompletedBy));
    }

    [Fact]
    public async Task A_product_has_one_pending_transfer_at_a_time()
    {
        await Transfer(_laptop, _accounting);

        var error = await Assert.ThrowsAsync<RouteException>(() => Transfer(_laptop, _accounting, "Sevda"));

        Assert.Contains("already has a pending transfer", error.Message);
    }

    [Fact]
    public async Task A_product_can_be_transferred_again_after_the_earlier_transfer_is_completed_or_withdrawn()
    {
        var first = await Transfer(_laptop, _accounting);
        await Complete(first.Id);

        var second = await Transfer(_laptop, _warehouse);
        await Db.Send(new DeleteRoute.Command(second.Id));

        var third = await Transfer(_laptop, _warehouse);
        Assert.Equal("Mühasibatlıq", third.FromDepartmentName);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" vüsal ")]
    public async Task A_transfer_that_would_move_nothing_is_refused(string? toWorker)
    {
        await Assert.ThrowsAsync<RouteException>(() => Transfer(_laptop, _warehouse, toWorker));

        Assert.DoesNotContain(await History(_laptop), route => route.RouteType == RouteType.Transfer);
    }

    [Fact]
    public async Task A_transfer_cannot_go_to_an_inactive_department()
    {
        await Db.Change(async context => (await context.Departments.FindAsync(_accounting))!.Deactivate());

        await Assert.ThrowsAsync<RouteException>(() => Transfer(_laptop, _accounting));
    }

    [Fact]
    public async Task An_unknown_product_or_department_is_reported_as_not_found()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => Transfer(999, _accounting));
        await Assert.ThrowsAsync<NotFoundException>(() => Transfer(_laptop, 999));
        await Assert.ThrowsAsync<NotFoundException>(() => Complete(999));
    }

    [Fact]
    public async Task A_worker_name_too_long_for_its_column_is_refused_before_anything_is_saved()
    {
        await Assert.ThrowsAsync<ValidationException>(() => Transfer(_laptop, _accounting, new string('a', 101)));

        var route = await Transfer(_laptop, _accounting);
        await Assert.ThrowsAsync<ValidationException>(() => Edit(route.Id, new UpdateRouteDto(Notes: new string('n', 501))));
    }

    [Fact]
    public async Task An_edit_changes_only_what_was_sent_and_clears_what_was_sent_blank()
    {
        var route = await Transfer(_laptop, _accounting, "Sevda", "with the charger");

        await Edit(route.Id, new UpdateRouteDto(Notes: "without the charger"));
        var edited = await Route(route.Id);
        Assert.Equal(("Sevda", "without the charger"), (edited.ToWorker, edited.Notes));

        await Edit(route.Id, new UpdateRouteDto(ToWorker: "", Notes: " "));
        edited = await Route(route.Id);
        Assert.Equal((null, null), (edited.ToWorker, edited.Notes));
    }

    [Fact]
    public async Task An_edit_to_another_department_stores_its_name_as_well()
    {
        var it = await Department("İT şöbəsi");
        var route = await Transfer(_laptop, _accounting);

        await Edit(route.Id, new UpdateRouteDto(ToDepartmentId: it));

        var edited = await Route(route.Id);
        Assert.Equal((it, "İT şöbəsi"), (edited.ToDepartmentId, edited.ToDepartmentName));
    }

    [Fact]
    public async Task An_edit_must_not_leave_a_transfer_that_moves_nothing()
    {
        var route = await Transfer(_laptop, _accounting);

        // Back to its own department, with nobody new to take it
        await Assert.ThrowsAsync<RouteException>(() => Edit(route.Id, new UpdateRouteDto(ToDepartmentId: _warehouse)));

        Assert.Equal(_accounting, (await Route(route.Id)).ToDepartmentId);
    }

    [Fact]
    public async Task A_withdrawn_transfer_is_gone_and_the_product_has_not_moved()
    {
        var route = await Transfer(_laptop, _accounting);

        await Db.Send(new DeleteRoute.Command(route.Id));

        Assert.Null(await Db.Send(new GetRouteByIdQuery(route.Id)));
        Assert.Equal(_warehouse, (await Stored(_laptop))!.DepartmentId);
    }

    [Fact]
    public async Task A_completed_transfer_cannot_be_edited_withdrawn_or_completed_again()
    {
        var route = await Transfer(_laptop, _accounting);
        await Complete(route.Id);

        await Assert.ThrowsAsync<RouteException>(() => Edit(route.Id, new UpdateRouteDto(Notes: "too late")));
        await Assert.ThrowsAsync<RouteException>(() => Db.Send(new DeleteRoute.Command(route.Id)));
        await Assert.ThrowsAsync<RouteException>(() => Complete(route.Id));
    }

    [Fact]
    public async Task A_transfer_is_not_completed_into_a_department_deactivated_while_it_waited()
    {
        var route = await Transfer(_laptop, _accounting);
        await Db.Change(async context => (await context.Departments.FindAsync(_accounting))!.Deactivate());

        await Assert.ThrowsAsync<RouteException>(() => Complete(route.Id));

        Assert.False((await Route(route.Id)).IsCompleted);
    }

    [Fact]
    public async Task A_transfer_is_not_completed_when_the_product_got_there_by_itself()
    {
        var route = await Transfer(_laptop, _accounting, "Sevda");
        await Db.Send(new UpdateProduct.Command(_laptop, Laptop(_accounting, "Sevda")));

        await Assert.ThrowsAsync<RouteException>(() => Complete(route.Id));

        Assert.False((await Route(route.Id)).IsCompleted);
    }

    [Fact]
    public async Task A_product_that_is_not_present_is_neither_transferred_nor_received()
    {
        var route = await Transfer(_laptop, _accounting);
        await Db.Send(new UpdateProduct.Command(_laptop, Laptop(isPresent: false)));

        await Assert.ThrowsAsync<RouteException>(() => Complete(route.Id));

        await Db.Send(new DeleteRoute.Command(route.Id));
        await Assert.ThrowsAsync<RouteException>(() => Transfer(_laptop, _accounting));
    }

    [Fact]
    public async Task A_transfer_completes_with_the_product_and_the_names_as_they_are_now()
    {
        var route = await Transfer(_laptop, _accounting, "Sevda");

        // Both changes are made behind the transfer's back, without the event that keeps a pending transfer in step
        await Db.Change(async context =>
        {
            var warehouse = (await context.Departments.FindAsync(_warehouse))!;
            warehouse.Rename("Mərkəzi anbar");
            (await context.Products.FindAsync(_laptop))!.Update(Laptop(worker: "Könül", model: "Latitude 5450"), warehouse);
        });

        await Complete(route.Id);

        var completed = await Route(route.Id);
        Assert.Equal(("Latitude 5450", "Mərkəzi anbar", "Könül"), (completed.Model, completed.FromDepartmentName, completed.FromWorker));
    }

    [Fact]
    public async Task A_completion_that_cannot_move_the_product_leaves_the_transfer_pending()
    {
        var route = await Transfer(_laptop, _accounting);
        await using var services = Db.Services(s => s.AddScoped<IProductTransfers, NoTransfers>());

        await Assert.ThrowsAsync<InvalidOperationException>(() => Db.Send(new CompleteRoute.Command(route.Id), services: services));

        Assert.False((await Route(route.Id)).IsCompleted);
    }

    private sealed class NoTransfers : IProductTransfers
    {
        public Task ApplyTransferAsync(int productId, int toDepartmentId, string? toWorker, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("The product could not be moved");
    }
}
