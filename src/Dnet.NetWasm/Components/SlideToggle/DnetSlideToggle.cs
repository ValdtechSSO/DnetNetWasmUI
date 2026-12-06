using System;
using Dnet.NetWasm.Infrastructure;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.SlideToggle;

/// <summary>
/// An accessible on/off switch for a <see cref="bool"/> value: a native checkbox with
/// <c>role="switch"</c>. Port of Dnet.Blazor's <c>DnetSlideToggle</c>.
/// </summary>
/// <remarks>
/// <para>State follows the library convention: pass <see cref="Value"/> (a signal the caller owns,
/// <c>@bind-Value</c> in a template) for a controlled switch, or <see cref="DefaultValue"/> for an
/// uncontrolled one. <see cref="OnValueChange"/> runs once per user change, never for programmatic writes.</para>
/// <para>Caller attributes (<c>id</c>, <c>name</c>, <c>aria-*</c>, <c>class</c>, events) land on the native
/// input, as in Dnet.Blazor. Dnet.Blazor also mirrors a caller <c>class</c> and <c>style</c> onto the
/// visual host; NetWasm.UI cannot split a component's attributes, so set <see cref="HostClass"/> and
/// <see cref="HostStyle"/> for that (see docs/migration/compatibility.md).</para>
/// </remarks>
public sealed class DnetSlideToggle : Component
{
    /// <summary>The controlled value. When null, the switch keeps its own state from <see cref="DefaultValue"/>.</summary>
    public Signal<bool>? Value { get; set; }

    /// <summary>The initial value of an uncontrolled switch.</summary>
    public bool DefaultValue { get; set; }

    /// <summary>Raised with the new value when the user toggles the switch.</summary>
    public Action<bool>? OnValueChange { get; set; }

    /// <summary>The label rendered beside the switch.</summary>
    public Slot? ChildContent { get; set; }

    /// <summary>Whether user interaction with the switch is disabled.</summary>
    public Prop<bool> Disabled { get; set; } = false;

    /// <summary>Whether the label is rendered before the switch.</summary>
    public Prop<bool> TextPlacedBefore { get; set; } = false;

    /// <summary>Whether the switch and label fill the available width.</summary>
    public Prop<bool> FullWidth { get; set; } = false;

    /// <summary>Whether the underlying form control is required.</summary>
    public Prop<bool> Required { get; set; } = false;

    /// <summary>How the switch paints its track and handle.</summary>
    public Prop<DnetSlideToggleVariant> Variant { get; set; } = DnetSlideToggleVariant.Standard;

    /// <summary>Classes for the visual host (and the input), for theming an instance.</summary>
    public Prop<string?> HostClass { get; set; } = (string?)null;

    /// <summary>Inline style for the visual host, such as instance-level <c>--dnet-slide-toggle-*</c> overrides.</summary>
    public Prop<string?> HostStyle { get; set; } = (string?)null;

    /// <inheritdoc />
    protected override Node Build()
    {
        var value = Value ?? new Signal<bool>(DefaultValue);
        var onChange = OnValueChange;

        return Div(
            Class(() => DnetClasses.Join("dnet-slide-toggle",
                DnetClasses.When(value.Value, "dnet-slide-toggle-checked"),
                DnetClasses.When(Disabled.Value, "dnet-slide-toggle-disabled"),
                DnetClasses.When(FullWidth.Value, "dnet-slide-toggle-full-width"),
                DnetClasses.When(VariantIsLens(Variant.Value), "dnet-slide-toggle-variant-lens"),
                HostClass.Value)),
            Attr("style", () => string.IsNullOrEmpty(HostStyle.Value) ? null : HostStyle.Value),
            Label(
                Class(() => TextPlacedBefore.Value ? "dnet-slide-toggle-layout text-before" : "dnet-slide-toggle-layout"),
                Span(Class("dnet-slide-toggle-control"),
                    Input(
                        DnetAttributes.CallerFirst(Attributes, () => DnetClasses.Join(HostClass.Value, "dnet-slide-toggle-input")),
                        Attr("type", "checkbox"),
                        Attr("role", "switch"),
                        Checked(() => value.Value),
                        Attr("aria-checked", () => value.Value ? "true" : "false"),
                        Disabled(() => Disabled.Value),
                        Attr("required", () => Required.Value ? "" : null),
                        Attr("aria-required", () => Required.Value ? "true" : null),
                        OnChange(e =>
                        {
                            if (value.Peek() == e.Checked) return;
                            value.Value = e.Checked;
                            onChange?.Invoke(e.Checked);
                        })),
                    Span(Class("dnet-slide-toggle-track"), Attr("aria-hidden", "true")),
                    Span(Class("dnet-slide-toggle-handle"), Attr("aria-hidden", "true"),
                        SvgEl("svg", Attr("class", "dnet-slide-toggle-icon dnet-slide-toggle-icon-on"), Attr("viewBox", "0 0 24 24"), Attr("focusable", "false"),
                            SvgEl("path", Attr("d", "M19.69,5.23 8.96,15.96 4.73,11.73 2.96,13.5 8.96,19.5 21.46,7Z"))),
                        SvgEl("svg", Attr("class", "dnet-slide-toggle-icon dnet-slide-toggle-icon-off"), Attr("viewBox", "0 0 24 24"), Attr("focusable", "false"),
                            SvgEl("path", Attr("d", "M20 13H4V11H20Z"))))),
                ChildContent is null ? Spread() : Span(Class("dnet-slide-toggle-label"), ChildContent)));
    }

    private static bool VariantIsLens(DnetSlideToggleVariant variant) => variant switch
    {
        DnetSlideToggleVariant.Standard => false,
        DnetSlideToggleVariant.Lens => true,
        _ => throw new ArgumentOutOfRangeException(nameof(variant), variant, "Unknown slide toggle variant."),
    };
}
