using System;
using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;
using Dnet.NetWasm.Components.Grid.Infrastructure.Enums;

namespace Dnet.NetWasm.Components.Grid;

// Column resizing (ADR-0021). Dnet.Blazor resizes the centre columns that grow, with the mouse, from the centre header's
// mousemove. Here the grid's behaviour element (dnet-blgrid.js) follows the handle's pointer (mouse, pen or touch, kept until it
// is released) and its arrow keys, measures the column as it is drawn and reports the width it should have:
//   "resize-start|<width>|<data field>"       a handle was pressed; <width> is the column's drawn width;
//   "resize|<width>|<data field>"             the pointer moved: the width the column should have;
//   "resize-end|<data field>"                 the pointer was released;
//   "resize-by|<width>|<delta>|<data field>"  an arrow key on the handle: the drawn width and the pixels to add.
// The widths are in the grid's templates, not in the cells.
public sealed partial class BlgGrid<TItem>
{
    // No column gets narrower than this, whatever its options say.
    internal const int SmallestColumnWidth = 24;

    private GridColumn<TItem>? resizingColumn;
    private bool resizeChangedWidth;

    /// <summary>
    /// Raised once when the user has given a column another width: when the pointer that dragged its handle is released, and
    /// for each arrow key on the handle. Not in Dnet.Blazor (ADR-0021).
    /// </summary>
    public Action<ColumnResizedData<TItem>>? OnColumnResized { get; set; }

    // The narrowest and the widest the user can make a column. A column declared narrower than the grid's minimum can go back
    // to its declared width.
    internal static (int Min, int? Max) ResizeBounds(GridColumn<TItem> column, GridOptions<TItem> options)
    {
        var declared = column.DeclaredWidth ?? column.Width;
        var min = column.MinWidth ?? Math.Min(options.ColumnMinWidth ?? SmallestColumnWidth, declared);
        min = Math.Max(SmallestColumnWidth, min);
        var max = column.MaxWidth ?? options.ColumnMaxWidth;
        if (max is { } widest && widest < min) max = min;
        return (min, max);
    }

    // Dnet.Blazor's rule (a centre column that grows), plus the columns and the grids that ask for it.
    internal static bool IsColumnResizable(GridColumn<TItem> column, GridOptions<TItem> options) =>
        options.EnableColResize || column.Resizable || (column.Pinned == Pinned.None && column.CanGrow == 1);

    private void ResizeMessage(string[] parts)
    {
        switch (parts[0])
        {
            case "resize-start" when parts.Length > 2:
                resizingColumn = ResizableColumn(Field(parts, 2));
                resizeChangedWidth = false;
                break;
            case "resize" when parts.Length > 2 && TryNumber(parts[1], out var width):
            {
                var column = ResizableColumn(Field(parts, 2));
                if (column is null) break;
                if (!ReferenceEquals(column, resizingColumn))
                {
                    resizingColumn = column;
                    resizeChangedWidth = false;
                }

                if (SetColumnWidth(column, width)) resizeChangedWidth = true;
                break;
            }
            case "resize-end":
            {
                var column = resizingColumn;
                var changed = resizeChangedWidth;
                resizingColumn = null;
                resizeChangedWidth = false;
                if (column is not null && changed) ColumnResized(column);
                break;
            }
            case "resize-by" when parts.Length > 3 && TryNumber(parts[1], out var width) && TryNumber(parts[2], out var delta):
            {
                var column = ResizableColumn(Field(parts, 3));
                if (column is not null && SetColumnWidth(column, width + delta)) ColumnResized(column);
                break;
            }
        }
    }

    // A data field may hold the separator: it is the message's last part.
    private static string Field(string[] parts, int start) => string.Join("|", parts, start, parts.Length - start);

    private GridColumn<TItem>? ResizableColumn(string dataField)
    {
        var column = FindGridColumn(dataField);
        return column is not null && !column.Hide && IsColumnResizable(column, Options) ? column : null;
    }

    // Gives the column a width within its bounds; from then on it keeps that width instead of growing.
    private bool SetColumnWidth(GridColumn<TItem> column, double width)
    {
        if (double.IsNaN(width)) return false;
        column.DeclaredWidth ??= column.Width;
        var (min, max) = ResizeBounds(column, Options);
        var next = (int)Math.Clamp(Math.Round(width), min, max ?? int.MaxValue);
        if (column.UserSized && column.Width == next) return false;
        column.Width = next;
        column.UserSized = true;
        // The pinned zones' templates and widths are the layout snapshot's.
        if (column.Pinned != Pinned.None) RebuildLayoutSnapshot();
        ChromeChanged();
        return true;
    }

    // The resize is over: the zones' cells follow (the columns' window, when they are virtualized), and the app is told.
    private void ColumnResized(GridColumn<TItem> column)
    {
        RebuildLayoutSnapshot();
        Changed();
        OnColumnResized?.Invoke(new ColumnResizedData<TItem> { Column = column, DataField = column.DataField, Width = column.Width });
    }
}
