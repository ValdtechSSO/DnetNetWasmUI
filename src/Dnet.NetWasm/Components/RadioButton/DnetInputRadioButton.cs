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
public sealed partial class DnetInputRadioButton<TValue>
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

    private RadioContext context = null!;
    private IReadOnlySignal<TValue?> group = null!;

    partial void OnInit()
    {
        var cascaded = Use(RadioContext.Current);
        var found = string.IsNullOrEmpty(Name) ? cascaded : cascaded?.Find(Name!);
        if (found is null || found.Signal is not IReadOnlySignal<TValue?> signal)
        {
            // No type names in the message: NetWasm apps ship without type-name data (NetWasmTypeNames=false).
            throw new InvalidOperationException(
                "DnetInputRadioButton<TValue> must have an ancestor DnetInputRadioGroup<TValue> of the same TValue with a matching 'Name' property, if specified.");
        }

        context = found;
        group = signal;
    }

    private bool IsChecked() => group.Value is { } current && EqualityComparer<TValue?>.Default.Equals(current, Value);

    private string CssClass() => DnetClasses.Join("dnet-radio-button dnet-accent",
        DnetClasses.When(ChildContent is null, "dnet-radio-no-label"),
        DnetClasses.When(IsChecked(), "dnet-radio-checked"),
        DnetClasses.When(Disabled.Value, "dnet-radio-disabled"));
}
