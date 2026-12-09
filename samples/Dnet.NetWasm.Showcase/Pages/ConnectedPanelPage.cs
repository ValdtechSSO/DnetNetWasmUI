using System.Collections.Generic;
using Dnet.NetWasm.Components.Button;
using Dnet.NetWasm.Components.ConnectedPanel.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.ConnectedPanel.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Enums;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Services;
using Dnet.NetWasm.Showcase.Localization;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>/ConnectedPanel — port of samples/Dnet.Shared/Pages/ConnectedPanel.razor: a team filter anchored to its button.</summary>
public sealed class ConnectedPanelPage : Component
{
    private sealed record Contact(string Name, string Initials, string Team, string Location);

    private static readonly Contact[] Contacts =
    [
        new("Taylor Morgan", "TM", "Design", "London"),
        new("Alex Rivera", "AR", "Engineering", "Madrid"),
        new("Sam Chen", "SC", "Operations", "Berlin"),
    ];

    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var panels = Inject<IConnectedPanelService>();
        var department = new Signal<string>("All teams");
        var status = new Signal<string>("Showing every team");
        var open = new Signal<bool>(false);
        OverlayReference? reference = null;
        var disposed = false;

        var filtered = new Computed<IReadOnlyList<Contact>>(() =>
        {
            if (department.Value == "All teams") return Contacts;
            var list = new List<Contact>();
            foreach (var contact in Contacts)
            {
                if (contact.Team == department.Value) list.Add(contact);
            }

            return list;
        });

        IReadOnlyList<Contact> Filtered() => filtered.Value;

        // The panel is anchored to the icon inside the button, as the Blazor page's @ref on the <svg>.
        var trigger = SvgEl("svg", Class("bi bi-filter"), Attr("width", "24"), Attr("height", "24"), Attr("viewBox", "0 0 16 16"), Attr("fill", "currentColor"), Attr("aria-hidden", "true"),
            SvgEl("path", Attr("d", "M6 10.5a.5.5 0 0 1 .5-.5h3a.5.5 0 0 1 0 1h-3a.5.5 0 0 1-.5-.5zm-2-3a.5.5 0 0 1 .5-.5h7a.5.5 0 0 1 0 1h-7a.5.5 0 0 1-.5-.5zm-2-3a.5.5 0 0 1 .5-.5h11a.5.5 0 0 1 0 1h-11a.5.5 0 0 1-.5-.5z")));

        void FilterClosed(OverlayResult result)
        {
            if (reference is not null) reference.Close -= FilterClosed;
            reference = null;
            if (disposed) return;
            Scheduler.Batch(() =>
            {
                open.Value = false;
                if (result.CloseReason == CloseReason.Ok)
                {
                    department.Value = result.ComponentData?.ToString() ?? "All teams";
                    status.Value = department.Value == "All teams" ? "Showing every team" : "Showing the " + department.Value + " team";
                }
            });
        }

        void ToggleFilter()
        {
            if (reference?.IsAttached == true)
            {
                reference.Detach();
                return;
            }

            var current = department.Value;
            reference = panels.Open(r => new ContactFilterContent { Reference = r, Department = current }.Render(), trigger,
                new ConnectedPanelConfig { Width = "320px", Height = "auto", MaxWidth = "calc(100vw - 32px)", MaxHeight = "calc(100dvh - 32px)" });
            reference.Close += FilterClosed;
            open.Value = true;
        }

        void ResetFilter()
        {
            Scheduler.Batch(() =>
            {
                department.Value = "All teams";
                status.Value = "Filter reset · showing every team";
            });
        }

        OnCleanup(() =>
        {
            disposed = true;
            if (reference is null) return;
            reference.Close -= FilterClosed;
            reference.Dispose();
        });

        return new DemoPage
        {
            Id = "demo-connected-panel",
            Title = () => s["ConnectedPanel.ConnectedPanel"],
            Category = () => s["ConnectedPanel.ComponentsOverlays"],
            Description = () => s["ConnectedPanel.KeepAContextualActionCloseToTheControl"],
            Badge = () => s["ConnectedPanel.AnchoredOverlay"],
            ChildContent = new Slot(() => Div(Class("demo-grid"),
                new DemoCard
                {
                    Id = "connected-panel-basic", Title = () => s["ConnectedPanel.AFilterInTheRightPlace"], Eyebrow = () => s["ConnectedPanel.01ContactDirectory"], Description = () => s["ConnectedPanel.OpenTheFilterBesideItsTriggerAndChoose"],
                    ChildContent = new Slot(() => Div(Class("demo-stack"),
                        Div(Class("connected-toolbar"),
                            Div(Strong(s.T("ConnectedPanel.TeamDirectory")), Span(Text(() => s.Format("Common.0Contacts1", Filtered().Count, s.Text(department.Value))))),
                            Button(Id("connected-panel-trigger"), Class("connected-filter-button"), Type("button"), Html.OnClick(ToggleFilter),
                                Attr("aria-label", () => s["ConnectedPanel.FilterContacts"]), Attr("aria-haspopup", "dialog"), Attr("aria-expanded", () => open.Value ? "true" : "false"),
                                trigger)),
                        Div(Id("connected-panel-contacts"), Class("connected-contacts"),
                            Each(Filtered, contact => contact.Name, contact =>
                                Div(Class("connected-contact"),
                                    Span(Class("connected-avatar"), Attr("aria-hidden", "true"), contact.Initials),
                                    Div(Strong(contact.Name), Span(Text(() => s.Display(contact.Team)))),
                                    Small(Text(() => s.Display(contact.Location)))))),
                        Div(Class("demo-actions"),
                            new DnetButton
                            {
                                Variant = DnetButtonVariant.Outlined, OnClick = ResetFilter,
                                Attributes = [Id("connected-panel-reset"), Disabled(() => department.Value == "All teams")],
                                ChildContent = s.TS("ConnectedPanel.ResetFilter"),
                            }))),
                    Footer = new Slot(() => Div(Id("connected-panel-result"), Class("demo-value"), Attr("role", "status"),
                        Span(Class("demo-muted"), s.T("ConnectedPanel.ActiveFilter")), Strong(Text(() => s.Display(status.Value))))),
                },
                new DemoCard
                {
                    Id = "connected-panel-guide", Title = () => s["ConnectedPanel.ContextStaysInView"], Eyebrow = () => s["ConnectedPanel.02Interaction"], Description = () => s["ConnectedPanel.ConnectedPanelsWorkWellForFiltersQuickSettings"],
                    ChildContent = new Slot(() => Div(Class("demo-stack"),
                        Div(Class("demo-info"), Strong(s.T("ConnectedPanel.ConnectedToTheTrigger")), P(s.T("ConnectedPanel.ThePanelOpensAlongsideTheFilterButtonAnd"))),
                        Div(Class("demo-info"), Strong(s.T("ConnectedPanel.ApplyWithConfidence")), P(s.T("ConnectedPanel.ChooseATeamAndSelectApplyFilterCancel"))),
                        Div(Class("demo-info"), Strong(s.T("ConnectedPanel.EasyToLeave")), P(s.T("ConnectedPanel.ClickOutsideThePanelOrPressEscapeTo"))))),
                })),
        }.Render();
    }
}
