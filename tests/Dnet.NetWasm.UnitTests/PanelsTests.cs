using Dnet.NetWasm.Components.ConnectedPanel.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.ConnectedPanel.Infrastructure.Models;
using Dnet.NetWasm.Components.FloatingPanel.Infrastructure.Enums;
using Dnet.NetWasm.Components.FloatingPanel.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.FloatingPanel.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay;
using NetWasm.UI.Dom;

namespace Dnet.NetWasm.UnitTests;

public class PanelsTests
{
    private sealed class Page : Component
    {
        public IConnectedPanelService Connected = null!;
        public IFloatingPanelService Floating = null!;
        public Element Trigger = null!;

        protected override Node Build()
        {
            Connected = Inject<IConnectedPanelService>();
            Floating = Inject<IFloatingPanelService>();
            Trigger = Button(Id("menu"), "Menu");
            return Div(Trigger, new DnetOverlay { BaseZindex = 1100 });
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
    public void Connected_panel_toggles_below_its_trigger_with_a_transparent_backdrop()
    {
        var (r, page) = Render();
        using var _ = r;
        var opened = page.Connected.ToggleMenu(_ => P(Id("items"), "Items"), page.Trigger, new ConnectedPanelConfig { ConnectedPanelClasses = "mine", Width = "240px", Height = "auto" });
        Scheduler.Flush();

        Assert.NotNull(opened);
        Assert.Equal("cdk-overlay-backdrop cdk-overlay-backdrop-showing cdk-overlay-transparent-backdrop", r.Find(".cdk-overlay-backdrop").GetAttribute("class"));
        // As in Dnet.Blazor, the host gets its bounding-box class once the pane has been measured and placed.
        Assert.False(r.FindAll(".cdk-overlay-container div")[1].HasAttribute("class"));
        r.SetRect(r.Find(".cdk-overlay-pane"), new Rect(0, 0, 240, 120));
        Assert.Equal("cdk-overlay-connected-position-bounding-box", r.FindAll(".cdk-overlay-container div")[1].GetAttribute("class"));
        Assert.Equal("dnet-connected-panel-container mine", r.Find(".cdk-overlay-pane > div".Replace(" > ", " ")).GetAttribute("class"));
        Assert.Single(r.FindAll(".dnet-connected-panel-container #items"));

        Assert.Null(page.Connected.ToggleMenu(_ => P("x"), page.Trigger));
        Assert.Empty(r.FindAll(".cdk-overlay-pane"));
        Assert.NotNull(page.Connected.ToggleMenu(_ => P("again"), page.Trigger));
        Scheduler.Flush();
        r.DispatchDocument(new DomEvent("keydown", key: "Escape"));
        Assert.Empty(r.FindAll(".cdk-overlay-pane"));
        Assert.NotNull(page.Connected.ToggleMenu(_ => P("after escape"), page.Trigger));
    }

    [Fact]
    public void A_connected_pane_stays_hidden_until_it_is_laid_out_then_takes_its_position()
    {
        var (r, page) = Render();
        using var _ = r;
        r.SetRect(r.Find("#menu"), new Rect(100, 100, 80, 30));
        page.Connected.Open(_ => P("Items"), page.Trigger, new ConnectedPanelConfig { Width = "240px", Height = "auto" });
        Scheduler.Flush();

        // Measured before it is laid out (0×0): no position is guessed from that, and nothing shows.
        var pane = r.Find(".cdk-overlay-pane");
        Assert.Equal("visibility:hidden;", pane.GetAttribute("style"));

        // The resize observer reports its real size: placed below the trigger and shown.
        r.SetRect(pane, new Rect(0, 0, 240, 120));
        Assert.StartsWith("top:130px;left:100px;pointer-events:auto;visibility:visible;", pane.GetAttribute("style"));
    }

    [Fact]
    public void Floating_panel_is_placed_against_an_edge_and_can_replace_its_content()
    {
        var (r, page) = Render();
        using var _ = r;
        var reference = page.Floating.Show(_ => P(Id("first"), "1"), new FloatingPanelConfig
        {
            Postion = FloatingPanelPostion.TopRight, OffsetTop = 10, OffsetRight = 20, Margin = 5, Width = 320, Height = 400, FloatingPanelClass = "drawer",
            HasBackdrop = false, Role = "region", AriaLabel = "Filtros",
        });
        Scheduler.Flush();

        var pane = r.Find(".cdk-overlay-pane");
        Assert.Contains("margin-top:15px;margin-right:20px;width:320px;height:400px;", pane.GetAttribute("style"));
        Assert.Equal("region", pane.GetAttribute("role"));
        Assert.Equal("Filtros", pane.GetAttribute("aria-label"));
        Assert.Contains("justify-content:flex-end;align-items:flex-start;", r.Find(".cdk-global-overlay-wrapper").GetAttribute("style"));
        Assert.Equal("dnet-floating-panel-container drawer", r.Find(".dnet-floating-panel-container").GetAttribute("class"));
        Assert.Single(r.FindAll("dnet-scroll-block"));

        Assert.True(reference.UpdateContent(_ => P(Id("second"), "2")));
        Assert.Empty(r.FindAll("#first"));
        Assert.Single(r.FindAll("#second"));

        r.DispatchDocument(new DomEvent("pointerdown", clientX: 5, clientY: 5));
        Assert.False(reference.IsAttached);
        Assert.False(reference.UpdateContent(_ => P("closed")));
    }
}
