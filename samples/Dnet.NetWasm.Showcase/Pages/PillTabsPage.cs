using System.Collections.Generic;
using System.Linq;
using Dnet.NetWasm.Components.Button;
using Dnet.NetWasm.Components.PillTabs;
using Dnet.NetWasm.Showcase.Localization;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>/PillTabs — port of samples/Dnet.Shared/Pages/PillTabs.razor.</summary>
public sealed class PillTabsPage : Component
{
    private sealed record Request(string Id, string Title, string Person, string Initials, string Status, string When);

    private static List<Request> InitialRequests() =>
    [
        new("RQ-1042", "Acceso al espacio de diseño", "Lucía Marín", "LM", "pending", "Hace 10 min"),
        new("RQ-1043", "Recursos para la nueva campaña", "Diego Torres", "DT", "approved", "Hoy · 09:30"),
        new("RQ-1044", "Revisión del kit de marca", "Nora Vidal", "NV", "approved", "Hoy · 09:15"),
    ];

    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var status = new Signal<string?>("pending");
        var requests = new Signal<IReadOnlyList<Request>>(InitialRequests());
        var nextId = 1045;
        int Pending() => requests.Value.Count(r => r.Status == "pending");
        int Approved() => requests.Value.Count(r => r.Status == "approved");
        IReadOnlyList<Request> For(string st) => requests.Value.Where(r => st == "all" || r.Status == st).ToList();
        IReadOnlyList<DnetPillTabItem<string>> Statuses() =>
        [
            new("pending", s.Text("Pendientes"), Pending()),
            new("approved", s.Text("Aprobados"), Approved()),
            new("all", s.Text("Todos"), requests.Value.Count),
        ];
        IReadOnlyList<DnetPillTabItem<string>> Settings() =>
        [
            new("general", s.Text("General")),
            new("notifications", s.Text("Notificaciones"), 0),
            new("restricted", s.Text("Restringido"), Disabled: true),
            new("history", s.Text("Historial"), 12),
        ];
        static string SettingTag(string v) => v switch { "notifications" => "Sin avisos pendientes", "history" => "Actividad del espacio", _ => "Tu espacio de trabajo" };
        static string SettingDescription(string v) => v switch
        {
            "notifications" => "Todo al día: no tienes notificaciones pendientes de revisar en este espacio.",
            "history" => "El espacio conserva 12 movimientos recientes para consultar cómo avanza el trabajo del equipo.",
            _ => "Un punto de partida para organizar los recursos, la actividad y las preferencias que comparte el equipo.",
        };
        static string FactLabel(string v) => v switch { "notifications" => "Avisos por revisar", "history" => "Movimientos registrados", _ => "Acceso" };
        static string FactValue(string v) => v switch { "notifications" => "0 · Todo al día", "history" => "12 · Disponibles", _ => "Miembros del equipo" };

        void Approve(string id)
        {
            var list = requests.Peek().ToList();
            var index = list.FindIndex(r => r.Id == id && r.Status == "pending");
            if (index < 0) return;
            list[index] = list[index] with { Status = "approved", When = "Ahora" };
            requests.Value = list;
        }

        Node Inbox(DnetPillTabItem<string> tab)
        {
            var items = new Computed<IReadOnlyList<Request>>(() => For(tab.Value));
            return Div(Id("pill-tabs-inbox-content"), Class("pill-inbox-content"), Attr("tabindex", "-1"), Attr("role", "group"),
                Attr("aria-label", () => s.Format("Common.Requests0", s.Text(tab.Label))),
                Div(Class("pill-panel-heading"),
                    P(Id("pill-tabs-selected-status"), Text(() => s.Format("Common.Showing0", s.Text(tab.Label)))),
                    Span(Text(() => { var c = items.Value.Count; return c.ToString() + " " + (c == 1 ? "solicitud" : "solicitudes"); }))),
                When(() => items.Value.Count > 0,
                    () => Div(Class("pill-request-list"), Each(items, r => r.Id, request => El("article", Class("pill-request"),
                        Attr("data-request-id", request.Id), Attr("data-request-status", request.Status),
                        Span(Class("pill-avatar"), Attr("aria-hidden", "true"), request.Initials),
                        Div(Class("pill-request-copy"),
                            Span(Class("pill-request-meta"), request.Id + " · ", Text(() => s.Display(request.When))),
                            H3(Text(() => s.Display(request.Title))),
                            P(request.Person),
                            Div(Class("pill-request-state"), Span(Class("pill-tag"), Text(() => s.Display(request.Status == "pending" ? "Pendiente de revisión" : "Aprobada"))))),
                        request.Status == "pending"
                            ? Div(Class("pill-request-action"), new DnetButton
                            {
                                Attributes = [Id("pill-tabs-approve-" + request.Id), Attr("aria-label", () => s.Format("Common.ApproveRequest0", request.Id))],
                                OnClick = () => Approve(request.Id), ChildContent = s.TS("PillTabs.Approve"),
                            })
                            : Spread()))),
                    () => Div(Id("pill-tabs-inbox-empty"), Class("pill-empty"),
                        Span(Class("pill-empty-symbol"), Attr("aria-hidden", "true"), "✓"),
                        Strong(s.T("PillTabs.AllUpToDate")),
                        P(s.T("PillTabs.ThereAreNoPendingRequestsAddAnotherFrom")))));
        }

        static Node Explanation(string symbol, Content title, Content text) =>
            Div(Class("pill-explanation"), Span(Class("pill-hint-symbol"), Attr("aria-hidden", "true"), symbol), Div(H3(title), P(text)));

        return new DemoPage
        {
            Id = "demo-pill-tabs",
            Title = () => s["PillTabs.PillTabs"],
            Category = () => s["PillTabs.NavigationAndSelection"],
            Description = () => s["PillTabs.ACompactWayToOrganizeContentAndChange"],
            Badge = () => s["PillTabs.SelectExploreContinue"],
            ChildContent = new Slot(() => Spread(
                new DemoCard
                {
                    Id = "pill-tabs-inbox-card", Title = () => s["PillTabs.EveryRequestInItsPlace"], Eyebrow = () => s["PillTabs.TeamInbox"],
                    Description = () => s["PillTabs.ReviewWhatNeedsAttentionOrReturnToApproved"],
                    ChildContent = new Slot(() => Div(Class("pill-inbox-layout"),
                        Div(Class("pill-inbox"), new DnetPillTabs<string>
                        {
                            Items = new(Statuses), Value = status, AriaLabel = new(() => s["PillTabs.RequestStatus"]), FullWidth = true,
                            Attributes = [Id("pill-tabs-reference")], ChildContent = new Slot<DnetPillTabItem<string>>(tab => Inbox(tab)),
                        }),
                        El("aside", Class("pill-inbox-summary"), Attr("aria-labelledby", "pill-tabs-summary-title"),
                            Span(Class("pill-tag"), s.T("PillTabs.AnOverview")),
                            H3(Id("pill-tabs-summary-title"), s.T("PillTabs.TheTeamKeepsMoving")),
                            P(s.T("PillTabs.AnApprovedRequestMovesToItsNewView")),
                            El("dl", Class("pill-totals"),
                                Div(El("dt", s.T("PillTabs.ToReview")), El("dd", Id("pill-tabs-pending-total"), Text(() => s.Display(Pending())))),
                                Div(El("dt", s.T("PillTabs.Approved")), El("dd", Id("pill-tabs-approved-total"), Text(() => s.Display(Approved())))),
                                Div(El("dt", s.T("PillTabs.InTotal")), El("dd", Id("pill-tabs-all-total"), Text(() => s.Display(requests.Value.Count))))),
                            P(Class("pill-summary-note"), s.T("PillTabs.TryApproveToSeeAnInboxWithNo"))))),
                    Footer = new Slot(() => Span(Class("demo-info"), s.T("PillTabs.UseArrowsHomeAndEndToNavigateTabs"))),
                },
                Div(Class("demo-grid"),
                    new DemoCard
                    {
                        Id = "pill-tabs-settings-card", Title = () => s["PillTabs.APlaceForEverySetting"], Eyebrow = () => s["PillTabs.FullWidth"],
                        Description = () => s["PillTabs.TheBarUsesTheAvailableSpaceARestricted"],
                        ChildContent = new Slot(() => Div(Class("pill-settings-example"), new DnetPillTabs<string>
                        {
                            Items = new(Settings), FullWidth = true, AriaLabel = new(() => s["PillTabs.Settings"]), Attributes = [Id("pill-tabs-settings")],
                            ChildContent = new Slot<DnetPillTabItem<string>>(tab => Div(Class("pill-settings-content"),
                                Span(Class("pill-tag"), Text(() => s.Text(SettingTag(tab.Value)))),
                                H3(Id("pill-tabs-setting-value"), Text(() => s.Display(tab.Label))),
                                P(Text(() => s.Text(SettingDescription(tab.Value)))),
                                El("dl", Class("pill-setting-facts"),
                                    Div(El("dt", s.T("PillTabs.Workspace")), El("dd", s.T("PillTabs.DesignStudio"))),
                                    Div(El("dt", Text(() => s.Text(FactLabel(tab.Value)))), El("dd", Text(() => s.Text(FactValue(tab.Value)))))))),
                        })),
                        Footer = new Slot(() => Span(Class("demo-info"), s.T("PillTabs.TheNotificationsZeroCounterStaysVisibleRestrictedRequires"))),
                    },
                    new DemoCard
                    {
                        Id = "pill-tabs-sync-card", Title = () => s["PillTabs.TwoControlsOneSelection"], Eyebrow = () => s["PillTabs.SharedState"],
                        Description = () => s["PillTabs.ChangeTheViewFromThisBarOrThe"],
                        ChildContent = new Slot(() => Div(Class("demo-stack"),
                            Div(Class("pill-shared-preview"), new DnetPillTabs<string>
                            {
                                Items = new(Statuses), Value = status, AriaLabel = new(() => s["PillTabs.SynchronizedState"]), Attributes = [Id("pill-tabs-synchronized")],
                            }),
                            Div(Class("demo-actions"),
                                new DnetButton { Variant = DnetButtonVariant.Outlined, OnClick = () => status.Value = "all", Attributes = [Id("pill-tabs-select-all")], ChildContent = s.TS("PillTabs.SelectAll") },
                                new DnetButton
                                {
                                    Variant = DnetButtonVariant.Outlined, Attributes = [Id("pill-tabs-add-pending")], ChildContent = s.TS("PillTabs.AddPending"),
                                    OnClick = () => { var id = nextId++; requests.Value = requests.Peek().Append(new Request("RQ-" + id, "Revisión de recurso " + id, "Equipo de diseño", "ED", "pending", "Ahora")).ToList(); },
                                },
                                new DnetButton
                                {
                                    Variant = DnetButtonVariant.Outlined, Attributes = [Id("pill-tabs-reset")], ChildContent = s.TS("PillTabs.ResetInbox"),
                                    OnClick = () => Scheduler.Batch(() => { requests.Value = InitialRequests(); nextId = 1045; status.Value = "pending"; }),
                                }),
                            Div(Class("pill-shared-summary"),
                                Span(Class("pill-tag"), s.T("PillTabs.InstantChanges")),
                                H3(s.T("PillTabs.OneInboxSeveralEntryPoints")),
                                P(s.T("PillTabs.SelectionAndRequestsAreSharedBetweenTheseTwo"))))),
                        Footer = new Slot(() => Span(Id("pill-tabs-shared-value"), Class("demo-value"), Attr("role", "status"),
                            Text(() => s.Format("Common.SharedSelection01Pending2Approved3In",
                                s.Text(status.Value switch { "approved" => "Aprobados", "all" => "Todos", _ => "Pendientes" }), Pending(), Approved(), requests.Value.Count)))),
                    },
                    new DemoCard
                    {
                        Id = "pill-tabs-overflow-card", Title = () => s["PillTabs.MoreOptionsInTheSameSpace"], Eyebrow = () => s["PillTabs.HorizontalScrolling"],
                        Description = () => s["PillTabs.TheBarStaysCompactUseTheTrackpadTouch"],
                        ChildContent = new Slot(() => Div(Class("demo-stack"),
                            Div(Class("pill-scroll-example"), new DnetPillTabs<string> { Items = new(Statuses), AriaLabel = new(() => s["PillTabs.ScrollableState"]), Attributes = [Id("pill-tabs-overflow")] }),
                            Explanation("↔", s.T("PillTabs.TheEdgePointsTheWay"), s.T("PillTabs.TheFadeAppearsOnlyWhereMoreOptionsRemain")),
                            P(Class("demo-muted"), "La barra de scroll permanece oculta; el desplazamiento sigue disponible."))),
                        Footer = new Slot(() => Span(Class("demo-info"), s.T("PillTabs.ThisSelectionIsIndependentOfTheInboxAlthough"))),
                    },
                    new DemoCard
                    {
                        Id = "pill-tabs-direction-card", Title = () => s["PillTabs.TheSameInteractionInAnotherDirection"], Eyebrow = () => s["Spoiler.RightToLeft"],
                        Description = () => s["PillTabs.TheSameStatusesAreArrangedRightToLeft"],
                        ChildContent = new Slot(() => Div(Class("demo-stack"),
                            Div(Class("pill-scroll-example"), new DnetPillTabs<string> { Items = new(Statuses), AriaLabel = new(() => s["PillTabs.RightToLeftState"]), Attributes = [Attr("dir", "rtl"), Id("pill-tabs-rtl")] }),
                            Explanation("←", s.T("PillTabs.NavigationThatFollowsYou"), s.T("PillTabs.TheLeftArrowMovesToTheNextOption")),
                            P(Class("demo-muted"), s.T("PillTabs.YouCanAlsoSwipeHorizontallyWithoutShowingAn")))),
                        Footer = new Slot(() => Span(Class("demo-info"), s.T("PillTabs.DirectionIsConfiguredOnThisInstanceAndDoes"))),
                    }))),
        }.Render();
    }
}
