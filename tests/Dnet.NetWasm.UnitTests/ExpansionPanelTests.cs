using Dnet.NetWasm.Components.ExpansionPanel;

namespace Dnet.NetWasm.UnitTests;

public class ExpansionPanelTests
{
    private static DnetExpansionPanel Panel(bool multi, ExpansionPanelDisplayMode mode = ExpansionPanelDisplayMode.Flat, Action<DnetExpansionPanelItem>? changed = null) => new()
    {
        Multi = multi,
        ExpansionPanelDisplayMode = mode,
        OnExpandedChanged = changed,
        ChildContent = new Slot(() => Spread(
            new DnetExpansionPanelItem { Title = "Uno", Description = "Primero", Attributes = [Id("p1")], ChildContent = new Slot(() => Input(Id("in1"))) },
            new DnetExpansionPanelItem { Title = "Dos", Attributes = [Id("p2")] },
            new DnetExpansionPanelItem { Title = "Tres", Disabled = true, HideToggle = true, AccordionShadow = false, Attributes = [Id("p3")] })),
    };

    [Fact]
    public void Renders_headers_with_aria_and_hidden_regions()
    {
        using var r = TestRenderer.Render(Panel(true));

        Assert.Single(r.FindAll("div.dnet-accordion"));
        var header = r.Find("#p1 button.dnet-expansion-panel-header");
        var region = r.Find("#p1 .dnet-expansion-panel-content");
        Assert.Equal("dnet-expansion-panel", r.Find("#p1").GetAttribute("class"));
        Assert.Equal("false", header.GetAttribute("aria-expanded"));
        Assert.Equal(region.GetAttribute("id"), header.GetAttribute("aria-controls"));
        Assert.Equal("region", region.GetAttribute("role"));
        Assert.True(region.HasAttribute("hidden"));
        Assert.Equal("Uno", r.Find("#p1 .dnet-expansion-panel-header-title").Text);
        Assert.Equal("Primero", r.Find("#p1 .dnet-expansion-panel-header-description").Text);
        Assert.Single(r.FindAll("#p1 .dnet-expansion-indicator"));
        Assert.Empty(r.FindAll("#p3 .dnet-expansion-indicator"));
        Assert.Equal("dnet-expansion-panel dnet-elevation-z", r.Find("#p3").GetAttribute("class"));
        Assert.True(r.Find("#p3 button").HasAttribute("disabled"));
    }

    [Fact]
    public void Multi_keeps_several_open_and_content_state_survives_collapse()
    {
        var changes = new List<string?>();
        using var r = TestRenderer.Render(Panel(true, changed: i => changes.Add(i.Title.Value)));

        r.Click(r.Find("#p1 button"));
        r.Input(r.Find("#in1"), "hola");
        r.Click(r.Find("#p2 button"));
        Assert.Equal("true", r.Find("#p1 button").GetAttribute("aria-expanded"));
        Assert.Equal("true", r.Find("#p2 button").GetAttribute("aria-expanded"));
        r.Click(r.Find("#p1 button"));
        r.Click(r.Find("#p1 button"));
        Assert.Equal("hola", r.Find("#in1").Value);
        Assert.Equal(["Uno", "Dos", "Uno", "Uno"], changes);
    }

    [Fact]
    public void Single_mode_closes_the_previous_item_and_can_reopen_the_last_one()
    {
        using var r = TestRenderer.Render(Panel(false));

        r.Click(r.Find("#p1 button"));
        r.Click(r.Find("#p2 button"));
        Assert.Equal("false", r.Find("#p1 button").GetAttribute("aria-expanded"));
        Assert.Equal("true", r.Find("#p2 button").GetAttribute("aria-expanded"));

        r.Click(r.Find("#p2 button"));
        r.Click(r.Find("#p2 button"));
        Assert.Equal("true", r.Find("#p2 button").GetAttribute("aria-expanded"));
    }

    [Fact]
    public void Disabled_items_ignore_clicks_and_spacing_mode_marks_expanded_items()
    {
        using var r = TestRenderer.Render(Panel(true, ExpansionPanelDisplayMode.Spacing));
        r.Click(r.Find("#p3 button"));
        Assert.Equal("false", r.Find("#p3 button").GetAttribute("aria-expanded"));
        r.Click(r.Find("#p1 button"));
        Assert.Equal("dnet-expansion-panel dnet-expanded dnet-expansion-panel-spacing", r.Find("#p1").GetAttribute("class"));
    }

    [Fact]
    public void ExpandAll_and_ExpandPanels_follow_the_Multi_rules()
    {
        var multi = Panel(true);
        using (var r = TestRenderer.Render(multi))
        {
            multi.ExpandAll(true);
            Assert.Equal("true", r.Find("#p1 button").GetAttribute("aria-expanded"));
            Assert.Equal("true", r.Find("#p2 button").GetAttribute("aria-expanded"));
            Assert.Equal("false", r.Find("#p3 button").GetAttribute("aria-expanded"));   // disabled
            multi.ExpandPanels([2], false);
            Assert.Equal("false", r.Find("#p2 button").GetAttribute("aria-expanded"));
        }

        var single = Panel(false);
        using (var r = TestRenderer.Render(single))
        {
            single.ExpandAll(true);
            Assert.Equal("false", r.Find("#p1 button").GetAttribute("aria-expanded"));
            single.ExpandPanels([1], true);
            Assert.Equal("false", r.Find("#p1 button").GetAttribute("aria-expanded"));
        }
    }
}
