using Dnet.NetWasm.Components.Badge;
using Dnet.NetWasm.Localization;

namespace Dnet.NetWasm.UnitTests;

public class BadgeTests
{
    [Fact]
    public void Renders_indicator_hidden_from_assistive_technology_and_a_description()
    {
        using var r = TestRenderer.Render(new DnetBadge
        {
            Content = new(4),
            Description = "4 mensajes sin leer",
            ChildContent = new Slot(() => Span("Inbox")),
        });

        var root = r.Find("span.dnet-badge");
        Assert.Equal("dnet-badge dnet-badge-above dnet-badge-after dnet-badge-size-medium dnet-badge-color-primary", root.GetAttribute("class"));
        Assert.Equal("4", r.Find(".dnet-badge-indicator").Text);
        Assert.Equal("true", r.Find(".dnet-badge-indicator").GetAttribute("aria-hidden"));
        Assert.Equal("4 mensajes sin leer", r.Find(".dnet-badge-description").Text);
        Assert.False(root.HasAttribute("aria-disabled"));
    }

    [Theory]
    [InlineData(DnetBadgePosition.AboveAfter, "above", "after")]
    [InlineData(DnetBadgePosition.After, "above", "after")]
    [InlineData(DnetBadgePosition.Above, "above", "after")]
    [InlineData(DnetBadgePosition.AboveBefore, "above", "before")]
    [InlineData(DnetBadgePosition.Before, "above", "before")]
    [InlineData(DnetBadgePosition.BelowBefore, "below", "before")]
    [InlineData(DnetBadgePosition.BelowAfter, "below", "after")]
    [InlineData(DnetBadgePosition.Below, "below", "after")]
    public void Positions_resolve_like_Dnet_Blazor(DnetBadgePosition position, string vertical, string horizontal)
    {
        Assert.Equal((vertical, horizontal), DnetBadge.ResolvePosition(position));
    }

    [Fact]
    public void Empty_or_hidden_content_hides_the_indicator_and_marks_the_root()
    {
        var hidden = new Signal<bool>(false);
        var content = new Signal<object?>(null);
        using var r = TestRenderer.Render(new DnetBadge { Content = new(() => content.Value), Hidden = hidden });

        Assert.Empty(r.FindAll(".dnet-badge-indicator"));
        Assert.Contains("dnet-badge-hidden", r.Find(".dnet-badge").GetAttribute("class"));

        content.Value = 12;
        Assert.Equal("12", r.Find(".dnet-badge-indicator").Text);
        Assert.DoesNotContain("dnet-badge-hidden", r.Find(".dnet-badge").GetAttribute("class"));

        hidden.Value = true;
        Assert.Empty(r.FindAll(".dnet-badge-indicator"));
        Assert.Contains("dnet-badge-hidden", r.Find(".dnet-badge").GetAttribute("class"));
    }

    [Fact]
    public void Disabled_overlap_size_and_color_map_to_classes_and_aria()
    {
        using var r = TestRenderer.Render(new DnetBadge
        {
            Content = new("!"),
            Disabled = true,
            Overlap = false,
            Size = DnetBadgeSize.Large,
            Color = DnetBadgeColor.Danger,
            Position = DnetBadgePosition.BelowBefore,
            Attributes = [Class("mine"), Attr("aria-disabled", "false")],
        });

        var root = r.Find(".dnet-badge");
        Assert.Equal("dnet-badge dnet-badge-below dnet-badge-before dnet-badge-size-large dnet-badge-color-danger dnet-badge-no-overlap dnet-badge-disabled mine", root.GetAttribute("class"));
        Assert.Equal("true", root.GetAttribute("aria-disabled"));
    }

    [Fact]
    public void Numbers_are_formatted_with_the_selected_culture_and_follow_language_changes()
    {
        var localizer = new DnetLocalizer("es-ES");
        using var r = TestRenderer.Render(new DnetBadge { Content = new(2.5) }, new Services().Add(localizer));
        Assert.Equal("2,5", r.Find(".dnet-badge-indicator").Text);

        localizer.SetCulture("en-US");
        Assert.Equal("2.5", r.Find(".dnet-badge-indicator").Text);
    }
}
