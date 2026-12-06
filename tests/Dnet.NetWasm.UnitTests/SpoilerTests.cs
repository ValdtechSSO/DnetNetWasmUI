using Dnet.NetWasm.Components.Spoiler;
using Dnet.NetWasm.Localization;

namespace Dnet.NetWasm.UnitTests;

public class SpoilerTests
{
    [Fact]
    public void Renders_the_custom_element_with_a_controlled_viewport()
    {
        using var r = TestRenderer.Render(new DnetSpoiler
        {
            MaxHeight = 80,
            ChildContent = new Slot(() => P("Texto largo")),
            Attributes = [Class("mine"), Id("sp")],
        });

        var host = r.Find("dnet-spoiler");
        Assert.Equal("mine dnet-spoiler", host.GetAttribute("class"));
        Assert.Equal("false", host.GetAttribute("data-expanded"));
        Assert.Equal("80", host.GetAttribute("data-max-height"));
        var viewport = r.Find("dnet-spoiler .dnet-spoiler-viewport");
        Assert.Equal("-1", viewport.GetAttribute("tabindex"));
        Assert.False(viewport.HasAttribute("role"));
        Assert.Equal("Texto largo", r.Find(".dnet-spoiler-body p").Text);
        var toggle = r.Find("button.dnet-spoiler-toggle");
        Assert.Equal(viewport.GetAttribute("id"), toggle.GetAttribute("aria-controls"));
        Assert.Equal("false", toggle.GetAttribute("aria-expanded"));
        Assert.Equal("Mostrar más", toggle.Text);
    }

    [Fact]
    public void Toggling_updates_state_labels_and_raises_ExpandedChanged()
    {
        var changes = new List<bool>();
        var expanded = new Signal<bool>(false);
        using var r = TestRenderer.Render(new DnetSpoiler
        {
            Expanded = expanded,
            ExpandedChanged = changes.Add,
            AriaLabel = "Detalles",
            ShowAriaLabel = "Ver todo",
            HideAriaLabel = "Ver menos",
        });

        Assert.Equal("region", r.Find(".dnet-spoiler-viewport").GetAttribute("role"));
        Assert.Equal("Ver todo", r.Find("button").GetAttribute("aria-label"));
        r.Click(r.Find("button"));
        Assert.True(expanded.Value);
        Assert.Equal([true], changes);
        Assert.Equal("true", r.Find("dnet-spoiler").GetAttribute("data-expanded"));
        Assert.Equal("Mostrar menos", r.Find("button").Text);
        Assert.Equal("Ver menos", r.Find("button").GetAttribute("aria-label"));

        expanded.Value = false;   // programmatic: no callback
        Assert.Equal([true], changes);
        Assert.Equal("false", r.Find("button").GetAttribute("aria-expanded"));
    }

    [Fact]
    public void Default_expanded_custom_labels_and_language()
    {
        var localizer = new DnetLocalizer("en-US");
        using var r = TestRenderer.Render(new DnetSpoiler { DefaultExpanded = true, ShowLabel = "More" }, new Services().Add(localizer));
        Assert.Equal("Show less", r.Find("button").Text);
        r.Click(r.Find("button"));
        Assert.Equal("More", r.Find("button").Text);
    }

    [Fact]
    public void Ids_are_unique_per_instance()
    {
        using var r = TestRenderer.Render(new Wrapper());
        var ids = r.FindAll(".dnet-spoiler-viewport").Select(v => v.GetAttribute("id")).ToList();
        Assert.Equal(2, ids.Distinct().Count());
    }

    private sealed class Wrapper : Component
    {
        protected override Node Build() => Div(new DnetSpoiler(), new DnetSpoiler());
    }
}
