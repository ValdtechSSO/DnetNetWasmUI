using Dnet.NetWasm.Components.PickList;
using NetWasm.UI.Dom;

namespace Dnet.NetWasm.UnitTests;

/// <summary>The PickList's fixed height, which Dnet.Blazor's does not have (ADR-0029).</summary>
public class PickListHeightTests
{
    private sealed record Team(int Id, string Name);

    private static readonly Team[] Teams = [new(1, "Alicante Thunder"), new(2, "Bilbao Titans"), new(3, "Burgos Bears")];

    private static TestRenderer Render(Prop<string?> height)
    {
        var selected = new Signal<ISet<int>>(new HashSet<int>());
        return TestRenderer.Render(new PickList<Team, int>
        {
            Items = new((IReadOnlyList<Team>?)Teams), ItemKey = team => team.Id, ItemTemplate = new Slot<Team>(team => Span(team.Name)),
            SearchTextSelector = team => team.Name,
            SelectedKeys = selected, SelectedKeysChanged = keys => selected.Value = keys, Height = height,
        }, new Services().AddDnet("en-US"));
    }

    [Fact]
    public void Without_a_height_the_box_is_Dnet_Blazors()
    {
        using var r = Render((string?)null);
        var box = r.Find("section");
        Assert.Equal("dnet-pick-list", box.GetAttribute("class"));
        Assert.Null(box.GetAttribute("style"));
    }

    [Theory]
    [InlineData("460px", "height: 460px")]
    [InlineData(" 100% ", "height: 100%")]
    [InlineData("460", "height: 460px")]
    [InlineData("30.5", "height: 30.5px")]
    [InlineData("calc(100vh - 12rem)", "height: calc(100vh - 12rem)")]
    [InlineData("calc(100% / 2)", "height: calc(100% / 2)")]
    public void A_length_or_a_number_of_pixels_fixes_the_box(string height, string style)
    {
        using var r = Render(height);
        var box = r.Find("section");
        Assert.Equal("dnet-pick-list dnet-pick-list-fixed-height", box.GetAttribute("class"));
        Assert.Equal(style, box.GetAttribute("style"));
    }

    // The value is one declaration's value: nothing that could end it or start another is taken.
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("460px; color: red")]
    [InlineData("460px !important")]
    [InlineData("1.2.3")]
    [InlineData(".")]
    [InlineData("460px}")]
    [InlineData("url(\"x\")")]
    public void Anything_else_leaves_the_height_to_the_content(string height)
    {
        using var r = Render(height);
        var box = r.Find("section");
        Assert.Equal("dnet-pick-list", box.GetAttribute("class"));
        Assert.Null(box.GetAttribute("style"));
    }

    [Fact]
    public void The_box_follows_a_height_the_app_changes()
    {
        var height = new Signal<string?>("300px");
        using var r = Render(new Prop<string?>(() => height.Value));
        Assert.Equal("height: 300px", r.Find("section").GetAttribute("style"));

        height.Value = "50%";
        Scheduler.Flush();
        Assert.Equal("height: 50%", r.Find("section").GetAttribute("style"));

        height.Value = null;
        Scheduler.Flush();
        Assert.Equal("dnet-pick-list", r.Find("section").GetAttribute("class"));
        Assert.Null(r.Find("section").GetAttribute("style"));
        Assert.Equal(3, r.FindAll(".dnet-pick-list-item").Count);
    }
}
