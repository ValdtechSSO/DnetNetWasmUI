using NetWasm.UI;

namespace Dnet.NetWasm.Components.Form;

/// <summary>A read-only property row: name and value. Port of <c>PropertyDisplay</c>.</summary>
public sealed partial class PropertyDisplay
{
    /// <summary>The property name.</summary>
    public Prop<string?> Property { get; set; } = (string?)null;

    /// <summary>The value.</summary>
    public Slot? ChildContent { get; set; }
}
