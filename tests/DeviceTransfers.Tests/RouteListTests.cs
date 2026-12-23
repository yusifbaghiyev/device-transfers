using DeviceTransfers.Application.Routes;
using DeviceTransfers.Domain;
using DeviceTransfers.Persistence;

namespace DeviceTransfers.Tests;

[Collection(PostgresCollection.Name)]
public class RouteListTests(Database db) : DatabaseTest(db)
{
    private int _warehouse;
    private int _accounting;
    private int _it;
    private int _laptop;
    private int _printer;

    // Three products, so the list starts with the three entries of their arrival
    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        _warehouse = await Department("Anbar");
        _accounting = await Department("Mühasibatlıq");
        _it = await Department("İT şöbəsi");
        _laptop = await Product(1042, _warehouse, "Çinarə Cəfərli");
        _printer = await Product(2077, _accounting, "Günel Şükürova", "LaserJet M404", "HP", "Printer");
        await Product(3015, _it, "İlqar Bağırlı", "ThinkCentre M70", "Lenovo", "Kompüter");
    }

    private Task<PagedResult<InventoryRouteDto>> List(RouteListFilter filter, int pageNumber = 1, int pageSize = 30) =>
        Db.Send(new GetAllRoutesQuery(pageNumber, pageSize, filter));

    // The search finds exactly the products with these inventory codes
    private async Task Finds(string search, params int[] codes)
    {
        var found = (await List(new RouteListFilter { Search = search })).Items.Select(route => route.InventoryCode).Order().ToArray();
        Assert.Equal(codes, found);
    }

    [Theory]
    [InlineData("muhasibatliq", 2077)]
    [InlineData("MÜHASİBATLIQ", 2077)]
    [InlineData("şükürova", 2077)]
    [InlineData("sobe", 3015)]
    [InlineData("İLQAR", 3015)]
    [InlineData("bagirli", 3015)]
    [InlineData("kompüter", 3015)]
    [InlineData("CƏFƏRLI", 1042)]
    [InlineData("LATITUDE", 1042)]
    public async Task Search_ignores_case_and_the_difference_between_Azerbaijani_letters_and_plain_ones(string typed, int found)
    {
        await Finds(typed, found);
    }

    [Fact]
    public async Task Every_word_has_to_be_found_but_each_may_be_in_a_different_column()
    {
        await Finds("hp muhasibat", 2077);
        await Finds("  printer   207 ", 2077);
        await Finds("hp anbar");
    }

    [Fact]
    public async Task Only_the_first_ten_words_of_a_search_are_used()
    {
        await Finds(string.Join(' ', Enumerable.Repeat("latitude", 10)) + " printer", 1042);
    }

    [Fact]
    public async Task A_percent_sign_or_an_underscore_is_searched_for_as_typed()
    {
        await Product(4001, _warehouse, model: "UPS 100%");
        await Product(4002, _warehouse, model: "UPS 1000");
        await Product(4003, _warehouse, model: "USB_C hub");
        await Product(4004, _warehouse, model: "USB-C hub");

        await Finds("100%", 4001);
        await Finds("usb_c", 4003);
    }

    [Fact]
    public async Task The_list_comes_in_pages_and_says_how_many_rows_there_are()
    {
        await Product(4001, _warehouse);
        await Product(4002, _warehouse);

        var page = await List(new RouteListFilter(), pageNumber: 3, pageSize: 2);

        Assert.Equal((5, 3), (page.TotalCount, page.TotalPages));
        Assert.Single(page.Items);
    }

    [Fact]
    public async Task A_page_number_or_size_out_of_range_is_brought_into_it()
    {
        var page = await List(new RouteListFilter(), pageNumber: 0, pageSize: 5000);
        Assert.Equal((1, InventoryRouteRepository.MaxPageSize), (page.PageNumber, page.PageSize));

        Assert.Empty((await List(new RouteListFilter(), pageNumber: int.MaxValue)).Items);
    }

    [Fact]
    public async Task Pending_transfers_come_first_and_then_the_most_recently_completed()
    {
        var done = await Transfer(_printer, _it);
        await Complete(done.Id);
        var waiting = await Transfer(_laptop, _accounting);

        var rows = (await List(new RouteListFilter())).Items;

        Assert.Equal([waiting.Id, done.Id], rows.Take(2).Select(route => route.Id));
        Assert.All(rows.Skip(2), route => Assert.Equal(RouteType.New, route.RouteType));
    }

    [Fact]
    public async Task The_list_is_narrowed_by_state_type_category_and_department()
    {
        var waiting = await Transfer(_laptop, _accounting);

        Assert.Equal(waiting.Id, Assert.Single((await List(new RouteListFilter { IsCompleted = false })).Items).Id);
        Assert.Equal(3, (await List(new RouteListFilter { RouteTypes = [RouteType.New, RouteType.Existing] })).TotalCount);
        Assert.Equal(2077, Assert.Single((await List(new RouteListFilter { Categories = ["Printer"] })).Items).InventoryCode);

        // The warehouse is the receiving end of the laptop's arrival and the sending end of its transfer
        Assert.Equal(2, (await List(new RouteListFilter { DepartmentId = _warehouse })).TotalCount);
        Assert.Equal(2, (await List(new RouteListFilter { Departments = ["Mühasibatlıq"] })).TotalCount);
    }

    [Fact]
    public async Task The_end_date_counts_as_the_whole_day()
    {
        var entry = (await History(_laptop))[0];
        var day = DateOnly.FromDateTime(entry.CreatedAt);

        Assert.Contains((await List(new RouteListFilter { StartDate = day, EndDate = day })).Items, route => route.Id == entry.Id);
        Assert.DoesNotContain((await List(new RouteListFilter { EndDate = day.AddDays(-1) })).Items, route => route.Id == entry.Id);
        Assert.DoesNotContain((await List(new RouteListFilter { StartDate = day.AddDays(1) })).Items, route => route.Id == entry.Id);
    }

    [Theory]
    [InlineData(false, "Anbar", "Mühasibatlıq")]
    [InlineData(true, "Mühasibatlıq", "Anbar")]
    public async Task Sorted_by_the_sending_department_entries_without_one_stay_last_in_both_directions(bool descending, string first, string second)
    {
        await Transfer(_laptop, _accounting);
        await Transfer(_printer, _it);

        var rows = (await List(new RouteListFilter { Sort = "from", Descending = descending })).Items;

        Assert.Equal([first, second, null, null, null], rows.Select(route => route.FromDepartmentName));
    }
}
