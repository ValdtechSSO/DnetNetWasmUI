using System.Linq;
using Dnet.NetWasm.Components.Tabs;
using Dnet.NetWasm.Showcase.Localization;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>/Tabs — port of samples/Dnet.Shared/Pages/Tabs.razor (18 sections, one disabled).</summary>
public sealed class TabsPage : Component
{
    private static readonly (string Title, string Description)[] Sections =
    [
        ("Overview", "A shared view of the launch, upcoming milestones and the work that matters this week."),
        ("Activity", "Follow recent updates, decisions and conversations from the project team."),
        ("Billing", "Billing is managed by the workspace owner."),
        ("Members", "See who is collaborating on the launch and how responsibilities are shared."),
        ("Files", "Keep design assets, documents and project resources together."),
        ("Tasks", "Review planned work and track the next deliverables."),
        ("Calendar", "Plan reviews, handoffs and release dates in one place."),
        ("Messages", "Catch up on the conversations behind the work."),
        ("Reports", "Explore project progress and recent delivery trends."),
        ("Milestones", "Check the checkpoints that lead to a successful release."),
        ("Approvals", "Review the decisions waiting for a team member."),
        ("Integrations", "Connect the tools used throughout the project."),
        ("Resources", "Find the people and materials available to the team."),
        ("Notes", "Capture context, meeting notes and working ideas."),
        ("Automations", "Review the routines that keep work moving."),
        ("Permissions", "Understand access across the workspace."),
        ("Archive", "Browse completed work and previous releases."),
        ("Settings", "Manage the preferences for this project workspace."),
    ];

    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var active = new Signal<string>("Overview");

        return new DemoPage
        {
            Id = "demo-tabs",
            Title = () => s["Tabs.Tabs"],
            Category = () => s["Stepper.Navigation"],
            Description = () => s["Tabs.KeepRelatedViewsInOneWorkspaceWithA"],
            Badge = () => s["Tabs.18Sections"],
            ChildContent = new Slot(() => Div(Class("demo-stack"),
                new DemoCard
                {
                    Id = "tabs-workspace", Title = () => s["Tabs.ProjectWorkspace"], Eyebrow = () => s["Tabs.ScrollableNavigation"],
                    Description = () => s["Tabs.ChooseASectionToChangeTheViewBilling"],
                    ChildContent = new Slot(() => Div(Class("tabs-stage"),
                        new DnetTabGroup
                        {
                            Attributes = [Attr("mat-align-tabs", "start")],
                            TabHeaderBorder = false,
                            OnTabClicked = change => { if (change.TabId > 0 && change.TabId <= Sections.Length) active.Value = Sections[change.TabId - 1].Title; },
                            ChildContent = new Slot(() => Spread(Sections.Select(section => (Content)new DnetTab
                            {
                                Label = new(() => s.Text(section.Title)),
                                Disabled = section.Title == "Billing",
                                ChildContent = new Slot(() => Div(Class("tabs-panel"),
                                    P(Class("tabs-panel-eyebrow"), s.T("Tabs.NorthstarWorkspace")),
                                    H3(Text(() => s.Display(section.Title))),
                                    P(Class("demo-muted"), Text(() => s.Display(section.Description))),
                                    Div(Class("tabs-metrics"),
                                        Div(Span(Class("demo-info"), s.T("Tabs.Project")), Strong(s.T("Chips.WebsiteLaunch"))),
                                        Div(Span(Class("demo-info"), s.T("Tabs.WorkspaceStatus")), Strong(s.T("Tabs.OnTrack")))))),
                            }).ToArray())),
                        })),
                    Footer = new Slot(() => Span(Class("demo-value"), Id("tabs-current-label"), Attr("role", "status"),
                        s.T("Tabs.ActiveSection"), " ", Strong(Text(() => s.Display(active.Value))))),
                },
                Div(Class("demo-grid"),
                    new DemoCard
                    {
                        Id = "tabs-navigation-guide", Title = () => s["Tabs.ExploreEverySection"], Description = () => s["Tabs.LongNavigationStaysTogetherInASingleRow"],
                        ChildContent = new Slot(() => P(Class("demo-muted"), s.T("Tabs.UseTheArrowsAtTheEndsOfThe"))),
                    },
                    new DemoCard
                    {
                        Id = "tabs-keyboard-guide", Title = () => s["Tabs.KeyboardNavigation"], Description = () => s["Tabs.MoveThroughAvailableTabsWithoutLeavingTheKeyboard"],
                        ChildContent = new Slot(() => Ul(Class("demo-bullets"),
                            Li(s.T("Tabs.UseTheArrowKeysToMoveBetweenTabs")),
                            Li(s.T("Tabs.HomeAndEndMoveToTheFirstAnd")),
                            Li(s.T("Tabs.DisabledSectionsStayVisibleAndCannotBeSelected")))),
                    }))),
        }.Render();
    }
}
