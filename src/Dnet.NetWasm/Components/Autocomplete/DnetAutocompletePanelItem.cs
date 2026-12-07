namespace Dnet.NetWasm.Components.Autocomplete;

/// <summary>
/// One suggestion of a <see cref="DnetAutocompletePanel{TItem}"/>: a row of its <c>DnetVirtualize</c>, whose rows are nodes. Part of the
/// panel; Dnet.Blazor writes this markup inline in the panel's Virtualize.
/// </summary>
public sealed partial class DnetAutocompletePanelItem<TItem>
{
    /// <summary>The panel the suggestion belongs to.</summary>
    public DnetAutocompletePanel<TItem> Panel { get; set; } = null!;

    /// <summary>The suggestion.</summary>
    public TItem Item { get; set; } = default!;
}
