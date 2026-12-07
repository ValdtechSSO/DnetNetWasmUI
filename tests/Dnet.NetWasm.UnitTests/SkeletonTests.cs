using Dnet.NetWasm.Components.Skeleton;

namespace Dnet.NetWasm.UnitTests;

public class SkeletonTests
{
    [Fact]
    public void A_standalone_placeholder_is_hidden_from_assistive_technology()
    {
        using var r = TestRenderer.Render(new DnetSkeleton { Width = "120px", Height = "1rem" });

        var root = r.Find("div.dnet-skeleton");
        Assert.Equal("dnet-skeleton", root.GetAttribute("class"));
        Assert.Equal("true", root.GetAttribute("aria-hidden"));
        Assert.False(root.HasAttribute("aria-busy"));
        Assert.Equal("true", root.GetAttribute("data-visible"));
        Assert.Equal("true", root.GetAttribute("data-animate"));
        Assert.Equal("--_width: 120px; --_height: 1rem", root.GetAttribute("style"));
        Assert.Empty(r.FindAll(".dnet-skeleton-content"));
    }

    [Fact]
    public void Content_stays_mounted_and_keeps_its_state_while_loading_toggles()
    {
        var visible = new Signal<bool>(true);
        var typed = new Signal<string>("");
        using var r = TestRenderer.Render(new DnetSkeleton
        {
            Visible = visible,
            ChildContent = new Slot(() => Input(Id("field"), Spread(Bind(typed)))),
        });

        var root = r.Find(".dnet-skeleton");
        var content = r.Find(".dnet-skeleton-content");
        Assert.Equal("dnet-skeleton dnet-skeleton-with-content", root.GetAttribute("class"));
        Assert.Equal("true", root.GetAttribute("aria-busy"));
        Assert.False(root.HasAttribute("aria-hidden"));
        Assert.True(content.HasAttribute("inert"));
        Assert.Equal("true", content.GetAttribute("aria-hidden"));

        visible.Value = false;
        r.Input(r.Find("#field"), "hola");
        Assert.Equal("false", root.GetAttribute("data-visible"));
        Assert.Equal("false", root.GetAttribute("aria-busy"));
        Assert.False(content.HasAttribute("inert"));
        Assert.False(content.HasAttribute("aria-hidden"));

        visible.Value = true;
        visible.Value = false;
        Assert.Equal(content, r.Find(".dnet-skeleton-content"));
        Assert.Equal("hola", r.Find("#field").Value);
    }

    [Fact]
    public void Circle_animation_and_caller_attributes()
    {
        using var r = TestRenderer.Render(new DnetSkeleton
        {
            Circle = true,
            Animate = false,
            Height = "48px",
            Attributes = [Class("avatar"), Attr("style", "margin: 4px"), Id("sk"), Attr("dir", "rtl")],
        });

        var root = r.Find("#sk");
        Assert.Equal("avatar dnet-skeleton dnet-skeleton-circle", root.GetAttribute("class"));
        Assert.Equal("margin: 4px;--_height: 48px", root.GetAttribute("style"));
        Assert.Equal("false", root.GetAttribute("data-animate"));
        Assert.Equal("rtl", root.GetAttribute("dir"));
    }
}
