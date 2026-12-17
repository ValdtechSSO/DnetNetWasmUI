using System;
using System.Collections.Generic;
using System.Linq;
using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;
using Dnet.NetWasm.Components.Grid.Infrastructure.Enums;

namespace Dnet.NetWasm.Components.Grid.Infrastructure.Models
{
    /// <summary>A message between the parts of a grid.</summary>
    public class BlGridActionMessage<T>
    {
        /// <summary>Who sent it.</summary>
        public BlGridMessageEmitter Emitter { get; set; }

        /// <summary>Its data.</summary>
        public T? Data { get; set; }

        /// <summary>The row it concerns.</summary>
        public long RowNodeId { get; set; }

        /// <summary>Its type.</summary>
        public int Type { get; set; }
    }

    /// <summary>An element's rectangle. Kept for compatibility with Dnet.Blazor's interop models.</summary>
    public class ClientRectValues
    {
        /// <summary>The left edge.</summary>
        public double X { get; set; }

        /// <summary>The top edge.</summary>
        public double Y { get; set; }

        /// <summary>The width.</summary>
        public double Width { get; set; }

        /// <summary>The height.</summary>
        public double Height { get; set; }

        /// <summary>The top edge.</summary>
        public double Top { get; set; }

        /// <summary>The bottom edge.</summary>
        public double Bottom { get; set; }

        /// <summary>The left edge.</summary>
        public double Left { get; set; }

        /// <summary>The right edge.</summary>
        public double Right { get; set; }
    }

    /// <summary>
    /// Snapshot of the Grid work performed by the virtual data pipeline. It is intended for tests and opt-in diagnostics, not for
    /// per-row logging.
    /// </summary>
    public sealed class GridDiagnostics
    {
        /// <summary>Items requests started.</summary>
        public long VirtualRequestsStarted { get; init; }

        /// <summary>Items requests cancelled by a newer one.</summary>
        public long VirtualRequestsCancelled { get; init; }

        /// <summary>Responses discarded because a newer request was made.</summary>
        public long VirtualResponsesDiscarded { get; init; }

        /// <summary>Responses applied.</summary>
        public long VirtualResponsesApplied { get; init; }

        /// <summary>Time spent waiting for responses.</summary>
        public long VirtualRefreshDurationMilliseconds { get; init; }

        /// <summary>The number of rows.</summary>
        public int TotalItemCount { get; init; }

        /// <summary>Rows before the rendered window.</summary>
        public int ItemsBefore { get; init; }

        /// <summary>The window's capacity.</summary>
        public int VisibleItemCapacity { get; init; }

        /// <summary>Rows rendered.</summary>
        public int RenderedItemCount { get; init; }

        /// <summary>The overscan in use.</summary>
        public int OverscanCount { get; init; }

        /// <summary>Cells mounted in the zones (there is no row element: every cell is an item of its zone's grid).</summary>
        public int MountedCellCount { get; init; }

        /// <summary>
        /// Cells whose attributes or texts changed since the grid was built. A cell whose values stay the same is not written, so this
        /// counts the cells that reached the DOM.
        /// </summary>
        public long CellUpdateCount { get; init; }
    }

    /// <summary>A grouping change.</summary>
    public class GroupModel
    {
        /// <summary>Added or removed.</summary>
        public GroupOperation Operation { get; set; }

        /// <summary>The column.</summary>
        public string? ColumnName { get; set; }
    }

    /// <summary>
    /// Immutable, render-ready partition of the column layout. Rebuilt only when definitions or layout options change so the render
    /// path does not sort and split columns repeatedly.
    /// </summary>
    internal sealed class GridLayoutSnapshot<TItem>
    {
        private GridLayoutSnapshot(
            List<GridColumn<TItem>> orderedColumns,
            List<GridColumn<TItem>> centerColumns,
            List<GridColumn<TItem>> pinnedLeftColumns,
            List<GridColumn<TItem>> pinnedRightColumns,
            Dictionary<int, GridColumn<TItem>> columnsById,
            Dictionary<string, GridColumn<TItem>> columnsByDataField,
            string pinnedLeftTemplateColumns,
            string pinnedRightTemplateColumns,
            int pinnedLeftWidth,
            int pinnedRightWidth)
        {
            OrderedColumns = orderedColumns;
            CenterColumns = centerColumns;
            PinnedLeftColumns = pinnedLeftColumns;
            PinnedRightColumns = pinnedRightColumns;
            ColumnsById = columnsById;
            ColumnsByDataField = columnsByDataField;
            PinnedLeftTemplateColumns = pinnedLeftTemplateColumns;
            PinnedRightTemplateColumns = pinnedRightTemplateColumns;
            PinnedLeftWidth = pinnedLeftWidth;
            PinnedRightWidth = pinnedRightWidth;
        }

        public List<GridColumn<TItem>> OrderedColumns { get; }

        public List<GridColumn<TItem>> CenterColumns { get; }

        public List<GridColumn<TItem>> PinnedLeftColumns { get; }

        public List<GridColumn<TItem>> PinnedRightColumns { get; }

        public IReadOnlyDictionary<int, GridColumn<TItem>> ColumnsById { get; }

        public IReadOnlyDictionary<string, GridColumn<TItem>> ColumnsByDataField { get; }

        public string PinnedLeftTemplateColumns { get; }

        public string PinnedRightTemplateColumns { get; }

        public int PinnedLeftWidth { get; }

        public int PinnedRightWidth { get; }

        public string GetCenterTemplateColumns(bool includeCheckbox, bool includeGrouping, int groupingColumnWidth)
        {
            var templates = new List<string>(CenterColumns.Count + 2);
            if (includeCheckbox) templates.Add("40px");
            if (includeGrouping) templates.Add(Px(groupingColumnWidth));
            templates.AddRange(CenterColumns.Select(column => Grows(column) ? "minmax(" + Px(column.Width) + ", 1fr)" : Px(column.Width)));
            return string.Join(" ", templates);
        }

        public int[] GetCenterColumnWidths()
        {
            var widths = new int[CenterColumns.Count];
            for (var i = 0; i < CenterColumns.Count; i++) widths[i] = CenterColumns[i].Width;
            return widths;
        }

        /// <summary>
        /// Builds a shared, fixed-width template for the responsive header and body. CSS Grid cannot infer a common content width
        /// from two independent grid containers, so the template is calculated once from loaded rows.
        /// </summary>
        public string GetResponsiveContentTemplateColumns(
            IEnumerable<RowNode<TItem>> rowNodes,
            bool includeCheckbox,
            bool includeGrouping,
            int groupingColumnWidth,
            int maximumColumnWidth,
            out int totalWidth) =>
            GetResponsiveContentTemplateColumns(rowNodes, includeCheckbox, includeGrouping, groupingColumnWidth, maximumColumnWidth, out totalWidth, out _);

        public string GetResponsiveContentTemplateColumns(
            IEnumerable<RowNode<TItem>> rowNodes,
            bool includeCheckbox,
            bool includeGrouping,
            int groupingColumnWidth,
            int maximumColumnWidth,
            out int totalWidth,
            out int[] columnWidths)
        {
            var templates = new List<string>(CenterColumns.Count + 2);
            columnWidths = new int[CenterColumns.Count];
            totalWidth = 0;
            if (includeCheckbox)
            {
                templates.Add("40px");
                totalWidth += 40;
            }

            if (includeGrouping)
            {
                templates.Add(Px(groupingColumnWidth));
                totalWidth += groupingColumnWidth;
            }

            for (var i = 0; i < CenterColumns.Count; i++)
            {
                var column = CenterColumns[i];
                var width = GetResponsiveContentWidth(column, rowNodes, maximumColumnWidth);
                columnWidths[i] = width;
                templates.Add(Grows(column) ? "minmax(" + Px(width) + ", 1fr)" : Px(width));
                totalWidth += width;
            }

            return string.Join(" ", templates);
        }

        public static GridLayoutSnapshot<TItem> Create(List<GridColumn<TItem>> columns, GridOptions<TItem> options)
        {
            var ordered = columns.OrderBy(column => column.ColumnOrder).ToList();
            var visible = ordered.Where(column => !column.Hide).ToList();
            var center = visible.Where(column => column.Pinned == Pinned.None).ToList();
            var left = visible.Where(column => column.Pinned == Pinned.Left).ToList();
            var right = visible.Where(column => column.Pinned == Pinned.Right).ToList();
            var byId = new Dictionary<int, GridColumn<TItem>>();
            var byDataField = new Dictionary<string, GridColumn<TItem>>();
            foreach (var column in ordered)
            {
                byId[column.ColumnId] = column;
                byDataField[column.DataField] = column;
            }

            var leftTemplate = BuildFixedTemplate(left, options.CheckboxSelectionColumn && options.CheckboxSelectionPinned);
            var rightTemplate = BuildFixedTemplate(right, false);
            return new GridLayoutSnapshot<TItem>(ordered, center, left, right, byId, byDataField, leftTemplate, rightTemplate,
                left.Sum(column => column.Width) + (options.CheckboxSelectionPinned ? 40 : 0),
                right.Sum(column => column.Width));
        }

        private static string BuildFixedTemplate(IEnumerable<GridColumn<TItem>> columns, bool includeCheckbox)
        {
            var templates = new List<string>();
            if (includeCheckbox) templates.Add("40px");
            templates.AddRange(columns.Select(column => Px(column.Width)));
            return string.Join(" ", templates);
        }

        // A column the user resized keeps the width it was given instead of taking free space (ADR-0021).
        private static bool Grows(GridColumn<TItem> column) => column.CanGrow == 1 && !column.UserSized;

        private static int GetResponsiveContentWidth(GridColumn<TItem> column, IEnumerable<RowNode<TItem>> rowNodes, int maximumColumnWidth)
        {
            if (column.UserSized) return column.Width;
            var longestTextLength = GetHeaderTextLength(column);
            foreach (var rowNode in rowNodes)
            {
                if (rowNode.IsGroup || rowNode.RowData is null || column.CellDataFn is null) continue;
                var cellParams = new CellParams<TItem> { RowData = rowNode.RowData, GridColumn = column, RowNode = rowNode };
                var value = column.CellDataFn(cellParams)?.ToString() ?? string.Empty;
                longestTextLength = Math.Max(longestTextLength, value.Length);
            }

            const int cellHorizontalPadding = 24;
            const int averageCharacterWidth = 8;
            var requestedWidth = longestTextLength * averageCharacterWidth + cellHorizontalPadding;
            var minimumWidth = Math.Max(column.Width, column.MinWidth ?? 0);
            var maximumWidth = Math.Max(minimumWidth, Math.Min(maximumColumnWidth, column.MaxWidth ?? maximumColumnWidth));
            return Math.Clamp(Math.Max(minimumWidth, requestedWidth), minimumWidth, maximumWidth);
        }

        private static int GetHeaderTextLength(GridColumn<TItem> column)
        {
            var sortAndFilterAffordanceLength = column.Sortable || column.EnableAdvancedFilter ? 4 : 0;
            return (column.HeaderName?.Length ?? 0) + sortAndFilterAffordanceLength;
        }

        private static string Px(int value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture) + "px";
    }
}

namespace Dnet.NetWasm
{
    /// <summary>A horizontal scroll reported by the grid's script.</summary>
    public class ScrollInfo
    {
        /// <summary>The largest scroll offset.</summary>
        public double MaxScrollLeft { get; set; }

        /// <summary>The gesture's horizontal distance.</summary>
        public double DeltaX { get; set; }

        /// <summary>The scroll offset.</summary>
        public double ElementScrollLeft { get; set; }
    }
}
