using Dnet.NetWasm.Components.Badge;
using Dnet.NetWasm.Components.SlideToggle;
using Dnet.NetWasm.Showcase.Localization;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>/Badge — port of samples/Dnet.Shared/Pages/Badge.razor.</summary>
public sealed class BadgePage : Component
{
    private static readonly (string Label, DnetBadgePosition Position)[] Positions =
    [
        ("Above before", DnetBadgePosition.AboveBefore),
        ("Above after", DnetBadgePosition.AboveAfter),
        ("Below before", DnetBadgePosition.BelowBefore),
        ("Below after", DnetBadgePosition.BelowAfter),
    ];

    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var notifications = new Signal<int>(5);
        var hidden = new Signal<bool>(false);
        var overlap = new Signal<bool>(true);

        var positions = new Content[Positions.Length];
        for (var i = 0; i < Positions.Length; i++)
        {
            var item = Positions[i];
            positions[i] = Div(Class("badge-position-item"),
                new DnetBadge { Content = new("1"), Position = item.Position, Overlap = overlap, ChildContent = new Slot(() => Span(Class("badge-position-anchor"))) },
                Span(Text(() => s.Display(item.Label))));
        }

        return Div(Class("container-fluid badge-page"),
            Div(Class("d-flex dnet-m-l-30 dnet-m-t-20"), Span(Class("dnet-m-r-10 dnet-app-comp-name"), Text(() => s["Badge.Badge"]))),
            Div(Class("badge-demo-grid dnet-m-l-30 dnet-m-t-30"),
                Section(Class("badge-demo-section"), Id("badge-content-state"),
                    H2(Text(() => s["Badge.ContentAndState"])),
                    P(Text(() => s["Badge.UseAShortNumberOrLabelGiveMeaningful"])),
                    Div(Class("badge-demo-row"),
                        new DnetBadge
                        {
                            Content = new(() => notifications.Value),
                            Description = new(() => s.Format("Common.0UnreadMessages", notifications.Value)),
                            Attributes = [Id("badge-messages")],
                            ChildContent = new Slot(() => Button(Class("badge-icon-button"), Type("button"), Attr("aria-label", () => s["Badge.OpenMessages"]),
                                SvgEl("svg", Attr("viewBox", "0 0 24 24"), Attr("aria-hidden", "true"),
                                    SvgEl("path", Attr("d", "M20 4H4a2 2 0 0 0-2 2v12a2 2 0 0 0 2 2h16a2 2 0 0 0 2-2V6a2 2 0 0 0-2-2Zm0 4-8 5-8-5V6l8 5 8-5v2Z"))))),
                        },
                        new DnetBadge { Content = new("NEW"), Color = DnetBadgeColor.Success, Description = new(() => s["Badge.NewFeature"]), ChildContent = new Slot(() => Span(Class("badge-demo-label"), Text(() => s["Badge.Reports"]))) },
                        new DnetBadge { Content = new("!"), Color = DnetBadgeColor.Danger, Description = new(() => s["Badge.ActionRequired"]), ChildContent = new Slot(() => Span(Class("badge-demo-label"), Text(() => s["Expansion.Billing"]))) }),
                    Div(Class("badge-demo-controls"),
                        Button(Id("badge-decrement"), Type("button"), OnClick(() => notifications.Value = notifications.Value > 0 ? notifications.Value - 1 : 0), "−"),
                        Span(Id("badge-count"), Text(() => s.Format("Common.Notifications0", notifications.Value))),
                        Button(Id("badge-increment"), Type("button"), OnClick(() => notifications.Value++), "+"),
                        new DnetSlideToggle { Value = hidden, Attributes = [Id("badge-hidden-toggle")], ChildContent = new Slot(() => Text(() => s["Badge.Hidden"])) }),
                    new DnetBadge { Content = new(() => notifications.Value), Hidden = hidden, Description = new(() => s["Badge.OptionalCounter"]), Attributes = [Id("badge-controlled")], ChildContent = new Slot(() => Span(Class("badge-demo-label"), Text(() => s["Badge.ControlledBadge"]))) }),
                Section(Class("badge-demo-section"), Id("badge-sizes"),
                    H2(Text(() => s["Badge.SizesAndColors"])),
                    Div(Class("badge-demo-row badge-demo-row-spacious"),
                        new DnetBadge { Content = new("3"), Size = DnetBadgeSize.Small, ChildContent = new Slot(() => Span(Class("badge-swatch"), Text(() => s["Badge.Small"]))) },
                        new DnetBadge { Content = new("12"), Color = DnetBadgeColor.Neutral, ChildContent = new Slot(() => Span(Class("badge-swatch"), Text(() => s["Badge.Medium"]))) },
                        new DnetBadge { Content = new("99+"), Size = DnetBadgeSize.Large, Color = DnetBadgeColor.Warning, ChildContent = new Slot(() => Span(Class("badge-swatch"), Text(() => s["Badge.Large"]))) },
                        new DnetBadge { Content = new("8"), Color = DnetBadgeColor.Danger, Disabled = true, ChildContent = new Slot(() => Span(Class("badge-swatch"), Text(() => s["Slider.Disabled"]))) })),
                Section(Class("badge-demo-section"), Id("badge-positions"),
                    H2(Text(() => s["Badge.Positions"])),
                    Div(Class("badge-position-grid"), Spread(positions)),
                    new DnetSlideToggle { Value = overlap, Attributes = [Id("badge-overlap-toggle")], ChildContent = new Slot(() => Text(() => s["Badge.Overlap"])) }),
                Section(Class("badge-demo-section"), Id("badge-direction"),
                    H2(Text(() => s["Badge.LogicalDirection"])),
                    P(Text(() => s["Badge.TheSame"]), " ", Code(Text(() => s["Badge.After"])), " ", Text(() => s["Badge.PositionFollowsTheDocumentDirection"])),
                    Div(Class("badge-demo-row badge-demo-row-spacious"),
                        Div(Class("badge-direction-example"), Attr("dir", "ltr"),
                            Span(Text(() => s["Badge.LTR"])),
                            new DnetBadge { Content = new("2"), Position = DnetBadgePosition.After, ChildContent = new Slot(() => Span(Class("badge-position-anchor"))) }),
                        Div(Class("badge-direction-example"), Attr("dir", "rtl"),
                            Span(Text(() => s["Slider.RTL"])),
                            new DnetBadge { Content = new("2"), Position = DnetBadgePosition.After, ChildContent = new Slot(() => Span(Class("badge-position-anchor"))) })))));
    }
}
