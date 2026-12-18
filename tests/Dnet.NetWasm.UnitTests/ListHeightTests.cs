using Dnet.NetWasm.Components.List;
using NetWasm.UI.Dom;

namespace Dnet.NetWasm.UnitTests;

/// <summary>The List's fixed height, which Dnet.Blazor's does not have (ADR-0030).</summary>
public class ListHeightTests
{
    private sealed record Person(string Name);

    private static TestRenderer Render(Prop<string?> height)
    {
        var r = TestRenderer.Render(new DnetList<Person>
        {
            Items = new List<Person> { new("Ana Cruz"), new("Bruno Leal"), new("Carla Diaz") }, Height = height,
            ListOptions = new() { DisplayValueConverter = p => p.Name, SearchValueConverter = p => p.Name, ShowFooter = true },
        }, new Services().AddDnet());
        VirtualizeHost.ShowAll(r);
        return r;
    }

    [Fact]
    public void Without_a_height_the_box_is_Dnet_Blazors()
    {
        using var r = Render((string?)null);
        var box = r.Find(".dnet-list-wrapper");
        Assert.Equal("dnet-list-wrapper", box.GetAttribute("class"));
        Assert.Null(box.GetAttribute("style"));
    }

    [Theory]
    [InlineData("460px", "height: 460px")]
    [InlineData(" 60vh ", "height: 60vh")]
    [InlineData("460", "height: 460px")]
    [InlineData("30.5", "height: 30.5px")]
    [InlineData("calc(100vh - 12rem)", "height: calc(100vh - 12rem)")]
    public void A_length_or_a_number_of_pixels_fixes_the_box(string height, string style)
    {
        using var r = Render(height);
        var box = r.Find(".dnet-list-wrapper");
        Assert.Equal("dnet-list-wrapper dnet-list-fixed-height", box.GetAttribute("class"));
        Assert.Equal(style, box.GetAttribute("style"));
        Assert.Equal(3, r.FindAll(".dnet-list-item").Count);
    }

    // The value is one declaration's value: nothing that could end it or start another is taken.
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("460px; color: red")]
    [InlineData("460px !important")]
    [InlineData("1.2.3")]
    [InlineData("460px}")]
    public void Anything_else_leaves_the_height_to_the_container_or_the_rows(string height)
    {
        using var r = Render(height);
        var box = r.Find(".dnet-list-wrapper");
        Assert.Equal("dnet-list-wrapper", box.GetAttribute("class"));
        Assert.Null(box.GetAttribute("style"));
    }

    [Fact]
    public void The_box_follows_a_height_the_app_changes()
    {
        var height = new Signal<string?>("300px");
        using var r = Render(new Prop<string?>(() => height.Value));
        Assert.Equal("height: 300px", r.Find(".dnet-list-wrapper").GetAttribute("style"));

        height.Value = "50vh";
        Scheduler.Flush();
        Assert.Equal("height: 50vh", r.Find(".dnet-list-wrapper").GetAttribute("style"));

        height.Value = null;
        Scheduler.Flush();
        Assert.Equal("dnet-list-wrapper", r.Find(".dnet-list-wrapper").GetAttribute("class"));
        Assert.Null(r.Find(".dnet-list-wrapper").GetAttribute("style"));
    }
}
