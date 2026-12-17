using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dnet.NetWasm.Components.PickList;
using Dnet.NetWasm.Showcase.Localization;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>/PickList — port of samples/Dnet.Shared/Pages/PickList.razor: local, paged and localized team selections.</summary>
public sealed class PickListPage : Component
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

    private static string SelectionCount(int count) => count == 1 ? "1 team selected" : count.ToString() + " teams selected";

    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var localSelected = new Signal<ISet<int>>(new HashSet<int> { 1, 4 });
        var providerSelected = new Signal<ISet<int>>(new HashSet<int> { 2, 99 });
        var localizedSelected = new Signal<ISet<int>>(new HashSet<int> { 1 });

        PickListStrings SpanishStrings() => new()
        {
            SearchPlaceholder = s.Text("Buscar equipos"),
            SelectedLabel = s.Text("Seleccionados"),
            SelectVisibleLabel = s.Text("Seleccionar página"),
            ClearLabel = s.Text("Limpiar"),
            EmptyLabel = s.Text("No hay equipos"),
            NoResultsLabel = s.Text("No se encontraron equipos"),
            PaginationLabel = s.Text("Paginación de equipos"),
            PageText = s.Text("Página"),
            OfText = s.Text("de"),
            FirstPageLabel = s.Text("Primera página"),
            PreviousPageLabel = s.Text("Página anterior"),
            PageLabelFormat = s.Text("Página {0}"),
            NextPageLabel = s.Text("Página siguiente"),
            LastPageLabel = s.Text("Última página"),
            LoadingLabel = s.Text("Cargando…"),
        };

        string SelectionSummary(ISet<int> keys)
        {
            if (keys.Count == 0) return "No teams selected";
            var names = Teams.Where(team => keys.Contains(team.Id)).Select(team => team.Name);
            return string.Join(", ", keys.Contains(99) ? names.Concat(new[] { s.Text("Archived team") }) : names);
        }

        async ValueTask<PickListItemsProviderResult<Team>> LoadTeamsAsync(PickListItemsProviderRequest request)
        {
            await Task.Delay(180, request.CancellationToken);
            var filtered = string.IsNullOrWhiteSpace(request.SearchText)
                ? Teams
                : Teams.Where(team => SearchableText(team).IndexOf(request.SearchText, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            return new PickListItemsProviderResult<Team>(
                filtered.Skip(request.PageIndex * request.PageSize).Take(request.PageSize).ToArray(),
                request.RequestTotalCount ? Teams.Count : null,
                request.RequestFilteredCount ? filtered.Count : null);
        }

        Slot<Team> TeamTemplate(bool showFixed) => new(team => Span(Class("picklist-team"),
            Span(Class("picklist-avatar"), Attr("aria-hidden", "true"), team.Initials),
            Span(Class("picklist-copy"), Span(Class("picklist-name"), team.Name), Span(Class("picklist-city"), Text(() => s.Display(team.City)))),
            showFixed && team.Id == 1 ? Span(Class("picklist-locked"), s.T("PickList.Fixed")) : Spread()));

        Node Context(string tagKey, string noteKey) =>
            Div(Class("picklist-context"), Span(Class("picklist-tag"), s.T(tagKey)), Span(Class("demo-muted"), s.T(noteKey)));

        Slot Summary(string id, Signal<ISet<int>> keys, Func<string> count) => new(() => Div(Id(id), Class("picklist-summary"), Attr("role", "status"),
            Span(Class("demo-info"), Text(count)), " ",
            Span(Class("demo-value"), Text(() => s.Message(SelectionSummary(keys.Value))))));

        return new DemoPage
        {
            Id = "demo-picklist",
            Title = () => s["PickList.PickList"],
            Category = () => s["SlideToggle.SelectionControls"],
            Description = () => s["PickList.TurnALongListIntoAFocusedSelection"],
            Badge = () => s["PickList.SearchSelectKeep"],
            ChildContent = new Slot(() => Div(Class("demo-grid"),
                new DemoCard
                {
                    Id = "picklist-local",
                    Title = () => s["PickList.ChooseParticipatingTeams"],
                    Eyebrow = () => s["PickList.LocalCollection"],
                    Description = () => s["PickList.BuildTheLineupForYourNextCompetitionSearch"],
                    ChildContent = new Slot(() => Div(Class("demo-stack"),
                        Context("PickList.Season2026", "PickList.7TeamsAvailable"),
                        new PickList<Team, int>
                        {
                            Items = new((IReadOnlyList<Team>?)Teams), ItemKey = team => team.Id, SearchTextSelector = SearchableText,
                            SelectedKeys = localSelected, SelectedKeysChanged = keys => localSelected.Value = keys, PageSize = 4, Height = "456px",
                            ItemTemplate = TeamTemplate(false),
                        },
                        P(Class("demo-status"), s.T("PickList.YourSelectionStaysWithYouWhenYouSearch")))),
                    Footer = Summary("picklist-local-value", localSelected, () => s.Message(SelectionCount(localSelected.Value.Count))),
                },
                new DemoCard
                {
                    Id = "picklist-provider",
                    Title = () => s["PickList.ExploreTheTeamDirectory"],
                    Eyebrow = () => s["PickList.PagedCollection"],
                    Description = () => s["PickList.BrowseTheDirectoryThreeTeamsAtATime"],
                    ChildContent = new Slot(() => Div(Class("demo-stack"),
                        Context("PickList.LeagueDirectory", "PickList.3TeamsPerPage"),
                        new PickList<Team, int>
                        {
                            ItemsProvider = LoadTeamsAsync, ItemKey = team => team.Id, SelectedKeys = providerSelected,
                            SelectedKeysChanged = keys => providerSelected.Value = keys, PageSize = 3, Height = "400px", ItemTemplate = TeamTemplate(false),
                        },
                        P(Id("picklist-provider-note"), Class("demo-status"), Text(() => s.Display(providerSelected.Value.Contains(99)
                            ? "An archived team is still on your shortlist. Clear the selection to remove it."
                            : "Selections remain available even when their teams are outside the current results."))))),
                    Footer = Summary("picklist-provider-value", providerSelected, () => s.Message(SelectionCount(providerSelected.Value.Count))),
                },
                Div(Class("demo-span-all"),
                    new DemoCard
                    {
                        Id = "picklist-localized",
                        Title = () => s["PickList.ASelectionForYourLeague"],
                        Eyebrow = () => s["PickList.LocalizedExperience"],
                        Description = () => s["PickList.EverySearchActionAndPageControlCanSpeak"],
                        ChildContent = new Slot(() => Div(Class("picklist-localized-layout"),
                            Div(Class("demo-stack"),
                                new PickList<Team, int>
                                {
                                    Items = new((IReadOnlyList<Team>?)Teams), ItemKey = team => team.Id, SearchTextSelector = SearchableText,
                                    IsItemDisabled = team => team.Id == 1, SelectedKeys = localizedSelected,
                                    SelectedKeysChanged = keys => localizedSelected.Value = keys, Strings = new(() => SpanishStrings()), PageSize = 4, Height = "456px",
                                    ItemTemplate = TeamTemplate(true),
                                }),
                            El("aside", Class("picklist-guide"), Attr("aria-labelledby", "picklist-guide-title"),
                                Span(Class("picklist-tag"), s.T("PickList.ReadyForYourTeam")),
                                H3(Id("picklist-guide-title"), s.T("PickList.YourLeagueYourTeams")),
                                P(Class("demo-muted"), s.T("PickList.SearchByNameOrCityAndBringTogether")),
                                Ul(Class("demo-bullets"),
                                    Li(s.T("PickList.SelectPageAddsTheVisibleTeams")),
                                    Li(s.T("PickList.YourSelectedTeamsStaySelectedAsYouSearch")),
                                    Li(s.T("PickList.AlicanteThunderIsFixedAndStaysSelectedWhen"))),
                                P(Class("demo-info"), s.T("PickList.WhenNothingMatchesTheListShowsAHelpful"))))),
                        Footer = Summary("picklist-localized-value", localizedSelected, () => s.Format("Common.0TeamsSelected1Fixed", localizedSelected.Value.Count)),
                    }))),
        }.Render();
    }
}

/// <summary>/PickList/controlled-rejection — port of PickListControlledInputProbe.razor: rejected, accepted and internal state.</summary>
public sealed class PickListControlledInputProbePage : Component
{
    private sealed record ProbeItem(int Id, string Name);

    private static readonly IReadOnlyList<ProbeItem> Items = [new(1, "Rejected toggle")];

    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        ISet<int> rejectedKeys = new HashSet<int>();
        const string rejectedSearch = "";
        var acceptedKeys = new Signal<ISet<int>>(new HashSet<int>());
        var acceptedSearch = new Signal<string?>(string.Empty);
        var uncontrolledKeys = new Signal<ISet<int>>(new HashSet<int>());
        var template = new Slot<ProbeItem>(item => Text(() => s.Display(item.Name)));

        PickList<ProbeItem, int> List() => new()
        {
            Items = new(Items), ItemKey = item => item.Id, SearchTextSelector = item => item.Name, ItemTemplate = template,
        };

        var rejected = List();
        rejected.SelectedKeys = new(rejectedKeys);
        rejected.SelectedKeysChanged = _ => { };
        rejected.SearchText = rejectedSearch;
        rejected.SearchTextChanged = _ => { };

        var accepted = List();
        accepted.SelectedKeys = acceptedKeys;
        accepted.SelectedKeysChanged = keys => acceptedKeys.Value = keys;
        accepted.SearchText = acceptedSearch;
        accepted.SearchTextChanged = text => acceptedSearch.Value = text;

        var uncontrolled = List();
        uncontrolled.SelectedKeys = uncontrolledKeys;
        uncontrolled.SelectedKeysChanged = keys => uncontrolledKeys.Value = keys;

        return Div(Style("display: contents"),
            Div(Id("rejected-controlled-inputs"), rejected),
            El("output", Id("controlled-probe-state"), Text(() => s.Format("Common.Selected0Search1", rejectedKeys.Count, rejectedSearch))),
            Div(Id("accepted-controlled-search"), accepted),
            Div(Id("uncontrolled-search"), uncontrolled));
    }
}
