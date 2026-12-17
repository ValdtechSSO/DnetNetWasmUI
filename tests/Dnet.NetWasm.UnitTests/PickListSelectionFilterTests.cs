using Dnet.NetWasm.Components.PickList;
using NetWasm.UI.Dom;

namespace Dnet.NetWasm.UnitTests;

/// <summary>The PickList's selection filter, which Dnet.Blazor's does not have (ADR-0026).</summary>
public class PickListSelectionFilterTests
{
    private sealed record Team(int Id, string Name);

    private static readonly Team[] Teams =
    [
        new(1, "Alicante Thunder"), new(2, "Bilbao Titans"), new(3, "Burgos Bears"), new(4, "Cádiz Sharks"), new(5, "Denia Waves"),
    ];

    private static readonly Slot<Team> TeamTemplate = new(team => Span(team.Name));

    private static TestRenderer Render(PickList<Team, int> list, string culture = "en-US") =>
        TestRenderer.Render(list, new Services().AddDnet(culture));

    private static PickList<Team, int> Local(Signal<ISet<int>> selected, int pageSize = 10, bool button = true) => new()
    {
        Items = new((IReadOnlyList<Team>?)Teams), ItemKey = team => team.Id, ItemTemplate = TeamTemplate,
        SearchTextSelector = team => team.Name, SelectedKeys = selected, PageSize = pageSize,
        SelectedKeysChanged = keys => selected.Value = keys, ShowSelectionFilter = button,
    };

    private static string[] Shown(TestRenderer r) => r.FindAll(".dnet-pick-list-item-content").Select(e => e.Text.Trim()).ToArray();

    private static TestElement Filter(TestRenderer r) => r.Find(".dnet-pick-list-actions .dnet-pick-list-filter");

    private static void Cycle(TestRenderer r)
    {
        r.Click(Filter(r));
        Scheduler.Flush();
    }

    [Fact]
    public void Without_the_option_the_actions_are_Dnet_Blazors_two()
    {
        using var r = Render(Local(new Signal<ISet<int>>(new HashSet<int> { 1 }), button: false));
        Assert.Equal(["Select page", "Clear"], r.FindAll(".dnet-pick-list-actions button").Select(b => b.Text.Trim()));
        Assert.Empty(r.FindAll(".dnet-pick-list-filter"));
    }

    [Fact]
    public void The_button_cycles_every_item_the_selected_ones_and_the_others()
    {
        var selected = new Signal<ISet<int>>(new HashSet<int> { 2, 4 });
        using var r = Render(Local(selected));
        var actions = r.FindAll(".dnet-pick-list-actions button");
        Assert.Equal(["Filter", "Select page", "Clear"], actions.Select(b => b.Text.Trim()));
        var filter = Filter(r);
        Assert.Contains("dnet-button", filter.GetAttribute("class"));
        Assert.EndsWith("dnet-pick-list-filter", filter.GetAttribute("class"));
        Assert.Equal("false", filter.GetAttribute("aria-pressed"));
        Assert.Equal("Filter", filter.GetAttribute("title"));
        Assert.Equal(5, Shown(r).Length);

        Cycle(r);
        Assert.Equal(["Bilbao Titans", "Cádiz Sharks"], Shown(r));
        Assert.Equal("Filter: Selected", Filter(r).Text.Trim());
        Assert.Equal("Filter: Selected", Filter(r).GetAttribute("title"));
        Assert.Equal("true", Filter(r).GetAttribute("aria-pressed"));
        Assert.EndsWith("dnet-pick-list-filter dnet-pick-list-action-active dnet-pick-list-filter-selected", Filter(r).GetAttribute("class"));
        // The counter is the selection of the whole list, whatever is shown.
        Assert.Equal("Selected: 2 / 5", r.Find(".dnet-pick-list-counter").Text.Trim());

        Cycle(r);
        Assert.Equal(["Alicante Thunder", "Burgos Bears", "Denia Waves"], Shown(r));
        Assert.Equal("Filter: Selected = False", Filter(r).Text.Trim());
        Assert.EndsWith("dnet-pick-list-filter dnet-pick-list-action-active dnet-pick-list-filter-unselected", Filter(r).GetAttribute("class"));

        Cycle(r);
        Assert.Equal(5, Shown(r).Length);
        Assert.Equal("false", Filter(r).GetAttribute("aria-pressed"));
    }

    [Fact]
    public void A_filtered_list_follows_the_selection_the_search_and_the_pages()
    {
        var selected = new Signal<ISet<int>>(new HashSet<int> { 1, 2, 4 });
        using var r = Render(Local(selected, pageSize: 2));
        r.Click(r.Find(".dnet-paginator-navigation-next"));
        Scheduler.Flush();
        Assert.Equal(["Burgos Bears", "Cádiz Sharks"], Shown(r));

        // Another filter starts at the first page, and the pages count what the filter leaves.
        Cycle(r);
        Assert.Equal(["Alicante Thunder", "Bilbao Titans"], Shown(r));
        Assert.Equal("1 - 2 of 3", r.Find(".dnet-paginator-range-label").Text.Trim());

        // An item switched off leaves the list of selected ones at once.
        r.Dispatch(r.Find("input[type=checkbox]"), new DomEvent("change", isChecked: false));
        Scheduler.Flush();
        Assert.Equal(["Bilbao Titans", "Cádiz Sharks"], Shown(r));
        Assert.Equal("1 - 2 of 2", r.Find(".dnet-paginator-range-label").Text.Trim());

        // The search narrows what the filter leaves; nothing left is "no results", not "no items".
        r.Input(r.Find("input[role=searchbox]"), "sharks");
        Scheduler.Flush();
        Assert.Equal(["Cádiz Sharks"], Shown(r));
        r.Input(r.Find("input[role=searchbox]"), "");
        Scheduler.Flush();
        selected.Value = new HashSet<int>();
        Scheduler.Flush();
        Assert.Empty(Shown(r));
        Assert.Equal("No results", r.Find(".dnet-pick-list-status").Text.Trim());
    }

    [Fact]
    public void The_filter_is_two_way_and_only_the_buttons_changes_are_reported()
    {
        var selected = new Signal<ISet<int>>(new HashSet<int> { 3 });
        var filter = new Signal<PickListSelectionFilter>(PickListSelectionFilter.Selected);
        var changes = new List<PickListSelectionFilter>();
        var list = Local(selected);
        list.SelectionFilter = filter;
        list.SelectionFilterChanged = changes.Add;
        using var r = Render(list);
        Assert.Equal(["Burgos Bears"], Shown(r));
        Assert.Equal("true", Filter(r).GetAttribute("aria-pressed"));

        Cycle(r);
        Assert.Equal(PickListSelectionFilter.Unselected, filter.Value);
        Assert.Equal(4, Shown(r).Length);
        Assert.Equal([PickListSelectionFilter.Unselected], changes);

        filter.Value = PickListSelectionFilter.All;
        Scheduler.Flush();
        Assert.Equal(5, Shown(r).Length);
        Assert.Equal("Filter", Filter(r).Text.Trim());
        Assert.Single(changes);
    }

    [Fact]
    public void A_bound_filter_works_without_the_button_and_starts_from_the_default()
    {
        var selected = new Signal<ISet<int>>(new HashSet<int> { 5 });
        var list = Local(selected, button: false);
        list.DefaultSelectionFilter = PickListSelectionFilter.Unselected;
        using var r = Render(list);
        Assert.Empty(r.FindAll(".dnet-pick-list-filter"));
        Assert.Equal(["Alicante Thunder", "Bilbao Titans", "Burgos Bears", "Cádiz Sharks"], Shown(r));
    }

    [Fact]
    public void The_labels_come_from_the_strings_or_from_the_catalogs_own_words()
    {
        var selected = new Signal<ISet<int>>(new HashSet<int> { 1 });
        using (var r = Render(Local(selected), "es-ES"))
        {
            Assert.Equal("Filtrar", Filter(r).Text.Trim());
            Cycle(r);
            Assert.Equal("Filtrar: Seleccionados", Filter(r).Text.Trim());
            Cycle(r);
            Assert.Equal("Filtrar: Seleccionados = Falso", Filter(r).Text.Trim());
        }

        var custom = Local(selected);
        custom.Strings = new PickListStrings { SelectionFilterAllLabel = "Show: all", SelectionFilterSelectedLabel = "Show: selected", SelectionFilterUnselectedLabel = "Show: unselected" };
        using (var r = Render(custom))
        {
            Assert.Equal("Show: all", Filter(r).Text.Trim());
            Cycle(r);
            Assert.Equal("Show: selected", Filter(r).GetAttribute("title"));
            Cycle(r);
            Assert.Equal("Show: unselected", Filter(r).Text.Trim());
            // The other labels still come from the catalog.
            Assert.Equal("Select page", r.FindAll(".dnet-pick-list-actions button")[1].Text.Trim());
        }

        Assert.Equal("Filter: Selected = False", PickListStrings.Default.SelectionFilterUnselectedLabel);
    }

    [Fact]
    public void A_provider_gets_the_filter_and_is_asked_again_when_it_or_the_filtered_selection_changes()
    {
        var requests = new List<PickListItemsProviderRequest>();
        var selected = new Signal<ISet<int>>(new HashSet<int> { 1, 2, 3 });
        PickListItemsProvider<Team> provider = request =>
        {
            requests.Add(request);
            var keys = selected.Peek();
            var matches = request.SelectionFilter switch
            {
                PickListSelectionFilter.Selected => Teams.Where(team => keys.Contains(team.Id)).ToArray(),
                PickListSelectionFilter.Unselected => Teams.Where(team => !keys.Contains(team.Id)).ToArray(),
                _ => Teams,
            };
            var page = matches.Skip(request.PageIndex * request.PageSize).Take(request.PageSize).ToArray();
            return new ValueTask<PickListItemsProviderResult<Team>>(new PickListItemsProviderResult<Team>(
                page, request.RequestTotalCount ? Teams.Length : null, request.RequestFilteredCount ? matches.Length : null));
        };
        var list = new PickList<Team, int>
        {
            ItemsProvider = provider, ItemKey = team => team.Id, ItemTemplate = TeamTemplate, SelectedKeys = selected,
            SelectedKeysChanged = keys => selected.Value = keys, PageSize = 2, ShowSelectionFilter = true,
        };
        using var r = Render(list);
        Assert.Equal(PickListSelectionFilter.All, Assert.Single(requests).SelectionFilter);
        r.Click(r.Find(".dnet-paginator-navigation-next"));
        Scheduler.Flush();
        Assert.Equal(["Burgos Bears", "Cádiz Sharks"], Shown(r));

        // Another filter: the first page again, with a new filtered count.
        Cycle(r);
        var filtered = requests[^1];
        Assert.Equal(PickListSelectionFilter.Selected, filtered.SelectionFilter);
        Assert.Equal(0, filtered.PageIndex);
        Assert.True(filtered.RequestFilteredCount);
        Assert.False(filtered.RequestTotalCount);
        Assert.Equal(["Alicante Thunder", "Bilbao Titans"], Shown(r));
        Assert.Equal("1 - 2 of 3", r.Find(".dnet-paginator-range-label").Text.Trim());

        // While it filters, another selection asks again, on the page shown.
        var count = requests.Count;
        r.Dispatch(r.Find("input[type=checkbox]"), new DomEvent("change", isChecked: false));
        Scheduler.Flush();
        Assert.Equal(count + 1, requests.Count);
        Assert.Equal(PickListSelectionFilter.Selected, requests[^1].SelectionFilter);
        Assert.True(requests[^1].RequestFilteredCount);
        Assert.Equal(["Bilbao Titans", "Burgos Bears"], Shown(r));
        Assert.Equal("Selected: 2 / 5", r.Find(".dnet-pick-list-counter").Text.Trim());

        // Without a filter, a selection asks for nothing.
        Cycle(r);
        Cycle(r);
        Assert.Equal(PickListSelectionFilter.All, requests[^1].SelectionFilter);
        count = requests.Count;
        r.Dispatch(r.Find("input[type=checkbox]"), new DomEvent("change", isChecked: true));
        Scheduler.Flush();
        Assert.Equal(count, requests.Count);
    }
}
