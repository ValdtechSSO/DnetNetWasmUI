using Dnet.NetWasm.Components.SlideToggle;

namespace Dnet.NetWasm.UnitTests;

public class SlideToggleTests
{
    [Fact]
    public void Renders_a_native_switch_with_the_Dnet_structure()
    {
        using var r = TestRenderer.Render(new DnetSlideToggle
        {
            ChildContent = new Slot(() => Text("Wi-Fi")),
            Attributes = [Id("wifi"), Attr("aria-describedby", "hint")],
        });

        var root = r.Find("div.dnet-slide-toggle");
        Assert.Equal("dnet-slide-toggle", root.GetAttribute("class"));
        var input = r.Find("#wifi");
        Assert.Equal("input", input.Tag);
        Assert.Equal("checkbox", input.GetAttribute("type"));
        Assert.Equal("switch", input.GetAttribute("role"));
        Assert.Equal("false", input.GetAttribute("aria-checked"));
        Assert.Equal("dnet-slide-toggle-input", input.GetAttribute("class"));
        Assert.Equal("hint", input.GetAttribute("aria-describedby"));
        Assert.Equal("true", r.Find(".dnet-slide-toggle-track").GetAttribute("aria-hidden"));
        Assert.Equal(2, r.FindAll(".dnet-slide-toggle-handle svg").Count);
        Assert.Equal("Wi-Fi", r.Find(".dnet-slide-toggle-label").Text);
        Assert.Equal("dnet-slide-toggle-layout", r.Find("label").GetAttribute("class"));
    }

    [Fact]
    public void User_change_updates_the_bound_signal_and_raises_the_callback_once()
    {
        var value = new Signal<bool>(false);
        var changes = new List<bool>();
        using var r = TestRenderer.Render(new DnetSlideToggle { Value = value, OnValueChange = changes.Add });

        r.Dispatch(r.Find("input"), new DomEvent("change", isChecked: true));

        Assert.True(value.Value);
        Assert.Equal([true], changes);
        Assert.Contains("dnet-slide-toggle-checked", r.Find(".dnet-slide-toggle").GetAttribute("class"));
        Assert.Equal("true", r.Find("input").GetAttribute("aria-checked"));
    }

    [Fact]
    public void Programmatic_changes_update_the_DOM_without_raising_the_callback()
    {
        var value = new Signal<bool>(false);
        var changes = 0;
        using var r = TestRenderer.Render(new DnetSlideToggle { Value = value, OnValueChange = _ => changes++ });

        value.Value = true;

        Assert.Equal(true, r.Find("input").GetProperty("checked"));
        Assert.Equal("true", r.Find("input").GetAttribute("aria-checked"));
        Assert.Equal(0, changes);
    }

    [Fact]
    public void Uncontrolled_switch_starts_from_DefaultValue()
    {
        using var r = TestRenderer.Render(new DnetSlideToggle { DefaultValue = true });
        Assert.Contains("dnet-slide-toggle-checked", r.Find(".dnet-slide-toggle").GetAttribute("class"));
        r.Dispatch(r.Find("input"), new DomEvent("change", isChecked: false));
        Assert.DoesNotContain("dnet-slide-toggle-checked", r.Find(".dnet-slide-toggle").GetAttribute("class"));
    }

    [Fact]
    public void Disabled_required_layout_variant_and_host_overrides()
    {
        using var r = TestRenderer.Render(new DnetSlideToggle
        {
            Disabled = true,
            Required = true,
            TextPlacedBefore = true,
            FullWidth = true,
            Variant = DnetSlideToggleVariant.Lens,
            HostClass = "mine",
            HostStyle = "--dnet-slide-toggle-track-width: 60px",
        });

        var root = r.Find(".dnet-slide-toggle");
        Assert.Equal("dnet-slide-toggle dnet-slide-toggle-disabled dnet-slide-toggle-full-width dnet-slide-toggle-variant-lens mine", root.GetAttribute("class"));
        Assert.Equal("--dnet-slide-toggle-track-width: 60px", root.GetAttribute("style"));
        var input = r.Find("input");
        Assert.True(input.HasAttribute("disabled"));
        Assert.True(input.HasAttribute("required"));
        Assert.Equal("true", input.GetAttribute("aria-required"));
        Assert.Equal("mine dnet-slide-toggle-input", input.GetAttribute("class"));
        Assert.Equal("dnet-slide-toggle-layout text-before", r.Find("label").GetAttribute("class"));
    }
}
