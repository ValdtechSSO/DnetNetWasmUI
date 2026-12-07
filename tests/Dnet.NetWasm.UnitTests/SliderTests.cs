using Dnet.NetWasm.Components.Slider;
using Dnet.NetWasm.Localization;

namespace Dnet.NetWasm.UnitTests;

public class SliderTests
{
    [Fact]
    public void Single_slider_renders_the_Dnet_markup_and_label_wiring()
    {
        using var r = TestRenderer.Render(new DnetSlider
        {
            DefaultValue = 30,
            Name = "volume",
            ChildContent = new Slot(() => Text("Volumen")),
            Attributes = [Class("mine"), Attr("style", "width: 200px"), Id("s")],
        });

        var root = r.Find("#s");
        Assert.Equal("dnet-slider dnet-slider-color-primary mine", root.GetAttribute("class"));
        Assert.Equal("width: 200px;--_start-percent: 0%; --_end-percent: 30%;", root.GetAttribute("style"));
        var label = r.Find(".dnet-slider-label");
        var input = r.Find("input.dnet-slider-input.dnet-slider-input-single");
        Assert.Equal("range", input.GetAttribute("type"));
        Assert.Equal("0", input.GetAttribute("min"));
        Assert.Equal("100", input.GetAttribute("max"));
        Assert.Equal("1", input.GetAttribute("step"));
        Assert.Equal("30", input.Value);
        Assert.Equal("volume", input.GetAttribute("name"));
        Assert.Equal(label.GetAttribute("id"), input.GetAttribute("aria-labelledby"));
        Assert.False(input.HasAttribute("aria-label"));
        Assert.Equal("30", input.GetAttribute("aria-valuetext"));
        Assert.Single(r.FindAll(".dnet-slider-track .dnet-slider-track-active"));
        Assert.Empty(r.FindAll(".dnet-slider-tick"));
        Assert.Empty(r.FindAll(".dnet-slider-value-indicator"));
    }

    [Fact]
    public void Input_snaps_and_clamps_updates_the_signal_and_raises_events_once()
    {
        var value = new Signal<double>(0);
        var changed = new List<double>();
        var inputs = new List<DnetSliderEventArgs>();
        var commits = new List<DnetSliderEventArgs>();
        using var r = TestRenderer.Render(new DnetSlider
        {
            Value = value, Min = 0, Max = 10, Step = 2.5, Discrete = true,
            ValueChanged = changed.Add, OnInput = inputs.Add, OnChange = commits.Add,
        });

        var input = r.Find("input");
        r.Input(input, "6.1");
        Assert.Equal(5, value.Value);
        Assert.Equal([5d], changed);
        Assert.Equal(DnetSliderThumb.Single, inputs.Single().Thumb);
        Assert.Equal("5", r.Find(".dnet-slider-value-indicator-end").Text);
        r.Change(input, "99");
        Assert.Equal(10, value.Value);
        Assert.Equal(10, commits.Single().Value);
        r.Input(input, "not a number");
        Assert.Equal(2, changed.Count);

        value.Value = 7.4;   // programmatic: snapped for display, no events
        Assert.Equal("7.5", input.Value);
        Assert.Equal(2, changed.Count);
    }

    [Fact]
    public void Range_keeps_start_below_end_and_bounds_each_thumb()
    {
        var startValue = new Signal<double>(20);
        var endValue = new Signal<double>(60);
        using var r = TestRenderer.Render(new DnetSlider
        {
            Range = true, StartValue = startValue, EndValue = endValue,
            StartAriaLabel = "Desde", EndInputAttributes = new Dictionary<string, string> { ["aria-label"] = "Hasta", ["class"] = "extra", ["min"] = "ignored", ["data-x"] = "1" },
        });

        var start = r.Find("input.dnet-slider-input-start");
        var end = r.Find("input.dnet-slider-input-end");
        Assert.Contains("dnet-slider-range", r.Find("div.dnet-slider").GetAttribute("class"));
        Assert.Equal("60", start.GetAttribute("max"));
        Assert.Equal("20", end.GetAttribute("min"));
        Assert.Equal("Desde", start.GetAttribute("aria-label"));
        Assert.Equal("Hasta", end.GetAttribute("aria-label"));
        Assert.Equal("dnet-slider-input dnet-slider-input-end extra", end.GetAttribute("class"));
        Assert.Equal("1", end.GetAttribute("data-x"));
        Assert.Equal("20", end.GetAttribute("min"));

        r.Input(start, "80");
        Assert.Equal(60, startValue.Value);
        r.Input(end, "10");
        Assert.Equal(60, endValue.Value);
        Assert.Equal("--_start-percent: 60%; --_end-percent: 60%;", r.Find("div.dnet-slider").GetAttribute("style"));
    }

    [Fact]
    public void Ticks_mark_the_active_part_and_disabled_ignores_input()
    {
        var value = new Signal<double>(50);
        var disabled = new Signal<bool>(false);
        using var r = TestRenderer.Render(new DnetSlider { Value = value, Step = 25, ShowTickMarks = true, Disabled = disabled, Color = DnetSliderColor.Danger });

        var ticks = r.FindAll(".dnet-slider-tick");
        Assert.Equal(5, ticks.Count);
        Assert.Equal(3, r.FindAll(".dnet-slider-tick-active").Count);
        Assert.Equal("inset-inline-start: 75%;", ticks[3].GetAttribute("style"));
        Assert.Contains("dnet-slider-ticks", r.Find("div.dnet-slider").GetAttribute("class"));
        Assert.Contains("dnet-slider-color-danger", r.Find("div.dnet-slider").GetAttribute("class"));

        disabled.Value = true;
        r.Input(r.Find("input"), "100");
        Assert.Equal(50, value.Value);
        Assert.True(r.Find("input").HasAttribute("disabled"));
    }

    [Fact]
    public void Value_text_uses_the_culture_or_DisplayWith_and_invalid_bounds_throw()
    {
        using (var r = TestRenderer.Render(new DnetSlider { DefaultValue = 2.5, Step = 0.5 }, new Services().Add(new DnetLocalizer("es-ES"))))
        {
            Assert.Equal("2,5", r.Find("input").GetAttribute("aria-valuetext"));
            Assert.Equal("2.5", r.Find("input").Value);
        }

        using (var r = TestRenderer.Render(new DnetSlider { DefaultValue = 40, DisplayWith = v => v + " %" }))
        {
            Assert.Equal("40 %", r.Find("input").GetAttribute("aria-valuetext"));
        }

        Assert.ThrowsAny<InvalidOperationException>(() => TestRenderer.Render(new DnetSlider { Min = 10, Max = 10 }).Dispose());
        Assert.ThrowsAny<InvalidOperationException>(() => TestRenderer.Render(new DnetSlider { Step = 0 }).Dispose());
    }
}
