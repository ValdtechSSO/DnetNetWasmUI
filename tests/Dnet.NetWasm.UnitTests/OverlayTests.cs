using Dnet.NetWasm.Components.Dialog;
using Dnet.NetWasm.Components.Dialog.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Dialog.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Enums;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Models;
using NetWasm.UI.Dom;

namespace Dnet.NetWasm.UnitTests;

public class OverlayTests
{
    private sealed class Page : Component
    {
        public IDialogService Dialogs = null!;
        public IOverlayService Overlays = null!;

        protected override Node Build()
        {
            Dialogs = Inject<IDialogService>();
            Overlays = Inject<IOverlayService>();
            return Div(Button(Id("trigger"), "Open"), new DnetOverlay { BaseZindex = 1100 });
        }
    }

    private static (TestRenderer R, Page P) Render()
    {
        var page = new Page();
        var r = TestRenderer.Render(page, new Services().AddDnet());
        r.Viewport = new Rect(0, 0, 1280, 800);
        r.DispatchWindow(new DomEvent("resize"));   // a desktop window, as the overlay container measures it
        return (r, page);
    }

    [Fact]
    public void A_dialog_renders_the_cdk_markup_with_backdrop_host_and_pane()
    {
        var (r, page) = Render();
        using var _ = r;
        Assert.Empty(r.FindAll(".cdk-overlay-container > *".Replace(" > ", " ")));

        var reference = page.Dialogs.Open(_ => P(Id("body"), "Hola"), new DialogConfig { Title = "Título", Width = "600px", Height = "auto" });
        Scheduler.Flush();

        var id = reference.GetOverlayReferenceId().ToString();
        var backdrop = r.Find("#cdk-overlay-backdrop-" + id);
        Assert.Equal("cdk-overlay-backdrop cdk-overlay-backdrop-showing cdk-overlay-dark-backdrop", backdrop.GetAttribute("class"));
        Assert.Equal("z-index: 1100", backdrop.GetAttribute("style"));
        var host = r.Find("#cdk-overlay-host-" + id);
        Assert.Equal("cdk-global-overlay-wrapper", host.GetAttribute("class"));
        Assert.Equal("justify-content:center;align-items:center;z-index:1101;", host.GetAttribute("style"));
        var pane = r.Find("#cdk-overlay-pane-" + id);
        Assert.Equal("cdk-overlay-pane", pane.GetAttribute("class"));
        Assert.Equal("dialog", pane.GetAttribute("role"));
        Assert.Equal("true", pane.GetAttribute("aria-modal"));
        Assert.Equal("-1", pane.GetAttribute("tabindex"));
        Assert.Equal(id, pane.GetAttribute("data-dnet-overlay-id"));
        Assert.Equal("pointer-events:auto;position:static;visibility:visible;width:600px;height:auto;z-index:1102;", pane.GetAttribute("style"));
        Assert.Equal("Título", r.Find(".dnet-dialog-container .dnet-dialog-header h1.dnet-dialog-title").Text);
        Assert.Equal("Hola", r.Find(".dnet-dialog-content #body").Text);
        Assert.Single(r.FindAll("dnet-focus-trap[data-target=cdk-overlay-pane-" + id + "]"));
        Assert.Single(r.FindAll("dnet-scroll-block"));
    }

    [Fact]
    public void Escape_backdrop_and_close_icon_close_the_dialog_with_a_result()
    {
        var (r, page) = Render();
        using var _ = r;
        var results = new List<CloseReason>();

        page.Dialogs.Open(_ => P("A"), new DialogConfig()).Close += res => results.Add(res.CloseReason);
        Scheduler.Flush();
        r.DispatchDocument(new DomEvent("keydown", key: "Escape"));
        Assert.Empty(r.FindAll(".cdk-overlay-pane"));
        Assert.Empty(r.FindAll("dnet-scroll-block"));

        page.Dialogs.Open(_ => P("B"), new DialogConfig()).Close += res => results.Add(res.CloseReason);
        Scheduler.Flush();
        r.Click(r.Find(".cdk-overlay-backdrop"));
        Assert.Empty(r.FindAll(".cdk-overlay-pane"));

        page.Dialogs.Open(_ => P("C"), new DialogConfig()).Close += res => results.Add(res.CloseReason);
        Scheduler.Flush();
        r.Click(r.Find(".dnet-dialog-icon-wrapper"));
        Assert.Empty(r.FindAll(".cdk-overlay-pane"));
        Assert.Equal([CloseReason.Cancel, CloseReason.Cancel, CloseReason.Cancel], results);
    }

    [Fact]
    public void Disabled_backdrop_click_and_escape_and_content_closing_itself()
    {
        var (r, page) = Render();
        using var _ = r;
        CloseReason? reason = null;
        var reference = page.Dialogs.Open(reference => Button(Id("ok"), OnClick(() => reference.Detach(CloseReason.Ok)), "OK"),
            new DialogConfig { DisableBackdropClick = true, CloseOnEscape = false });
        reference.Close += res => reason = res.CloseReason;
        Scheduler.Flush();

        r.Click(r.Find(".cdk-overlay-backdrop"));
        r.DispatchDocument(new DomEvent("keydown", key: "Escape"));
        Assert.Single(r.FindAll(".cdk-overlay-pane"));
        r.Click(r.Find("#ok"));
        Assert.Empty(r.FindAll(".cdk-overlay-pane"));
        Assert.Equal(CloseReason.Ok, reason);
        Assert.False(reference.IsAttached);
    }

    [Fact]
    public void Stacked_overlays_take_consecutive_z_indexes_and_escape_closes_the_topmost()
    {
        var (r, page) = Render();
        using var _ = r;
        var first = page.Dialogs.Open(_ => P("1"), new DialogConfig());
        var second = page.Dialogs.Open(_ => P("2"), new DialogConfig());
        Scheduler.Flush();

        Assert.Equal("opacity: 0; z-index: 1103", r.Find("#cdk-overlay-backdrop-" + second.GetOverlayReferenceId()).GetAttribute("style"));
        Assert.Contains("z-index:1104;", r.Find("#cdk-overlay-host-" + second.GetOverlayReferenceId()).GetAttribute("style"));
        r.DispatchDocument(new DomEvent("keydown", key: "Escape"));
        Assert.True(first.IsAttached);
        Assert.False(second.IsAttached);
    }

    [Fact]
    public void Connected_overlays_are_placed_next_to_their_origin()
    {
        var config = new OverlayConfig
        {
            PositionStrategy = PositionStrategy.FlexibleConnectedTo,
            HostZindex = 1101,
            PanelZindex = 1102,
            FlexibleConnectedPositionStrategyBuilder = new FlexibleConnectedPositionStrategyBuilder().WithPositions(
            [
                new() { OriginX = HorizontalConnectionPos.Start, OriginY = VerticalConnectionPos.Bottom, OverlayX = HorizontalConnectionPos.Start, OverlayY = VerticalConnectionPos.Top, PanelClass = ["below"] },
                new() { OriginX = HorizontalConnectionPos.Start, OriginY = VerticalConnectionPos.Top, OverlayX = HorizontalConnectionPos.Start, OverlayY = VerticalConnectionPos.Bottom, PanelClass = ["above"] },
            ]),
        };
        var container = new Rect(0, 0, 1000, 800);

        var below = ConnectedLayout.Compute(config, new ClientRect { Left = 100, Top = 100, Width = 80, Height = 30, Right = 180, Bottom = 130 }, new Rect(0, 0, 200, 150), container);
        Assert.Equal("below", below.PanelClasses);
        Assert.Equal("top:130px;left:100px;pointer-events:auto;visibility:visible;min-width:80px;z-index:1102;", below.PaneStyle);
        Assert.Equal("top:0px;left:0px;width:100%;height:100%;z-index:1101;", below.HostStyle);

        var above = ConnectedLayout.Compute(config, new ClientRect { Left = 100, Top = 700, Width = 80, Height = 30, Right = 180, Bottom = 730 }, new Rect(0, 0, 200, 150), container);
        Assert.Equal("above", above.PanelClasses);
        Assert.StartsWith("bottom:100px;left:100px;", above.PaneStyle);

        config.FlexibleConnectedPositionStrategyBuilder.WithFlexibleDimensions();
        var flexible = ConnectedLayout.Compute(config, new ClientRect { Left = 100, Top = 100, Width = 80, Height = 30, Right = 180, Bottom = 130 }, new Rect(0, 0, 200, 150), container);
        Assert.StartsWith("position:static;", flexible.PaneStyle);
        Assert.Equal("height:670px;top:130px;bottom:0px;width:900px;left:100px;right:0px;z-index:1101;align-items:flex-start;justify-content:flex-start;", flexible.HostStyle);
    }

    [Fact]
    public void Outside_pointer_closes_the_topmost_overlay_that_asks_for_it()
    {
        var (r, page) = Render();
        using var _ = r;
        var reference = page.Overlays.Attach(_ => Div(Id("menu"), "Menu"), new OverlayConfig { HasBackdrop = false, CloseOnOutsidePointer = true });
        Scheduler.Flush();
        r.SetRect(r.Find(".cdk-overlay-pane"), new Rect(100, 100, 200, 100));

        r.DispatchDocument(new DomEvent("pointerdown", clientX: 150, clientY: 150));
        Assert.True(reference.IsAttached);
        r.DispatchDocument(new DomEvent("pointerdown", clientX: 10, clientY: 10));
        Assert.False(reference.IsAttached);
    }

    [Fact]
    public void Mobile_windows_center_panels_and_add_the_mobile_class()
    {
        var (r, page) = Render();
        using var _ = r;
        r.Viewport = new Rect(0, 0, 500, 800);
        r.DispatchWindow(new DomEvent("resize"));
        page.Dialogs.Open(_ => P("m"), new DialogConfig());
        Scheduler.Flush();
        var pane = r.Find(".cdk-overlay-pane");
        Assert.Equal("cdk-overlay-pane dnet-dialog-mobile", pane.GetAttribute("class"));
        Assert.Contains("width:95%;height:65dvh;", pane.GetAttribute("style"));
    }

    [Fact]
    public void Granular_overlay_registration_resolves_lazily_and_shares_one_overlay_service()
    {
        var page = new Page();
        using var r = TestRenderer.Render(page, new Services().AddDnetOverlays());
        var reference = page.Dialogs.Open(_ => P(Id("lazy-body"), "Lazy"), new DialogConfig { Title = "Lazy" });
        Scheduler.Flush();
        Assert.True(reference.IsAttached);
        Assert.Equal("Lazy", r.Find("#lazy-body").Text);
    }
}
