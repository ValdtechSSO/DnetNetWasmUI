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
    public void A_tab_that_stays_renders_the_count_and_label_of_its_new_item()
    {
        var count = new Signal<int>(0);
        var label = new Signal<string>("Métodos");
        using var r = TestRenderer.Render(new DnetPillTabs<string>
        {
            Items = new(() => new List<DnetPillTabItem<string>>
            {
                new("flame", "Flame graph"),
                new("methods", label.Value, count.Value),
            }),
        });

        Assert.Equal("0", r.FindAll("button.dnet-pill-tabs-tab")[1].Find(".dnet-pill-tabs-count").Text);

        count.Value = 328;   // first change
        Assert.Equal("328", r.FindAll("button.dnet-pill-tabs-tab")[1].Find(".dnet-pill-tabs-count").Text);

        count.Value = 5;     // second change
        Assert.Equal("5", r.FindAll("button.dnet-pill-tabs-tab")[1].Find(".dnet-pill-tabs-count").Text);

        label.Value = "Methods";
        Assert.Equal("Methods", r.FindAll("button.dnet-pill-tabs-tab")[1].Find(".dnet-pill-tabs-label").Text);
        Assert.Equal("5", r.FindAll("button.dnet-pill-tabs-tab")[1].Find(".dnet-pill-tabs-count").Text);
        Assert.Equal("Flame graph", r.FindAll("button.dnet-pill-tabs-tab")[0].Find(".dnet-pill-tabs-label").Text);
        Assert.Equal("true", r.FindAll("button.dnet-pill-tabs-tab")[0].GetAttribute("aria-pressed"));
    }

    [Fact]
    public void Every_change_of_the_items_reaches_the_tabs_the_panels_and_the_selection()
    {
        // Each step is a new list; the steps alternate so that a change skipped every second time shows.
        var step = new Signal<int>(0);
        using var r = TestRenderer.Render(new DnetPillTabs<string>
        {
            Items = new(() => new List<DnetPillTabItem<string>>
            {
                new("a", "A", step.Value, Disabled: step.Value % 2 == 1),
                new("b", "B", step.Value * 10),
            }),
            ChildContent = new Slot<DnetPillTabItem<string>>(item => P(Class("panel"), item.Value + ":" + (item.Count ?? -1))),
        });

        for (var i = 0; i <= 4; i++)
        {
            step.Value = i;
            var tabs = r.FindAll("button[role=tab]");
            Assert.Equal(i.ToString(), tabs[0].Find(".dnet-pill-tabs-count").Text);
            Assert.Equal((i * 10).ToString(), tabs[1].Find(".dnet-pill-tabs-count").Text);
            Assert.Equal(i % 2 == 1, tabs[0].HasAttribute("disabled"));

            // A is selected first; when it becomes disabled the first enabled tab (B) is selected, and stays selected.
            var selected = i == 0 ? 0 : 1;
            Assert.Equal(selected == 0 ? "true" : "false", tabs[0].GetAttribute("aria-selected"));
            Assert.Equal(selected == 1 ? "true" : "false", tabs[1].GetAttribute("aria-selected"));
            Assert.Equal("0", tabs[selected].GetAttribute("tabindex"));
            Assert.Equal("-1", tabs[1 - selected].GetAttribute("tabindex"));
            var panels = r.FindAll(".dnet-pill-tabs-panel");
            Assert.Equal(selected != 0, panels[0].HasAttribute("hidden"));
            Assert.Equal(selected != 1, panels[1].HasAttribute("hidden"));
            Assert.Equal((selected == 0 ? "a:" + i : "b:" + (i * 10)), r.Find(".panel").Text);
            Assert.Single(r.FindAll(".panel"));
        }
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
