using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dnet.NetWasm.Components.PickList;
using Dnet.NetWasm.Localization;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>
/// /PickList/selection-filter — not in the Blazor sample (ADR-0026): the PickList's selection filter, on a local list and on
/// a provider, with the filter bound to a signal the page shows.
/// </summary>
public sealed class PickListSelectionFilterPage : Component
{
    private sealed record Team(int Id, string Name, string City, string Initials);

    private static readonly List<Team> Teams =
    [
        new(1, "Alicante Thunder", "Alicante", "AT"),
        new(2, "Bilbao Titans", "Bilbao", "BT"),
        new(3, "Burgos Bears", "Burgos", "BB"),
        new(4, "Cádiz Sharks", "Cádiz", "CS"),
        new(5, "Denia Waves", "Denia", "DW"),
        new(6, "Ebro Wolves", "Zaragoza", "EW"),
        new(7, "Faro Eagles", "Huelva", "FE"),
    ];

    private static string SearchableText(Team team) => team.Name + " " + team.City;

    protected override Node Build()
    {
        var localizer = Inject<DnetLocalizer>();
        string T(string es, string en) => localizer.Culture.Language == "en" ? en : es;

        var localSelected = new Signal<ISet<int>>(new HashSet<int> { 1, 4 });
        var providerSelected = new Signal<ISet<int>>(new HashSet<int> { 2, 5, 6 });
        var localFilter = new Signal<PickListSelectionFilter>(PickListSelectionFilter.All);
        var userChanges = new Signal<int>(0);
        var requests = new Signal<string>("");

        // The control texts have no entry for the filter: the page gives the three labels in its own words.
        Prop<PickListStrings?> strings = new(() => new PickListStrings
        {
            SelectionFilterAllLabel = T("Mostrar: todos", "Show: all"),
            SelectionFilterSelectedLabel = T("Mostrar: seleccionados", "Show: selected"),
            SelectionFilterUnselectedLabel = T("Mostrar: no seleccionados", "Show: unselected"),
        });

        // A provider filters with the page's own selection: the request only says which side is wanted.
        async ValueTask<PickListItemsProviderResult<Team>> LoadTeamsAsync(PickListItemsProviderRequest request)
        {
            await Task.Delay(120, request.CancellationToken);
            var selected = providerSelected.Peek();
            IEnumerable<Team> matches = Teams;
            if (request.SelectionFilter == PickListSelectionFilter.Selected) matches = matches.Where(team => selected.Contains(team.Id));
            else if (request.SelectionFilter == PickListSelectionFilter.Unselected) matches = matches.Where(team => !selected.Contains(team.Id));
            if (!string.IsNullOrWhiteSpace(request.SearchText))
                matches = matches.Where(team => SearchableText(team).IndexOf(request.SearchText, StringComparison.OrdinalIgnoreCase) >= 0);
            var filtered = matches.ToList();
            requests.Value = FilterName(request.SelectionFilter) + " · " + (request.PageIndex + 1).ToString();
            return new PickListItemsProviderResult<Team>(
                filtered.Skip(request.PageIndex * request.PageSize).Take(request.PageSize).ToArray(),
                request.RequestTotalCount ? Teams.Count : null,
                request.RequestFilteredCount ? filtered.Count : null);
        }

        var template = new Slot<Team>(team => Span(Class("picklist-team"),
            Span(Class("picklist-avatar"), Attr("aria-hidden", "true"), team.Initials),
            Span(Class("picklist-copy"), Span(Class("picklist-name"), team.Name), Span(Class("picklist-city"), team.City))));

        return new DemoPage
        {
            Id = "demo-picklist-filter",
            Title = () => T("PickList: filtro por selección", "PickList: selection filter"),
            Category = () => T("Controles de selección", "Selection controls"),
            Description = () => T(
                "Un botón junto a «Seleccionar página» recorre tres vistas: todos los elementos, solo los seleccionados y solo los no seleccionados. El filtro es un estado de dos sentidos y, con un proveedor, viaja en cada petición.",
                "A button beside \"Select page\" cycles three views: every item, the selected ones and the ones that are not. The filter is two-way state and, with a provider, travels in each request."),
            ChildContent = new Slot(() => Div(Class("demo-grid"),
                new DemoCard
                {
                    Id = "picklist-filter-local",
                    Title = () => T("Lista local", "Local list"),
                    Eyebrow = () => T("Filtro enlazado", "Bound filter"),
                    Description = () => T("La página lee el filtro y también puede cambiarlo.", "The page reads the filter and can change it too."),
                    ChildContent = new Slot(() => Div(Class("demo-stack"),
                        new PickList<Team, int>
                        {
                            Items = new((IReadOnlyList<Team>?)Teams), ItemKey = team => team.Id, SearchTextSelector = SearchableText,
                            SelectedKeys = localSelected, SelectedKeysChanged = keys => localSelected.Value = keys, PageSize = 4, Height = "456px",
                            ItemTemplate = template, Strings = strings, ShowSelectionFilter = true,
                            SelectionFilter = localFilter, SelectionFilterChanged = _ => userChanges.Value++,
                        },
                        Div(Style("display: flex; align-items: center; gap: 12px;"),
                            new Components.Button.DnetButton
                            {
                                Size = Components.Button.DnetButtonSize.Small, ButtonType = "button", Attributes = [Id("picklist-filter-reset")],
                                OnClick = () => localFilter.Value = PickListSelectionFilter.All,
                                ChildContent = new Slot(() => Text(() => T("Mostrar todos", "Show all"))),
                            },
                            // The bound filter, and how many times the user changed it with the list's own button.
                            Span(Id("picklist-filter-state"), Text(() => FilterName(localFilter.Value) + " / " + userChanges.Value.ToString()))))),
                },
                new DemoCard
                {
                    Id = "picklist-filter-provider",
                    Title = () => T("Proveedor", "Provider"),
                    Eyebrow = () => T("Filtro en la petición", "Filter in the request"),
                    Description = () => T("El proveedor recibe el filtro y devuelve la página que le corresponde.", "The provider gets the filter and returns its page."),
                    ChildContent = new Slot(() => Div(Class("demo-stack"),
                        new PickList<Team, int>
                        {
                            ItemsProvider = LoadTeamsAsync, ItemKey = team => team.Id, SelectedKeys = providerSelected,
                            SelectedKeysChanged = keys => providerSelected.Value = keys, PageSize = 3, Height = "400px", ItemTemplate = template,
                            Strings = strings, ShowSelectionFilter = true,
                        },
                        // The last request: its filter and its page.
                        P(Id("picklist-filter-request"), Class("demo-status"), Text(() => requests.Value)))),
                })),
        }.Render();
    }

    private static string FilterName(PickListSelectionFilter filter) => filter switch
    {
        PickListSelectionFilter.All => "all",
        PickListSelectionFilter.Selected => "selected",
        PickListSelectionFilter.Unselected => "unselected",
        _ => throw new ArgumentOutOfRangeException(nameof(filter), filter, "Unknown selection filter."),
    };
}
