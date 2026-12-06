using System;
using System.Collections.Generic;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.RadioButton;

/// <summary>
/// Holds the value shared by its <see cref="DnetInputRadioButton{TValue}"/>s and their <c>name</c>.
/// Port of Dnet.Blazor's <c>DnetInputRadioGroup&lt;TValue&gt;</c>.
/// </summary>
/// <remarks>
/// Dnet.Blazor renders no element for the group; a NetWasm.UI component has one root, so the radios live in a
/// <c>display: contents</c> host. Values are compared directly instead of parsed from the input's string.
/// </remarks>
public sealed class DnetInputRadioGroup<TValue> : Component
{
    /// <summary>The controlled value. When null, the group keeps its own value from <see cref="DefaultValue"/>.</summary>
    public Signal<TValue?>? Value { get; set; }

    /// <summary>The initial value of an uncontrolled group.</summary>
    public TValue? DefaultValue { get; set; }

    /// <summary>Raised with the new value when the user picks another radio.</summary>
    public Action<TValue?>? ValueChanged { get; set; }

    /// <summary>The radios (at any depth).</summary>
    public Slot? ChildContent { get; set; }

    /// <summary>The <c>name</c> of the radios; also lets a radio pick an outer group. Generated when omitted.</summary>
    public string? Name { get; set; }

    /// <inheritdoc />
    protected override Node Build()
    {
        var value = Value ?? new Signal<TValue?>(DefaultValue);
        var onChange = ValueChanged;
        var parent = Use(RadioContext.Current);
        var name = string.IsNullOrEmpty(Name) ? UseId("dnet-radio-group-") : Name!;
        Provide(RadioContext.Current, new RadioContext(parent, name, value, candidate =>
        {
            var next = (TValue?)candidate;
            if (EqualityComparer<TValue?>.Default.Equals(value.Peek(), next)) return;
            value.Value = next;
            onChange?.Invoke(next);
        }));
        return Div(Style("display: contents"), Attr("data-dnet-host", "radio-group"), Splat(Attributes),
            ChildContent is null ? Spread() : ChildContent);
    }
}

internal sealed class RadioContext
{
    internal static readonly Context<RadioContext?> Current = new("DnetInputRadioContext", null);

    private readonly RadioContext? parent;

    internal RadioContext(RadioContext? parent, string groupName, object signal, Action<object?> select)
    {
        this.parent = parent;
        GroupName = groupName;
        Signal = signal;
        Select = select;
    }

    internal string GroupName { get; }

    internal object Signal { get; }

    internal Action<object?> Select { get; }

    internal RadioContext? Find(string groupName) =>
        string.Equals(GroupName, groupName, StringComparison.Ordinal) ? this : parent?.Find(groupName);
}
