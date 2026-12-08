namespace Dnet.NetWasm.Components.List;

/// <summary>
/// One row of a <see cref="DnetList{TItem}"/>: a row of its <c>DnetVirtualize</c>, whose rows are nodes. Part of the list; Dnet.Blazor
/// writes this markup inline in the list's Virtualize.
/// </summary>
public sealed partial class DnetListItem<TItem>
{
    private DnetList<TItem>.MountedRow state = null!;

    /// <summary>The list the row belongs to.</summary>
    public DnetList<TItem> List { get; set; } = null!;

    /// <summary>The row.</summary>
    public RowNode<TItem> Row { get; set; } = null!;

    partial void OnInit() => state = List.MountRow(Row);
}
