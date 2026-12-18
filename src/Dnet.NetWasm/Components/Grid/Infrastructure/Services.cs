using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
#if NET8_0_OR_GREATER
using System.Runtime.InteropServices;
#endif
using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;
using Dnet.NetWasm.Components.Grid.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Grid.Infrastructure.Models;
using Dnet.NetWasm.Infrastructure.Models.SearchModels;
using Dnet.NetWasm.Infrastructure.Models.SearchModels.FilterModels;

namespace Dnet.NetWasm.Components.Grid.Infrastructure.Services
{
    /// <summary>The grid's simple filters: every filter must match (contains, case-insensitive; dates by the column's format). Port of Dnet.Blazor's <c>Filtering&lt;TItem&gt;</c>.</summary>
    /// <remarks>
    /// The service remembers its last pass over a tree without groups. When the next filters are stricter on the same tree
    /// (a column's text gains characters, or another column gets a filter), only the rows that passed are tested again: the others
    /// fail the stricter filters too. With one text filter it also keeps those rows' texts, so a longer text is searched in them
    /// without reading the rows again. The grid starts over when it rebuilds its rows (new data, <c>RefreshDataAsync</c>). The rows'
    /// data are assumed not to change in place between two passes without such a rebuild.
    /// </remarks>
    public class Filtering<TItem> : IFiltering<TItem>
    {
        private static readonly CultureInfo InvariantCulture = CultureInfo.InvariantCulture;

        private TreeRowNode<TItem>? lastTree;
        private int lastRowCount;
        private CultureInfo? lastCulture;
        private List<CompiledFilter>? lastFilters;
        private List<TreeRowNode<TItem>>? lastShown;
        // With one text filter, the cell texts of lastShown, in order: the rows that passed are spread over the heap, and reaching a
        // row's text through its node and data costs more than the search.
        private List<string>? lastTexts;

        /// <inheritdoc />
        public TreeRowNode<TItem> FilterBy(TreeRowNode<TItem> tree, List<FilterModel> filters, List<GridColumn<TItem>> gridColumns, CellParams<TItem> cellParams)
        {
            var compiledFilters = filters == null || filters.Count == 0 ? null : PrecompileFilters(filters, gridColumns);
            if (compiledFilters == null || compiledFilters.Count == 0)
            {
                // Reset the visibility: no filter applies.
                ResetVisibilityState(tree);
                Forget();
                return tree;
            }

            // Filtering writes every node below the root, so only the root is reset (a separate pass over a million nodes is skipped).
            if (tree.Data != null) tree.Data.Show = true;
            var children = tree.Children!;
            var narrows = Narrows(tree, compiledFilters);
            var single = compiledFilters.Count == 1 && compiledFilters[0].FilterType == FilterType.Contains ? compiledFilters[0] : null;
            var shown = new List<TreeRowNode<TItem>>();
            List<string>? texts;
            var grouped = false;
            if (narrows && single != null && lastTexts != null && lastFilters!.Count == 1 && ReferenceEquals(lastFilters[0].GridColumn, single.GridColumn))
            {
                // A longer text in the same filter: searched in the kept texts of the rows that passed.
                texts = new List<string>();
                for (var i = 0; i < lastShown!.Count; i++)
                {
                    var text = lastTexts[i];
                    var show = TextSearch.IndexOfIgnoreCase(text, single.ProcessedFilter, single.AsciiUpper) >= 0;
                    var leaf = lastShown[i];
                    leaf.Data!.Show = show;
                    if (!show) continue;
                    shown.Add(leaf);
                    texts.Add(text);
                }
            }
            else
            {
                var candidates = narrows ? lastShown! : children;
                texts = single != null ? new List<string>() : null;
                // A loop over the rows, not a call per row: a group is filtered recursively, a row in place.
                for (var i = 0; i < candidates.Count; i++)
                {
                    var child = candidates[i];
                    var data = child.Data!;
                    if (data.IsGroup)
                    {
                        grouped = true;
                        Show(child, compiledFilters, cellParams);
                        continue;
                    }

                    bool show;
                    if (texts != null)
                    {
                        cellParams.RowData = data.RowData;
                        cellParams.RowNode = data;
                        cellParams.GridColumn = single!.GridColumn;
                        var value = single.GridColumn.CellDataFn!(cellParams);
                        if (value is string text)
                        {
                            show = text.Length > 0 && TextSearch.IndexOfIgnoreCase(text, single.ProcessedFilter, single.AsciiUpper) >= 0;
                            if (show) texts.Add(text);
                        }
                        else
                        {
                            show = value != null && EvaluateFilter(value, single);
                            // Only texts are kept: a shown number has none.
                            if (show) texts = null;
                        }
                    }
                    else
                    {
                        show = ApplyFiltersToLeaf(child, compiledFilters, cellParams);
                    }

                    data.Show = show;
                    if (show) shown.Add(child);
                }
            }

            if (grouped)
            {
                Forget();
            }
            else
            {
                lastTree = tree;
                lastRowCount = children.Count;
                lastCulture = CultureInfo.CurrentCulture;
                lastFilters = compiledFilters;
                lastShown = shown;
                lastTexts = texts;
            }

            return tree;
        }

        // Forgets the last pass: the next one tests every row (the grid calls it when it rebuilds its rows).
        internal void Forget()
        {
            lastTree = null;
            lastFilters = null;
            lastShown = null;
            lastTexts = null;
            lastCulture = null;
        }

        // Re-evaluates the current filters on a small batch of changed leaves when the active filters match the last pass on `tree`.
        internal bool TryUpdateNodes(TreeRowNode<TItem> tree, List<TreeRowNode<TItem>> changed, List<FilterModel> filters,
            List<GridColumn<TItem>> gridColumns, CellParams<TItem> cellParams, out bool visibilityChanged)
        {
            visibilityChanged = false;
            var children = tree.Children;
            if (!ReferenceEquals(tree, lastTree) || lastFilters == null || children == null || children.Count != lastRowCount
                || !ReferenceEquals(CultureInfo.CurrentCulture, lastCulture))
                return false;
            var compiled = filters == null || filters.Count == 0 ? null : PrecompileFilters(filters, gridColumns);
            if (compiled == null || compiled.Count != lastFilters.Count) return false;
            for (var i = 0; i < compiled.Count; i++)
            {
                if (!ReferenceEquals(compiled[i].GridColumn, lastFilters[i].GridColumn)
                    || compiled[i].FilterType != lastFilters[i].FilterType
                    || !string.Equals(compiled[i].ProcessedFilter, lastFilters[i].ProcessedFilter, StringComparison.Ordinal))
                    return false;
            }

            // Narrowing cache is invalidated when leaf texts change, but lastTree/lastFilters stay valid for subsequent live batches.
            lastShown = null;
            lastTexts = null;
            for (var i = 0; i < changed.Count; i++)
            {
                var node = changed[i];
                var data = node.Data!;
                var show = ApplyFiltersToLeaf(node, compiled, cellParams);
                if (data.Show != show)
                {
                    data.Show = show;
                    visibilityChanged = true;
                }
            }

            return true;
        }

        // The new filters are stricter than the last ones on the same rows: every last filter has a new one on its column whose text
        // contains its text (dates: the same day). Ignoring case, a cell that contains the longer text contains the shorter one.
        private bool Narrows(TreeRowNode<TItem> tree, List<CompiledFilter> filters)
        {
            var children = tree.Children!;
            if (!ReferenceEquals(tree, lastTree) || lastFilters == null || lastShown == null || children.Count != lastRowCount
                || (children.Count > 0 && children[0].Data!.IsGroup) || !ReferenceEquals(CultureInfo.CurrentCulture, lastCulture))
                return false;
            foreach (var last in lastFilters)
            {
                var stricter = filters.Exists(filter => ReferenceEquals(filter.GridColumn, last.GridColumn) && filter.FilterType == last.FilterType
                    && (last.FilterType == FilterType.Contains
                        ? filter.ProcessedFilter.IndexOf(last.ProcessedFilter, StringComparison.OrdinalIgnoreCase) >= 0
                        : string.Equals(filter.ProcessedFilter, last.ProcessedFilter, StringComparison.OrdinalIgnoreCase)));
                if (!stricter) return false;
            }

            return true;
        }

        private static void ResetVisibilityState(TreeRowNode<TItem> tree)
        {
            if (tree.Data != null) tree.Data.Show = true;
            var children = tree.Children;
            if (children == null) return;
            for (var i = 0; i < children.Count; i++)
            {
                var child = children[i];
                if (child.Children is { Count: > 0 }) ResetVisibilityState(child);
                else if (child.Data != null) child.Data.Show = true;
            }
        }

        private static List<CompiledFilter> PrecompileFilters(List<FilterModel> filters, List<GridColumn<TItem>> gridColumns)
        {
            var compiledFilters = new List<CompiledFilter>(filters.Count);
            var columnDictionary = gridColumns.ToDictionary(col => col.DataField, col => col);
            foreach (var filter in filters)
            {
                if (string.IsNullOrWhiteSpace(filter.Filter)) continue;
                if (!columnDictionary.TryGetValue(filter.DataDield!, out var gridColumn)) continue;
                var compiledFilter = new CompiledFilter { GridColumn = gridColumn, OriginalFilter = filter.Filter! };
                switch (gridColumn.CellDataType)
                {
                    case CellDataType.Text:
                    case CellDataType.Number:
                    case CellDataType.Boolean:
                        compiledFilter.ProcessedFilter = filter.Filter!;
                        compiledFilter.AsciiUpper = TextSearch.AsciiUpper(filter.Filter!);
                        compiledFilter.FilterType = FilterType.Contains;
                        break;
                    case CellDataType.Date:
                        if (!DateTime.TryParse(filter.Filter, InvariantCulture, DateTimeStyles.None, out var filterDate)) continue;
                        compiledFilter.FilterDate = filterDate;
                        compiledFilter.ProcessedFilter = filterDate.ToString(gridColumn.DateFormat ?? "yyyy-MM-dd");
                        compiledFilter.FilterType = FilterType.DateEquals;
                        break;
                    default:
                        continue;
                }

                compiledFilters.Add(compiledFilter);
            }

            return compiledFilters;
        }

        private static bool Show(TreeRowNode<TItem> tree, List<CompiledFilter> compiledFilters, CellParams<TItem> cellParams)
        {
            if (!tree.Data!.IsGroup)
            {
                tree.Data.Show = ApplyFiltersToLeaf(tree, compiledFilters, cellParams);
                return tree.Data.Show;
            }

            // A group is visible when at least one child is; every child is processed so each gets its state.
            var hasVisibleChild = false;
            foreach (var child in tree.Children!)
            {
                if (Show(child, compiledFilters, cellParams)) hasVisibleChild = true;
            }

            tree.Data.Show = hasVisibleChild;
            return tree.Data.Show;
        }

        private static bool ApplyFiltersToLeaf(TreeRowNode<TItem> tree, List<CompiledFilter> compiledFilters, CellParams<TItem> cellParams)
        {
            var data = tree.Data!;
            cellParams.RowData = data.RowData;
            cellParams.RowNode = data;
            for (var i = 0; i < compiledFilters.Count; i++)
            {
                var filter = compiledFilters[i];
                cellParams.GridColumn = filter.GridColumn;
                var cellValue = filter.GridColumn.CellDataFn!(cellParams);
                if (cellValue == null || !EvaluateFilter(cellValue, filter)) return false;
            }

            return true;
        }

        private static bool EvaluateFilter(object cellValue, CompiledFilter filter)
        {
            if (filter.FilterType == FilterType.Contains)
            {
                // A text is its own ToString().
                if (cellValue is string text) return text.Length > 0 && TextSearch.IndexOfIgnoreCase(text, filter.ProcessedFilter, filter.AsciiUpper) >= 0;
                if (cellValue is int or long or double or float or decimal) return NumberContains(cellValue, filter);
            }

            var cellDataString = cellValue.ToString();
            if (string.IsNullOrEmpty(cellDataString)) return false;
            return filter.FilterType switch
            {
                FilterType.Contains => TextSearch.IndexOfIgnoreCase(cellDataString!, filter.ProcessedFilter, filter.AsciiUpper) >= 0,
                FilterType.DateEquals => EvaluateDateFilter(cellDataString!, filter),
                _ => true,
            };
        }

        // A number's text, as ToString() writes it, goes into a buffer instead of a new string per row.
        private static bool NumberContains(object cellValue, CompiledFilter filter)
        {
            Span<char> buffer = stackalloc char[48];
            if (!NumberText.TryFormatNumber(cellValue, buffer, out var written))
            {
                var fallback = cellValue.ToString();
                return !string.IsNullOrEmpty(fallback)
                    && TextSearch.IndexOfIgnoreCase(fallback!, filter.ProcessedFilter, filter.AsciiUpper) >= 0;
            }

            return written > 0
                && buffer.Slice(0, written).IndexOf(filter.ProcessedFilter.AsSpan(), StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool EvaluateDateFilter(string cellData, CompiledFilter filter)
        {
            if (!DateTime.TryParse(cellData, InvariantCulture, DateTimeStyles.None, out var cellDate)) return false;
            var cellDateFormatted = cellDate.ToString(filter.GridColumn.DateFormat ?? "yyyy-MM-dd");
            return string.Equals(cellDateFormatted, filter.ProcessedFilter, StringComparison.OrdinalIgnoreCase);
        }

        private sealed class CompiledFilter
        {
            public GridColumn<TItem> GridColumn { get; set; } = null!;

            public string OriginalFilter { get; set; } = "";

            public string ProcessedFilter { get; set; } = "";

            // The filter in upper case when it is ASCII, for TextSearch; null otherwise.
            public string? AsciiUpper { get; set; }

            public DateTime? FilterDate { get; set; }

            public FilterType FilterType { get; set; }
        }

        private enum FilterType
        {
            Contains,
            DateEquals,
        }
    }

    /// <summary>The grid's sorting by the column's data type. Port of Dnet.Blazor's <c>Sorting&lt;TItem&gt;</c>.</summary>
    public class Sorting<TItem> : ISorting<TItem>
    {
        private static readonly CultureInfo InvariantCulture = CultureInfo.InvariantCulture;

        private enum SortKeyKind { None, Double, Long, Decimal, String, StringDescending }

        private TreeRowNode<TItem>? lastTree;
        private List<TreeRowNode<TItem>>? lastSortedChildren;
        private List<TreeRowNode<TItem>>? scratchChildren;
        private GridColumn<TItem>? lastColumn;
        private SortOrder lastSortOrder;
        private CultureInfo? lastCulture;
        private int lastCount;
        private SortKeyKind lastKeyKind;
        private double[]? lastDoubleKeys;
        private double[]? scratchDoubleKeys;
        private long[]? lastLongKeys;
        private long[]? scratchLongKeys;
        private decimal[]? lastDecimalKeys;
        private decimal[]? scratchDecimalKeys;
        private string[]? lastStringKeys;
        private string[]? scratchStringKeys;
        // What a sort reads and writes besides its keys: the rows' positions, the texts before they are ordered and their
        // packed form, and a decimal column's values. Like the keys and the list of the previous sort, they are kept for the
        // next one, so sorting a million rows again allocates none of them. While they wait they hold no row and no text.
        private int[]? scratchPositions;
        private string[]? scratchRawKeys;
        private ulong[]? scratchPackedKeys;
        private object?[]? scratchValues;

        internal void Forget()
        {
            // The keys of the order that is forgotten are the next sort's buffers. The texts are released: only the array is kept.
            if (lastDoubleKeys != null) scratchDoubleKeys = lastDoubleKeys;
            if (lastLongKeys != null) scratchLongKeys = lastLongKeys;
            if (lastDecimalKeys != null) scratchDecimalKeys = lastDecimalKeys;
            if (lastStringKeys != null)
            {
                Array.Clear(lastStringKeys, 0, lastStringKeys.Length);
                scratchStringKeys = lastStringKeys;
            }

            lastTree = null;
            lastSortedChildren = null;
            lastColumn = null;
            lastCulture = null;
            lastCount = 0;
            lastKeyKind = SortKeyKind.None;
            lastDoubleKeys = null;
            lastLongKeys = null;
            lastDecimalKeys = null;
            lastStringKeys = null;
        }

        /// <inheritdoc />
        public void UpdateOrder(List<GridColumn<TItem>> gridColumns, GridColumn<TItem> gridColumn)
        {
            var sortStatus = gridColumn.SortStatus;
            foreach (var col in gridColumns) col.SortStatus = SortOrder.None;
            gridColumn.SortStatus = sortStatus switch
            {
                SortOrder.None => SortOrder.Ascending,
                SortOrder.Ascending => SortOrder.Descending,
                SortOrder.Descending => SortOrder.None,
                _ => gridColumn.SortStatus,
            };
        }

        /// <inheritdoc />
        public TreeRowNode<TItem> SortBy(TreeRowNode<TItem> tree, GridColumn<TItem> gridColumn, CellParams<TItem> cellParams)
        {
            if (tree.Children!.Count > 0 && !tree.Children[0].Data!.IsGroup)
            {
                tree.Children = SortNodes(tree, tree.Children, gridColumn, false, cellParams);
            }
            else
            {
                Forget();
                foreach (var child in tree.Children) SortBy(child, gridColumn, cellParams);
            }

            return tree;
        }

        /// <inheritdoc />
        public TreeRowNode<TItem> SortGroupingBy(TreeRowNode<TItem> tree, GridColumn<TItem> gridColumn, CellParams<TItem> cellParams)
        {
            Forget();
            if (tree.Children!.Count > 0 && tree.Children[0].ColumnName == gridColumn.DataField)
            {
                tree.Children = SortNodes(null, tree.Children, gridColumn, true, cellParams);
            }
            else
            {
                foreach (var child in tree.Children) SortGroupingBy(child, gridColumn, cellParams);
            }

            return tree;
        }

        // Locates the current indices of `changed` inside the cached sorted list before their RowData is overwritten.
        // Returns null when the cache cannot be used or an equal-key run exceeds the probe limit (caller falls back to linear merge).
        internal int[]? CaptureOldPositions(TreeRowNode<TItem> tree, GridColumn<TItem> gridColumn, CellParams<TItem> cellParams,
            List<TreeRowNode<TItem>> changed)
        {
#if NET8_0_OR_GREATER
            var oldChildren = tree.Children;
            if (!ReferenceEquals(tree, lastTree) || oldChildren == null || !ReferenceEquals(oldChildren, lastSortedChildren)
                || oldChildren.Count != lastCount || !ReferenceEquals(gridColumn, lastColumn)
                || gridColumn.SortStatus != lastSortOrder || !ReferenceEquals(CultureInfo.CurrentCulture, lastCulture)
                || lastKeyKind == SortKeyKind.None || changed.Count == 0 || changed.Count >= lastCount)
                return null;

            var descending = lastSortOrder == SortOrder.Descending;
            cellParams.GridColumn = gridColumn;
            var hyphenMinus = NumberText.HyphenMinus();
            var decimalSeparator = NumberText.ReadableDecimalSeparator();
            var k = changed.Count;
            var positions = new int[k];
            switch (lastKeyKind)
            {
                case SortKeyKind.Double:
                    var typedDoubles = gridColumn.SortsByTypedDouble;
                    if (!typedDoubles && !(hyphenMinus && decimalSeparator && NumberFormatInfo.CurrentInfo.PositiveSign == "+")) return null;
                    for (var i = 0; i < k; i++)
                    {
                        var node = changed[i];
                        cellParams.RowData = node.Data!.RowData;
                        var data = typedDoubles ? null : gridColumn.CellDataFn!(cellParams);
                        double key;
                        if (typedDoubles) key = gridColumn.TypedDoubleKey(node.Data.RowData);
                        else if (data is null) key = double.NegativeInfinity;
                        else if (data is double value && NumberText.IsExactDecimal(value)) key = value;
                        else return null;
                        if (!TryFindNodeIndex<double, DoubleOrder>(oldChildren, lastDoubleKeys!, node, descending ? -key : key, out positions[i]))
                            return null;
                    }
                    break;
                case SortKeyKind.Long:
                    for (var i = 0; i < k; i++)
                    {
                        var node = changed[i];
                        cellParams.RowData = node.Data!.RowData;
                        var raw = gridColumn.HasTypedData ? gridColumn.TypedLongKey(node.Data.RowData) : UntypedLongKey(gridColumn, cellParams, hyphenMinus);
                        if (!TryFindNodeIndex<long, LongOrder>(oldChildren, lastLongKeys!, node, Reversed(raw, descending), out positions[i]))
                            return null;
                    }
                    break;
                case SortKeyKind.Decimal:
                    for (var i = 0; i < k; i++)
                    {
                        var node = changed[i];
                        cellParams.RowData = node.Data!.RowData;
                        var data = gridColumn.CellDataFn!(cellParams);
                        var key = data == null ? decimal.MinValue : ParseDecimal(data, hyphenMinus, decimalSeparator);
                        if (!TryFindNodeIndex<decimal, DecimalOrder>(oldChildren, lastDecimalKeys!, node, descending ? -key : key, out positions[i]))
                            return null;
                    }
                    break;
                case SortKeyKind.String:
                    for (var i = 0; i < k; i++)
                    {
                        var node = changed[i];
                        cellParams.RowData = node.Data!.RowData;
                        var key = gridColumn.CellDataFn!(cellParams)?.ToString() ?? string.Empty;
                        if (!TryFindNodeIndex<string, StringOrder>(oldChildren, lastStringKeys!, node, key, out positions[i]))
                            return null;
                    }
                    break;
                case SortKeyKind.StringDescending:
                    for (var i = 0; i < k; i++)
                    {
                        var node = changed[i];
                        cellParams.RowData = node.Data!.RowData;
                        var key = gridColumn.CellDataFn!(cellParams)?.ToString() ?? string.Empty;
                        if (!TryFindNodeIndex<string, StringDescOrder>(oldChildren, lastStringKeys!, node, key, out positions[i]))
                            return null;
                    }
                    break;
                default:
                    return null;
            }

            Array.Sort(positions);
            return positions;
#else
            return null;
#endif
        }

        // Re-sorts a small batch of changed leaves by extracting and sorting only their keys and merging them with the cached
        // sorted keys of the unchanged rows (bulk Span.CopyTo when `removePositions` is provided, else linear merge).
        // When `oldRowNodes` and `nextRowNodes` are supplied on an unfiltered view, `nextRowNodes` is populated in the same pass.
        internal bool TryResortChanged(TreeRowNode<TItem> tree, GridColumn<TItem> gridColumn, CellParams<TItem> cellParams,
            List<TreeRowNode<TItem>> changed, int[]? removePositions = null,
            List<RowNode<TItem>>? oldRowNodes = null, List<RowNode<TItem>>? nextRowNodes = null)
        {
            var oldChildren = tree.Children;
            if (!ReferenceEquals(tree, lastTree) || oldChildren == null || !ReferenceEquals(oldChildren, lastSortedChildren)
                || oldChildren.Count != lastCount || !ReferenceEquals(gridColumn, lastColumn)
                || gridColumn.SortStatus != lastSortOrder || !ReferenceEquals(CultureInfo.CurrentCulture, lastCulture)
                || lastKeyKind == SortKeyKind.None || changed.Count == 0 || changed.Count >= lastCount)
                return false;

            var descending = lastSortOrder == SortOrder.Descending;
            cellParams.GridColumn = gridColumn;
            var hyphenMinus = NumberText.HyphenMinus();
            var decimalSeparator = NumberText.ReadableDecimalSeparator();
            var k = changed.Count;
            var changedNodes = new TreeRowNode<TItem>[k];
            for (var i = 0; i < k; i++) changedNodes[i] = changed[i];

            switch (lastKeyKind)
            {
                case SortKeyKind.Double:
                {
                    var typedDoubles = gridColumn.SortsByTypedDouble;
                    if (!typedDoubles && !(hyphenMinus && decimalSeparator && NumberFormatInfo.CurrentInfo.PositiveSign == "+")) return false;
                    var changedKeys = new double[k];
                    for (var i = 0; i < k; i++)
                    {
                        cellParams.RowData = changedNodes[i].Data!.RowData;
                        var data = typedDoubles ? null : gridColumn.CellDataFn!(cellParams);
                        double key;
                        if (typedDoubles) key = gridColumn.TypedDoubleKey(changedNodes[i].Data!.RowData);
                        else if (data is null) key = double.NegativeInfinity;
                        else if (data is double value && NumberText.IsExactDecimal(value)) key = value;
                        else return false;
                        changedKeys[i] = descending ? -key : key;
                    }

                    Array.Sort(changedKeys, changedNodes);
                    var nextKeys = AcquireBuffer(ref scratchDoubleKeys, lastCount);
                    var nextChildren = Merge<double, DoubleOrder>(oldChildren, lastDoubleKeys!, changedNodes, changedKeys, nextKeys,
                        removePositions, oldRowNodes, nextRowNodes);
                    scratchDoubleKeys = lastDoubleKeys;
                    lastDoubleKeys = nextKeys;
                    CommitMerged(tree, oldChildren, nextChildren);
                    return true;
                }
                case SortKeyKind.Long:
                {
                    var changedKeys = new long[k];
                    for (var i = 0; i < k; i++)
                    {
                        cellParams.RowData = changedNodes[i].Data!.RowData;
                        var raw = gridColumn.HasTypedData
                            ? gridColumn.TypedLongKey(changedNodes[i].Data!.RowData)
                            : UntypedLongKey(gridColumn, cellParams, hyphenMinus);
                        changedKeys[i] = Reversed(raw, descending);
                    }

                    Array.Sort(changedKeys, changedNodes);
                    var nextKeys = AcquireBuffer(ref scratchLongKeys, lastCount);
                    var nextChildren = Merge<long, LongOrder>(oldChildren, lastLongKeys!, changedNodes, changedKeys, nextKeys,
                        removePositions, oldRowNodes, nextRowNodes);
                    scratchLongKeys = lastLongKeys;
                    lastLongKeys = nextKeys;
                    CommitMerged(tree, oldChildren, nextChildren);
                    return true;
                }
                case SortKeyKind.Decimal:
                {
                    var changedKeys = new decimal[k];
                    for (var i = 0; i < k; i++)
                    {
                        cellParams.RowData = changedNodes[i].Data!.RowData;
                        var data = gridColumn.CellDataFn!(cellParams);
                        var key = data == null ? decimal.MinValue : ParseDecimal(data, hyphenMinus, decimalSeparator);
                        changedKeys[i] = descending ? -key : key;
                    }

                    Array.Sort(changedKeys, changedNodes);
                    var nextKeys = AcquireBuffer(ref scratchDecimalKeys, lastCount);
                    var nextChildren = Merge<decimal, DecimalOrder>(oldChildren, lastDecimalKeys!, changedNodes, changedKeys, nextKeys,
                        removePositions, oldRowNodes, nextRowNodes);
                    scratchDecimalKeys = lastDecimalKeys;
                    lastDecimalKeys = nextKeys;
                    CommitMerged(tree, oldChildren, nextChildren);
                    return true;
                }
                case SortKeyKind.String:
                {
                    var changedKeys = new string[k];
                    for (var i = 0; i < k; i++)
                    {
                        cellParams.RowData = changedNodes[i].Data!.RowData;
                        changedKeys[i] = gridColumn.CellDataFn!(cellParams)?.ToString() ?? string.Empty;
                    }

                    Array.Sort(changedKeys, changedNodes);
                    var nextKeys = AcquireBuffer(ref scratchStringKeys, lastCount);
                    var nextChildren = Merge<string, StringOrder>(oldChildren, lastStringKeys!, changedNodes, changedKeys, nextKeys,
                        removePositions, oldRowNodes, nextRowNodes);
                    scratchStringKeys = lastStringKeys;
                    lastStringKeys = nextKeys;
                    CommitMerged(tree, oldChildren, nextChildren);
                    return true;
                }
                case SortKeyKind.StringDescending:
                {
                    var changedKeys = new string[k];
                    for (var i = 0; i < k; i++)
                    {
                        cellParams.RowData = changedNodes[i].Data!.RowData;
                        changedKeys[i] = gridColumn.CellDataFn!(cellParams)?.ToString() ?? string.Empty;
                    }

                    Array.Sort(changedKeys, changedNodes, ReverseStringComparer.Instance);
                    var nextKeys = AcquireBuffer(ref scratchStringKeys, lastCount);
                    var nextChildren = Merge<string, StringDescOrder>(oldChildren, lastStringKeys!, changedNodes, changedKeys, nextKeys,
                        removePositions, oldRowNodes, nextRowNodes);
                    scratchStringKeys = lastStringKeys;
                    lastStringKeys = nextKeys;
                    CommitMerged(tree, oldChildren, nextChildren);
                    return true;
                }
                default:
                    return false;
            }
        }

        private sealed class ReverseStringComparer : IComparer<string>
        {
            public static readonly ReverseStringComparer Instance = new();

            public int Compare(string? x, string? y) => string.Compare(y, x, StringComparison.CurrentCulture);
        }

        private interface IKeyOrder<T>
        {
            int Compare(T a, T b);
        }

        private readonly struct DoubleOrder : IKeyOrder<double>
        {
            public int Compare(double a, double b) => a < b ? -1 : a > b ? 1 : 0;
        }

        private readonly struct LongOrder : IKeyOrder<long>
        {
            public int Compare(long a, long b) => a < b ? -1 : a > b ? 1 : 0;
        }

        private readonly struct DecimalOrder : IKeyOrder<decimal>
        {
            public int Compare(decimal a, decimal b) => a.CompareTo(b);
        }

        private readonly struct StringOrder : IKeyOrder<string>
        {
            public int Compare(string a, string b) => string.Compare(a, b, StringComparison.CurrentCulture);
        }

        private readonly struct StringDescOrder : IKeyOrder<string>
        {
            public int Compare(string a, string b) => string.Compare(b, a, StringComparison.CurrentCulture);
        }

        private static T[] AcquireBuffer<T>(ref T[]? scratch, int length)
        {
            if (scratch != null && scratch.Length == length)
            {
                var reused = scratch;
                scratch = null;
                return reused;
            }

            return new T[length];
        }

#if NET8_0_OR_GREATER
        private static bool TryFindNodeIndex<T, TOrder>(List<TreeRowNode<TItem>> oldChildren, T[] oldKeys,
            TreeRowNode<TItem> target, T key, out int index) where TOrder : struct, IKeyOrder<T>
        {
            var order = default(TOrder);
            var n = oldKeys.Length;
            int lo = 0, hi = n;
            while (lo < hi)
            {
                var mid = lo + ((hi - lo) >> 1);
                if (order.Compare(oldKeys[mid], key) < 0) lo = mid + 1;
                else hi = mid;
            }

            var span = CollectionsMarshal.AsSpan(oldChildren);
            var limit = Math.Min(n, lo + 256);
            for (var p = lo; p < limit; p++)
            {
                if (order.Compare(oldKeys[p], key) != 0) break;
                if (ReferenceEquals(span[p], target))
                {
                    index = p;
                    return true;
                }
            }

            index = -1;
            return false;
        }
#endif

        private List<TreeRowNode<TItem>> Merge<T, TOrder>(List<TreeRowNode<TItem>> oldChildren, T[] oldKeys,
            TreeRowNode<TItem>[] changedNodes, T[] changedKeys, T[] nextKeys, int[]? removePositions,
            List<RowNode<TItem>>? oldRowNodes, List<RowNode<TItem>>? nextRowNodes) where TOrder : struct, IKeyOrder<T>
        {
#if NET8_0_OR_GREATER
            if (removePositions != null && removePositions.Length == changedNodes.Length)
                return MergeSortedChunked<T, TOrder>(oldChildren, oldKeys, changedNodes, changedKeys, nextKeys, removePositions, oldRowNodes, nextRowNodes);
#endif
            var nextChildren = MergeSortedLinear<T, TOrder>(oldChildren, oldKeys, changedNodes, changedKeys, nextKeys);
            if (oldRowNodes != null && nextRowNodes != null && oldRowNodes.Count == oldChildren.Count)
            {
                nextRowNodes.Clear();
                if (nextRowNodes.Capacity < nextChildren.Count) nextRowNodes.Capacity = nextChildren.Count;
                for (var i = 0; i < nextChildren.Count; i++) nextRowNodes.Add(nextChildren[i].Data!);
            }

            return nextChildren;
        }

#if NET8_0_OR_GREATER
        private List<TreeRowNode<TItem>> MergeSortedChunked<T, TOrder>(List<TreeRowNode<TItem>> oldChildren, T[] oldKeys,
            TreeRowNode<TItem>[] changedNodes, T[] changedKeys, T[] nextKeys, int[] removePositions,
            List<RowNode<TItem>>? oldRowNodes, List<RowNode<TItem>>? nextRowNodes) where TOrder : struct, IKeyOrder<T>
        {
            var order = default(TOrder);
            var n = oldChildren.Count;
            var k = changedNodes.Length;
            var insertPositions = new int[k];
            var prevInsert = 0;
            for (var c = 0; c < k; c++)
            {
                var key = changedKeys[c];
                int lo = prevInsert, hi = n;
                while (lo < hi)
                {
                    var mid = lo + ((hi - lo) >> 1);
                    if (order.Compare(oldKeys[mid], key) <= 0) lo = mid + 1;
                    else hi = mid;
                }

                insertPositions[c] = lo;
                prevInsert = lo;
            }

            var nextChildren = scratchChildren ?? new List<TreeRowNode<TItem>>(n);
            scratchChildren = null;
            CollectionsMarshal.SetCount(nextChildren, n);
            var oldChildSpan = CollectionsMarshal.AsSpan(oldChildren);
            var nextChildSpan = CollectionsMarshal.AsSpan(nextChildren);

            var syncRows = oldRowNodes != null && nextRowNodes != null && oldRowNodes.Count == n;
            Span<RowNode<TItem>> oldRowSpan = default;
            Span<RowNode<TItem>> nextRowSpan = default;
            if (syncRows)
            {
                CollectionsMarshal.SetCount(nextRowNodes!, n);
                oldRowSpan = CollectionsMarshal.AsSpan(oldRowNodes!);
                nextRowSpan = CollectionsMarshal.AsSpan(nextRowNodes!);
            }

            int cursor = 0, outIdx = 0, r = 0, j = 0;
            while (r < k || j < k)
            {
                var nextRemove = r < k ? removePositions[r] : n;
                var nextInsert = j < k ? insertPositions[j] : n;
                var stop = nextRemove < nextInsert ? nextRemove : nextInsert;
                if (stop > cursor)
                {
                    var len = stop - cursor;
                    oldKeys.AsSpan(cursor, len).CopyTo(nextKeys.AsSpan(outIdx, len));
                    oldChildSpan.Slice(cursor, len).CopyTo(nextChildSpan.Slice(outIdx, len));
                    if (syncRows) oldRowSpan.Slice(cursor, len).CopyTo(nextRowSpan.Slice(outIdx, len));
                    cursor = stop;
                    outIdx += len;
                }

                if (j < k && insertPositions[j] <= cursor)
                {
                    var node = changedNodes[j];
                    nextChildSpan[outIdx] = node;
                    nextKeys[outIdx] = changedKeys[j];
                    if (syncRows) nextRowSpan[outIdx] = node.Data!;
                    outIdx++;
                    j++;
                }
                else
                {
                    cursor++;
                    r++;
                }
            }

            if (cursor < n)
            {
                var len = n - cursor;
                oldKeys.AsSpan(cursor, len).CopyTo(nextKeys.AsSpan(outIdx, len));
                oldChildSpan.Slice(cursor, len).CopyTo(nextChildSpan.Slice(outIdx, len));
                if (syncRows) oldRowSpan.Slice(cursor, len).CopyTo(nextRowSpan.Slice(outIdx, len));
            }

            return nextChildren;
        }
#endif

        private List<TreeRowNode<TItem>> MergeSortedLinear<T, TOrder>(List<TreeRowNode<TItem>> oldChildren, T[] oldKeys,
            TreeRowNode<TItem>[] changedNodes, T[] changedKeys, T[] nextKeys) where TOrder : struct, IKeyOrder<T>
        {
            var order = default(TOrder);
            var n = oldChildren.Count;
            var k = changedNodes.Length;
            var nextChildren = scratchChildren != null ? scratchChildren : new List<TreeRowNode<TItem>>(n);
            scratchChildren = null;
            nextChildren.Clear();
            if (nextChildren.Capacity < n) nextChildren.Capacity = n;

            for (var c = 0; c < k; c++) changedNodes[c].Data!.IsSortDirty = true;
            try
            {
                int i = 0, j = 0, outIdx = 0;
                while (i < n && j < k)
                {
                    var oldNode = oldChildren[i];
                    if (oldNode.Data!.IsSortDirty)
                    {
                        i++;
                        continue;
                    }

                    if (order.Compare(oldKeys[i], changedKeys[j]) <= 0)
                    {
                        nextChildren.Add(oldNode);
                        nextKeys[outIdx++] = oldKeys[i++];
                    }
                    else
                    {
                        nextChildren.Add(changedNodes[j]);
                        nextKeys[outIdx++] = changedKeys[j++];
                    }
                }

                while (i < n)
                {
                    var oldNode = oldChildren[i];
                    if (!oldNode.Data!.IsSortDirty)
                    {
                        nextChildren.Add(oldNode);
                        nextKeys[outIdx++] = oldKeys[i];
                    }

                    i++;
                }

                while (j < k)
                {
                    nextChildren.Add(changedNodes[j]);
                    nextKeys[outIdx++] = changedKeys[j++];
                }
            }
            finally
            {
                for (var c = 0; c < k; c++) changedNodes[c].Data!.IsSortDirty = false;
            }

            return nextChildren;
        }

        private void CommitMerged(TreeRowNode<TItem> tree, List<TreeRowNode<TItem>> oldChildren, List<TreeRowNode<TItem>> nextChildren)
        {
            tree.Children = nextChildren;
            lastSortedChildren = nextChildren;
            scratchChildren = oldChildren;
        }

        private List<TreeRowNode<TItem>> SortNodes(TreeRowNode<TItem>? ownerTree, List<TreeRowNode<TItem>> nodes, GridColumn<TItem> gridColumn, bool isGroup, CellParams<TItem> cellParams)
        {
            if (nodes.Count <= 1)
            {
                Forget();
                return nodes;
            }

            var descending = gridColumn.SortStatus == SortOrder.Descending;
            if (ownerTree != null && !isGroup && TryFlipCachedSort(ownerTree, nodes, gridColumn, descending, out var flipped))
                return flipped;

            cellParams.GridColumn = gridColumn;
            var hyphenMinus = NumberText.HyphenMinus();
            var decimalSeparator = NumberText.ReadableDecimalSeparator();
            // A list this service made in its previous sort of this tree, which the caller now replaces with this sort's.
            var replaced = ownerTree != null && ReferenceEquals(ownerTree, lastTree) && ReferenceEquals(nodes, lastSortedChildren) ? nodes : null;
            Forget();
            List<TreeRowNode<TItem>> sorted;
            if (!isGroup && gridColumn.HasTypedData)
            {
                sorted = SortTyped(ownerTree, nodes, gridColumn, descending);
                if (replaced != null && !ReferenceEquals(sorted, replaced)) scratchChildren = replaced;
                return sorted;
            }

            switch (gridColumn.CellDataType)
            {
                case CellDataType.Number when gridColumn.IsDecimalCellDataType:
                    sorted = SortDecimals(ownerTree, nodes, gridColumn, isGroup, cellParams, descending, hyphenMinus, decimalSeparator);
                    break;
                case CellDataType.Number:
                {
                    var keys = Keys(ref scratchLongKeys, nodes, gridColumn, isGroup, cellParams,
                        data => Reversed(data == null ? long.MinValue : ParseLong(data, hyphenMinus), descending));
                    sorted = Order(nodes, keys);
                    if (ownerTree != null) Remember(ownerTree, sorted, gridColumn, SortKeyKind.Long, longKeys: keys);
                    break;
                }
                case CellDataType.Text:
                    sorted = SortText(ownerTree, nodes, gridColumn, isGroup, cellParams, descending);
                    break;
                case CellDataType.Date:
                {
                    var keys = Keys(ref scratchLongKeys, nodes, gridColumn, isGroup, cellParams,
                        data => Reversed((data == null ? DateTime.MinValue : ParseDateTime(data)).Ticks, descending));
                    sorted = Order(nodes, keys);
                    if (ownerTree != null) Remember(ownerTree, sorted, gridColumn, SortKeyKind.Long, longKeys: keys);
                    break;
                }
                case CellDataType.Boolean:
                {
                    var keys = Keys(ref scratchLongKeys, nodes, gridColumn, isGroup, cellParams,
                        data => Reversed(data != null && ParseBoolean(data) ? 1L : 0L, descending));
                    sorted = Order(nodes, keys);
                    if (ownerTree != null) Remember(ownerTree, sorted, gridColumn, SortKeyKind.Long, longKeys: keys);
                    break;
                }
                default:
                    sorted = nodes;
                    break;
            }

            if (replaced != null && !ReferenceEquals(sorted, replaced)) scratchChildren = replaced;
            return sorted;
        }

        // A column with a typed function (ADR-0031) sorts by its values, read into the keys without an object per row. Each
        // kind has its loop: a function called per row costs more than the loop in the AOT build.
        private List<TreeRowNode<TItem>> SortTyped(TreeRowNode<TItem>? ownerTree, List<TreeRowNode<TItem>> nodes, GridColumn<TItem> gridColumn, bool descending)
        {
            var n = nodes.Count;
            if (gridColumn.SortsByTypedDouble)
            {
                var read = gridColumn.DecimalDataFn!;
                var doubleKeys = AcquireBuffer(ref scratchDoubleKeys, n);
                for (var i = 0; i < n; i++)
                {
                    var row = nodes[i].Data!.RowData;
                    var value = row is null ? null : read(row);
                    var key = value is { } number && !double.IsNaN(number) ? number : double.NegativeInfinity;
                    doubleKeys[i] = descending ? -key : key;
                }

                var sortedDoubles = Order(nodes, doubleKeys);
                if (ownerTree != null) Remember(ownerTree, sortedDoubles, gridColumn, SortKeyKind.Double, doubleKeys: doubleKeys);
                return sortedDoubles;
            }

            var keys = AcquireBuffer(ref scratchLongKeys, n);
            if (gridColumn.IntegerDataFn is { } integers)
            {
                for (var i = 0; i < n; i++)
                {
                    var row = nodes[i].Data!.RowData;
                    var raw = (row is null ? null : integers(row)) ?? long.MinValue;
                    keys[i] = descending ? ~raw : raw;
                }
            }
            else if (gridColumn.DateDataFn is { } dates)
            {
                for (var i = 0; i < n; i++)
                {
                    var row = nodes[i].Data!.RowData;
                    var raw = ((row is null ? null : dates(row)) ?? DateTime.MinValue).Ticks;
                    keys[i] = descending ? ~raw : raw;
                }
            }
            else
            {
                var booleans = gridColumn.BooleanDataFn!;
                for (var i = 0; i < n; i++)
                {
                    var row = nodes[i].Data!.RowData;
                    var raw = row is not null && booleans(row) == true ? 1L : 0L;
                    keys[i] = descending ? ~raw : raw;
                }
            }

            var sorted = Order(nodes, keys);
            if (ownerTree != null) Remember(ownerTree, sorted, gridColumn, SortKeyKind.Long, longKeys: keys);
            return sorted;
        }

        // The key of a changed row in a number, date or boolean column without a typed function, as the full sort reads it.
        private static long UntypedLongKey(GridColumn<TItem> gridColumn, CellParams<TItem> cellParams, bool hyphenMinus)
        {
            var data = gridColumn.CellDataFn!(cellParams);
            return gridColumn.CellDataType switch
            {
                CellDataType.Number => data == null ? long.MinValue : ParseLong(data, hyphenMinus),
                CellDataType.Date => (data == null ? DateTime.MinValue : ParseDateTime(data)).Ticks,
                CellDataType.Boolean => data != null && ParseBoolean(data) ? 1L : 0L,
                _ => 0L,
            };
        }

        private void Remember(TreeRowNode<TItem> tree, List<TreeRowNode<TItem>> sorted, GridColumn<TItem> column, SortKeyKind kind,
            double[]? doubleKeys = null, long[]? longKeys = null, decimal[]? decimalKeys = null, string[]? stringKeys = null)
        {
            lastTree = tree;
            lastSortedChildren = sorted;
            lastColumn = column;
            lastSortOrder = column.SortStatus;
            lastCulture = CultureInfo.CurrentCulture;
            lastCount = sorted.Count;
            lastKeyKind = kind;
            lastDoubleKeys = doubleKeys;
            lastLongKeys = longKeys;
            lastDecimalKeys = decimalKeys;
            lastStringKeys = stringKeys;
        }

        // Each row's key, from its value or its group's (null included).
        private static T[] Keys<T>(ref T[]? scratch, List<TreeRowNode<TItem>> nodes, GridColumn<TItem> gridColumn, bool isGroup,
            CellParams<TItem> cellParams, Func<object?, T> key)
        {
            var keys = AcquireBuffer(ref scratch, nodes.Count);
            for (var i = 0; i < nodes.Count; i++)
            {
                cellParams.RowData = nodes[i].Data!.RowData;
                keys[i] = key(isGroup ? nodes[i].Value : gridColumn.CellDataFn!(cellParams));
            }

            return keys;
        }

        // Dnet.Blazor sorts items of a value and a position with Array.Sort, which compares them by the values' IComparable<T> and
        // multiplies the result by -1 for a descending sort. Here Array.Sort sorts the keys with the positions: it compares the keys by
        // the same IComparable<T>, with the same steps, so equal keys end in the same order (GridAlgorithmEquivalenceTests). It moves a
        // key and an int instead of a struct and compares primitive keys directly: about three times faster for a million doubles.
        // A descending sort reverses the keys instead of the comparison, exactly: a long is complemented, a double or decimal negated.
        private List<TreeRowNode<TItem>> Order<T>(List<TreeRowNode<TItem>> nodes, T[] keys)
        {
            var positions = Positions(keys.Length);
            Array.Sort(keys, positions);
            var sorted = GatherNodes(nodes, positions);
            scratchPositions = positions;
            return sorted;
        }

        // The positions 0..n-1 in the kept buffer, which may be longer: Array.Sort moves as many items as there are keys.
        private int[] Positions(int n)
        {
            var positions = scratchPositions;
            scratchPositions = null;
            if (!Fits(positions?.Length ?? -1, n)) positions = new int[n];
            for (var i = 0; i < n; i++) positions![i] = i;
            return positions!;
        }

        // A kept buffer serves when it is long enough and not more than twice as long: a small group is not given the buffer
        // of a million rows, which it would keep alive.
        private static bool Fits(int capacity, int n) => capacity >= n && capacity <= 2L * n;

        // The nodes in the order of the positions, in the list a previous sort left behind when there is one.
        private List<TreeRowNode<TItem>> GatherNodes(List<TreeRowNode<TItem>> nodes, int[] positions)
        {
            var n = nodes.Count;
            var sortedNodes = scratchChildren;
            if (sortedNodes != null && !ReferenceEquals(sortedNodes, nodes) && Fits(sortedNodes.Capacity, n)) scratchChildren = null;
            else sortedNodes = new List<TreeRowNode<TItem>>(n);
#if NET8_0_OR_GREATER
            CollectionsMarshal.SetCount(sortedNodes, n);
            var src = CollectionsMarshal.AsSpan(nodes);
            var dst = CollectionsMarshal.AsSpan(sortedNodes);
            for (var i = 0; i < n; i++) dst[i] = src[positions[i]];
#else
            sortedNodes.Clear();
            for (var i = 0; i < n; i++) sortedNodes.Add(nodes[positions[i]]);
#endif
            return sortedNodes;
        }

        // Reverses an already-sorted column in place in O(N) with zero allocations when toggling Ascending <-> Descending on the same tree and column.
        private bool TryFlipCachedSort(TreeRowNode<TItem> ownerTree, List<TreeRowNode<TItem>> nodes, GridColumn<TItem> gridColumn,
            bool descending, out List<TreeRowNode<TItem>> flipped)
        {
            if ((gridColumn.SortStatus != SortOrder.Ascending && gridColumn.SortStatus != SortOrder.Descending)
                || !ReferenceEquals(ownerTree, lastTree) || !ReferenceEquals(nodes, lastSortedChildren)
                || !ReferenceEquals(gridColumn, lastColumn) || nodes.Count != lastCount
                || !ReferenceEquals(CultureInfo.CurrentCulture, lastCulture) || lastKeyKind == SortKeyKind.None
                || (descending && lastSortOrder != SortOrder.Ascending)
                || (!descending && lastSortOrder != SortOrder.Descending))
            {
                flipped = null!;
                return false;
            }

            var n = nodes.Count;
#if NET8_0_OR_GREATER
            CollectionsMarshal.AsSpan(nodes).Reverse();
#else
            nodes.Reverse();
#endif
            switch (lastKeyKind)
            {
                case SortKeyKind.Double:
                {
                    var keys = lastDoubleKeys!;
                    int lo = 0, hi = n - 1;
                    while (lo < hi)
                    {
                        var tmp = -keys[lo];
                        keys[lo] = -keys[hi];
                        keys[hi] = tmp;
                        lo++;
                        hi--;
                    }

                    if (lo == hi) keys[lo] = -keys[lo];
                    break;
                }
                case SortKeyKind.Long:
                {
                    var keys = lastLongKeys!;
                    int lo = 0, hi = n - 1;
                    while (lo < hi)
                    {
                        var tmp = ~keys[lo];
                        keys[lo] = ~keys[hi];
                        keys[hi] = tmp;
                        lo++;
                        hi--;
                    }

                    if (lo == hi) keys[lo] = ~keys[lo];
                    break;
                }
                case SortKeyKind.Decimal:
                {
                    var keys = lastDecimalKeys!;
                    int lo = 0, hi = n - 1;
                    while (lo < hi)
                    {
                        var tmp = -keys[lo];
                        keys[lo] = -keys[hi];
                        keys[hi] = tmp;
                        lo++;
                        hi--;
                    }

                    if (lo == hi) keys[lo] = -keys[lo];
                    break;
                }
                case SortKeyKind.String:
                case SortKeyKind.StringDescending:
                {
                    Array.Reverse(lastStringKeys!);
                    lastKeyKind = descending ? SortKeyKind.StringDescending : SortKeyKind.String;
                    break;
                }
            }

            lastSortOrder = gridColumn.SortStatus;
            flipped = nodes;
            return true;
        }

        [Flags]
        private enum AsciiCultureCaps
        {
            None = 0,
            Lowercase = 1,
            MixedLinguistic = 2,
            MixedOrdinal = 4,
            PrintableAsciiOrdinal = 8,
        }

        private sealed class AsciiCultureCache
        {
            public readonly CultureInfo Culture;
            public readonly AsciiCultureCaps Caps;

            public AsciiCultureCache(CultureInfo culture, AsciiCultureCaps caps)
            {
                Culture = culture;
                Caps = caps;
            }
        }

        private static AsciiCultureCache? cachedAsciiCulture;

        private static AsciiCultureCaps GetAsciiCultureCaps()
        {
            var culture = CultureInfo.CurrentCulture;
            var cache = cachedAsciiCulture;
            if (cache != null && ReferenceEquals(cache.Culture, culture)) return cache.Caps;
            var caps = DetectAsciiCultureCaps(culture);
            cachedAsciiCulture = new AsciiCultureCache(culture, caps);
            return caps;
        }

        private static AsciiCultureCaps DetectAsciiCultureCaps(CultureInfo culture)
        {
            if (culture.Name.Length > 0)
            {
                var lang = culture.TwoLetterISOLanguageName;
                if (lang is not ("en" or "es" or "fr" or "de" or "it" or "pt" or "nl" or "sv"))
                    return AsciiCultureCaps.None;
                if (culture.Name.IndexOf("tradnl", StringComparison.OrdinalIgnoreCase) >= 0)
                    return AsciiCultureCaps.None;
            }

            if (string.Compare(string.Empty, "a", StringComparison.CurrentCulture) >= 0)
                return AsciiCultureCaps.None;
            for (var c = 'a'; c < 'z'; c++)
            {
                if (string.Compare(c.ToString(), ((char)(c + 1)).ToString(), StringComparison.CurrentCulture) >= 0)
                    return AsciiCultureCaps.None;
            }

            if (!(string.Compare("ch", "d", StringComparison.CurrentCulture) < 0
                && string.Compare("ll", "m", StringComparison.CurrentCulture) < 0
                && string.Compare("aa", "b", StringComparison.CurrentCulture) < 0
                && string.Compare("cz", "d", StringComparison.CurrentCulture) < 0
                && string.Compare("dz", "e", StringComparison.CurrentCulture) < 0
                && string.Compare("ij", "j", StringComparison.CurrentCulture) < 0
                && string.Compare("v", "w", StringComparison.CurrentCulture) < 0
                && string.Compare("y", "z", StringComparison.CurrentCulture) < 0))
                return AsciiCultureCaps.None;

            var caps = AsciiCultureCaps.Lowercase;

            // Check linguistic mixed-case ordering (ICU: a < A < b < B, primary before tertiary).
            var linguistic = true;
            for (var c = 'a'; c <= 'z'; c++)
            {
                var lower = c.ToString();
                var upper = ((char)(c - 32)).ToString();
                if (string.Compare(lower, upper, StringComparison.CurrentCulture) >= 0
                    || (c < 'z' && string.Compare(upper, ((char)(c + 1)).ToString(), StringComparison.CurrentCulture) >= 0))
                {
                    linguistic = false;
                    break;
                }
            }

            if (linguistic
                && string.Compare("Ab", "aC", StringComparison.CurrentCulture) < 0
                && string.Compare("aB", "Ab", StringComparison.CurrentCulture) < 0
                && string.Compare("A", "aa", StringComparison.CurrentCulture) < 0)
            {
                caps |= AsciiCultureCaps.MixedLinguistic;
            }
            else
            {
                // Check ordinal mixed-case ordering (InvariantGlobalization: A < ... < Z < a < ... < z).
                var ordinal = string.Compare(string.Empty, "A", StringComparison.CurrentCulture) < 0
                    && string.Compare("Z", "a", StringComparison.CurrentCulture) < 0
                    && string.Compare("AZ", "Aa", StringComparison.CurrentCulture) < 0;
                for (var c = 'A'; ordinal && c < 'Z'; c++)
                {
                    if (string.Compare(c.ToString(), ((char)(c + 1)).ToString(), StringComparison.CurrentCulture) >= 0)
                        ordinal = false;
                }

                if (ordinal)
                {
                    caps |= AsciiCultureCaps.MixedOrdinal;
                    var printableOrdinal = string.Compare(string.Empty, " ", StringComparison.CurrentCulture) < 0;
                    for (var c = 0x20; printableOrdinal && c < 0x7E; c++)
                    {
                        if (string.Compare(((char)c).ToString(), ((char)(c + 1)).ToString(), StringComparison.CurrentCulture) >= 0)
                            printableOrdinal = false;
                    }

                    if (printableOrdinal) caps |= AsciiCultureCaps.PrintableAsciiOrdinal;
                }
            }

            return caps;
        }

        // Sorts a text column:
        // 1. Short ASCII letters (<= 12 lowercase a-z or <= 10 mixed-case A-Za-z): packs into order-preserving 64-bit integer keys.
        // 2. Fixed prefix + <= 15 ASCII digits (e.g. "EMP-000001"): packs into order-preserving 64-bit integer keys.
        // 3. Low-cardinality columns (e.g. department, country, status): maps unique strings to culture-ordered integer ranks.
        // 4. Long ASCII strings (any-length lowercase a-z, or any printable ASCII under ordinal globalization): 64-bit prefix sort + local tie-break.
        // 5. General text: Array.Sort with CurrentCulture (or ReverseStringComparer for descending).
        // All paths preserve CurrentCulture ordering and cache sorted strings for O(N) flip & incremental updates.
        private List<TreeRowNode<TItem>> SortText(TreeRowNode<TItem>? ownerTree, List<TreeRowNode<TItem>> nodes, GridColumn<TItem> gridColumn,
            bool isGroup, CellParams<TItem> cellParams, bool descending)
        {
            var rawKeys = Keys(ref scratchRawKeys, nodes, gridColumn, isGroup, cellParams, static data => data?.ToString() ?? string.Empty);
            var n = rawKeys.Length;
            if (TryPackAsciiLetters(rawKeys, descending, scratchPackedKeys, out var asciiPacked))
            {
                var positions = Positions(n);
                Array.Sort(asciiPacked, positions);
                scratchPackedKeys = asciiPacked;
                return FinishTextSort(ownerTree, nodes, rawKeys, positions, gridColumn, descending);
            }

            if (TryPackFixedPrefixDigits(rawKeys, descending, scratchPackedKeys, out var packed))
            {
                var positions = Positions(n);
                Array.Sort(packed, positions);
                scratchPackedKeys = packed;
                return FinishTextSort(ownerTree, nodes, rawKeys, positions, gridColumn, descending);
            }

            if (TryRankLowCardinalityStrings(rawKeys, descending, out var ranks))
            {
                var positions = Positions(n);
                Array.Sort(ranks, positions);
                return FinishTextSort(ownerTree, nodes, rawKeys, positions, gridColumn, descending);
            }

            if (TrySortLongAsciiPrefix(rawKeys, descending, out var prefixPositions))
            {
                return FinishTextSort(ownerTree, nodes, rawKeys, prefixPositions, gridColumn, descending);
            }

            if (!descending)
            {
                var sorted = Order(nodes, rawKeys);
                if (ownerTree != null) Remember(ownerTree, sorted, gridColumn, SortKeyKind.String, stringKeys: rawKeys);
                return sorted;
            }

            var descPositions = Positions(n);
            Array.Sort(rawKeys, descPositions, 0, n, ReverseStringComparer.Instance);
            var descNodes = GatherNodes(nodes, descPositions);
            scratchPositions = descPositions;
            if (ownerTree != null) Remember(ownerTree, descNodes, gridColumn, SortKeyKind.StringDescending, stringKeys: rawKeys);
            return descNodes;
        }

        // The packed keys go in `buffer` when it has the rows' length: every key is written, so what it held does not matter. A
        // failed attempt leaves the caller's buffer as its buffer.
        private static ulong[] PackedKeys(ulong[]? buffer, int n) => buffer != null && buffer.Length == n ? buffer : new ulong[n];

        private static bool TryPackAsciiLetters(string[] rawKeys, bool descending, ulong[]? buffer, out ulong[] packed)
        {
            var n = rawKeys.Length;
            var hasUpper = false;
            var maxProbeLen = 0;
            var probeEnd = Math.Min(n, 64);
            for (var i = 0; i < probeEnd; i++)
            {
                if (!ClassifyAsciiLetters(rawKeys[i], ref hasUpper, ref maxProbeLen))
                {
                    packed = null!;
                    return false;
                }
            }

            if (n > probeEnd && !ClassifyAsciiLetters(rawKeys[n - 1], ref hasUpper, ref maxProbeLen))
            {
                packed = null!;
                return false;
            }

            if (hasUpper ? maxProbeLen > 10 : maxProbeLen > 12)
            {
                packed = null!;
                return false;
            }

            var caps = GetAsciiCultureCaps();
            if ((caps & AsciiCultureCaps.Lowercase) == 0)
            {
                packed = null!;
                return false;
            }

            if (hasUpper && (caps & (AsciiCultureCaps.MixedLinguistic | AsciiCultureCaps.MixedOrdinal)) == 0)
            {
                packed = null!;
                return false;
            }

            packed = PackedKeys(buffer, n);
            if (!hasUpper)
            {
                for (var i = 0; i < n; i++)
                {
                    var s = rawKeys[i];
                    var len = s.Length;
                    if (len > 12)
                    {
                        packed = null!;
                        return false;
                    }

                    ulong key = 0;
                    var shift = 55;
                    for (var p = 0; p < len; p++)
                    {
                        var c = (uint)(s[p] - 'a');
                        if (c >= 26u)
                        {
                            if ((uint)(s[p] - 'A') < 26u && TryPackMixedCaseAsciiLetters(rawKeys, descending, caps, packed))
                                return true;

                            packed = null!;
                            return false;
                        }

                        key |= (ulong)(c + 1u) << shift;
                        shift -= 5;
                    }

                    packed[i] = descending ? ~key : key;
                }

                return true;
            }

            if (TryPackMixedCaseAsciiLetters(rawKeys, descending, caps, packed)) return true;
            packed = null!;
            return false;
        }

        private static bool ClassifyAsciiLetters(string s, ref bool hasUpper, ref int maxLen)
        {
            var len = s.Length;
            if (len > 12) return false;
            if (len > maxLen) maxLen = len;
            for (var p = 0; p < len; p++)
            {
                var ch = s[p];
                if ((uint)(ch - 'a') < 26u) continue;
                if ((uint)(ch - 'A') < 26u)
                {
                    hasUpper = true;
                    continue;
                }

                return false;
            }

            return true;
        }

        private static bool TryPackMixedCaseAsciiLetters(string[] rawKeys, bool descending, AsciiCultureCaps caps, ulong[] packed)
        {
            var n = rawKeys.Length;
            if ((caps & AsciiCultureCaps.MixedLinguistic) != 0)
            {
                for (var i = 0; i < n; i++)
                {
                    var s = rawKeys[i];
                    var len = s.Length;
                    if (len > 10) return false;

                    ulong primary = 0;
                    ulong caseBits = 0;
                    var shift = 55;
                    var caseBit = 9;
                    for (var p = 0; p < len; p++)
                    {
                        var ch = s[p];
                        uint letter;
                        if ((uint)(ch - 'a') < 26u)
                        {
                            letter = (uint)(ch - 'a');
                        }
                        else if ((uint)(ch - 'A') < 26u)
                        {
                            letter = (uint)(ch - 'A');
                            caseBits |= 1UL << caseBit;
                        }
                        else
                        {
                            return false;
                        }

                        primary |= (ulong)(letter + 1u) << shift;
                        shift -= 5;
                        caseBit--;
                    }

                    var key = primary | caseBits;
                    packed[i] = descending ? ~key : key;
                }

                return true;
            }

            if ((caps & AsciiCultureCaps.MixedOrdinal) != 0)
            {
                for (var i = 0; i < n; i++)
                {
                    var s = rawKeys[i];
                    var len = s.Length;
                    if (len > 10) return false;

                    ulong key = 0;
                    var shift = 54;
                    for (var p = 0; p < len; p++)
                    {
                        var ch = s[p];
                        uint code;
                        if ((uint)(ch - 'A') < 26u) code = (uint)(ch - 'A') + 1u;
                        else if ((uint)(ch - 'a') < 26u) code = (uint)(ch - 'a') + 27u;
                        else return false;

                        key |= (ulong)code << shift;
                        shift -= 6;
                    }

                    packed[i] = descending ? ~key : key;
                }

                return true;
            }

            return false;
        }

        private List<TreeRowNode<TItem>> FinishTextSort(TreeRowNode<TItem>? ownerTree, List<TreeRowNode<TItem>> nodes, string[] rawKeys,
            int[] positions, GridColumn<TItem> gridColumn, bool descending)
        {
            var n = nodes.Count;
            var sortedNodes = GatherNodes(nodes, positions);
            if (ownerTree != null)
            {
                var sortedStrings = AcquireBuffer(ref scratchStringKeys, n);
                for (var i = 0; i < n; i++) sortedStrings[i] = rawKeys[positions[i]];
                Remember(ownerTree, sortedNodes, gridColumn, descending ? SortKeyKind.StringDescending : SortKeyKind.String, stringKeys: sortedStrings);
            }

            // The texts in the rows' order were only read: their array is the next sort's, without them.
            Array.Clear(rawKeys, 0, rawKeys.Length);
            scratchRawKeys = rawKeys;
            scratchPositions = positions;
            return sortedNodes;
        }

        private static bool TryPackFixedPrefixDigits(string[] rawKeys, bool descending, ulong[]? buffer, out ulong[] packed)
        {
            var n = rawKeys.Length;
            string? sample = null;
            for (var i = 0; i < n; i++)
            {
                if (rawKeys[i].Length > 0)
                {
                    sample = rawKeys[i];
                    break;
                }
            }

            if (sample is null)
            {
                packed = PackedKeys(buffer, n);
                Array.Fill(packed, descending ? ulong.MaxValue : 0UL);
                return true;
            }

            var prefixLen = sample.Length;
            while (prefixLen > 0 && sample[prefixLen - 1] is >= '0' and <= '9') prefixLen--;
            if (prefixLen == sample.Length || sample.Length - prefixLen > 15)
            {
                packed = null!;
                return false;
            }

            // Quick zero-allocation probe on the first few rows and last row before allocating packed[n].
            var probeEnd = Math.Min(n, 64);
            for (var i = 0; i < probeEnd; i++)
            {
                if (!MatchesPrefixDigits(rawKeys[i], sample, prefixLen))
                {
                    packed = null!;
                    return false;
                }
            }

            if (n > probeEnd && !MatchesPrefixDigits(rawKeys[n - 1], sample, prefixLen))
            {
                packed = null!;
                return false;
            }

            // Verify CurrentCulture strictly orders "" < prefix < prefix+'0' < ... < prefix+'9' (0.001 ms).
            var prefix = prefixLen == 0 ? string.Empty : sample.Substring(0, prefixLen);
            if (prefixLen > 0 && string.Compare(string.Empty, prefix, StringComparison.CurrentCulture) >= 0)
            {
                packed = null!;
                return false;
            }

            if (string.Compare(prefix, prefix + "0", StringComparison.CurrentCulture) >= 0)
            {
                packed = null!;
                return false;
            }

            for (var d = '0'; d < '9'; d++)
            {
                if (string.Compare(prefix + d, prefix + (char)(d + 1), StringComparison.CurrentCulture) >= 0)
                {
                    packed = null!;
                    return false;
                }
            }

            packed = PackedKeys(buffer, n);
            for (var i = 0; i < n; i++)
            {
                var s = rawKeys[i];
                if (s.Length == 0)
                {
                    packed[i] = descending ? ulong.MaxValue : 0UL;
                    continue;
                }

                var suffixLen = s.Length - prefixLen;
                if (suffixLen < 0 || suffixLen > 15) return false;
                for (var p = 0; p < prefixLen; p++)
                {
                    if (s[p] != sample[p]) return false;
                }

                ulong key = 1UL << 62;
                var shift = 56;
                for (var p = prefixLen; p < s.Length; p++)
                {
                    var digit = (uint)(s[p] - '0');
                    if (digit > 9u) return false;
                    key |= (ulong)(digit + 1u) << shift;
                    shift -= 4;
                }

                packed[i] = descending ? ~key : key;
            }

            return true;
        }

        private static bool MatchesPrefixDigits(string s, string sample, int prefixLen)
        {
            if (s.Length == 0) return true;
            var suffixLen = s.Length - prefixLen;
            if (suffixLen < 0 || suffixLen > 15) return false;
            for (var p = 0; p < prefixLen; p++)
            {
                if (s[p] != sample[p]) return false;
            }

            for (var p = prefixLen; p < s.Length; p++)
            {
                if ((uint)(s[p] - '0') > 9u) return false;
            }

            return true;
        }

        private static bool TryRankLowCardinalityStrings(string[] rawKeys, bool descending, out int[] ranks)
        {
            var n = rawKeys.Length;
            var maxUnique = Math.Min(4096, n >> 4);
            if (maxUnique < 2)
            {
                ranks = null!;
                return false;
            }

            var probeEnd = Math.Min(n, 256);
            var probeMax = Math.Min(maxUnique, probeEnd >> 1);
            var map = new Dictionary<string, int>(Math.Min(maxUnique, 64), StringComparer.Ordinal);
            var unique = new List<string>(Math.Min(maxUnique, 64));
            for (var i = 0; i < probeEnd; i++)
            {
                var s = rawKeys[i];
                if (!map.ContainsKey(s))
                {
                    if (unique.Count >= probeMax)
                    {
                        ranks = null!;
                        return false;
                    }

                    map.Add(s, unique.Count);
                    unique.Add(s);
                }
            }

            var buckets = new int[n];
            for (var i = 0; i < probeEnd; i++) buckets[i] = map[rawKeys[i]];
            for (var i = probeEnd; i < n; i++)
            {
                var s = rawKeys[i];
                if (!map.TryGetValue(s, out var id))
                {
                    id = unique.Count;
                    if (id >= maxUnique)
                    {
                        ranks = null!;
                        return false;
                    }

                    map.Add(s, id);
                    unique.Add(s);
                }

                buckets[i] = id;
            }

            var u = unique.Count;
            var uniqueKeys = new string[u];
            var uniqueIds = new int[u];
            for (var i = 0; i < u; i++)
            {
                uniqueKeys[i] = unique[i];
                uniqueIds[i] = i;
            }

            Array.Sort(uniqueKeys, uniqueIds, StringComparer.CurrentCulture);
            var idToRank = new int[u];
            var currentRank = 0;
            idToRank[uniqueIds[0]] = 0;
            for (var i = 1; i < u; i++)
            {
                if (string.Compare(uniqueKeys[i - 1], uniqueKeys[i], StringComparison.CurrentCulture) != 0)
                    currentRank++;
                idToRank[uniqueIds[i]] = currentRank;
            }

            if (descending)
            {
                for (var i = 0; i < u; i++) idToRank[i] = currentRank - idToRank[i];
            }

            for (var i = 0; i < n; i++) buckets[i] = idToRank[buckets[i]];
            ranks = buckets;
            return true;
        }

        // Prefix-packs long ASCII strings into 64-bit keys (12 chars × 5 bits for lowercase a-z under any simple Latin culture,
        // or 9 chars × 7 bits for any printable ASCII 0x20..0x7E under ordinal globalization such as NetWasm AOT), sorts the
        // integer keys, then locally sorts only tie runs whose strings exceed the prefix width.
        private static bool TrySortLongAsciiPrefix(string[] rawKeys, bool descending, out int[] positions)
        {
            var n = rawKeys.Length;
            if (n < 128)
            {
                positions = null!;
                return false;
            }

            var caps = GetAsciiCultureCaps();
            var canLower = (caps & AsciiCultureCaps.Lowercase) != 0;
            var canPrintable = (caps & AsciiCultureCaps.PrintableAsciiOrdinal) != 0;
            if (!canLower && !canPrintable)
            {
                positions = null!;
                return false;
            }

            var probeEnd = Math.Min(n, 64);
            var probeLower = canLower;
            var probePrintable = canPrintable;
            for (var i = 0; i < probeEnd && (probeLower || probePrintable); i++)
            {
                CheckLongAsciiProbe(rawKeys[i], ref probeLower, ref probePrintable);
            }

            if (n > probeEnd && (probeLower || probePrintable))
            {
                CheckLongAsciiProbe(rawKeys[n - 1], ref probeLower, ref probePrintable);
            }

            if (probeLower)
            {
                var packed = new ulong[n];
                var ok = true;
                for (var i = 0; i < n; i++)
                {
                    var s = rawKeys[i];
                    var len = s.Length;
                    for (var p = 0; p < len; p++)
                    {
                        if ((uint)(s[p] - 'a') >= 26u)
                        {
                            ok = false;
                            break;
                        }
                    }

                    if (!ok) break;
                    ulong key = 0;
                    var shift = 55;
                    var prefixLen = len < 12 ? len : 12;
                    for (var p = 0; p < prefixLen; p++)
                    {
                        key |= (ulong)((uint)(s[p] - 'a') + 1u) << shift;
                        shift -= 5;
                    }

                    packed[i] = descending ? ~key : key;
                }

                if (ok)
                {
                    positions = new int[n];
                    for (var i = 0; i < n; i++) positions[i] = i;
                    Array.Sort(packed, positions);
                    TieBreakPrefixRuns(packed, positions, rawKeys, 12, descending);
                    return true;
                }
            }

            if (probePrintable)
            {
                var packed = new ulong[n];
                for (var i = 0; i < n; i++)
                {
                    var s = rawKeys[i];
                    var len = s.Length;
                    for (var p = 0; p < len; p++)
                    {
                        var ch = s[p];
                        if (ch < 0x20 || ch > 0x7E)
                        {
                            positions = null!;
                            return false;
                        }
                    }

                    ulong key = 0;
                    var shift = 56;
                    var prefixLen = len < 9 ? len : 9;
                    for (var p = 0; p < prefixLen; p++)
                    {
                        key |= (ulong)((uint)(s[p] - 0x1F)) << shift;
                        shift -= 7;
                    }

                    packed[i] = descending ? ~key : key;
                }

                positions = new int[n];
                for (var i = 0; i < n; i++) positions[i] = i;
                Array.Sort(packed, positions);
                TieBreakPrefixRuns(packed, positions, rawKeys, 9, descending);
                return true;
            }

            positions = null!;
            return false;
        }

        private static void CheckLongAsciiProbe(string s, ref bool probeLower, ref bool probePrintable)
        {
            for (var p = 0; p < s.Length; p++)
            {
                var ch = s[p];
                if (probeLower && (uint)(ch - 'a') >= 26u) probeLower = false;
                if (probePrintable && (ch < 0x20 || ch > 0x7E)) probePrintable = false;
                if (!probeLower && !probePrintable) return;
            }
        }

        private static void TieBreakPrefixRuns(ulong[] packed, int[] positions, string[] rawKeys, int prefixLimit, bool descending)
        {
            var n = packed.Length;
            string[]? runKeys = null;
            int[]? runPositions = null;
            IComparer<string> comparer = descending ? ReverseStringComparer.Instance : StringComparer.CurrentCulture;
            var i = 0;
            while (i < n)
            {
                var key = packed[i];
                var j = i + 1;
                while (j < n && packed[j] == key) j++;
                var runLen = j - i;
                if (runLen > 1)
                {
                    var first = rawKeys[positions[i]];
                    var hasLong = first.Length > prefixLimit;
                    var allEqual = true;
                    for (var k = i + 1; k < j; k++)
                    {
                        var s = rawKeys[positions[k]];
                        if (s.Length > prefixLimit) hasLong = true;
                        if (allEqual && !string.Equals(first, s, StringComparison.Ordinal)) allEqual = false;
                    }

                    if (hasLong && !allEqual)
                    {
                        if (runKeys == null || runKeys.Length < runLen)
                        {
                            runKeys = new string[runLen];
                            runPositions = new int[runLen];
                        }

                        for (var k = 0; k < runLen; k++)
                        {
                            var pos = positions[i + k];
                            runKeys[k] = rawKeys[pos];
                            runPositions![k] = pos;
                        }

                        Array.Sort(runKeys, runPositions!, 0, runLen, comparer);
                        for (var k = 0; k < runLen; k++) positions[i + k] = runPositions![k];
                    }
                }

                i = j;
            }
        }

        private static long Reversed(long key, bool descending) => descending ? ~key : key;

        // Dnet.Blazor sorts a decimal column by the decimal each value's text parses to. A double's text is its shortest round-trip
        // text; within decimal's exact range (NumberText.IsExactDecimal) those decimals are in the doubles' order, and equal exactly
        // when the doubles are. So a column of such doubles sorts by the doubles: Array.Sort makes comparisons with the same results,
        // in the same order of equal values, without a text and a decimal parse per row. That needs a culture whose text the parse
        // reads: "-" and "+" signs, and "." or "," as decimal separator. Null values come first in both: decimal.MinValue is below
        // every such decimal, and negative infinity below every such double; no key is NaN, which Array.Sort would move first.
        // Any other column sorts by the decimals.
        private List<TreeRowNode<TItem>> SortDecimals(TreeRowNode<TItem>? ownerTree, List<TreeRowNode<TItem>> nodes, GridColumn<TItem> gridColumn, bool isGroup,
            CellParams<TItem> cellParams, bool descending, bool hyphenMinus, bool decimalSeparator)
        {
            // Read once, as before, into a kept array that is emptied below: it holds a million boxed values meanwhile.
            var values = AcquireBuffer(ref scratchValues, nodes.Count);
            var doubles = hyphenMinus && decimalSeparator && NumberFormatInfo.CurrentInfo.PositiveSign == "+";
            for (var i = 0; i < nodes.Count; i++)
            {
                cellParams.RowData = nodes[i].Data!.RowData;
                var data = isGroup ? nodes[i].Value : gridColumn.CellDataFn!(cellParams);
                values[i] = data;
                if (doubles && data is not null && (data is not double value || !NumberText.IsExactDecimal(value))) doubles = false;
            }

            if (doubles)
            {
                var doubleKeys = AcquireBuffer(ref scratchDoubleKeys, values.Length);
                for (var i = 0; i < values.Length; i++)
                {
                    var key = values[i] is double value ? value : double.NegativeInfinity;
                    doubleKeys[i] = descending ? -key : key;
                }

                ReleaseValues(values);
                var sorted = Order(nodes, doubleKeys);
                if (ownerTree != null) Remember(ownerTree, sorted, gridColumn, SortKeyKind.Double, doubleKeys: doubleKeys);
                return sorted;
            }

            var decimalKeys = AcquireBuffer(ref scratchDecimalKeys, values.Length);
            for (var i = 0; i < values.Length; i++)
            {
                var data = values[i];
                var key = data == null ? decimal.MinValue : ParseDecimal(data, hyphenMinus, decimalSeparator);
                decimalKeys[i] = descending ? -key : key;
            }

            ReleaseValues(values);
            var sortedDecimals = Order(nodes, decimalKeys);
            if (ownerTree != null) Remember(ownerTree, sortedDecimals, gridColumn, SortKeyKind.Decimal, decimalKeys: decimalKeys);
            return sortedDecimals;
        }

        private void ReleaseValues(object?[] values)
        {
            Array.Clear(values, 0, values.Length);
            scratchValues = values;
        }

        // Integral and decimal values are the numbers their text parses to: they skip the text (a million rows, a million strings).
        // A negative one does when the current culture writes it with "-", which the invariant parse reads.
        private static decimal ParseDecimal(object data, bool hyphenMinus, bool decimalSeparator) => data switch
        {
            decimal value when (value >= 0 || hyphenMinus) && (decimalSeparator || decimal.Truncate(value) == value) => value,
            int value when value >= 0 || hyphenMinus => value,
            long value when value >= 0 || hyphenMinus => value,
            short value when value >= 0 || hyphenMinus => value,
            byte value => value,
            _ => ParseDecimalText(data),
        };

        private static long ParseLong(object data, bool hyphenMinus) => data switch
        {
            int value when value >= 0 || hyphenMinus => value,
            long value when value >= 0 || hyphenMinus => value,
            short value when value >= 0 || hyphenMinus => value,
            sbyte value when value >= 0 || hyphenMinus => value,
            byte value => value,
            ushort value => value,
            uint value => value,
            _ => ParseLongText(data),
        };

        private static decimal ParseDecimalText(object data)
        {
            var dataString = data?.ToString();
            if (string.IsNullOrWhiteSpace(dataString)) return decimal.MinValue;
            // Commas are taken as decimal separators.
            dataString = dataString!.Replace(',', '.');
            return decimal.TryParse(dataString, NumberStyles.Float, InvariantCulture, out var result) ? result : decimal.MinValue;
        }

        private static long ParseLongText(object data)
        {
            var dataString = data?.ToString();
            if (string.IsNullOrWhiteSpace(dataString)) return long.MinValue;
            return long.TryParse(dataString, NumberStyles.Integer, InvariantCulture, out var result) ? result : long.MinValue;
        }

        private static DateTime ParseDateTime(object data)
        {
            var dataString = data?.ToString();
            if (string.IsNullOrWhiteSpace(dataString)) return DateTime.MinValue;
            return DateTime.TryParse(dataString, InvariantCulture, DateTimeStyles.None, out var result) ? result : DateTime.MinValue;
        }

        private static bool ParseBoolean(object data)
        {
            var dataString = data?.ToString();
            if (string.IsNullOrWhiteSpace(dataString)) return false;
            return bool.TryParse(dataString, out var result) && result;
        }
    }

    /// <summary>The grid's advanced filters: one or two conditions per column, every column must match. Port of Dnet.Blazor's <c>AdvancedFiltering&lt;TItem&gt;</c>.</summary>
    public class AdvancedFiltering<TItem> : IAdvancedFiltering<TItem>
    {
        private static readonly CultureInfo InvariantCulture = CultureInfo.InvariantCulture;

        private TreeRowNode<TItem>? lastTree;
        private int lastRowCount;
        private CultureInfo? lastCulture;
        private CompiledFilter[]? lastFilters;

        internal void Forget()
        {
            lastTree = null;
            lastRowCount = 0;
            lastCulture = null;
            lastFilters = null;
        }

        /// <inheritdoc />
        public List<GridColumn<TItem>> InitAdvancedFilterModels(List<GridColumn<TItem>> gridColumns, FilterOperator defaultAdvancedFilterOperator)
        {
            foreach (var gridColumn in gridColumns)
            {
                if (gridColumn.AdvancedFilterModel.Column == null && gridColumn.CellDataType != CellDataType.None && gridColumn.EnableAdvancedFilter)
                {
                    gridColumn.AdvancedFilterModel = new AdvancedFilterModel
                    {
                        Operator = gridColumn.CellDataType == CellDataType.Text ? defaultAdvancedFilterOperator : FilterOperator.None,
                        AdditionalOperator = FilterOperator.None,
                        Type = gridColumn.CellDataType,
                        Column = gridColumn.DataField,
                        Value = string.Empty,
                        AdditionalValue = string.Empty,
                    };
                }
            }

            return gridColumns;
        }

        /// <inheritdoc />
        public TreeRowNode<TItem> FilterBy(TreeRowNode<TItem> tree, List<AdvancedFilterModel> advancedFilterList, List<GridColumn<TItem>> gridColumns, CellParams<TItem> cellParams)
        {
            if (advancedFilterList == null || advancedFilterList.Count == 0)
            {
                ResetAdvancedVisibilityState(tree);
                Forget();
                return tree;
            }

            var columnDictionary = gridColumns.ToDictionary(col => col.DataField, col => col);
            var validFilters = advancedFilterList.Where(f => IsValidFilter(f, columnDictionary))
                .Select(f => new CompiledFilter(f, columnDictionary[f.Column!])).ToArray();
            if (validFilters.Length == 0)
            {
                ResetAdvancedVisibilityState(tree);
                Forget();
                return tree;
            }

            // Filtering writes every node below the root, so only the root is reset. A loop over the rows, not a call per row.
            if (tree.Data != null) tree.Data.AdvShow = true;
            var children = tree.Children!;
            var grouped = false;
            for (var i = 0; i < children.Count; i++)
            {
                var child = children[i];
                var data = child.Data!;
                if (data.IsGroup)
                {
                    grouped = true;
                    ProcessNode(child, validFilters, cellParams);
                }
                else
                {
                    data.AdvShow = EvaluateAllFilters(child, validFilters, cellParams);
                }
            }

            if (grouped)
            {
                Forget();
            }
            else
            {
                lastTree = tree;
                lastRowCount = children.Count;
                lastCulture = CultureInfo.CurrentCulture;
                lastFilters = validFilters;
            }

            return tree;
        }

        // Re-evaluates the current advanced filters on a small batch of changed leaves when they match the last pass on `tree`.
        internal bool TryUpdateNodes(TreeRowNode<TItem> tree, List<TreeRowNode<TItem>> changed, List<AdvancedFilterModel> advancedFilterList,
            List<GridColumn<TItem>> gridColumns, CellParams<TItem> cellParams, out bool visibilityChanged)
        {
            visibilityChanged = false;
            var children = tree.Children;
            if (!ReferenceEquals(tree, lastTree) || lastFilters == null || children == null || children.Count != lastRowCount
                || !ReferenceEquals(CultureInfo.CurrentCulture, lastCulture))
                return false;
            var columnDictionary = gridColumns.ToDictionary(col => col.DataField, col => col);
            var compiled = advancedFilterList.Where(f => IsValidFilter(f, columnDictionary))
                .Select(f => new CompiledFilter(f, columnDictionary[f.Column!])).ToArray();
            if (compiled.Length != lastFilters.Length) return false;
            for (var i = 0; i < compiled.Length; i++)
            {
                if (!compiled[i].Matches(lastFilters[i])) return false;
            }

            for (var i = 0; i < changed.Count; i++)
            {
                var node = changed[i];
                var data = node.Data!;
                var show = EvaluateAllFilters(node, compiled, cellParams);
                if (data.AdvShow != show)
                {
                    data.AdvShow = show;
                    visibilityChanged = true;
                }
            }

            return true;
        }

        private static void ResetAdvancedVisibilityState(TreeRowNode<TItem> tree)
        {
            if (tree.Data != null) tree.Data.AdvShow = true;
            var children = tree.Children;
            if (children == null) return;
            for (var i = 0; i < children.Count; i++)
            {
                var child = children[i];
                if (child.Children is { Count: > 0 }) ResetAdvancedVisibilityState(child);
                else if (child.Data != null) child.Data.AdvShow = true;
            }
        }

        private static bool IsValidFilter(AdvancedFilterModel filter, Dictionary<string, GridColumn<TItem>> columnDictionary)
        {
            if (!columnDictionary.ContainsKey(filter.Column!)) return false;
            var hasFirstPart = !string.IsNullOrWhiteSpace(filter.Value) && filter.Operator != FilterOperator.None;
            var hasSecondPart = !string.IsNullOrWhiteSpace(filter.AdditionalValue) && filter.AdditionalOperator != FilterOperator.None;
            return hasFirstPart || hasSecondPart;
        }

        private static bool ProcessNode(TreeRowNode<TItem> tree, CompiledFilter[] validFilters, CellParams<TItem> cellParams)
        {
            if (!tree.Data!.IsGroup)
            {
                tree.Data.AdvShow = EvaluateAllFilters(tree, validFilters, cellParams);
                return tree.Data.AdvShow;
            }

            var hasVisibleChild = false;
            foreach (var child in tree.Children!)
            {
                if (ProcessNode(child, validFilters, cellParams)) hasVisibleChild = true;
            }

            tree.Data.AdvShow = hasVisibleChild;
            return tree.Data.AdvShow;
        }

        private static bool EvaluateAllFilters(TreeRowNode<TItem> tree, CompiledFilter[] validFilters, CellParams<TItem> cellParams)
        {
            foreach (var filter in validFilters)
            {
                if (!EvaluateSingleFilter(tree, filter, cellParams)) return false;
            }

            return true;
        }

        // Dnet.Blazor reads the cell for each part of a filter; a value function is a read, so the port reads it once per filter,
        // and formats it once.
        private static bool EvaluateSingleFilter(TreeRowNode<TItem> tree, CompiledFilter filter, CellParams<TItem> cellParams)
        {
            cellParams.RowData = tree.Data!.RowData;
            cellParams.GridColumn = filter.Column;
            cellParams.RowNode = tree.Data;
            var cellValue = filter.Column.CellDataFn!(cellParams);
            string? cellText = null;
            var firstPartResult = filter.First is null || EvaluateFilterPart(filter, filter.First, cellValue, ref cellText);
            var secondPartResult = filter.Second is null || EvaluateFilterPart(filter, filter.Second, cellValue, ref cellText);
            return filter.Condition switch
            {
                FilterCondition.None => firstPartResult,
                FilterCondition.And => firstPartResult && secondPartResult,
                FilterCondition.Or => firstPartResult || secondPartResult,
                _ => true,
            };
        }

        private static bool EvaluateFilterPart(CompiledFilter filter, FilterPart part, object? cellValue, ref string? cellText)
        {
            if (cellValue == null) return false;
            if (filter.Type == CellDataType.Number) return ApplyNumberFilter(cellValue, part, ref cellText);
            cellText ??= cellValue.ToString() ?? string.Empty;
            if (cellText.Length == 0) return false;
            return filter.Type switch
            {
                CellDataType.Text => ApplyTextFilter(cellText, part),
                CellDataType.Boolean => cellText.IndexOf(part.Value, StringComparison.OrdinalIgnoreCase) >= 0,
                CellDataType.Date => part.HasDate && DateTime.TryParse(cellText, InvariantCulture, DateTimeStyles.None, out var cellDate)
                    && CompareDates(cellDate, part.Date, part.Operator),
                _ => true,
            };
        }

        // Dnet.Blazor lowers both texts, then compares them ignoring case. For ASCII texts lowering changes nothing such a comparison
        // sees, so they are compared as they are, without a new string per row.
        private static bool ApplyTextFilter(string cellData, FilterPart part)
        {
            var ascii = part.IsAscii && NumberText.IsAscii(cellData);
            var cell = ascii ? cellData : cellData.ToLowerInvariant();
            var value = ascii ? part.Value : part.LowerValue;
            var upper = ascii ? part.AsciiUpper : null;
            return part.Operator switch
            {
                FilterOperator.Contains => TextSearch.IndexOfIgnoreCase(cell, value, upper) >= 0,
                FilterOperator.NotContains => TextSearch.IndexOfIgnoreCase(cell, value, upper) < 0,
                FilterOperator.Equals => string.Equals(cell, value, StringComparison.OrdinalIgnoreCase),
                FilterOperator.NotEquals => !string.Equals(cell, value, StringComparison.OrdinalIgnoreCase),
                FilterOperator.StartsWith => cell.StartsWith(value, StringComparison.OrdinalIgnoreCase),
                FilterOperator.EndsWith => cell.EndsWith(value, StringComparison.OrdinalIgnoreCase),
                _ => true,
            };
        }

        // Dnet.Blazor parses the cell's text and the filter's value as integers: a decimal cell (115000.5) never matched, and neither did
        // a long or a decimal value. The port compares the numbers: a cell's number is the decimal its invariant text gives, which for
        // a double or a float is its shortest round-trip text; another cell's number is its text read as an invariant integer or
        // decimal. NaN, infinities and values beyond decimal's range have none, as text that does not parse.
        private static bool ApplyNumberFilter(object cellValue, FilterPart part, ref string? cellText)
        {
            if (!part.HasNumber) return false;
            int comparison;
            switch (cellValue)
            {
                case int v when part.IsInt32:
                    comparison = v.CompareTo(part.Int32);
                    break;
                case double v:
                    if (!NumberText.TryCompare(v, part.Number, part.Double, out comparison)) return false;
                    break;
                case float v:
                    if (!NumberText.TryCompare(v, part.Number, part.Single, out comparison)) return false;
                    break;
                default:
                    if (!NumberText.TryDecimal(cellValue, out var number))
                    {
                        cellText ??= cellValue.ToString() ?? string.Empty;
                        if (!decimal.TryParse(cellText, NumberText.FilterStyles, InvariantCulture, out number)) return false;
                    }

                    comparison = number.CompareTo(part.Number);
                    break;
            }

            return part.Operator switch
            {
                FilterOperator.Equals => comparison == 0,
                FilterOperator.NotEquals => comparison != 0,
                FilterOperator.GreaterThan => comparison > 0,
                FilterOperator.LessThan => comparison < 0,
                FilterOperator.GreaterThanOrEqual => comparison >= 0,
                FilterOperator.LessThanOrEqual => comparison <= 0,
                _ => true,
            };
        }

        private static bool CompareDates(DateTime cellDate, DateTime filterDate, FilterOperator filterOperator) => filterOperator switch
        {
            FilterOperator.Equals => cellDate.Date == filterDate.Date,
            FilterOperator.NotEquals => cellDate.Date != filterDate.Date,
            FilterOperator.GreaterThan => cellDate > filterDate,
            FilterOperator.LessThan => cellDate < filterDate,
            FilterOperator.GreaterThanOrEqual => cellDate >= filterDate,
            FilterOperator.LessThanOrEqual => cellDate <= filterDate,
            _ => true,
        };

        // A filter of one column with its parts' values prepared once, instead of once per row.
        private sealed class CompiledFilter
        {
            public CompiledFilter(AdvancedFilterModel model, GridColumn<TItem> column)
            {
                Column = column;
                Type = model.Type;
                Condition = model.Condition;
                if (!string.IsNullOrWhiteSpace(model.Value) && model.Operator != FilterOperator.None) First = new FilterPart(model.Value!, model.Operator);
                if (!string.IsNullOrWhiteSpace(model.AdditionalValue) && model.AdditionalOperator != FilterOperator.None)
                    Second = new FilterPart(model.AdditionalValue!, model.AdditionalOperator);
            }

            public GridColumn<TItem> Column { get; }

            public CellDataType Type { get; }

            public FilterCondition Condition { get; }

            public FilterPart? First { get; }

            public FilterPart? Second { get; }

            public bool Matches(CompiledFilter other) =>
                ReferenceEquals(Column, other.Column) && Type == other.Type && Condition == other.Condition
                && PartMatches(First, other.First) && PartMatches(Second, other.Second);

            private static bool PartMatches(FilterPart? a, FilterPart? b) =>
                a is null ? b is null : b is not null && a.Operator == b.Operator && string.Equals(a.Value, b.Value, StringComparison.Ordinal);
        }

        private sealed class FilterPart
        {
            public FilterPart(string value, FilterOperator filterOperator)
            {
                Value = value;
                Operator = filterOperator;
                LowerValue = value.ToLowerInvariant();
                IsAscii = NumberText.IsAscii(value);
                AsciiUpper = TextSearch.AsciiUpper(value);
                HasNumber = decimal.TryParse(value, NumberText.FilterStyles, InvariantCulture, out var number);
                Number = number;
                IsInt32 = HasNumber && decimal.Truncate(number) == number && number is >= int.MinValue and <= int.MaxValue;
                Int32 = IsInt32 ? (int)number : 0;
                // The number rounded to the nearest double and float, as a cell's text is (NumberText.TryCompare).
                var exact = number.ToString(InvariantCulture);
                Double = HasNumber ? double.Parse(exact, NumberStyles.Float, InvariantCulture) : 0;
                Single = HasNumber ? float.Parse(exact, NumberStyles.Float, InvariantCulture) : 0;
                HasDate = DateTime.TryParse(value, InvariantCulture, DateTimeStyles.None, out var date);
                Date = date;
            }

            public string Value { get; }

            public FilterOperator Operator { get; }

            public string LowerValue { get; }

            public bool IsAscii { get; }

            public string? AsciiUpper { get; }

            public bool HasNumber { get; }

            public decimal Number { get; }

            public bool IsInt32 { get; }

            public int Int32 { get; }

            public double Double { get; }

            public float Single { get; }

            public bool HasDate { get; }

            public DateTime Date { get; }
        }
    }

    // Shared by the filters and the sorting: the cases where a value's text need not be built, with the same result as building it.
    // A case-insensitive search with string.IndexOf(value, OrdinalIgnoreCase)'s result, faster for ASCII texts: ignoring case, an
    // ASCII letter equals only itself in the other case. A text with any other character is searched by string.IndexOf itself.
    internal static class TextSearch
    {
        public static string? AsciiUpper(string value)
        {
            if (value.Length == 0) return null;
            var chars = new char[value.Length];
            for (var i = 0; i < value.Length; i++)
            {
                var c = value[i];
                if (c > 0x7F) return null;
                chars[i] = c is >= 'a' and <= 'z' ? (char)(c - 32) : c;
            }

            return new string(chars);
        }

        public static int IndexOfIgnoreCase(string text, string value, string? asciiUpper)
        {
            if (asciiUpper is null) return text.IndexOf(value, StringComparison.OrdinalIgnoreCase);
            foreach (var c in text)
            {
                if (c > 0x7F) return text.IndexOf(value, StringComparison.OrdinalIgnoreCase);
            }

            var length = asciiUpper.Length;
            var first = asciiUpper[0];
            var firstLower = first is >= 'A' and <= 'Z' ? (char)(first + 32) : first;
            for (var i = 0; i <= text.Length - length; i++)
            {
                var c = text[i];
                if (c != first && c != firstLower) continue;
                var j = 1;
                for (; j < length; j++)
                {
                    var t = text[i + j];
                    if (t is >= 'a' and <= 'z') t = (char)(t - 32);
                    if (t != asciiUpper[j]) break;
                }

                if (j == length) return i;
            }

            return -1;
        }
    }

    internal static class NumberText
    {
        // The current culture writes negative numbers with "-", which the invariant parse reads back.
        public static bool HyphenMinus() => NumberFormatInfo.CurrentInfo.NegativeSign == "-";

        // The current culture's decimal separator is one the sorting's invariant parse reads ("," becomes ".").
        public static bool ReadableDecimalSeparator() => NumberFormatInfo.CurrentInfo.NumberDecimalSeparator is "." or ",";

        public static bool IsAscii(string text)
        {
            foreach (var c in text)
            {
                if (c > 0x7F) return false;
            }

            return true;
        }

        // An advanced filter's number, and a cell's text that is not a number's: an invariant integer or decimal, signed.
        public const NumberStyles FilterStyles = NumberStyles.Integer | NumberStyles.AllowDecimalPoint;

        // 2^96: decimal.MaxValue is 2^96 - 1, and a double below it has a shortest text decimal holds.
        private const double DecimalLimit = 79228162514264337593543950336.0;

        // The value of an integer or a decimal, which its invariant text parses to; false for other values.
        public static bool TryDecimal(object value, out decimal number)
        {
            switch (value)
            {
                case decimal v: number = v; return true;
                case int v: number = v; return true;
                case long v: number = v; return true;
                case short v: number = v; return true;
                case sbyte v: number = v; return true;
                case byte v: number = v; return true;
                case ushort v: number = v; return true;
                case uint v: number = v; return true;
                case ulong v: number = v; return true;
                default: number = 0; return false;
            }
        }

        // True when the decimal that a double's shortest round-trip text parses to is that text, digit for digit: zero, or a magnitude
        // from 1e-10 (17 significant digits end by the 27th decimal place; decimal keeps 28) up to 2^96.
        public static bool IsExactDecimal(double value)
        {
            var magnitude = Math.Abs(value);
            return value == 0 || (magnitude >= 1e-10 && magnitude < DecimalLimit);
        }

        // Compares the decimal of a double's shortest round-trip text with a number, given that number rounded to the nearest double.
        // Rounding to the nearest double keeps order: when the number rounds to another double, the doubles' order is the decimals'
        // order and the text is not built. False when the text has no decimal (NaN, infinities, beyond decimal's range).
        public static bool TryCompare(double value, decimal number, double numberAsDouble, out int comparison)
        {
            if (value != numberAsDouble && IsExactDecimal(value))
            {
                comparison = value < numberAsDouble ? -1 : 1;
                return true;
            }

            return TryCompareText(value.ToString(CultureInfo.InvariantCulture), number, out comparison);
        }

        // The same for a float and its shortest text (9 significant digits at most).
        public static bool TryCompare(float value, decimal number, float numberAsSingle, out int comparison)
        {
            var magnitude = Math.Abs(value);
            if (value != numberAsSingle && (value == 0 || (magnitude >= 1e-10f && magnitude < DecimalLimit)))
            {
                comparison = value < numberAsSingle ? -1 : 1;
                return true;
            }

            return TryCompareText(value.ToString(CultureInfo.InvariantCulture), number, out comparison);
        }

        private static bool TryCompareText(string text, decimal number, out int comparison)
        {
            var parsed = decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value);
            comparison = parsed ? value.CompareTo(number) : 0;
            return parsed;
        }

        // The current culture's text of a number, as ToString() writes it, into a buffer instead of a new string.
        public static bool TryFormatNumber(object value, Span<char> buffer, out int written)
        {
            switch (value)
            {
                case int v:
                    return v.TryFormat(buffer, out written);
                case long v:
                    return v.TryFormat(buffer, out written);
                case double v:
                    return v.TryFormat(buffer, out written);
                case float v:
                    return v.TryFormat(buffer, out written);
                case decimal v:
                    return v.TryFormat(buffer, out written);
                default:
                    written = 0;
                    return false;
            }
        }
    }

    /// <summary>The grid's grouping: group rows by a column's value, nested in order. Port of Dnet.Blazor's <c>Grouping&lt;TItem&gt;</c>.</summary>
    /// <remarks>
    /// Each row's value is read once per operation. Dnet.Blazor caches the values by the column's name and the row data's hash code:
    /// a string and an entry per row, and the value of another row when two rows' hash codes collide (about a hundred times among a
    /// million objects). The port reads the value directly.
    /// </remarks>
    public class Grouping<TItem> : IGrouping<TItem>
    {
        /// <inheritdoc />
        public TreeRowNode<TItem> AddGroupByColumn(TreeRowNode<TItem> tree, GridColumn<TItem> gridColumn, List<GridColumn<TItem>> gridColumns, ref long lastId, CellParams<TItem> cellParams)
        {
            if (gridColumn.RowGroup && gridColumn.RowGroupIndex != -1) return AuxAddGroupByColumn(tree, gridColumn, ref lastId, cellParams);
            var groupedGridColumns = gridColumns.Where(e => e.RowGroup).ToList();
            var lastLevel = groupedGridColumns.Count > 0 ? groupedGridColumns.Max(e => e.RowGroupIndex) : -1;
            gridColumn.RowGroup = true;
            gridColumn.RowGroupIndex = lastLevel + 1;
            return AuxAddGroupByColumn(tree, gridColumn, ref lastId, cellParams);
        }

        /// <summary>Groups the leaves under <paramref name="tree"/> by <paramref name="gridColumn"/>.</summary>
        public TreeRowNode<TItem> AuxAddGroupByColumn(TreeRowNode<TItem> tree, GridColumn<TItem> gridColumn, ref long lastId, CellParams<TItem> cellParams)
        {
            cellParams.GridColumn = gridColumn;
            cellParams.RowNode = tree.Data;
            if (tree.Data!.IsGroup && tree.Children!.Count > 0 && !tree.Children[0].Data!.IsGroup)
            {
                GroupLeafNodes(tree, gridColumn, ref lastId, cellParams);
            }
            else
            {
                foreach (var child in tree.Children!) AuxAddGroupByColumn(child, gridColumn, ref lastId, cellParams);
            }

            return tree;
        }

        private void GroupLeafNodes(TreeRowNode<TItem> tree, GridColumn<TItem> gridColumn, ref long lastId, CellParams<TItem> cellParams) =>
            tree.Children = GroupLeaves(tree.Children!, gridColumn, ref lastId, cellParams);

        // What a grouping notes besides its lists, kept for the next one. Between groupings they hold no text and no value.
        private readonly Dictionary<string, int> groupsByKey = new();
        private readonly List<string> groupKeys = new();
        private Dictionary<long, int>? groupsByNumber;
        private int[] groupCounts = new int[16];
        private int[]? groupOfRow;

        // Grouping in two passes. The first reads each row's value once and notes its group, a number, counting the group's
        // rows; the second makes each group's list with the capacity it needs and fills it. The groups, their order (that of
        // their first row, with the rows without a value last) and their rows' order are those of one pass over a dictionary of
        // lists, which is what Dnet.Blazor does; the lists no longer grow by doubling, and an integer's text is made per value, not per row.
        // The first pass is one loop over locals: split into a method per row it took twice as long in the AOT build.
        private List<TreeRowNode<TItem>> GroupLeaves(List<TreeRowNode<TItem>> leaves, GridColumn<TItem> gridColumn, ref long lastId,
            CellParams<TItem> cellParams)
        {
            var n = leaves.Count;
            var groupOf = groupOfRow;
            // The buffer of the previous grouping, unless it is too short or more than twice as long.
            if (groupOf is null || groupOf.Length < n || groupOf.Length > 2L * n) groupOfRow = groupOf = new int[n];
            var byKey = groupsByKey;
            var keys = groupKeys;
            var byNumber = groupsByNumber;
            var counts = groupCounts;
            // Empty already, unless a column function threw in the middle of the previous grouping.
            byKey.Clear();
            keys.Clear();
            byNumber?.Clear();
            var without = 0;
            string? lastKey = null;
            var lastGroup = -1;
            var hasLastNumber = false;
            var lastNumber = 0L;
            var lastNumberGroup = -1;
            var typed = gridColumn.HasTypedData;
            if (typed)
            {
                // A typed function (ADR-0031): the value is read without an object, and found by a number that is the same
                // only for values with the same text (an integer, a double's bits, a date's ticks, a boolean as 0 or 1).
                var integers = gridColumn.IntegerDataFn;
                var decimals = gridColumn.DecimalDataFn;
                var dates = gridColumn.DateDataFn;
                var booleans = gridColumn.BooleanDataFn;
                var kind = integers is not null ? 1 : decimals is not null ? 2 : dates is not null ? 3 : 4;
                byNumber ??= groupsByNumber = new Dictionary<long, int>();
                for (var i = 0; i < n; i++)
                {
                    var row = leaves[i].Data!.RowData;
                    var has = false;
                    var number = 0L;
                    if (row is not null)
                    {
                        switch (kind)
                        {
                            case 1:
                            {
                                var value = integers!(row);
                                has = value.HasValue;
                                number = value.GetValueOrDefault();
                                break;
                            }
                            case 2:
                            {
                                var value = decimals!(row);
                                has = value.HasValue;
                                number = BitConverter.DoubleToInt64Bits(value.GetValueOrDefault());
                                break;
                            }
                            case 3:
                            {
                                var value = dates!(row);
                                has = value.HasValue;
                                number = value.GetValueOrDefault().Ticks;
                                break;
                            }
                            default:
                            {
                                var value = booleans!(row);
                                has = value.HasValue;
                                number = value.GetValueOrDefault() ? 1L : 0L;
                                break;
                            }
                        }
                    }

                    if (!has)
                    {
                        groupOf[i] = -1;
                        without++;
                        continue;
                    }

                    int group;
                    if (hasLastNumber && number == lastNumber)
                    {
                        group = lastNumberGroup;
                    }
                    else
                    {
                        if (!byNumber.TryGetValue(number, out group))
                        {
                            // The text the value's object would give: the group's name, made once per value.
                            var key = kind switch
                            {
                                1 => number.ToString(),
                                2 => BitConverter.Int64BitsToDouble(number).ToString(),
                                3 => new DateTime(number).ToString(),
                                _ => (number != 0).ToString(),
                            };
                            if (!byKey.TryGetValue(key, out group)) group = NewGroup(key, ref counts);
                            byNumber.Add(number, group);
                        }

                        hasLastNumber = true;
                        lastNumber = number;
                        lastNumberGroup = group;
                    }

                    counts[group]++;
                    groupOf[i] = group;
                }
            }

            for (var i = 0; !typed && i < n; i++)
            {
                cellParams.RowData = leaves[i].Data!.RowData;
                var value = gridColumn.CellDataFn!(cellParams);
                int group;
                if (value is string text)
                {
                    // Rows that follow each other often share a value: the same text is the same group, without a lookup.
                    if (lastKey is not null && (ReferenceEquals(text, lastKey) || string.Equals(text, lastKey))) group = lastGroup;
                    else
                    {
                        if (!byKey.TryGetValue(text, out group)) group = NewGroup(text, ref counts);
                        lastKey = text;
                        lastGroup = group;
                    }
                }
                else if (value is null)
                {
                    groupOf[i] = -1;
                    without++;
                    continue;
                }
                else
                {
                    // An integer's text is its value's, whatever its type: its group is found by the number, and the text is
                    // made once per value instead of once per row. Not a double or a decimal: 0.0 equals -0.0 and 1.0m equals
                    // 1.00m, with other texts.
                    long number;
                    var integer = true;
                    switch (value)
                    {
                        case int v: number = v; break;
                        case long v: number = v; break;
                        case short v: number = v; break;
                        case byte v: number = v; break;
                        case sbyte v: number = v; break;
                        case ushort v: number = v; break;
                        case uint v: number = v; break;
                        default:
                            number = 0;
                            integer = false;
                            break;
                    }

                    if (!integer)
                    {
                        var key = value.ToString()!;
                        if (!byKey.TryGetValue(key, out group)) group = NewGroup(key, ref counts);
                    }
                    else if (hasLastNumber && number == lastNumber)
                    {
                        group = lastNumberGroup;
                    }
                    else
                    {
                        byNumber ??= groupsByNumber = new Dictionary<long, int>();
                        if (!byNumber.TryGetValue(number, out group))
                        {
                            var key = value.ToString()!;
                            if (!byKey.TryGetValue(key, out group)) group = NewGroup(key, ref counts);
                            byNumber.Add(number, group);
                        }

                        hasLastNumber = true;
                        lastNumber = number;
                        lastNumberGroup = group;
                    }
                }

                counts[group]++;
                groupOf[i] = group;
            }

            // One list per group, and a last one for the rows without a value.
            var groups = new List<TreeRowNode<TItem>>[keys.Count + 1];
            for (var g = 0; g < keys.Count; g++) groups[g] = new List<TreeRowNode<TItem>>(counts[g]);
            var last = groups[keys.Count] = new List<TreeRowNode<TItem>>(without);
            for (var i = 0; i < n; i++)
            {
                var group = groupOf[i];
                (group < 0 ? last : groups[group]).Add(leaves[i]);
            }

            var newChildren = new List<TreeRowNode<TItem>>(keys.Count + (without > 0 ? 1 : 0));
            for (var g = 0; g < keys.Count; g++) newChildren.Add(CreateGroupNode(keys[g], groups[g], gridColumn, ref lastId));
            if (without > 0) newChildren.Add(CreateGroupNode(null, last, gridColumn, ref lastId));
            // The texts and the values belong to the rows: they are not kept after the grouping.
            byKey.Clear();
            keys.Clear();
            return newChildren;
        }

        // A group for a text seen for the first time, with no rows yet.
        private int NewGroup(string key, ref int[] counts)
        {
            var group = groupKeys.Count;
            groupsByKey.Add(key, group);
            groupKeys.Add(key);
            if (group == counts.Length)
            {
                Array.Resize(ref counts, 2 * group);
                groupCounts = counts;
            }

            counts[group] = 0;
            return group;
        }

        private static TreeRowNode<TItem> CreateGroupNode(string? groupValue, List<TreeRowNode<TItem>> children, GridColumn<TItem> gridColumn, ref long lastId) => new()
        {
            Data = new RowNode<TItem> { IsGroup = true, Show = true, AdvShow = true, RowNodeId = ++lastId },
            Children = children,
            ColumnName = gridColumn.DataField,
            Value = groupValue,
        };

        /// <inheritdoc />
        public TreeRowNode<TItem> RemoveGroupByColumn(TreeRowNode<TItem> tree, GridColumn<TItem> gridColumn, List<GridColumn<TItem>> gridColumns, ref long lastId, CellParams<TItem> cellParams)
        {
            var rowGroupIndex = gridColumn.RowGroupIndex;
            gridColumn.RowGroup = false;
            gridColumn.RowGroupIndex = -1;
            foreach (var gridCol in gridColumns.Where(g => g.RowGroup && g.RowGroupIndex > rowGroupIndex)) gridCol.RowGroupIndex--;
            return AuxRemoveGroupByColumn(tree, gridColumn, gridColumns, ref lastId, cellParams);
        }

        /// <summary>Removes the level grouped by <paramref name="gridColumn"/> under <paramref name="tree"/>.</summary>
        public TreeRowNode<TItem> AuxRemoveGroupByColumn(TreeRowNode<TItem> tree, GridColumn<TItem> gridColumn, List<GridColumn<TItem>> gridColumns, ref long lastId, CellParams<TItem> cellParams)
        {
            cellParams.RowNode = tree.Data;
            if (tree.Children!.Count > 0 && tree.Children[0].ColumnName == gridColumn.DataField)
            {
                ProcessGroupRemoval(tree, gridColumns, ref lastId, cellParams);
            }
            else
            {
                foreach (var child in tree.Children) AuxRemoveGroupByColumn(child, gridColumn, gridColumns, ref lastId, cellParams);
            }

            return tree;
        }

        private void ProcessGroupRemoval(TreeRowNode<TItem> tree, List<GridColumn<TItem>> gridColumns, ref long lastId, CellParams<TItem> cellParams)
        {
            var firstChild = tree.Children![0];
            if (firstChild.Children!.Count == 0)
            {
                tree.Children.Clear();
                return;
            }

            var firstGrandChild = firstChild.Children[0];
            if (!firstGrandChild.Data!.IsGroup || (firstGrandChild.Children!.Count > 0 && firstGrandChild.Children[0].Data!.IsGroup))
            {
                FlattenGroups(tree);
            }
            else
            {
                RegroupByNextColumn(tree, gridColumns, ref lastId, cellParams);
            }
        }

        private static void FlattenGroups(TreeRowNode<TItem> tree)
        {
            // Counted first: the list of a million rows is made once, not grown to it.
            var count = 0;
            foreach (var child in tree.Children!) count += child.Children!.Count;
            var flattenedNodes = new List<TreeRowNode<TItem>>(count);
            foreach (var child in tree.Children!) flattenedNodes.AddRange(child.Children!);
            tree.Children = flattenedNodes;
        }

        private void RegroupByNextColumn(TreeRowNode<TItem> tree, List<GridColumn<TItem>> gridColumns, ref long lastId, CellParams<TItem> cellParams)
        {
            var firstGrandChild = tree.Children![0].Children![0];
            var subtreeGridColumn = gridColumns.FirstOrDefault(e => e.DataField == firstGrandChild.ColumnName);
            if (subtreeGridColumn == null)
            {
                FlattenGroups(tree);
                return;
            }

            // The rows of every group of the level below, in the order those groups list them.
            cellParams.GridColumn = subtreeGridColumn;
            var rows = 0;
            foreach (var treeChild in tree.Children)
            foreach (var subtreeChild in treeChild.Children!)
                rows += subtreeChild.Children!.Count;
            var leaves = new List<TreeRowNode<TItem>>(rows);
            foreach (var treeChild in tree.Children)
            foreach (var subtreeChild in treeChild.Children!)
                leaves.AddRange(subtreeChild.Children!);
            tree.Children = GroupLeaves(leaves, subtreeGridColumn, ref lastId, cellParams);
        }
    }

    /// <summary>The grid's rows and row tree, for the app. Port of Dnet.Blazor's <c>GridApi&lt;TItem&gt;</c>.</summary>
    public class GridApi<TItem>
    {
        internal List<RowNode<TItem>> RowNodes { get; set; } = new();

        internal List<RowNode<TItem>> RenderedRowNodes { get; set; } = new();

        internal TreeRowNode<TItem> TreeRowNodes { get; set; } = null!;

        /// <summary>The rows that pass the filters, groups included.</summary>
        public IEnumerable<RowNode<TItem>> GetRowNodes() => RowNodes;

        /// <summary>The same rows as <see cref="GetRowNodes"/>, as Dnet.Blazor returns.</summary>
        public IEnumerable<RowNode<TItem>> GetRenderedRowNodes() => RowNodes;

        /// <summary>The row tree.</summary>
        public TreeRowNode<TItem> GetTreeRowNodes() => TreeRowNodes;
    }

    /// <summary>The default <see cref="IBlGridMessageService{T}"/>: a plain event.</summary>
    public class BlGridMessageService<T> : IBlGridMessageService<T>
    {
        /// <inheritdoc />
        public event Action<BlGridActionMessage<T>>? OnMessage;

        /// <inheritdoc />
        public void SendMessage(BlGridActionMessage<T> actionMessage) => OnMessage?.Invoke(actionMessage);
    }
}
