using Dnet.NetWasm.Components.Overlay;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Services;
using Dnet.NetWasm.Components.Tooltip.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Tooltip.Infrastructure.Models;
using NetWasm.UI.Dom;

namespace Dnet.NetWasm.UnitTests;

public class TooltipTests
{
    private sealed class Page : Component
    {
        public ITooltipService Tooltips = null!;
        public Element Trigger = null!;
        public OverlayReference? Last;
        public TooltipConfig Config = new() { Text = "Ayuda" };

        protected override Node Build()
        {
            Tooltips = Inject<ITooltipService>();
            Trigger = Button(Id("trigger"),
                On("mouseenter", () => Last = Tooltips.Show(Config, Trigger)),
                On("mouseleave", () => { if (Last is not null) Tooltips.Close(new OverlayResult { OverlayReferenceId = Last.GetOverlayReferenceId() }); }),
                "?");
            return Div(Trigger, new DnetOverlay { BaseZindex = 1100 });
        }
    }

    // Closes the tooltips (and cancels their show/hide timers) before releasing the renderer.
    private sealed class Cleanup(TestRenderer r, Page page) : IDisposable
    {
        public void Dispose()
        {
            page.Tooltips.CloseAll();
            r.Dispose();
        }
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            await Task.Delay(10);
            Scheduler.Flush();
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
    public void Shows_a_connected_tooltip_described_by_the_trigger_and_reuses_it()
    {
        var (r, page) = Render();
        using var _ = new Cleanup(r, page);
        r.SetRect(r.Find("#trigger"), new Rect(600, 400, 40, 30));
        r.Dispatch(r.Find("#trigger"), new DomEvent("mouseenter"));
        var first = page.Last!;
        r.Dispatch(r.Find("#trigger"), new DomEvent("mouseenter"));
        Assert.Same(first, page.Last);
        Scheduler.Flush();

        var id = first.GetOverlayReferenceId();
        Assert.Empty(r.FindAll(".cdk-overlay-backdrop"));
        var pane = r.Find(".cdk-overlay-pane");
        r.SetRect(pane, new Rect(0, 0, 120, 30));   // laid out: placed, and the host takes its class
        Assert.Equal("cdk-overlay-connected-position-bounding-box", r.Find(".cdk-overlay-container > div".Replace(" > ", " ")).GetAttribute("class"));
        Assert.StartsWith("cdk-overlay-pane dnet-tooltip-panel", pane.GetAttribute("class"));
        Assert.Equal("tooltip", pane.GetAttribute("role"));
        Assert.False(pane.HasAttribute("tabindex"));   // never takes focus
        var tooltip = r.Find("div.dnet-tooltip");
        Assert.Equal("dnet-tooltip-" + id, tooltip.GetAttribute("id"));
        Assert.Equal("tooltip", tooltip.GetAttribute("role"));
        Assert.Equal("Ayuda", r.Find(".dnet-tooltip-content").Text);
        Assert.Equal("dnet-tooltip-" + id, r.Find("#trigger").GetAttribute("aria-describedby"));

        r.Dispatch(r.Find("#trigger"), new DomEvent("mouseleave"));
        Assert.Empty(r.FindAll(".cdk-overlay-pane"));
        Assert.False(r.Find("#trigger").HasAttribute("aria-describedby"));
    }

    [Fact]
    public void Placement_prefers_the_left_and_falls_back_when_it_does_not_fit()
    {
        var config = new OverlayConfig
        {
            PositionStrategy = Components.Overlay.Infrastructure.Enums.PositionStrategy.FlexibleConnectedTo,
            FlexibleConnectedPositionStrategyBuilder = new FlexibleConnectedPositionStrategyBuilder().WithViewportMargin(8).WithPositions(
            [
                new() { OriginX = Components.Overlay.Infrastructure.Enums.HorizontalConnectionPos.Start, OriginY = Components.Overlay.Infrastructure.Enums.VerticalConnectionPos.Center, OverlayX = Components.Overlay.Infrastructure.Enums.HorizontalConnectionPos.End, OverlayY = Components.Overlay.Infrastructure.Enums.VerticalConnectionPos.Center, OffsetX = -8, PanelClass = ["dnet-tooltip-left"] },
                new() { OriginX = Components.Overlay.Infrastructure.Enums.HorizontalConnectionPos.End, OriginY = Components.Overlay.Infrastructure.Enums.VerticalConnectionPos.Center, OverlayX = Components.Overlay.Infrastructure.Enums.HorizontalConnectionPos.Start, OverlayY = Components.Overlay.Infrastructure.Enums.VerticalConnectionPos.Center, OffsetX = 8, PanelClass = ["dnet-tooltip-right"] },
            ]),
        };
        var pane = new Rect(0, 0, 120, 30);
        var container = new Rect(0, 0, 1000, 800);
        Assert.Equal("dnet-tooltip-left", ConnectedLayout.Compute(config, new ClientRect { Left = 500, Top = 400, Width = 40, Height = 30, Right = 540, Bottom = 430 }, pane, container).PanelClasses);
        var right = ConnectedLayout.Compute(config, new ClientRect { Left = 20, Top = 400, Width = 40, Height = 30, Right = 60, Bottom = 430 }, pane, container);
        Assert.Equal("dnet-tooltip-right", right.PanelClasses);
        Assert.StartsWith("top:400px;left:68px;", right.PaneStyle);
    }

    [Fact]
    public void Show_delay_returns_a_placeholder_that_close_cancels_and_hide_delay_waits() => SingleThread.Run(async () =>
    {
        var (r, page) = Render();
        using var _ = new Cleanup(r, page);
        page.Config = new TooltipConfig { Text = "Tarde", ShowDelay = 40, HideDelay = 40 };

        r.Dispatch(r.Find("#trigger"), new DomEvent("mouseenter"));
        Assert.True(page.Last!.GetOverlayReferenceId() < 0);
        r.Dispatch(r.Find("#trigger"), new DomEvent("mouseleave"));
        await Task.Delay(150);   // well past the show delay: the cancelled placeholder never opens
        Scheduler.Flush();
        Assert.Empty(r.FindAll(".cdk-overlay-pane"));

        r.Dispatch(r.Find("#trigger"), new DomEvent("mouseenter"));
        Assert.Empty(r.FindAll(".dnet-tooltip"));
        await Until(() => r.FindAll(".dnet-tooltip").Count > 0);
        Assert.Single(r.FindAll(".dnet-tooltip"));
        r.Dispatch(r.Find("#trigger"), new DomEvent("mouseleave"));
        Assert.Single(r.FindAll(".dnet-tooltip"));   // the hide delay keeps it for a moment
        await Until(() => r.FindAll(".dnet-tooltip").Count == 0);
        Assert.Empty(r.FindAll(".dnet-tooltip"));
    });

    [Fact]
    public void Outside_pointer_and_CloseAll_hide_tooltips_and_styles_are_applied()
    {
        var (r, page) = Render();
        using var _ = new Cleanup(r, page);
        page.Config = new TooltipConfig { Text = "Color", TooltipColor = "navy", TooltipForeground = "white", MaxWidth = "200px", TooltipClass = "mine" };
        r.Dispatch(r.Find("#trigger"), new DomEvent("mouseenter"));
        Scheduler.Flush();
        Assert.Equal("dnet-tooltip mine", r.Find("div.dnet-tooltip").GetAttribute("class"));
        Assert.Equal("max-width:200px;background:navy;color:white;", r.Find("div.dnet-tooltip").GetAttribute("style"));
        r.DispatchDocument(new DomEvent("pointerdown", clientX: 1, clientY: 1));
        Assert.Empty(r.FindAll(".dnet-tooltip"));

        r.Dispatch(r.Find("#trigger"), new DomEvent("mouseenter"));
        Scheduler.Flush();
        Assert.Single(r.FindAll(".dnet-tooltip"));   // the trigger shows a new tooltip after an outside close
        page.Tooltips.CloseAll();
        Assert.Empty(r.FindAll(".dnet-tooltip"));
    }
}
