using System;
using System.Collections.Generic;
using Dnet.NetWasm.Infrastructure.Models.SearchModels;

namespace Dnet.NetWasm.Components.List;

/// <summary>A row of a <see cref="DnetList{TItem}"/> and its selection state. Port of Dnet.Blazor's List <c>RowNode</c>.</summary>
public class RowNode<TItem>
{
    private bool selected;

    /// <summary>Whether the row is shown.</summary>
    public bool Show { get; set; }

    /// <summary>Identifier of the row within its list.</summary>
    public long RowNodeId { get; set; }

    /// <summary>The item.</summary>
    public TItem RowData { get; set; } = default!;

    /// <summary>Whether the row can be selected.</summary>
    public bool Selectable { get; set; } = true;

    /// <summary>Whether the row is fading out after a transfer.</summary>
    public bool IsFadingOut { get; set; }

    /// <summary>Whether the row is selected. Ignored while not <see cref="Selectable"/>.</summary>
    public bool Selected
    {
        get => selected;
        set
        {
            if (!Selectable || selected == value) return;
            selected = value;
        }
    }
}

/// <summary>What a <see cref="DnetList{TItem}"/> shows and allows. Port of Dnet.Blazor's <c>ListOptions</c>.</summary>
public class ListOptions<TItem>
{
    /// <summary>The headline of an item.</summary>
    public Func<TItem, string>? DisplayValueConverter { get; set; }

    /// <summary>The supporting text of an item.</summary>
    public Func<TItem, string>? SupportTextValueConverter { get; set; }

    /// <summary>The text items are sorted by (ordinal comparison, as in Dnet.Blazor).</summary>
    public Func<TItem, string>? SortedData { get; set; }

    /// <summary>The text the search matches (case-insensitive contains).</summary>
    public Func<TItem, string>? SearchValueConverter { get; set; }

    /// <summary>Whether an item is disabled: not selectable, transferable or draggable.</summary>
    public Func<TItem, bool>? DisableItem { get; set; }

    /// <summary>The header text; defaults to the localized "Items".</summary>
    public string? HeaderText { get; set; }

    /// <summary>The search field's placeholder.</summary>
    public string? SearchInputPlaceHolder { get; set; }

    /// <summary>The search field's label.</summary>
    public string? SearchInputLabel { get; set; }

    /// <summary>Kept for compatibility (Dnet.Blazor does not use it; rows are not virtualized here, B-13).</summary>
    public float ItemSize { get; set; } = 40f;

    /// <summary>Whether several items can be selected.</summary>
    public bool MultiSelect { get; set; } = true;

    /// <summary>Kept for compatibility (Dnet.Blazor 6.2.1 filters after the search field's own pause).</summary>
    public double DebounceTime { get; set; } = 250;

    /// <summary>The caller searches, sorts and pages (<c>OnSearch</c>, <c>OnSort</c>, <c>OnPaginationChanged</c>, <c>SetRowData</c>).</summary>
    public bool EnableServerSide { get; set; }

    /// <summary>Shows the search field.</summary>
    public bool EnableSearching { get; set; }

    /// <summary>Sorts when the header is clicked (none, ascending, descending).</summary>
    public bool EnableSorting { get; set; }

    /// <summary>Items per page.</summary>
    public int PageSize { get; set; } = 100;

    /// <summary>Shows a paginator in the footer (the misspelling is Dnet.Blazor's).</summary>
    public bool EnablePagingination { get; set; }

    /// <summary>Shows a selection checkbox per item and a select-all checkbox in the header.</summary>
    public bool CheckboxSelectionColumn { get; set; }

    /// <summary>Shows the header.</summary>
    public bool ShowHeader { get; set; }

    /// <summary>Shows the footer (paginator or count).</summary>
    public bool ShowFooter { get; set; }

    /// <summary>The list's name for drag and drop.</summary>
    public string? ContainerName { get; set; }

    /// <summary>The list this one accepts drops from.</summary>
    public string? ConnectedTo { get; set; }

    /// <summary>The sort column sent with a server-side search.</summary>
    public string? ServerSideSortColumn { get; set; }

    /// <summary>The columns a server-side search filters.</summary>
    public List<string>? ServerSideSearchColumns { get; set; }

    /// <summary>The sort order sent with a server-side search.</summary>
    public SortOrder ServerSideSortOrder { get; set; } = SortOrder.Ascending;
}

/// <summary>Carries the dragged items between connected lists. Port of Dnet.Blazor's <c>DnetListDragAndDropService</c>.</summary>
public class DnetListDragAndDropService<TItem>
{
    /// <summary>The items being dragged.</summary>
    public List<TItem> TransferData { get; set; } = new();

    /// <summary>The <see cref="ListOptions{TItem}.ContainerName"/> of the list the drag started in.</summary>
    public string? FromContainer { get; set; }

    /// <summary>Starts a drag.</summary>
    public void StartDrag(List<TItem> transferData, string? fromContainer)
    {
        TransferData = transferData;
        FromContainer = fromContainer;
    }
}
