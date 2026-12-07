namespace Dnet.NetWasm.Components.Select;

/// <summary>
/// One option of a <see cref="DnetSelectPanel{TItem}"/>: a row of its <c>DnetVirtualize</c>, whose rows are nodes. Part of the panel;
/// Dnet.Blazor writes this markup inline in the panel's Virtualize.
/// </summary>
public sealed partial class DnetSelectPanelItem<TItem>
{
    /// <summary>The panel the option belongs to.</summary>
    public DnetSelectPanel<TItem> Panel { get; set; } = null!;

    /// <summary>The option.</summary>
    public RowNode<TItem> Row { get; set; } = null!;

    private static void StopClick()
    {
    }
}
