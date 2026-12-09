using Dnet.NetWasm.Components.Overlay.Infrastructure.Enums;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Services;
using Dnet.NetWasm.Components.Tooltip.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Tooltip.Infrastructure.Models;
using Dnet.NetWasm.Showcase.Localization;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>/Tooltip — port of samples/Dnet.Shared/Pages/Tooltip.razor: immediate, delayed and custom-content tooltips.</summary>
public sealed class TooltipPage : Component
{
    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var tooltips = Inject<ITooltipService>();
        var references = new OverlayReference?[3];
        var hovered = new bool[3];
        var focused = new bool[3];
        var targets = new Element[3];
        var disposed = false;

        void CloseTooltip(int index)
        {
            var reference = references[index];
            references[index] = null;
            if (reference is not null) tooltips.Close(new OverlayResult { OverlayReferenceId = reference.GetOverlayReferenceId() });
        }

        void UpdateTooltip(int index)
        {
            if (disposed) return;
            if (!hovered[index] && !focused[index])
            {
                CloseTooltip(index);
                return;
            }

            var config = new TooltipConfig { MaxWidth = "280px", ShowDelay = index switch { 1 => 500, 2 => 300, _ => 0 } };
            OverlayReference reference;
            if (index == 2)
            {
                reference = tooltips.Show(config, () => TestTooltipContent.Render(s, "Taylor Morgan"), targets[index]);
            }
            else
            {
                // SampleTooltipText: a span with the message translated by the sample catalog.
                var text = index == 0 ? "Helpful context, right where you need it." : "A little patience reveals this extra detail.";
                reference = tooltips.Show(config, () => Span(Text(() => s.Text(text))), targets[index]);
            }

            references[index] = reference;
            reference.Detached += _ =>
            {
                if (ReferenceEquals(references[index], reference)) references[index] = null;
            };
        }

        Element Trigger(int index, string id, params Content[] content)
        {
            var trigger = Button(Id(id), Class("tooltip-trigger"), Type("button"),
                On("mouseenter", () => { hovered[index] = true; UpdateTooltip(index); }),
                On("mouseleave", () => { hovered[index] = false; UpdateTooltip(index); }),
                On("focus", () => { focused[index] = true; UpdateTooltip(index); }),
                On("blur", () => { focused[index] = false; UpdateTooltip(index); }),
                OnKeyDown(e => { if (e.Key == "Escape") CloseTooltip(index); }),
                Spread(content));
            targets[index] = trigger;
            return trigger;
        }

        OnCleanup(() =>
        {
            disposed = true;
            for (var index = 0; index < references.Length; index++) CloseTooltip(index);
        });

        static Node Icon(string path, bool circle = true) =>
            SvgEl("svg", Attr("width", "20"), Attr("height", "20"), Attr("viewBox", "0 0 24 24"), Attr("fill", "none"), Attr("stroke", "currentColor"), Attr("stroke-width", "1.6"), Attr("aria-hidden", "true"),
                circle ? SvgEl("circle", Attr("cx", "12"), Attr("cy", "12"), Attr("r", "9")) : Spread(),
                SvgEl("path", Attr("d", path)));

        return new DemoPage
        {
            Id = "demo-tooltip",
            Title = () => s["Tooltip.Tooltip"],
            Category = () => s["Toast.ComponentsFeedback"],
            Description = () => s["Tooltip.OfferALittleMoreContextAtJustThe"],
            Badge = () => s["Tooltip.PointerKeyboard"],
            ChildContent = new Slot(() => new Content[]
            {
                Div(Class("demo-grid-three"),
                    new DemoCard
                    {
                        Id = "tooltip-basic", Title = () => s["Tooltip.AUsefulHint"], Eyebrow = () => s["Tooltip.01Immediate"], Description = () => s["Tooltip.ShortHelpfulContextThatAppearsAsSoonAs"],
                        ChildContent = new Slot(() => Div(Class("tooltip-stage demo-preview"),
                            Trigger(0, "tooltip-basic-trigger", Icon("M12 11v6M12 7v1"), Span(s.T("Tooltip.ShowTooltip"))))),
                        Footer = s.TS("Tooltip.AppearsImmediatelyNoDelay"),
                    },
                    new DemoCard
                    {
                        Id = "tooltip-delay", Title = () => s["Tooltip.GiveItAMoment"], Eyebrow = () => s["Tooltip.02Delayed"], Description = () => s["Tooltip.ABriefPauseKeepsHintsFromAppearingAs"],
                        ChildContent = new Slot(() => Div(Class("tooltip-stage demo-preview"),
                            Trigger(1, "tooltip-delay-trigger", Icon("M12 7v5l3 2"), Span(s.T("Tooltip.ShowTooltipWithDelay"))))),
                        Footer = s.TS("Tooltip.Waits500msLeavingCancelsTheHint"),
                    },
                    new DemoCard
                    {
                        Id = "tooltip-component", Title = () => s["Tooltip.ARicherIntroduction"], Eyebrow = () => s["Tooltip.03CustomContent"], Description = () => s["Tooltip.UseASmallComponentWhenANameNeeds"],
                        ChildContent = new Slot(() => Div(Class("tooltip-stage demo-preview"),
                            Trigger(2, "tooltip-component-trigger", Span(Class("tooltip-trigger-avatar"), Attr("aria-hidden", "true"), s.T("Dialog.TM")), Span(s.T("Tooltip.ShowTooltipWithComponent"))))),
                        Footer = s.TS("Tooltip.CustomContentA300msPause"),
                    }),
                Div(Class("tooltip-keyboard-note"),
                    SvgEl("svg", Attr("width", "20"), Attr("height", "20"), Attr("viewBox", "0 0 24 24"), Attr("fill", "none"), Attr("stroke", "currentColor"), Attr("stroke-width", "1.5"), Attr("aria-hidden", "true"), Attr("focusable", "false"), Style("flex-shrink:0"),
                        SvgEl("rect", Attr("x", "2"), Attr("y", "5"), Attr("width", "20"), Attr("height", "14"), Attr("rx", "2")),
                        SvgEl("path", Attr("d", "M6 9h2m3 0h2m3 0h2M6 12h2m3 0h2m3 0h2M7 15h10"))),
                    P(Strong(s.T("Tooltip.TryItWithYourKeyboard")), " ", s.T("Tooltip.TabToAnyExampleToRevealItsHint"))),
            }),
        }.Render();
    }
}
