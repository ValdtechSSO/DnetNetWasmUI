using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;
using NetWasm.UI.Reactive;

namespace Dnet.NetWasm.Components.Grid;

/// <summary>What a cell of a zone holds. Dnet.Blazor renders these straight into the zone's CSS grid, with no row element.</summary>
internal enum BlgCellKind
{
    /// <summary>The selection checkbox, first in its zone.</summary>
    Checkbox,

    /// <summary>The empty cell under the grouping column, before a data row's cells.</summary>
    Grouping,

    /// <summary>A value of a column: its text, or its template.</summary>
    Data,

    /// <summary>A group's toggle and value across the centre zone.</summary>
    GroupRow,

    /// <summary>A group's toggle, one per column of a zone without the grouping column.</summary>
    GroupCell,

    /// <summary>A group row's per-column aggregate or empty placeholder.</summary>
    GroupSum,

    /// <summary>The empty cell, across a zone, of a row that holds a detail panel's space (ADR-0020).</summary>
    Detail,
}

/// <summary>A cell's identity in its zone: its row's render key, its kind and its column.</summary>
internal readonly record struct BlgCellKey(object RowKey, BlgCellKind Kind, object? Column);

/// <summary>
/// What a data cell's view was built from. A refresh that finds the same inputs builds no view and writes nothing: a window that
/// slides or a click elsewhere costs the kept cells one comparison each.
/// </summary>
internal readonly record struct BlgCellStamp(
    long RowNodeId, int RowId, string StateClasses, bool Selected, bool Disabled, int CellId, uint SpanRow, int ColumnEnd, bool Opens,
    bool Closes, bool InitialFocus, int GridColumnStart, int DataVersion, object? DataSource, BlgDetailToggle Detail = BlgDetailToggle.None);

/// <summary>What a row's first cell shows for its detail panel.</summary>
internal enum BlgDetailToggle : byte
{
    /// <summary>Nothing: the grid has no detail template, or the cell is not the row's first.</summary>
    None,

    /// <summary>The space of the button, for a row that cannot be expanded.</summary>
    Space,

    /// <summary>The button of a collapsed row.</summary>
    Collapsed,

    /// <summary>The button of an expanded row.</summary>
    Expanded,
}

/// <summary>
/// One cell of a zone's flat list. Everything the cell's markup shows is in <see cref="View"/>: a change writes a new view, and only
/// this cell's bindings run again (and only the attributes and texts that differ reach the DOM).
/// </summary>
internal sealed class BlgCell<TItem>
{
    private readonly Signal<BlgCellView> view = new(BlgCellView.Empty);

    internal BlgCell(BlgCellKind kind, GridColumn<TItem>? column, RowNode<TItem> rowNode)
    {
        Kind = kind;
        Column = column;
        RowNode = rowNode;
        HasTemplate = kind == BlgCellKind.Data && column is not null && (column.CellTemplateFn is not null || column.CellTemplate is not null);
    }

    public BlgCellKind Kind { get; }

    public GridColumn<TItem>? Column { get; private set; }

    /// <summary>
    /// The cell renders a template: the column's (<see cref="GridColumn{TItem}.CellTemplateFn"/> or
    /// <see cref="GridColumn{TItem}.CellTemplate"/>), or for a group's summary cell its
    /// <see cref="GridColumn{TItem}.SummaryCellTemplateFn"/>.
    /// </summary>
    public bool HasTemplate { get; init; }

    /// <summary>The row the cell currently shows (a refreshed data set can bring another node for the same key).</summary>
    public RowNode<TItem> RowNode { get; set; }

    /// <summary>The cell's attributes and texts; reading it in a binding tracks this cell only.</summary>
    public BlgCellView View => view.Value;

    // The values that come from the row's data, computed again only when the data object changes or the grid asks for it.
    internal bool HasData { get; set; }

    internal object? DataSource { get; set; }

    internal int DataVersion { get; set; }

    internal int TemplateVersion { get; set; }

    internal string Text { get; set; } = "";

    internal string CellStyle { get; set; } = "";

    internal uint ColumnSpan { get; set; } = 1;

    internal BlgCellStamp Stamp { get; set; }

    /// <summary>Reassigns a departing plain cell to an entering row or column, keeping its DOM element and signal.</summary>
    internal void Recycle(RowNode<TItem> rowNode, GridColumn<TItem>? column = null)
    {
        RowNode = rowNode;
        if (column is not null) Column = column;
        HasData = false;
        DataSource = null;
        Stamp = default;
    }

    /// <summary>Writes the view when it differs from the current one; true when it did.</summary>
    internal bool Show(BlgCellView next)
    {
        if (next.Equals(view.Peek())) return false;
        view.Value = next;
        return true;
    }
}

/// <summary>
/// The attributes and texts of a cell, compared by value: an equal view is not written, so the cell's bindings do not run again.
/// Attributes a kind of cell does not have are null, which leaves them out of the markup.
/// </summary>
internal sealed record BlgCellView
{
    public static readonly BlgCellView Empty = new();

    public string Class { get; init; } = "";

    public string? Role { get; init; }

    public string? Id { get; init; }

    public string RowNodeId { get; init; } = "";

    public string RowIndex { get; init; } = "";

    public string RowSpan { get; init; } = "1";

    public string? AriaSelected { get; init; }

    public string? AriaDisabled { get; init; }

    public string? AriaRowIndex { get; init; }

    public string? AriaColIndex { get; init; }

    public string? TabIndex { get; init; }

    public string? Style { get; init; }

    public string? Title { get; init; }

    /// <summary>A data cell's value, or a group's value.</summary>
    public string Text { get; init; } = "";

    /// <summary>The style of a data cell's text span; null for a column without data.</summary>
    public string? TextStyle { get; init; }

    public bool Selected { get; init; }

    public bool ShowsCheckbox { get; init; }

    // A group's checkbox when only some of its rows are selected (ADR-0022).
    public bool Mixed { get; init; }

    public string? CheckboxStyle { get; init; }

    public string? CheckboxLabel { get; init; }

    public string? ToggleLabel { get; init; }

    public string? Expanded { get; init; }

    public string? IconClass { get; init; }

    /// <summary>The style of a group's content span.</summary>
    public string? ContentStyle { get; init; }

    /// <summary>A data cell shows the detail panel's button (or its space) before its value.</summary>
    public bool ShowsDetailToggle { get; init; }

    /// <summary>The style of the detail button: hidden for a row that cannot be expanded.</summary>
    public string? ToggleStyle { get; init; }

    /// <summary>The id of the expanded detail panel the button controls.</summary>
    public string? Controls { get; init; }
}
