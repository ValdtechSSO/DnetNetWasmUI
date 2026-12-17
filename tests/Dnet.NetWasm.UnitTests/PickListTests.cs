using Dnet.NetWasm.Components.PickList;
using NetWasm.UI.Dom;

namespace Dnet.NetWasm.UnitTests;

/// <summary>The cases of Dnet.Blazor's PickListTests, on the port.</summary>
public class PickListTests
{
    public sealed record Team(int Id, string Name);

    private static readonly Team[] Teams =
    [
        new(1, "Alicante Thunder"), new(2, "Bilbao Titans"), new(3, "Burgos Bears"), new(4, "Cádiz Sharks"), new(5, "Denia Waves"),
    ];

    private static readonly Slot<Team> TeamTemplate = new(team => Span(team.Name));

    private static TestRenderer Render(PickList<Team, int> list, PickListStrings? registered = null)
    {
        var services = new Services().AddDnet("en-US");
        if (registered is not null) services.Add(registered);
        return TestRenderer.Render(list, services);
    }

    private static PickList<Team, int> Local(Signal<ISet<int>> selected, int pageSize = 10, IReadOnlyList<Team>? items = null,
        Action<ISet<int>>? changed = null, PickListStrings? strings = null) => new()
    {
        Items = new((IReadOnlyList<Team>?)(items ?? Teams)), ItemKey = team => team.Id, ItemTemplate = TeamTemplate,
        SearchTextSelector = team => team.Name, SelectedKeys = selected, PageSize = pageSize, Strings = strings,
        SelectedKeysChanged = changed ?? (keys => selected.Value = keys),
    };

    private static PickListItemsProvider<Team> Provider(List<PickListItemsProviderRequest> requests) => request =>
    {
        requests.Add(request);
        var filtered = string.IsNullOrWhiteSpace(request.SearchText)
            ? Teams
            : Teams.Where(team => team.Name.IndexOf(request.SearchText, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
        var page = filtered.Skip(request.PageIndex * request.PageSize).Take(request.PageSize).ToArray();
        return new ValueTask<PickListItemsProviderResult<Team>>(new PickListItemsProviderResult<Team>(
            page, request.RequestTotalCount ? Teams.Length : null, request.RequestFilteredCount ? filtered.Length : null));
    };

    private static PickList<Team, int> Remote(PickListItemsProvider<Team> provider, Signal<ISet<int>>? selected = null, Prop<int>? pageSize = null)
    {
        var keys = selected ?? new Signal<ISet<int>>(new HashSet<int>());
        return new PickList<Team, int>
        {
            ItemsProvider = provider, ItemKey = team => team.Id, ItemTemplate = TeamTemplate, SelectedKeys = keys,
            SelectedKeysChanged = value => keys.Value = value, PageSize = pageSize ?? 10,
        };
    }

    private static string Counter(TestRenderer r) => r.Find(".dnet-pick-list-counter").Text.Trim();

    private static string[] Shown(TestRenderer r) => r.FindAll(".dnet-pick-list-item-content").Select(e => e.Text.Trim()).ToArray();

    private static TestElement Button(TestRenderer r, string text) => r.FindAll(".dnet-pick-list-actions button").Single(b => b.Text.Trim() == text);

    [Fact]
    public void The_actions_carry_their_text_as_title_for_themes_that_draw_them_as_icons()
    {
        // ADR-0025: not in Dnet.Blazor's markup.
        using var r = Render(Local(new Signal<ISet<int>>(new HashSet<int> { 1 })));
        var actions = r.FindAll(".dnet-pick-list-actions button");
        Assert.Equal(2, actions.Count);
        Assert.All(actions, action => Assert.Equal(action.Text.Trim(), action.GetAttribute("title")));
        Assert.Equal("Clear", actions[1].GetAttribute("title"));
    }

    [Fact]
    public void Local_search_and_toggle_report_a_new_set_without_changing_the_given_one()
    {
        var given = new HashSet<int> { 1, 4 };
        ISet<int>? emitted = null;
        var selected = new Signal<ISet<int>>(given);
        using var r = Render(Local(selected, pageSize: 2, changed: keys => emitted = keys));

        Assert.Equal("Selected: 2 / 5", Counter(r));
        Assert.Equal(["Alicante Thunder", "Bilbao Titans"], Shown(r));
        Assert.Single(r.FindAll(".dnet-pick-list-footer nav.dnet-paginator"));
        Assert.All(r.FindAll("input[type=checkbox]"), input => Assert.Equal("switch", input.GetAttribute("role")));
        Assert.Equal("dnet-pick-list-item dnet-pick-list-item-selected", r.FindAll(".dnet-pick-list-item")[0].GetAttribute("class"));
        Assert.Contains("dnet-slide-toggle-full-width", r.Find(".dnet-slide-toggle").GetAttribute("class"));

        var search = r.Find("input[role=searchbox]");
        Assert.Equal("Search", search.GetAttribute("aria-label"));
        r.Input(search, "BURGOS");
        Scheduler.Flush();
        Assert.Equal(["Burgos Bears"], Shown(r));
        r.Dispatch(r.Find("input[type=checkbox]"), new DomEvent("change", isChecked: true));
        Scheduler.Flush();

        Assert.Equal([1, 3, 4], emitted!.OrderBy(v => v));
        Assert.Equal([1, 4], given.OrderBy(v => v));
        Assert.NotSame(given, emitted);
        // The parent did not store the change: the switch returns to its value.
        Assert.Equal(false, r.Find("input[type=checkbox]").GetProperty("checked"));
    }

    [Fact]
    public void Clearing_the_search_restores_items_and_keeps_the_selection() => SingleThread.Run(async () =>
    {
        var selected = new Signal<ISet<int>>(new HashSet<int> { 1, 4 });
        using var r = Render(Local(selected));
        r.Input(r.Find("input[role=searchbox]"), "burgos");
        Scheduler.Flush();
        Assert.Single(r.FindAll(".dnet-pick-list-item"));

        // The field shows its clear button once the input announces the text, after its typing pause.
        for (var i = 0; i < 100 && r.FindAll(".dnet-component-clear-button").Count == 0; i++)
        {
            await Task.Delay(10);
            Scheduler.Flush();
        }

        r.Click(r.Find(".dnet-form-field-plain-control-container .dnet-component-icon-wrapper"));
        Scheduler.Flush();
        Assert.Equal("", r.Find("input[role=searchbox]").Value);
        Assert.Equal(5, r.FindAll(".dnet-pick-list-item").Count);
        Assert.Equal([1, 4], selected.Value.OrderBy(v => v));
        Assert.Equal("Selected: 2 / 5", Counter(r));
    });

    [Fact]
    public void Search_supports_initial_internal_and_controlled_values()
    {
        var selected = new Signal<ISet<int>>(new HashSet<int>());
        var initial = Local(selected);
        initial.SearchText = "denia";
        using (var r = Render(initial))
        {
            Assert.Equal("denia", r.Find("input[role=searchbox]").Value);
            Assert.Equal(["Denia Waves"], Shown(r));
        }

        // Controlled and accepted: the parent stores the text; a parent change reaches the field.
        var search = new Signal<string?>("");
        var accepted = Local(selected);
        accepted.SearchText = search;
        accepted.SearchTextChanged = text => search.Value = text;
        using (var r = Render(accepted))
        {
            r.Input(r.Find("input[role=searchbox]"), "bil");
            Scheduler.Flush();
            Assert.Equal("bil", search.Value);
            Assert.Equal(["Bilbao Titans"], Shown(r));
            search.Value = "cádiz";
            Scheduler.Flush();
            Assert.Equal("cádiz", r.Find("input[role=searchbox]").Value);
            Assert.Equal(["Cádiz Sharks"], Shown(r));
        }

        // Controlled and rejected: the field returns to the parent's text and the list stays as it was.
        var reported = new List<string?>();
        var rejected = Local(selected);
        rejected.SearchText = "";
        rejected.SearchTextChanged = reported.Add;
        using (var r = Render(rejected))
        {
            r.Input(r.Find("input[role=searchbox]"), "zzz");
            Scheduler.Flush();
            Assert.Equal(["zzz"], reported);
            Assert.Equal("", r.Find("input[role=searchbox]").Value);
            Assert.Equal(5, Shown(r).Length);
        }
    }

    [Fact]
    public void Toggle_off_reports_a_set_without_the_key()
    {
        ISet<int>? emitted = null;
        var selected = new Signal<ISet<int>>(new HashSet<int> { 1, 4 });
        using var r = Render(Local(selected, changed: keys => emitted = keys));
        r.Dispatch(r.Find("input[type=checkbox]"), new DomEvent("change", isChecked: false));
        Scheduler.Flush();
        Assert.Equal([4], emitted!);
    }

    [Fact]
    public void Select_page_is_page_scoped_and_idempotent_and_clear_removes_unloaded_keys()
    {
        var selected = new Signal<ISet<int>>(new HashSet<int> { 99 });
        using var r = Render(Local(selected, pageSize: 2));
        r.Click(Button(r, "Select page"));
        Scheduler.Flush();
        Assert.Equal([1, 2, 99], selected.Value.OrderBy(v => v));
        Assert.Equal(true, r.FindAll("input[type=checkbox]")[1].GetProperty("checked"));
        r.Click(Button(r, "Select page"));
        Scheduler.Flush();
        Assert.Equal([1, 2, 99], selected.Value.OrderBy(v => v));
        r.Click(Button(r, "Clear"));
        Scheduler.Flush();
        Assert.Empty(selected.Value);
        Assert.True(Button(r, "Clear").HasAttribute("disabled"));
    }

    [Fact]
    public void Disabled_items_cannot_change_and_stay_selected_when_clearing()
    {
        var selected = new Signal<ISet<int>>(new HashSet<int> { 1, 2 });
        var list = Local(selected);
        list.IsItemDisabled = team => team.Id == 1;
        using var r = Render(list);
        Assert.True(r.FindAll("input[type=checkbox]")[0].HasAttribute("disabled"));
        r.Click(Button(r, "Clear"));
        Scheduler.Flush();
        Assert.Equal([1], selected.Value);
    }

    [Fact]
    public void Selection_survives_page_and_search_changes()
    {
        var selected = new Signal<ISet<int>>(new HashSet<int>());
        using var r = Render(Local(selected, pageSize: 2));
        r.Dispatch(r.Find("input[type=checkbox]"), new DomEvent("change", isChecked: true));
        Scheduler.Flush();
        r.Click(r.Find(".dnet-paginator-navigation-next"));
        Scheduler.Flush();
        Assert.Equal(["Burgos Bears", "Cádiz Sharks"], Shown(r));
        Assert.Equal("Page 2", r.Find(".dnet-paginator-page-input").GetAttribute("aria-label"));
        r.Dispatch(r.Find("input[type=checkbox]"), new DomEvent("change", isChecked: true));
        Scheduler.Flush();
        r.Input(r.Find("input[role=searchbox]"), "denia");
        Scheduler.Flush();
        Assert.Equal([1, 3], selected.Value.OrderBy(v => v));
        Assert.Equal("Selected: 2 / 5", Counter(r));
        Assert.Equal(["Denia Waves"], Shown(r));
    }

    [Fact]
    public void Provider_requests_counts_only_until_they_are_invalidated() => SingleThread.Run(async () =>
    {
        var requests = new List<PickListItemsProviderRequest>();
        PickList<Team, int> list;
        using var r = Render(list = Remote(Provider(requests), pageSize: 2));
        Assert.Single(requests);
        Assert.True(requests[0].RequestTotalCount);
        Assert.True(requests[0].RequestFilteredCount);
        Assert.Equal(["Alicante Thunder", "Bilbao Titans"], Shown(r));

        r.Click(r.Find(".dnet-paginator-navigation-next"));
        Scheduler.Flush();
        Assert.Equal(2, list.MountedRowCount);
        Assert.Equal(2, requests.Count);
        Assert.False(requests[1].RequestTotalCount);
        Assert.False(requests[1].RequestFilteredCount);
        Assert.Equal(1, requests[1].PageIndex);

        r.Input(r.Find("input[role=searchbox]"), "burgos");
        Scheduler.Flush();
        Assert.Equal(3, requests.Count);
        Assert.False(requests[2].RequestTotalCount);
        Assert.True(requests[2].RequestFilteredCount);
        Assert.Equal(0, requests[2].PageIndex);
        Assert.Equal("burgos", requests[2].SearchText);

        await list.RefreshAsync();
        Assert.False(requests[3].RequestTotalCount);
        Assert.True(requests[3].RequestFilteredCount);
        await list.RefreshAsync(invalidateTotalCount: true);
        Assert.True(requests[4].RequestTotalCount);
        Assert.True(requests[4].RequestFilteredCount);
    });

    [Fact]
    public void A_new_page_size_clamps_the_page_and_reloads_without_counts()
    {
        var requests = new List<PickListItemsProviderRequest>();
        var size = new Signal<int>(2);
        using var r = Render(Remote(Provider(requests), pageSize: size));
        r.Click(r.Find(".dnet-paginator-navigation-last"));
        Scheduler.Flush();
        Assert.Equal(2, requests[^1].PageIndex);

        size.Value = 3;
        Scheduler.Flush();
        Assert.Equal(1, requests[^1].PageIndex);
        Assert.Equal(3, requests[^1].PageSize);
        Assert.False(requests[^1].RequestTotalCount);
        Assert.False(requests[^1].RequestFilteredCount);
        Assert.Contains("Cádiz Sharks", Shown(r));
    }

    [Fact]
    public void A_stale_provider_response_is_cancelled_and_cannot_replace_new_results() => SingleThread.Run(async () =>
    {
        var slow = new TaskCompletionSource<PickListItemsProviderResult<Team>>();
        CancellationToken slowToken = default;
        PickListItemsProvider<Team> provider = request => request.SearchText switch
        {
            "slow" => Slow(request),
            "fast" => new(new PickListItemsProviderResult<Team>([new Team(5, "Fast result")], null, 1)),
            _ => new(new PickListItemsProviderResult<Team>(Teams.Take(2).ToArray(), 5, 5)),
        };

        async ValueTask<PickListItemsProviderResult<Team>> Slow(PickListItemsProviderRequest request)
        {
            slowToken = request.CancellationToken;
            return await slow.Task;
        }

        var selected = new Signal<ISet<int>>(new HashSet<int> { 99 });
        using var r = Render(Remote(provider, selected));
        var search = r.Find("input[role=searchbox]");
        r.Input(search, "slow");
        Scheduler.Flush();
        Assert.Equal("Selected: 1 / 5", Counter(r));
        Assert.Equal("true", r.Find("section.dnet-pick-list").GetAttribute("aria-busy"));
        Assert.True(Button(r, "Select page").HasAttribute("disabled"));
        Assert.True(r.Find("input[type=checkbox]").HasAttribute("disabled"));
        r.Click(Button(r, "Clear"));
        Scheduler.Flush();
        Assert.Empty(selected.Value);

        r.Input(search, "fast");
        Scheduler.Flush();
        slow.SetResult(new PickListItemsProviderResult<Team>([new Team(1, "Stale result")], null, 1));
        await Task.Delay(20);
        Scheduler.Flush();

        Assert.True(slowToken.IsCancellationRequested);
        Assert.Equal(["Fast result"], Shown(r));
        Assert.False(r.Find("section.dnet-pick-list").HasAttribute("aria-busy"));
    });

    [Fact]
    public void Refreshing_local_data_rechecks_a_changed_collection_and_clamps_the_page() => SingleThread.Run(async () =>
    {
        var mutable = Teams.ToList();
        var selected = new Signal<ISet<int>>(new HashSet<int>());
        PickList<Team, int> list;
        using var r = Render(list = Local(selected, pageSize: 2, items: mutable));
        r.Click(r.Find(".dnet-paginator-navigation-last"));
        Scheduler.Flush();
        Assert.Equal(["Denia Waves"], Shown(r));
        mutable.RemoveRange(2, 3);

        await list.RefreshAsync();
        Scheduler.Flush();
        Assert.Equal("Selected: 0 / 2", Counter(r));
        Assert.Equal(["Alicante Thunder", "Bilbao Titans"], Shown(r));
    });

    [Fact]
    public void Duplicate_keys_in_a_page_keep_the_last_item()
    {
        var selected = new Signal<ISet<int>>(new HashSet<int>());
        using var r = Render(Local(selected, pageSize: 3, items: [new Team(1, "First value"), new Team(1, "Last value"), new Team(2, "Other value")]));
        Assert.Equal(2, r.FindAll("input[type=checkbox]").Count);
        Assert.Equal(["Last value", "Other value"], Shown(r));
        Assert.Equal("Selected: 0 / 3", Counter(r));
    }

    [Fact]
    public void Empty_and_no_results_are_distinct_and_keep_the_global_count()
    {
        var selected = new Signal<ISet<int>>(new HashSet<int> { 99 });
        using (var r = Render(Local(selected, items: Array.Empty<Team>())))
        {
            Assert.Equal("No items", r.Find(".dnet-pick-list-status").Text);
            Assert.Equal("Selected: 1 / 0", Counter(r));
        }

        using (var r = Render(Local(selected)))
        {
            r.Input(r.Find("input[role=searchbox]"), "not-found");
            Scheduler.Flush();
            Assert.Equal("No results", r.Find(".dnet-pick-list-status").Text);
            Assert.Equal("Selected: 1 / 5", Counter(r));
            Assert.True(r.Find(".dnet-paginator-page-input").HasAttribute("disabled"));
        }
    }

    [Fact]
    public void Strings_come_from_the_services_or_the_instance_and_default_to_the_library_language()
    {
        var selected = new Signal<ISet<int>>(new HashSet<int>());
        using (var r = Render(Local(selected), new PickListStrings { SearchPlaceholder = "Buscar global", SelectedLabel = "Elegidos global" }))
        {
            Assert.Equal("Buscar global", r.Find("input[role=searchbox]").GetAttribute("aria-label"));
            Assert.Equal("Elegidos global: 0 / 5", Counter(r));
        }

        var local = new PickListStrings { SearchPlaceholder = "Buscar local", PaginationLabel = "Paginación", NextPageLabel = "Siguiente" };
        using (var r = Render(Local(selected, strings: local)))
        {
            Assert.Equal("Buscar local", r.Find("input[role=searchbox]").GetAttribute("aria-label"));
            Assert.Equal("Paginación", r.Find("nav.dnet-paginator").GetAttribute("aria-label"));
            Assert.Equal("Siguiente", r.Find(".dnet-paginator-navigation-next").GetAttribute("aria-label"));
        }

        using (var r = TestRenderer.Render(Local(selected), new Services().AddDnet()))
        {
            Assert.Equal("Seleccionados: 0 / 5", Counter(r));
            Assert.Equal("Buscar", r.Find(".dnet-form-field-plain-label").Text);
        }
    }

    [Fact]
    public void Invalid_configurations_fail_fast_with_actionable_errors()
    {
        var noBinding = Assert.Throws<InvalidOperationException>(() => Render(new PickList<Team, int>
        {
            Items = new((IReadOnlyList<Team>?)Teams), ItemKey = team => team.Id, ItemTemplate = TeamTemplate, SearchTextSelector = team => team.Name,
        }));
        Assert.Contains("SelectedKeysChanged", noBinding.Message);

        var both = Local(new Signal<ISet<int>>(new HashSet<int>()));
        both.ItemsProvider = Provider([]);
        Assert.Contains("either Items or ItemsProvider", Assert.Throws<InvalidOperationException>(() => Render(both)).Message);
        Assert.Equal("PageSize", Assert.Throws<ArgumentOutOfRangeException>(() => Render(Local(new Signal<ISet<int>>(new HashSet<int>()), pageSize: 0))).ParamName);

        PickListItemsProvider<Team> missing = request => new(new PickListItemsProviderResult<Team>([], null, request.RequestFilteredCount ? 0 : null));
        Assert.Contains("must return TotalCount", Assert.Throws<InvalidOperationException>(() => Render(Remote(missing))).Message);
        PickListItemsProvider<Team> negative = _ => new(new PickListItemsProviderResult<Team>([], -1, 0));
        Assert.Contains("negative TotalCount", Assert.Throws<InvalidOperationException>(() => Render(Remote(negative))).Message);
    }
}
