using System;
using Dnet.NetWasm.Infrastructure;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Checkbox;

/// <summary>
/// A Dnet checkbox: a visually hidden native input with the Dnet frame, background and check mark.
/// Port of Dnet.Blazor's <c>DnetInputCheckbox</c>. Controlled (<see cref="Value"/>) or uncontrolled
/// (<see cref="DefaultValue"/>); <see cref="ValueChanged"/> runs once per user change.
/// </summary>
/// <remarks>Caller attributes land on the native input, as in Dnet.Blazor; its <c>class</c> precedes the Dnet ones.</remarks>
public sealed class DnetInputCheckbox : Component
{
    /// <summary>The controlled value. When null, the checkbox keeps its own state.</summary>
    public Signal<bool>? Value { get; set; }

    /// <summary>The initial value of an uncontrolled checkbox.</summary>
    public bool DefaultValue { get; set; }

    /// <summary>Raised with the new value when the user changes it.</summary>
    public Action<bool>? ValueChanged { get; set; }

    /// <summary>The label.</summary>
    public Slot? ChildContent { get; set; }

    /// <summary>Whether the checkbox ignores the user.</summary>
    public Prop<bool> Disabled { get; set; } = false;

    /// <summary>Places the label before the box.</summary>
    public Prop<bool> TextPlacedBefore { get; set; } = false;

    /// <inheritdoc />
    protected override Node Build()
    {
        var value = Value ?? new Signal<bool>(DefaultValue);
        var onChange = ValueChanged;
        var noLabel = ChildContent is null;

        return Div(
            Class(() => DnetClasses.Join("dnet-checkbox dnet-accent",
                DnetClasses.When(noLabel, "dnet-checkbox-no-label"),
                DnetClasses.When(value.Value, "dnet-checkbox-checked"),
                DnetClasses.When(Disabled.Value, "dnet-checkbox-disabled"))),
            Label(Class(() => TextPlacedBefore.Value ? "dnet-checkbox-layout text-before" : "dnet-checkbox-layout text-after"),
                Span(Class("dnet-checkbox-inner-container"),
                    Input(
                        DnetAttributes.CallerFirst(Attributes, () => "dnet-checkbox-input cdk-visually-hidden"),
                        Attr("type", "checkbox"),
                        Disabled(() => Disabled.Value),
                        Checked(() => value.Value),
                        OnChange(e =>
                        {
                            if (value.Peek() == e.Checked) return;
                            value.Value = e.Checked;
                            onChange?.Invoke(e.Checked);
                        })),
                    Span(Class("dnet-checkbox-frame")),
                    Span(Class("dnet-checkbox-background"),
                        SvgEl("svg", Attr("version", "1.1"), Attr("focusable", "false"), Attr("class", "dnet-checkbox-checkmark"),
                            Attr("viewBox", "0 0 24 24"), Attr("xml:space", "preserve"),
                            SvgEl("path", Attr("class", "dnet-checkbox-checkmark-path"), Attr("fill", "none"), Attr("stroke", "black"),
                                Attr("d", "M4.1,12.7 9,17.6 20.3,6.3"))),
                        Span(Class("dnet-checkbox-mixedmark")))),
                Span(Class("dnet-checkbox-label"), Span(Style("display: none")), ChildContent is null ? Spread() : ChildContent)));
    }
}
