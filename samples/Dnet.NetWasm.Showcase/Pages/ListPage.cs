using System;
using System.Collections.Generic;
using System.Linq;
using Dnet.NetWasm.Components.Button;
using Dnet.NetWasm.Components.Checkbox;
using Dnet.NetWasm.Components.List;
using Dnet.NetWasm.Infrastructure.Services;
using Dnet.NetWasm.Showcase.Localization;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>/List — port of samples/Dnet.Shared/Pages/List.razor: a contact directory with configurable options.</summary>
public sealed class ListPage : Component
{
    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var items = new Signal<List<SampleContact>>(new List<SampleContact>());
        var selected = new Signal<List<SampleContact>>(new List<SampleContact>());
        var loading = new Signal<bool>(true);
        var loadFailed = new Signal<bool>(false);
        var searching = new Signal<bool>(true);
        var checkboxes = new Signal<bool>(true);
        var sorting = new Signal<bool>(true);
        var header = new Signal<bool>(true);
        var pagination = new Signal<bool>(true);
        var footer = new Signal<bool>(true);
        var revision = new Signal<int>(0);
        var alive = true;
        OnCleanup(() => alive = false);
        LoadAsync();

        async void LoadAsync()
        {
            try
            {
                var people = await SampleData.GetPeopleAsync();
                if (!alive) return;
                Scheduler.Batch(() =>
                {
                    items.Value = people.OrderBy(person => person.Name, DnetTextComparer.Instance).ToList();
                    loading.Value = false;
                });
            }
            catch (Exception)
            {
                if (alive) Scheduler.Batch(() => { loadFailed.Value = true; loading.Value = false; });
            }
        }

        ListOptions<SampleContact> CreateOptions() => new()
        {
            DisplayValueConverter = person => person.Name,
            SupportTextValueConverter = person => s.Text(person.Address),
            SortedData = person => person.Name,
            SearchValueConverter = person => person.Name,
            DisableItem = person => person.IsActive,
            HeaderText = s.Text("Contacts"),
            ItemSize = 56,
            MultiSelect = true,
            DebounceTime = 250,
            EnableServerSide = false,
            EnableSearching = searching.Peek(),
            EnableSorting = sorting.Peek(),
            PageSize = pagination.Peek() ? 5 : Math.Max(items.Peek().Count, 1),
            EnablePagingination = pagination.Peek(),
            CheckboxSelectionColumn = checkboxes.Peek(),
            ShowHeader = header.Peek(),
            ShowFooter = footer.Peek(),
        };

        void ResetDirectory() => Scheduler.Batch(() =>
        {
            selected.Value = new List<SampleContact>();
            revision.Value++;
        });

        void SortingOptionChanged() => Scheduler.Batch(() =>
        {
            if (sorting.Peek()) header.Value = true;
            ResetDirectory();
        });

        void HeaderOptionChanged() => Scheduler.Batch(() =>
        {
            if (!header.Peek()) sorting.Value = false;
            ResetDirectory();
        });

        void PaginationOptionChanged() => Scheduler.Batch(() =>
        {
            if (pagination.Peek()) footer.Value = true;
            ResetDirectory();
        });

        void FooterOptionChanged() => Scheduler.Batch(() =>
        {
            if (!footer.Peek()) pagination.Value = false;
            ResetDirectory();
        });

        static string Initials(string name) =>
            string.Concat(name.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Take(2).Select(part => part[0])).ToUpperInvariant();

        // A new revision (an option change or the reset button) starts a new directory, as the sample's @key does.
        Node Directory(int key) => Div(Id("list-directory"), Class("list-stage"),
            new DnetList<SampleContact>
            {
                Items = items.Peek(), ListOptions = CreateOptions(),
                Label = s["List.SearchContacts"], PlaceHolder = s["List.TypeAName"],
                OnSelectionChange = people => selected.Value = people,
                ItemPrefixContent = new Slot<SampleContact>(person => Span(Class("list-avatar"), Attr("aria-hidden", "true"), Initials(person.Name))),
                ListItemContent = new Slot<SampleContact>(person => Div(Class("list-contact"), On("click", _ => { }, global::NetWasm.UI.Dom.ListenerFlags.StopPropagation),
                    Span(Class(person.IsActive ? "dnet-list-item-headline disabled" : "dnet-list-item-headline"), person.Name),
                    Span(Class(person.IsActive ? "dnet-list-item-supporting-text disabled" : "dnet-list-item-supporting-text"), Text(() => s.Text(person.Address))))),
            });

        Node Option(string id, Signal<bool> value, string labelKey, Action changed) =>
            Div(Class("demo-option-row"), new DnetInputCheckbox
            {
                Value = value, ValueChanged = _ => changed(), Attributes = [Id(id)], ChildContent = s.TS(labelKey),
            });

        return new DemoPage
        {
            Id = "demo-list",
            Title = () => s["List.List"],
            Category = () => s["Tree.DataDisplay"],
            Description = () => s["List.BrowseAContactDirectoryNarrowTheResultsAnd"],
            Badge = () => s["List.SearchSelectPage"],
            ChildContent = new Slot(() => Div(Class("demo-grid"),
                new DemoCard
                {
                    Id = "list-directory-card",
                    Title = () => s["List.ContactDirectory"],
                    Eyebrow = () => s["List.InteractiveList"],
                    Description = () => s["List.SearchByNameSelectAvailableContactsAndUse"],
                    ChildContent = new Slot(() => Each(() => new[] { loading.Value ? -1 : loadFailed.Value ? -2 : revision.Value }, key => key, key => key switch
                    {
                        -1 => Div(Class("list-loading"), Attr("role", "status"), s.T("List.LoadingContacts")),
                        -2 => Div(Class("list-loading"), Attr("role", "status"), s.T("List.TheContactDirectoryCouldNotBeLoaded")),
                        _ => Directory(key),
                    })),
                    Footer = new Slot(() => Span(Id("list-directory-value"), Attr("role", "status"),
                        Text(() => s.Format("Common.0ContactsAvailable1Selected", items.Value.Count, selected.Value.Count)))),
                },
                Div(Class("demo-stack"),
                    new DemoCard
                    {
                        Id = "list-options",
                        Title = () => s["List.MakeItYourOwn"],
                        Description = () => s["List.ChangeTheDirectoryControlsChangingAnOptionStarts"],
                        ChildContent = new Slot(() => Spread(
                            Div(Class("list-option-grid"),
                                Option("list-option-search", searching, "List.Search", ResetDirectory),
                                Option("list-option-checkboxes", checkboxes, "List.SelectionCheckboxes", ResetDirectory),
                                Option("list-option-sorting", sorting, "List.Sorting", SortingOptionChanged),
                                Option("list-option-header", header, "List.Header", HeaderOptionChanged),
                                Option("list-option-pagination", pagination, "List.Pagination", PaginationOptionChanged),
                                Option("list-option-footer", footer, "List.Footer", FooterOptionChanged)),
                            P(Class("demo-info"), s.T("List.SelectTheContactsHeaderToChangeTheSort")))),
                    },
                    new DemoCard
                    {
                        Id = "list-selection",
                        Title = () => s["List.YourSelection"],
                        Description = () => s["List.SelectedContactsAppearHereAsYouWorkThrough"],
                        ChildContent = new Slot(() => Spread(
                            When(() => selected.Value.Count == 0,
                                () => Div(Class("list-empty"), Strong(s.T("List.NoContactsSelected")), P(Class("demo-muted"), s.T("List.ChooseAContactInTheDirectoryToBuild"))),
                                () => Div(Style("display: contents"),
                                    Ul(Id("list-selected-names"), Class("demo-bullets"),
                                        Each(() => selected.Value.Take(6).ToList(), person => (object)person, person => Li(person.Name))),
                                    When(() => selected.Value.Count > 6,
                                        () => P(Class("demo-info"), Text(() => s.Format("Common.And0MoreContacts", selected.Value.Count - 6)))))),
                            Div(Class("demo-actions list-selection-actions"),
                                new DnetButton
                                {
                                    Variant = DnetButtonVariant.Outlined, OnClick = ResetDirectory,
                                    Attributes = [Id("list-reset"), Disabled(() => loading.Value || loadFailed.Value)],
                                    ChildContent = s.TS("List.ResetDirectory"),
                                }))),
                        Footer = new Slot(() => Span(Id("list-selected-count"), Attr("role", "status"),
                            Text(() => s.Format("Common.0Selected", selected.Value.Count)))),
                    }))),
        }.Render();
    }
}
