using Dnet.NetWasm.Components.Tabs;
using Dnet.NetWasm.Components.Tabs.Infrastructure.Models;
using NetWasm.UI.Dom;

namespace Dnet.NetWasm.UnitTests;

public class TabsTests
{
    private static DnetTabGroup Group(Action<TabClikedEventData>? clicked = null, Prop<int>? selected = null, Signal<bool>? hideThird = null) => new()
    {
        OnTabClicked = clicked,
        SelectedTabId = selected ?? 0,
        ChildContent = new Slot(() => Spread(
            new DnetTab { Label = "Uno", ChildContent = new Slot(() => Input(Id("in1"))) },
            new DnetTab { Label = "Dos", Disabled = true, ChildContent = new Slot(() => P("dos")) },
            new DnetTab { Label = "Tres", IsHidden = hideThird is null ? false : new Prop<bool>(() => hideThird.Value), ChildContent = new Slot(() => P(Id("p3"), "tres")) },
            new DnetTab { Label = "Cuatro", Order = -1, ChildContent = new Slot(() => P("cuatro")) })),
    };

    [Fact]
    public void Renders_the_material_markup_ordered_with_the_first_tab_selected()
    {
        using var r = TestRenderer.Render(Group());

        var labels = r.FindAll(".mat-tab-labels .mat-tab-label");
        Assert.Equal(["Cuatro", "Uno", "Dos", "Tres"], labels.Select(l => l.Text).ToArray());
        var first = r.Find("#dnet-tab-1");
        Assert.Equal("mat-tab-label mat-focus-indicator mat-tab-label-active", first.GetAttribute("class"));
        Assert.Equal("tab", first.GetAttribute("role"));
        Assert.Equal("true", first.GetAttribute("aria-selected"));
        Assert.Equal("dnet-tab-panel-1", first.GetAttribute("aria-controls"));
        Assert.Equal("0", first.GetAttribute("tabindex"));
        Assert.Equal("mat-tab-label mat-focus-indicator mat-tab-disabled", r.Find("#dnet-tab-2").GetAttribute("class"));
        Assert.Equal("true", r.Find("#dnet-tab-2").GetAttribute("aria-disabled"));
        Assert.Equal("-1", r.Find("#dnet-tab-2").GetAttribute("tabindex"));

        var panel = r.Find(".mat-tab-body-wrapper");
        Assert.Equal("dnet-tab-panel-1", panel.GetAttribute("id"));
        Assert.Equal("dnet-tab-1", panel.GetAttribute("aria-labelledby"));
        Assert.Single(r.FindAll(".mat-tab-body-wrapper .mat-tab-body-content #in1"));
        Assert.Equal("border-bottom:none", r.Find(".mat-tab-header").GetAttribute("style"));
        Assert.True(r.Find(".mat-tab-header-pagination-before").HasAttribute("disabled"));
        Assert.Single(r.FindAll(".mat-tab-list mat-ink-bar"));
    }

    [Fact]
    public void Clicking_selects_reports_and_replaces_the_content()
    {
        var clicks = new List<int>();
        using var r = TestRenderer.Render(Group(e => clicks.Add(e.TabId)));

        r.Click(r.Find("#dnet-tab-3"));
        r.Click(r.Find("#dnet-tab-2"));   // disabled

        Assert.Equal([3], clicks);
        Assert.Equal("true", r.Find("#dnet-tab-3").GetAttribute("aria-selected"));
        Assert.Equal("false", r.Find("#dnet-tab-1").GetAttribute("aria-selected"));
        Assert.Equal("dnet-tab-panel-3", r.Find(".mat-tab-body-wrapper").GetAttribute("id"));
        Assert.Empty(r.FindAll("#in1"));
        Assert.Single(r.FindAll("#p3"));
    }

    [Fact]
    public void Arrow_home_end_skip_disabled_and_hidden_tabs_and_move_focus()
    {
        var hide = new Signal<bool>(false);
        using var r = TestRenderer.Render(Group(hideThird: hide));

        r.KeyDown(r.Find("#dnet-tab-1"), "ArrowRight");   // order: Cuatro(4), Uno(1), Dos(2, disabled), Tres(3)
        Assert.Equal("true", r.Find("#dnet-tab-3").GetAttribute("aria-selected"));
        Assert.Equal(r.Find("#dnet-tab-3"), r.Focused);
        r.KeyDown(r.Find("#dnet-tab-3"), "ArrowRight");
        Assert.Equal("true", r.Find("#dnet-tab-4").GetAttribute("aria-selected"));
        r.KeyDown(r.Find("#dnet-tab-4"), "End");
        Assert.Equal("true", r.Find("#dnet-tab-3").GetAttribute("aria-selected"));

        hide.Value = true;
        Assert.Equal("display:none", r.Find("#dnet-tab-3").GetAttribute("style"));
        r.KeyDown(r.Find("#dnet-tab-3"), "Home");   // the hidden tab is no longer a candidate
        Assert.Equal("true", r.Find("#dnet-tab-3").GetAttribute("aria-selected"));
        r.KeyDown(r.Find("#dnet-tab-1"), "End");
        Assert.Equal("true", r.Find("#dnet-tab-1").GetAttribute("aria-selected"));
    }

    [Fact]
    public void SelectedTabId_selects_initially_and_on_change()
    {
        var selected = new Signal<int>(4);
        using var r = TestRenderer.Render(Group(selected: new Prop<int>(() => selected.Value)));
        Assert.Equal("true", r.Find("#dnet-tab-4").GetAttribute("aria-selected"));
        selected.Value = 3;
        Assert.Equal("true", r.Find("#dnet-tab-3").GetAttribute("aria-selected"));
    }

    [Fact]
    public void Header_template_and_border()
    {
        using var r = TestRenderer.Render(new DnetTabGroup
        {
            TabHeaderBorder = true,
            ChildContent = new Slot(() => new DnetTab { HeaderTemplate = () => new Header() }),
        });
        Assert.Single(r.FindAll(".mat-tab-label-content strong.custom"));
        Assert.Equal("border-bottom:1px solid rgba(0,0,0,.12)", r.Find(".mat-tab-header").GetAttribute("style"));
    }

    private sealed class Header : Component
    {
        protected override Node Build() => Strong(Class("custom"), "H");
    }
}
