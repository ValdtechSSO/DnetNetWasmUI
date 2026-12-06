using Dnet.NetWasm.Components.DatePickerWeek;
using Dnet.NetWasm.Components.Overlay;
using Dnet.NetWasm.Components.Theme;
using NetWasm.UI.Dom;

namespace Dnet.NetWasm.UnitTests;

/// <summary>DnetThemeScope themes its content and the overlays opened from it (Dnet.Blazor's cascading DnetThemeScope).</summary>
public class ThemeScopeTests
{
    private sealed class Host(Func<Node> build) : Component
    {
        protected override Node Build() => Div(build(), new DnetOverlay { BaseZindex = 1100 });
    }

    [Fact]
    public void The_scope_themes_its_content_and_the_overlays_it_opens()
    {
        var theme = new Signal<string?>("dark");
        using var r = TestRenderer.Render(new Host(() => new DnetThemeScope
        {
            Theme = new(() => theme.Value), Class = "theming-preview",
            ChildContent = new Slot(() => new DnetDatePickerWeek().Render()),
        }.Render()), new Services().AddDnet());
        r.Viewport = new Rect(0, 0, 1280, 800);
        r.DispatchWindow(new DomEvent("resize"));
        Scheduler.Flush();

        var scope = r.Find(".theming-preview");
        Assert.Equal("dark", scope.GetAttribute("data-dnet-theme"));
        Assert.Single(scope.FindAll(".mat-select"));

        r.Click(r.Find(".mat-select"));
        Scheduler.Flush();
        var themed = r.FindAll("[data-dnet-theme]");
        Assert.Equal(2, themed.Count);
        Assert.Single(themed[1].FindAll(".cdk-overlay-pane"));
        Assert.Equal("dark", themed[1].GetAttribute("data-dnet-theme"));

        // The scope's theme is reactive; an overlay opened later takes the new one.
        r.Click(r.Find(".cdk-overlay-backdrop"));
        theme.Value = "liquid-glass";
        Scheduler.Flush();
        Assert.Equal("liquid-glass", scope.GetAttribute("data-dnet-theme"));
        r.Click(r.Find(".mat-select"));
        Scheduler.Flush();
        Assert.Equal("liquid-glass", r.FindAll("[data-dnet-theme]")[1].GetAttribute("data-dnet-theme"));
    }
}
