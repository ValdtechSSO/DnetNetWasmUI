using Dnet.NetWasm.Components.List;
using Dnet.NetWasm.Infrastructure.Models.SearchModels;
using NetWasm.UI.Dom;

namespace Dnet.NetWasm.UnitTests;

public class ListTests
{
    public sealed record Person(string Name, string Address, bool IsActive = false);

    private static List<Person> People() =>
    [
        new("Carla Diaz", "Madrid"), new("Ana Cruz", "Sevilla"), new("Bruno Leal", "Bilbao", IsActive: true),
        new("Elena Rios", "Valencia"), new("Dario Paz", "Malaga"), new("Fabio Gil", "Cadiz"), new("Gema Sanz", "Leon"),
    ];

    private static ListOptions<Person> Options(Action<ListOptions<Person>>? change = null)
    {
        var options = new ListOptions<Person>
        {
            DisplayValueConverter = p => p.Name, SupportTextValueConverter = p => p.Address, SortedData = p => p.Name,
            SearchValueConverter = p => p.Name, DisableItem = p => p.IsActive, EnableSearching = true, EnableSorting = true,
            CheckboxSelectionColumn = true, ShowHeader = true, ShowFooter = true,
        };
        change?.Invoke(options);
        return options;
    }

    private static TestRenderer Render(DnetList<Person> list)
    {
        var r = TestRenderer.Render(list, new Services().AddDnet());
        VirtualizeHost.ShowAll(r);
        return r;
    }

    private static string[] Names(TestRenderer r) => r.FindAll(".dnet-list-item .dnet-list-item-headline").Select(e => e.Text.Trim()).ToArray();

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            await Task.Delay(10);
            Scheduler.Flush();
        }
    }

    [Fact]
    public void Renders_search_header_rows_checkboxes_and_count()
    {
        using var r = Render(new DnetList<Person> { Items = People(), ListOptions = Options() });

        Assert.Single(r.FindAll(".dnet-list-wrapper form.dnet-list-form .dnet-form-field-plain-wrapper"));
        Assert.Equal("Buscar", r.Find(".dnet-list-form .dnet-form-field-plain-label").Text);
        var search = r.Find(".dnet-list-form input");
        Assert.Equal("Buscar…", search.GetAttribute("placeholder"));
        Assert.Equal("Buscar", search.GetAttribute("aria-label"));
        Assert.Equal("Elementos", r.Find(".dnet-list-header-text").Text);
        Assert.Equal("dnet-list-header-sort-icon dnet-icon-sort", r.Find(".dnet-list-header-sort-icon").GetAttribute("class"));
        Assert.Equal("Seleccionar todos los elementos", r.Find(".dnet-list-header-checkall input").GetAttribute("aria-label"));

        Assert.Equal(["Carla Diaz", "Ana Cruz", "Bruno Leal", "Elena Rios", "Dario Paz", "Fabio Gil", "Gema Sanz"], Names(r));
        var first = r.FindAll(".dnet-list-item")[0];
        Assert.Equal("dnet-list-item", first.GetAttribute("class"));
        Assert.Equal("true", first.GetAttribute("draggable"));
        Assert.Equal("Madrid", first.Find(".dnet-list-item-supporting-text").Text);
        Assert.Equal("Seleccionar Carla Diaz", first.Find(".dnet-checkbox input").GetAttribute("aria-label"));

        // The disabled contact: greyed text, not draggable, no checkbox.
        var disabled = r.FindAll(".dnet-list-item")[2];
        Assert.Equal("false", disabled.GetAttribute("draggable"));
        Assert.Equal("dnet-list-item-headline disabled", disabled.Find(".dnet-list-item-headline").GetAttribute("class"));
        Assert.Empty(disabled.FindAll(".dnet-checkbox"));

        Assert.Equal("Total: 7", r.Find(".dnet-list-footer .dnet-list-count").Text);
    }

    [Fact]
    public void Requires_items_and_a_display_converter_or_item_content()
    {
        var noText = Assert.Throws<InvalidOperationException>(() => Render(new DnetList<Person> { Items = People(), ListOptions = new ListOptions<Person>() }));
        Assert.Contains("DisplayValueConverter", noText.Message);
        var noItems = Assert.Throws<InvalidOperationException>(() => Render(new DnetList<Person> { ListOptions = Options() }));
        Assert.Contains("'Items'", noItems.Message);
    }

    [Fact]
    public void Selection_select_all_and_single_select_follow_Dnet_Blazor()
    {
        var reports = new List<string[]>();
        var clicked = new List<string>();
        using var r = Render(new DnetList<Person>
        {
            Items = People(), ListOptions = Options(),
            OnSelectionChange = selected => reports.Add(selected.Select(p => p.Name).ToArray()), OnCheckboxClick = p => clicked.Add(p.Name),
        });

        r.Dispatch(r.FindAll(".dnet-list-item .dnet-checkbox input")[0], new DomEvent("change", isChecked: true));
        r.Dispatch(r.FindAll(".dnet-list-item .dnet-checkbox input")[1], new DomEvent("change", isChecked: true));
        Scheduler.Flush();
        Assert.Equal(["Carla Diaz", "Ana Cruz"], reports[^1]);
        Assert.Equal(["Carla Diaz", "Ana Cruz"], clicked);
        Assert.Equal("dnet-list-item dnet-row-selected", r.FindAll(".dnet-list-item")[0].GetAttribute("class"));

        // Select all skips the disabled contact; clearing it deselects everything.
        r.Dispatch(r.Find(".dnet-list-header-checkall input"), new DomEvent("change", isChecked: true));
        Scheduler.Flush();
        Assert.Equal(6, reports[^1].Length);
        Assert.DoesNotContain("Bruno Leal", reports[^1]);
        Assert.Equal(6, r.FindAll(".dnet-list-item.dnet-row-selected").Count);
        Assert.All(r.FindAll(".dnet-list-item .dnet-checkbox input"), input => Assert.Equal(true, input.GetProperty("checked")));
        r.Dispatch(r.Find(".dnet-list-header-checkall input"), new DomEvent("change", isChecked: false));
        Scheduler.Flush();
        Assert.Empty(reports[^1]);
        Assert.Empty(r.FindAll(".dnet-list-item.dnet-row-selected"));
    }

    [Fact]
    public void Single_select_keeps_only_the_last_choice()
    {
        var reports = new List<string[]>();
        using var single = Render(new DnetList<Person>
        {
            Items = People(), ListOptions = Options(o => o.MultiSelect = false),
            OnSelectionChange = selected => reports.Add(selected.Select(p => p.Name).ToArray()),
        });
        single.Dispatch(single.FindAll(".dnet-list-item .dnet-checkbox input")[0], new DomEvent("change", isChecked: true));
        single.Dispatch(single.FindAll(".dnet-list-item .dnet-checkbox input")[1], new DomEvent("change", isChecked: true));
        Scheduler.Flush();
        Assert.Equal(["Ana Cruz"], reports[^1]);
        Assert.Equal(false, single.FindAll(".dnet-list-item .dnet-checkbox input")[0].GetProperty("checked"));
        Assert.Single(single.FindAll(".dnet-list-item.dnet-row-selected"));
    }

    [Fact]
    public void Search_sorting_and_pagination_work_locally() => SingleThread.Run(async () =>
    {
        using var r = Render(new DnetList<Person> { Items = People(), ListOptions = Options(o => { o.EnablePagingination = true; o.PageSize = 3; }) });
        Assert.Equal(["Carla Diaz", "Ana Cruz", "Bruno Leal"], Names(r));
        Assert.Equal("1 - 3 de 7", r.Find(".dnet-paginator-range-label").Text);
        Assert.Equal("de 3", r.FindAll(".dnet-paginator-page-container span")[1].Text);

        r.Click(r.Find(".dnet-paginator-navigation-next"));
        Scheduler.Flush();
        Assert.Equal(["Elena Rios", "Dario Paz", "Fabio Gil"], Names(r));
        Assert.Equal("4 - 6 de 7", r.Find(".dnet-paginator-range-label").Text);

        // Header click: ascending, descending, then none (Dnet.Blazor's comparer sorts ascending again for none).
        r.Click(r.Find(".dnet-list-header-content"));
        Scheduler.Flush();
        Assert.Equal("dnet-list-header-sort-icon dnet-icon-asc", r.Find(".dnet-list-header-sort-icon").GetAttribute("class"));
        Assert.Equal(["Dario Paz", "Elena Rios", "Fabio Gil"], Names(r));   // still page 2
        r.Click(r.Find(".dnet-list-header-content"));
        Scheduler.Flush();
        Assert.Equal("dnet-list-header-sort-icon dnet-icon-desc", r.Find(".dnet-list-header-sort-icon").GetAttribute("class"));
        Assert.Equal(["Dario Paz", "Carla Diaz", "Bruno Leal"], Names(r));
        r.Click(r.Find(".dnet-list-header-content"));
        Scheduler.Flush();
        Assert.Equal("dnet-list-header-sort-icon dnet-icon-sort", r.Find(".dnet-list-header-sort-icon").GetAttribute("class"));

        // Searching (after the field's pause) filters case-insensitively and returns to page 1.
        var search = r.Find(".dnet-list-form input");
        r.Input(search, "RI");
        await Until(() => Names(r).Length == 2);
        Assert.Equal(["Dario Paz", "Elena Rios"], Names(r));   // "none" sorted ascending again, as Dnet.Blazor's comparer does
        Assert.Equal("1 - 2 de 2", r.Find(".dnet-paginator-range-label").Text);

        // The field's clear button shows everything again.
        r.Click(r.Find(".dnet-list-form .dnet-component-icon-wrapper"));
        Scheduler.Flush();
        Assert.Equal(3, Names(r).Length);
        Assert.Equal("1 - 3 de 7", r.Find(".dnet-paginator-range-label").Text);
    });

    [Fact]
    public void Server_side_reports_requests_and_takes_new_rows() => SingleThread.Run(async () =>
    {
        var searches = new List<SearchModel>();
        var sorts = new List<SearchModel>();
        var pages = new List<SearchModel>();
        DnetList<Person> list = null!;
        using var r = Render(list = new DnetList<Person>
        {
            Items = People().Take(3).ToList(),
            ListOptions = Options(o =>
            {
                o.EnableServerSide = true; o.EnablePagingination = true; o.PageSize = 3;
                o.ServerSideSearchColumns = ["Name", "Address"]; o.ServerSideSortColumn = "Name";
            }),
            OnSearch = searches.Add, OnSort = sorts.Add, OnPaginationChanged = pages.Add,
        });

        r.Click(r.Find(".dnet-list-header-content"));
        Scheduler.Flush();
        Assert.Equal(SortOrder.Ascending, sorts[^1].SortModel.Order);

        r.Input(r.Find(".dnet-list-form input"), "an");
        await Until(() => searches.Count == 1);
        var request = searches[0];
        Assert.Equal(["Name", "Address"], request.AdvancedFilterModels.Select(f => f.Column));
        Assert.All(request.AdvancedFilterModels, f => Assert.Equal("an", f.Value));
        Assert.Equal("Name", request.SortModel.ColumnName);

        list.SetRowData(People().Skip(3).Take(3).ToList(), totalItems: 7, page: 1);
        Scheduler.Flush();
        Assert.Equal(["Elena Rios", "Dario Paz", "Fabio Gil"], Names(r));
        Assert.Equal("1 - 3 de 7", r.Find(".dnet-paginator-range-label").Text);

        r.Click(r.Find(".dnet-paginator-navigation-next"));
        Scheduler.Flush();
        Assert.Equal(2, pages[^1].PaginationModel.CurrentPage);
        Assert.Equal(7, pages[^1].PaginationModel.ItemsCount);
    });

    [Fact]
    public void Transfer_fades_then_reports_and_drag_and_drop_moves_between_connected_lists() => SingleThread.Run(async () =>
    {
        var transferred = new List<string>();
        var dropped = new List<string[]>();
        var dragService = new DnetListDragAndDropService<Person>();
        var services = new Services().AddDnet().Add(dragService);
        var left = new DnetList<Person>
        {
            Items = People(), ListOptions = Options(o => o.ContainerName = "left"), OnTransfer = p => transferred.Add(p.Name),
        };
        var right = new DnetList<Person>
        {
            Items = new List<Person>(), ListOptions = Options(o => { o.ContainerName = "right"; o.ConnectedTo = "left"; }),
            OnDrop = items => dropped.Add(items.Select(p => p.Name).ToArray()),
        };
        using var r = TestRenderer.Render(new Pair(left, right), services);
        VirtualizeHost.ShowAll(r);

        var ana = r.FindAll("#a .dnet-list-item")[1];
        r.Click(ana.Find(".dnet-list-item-content"));
        Scheduler.Flush();
        Assert.Equal("dnet-list-item dnet-item-fadeout", ana.GetAttribute("class"));
        Assert.Empty(transferred);
        await Until(() => transferred.Count == 1);
        Assert.Equal(["Ana Cruz"], transferred);

        // A disabled contact neither transfers nor drags.
        r.Click(r.FindAll("#a .dnet-list-item")[2].Find(".dnet-list-item-content"));
        await Task.Delay(600);
        Scheduler.Flush();
        Assert.Single(transferred);

        // Dragging an unselected row carries it; the connected list receives it on drop.
        r.Dispatch(r.FindAll("#a .dnet-list-item")[0], new DomEvent("dragstart"));
        r.Dispatch(r.Find("#b .dnet-list-items"), new DomEvent("drop"));
        Scheduler.Flush();
        Assert.Equal(["Carla Diaz"], dropped[^1]);
    });

    [Fact]
    public void Unmounted_rows_release_their_state_signals_when_paging_or_reloading()
    {
        DnetList<Person> list = null!;
        using var r = Render(list = new DnetList<Person>
        {
            Items = People(),
            ListOptions = Options(o => { o.EnablePagingination = true; o.PageSize = 2; o.CheckboxSelectionColumn = true; }),
        });

        Assert.Equal(2, list.MountedRowCount);
        r.Click(r.Find(".dnet-paginator-navigation-next"));
        Scheduler.Flush();
        Assert.Equal(2, list.MountedRowCount);

        list.SetRowData(People().Take(1).ToList());
        Scheduler.Flush();
        Assert.Equal(1, list.MountedRowCount);
    }

    private sealed class Pair(DnetList<Person> a, DnetList<Person> b) : Component
    {
        protected override Node Build() => Div(Div(Id("a"), a), Div(Id("b"), b));
    }
}
