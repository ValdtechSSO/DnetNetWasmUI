using System;
using System.Collections.Generic;
using Dnet.NetWasm.Infrastructure;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.RadioButton;

/// <summary>
/// A Dnet radio button inside a <see cref="DnetInputRadioGroup{TValue}"/>: a visually hidden native radio with
/// the Dnet circles and ripple. Port of Dnet.Blazor's <c>DnetInputRadioButton&lt;TValue&gt;</c>.
/// </summary>
/// <remarks>Caller attributes land on the native input; as in Dnet.Blazor, its class is replaced by the Dnet one.</remarks>
public sealed class DnetInputRadioButton<TValue> : Component
{
    /// <summary>The value this radio selects.</summary>
    public TValue? Value { get; set; }

    /// <summary>Selects the enclosing group with this name instead of the nearest one.</summary>
    public string? Name { get; set; }

    /// <summary>Places the label before the circle.</summary>
    public Prop<bool> TextPlacedBefore { get; set; } = false;

    /// <summary>The label.</summary>
    public Slot? ChildContent { get; set; }

    /// <summary>Whether the radio ignores the user.</summary>
    public Prop<bool> Disabled { get; set; } = false;

    /// <inheritdoc />
    protected override Node Build()
    {
        var cascaded = Use(RadioContext.Current);
        var context = string.IsNullOrEmpty(Name) ? cascaded : cascaded?.Find(Name!);
        if (context is null || context.Signal is not IReadOnlySignal<TValue?> group)
        {
            // No type names in the message: NetWasm apps ship without type-name data (NetWasmTypeNames=false).
            throw new InvalidOperationException(
                "DnetInputRadioButton<TValue> must have an ancestor DnetInputRadioGroup<TValue> of the same TValue with a matching 'Name' property, if specified.");
        }

        var mine = Value;
        bool IsChecked() => group.Value is { } current && EqualityComparer<TValue?>.Default.Equals(current, mine);
        var noLabel = ChildContent is null;

        return Div(
            Class(() => DnetClasses.Join("dnet-radio-button dnet-accent",
                DnetClasses.When(noLabel, "dnet-radio-no-label"),
                DnetClasses.When(IsChecked(), "dnet-radio-checked"),
                DnetClasses.When(Disabled.Value, "dnet-radio-disabled"))),
            Label(Class(() => TextPlacedBefore.Value ? "dnet-radio-label text-before" : "dnet-radio-label text-after"),
                Span(Class("dnet-radio-container"),
                    Span(Class("dnet-radio-outer-circle")),
                    Span(Class("dnet-radio-inner-circle")),
                    Input(
                        Splat(Attributes),
                        Attr("class", "dnet-radio-input cdk-visually-hidden"),
                        Attr("type", "radio"),
                        Disabled(() => Disabled.Value),
                        Attr("name", context.GroupName),
                        Value(mine?.ToString() ?? string.Empty),
                        Checked(IsChecked),
                        OnChange(_ => context.Select(mine))),
                    Span(Class("dnet-ripple dnet-radio-ripple dnet-focus-indicator"),
                        Span(Class("dnet-ripple-element dnet-radio-persistent-ripple")))),
                Span(Class("dnet-radio-label-content"), Span(Style("display: none")), ChildContent is null ? Spread() : ChildContent)));
    }
}
