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

/// <summary>/DoubleList — port of samples/Dnet.Shared/Pages/DoubleList.razor: two connected lists to build a project team.</summary>
public sealed class DoubleListPage : Component
{
    private sealed record Contact(int Id, string Name, string Role, bool IsLocked = false);

    private static readonly Contact[] Contacts =
    [
        new(1, "Alex Rivera", "Product designer"),
        new(2, "Sam Chen", "Frontend engineer"),
        new(3, "Casey Brooks", "UX researcher"),
        new(4, "Morgan Patel", "QA engineer"),
        new(5, "Jamie Torres", "Product manager"),
        new(6, "Taylor Morgan", "Project lead", true),
        new(7, "Riley Parker", "Backend engineer"),
        new(8, "Jordan Lee", "Data analyst"),
        new(9, "Avery Scott", "Content designer"),
        new(10, "Cameron Reed", "DevOps engineer"),
    ];

    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var available = new Signal<List<Contact>>(Contacts.Take(5).ToList());
        var assigned = new Signal<List<Contact>>(Contacts.Skip(5).ToList());
        var availableSelection = new Signal<List<Contact>>(new List<Contact>());
        var assignedSelection = new Signal<List<Contact>>(new List<Contact>());
        var searching = new Signal<bool>(true);
        var checkboxes = new Signal<bool>(true);
        var sorting = new Signal<bool>(true);
        var header = new Signal<bool>(true);
        var pagination = new Signal<bool>(true);
        var footer = new Signal<bool>(true);
        var showAssigned = new Signal<bool>(false);
        var revision = new Signal<int>(1);
        var lastAction = new Signal<string>("Choose people to assign, or move someone back to the available list.");

        ListOptions<Contact> CreateOptions(bool isAssigned) => new()
        {
            DisplayValueConverter = contact => contact.Name,
            SupportTextValueConverter = contact => s.Text(contact.Role),
            SortedData = contact => contact.Name,
            SearchValueConverter = contact => contact.Name,
            DisableItem = contact => contact.IsLocked,
            HeaderText = s.Text("Name"),
            MultiSelect = true,
            EnableServerSide = false,
            EnableSearching = searching.Peek(),
            EnableSorting = sorting.Peek(),
            PageSize = pagination.Peek() ? 4 : Contacts.Length,
            EnablePagingination = pagination.Peek(),
            CheckboxSelectionColumn = checkboxes.Peek(),
            ShowHeader = header.Peek(),
            ShowFooter = footer.Peek(),
            ContainerName = isAssigned ? "project-assigned" : "project-available",
            ConnectedTo = isAssigned ? "project-available" : "project-assigned",
        };

        // Recreate both lists so searches, paging, fading rows and selection reset together.
        void RefreshLists()
        {
            availableSelection.Value = new List<Contact>();
            assignedSelection.Value = new List<Contact>();
            revision.Value++;
        }

        void MovePeople(IEnumerable<Contact> people, bool assign) => Scheduler.Batch(() =>
        {
            var source = assign ? available.Peek() : assigned.Peek();
            var requested = new HashSet<int>(people.Select(person => person.Id));
            var moved = source.Where(person => requested.Contains(person.Id) && !person.IsLocked).GroupBy(person => person.Id).Select(g => g.First()).ToList();
            if (moved.Count == 0) return;
            var movedIds = new HashSet<int>(moved.Select(person => person.Id));
            if (assign)
            {
                available.Value = available.Peek().Where(person => !movedIds.Contains(person.Id)).ToList();
                assigned.Value = assigned.Peek().Concat(moved).GroupBy(person => person.Id).Select(g => g.First()).ToList();
            }
            else
            {
                assigned.Value = assigned.Peek().Where(person => !movedIds.Contains(person.Id)).ToList();
                available.Value = available.Peek().Concat(moved).GroupBy(person => person.Id).Select(g => g.First()).ToList();
            }

            showAssigned.Value = assign;
            lastAction.Value = moved.Count + " " + (moved.Count == 1 ? "person" : "people") + " " + (assign ? "assigned to the project" : "returned to the available list") + ".";
            RefreshLists();
        });

        List<Contact> Selected(List<Contact> people, List<Contact> inList) =>
            people.Where(person => !person.IsLocked && inList.Any(item => item.Id == person.Id)).GroupBy(person => person.Id).Select(g => g.First()).ToList();

        void ApplyOptions()
        {
            RefreshLists();
            lastAction.Value = "List controls updated. Assignments kept; searches and selection cleared.";
        }

        void ResetAssignment() => Scheduler.Batch(() =>
        {
            available.Value = Contacts.Take(5).ToList();
            assigned.Value = Contacts.Skip(5).ToList();
            showAssigned.Value = false;
            RefreshLists();
            lastAction.Value = "Original assignment restored. Display preferences kept.";
        });

        static string Initials(string name) =>
            string.Concat(name.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Take(2).Select(part => part[0]));

        Node List(bool isAssigned, int key) => new DnetList<Contact>
        {
            Items = isAssigned ? assigned.Peek() : available.Peek(),
            ListOptions = CreateOptions(isAssigned),
            Label = s[isAssigned ? "DoubleList.SearchAssigned" : "DoubleList.SearchAvailable"],
            PlaceHolder = s["List.TypeAName"],
            OnSelectionChange = people =>
            {
                if (isAssigned) assignedSelection.Value = Selected(people, assigned.Peek());
                else availableSelection.Value = Selected(people, available.Peek());
            },
            OnDrop = people => MovePeople(people, isAssigned),
            OnTransfer = contact =>
            {
                if (key == revision.Peek()) MovePeople(new[] { contact }, !isAssigned);
            },
            ItemPrefixContent = new Slot<Contact>(contact => Span(
                Class(isAssigned && contact.IsLocked ? "doublelist-avatar doublelist-avatar-muted" : "doublelist-avatar"), Attr("aria-hidden", "true"), Initials(contact.Name))),
            ListItemContent = new Slot<Contact>(contact => Spread(
                Span(Class(isAssigned && contact.IsLocked ? "dnet-list-item-headline disabled" : "dnet-list-item-headline"), contact.Name),
                Span(Class(isAssigned && contact.IsLocked ? "dnet-list-item-supporting-text disabled" : "dnet-list-item-supporting-text"),
                    Text(() => s.Display(contact.Role) + (isAssigned ? " " + (contact.IsLocked ? s.Text("· Fixed") : string.Empty) : string.Empty))))),
        }.Render();

        Node Column(bool isAssigned) => Section(
            Class(() => (isAssigned ? showAssigned.Value : !showAssigned.Value) ? "doublelist-column doublelist-active" : "doublelist-column"),
            Attr("aria-labelledby", isAssigned ? "doublelist-assigned-title" : "doublelist-available-title"),
            Div(Class("doublelist-column-heading"),
                H3(Id(isAssigned ? "doublelist-assigned-title" : "doublelist-available-title"), s.T(isAssigned ? "DoubleList.AssignedToProject" : "DoubleList.AvailablePeople")),
                Span(Class("doublelist-count"), Text(() => s.Display((isAssigned ? assigned : available).Value.Count)))),
            P(Class("demo-muted doublelist-column-description"), s.T(isAssigned ? "DoubleList.TheProjectLeadStaysOnTheTeam" : "DoubleList.ChooseWhoJoinsTheProject")),
            Div(Id(isAssigned ? "doublelist-assigned" : "doublelist-available"), Class("doublelist-stage"),
                Each(() => new[] { revision.Value }, key => key, key => List(isAssigned, key)),
                isAssigned
                    ? Spread()
                    : When(() => available.Value.Count == 0, () => Div(Id("doublelist-available-empty"), Class("doublelist-empty"), Attr("role", "status"),
                        Strong(s.T("DoubleList.EveryoneIsOnTheTeam")), Span(s.T("DoubleList.ReturnSomeoneToMakeThemAvailableAgain"))))),
            Div(Class("doublelist-mobile-action"),
                isAssigned
                    ? new DnetButton
                    {
                        Variant = DnetButtonVariant.Outlined, OnClick = () => MovePeople(assignedSelection.Peek(), false),
                        Attributes = [Id("doublelist-return-mobile"), Disabled(() => assignedSelection.Value.Count == 0)],
                        ChildContent = new Slot(() => Text(() => s.Format("Common.ReturnSelected0", assignedSelection.Value.Count))),
                    }
                    : new DnetButton
                    {
                        OnClick = () => MovePeople(availableSelection.Peek(), true),
                        Attributes = [Id("doublelist-assign-mobile"), Disabled(() => availableSelection.Value.Count == 0)],
                        ChildContent = new Slot(() => Text(() => s.Format("Common.AssignSelected0", availableSelection.Value.Count))),
                    }));

        Node Option(string id, Signal<bool> value, string labelKey, Action changed) =>
            Div(Class("demo-option-row"), new DnetInputCheckbox { Value = value, ValueChanged = _ => changed(), Attributes = [Id(id)], ChildContent = s.TS(labelKey) });

        return new DemoPage
        {
            Id = "demo-doublelist",
            Title = () => s["DoubleList.DoubleList"],
            Category = () => s["SlideToggle.SelectionControls"],
            Description = () => s["DoubleList.BringTheRightPeopleIntoAProjectMove"],
            Badge = () => s["DoubleList.ChooseMoveReview"],
            ChildContent = new Slot(() => Spread(
                new DemoCard
                {
                    Id = "doublelist-workspace-card",
                    Title = () => s["DoubleList.BuildYourProjectTeam"],
                    Eyebrow = () => s["Chips.WebsiteLaunch"],
                    Description = () => s["DoubleList.MovePeopleFromTheAvailableListIntoYour"],
                    ChildContent = new Slot(() => Div(Class("demo-stack"),
                        Div(Class("doublelist-view-switch"), Attr("role", "group"), Attr("aria-label", () => s["DoubleList.ChooseAList"]),
                            Html.Button(Id("doublelist-show-available"), Type("button"), Attr("aria-pressed", () => !showAssigned.Value ? "true" : "false"),
                                OnClick(() => showAssigned.Value = false), Text(() => s.Format("Common.Available0", available.Value.Count))),
                            Html.Button(Id("doublelist-show-assigned"), Type("button"), Attr("aria-pressed", () => showAssigned.Value ? "true" : "false"),
                                OnClick(() => showAssigned.Value = true), Text(() => s.Format("Common.Assigned0", assigned.Value.Count)))),
                        Div(Class("doublelist-workspace"),
                            Column(false),
                            Div(Class("doublelist-transfer-controls"), Attr("role", "group"), Attr("aria-label", () => s["DoubleList.MoveSelectedPeople"]),
                                new DnetButton
                                {
                                    OnClick = () => MovePeople(availableSelection.Peek(), true),
                                    Attributes = [Id("doublelist-assign"), Disabled(() => availableSelection.Value.Count == 0)],
                                    ChildContent = s.TS("DoubleList.Assign"),
                                },
                                new DnetButton
                                {
                                    Variant = DnetButtonVariant.Outlined, OnClick = () => MovePeople(assignedSelection.Peek(), false),
                                    Attributes = [Id("doublelist-return"), Disabled(() => assignedSelection.Value.Count == 0)],
                                    ChildContent = s.TS("DoubleList.Return"),
                                },
                                Span(Class("demo-muted"), s.T("DoubleList.SelectedPeople"))),
                            Column(true)),
                        P(Id("doublelist-action"), Class("demo-status"), Attr("role", "status"), Text(() => s.Display(lastAction.Value))),
                        P(Class("demo-info"), s.T("DoubleList.ClickAPersonSNameForAQuick")))),
                    Footer = new Slot(() => Div(Class("doublelist-metrics"), Attr("role", "status"),
                        Span(Id("doublelist-available-count"), Strong(Text(() => s.Display(available.Value.Count))), " ", s.T("DoubleList.Available")), " ",
                        Span(Id("doublelist-assigned-count"), Strong(Text(() => s.Display(assigned.Value.Count))), " ", s.T("DoubleList.Assigned")), " ",
                        Span(Id("doublelist-selected-count"), Strong(Text(() => s.Display(availableSelection.Value.Count + assignedSelection.Value.Count))), " ", s.T("DoubleList.Selected")))),
                },
                Div(Class("demo-grid"),
                    new DemoCard
                    {
                        Id = "doublelist-options",
                        Title = () => s["DoubleList.ChooseYourListControls"],
                        Eyebrow = () => s["DoubleList.DisplayPreferences"],
                        Description = () => s["DoubleList.AdjustBothListsTogetherAssignmentsStayInPlace"],
                        ChildContent = new Slot(() => Spread(
                            Div(Class("doublelist-options-grid"),
                                Option("doublelist-option-search", searching, "List.Search", ApplyOptions),
                                Option("doublelist-option-checkboxes", checkboxes, "List.SelectionCheckboxes", ApplyOptions),
                                Option("doublelist-option-sorting", sorting, "List.Sorting", () => Scheduler.Batch(() => { if (sorting.Peek()) header.Value = true; ApplyOptions(); })),
                                Option("doublelist-option-header", header, "List.Header", () => Scheduler.Batch(() => { if (!header.Peek()) sorting.Value = false; ApplyOptions(); })),
                                Option("doublelist-option-pagination", pagination, "List.Pagination", () => Scheduler.Batch(() => { if (pagination.Peek()) footer.Value = true; ApplyOptions(); })),
                                Option("doublelist-option-footer", footer, "List.Footer", () => Scheduler.Batch(() => { if (!footer.Peek()) pagination.Value = false; ApplyOptions(); }))),
                            P(Class("demo-info"), s.T("Common.TheHeaderCheckboxSelectsTheCurrentPageClickName")))),
                    },
                    new DemoCard
                    {
                        Id = "doublelist-summary",
                        Title = () => s["DoubleList.YourProjectTeam"],
                        Eyebrow = () => s["DoubleList.LiveAssignment"],
                        Description = () => s["DoubleList.ReviewEveryoneCurrentlyAssignedToTheProjectThe"],
                        ChildContent = new Slot(() => Spread(
                            Ul(Id("doublelist-roster"), Class("doublelist-roster"),
                                Each(() => assigned.Value.OrderBy(contact => contact.Name, DnetTextComparer.Instance).ToList(), contact => contact.Id, contact =>
                                    Li(Span(contact.Name), contact.IsLocked ? Span(Class("doublelist-fixed"), s.T("DoubleList.ProjectLeadFixed")) : Spread()))),
                            Div(Class("demo-actions doublelist-reset-action"),
                                new DnetButton
                                {
                                    Variant = DnetButtonVariant.Outlined, OnClick = ResetAssignment,
                                    Attributes = [Id("doublelist-reset")], ChildContent = s.TS("DoubleList.ResetAssignment"),
                                }),
                            P(Class("demo-info"), s.T("DoubleList.RestoreTheOriginalTeamYourDisplayPreferencesStay")))),
                        Footer = new Slot(() => Span(Id("doublelist-team-count"), Class("demo-value"), Attr("role", "status"),
                            Text(() => s.Format("Common.0PeopleOnTheProject1FixedLead", assigned.Value.Count)))),
                    }))),
        }.Render();
    }
}
