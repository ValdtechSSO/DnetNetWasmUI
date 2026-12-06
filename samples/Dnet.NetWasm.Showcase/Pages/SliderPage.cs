using Dnet.NetWasm.Components.SlideToggle;
using Dnet.NetWasm.Components.Slider;
using Dnet.NetWasm.Showcase.Localization;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>/Slider — port of samples/Dnet.Shared/Pages/Slider.razor.</summary>
public sealed class SliderPage : Component
{
    private static readonly (string Label, DnetSliderColor Color, double Value)[] Colors =
        [("Primary", DnetSliderColor.Primary, 65), ("Neutral", DnetSliderColor.Neutral, 45), ("Success", DnetSliderColor.Success, 75), ("Warning", DnetSliderColor.Warning, 55)];

    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var volume = new Signal<double>(35);
        var minimum = new Signal<double>(100);
        var maximum = new Signal<double>(380);
        var quality = new Signal<double>(7);
        var risk = new Signal<double>(60);
        var rtl = new Signal<double>(40);
        var disabled = new Signal<bool>(false);
        var showTicks = new Signal<bool>(true);
        string Percent(double v) => s.Culture.FormatNumber(v, 0) + "%";
        string Currency(double v) => s.Culture.Language == "en" ? "€" + s.Culture.FormatNumber(v, 0, grouped: true) : s.Culture.FormatNumber(v, 0, grouped: true) + " €";

        static Node Heading(Content title, Content text, Content? output) =>
            Div(Class("slider-demo-heading"), Div(H2(title), P(text)), output is { } o ? El("output", o) : Spread());

        var colors = new Content[Colors.Length];
        for (var i = 0; i < Colors.Length; i++)
        {
            var item = Colors[i];
            colors[i] = new DnetSlider
            {
                DefaultValue = item.Value, Min = 0, Max = 100, Color = item.Color, AriaLabel = new(() => s.Text(item.Label)),
                ChildContent = new Slot(() => Text(() => s.Display(item.Label))),
            };
        }

        return Div(Class("container-fluid slider-page"),
            Div(Class("d-flex dnet-m-l-30 dnet-m-t-20"), Span(Class("dnet-m-r-10 dnet-app-comp-name"), s.T("Slider.Slider"))),
            Div(Class("slider-demo-grid dnet-m-l-30 dnet-m-t-30"),
                Section(Class("slider-demo-card"), Id("slider-basic"),
                    Heading(s.T("Slider.BasicSlider"), s.T("Slider.NativeKeyboardBehaviorWithContinuousTwoWayBinding"), Spread(Text(() => s.Display(volume.Value)), "%")),
                    new DnetSlider { Value = volume, Min = 0, Max = 100, Step = 1, AriaLabel = new(() => s["Slider.Volume"]), DisplayWith = Percent, ChildContent = s.TS("Slider.Volume") }),
                Section(Class("slider-demo-card"), Id("slider-range"),
                    Heading(s.T("Slider.RangeSlider"), s.T("Slider.TwoConstrainedThumbsSelectAMinimumAndMaximum"),
                        Text(() => "€" + minimum.Value.ToString() + " – €" + maximum.Value.ToString())),
                    new DnetSlider
                    {
                        Range = true, StartValue = minimum, EndValue = maximum, Min = 0, Max = 500, Step = 10,
                        StartAriaLabel = new(() => s["Slider.MinimumPrice"]), EndAriaLabel = new(() => s["Slider.MaximumPrice"]), DisplayWith = Currency, ChildContent = s.TS("Slider.PriceRange"),
                    }),
                Section(Class("slider-demo-card"), Id("slider-discrete"),
                    Heading(s.T("Slider.DiscreteAndTickMarks"), s.T("Slider.TheValueBubbleAppearsWhileTheThumbIs"), Spread(Text(() => s.Display(quality.Value)), " / 10")),
                    new DnetSlider
                    {
                        Value = quality, Min = 0, Max = 10, Step = 1, Discrete = true, ShowTickMarks = true, Color = DnetSliderColor.Success,
                        AriaLabel = new(() => s["Slider.Quality"]), ChildContent = s.TS("Slider.Quality"),
                    }),
                Section(Class("slider-demo-card"), Id("slider-states"),
                    Heading(s.T("Slider.ConfigurableStates"), s.T("Slider.SemanticColorsDisabledStateAndPublicTokensUse"), null),
                    Div(Class("slider-demo-options"),
                        new DnetSlideToggle { Value = disabled, Attributes = [Id("slider-disable-toggle")], ChildContent = s.TS("Slider.Disabled") },
                        new DnetSlideToggle { Value = showTicks, Attributes = [Id("slider-ticks-toggle")], ChildContent = s.TS("Slider.ShowTickMarks") }),
                    new DnetSlider
                    {
                        Value = risk, Min = 0, Max = 100, Step = 10, Disabled = disabled, ShowTickMarks = showTicks, Discrete = true, Color = DnetSliderColor.Danger,
                        AriaLabel = new(() => s["Slider.Risk"]), ChildContent = s.TS("Slider.Risk"),
                    }),
                Section(Class("slider-demo-card"), Id("slider-colors"),
                    H2(s.T("Slider.SemanticColors")),
                    Div(Class("slider-color-list"), Spread(colors))),
                Section(Class("slider-demo-card"), Attr("dir", "rtl"), Id("slider-rtl"),
                    Heading(s.T("Slider.RTL"), s.T("Slider.TheActiveTrackNativeKeyboardDirectionAndLabels"), Text(() => s.Display(rtl.Value))),
                    new DnetSlider { Value = rtl, Min = 0, Max = 100, Step = 10, Discrete = true, ShowTickMarks = true, AriaLabel = new(() => s["Slider.RTLValue"]) })));
    }
}
