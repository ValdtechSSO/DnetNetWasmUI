using System;
using NetWasm.UI;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Tabs;

/// <summary>
/// One tab of a <see cref="DnetTabGroup"/>. It renders nothing where it is placed: the group draws its
/// label in the header and its content in the body. Port of Dnet.Blazor's <c>DnetTab</c>.
/// </summary>
public sealed class DnetTab : Component
{
    private DnetTabGroup? parent;

    /// <summary>The tab's content, shown in the group body while the tab is selected.</summary>
    public Slot? ChildContent { get; set; }

    /// <summary>The tab label.</summary>
    public Prop<string?> Label { get; set; } = (string?)null;

    /// <summary>
    /// Creates a component for the label instead of <see cref="Label"/>. Dnet.Blazor takes a component
    /// <c>Type</c> and activates it; NetWasm has no reflection, so this is a factory: <c>() =&gt; new MyHeader()</c>.
    /// </summary>
    public Func<Component>? HeaderTemplate { get; set; }

    /// <summary>The label order in the header (stable for equal values).</summary>
    public int Order { get; set; }

    /// <summary>Whether the tab cannot be selected.</summary>
    public Prop<bool> Disabled { get; set; } = false;

    /// <summary>Hides the tab label.</summary>
    public Prop<bool> IsHidden { get; set; } = false;

    /// <summary>The tab id: the lowest free number from 1, as Dnet.Blazor assigns it.</summary>
    public int Id { get; set; }

    /// <inheritdoc />
    protected override Node Build()
    {
        parent = Use(DnetTabGroup.Current);
        parent?.AddTab(this);
        OnCleanup(() => parent?.RemoveTab(this));
        return Text(string.Empty);
    }
}
