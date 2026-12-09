using System.Collections.Generic;
using System.Linq;
using Dnet.NetWasm.Components.Button;
using Dnet.NetWasm.Components.Chips;
using Dnet.NetWasm.Showcase.Localization;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>/Chips — port of samples/Dnet.Shared/Pages/Chips.razor.</summary>
public sealed class ChipsPage : Component
{
    private static readonly string[] Topics = ["Design", "Engineering", "Research", "Operations"];
    private static readonly string[] Priorities = ["Low", "Normal", "High"];
    private static readonly (ChipSize Size, string Label, string Abbreviation)[] Sizes =
        [(ChipSize.ExtraSmall, "Extra small", "XS"), (ChipSize.Small, "Small", "S"), (ChipSize.Medium, "Medium", "M"), (ChipSize.Large, "Large", "L")];

    private sealed record Teammate(string Name, string Initials);

    private static List<Teammate> CreatePeople() => [new("Taylor Morgan", "TM"), new("Alex Rivera", "AR"), new("Sam Chen", "SC")];

    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var selectedTopics = new Signal<IReadOnlyList<string>>(new List<string>());
        var priority = new Signal<string>("");
        var people = new Signal<IReadOnlyList<Teammate>>(CreatePeople());
        var peopleAction = new Signal<string>("Use the remove icon beside a name to update the team.");

        string TopicSummary() => selectedTopics.Value.Count == 0
            ? s.Text("No topic filters applied")
            : s.Format("Common.0Selected1", selectedTopics.Value.Count, string.Join(", ", Topics.Where(t => selectedTopics.Value.Contains(t)).Select(s.Text)));

        return new DemoPage
        {
            Id = "demo-chips",
            Title = () => s["Chips.Chips"],
            Category = () => s["SlideToggle.SelectionControls"],
            Description = () => s["Chips.KeepChoicesCompactMakeFiltersEasyToScan"],
            Badge = () => s["Chips.SelectRemoveCustomize"],
            ChildContent = new Slot(() => Div(Class("demo-grid"),
                new DemoCard
                {
                    Id = "chips-topics", Title = () => s["Chips.FilterByTopic"], Eyebrow = () => s["Chips.MultipleChoices"],
                    Description = () => s["Chips.ChooseTheTopicsYouWantToFollowSelect"],
                    ChildContent = new Slot(() => Div(Class("demo-stack"),
                        Div(Class("chips-stage demo-preview"), Attr("role", "group"), Attr("aria-label", () => s["Chips.TopicFilters"]),
                            new DnetChipList
                            {
                                Multi = true,
                                OnSelectionChange = chips => selectedTopics.Value = chips.Where(c => c.IsSelected() && c.Value is not null).Select(c => c.Value!).ToList(),
                                ChildContent = new Slot(() => Spread(Topics.Select(topic => (Content)new DnetChip
                                {
                                    Value = topic, ChipSize = ChipSize.Large, Removable = false,
                                    Selected = new(() => selectedTopics.Value.Contains(topic)),
                                    ChildContent = new Slot(() => Span(s.D(topic))),
                                }).ToArray())),
                            }),
                        Div(Class("demo-actions"),
                            new DnetButton
                            {
                                Variant = DnetButtonVariant.Outlined, OnClick = () => selectedTopics.Value = new List<string>(),
                                Attributes = [Id("chips-clear-topics"), Disabled(() => selectedTopics.Value.Count == 0)], ChildContent = s.TS("Chips.ClearFilters"),
                            }),
                        P(Class("demo-muted"), s.T("Chips.CombineSeveralTopicsWithoutLeavingThisView")))),
                    Footer = new Slot(() => Span(Id("chips-topics-value"), Class("demo-value"), Attr("role", "status"), Text(TopicSummary))),
                },
                new DemoCard
                {
                    Id = "chips-priority", Title = () => s["Chips.SetAProjectPriority"], Eyebrow = () => s["RadioButton.SingleChoice"],
                    Description = () => s["Chips.ChooseOnePriorityForTheProjectSelectingThe"],
                    ChildContent = new Slot(() => Div(Class("demo-stack"),
                        Div(Class("chips-stage demo-preview"), Attr("role", "group"), Attr("aria-label", () => s["Chips.ProjectPriority"]),
                            new DnetChipList
                            {
                                OnSelectionChange = chips => priority.Value = chips.FirstOrDefault(c => c.IsSelected())?.Value ?? "",
                                ChildContent = new Slot(() => Spread(Priorities.Select(p => (Content)new DnetChip
                                {
                                    Value = p, ChipSize = ChipSize.Medium, Removable = false,
                                    Selected = new(() => priority.Value == p),
                                    ChildContent = new Slot(() => Span(s.D(p))),
                                }).ToArray())),
                            }),
                        Div(Class("chips-priority-preview"),
                            Span(Class("demo-info"), s.T("Chips.WebsiteLaunch")),
                            P(Class("demo-value"), s.T("Chips.MakeRoomForTheWorkThatMatters")),
                            Span(Class("demo-muted"), s.T("Chips.YourChoiceStaysVisibleInTheProjectSummary"))))),
                    Footer = new Slot(() => Span(Id("chips-priority-value"), Class("demo-value"), Attr("role", "status"),
                        Text(() => priority.Value.Length == 0 ? s.Text("No priority selected") : s.Format("Common.Priority0", s.Text(priority.Value))))),
                },
                new DemoCard
                {
                    Id = "chips-people", Title = () => s["Chips.PeopleInThisProject"], Eyebrow = () => s["Chips.RemovableItems"],
                    Description = () => s["Chips.KeepTheProjectTeamInViewRemoveA"],
                    ChildContent = new Slot(() => Div(Class("demo-stack"),
                        Div(Class("chips-stage demo-preview"), Attr("role", "group"), Attr("aria-label", () => s["Chips.ProjectTeam"]),
                            When(() => people.Value.Count == 0, () => Div(Id("chips-people-empty"), Class("chips-empty"),
                                Strong(s.T("Chips.NoTeammatesYet")), P(Class("demo-muted"), s.T("Chips.RestoreTheTeamToBringEveryoneBack")))),
                            new DnetChipList
                            {
                                ChildContent = new Slot(() => Div(Style("display: contents"), Each(people, p => p.Name, person => new DnetChip
                                {
                                    Value = person.Name, ChipSize = ChipSize.Medium, Selectable = false,
                                    RemoveIcon = person.Initials == "TM" ? "dnet-app-chips-remove" : null,
                                    OnRemoved = chip => Scheduler.Batch(() =>
                                    {
                                        people.Value = people.Peek().Where(x => x.Name != chip.Value).ToList();
                                        peopleAction.Value = chip.Value + " removed from the project.";
                                    }),
                                    ChildContent = new Slot(() => Span(Class("chips-person"),
                                        Span(Class("chips-person-avatar"), Attr("aria-hidden", "true"), person.Initials), Span(person.Name))),
                                }.Render()))),
                            }),
                        Div(Class("demo-actions"),
                            new DnetButton
                            {
                                Variant = DnetButtonVariant.Outlined,
                                OnClick = () => Scheduler.Batch(() => { people.Value = CreatePeople(); peopleAction.Value = "Team restored · everyone is back in the project."; }),
                                Attributes = [Id("chips-restore-team"), Disabled(() => people.Value.Count == 3)], ChildContent = s.TS("Chips.RestoreTeam"),
                            }),
                        P(Id("chips-people-action"), Class("demo-status"), Attr("role", "status"), Text(() => s.Display(peopleAction.Value))))),
                    Footer = new Slot(() => Span(Id("chips-people-value"), Class("demo-value"), Attr("role", "status"),
                        Text(() => s.Format("Common.0TeammatesInThisProject", people.Value.Count)))),
                },
                new DemoCard
                {
                    Id = "chips-appearance", Title = () => s["Chips.ContextAtAGlance"], Eyebrow = () => s["Chips.IconsAndStates"],
                    Description = () => s["Chips.AddARecognizableSymbolGiveAnItemEmphasis"],
                    ChildContent = new Slot(() => Div(Class("demo-stack"),
                        Div(Class("chips-state-row"),
                            new DnetChipList
                            {
                                ChildContent = new Slot(() => new DnetChip
                                {
                                    Value = "Commerce", ChipSize = ChipSize.Small, Selectable = false, Removable = false, AvatarIcon = "dnet-app-chips-avatar",
                                    BackgroungColor = "var(--dnet-sys-primary-emphasis)", Color = "var(--dnet-sys-on-primary)",
                                    ChildContent = new Slot(() => Span(s.D("Commerce"))),
                                }),
                            },
                            P(Class("demo-info"), s.T("Chips.ALeadingIconAddsContextToACategory"))),
                        Div(Class("chips-state-row"),
                            Span(Class("chips-disabled"), Attr("aria-disabled", "true"),
                                new DnetChipList
                                {
                                    ChildContent = new Slot(() => new DnetChip
                                    {
                                        Value = "Managed label", ChipSize = ChipSize.Small, Disabled = true, ChildContent = new Slot(() => Span(s.D("Managed label"))),
                                    }),
                                }),
                            P(Class("demo-info"), s.T("Chips.ThisLabelIsManagedByTheWorkspaceOwner"))),
                        Ul(Class("demo-bullets"),
                            Li(s.T("Chips.UseEnterOrSpaceToSelectAFocused")),
                            Li(s.T("Chips.TheTrailingRemoveIconIsASeparateAction")),
                            Li(s.T("Chips.KeepLabelsShortSoChoicesAreEasyTo"))))),
                },
                Div(Class("demo-span-all"),
                    new DemoCard
                    {
                        Id = "chips-sizes", Title = () => s["Chips.FindTheRightFit"], Eyebrow = () => s["Chips.FourSizes"],
                        Description = () => s["Chips.UseTheSameLabelToCompareEachSize"],
                        ChildContent = new Slot(() => Div(Class("chips-sizes"), Spread(Sizes.Select(size => (Content)Div(Class("chips-size-cell"),
                            Div(Class("chips-size-label"), Strong(s.D(size.Label)), Span(size.Abbreviation)),
                            Div(Class("chips-size-preview"),
                                new DnetChipList
                                {
                                    ChildContent = new Slot(() => new DnetChip
                                    {
                                        Value = "Design", ChipSize = size.Size, Selected = size.Size == ChipSize.Large, Selectable = false, Removable = false,
                                        ChildContent = new Slot(() => Span(s.D("Design"))),
                                    }),
                                }))).ToArray()))),
                    }))),
        }.Render();
    }
}
