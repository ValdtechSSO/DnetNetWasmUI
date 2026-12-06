using Dnet.NetWasm.Components.Button;

namespace Dnet.NetWasm.UnitTests;

public class ButtonTests
{
    [Fact]
    public void Renders_the_Dnet_markup_with_default_size_and_variant()
    {
        using var r = TestRenderer.Render(new DnetButton { ChildContent = new Slot(() => Text("Save")) });

        var button = r.Find("button");
        Assert.Equal("dnet-button dnet-button-size-medium dnet-button-variant-filled", button.GetAttribute("class"));
        Assert.Equal("button", button.GetAttribute("type"));
        Assert.Equal("Save", r.Find("button .dnet-button-wrapper").Text);
        Assert.Single(r.FindAll("button .dnet-button-focus-overlay"));
        Assert.Empty(r.FindAll(".dnet-button-icon"));
    }

    [Theory]
    [InlineData(DnetButtonSize.Small, DnetButtonVariant.Outlined, "dnet-button-size-small dnet-button-variant-outlined")]
    [InlineData(DnetButtonSize.Large, DnetButtonVariant.Filled, "dnet-button-size-large dnet-button-variant-filled")]
    public void Size_and_variant_map_to_classes(DnetButtonSize size, DnetButtonVariant variant, string expected)
    {
        using var r = TestRenderer.Render(new DnetButton { Size = size, Variant = variant });
        Assert.Equal("dnet-button " + expected, r.Find("button").GetAttribute("class"));
    }

    [Fact]
    public void Size_and_variant_follow_signals_without_rebuilding()
    {
        var size = new Signal<DnetButtonSize>(DnetButtonSize.Small);
        using var r = TestRenderer.Render(new DnetButton { Size = size, ChildContent = new Slot(() => Text("A")) });
        var before = r.Find("button");

        size.Value = DnetButtonSize.Large;

        Assert.Equal(before, r.Find("button"));
        Assert.Contains("dnet-button-size-large", r.Find("button").GetAttribute("class"));
    }

    [Fact]
    public void Icon_is_decorative_and_inside_the_wrapper()
    {
        using var r = TestRenderer.Render(new DnetButton
        {
            IconContent = new Slot(() => Span(Class("my-icon"))),
            ChildContent = new Slot(() => Text("Add")),
        });

        var icon = r.Find(".dnet-button-wrapper .dnet-button-icon");
        Assert.Equal("true", icon.GetAttribute("aria-hidden"));
        Assert.Single(icon.FindAll(".my-icon"));
    }

    [Fact]
    public void Caller_class_is_appended_and_caller_type_is_ignored()
    {
        using var r = TestRenderer.Render(new DnetButton
        {
            ButtonType = "submit",
            InitialFocus = true,
            Attributes = [Class("wide"), Attr("type", "reset"), Attr("aria-label", "Guardar"), Id("save")],
        });

        var button = r.Find("#save");
        Assert.Equal("dnet-button dnet-button-size-medium dnet-button-variant-filled dnet-button-initial-focus wide", button.GetAttribute("class"));
        Assert.Equal("submit", button.GetAttribute("type"));
        Assert.Equal("Guardar", button.GetAttribute("aria-label"));
    }

    [Fact]
    public void Click_raises_OnClick_once_and_caller_listeners_also_run()
    {
        var clicks = 0;
        var callerClicks = 0;
        using var r = TestRenderer.Render(new DnetButton
        {
            OnClick = () => clicks++,
            Attributes = [OnClick(() => callerClicks++)],
        });

        r.Click(r.Find("button"));

        Assert.Equal(1, clicks);
        Assert.Equal(1, callerClicks);
    }

    [Fact]
    public void An_undefined_size_is_rejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => DnetButton.SizeName((DnetButtonSize)42));
        Assert.Throws<ArgumentOutOfRangeException>(() => DnetButton.VariantName((DnetButtonVariant)42));
    }
}
