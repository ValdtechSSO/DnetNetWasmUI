using Dnet.NetWasm.Components.PillTabs;

namespace Dnet.NetWasm.UnitTests;

public class PillTabsTests
{
    private static readonly IReadOnlyList<DnetPillTabItem<string>> Items =
    [
        new("all", "Todos", 12),
        new("open", "Abiertos", 0),
        new("closed", "Cerrados", Disabled: true),
        new("draft", "Borradores"),
    ];

    [Fact]
    public void Without_panels_it_is_a_group_of_pressed_buttons_with_the_first_enabled_selected()
    {
        using var r = TestRenderer.Render(new DnetPillTabs<string> { Items = new(Items), Attributes = [Class("mine")] });

        var root = r.Find("div.dnet-pill-tabs");
        Assert.Equal("mine dnet-pill-tabs", root.GetAttribute("class"));
        var list = r.Find("dnet-pill-tabs-viewport.dnet-pill-tabs-viewport .dnet-pill-tabs-list");
        Assert.Equal("group", list.GetAttribute("role"));
        Assert.False(list.HasAttribute("aria-orientation"));
        Assert.Equal("Pestañas", list.GetAttribute("aria-label"));
        var buttons = r.FindAll("button.dnet-pill-tabs-tab");
        Assert.Equal(4, buttons.Count);
        Assert.Equal("true", buttons[0].GetAttribute("aria-pressed"));
        Assert.False(buttons[0].HasAttribute("role"));
        Assert.Equal("0", buttons[0].GetAttribute("tabindex"));
        Assert.Equal("12", buttons[0].Find(".dnet-pill-tabs-count").Text);
        Assert.Equal("0", buttons[1].Find(".dnet-pill-tabs-count").Text);
        Assert.Empty(buttons[3].FindAll(".dnet-pill-tabs-count"));
        Assert.True(buttons[2].HasAttribute("disabled"));
        Assert.Equal("true", buttons[2].GetAttribute("aria-disabled"));
        Assert.Equal("false", buttons[1].GetAttribute("aria-disabled"));
        Assert.Empty(r.FindAll(".dnet-pill-tabs-panel"));
    }

    [Fact]
    public void With_panels_it_is_a_tablist_and_only_the_selected_panel_has_content()
    {
        var value = new Signal<string?>("draft");
        var changes = new List<string>();
        using var r = TestRenderer.Render(new DnetPillTabs<string>
        {
            Items = new(Items),
            Value = value,
            ValueChanged = changes.Add,
            ChildContent = new Slot<DnetPillTabItem<string>>(item => P(Class("panel-" + item.Value), item.Label)),
        });

        var list = r.Find(".dnet-pill-tabs-list");
        Assert.Equal("tablist", list.GetAttribute("role"));
        Assert.Equal("horizontal", list.GetAttribute("aria-orientation"));
        var tabs = r.FindAll("button[role=tab]");
        Assert.Equal("true", tabs[3].GetAttribute("aria-selected"));
        Assert.Equal(tabs[3].GetAttribute("aria-controls"), r.FindAll(".dnet-pill-tabs-panel")[3].GetAttribute("id"));
        Assert.Single(r.FindAll(".panel-draft"));
        Assert.True(r.FindAll(".dnet-pill-tabs-panel")[0].HasAttribute("hidden"));

        r.Click(tabs[1]);
        r.Click(tabs[1]);   // already selected
        r.Click(tabs[2]);   // disabled
        Assert.Equal("open", value.Value);
        Assert.Equal(["open"], changes);
        Assert.Single(r.FindAll(".panel-open"));
        Assert.Empty(r.FindAll(".panel-draft"));

        value.Value = "all";   // programmatic
        Assert.Equal("true", r.FindAll("button[role=tab]")[0].GetAttribute("aria-selected"));
        Assert.Equal(["open"], changes);
    }

    [Fact]
    public void A_controlled_value_that_matches_nothing_selects_nothing()
    {
        using var r = TestRenderer.Render(new DnetPillTabs<string> { Items = new(Items), Value = new Signal<string?>("closed") });
        Assert.All(r.FindAll("button"), b => Assert.Equal("false", b.GetAttribute("aria-pressed")));
        Assert.Equal("0", r.FindAll("button")[0].GetAttribute("tabindex"));   // focus falls back to the first enabled
    }

    [Fact]
    public void Disabled_and_full_width_and_duplicate_values()
    {
        using (var r = TestRenderer.Render(new DnetPillTabs<int> { Items = new([new(1, "A"), new(2, "B")]), Disabled = true, FullWidth = true }))
        {
            Assert.Equal("dnet-pill-tabs dnet-pill-tabs-full-width", r.Find("div.dnet-pill-tabs").GetAttribute("class"));
            Assert.Equal("true", r.Find("div.dnet-pill-tabs").GetAttribute("aria-disabled"));
            Assert.All(r.FindAll("button"), b => Assert.Equal("-1", b.GetAttribute("tabindex")));
        }

        Assert.ThrowsAny<Exception>(() => TestRenderer.Render(new DnetPillTabs<int> { Items = new([new(1, "A"), new(1, "B")]) }).Dispose());
    }
}
