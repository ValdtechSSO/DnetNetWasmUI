using System;
using System.Collections.Generic;
using System.Globalization;
using Dnet.NetWasm.Infrastructure;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Slider;

/// <summary>
/// A single or range slider over native <c>input type="range"</c> elements, with optional value indicators
/// and tick marks. Port of Dnet.Blazor's <c>DnetSlider</c>: same markup, snapping, clamping, labelling and
/// events. Values are signals (controlled) or start from the <c>Default*</c> properties (uncontrolled).
/// </summary>
/// <remarks>The EditContext validation classes and <c>aria-invalid</c> arrive with the forms phase.</remarks>
public sealed class DnetSlider : Component
{
    private const int MaximumRenderedTickMarks = 201;

    private static readonly HashSet<string> ProtectedInputAttributes = new(StringComparer.OrdinalIgnoreCase)
    {
        "class", "type", "min", "max", "step", "value", "name", "disabled", "required",
        "aria-label", "aria-labelledby", "aria-valuetext", "aria-invalid",
    };

    private Element? single;
    private Element? start;
    private Element? end;

    /// <summary>The visible label; it also names the inputs unless an aria-label is given.</summary>
    public Slot? ChildContent { get; set; }

    /// <summary>The single value (controlled). When null, it starts from <see cref="DefaultValue"/>.</summary>
    public Signal<double>? Value { get; set; }

    /// <summary>The initial single value of an uncontrolled slider.</summary>
    public double DefaultValue { get; set; }

    /// <summary>Raised with the new single value after user input.</summary>
    public Action<double>? ValueChanged { get; set; }

    /// <summary>Two thumbs (start and end) instead of one.</summary>
    public bool Range { get; set; }

    /// <summary>The range start (controlled). When null, it starts from <see cref="DefaultStartValue"/>.</summary>
    public Signal<double>? StartValue { get; set; }

    /// <summary>The initial range start.</summary>
    public double DefaultStartValue { get; set; }

    /// <summary>Raised with the new range start after user input.</summary>
    public Action<double>? StartValueChanged { get; set; }

    /// <summary>The range end (controlled). When null, it starts from <see cref="DefaultEndValue"/>.</summary>
    public Signal<double>? EndValue { get; set; }

    /// <summary>The initial range end.</summary>
    public double DefaultEndValue { get; set; } = 100;

    /// <summary>Raised with the new range end after user input.</summary>
    public Action<double>? EndValueChanged { get; set; }

    /// <summary>The minimum.</summary>
    public Prop<double> Min { get; set; } = 0d;

    /// <summary>The maximum.</summary>
    public Prop<double> Max { get; set; } = 100d;

    /// <summary>The step; values snap to <c>Min + n × Step</c>.</summary>
    public Prop<double> Step { get; set; } = 1d;

    /// <summary>Shows the value above the thumb.</summary>
    public Prop<bool> Discrete { get; set; } = false;

    /// <summary>Shows tick marks (at most 201).</summary>
    public Prop<bool> ShowTickMarks { get; set; } = false;

    /// <summary>Disables the slider.</summary>
    public Prop<bool> Disabled { get; set; } = false;

    /// <summary>Marks the inputs as required.</summary>
    public Prop<bool> Required { get; set; } = false;

    /// <summary>The semantic colour.</summary>
    public Prop<DnetSliderColor> Color { get; set; } = DnetSliderColor.Primary;

    /// <summary>Formats values for the indicators and <c>aria-valuetext</c>; defaults to the Dnet culture.</summary>
    public Func<double, string>? DisplayWith { get; set; }

    /// <summary>The single input's accessible name.</summary>
    public Prop<string?> AriaLabel { get; set; } = (string?)null;

    /// <summary>The start input's accessible name.</summary>
    public Prop<string?> StartAriaLabel { get; set; } = (string?)null;

    /// <summary>The end input's accessible name.</summary>
    public Prop<string?> EndAriaLabel { get; set; } = (string?)null;

    /// <summary>The single input's form name.</summary>
    public Prop<string?> Name { get; set; } = (string?)null;

    /// <summary>The start input's form name.</summary>
    public Prop<string?> StartName { get; set; } = (string?)null;

    /// <summary>The end input's form name.</summary>
    public Prop<string?> EndName { get; set; } = (string?)null;

    /// <summary>Raised on every input while the user drags or types.</summary>
    public Action<DnetSliderEventArgs>? OnInput { get; set; }

    /// <summary>Raised when the user commits a value.</summary>
    public Action<DnetSliderEventArgs>? OnChange { get; set; }

    /// <summary>Raised when a thumb is pressed.</summary>
    public Action<DnetSliderEventArgs>? OnDragStart { get; set; }

    /// <summary>Raised when a thumb is released or the drag is cancelled.</summary>
    public Action<DnetSliderEventArgs>? OnDragEnd { get; set; }

    /// <summary>Extra attributes for the single input (protected ones such as <c>min</c> are ignored; <c>class</c> is appended).</summary>
    public IReadOnlyDictionary<string, string>? InputAttributes { get; set; }

    /// <summary>Extra attributes for the start input.</summary>
    public IReadOnlyDictionary<string, string>? StartInputAttributes { get; set; }

    /// <summary>Extra attributes for the end input.</summary>
    public IReadOnlyDictionary<string, string>? EndInputAttributes { get; set; }

    /// <summary>Moves focus to a thumb, as Dnet.Blazor's <c>FocusAsync</c>.</summary>
    public void Focus(DnetSliderThumb thumb = DnetSliderThumb.Single)
    {
        var target = thumb switch
        {
            DnetSliderThumb.Start when Range => start,
            DnetSliderThumb.End when Range => end,
            _ => single,
        };
        target?.Focus();
    }

    /// <inheritdoc />
    protected override Node Build()
    {
        var localizer = DnetLocalization.Resolve();
        var labelId = UseId("dnet-slider-label-");
        var value = Value ?? new Signal<double>(DefaultValue);
        var startValue = StartValue ?? new Signal<double>(DefaultStartValue);
        var endValue = EndValue ?? new Signal<double>(DefaultEndValue);
        var range = Range;
        var hasLabel = ChildContent is not null;

        new Effect(() =>
        {
            if (!IsFinite(Min.Value) || !IsFinite(Max.Value) || Min.Value >= Max.Value)
                throw new InvalidOperationException("Min must be finite and lower than Max.");
            if (!IsFinite(Step.Value) || Step.Value <= 0)
                throw new InvalidOperationException("Step must be a finite number greater than zero.");
        });

        double ClampAndSnap(double v)
        {
            double min = Min.Value, max = Max.Value, step = Step.Value;
            var finite = IsFinite(v) ? v : min;
            var clamped = Math.Min(Math.Max(finite, min), max);
            var steps = Math.Round((clamped - min) / step, MidpointRounding.AwayFromZero);
            return Math.Min(Math.Max(min + steps * step, min), max);
        }

        double SafeValue() => ClampAndSnap(value.Value);
        double SafeStart() => Math.Min(ClampAndSnap(startValue.Value), ClampAndSnap(endValue.Value));
        double SafeEnd() => Math.Max(ClampAndSnap(startValue.Value), ClampAndSnap(endValue.Value));
        double ToPercent(double v) => (v - Min.Value) / (Max.Value - Min.Value) * 100;
        double GetValue(DnetSliderThumb thumb) => thumb switch
        {
            DnetSliderThumb.Start => SafeStart(),
            DnetSliderThumb.End => SafeEnd(),
            _ => SafeValue(),
        };

        string FormatValue(double v) => DisplayWith?.Invoke(v) ?? localizer.Culture.FromInvariantNumber(v.ToString("0.########", CultureInfo.InvariantCulture));

        void Handle(string raw, DnetSliderThumb thumb, Action<DnetSliderEventArgs>? callback)
        {
            if (Disabled.Value || !double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)) return;
            var normalized = thumb switch
            {
                DnetSliderThumb.Start => Math.Min(ClampAndSnap(parsed), SafeEnd()),
                DnetSliderThumb.End => Math.Max(ClampAndSnap(parsed), SafeStart()),
                _ => ClampAndSnap(parsed),
            };
            switch (thumb)
            {
                case DnetSliderThumb.Start:
                    startValue.Value = normalized;
                    StartValueChanged?.Invoke(normalized);
                    break;
                case DnetSliderThumb.End:
                    endValue.Value = normalized;
                    EndValueChanged?.Invoke(normalized);
                    break;
                default:
                    value.Value = normalized;
                    ValueChanged?.Invoke(normalized);
                    break;
            }

            callback?.Invoke(new DnetSliderEventArgs(thumb, normalized));
        }

        string? ResolveAriaLabel(string? explicitLabel, IReadOnlyDictionary<string, string>? attributes) =>
            !string.IsNullOrWhiteSpace(explicitLabel) ? explicitLabel
            : attributes is not null && attributes.TryGetValue("aria-label", out var label) ? label : null;

        string? ResolveLabelledBy(string? explicitLabel, IReadOnlyDictionary<string, string>? attributes)
        {
            if (!string.IsNullOrWhiteSpace(explicitLabel) || (attributes?.ContainsKey("aria-label") ?? false)) return null;
            if (attributes is not null && attributes.TryGetValue("aria-labelledby", out var labelledBy)) return labelledBy;
            return hasLabel ? labelId : null;
        }

        Element RangeInput(DnetSliderThumb thumb, IReadOnlyDictionary<string, string>? attributes, Func<double> min, Func<double> max,
            Func<double> current, Prop<string?> name, Prop<string?> ariaLabel)
        {
            var extra = new List<Content>();
            if (attributes is not null)
            {
                foreach (var pair in attributes)
                {
                    if (!ProtectedInputAttributes.Contains(pair.Key)) extra.Add(Attr(pair.Key, pair.Value));
                }
            }

            var callerClass = attributes is not null && attributes.TryGetValue("class", out var c) ? c : null;
            var thumbClass = thumb switch
            {
                DnetSliderThumb.Start => "dnet-slider-input-start",
                DnetSliderThumb.End => "dnet-slider-input-end",
                _ => "dnet-slider-input-single",
            };

            return Input(
                Spread(extra.ToArray()),
                Class(DnetClasses.Join("dnet-slider-input", thumbClass, callerClass)),
                Attr("type", "range"),
                Attr("min", () => FormatNumber(min())),
                Attr("max", () => FormatNumber(max())),
                Attr("step", () => FormatNumber(Step.Value)),
                Value(() => FormatNumber(current())),
                Attr("name", () => name.Value),
                Disabled(() => Disabled.Value),
                Attr("required", () => Required.Value ? "" : null),
                Attr("aria-label", () => ResolveAriaLabel(ariaLabel.Value, attributes)),
                Attr("aria-labelledby", () => ResolveLabelledBy(ariaLabel.Value, attributes)),
                Attr("aria-valuetext", () => FormatValue(current())),
                Html.OnInput(e => Handle(e.Value, thumb, OnInput)),
                Html.OnChange(e => Handle(e.Value, thumb, OnChange)),
                On("pointerdown", () => { if (!Disabled.Value) OnDragStart?.Invoke(new DnetSliderEventArgs(thumb, GetValue(thumb))); }),
                On("pointerup", () => { if (!Disabled.Value) OnDragEnd?.Invoke(new DnetSliderEventArgs(thumb, GetValue(thumb))); }),
                On("pointercancel", () => { if (!Disabled.Value) OnDragEnd?.Invoke(new DnetSliderEventArgs(thumb, GetValue(thumb))); }));
        }

        var ticks = new Computed<IReadOnlyList<double>>(() =>
        {
            var list = new List<double>();
            double min = Min.Value, max = Max.Value, step = Step.Value;
            var intervals = Math.Max(1L, (long)Math.Floor((max - min) / step));
            var stride = Math.Max(1L, (long)Math.Ceiling((intervals + 1d) / MaximumRenderedTickMarks));
            for (long index = 0; index <= intervals; index += stride) list.Add(Math.Min(max, min + index * step));
            if (intervals % stride != 0) list.Add(max);
            return list;
        });

        bool TickActive(double tick) => range ? tick >= SafeStart() && tick <= SafeEnd() : tick <= SafeValue();

        var control = new List<Content>
        {
            Class("dnet-slider-control"),
            Span(Class("dnet-slider-track"), Attr("aria-hidden", "true"),
                Span(Class("dnet-slider-track-active")),
                When(() => ShowTickMarks.Value, () => Span(Style("display: contents"),
                    Each(ticks, t => t, tick => Span(
                        Class(() => TickActive(tick) ? "dnet-slider-tick dnet-slider-tick-active" : "dnet-slider-tick"),
                        Attr("style", () => "inset-inline-start: " + FormatPercent(ToPercent(tick)) + "%;")))))),
        };

        if (range)
        {
            start = RangeInput(DnetSliderThumb.Start, StartInputAttributes, () => Min.Value, SafeEnd, SafeStart, StartName, StartAriaLabel);
            end = RangeInput(DnetSliderThumb.End, EndInputAttributes, SafeStart, () => Max.Value, SafeEnd, EndName, EndAriaLabel);
            control.Add(start);
            control.Add(end);
            control.Add(When(() => Discrete.Value, () => Span(Class("dnet-slider-value-indicator dnet-slider-value-indicator-start"), Attr("aria-hidden", "true"), Text(() => FormatValue(SafeStart())))));
            control.Add(When(() => Discrete.Value, () => Span(Class("dnet-slider-value-indicator dnet-slider-value-indicator-end"), Attr("aria-hidden", "true"), Text(() => FormatValue(SafeEnd())))));
        }
        else
        {
            single = RangeInput(DnetSliderThumb.Single, InputAttributes, () => Min.Value, () => Max.Value, SafeValue, Name, AriaLabel);
            control.Add(single);
            control.Add(When(() => Discrete.Value, () => Span(Class("dnet-slider-value-indicator dnet-slider-value-indicator-end"), Attr("aria-hidden", "true"), Text(() => FormatValue(SafeValue())))));
        }

        var items = new Content[Attributes.Length + 2];
        items[0] = Class(() => DnetClasses.Join("dnet-slider",
            DnetClasses.When(range, "dnet-slider-range"),
            DnetClasses.When(Discrete.Value, "dnet-slider-discrete"),
            DnetClasses.When(ShowTickMarks.Value, "dnet-slider-ticks"),
            DnetClasses.When(Disabled.Value, "dnet-slider-disabled"),
            "dnet-slider-color-" + ColorName(Color.Value)));
        Array.Copy(Attributes, 0, items, 1, Attributes.Length);
        // The caller's style first, then the percentages, as Dnet.Blazor writes them.
        items[items.Length - 1] = Style(() =>
            "--_start-percent: " + FormatPercent(ToPercent(range ? SafeStart() : Min.Value)) +
            "%; --_end-percent: " + FormatPercent(ToPercent(range ? SafeEnd() : SafeValue())) + "%;");

        return Div(Splat(items),
            hasLabel ? Span(Id(labelId), Class("dnet-slider-label"), ChildContent!) : Spread(),
            Div(control.ToArray()));
    }

    private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

    internal static string FormatNumber(double value) => value.ToString("0.################", CultureInfo.InvariantCulture);

    internal static string FormatPercent(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);

    internal static string ColorName(DnetSliderColor color) => color switch
    {
        DnetSliderColor.Primary => "primary",
        DnetSliderColor.Neutral => "neutral",
        DnetSliderColor.Success => "success",
        DnetSliderColor.Warning => "warning",
        DnetSliderColor.Danger => "danger",
        _ => throw new ArgumentOutOfRangeException(nameof(color), color, "Unknown slider color."),
    };
}
