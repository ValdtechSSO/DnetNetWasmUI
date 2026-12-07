using System;
using Dnet.NetWasm.Infrastructure;
using NetWasm.UI;
using NetWasm.UI.Reactive;

namespace Dnet.NetWasm.Components.Checkbox;

/// <summary>
/// A Dnet checkbox: a visually hidden native input with the Dnet frame, background and check mark.
/// Port of Dnet.Blazor's <c>DnetInputCheckbox</c>. Controlled (<see cref="Value"/>) or uncontrolled
/// (<see cref="DefaultValue"/>); <see cref="ValueChanged"/> runs once per user change.
/// </summary>
/// <remarks>Caller attributes land on the native input, as in Dnet.Blazor; its <c>class</c> precedes the Dnet ones.</remarks>
public sealed partial class DnetInputCheckbox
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

    private Signal<bool> value = null!;

    partial void OnInit() => value = Value ?? new Signal<bool>(DefaultValue);

    private string CssClass() => DnetClasses.Join("dnet-checkbox dnet-accent",
        DnetClasses.When(ChildContent is null, "dnet-checkbox-no-label"),
        DnetClasses.When(value.Value, "dnet-checkbox-checked"),
        DnetClasses.When(Disabled.Value, "dnet-checkbox-disabled"));

    private void Changed(DomEvent e)
    {
        if (value.Peek() == e.Checked) return;
        value.Value = e.Checked;
        ValueChanged?.Invoke(e.Checked);
    }
}
