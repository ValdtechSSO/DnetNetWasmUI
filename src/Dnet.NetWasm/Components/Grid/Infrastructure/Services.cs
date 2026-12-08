using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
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
                if (cellValue is int or long) return IntegerContains(cellValue, filter);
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

        // An integer's text, as ToString() writes it, goes into a buffer instead of a new string per row.
        private static bool IntegerContains(object cellValue, CompiledFilter filter)
        {
            Span<char> buffer = stackalloc char[24];
            return NumberText.TryFormatInteger(cellValue, buffer, out var written) && written > 0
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

        private readonly struct SortItem<T> : IComparable<SortItem<T>> where T : IComparable<T>
        {
            public readonly T Value;
            public readonly int Position;
            public readonly int SortOrder;

            public SortItem(T value, int position, int sortOrder)
            {
                Value = value;
                Position = position;
                SortOrder = sortOrder;
            }

            public int CompareTo(SortItem<T> other) => Value.CompareTo(other.Value) * SortOrder;
        }

        /// <inheritdoc />
        public TreeRowNode<TItem> SortBy(TreeRowNode<TItem> tree, GridColumn<TItem> gridColumn, CellParams<TItem> cellParams)
        {
            if (tree.Children!.Count > 0 && !tree.Children[0].Data!.IsGroup)
            {
                tree.Children = SortNodes(tree.Children, gridColumn, false, cellParams);
            }
            else
            {
                foreach (var child in tree.Children) SortBy(child, gridColumn, cellParams);
            }

            return tree;
        }

        /// <inheritdoc />
        public TreeRowNode<TItem> SortGroupingBy(TreeRowNode<TItem> tree, GridColumn<TItem> gridColumn, CellParams<TItem> cellParams)
        {
            if (tree.Children!.Count > 0 && tree.Children[0].ColumnName == gridColumn.DataField)
            {
                tree.Children = SortNodes(tree.Children, gridColumn, true, cellParams);
            }
            else
            {
                foreach (var child in tree.Children) SortGroupingBy(child, gridColumn, cellParams);
            }

            return tree;
        }

        private static List<TreeRowNode<TItem>> SortNodes(List<TreeRowNode<TItem>> nodes, GridColumn<TItem> gridColumn, bool isGroup, CellParams<TItem> cellParams)
        {
            if (nodes.Count <= 1) return nodes;
            var descending = gridColumn.SortStatus == SortOrder.Descending;
            cellParams.GridColumn = gridColumn;
            var hyphenMinus = NumberText.HyphenMinus();
            var decimalSeparator = NumberText.ReadableDecimalSeparator();
            return gridColumn.CellDataType switch
            {
                CellDataType.Number when gridColumn.IsDecimalCellDataType => SortDecimals(nodes, gridColumn, isGroup, cellParams, descending,
                    hyphenMinus, decimalSeparator),
                CellDataType.Number => Order(nodes, Keys(nodes, gridColumn, isGroup, cellParams,
                    data => Reversed(data == null ? long.MinValue : ParseLong(data, hyphenMinus), descending))),
                CellDataType.Text when !descending => Order(nodes, Keys(nodes, gridColumn, isGroup, cellParams, data => data?.ToString() ?? string.Empty)),
                CellDataType.Text => SortByType(nodes, gridColumn, isGroup, cellParams, -1, data => data?.ToString() ?? string.Empty, string.Empty),
                CellDataType.Date => Order(nodes, Keys(nodes, gridColumn, isGroup, cellParams,
                    data => Reversed((data == null ? DateTime.MinValue : ParseDateTime(data)).Ticks, descending))),
                CellDataType.Boolean => Order(nodes, Keys(nodes, gridColumn, isGroup, cellParams,
                    data => Reversed(data != null && ParseBoolean(data) ? 1L : 0L, descending))),
                _ => nodes,
            };
        }

        private static List<TreeRowNode<TItem>> SortByType<T>(List<TreeRowNode<TItem>> nodes, GridColumn<TItem> gridColumn, bool isGroup,
            CellParams<TItem> cellParams, int sortOrder, Func<object, T> parseFunc, T defaultValue) where T : IComparable<T>
        {
            var sortItems = new SortItem<T>[nodes.Count];
            for (var i = 0; i < nodes.Count; i++)
            {
                cellParams.RowData = nodes[i].Data!.RowData;
                var data = isGroup ? nodes[i].Value : gridColumn.CellDataFn!(cellParams);
                var value = data == null ? defaultValue : parseFunc(data);
                sortItems[i] = new SortItem<T>(value, i, sortOrder);
            }

            // Array.Sort, as Dnet.Blazor: an unstable sort for equal values.
            Array.Sort(sortItems);
            var sortedNodes = new List<TreeRowNode<TItem>>(nodes.Count);
            foreach (var item in sortItems) sortedNodes.Add(nodes[item.Position]);
            return sortedNodes;
        }

        // Each row's key, from its value or its group's (null included).
        private static T[] Keys<T>(List<TreeRowNode<TItem>> nodes, GridColumn<TItem> gridColumn, bool isGroup, CellParams<TItem> cellParams,
            Func<object?, T> key)
        {
            var keys = new T[nodes.Count];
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
        // Descending texts, which cannot be reversed, keep Dnet.Blazor's items.
        private static List<TreeRowNode<TItem>> Order<T>(List<TreeRowNode<TItem>> nodes, T[] keys)
        {
            var positions = new int[keys.Length];
            for (var i = 0; i < positions.Length; i++) positions[i] = i;
            Array.Sort(keys, positions);
            var sortedNodes = new List<TreeRowNode<TItem>>(nodes.Count);
            foreach (var position in positions) sortedNodes.Add(nodes[position]);
            return sortedNodes;
        }

        private static long Reversed(long key, bool descending) => descending ? ~key : key;

        // Dnet.Blazor sorts a decimal column by the decimal each value's text parses to. A double's text is its shortest round-trip
        // text; within decimal's exact range (NumberText.IsExactDecimal) those decimals are in the doubles' order, and equal exactly
        // when the doubles are. So a column of such doubles sorts by the doubles: Array.Sort makes comparisons with the same results,
        // in the same order of equal values, without a text and a decimal parse per row. That needs a culture whose text the parse
        // reads: "-" and "+" signs, and "." or "," as decimal separator. Null values come first in both: decimal.MinValue is below
        // every such decimal, and negative infinity below every such double; no key is NaN, which Array.Sort would move first.
        // Any other column sorts by the decimals.
        private static List<TreeRowNode<TItem>> SortDecimals(List<TreeRowNode<TItem>> nodes, GridColumn<TItem> gridColumn, bool isGroup,
            CellParams<TItem> cellParams, bool descending, bool hyphenMinus, bool decimalSeparator)
        {
            var values = new object?[nodes.Count];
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
                var doubleKeys = new double[values.Length];
                for (var i = 0; i < values.Length; i++)
                {
                    var key = values[i] is double value ? value : double.NegativeInfinity;
                    doubleKeys[i] = descending ? -key : key;
                }

                return Order(nodes, doubleKeys);
            }

            var decimalKeys = new decimal[values.Length];
            for (var i = 0; i < values.Length; i++)
            {
                var data = values[i];
                var key = data == null ? decimal.MinValue : ParseDecimal(data, hyphenMinus, decimalSeparator);
                decimalKeys[i] = descending ? -key : key;
            }

            return Order(nodes, decimalKeys);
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
                return tree;
            }

            var columnDictionary = gridColumns.ToDictionary(col => col.DataField, col => col);
            var validFilters = advancedFilterList.Where(f => IsValidFilter(f, columnDictionary))
                .Select(f => new CompiledFilter(f, columnDictionary[f.Column!])).ToArray();
            if (validFilters.Length == 0)
            {
                ResetAdvancedVisibilityState(tree);
                return tree;
            }

            // Filtering writes every node below the root, so only the root is reset. A loop over the rows, not a call per row.
            if (tree.Data != null) tree.Data.AdvShow = true;
            var children = tree.Children!;
            for (var i = 0; i < children.Count; i++)
            {
                var child = children[i];
                var data = child.Data!;
                if (data.IsGroup) ProcessNode(child, validFilters, cellParams);
                else data.AdvShow = EvaluateAllFilters(child, validFilters, cellParams);
            }

            return tree;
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

        // The current culture's text of an integer, as ToString() writes it, into a buffer instead of a new string.
        public static bool TryFormatInteger(object value, Span<char> buffer, out int written)
        {
            switch (value)
            {
                case int v:
                    return v.TryFormat(buffer, out written);
                case long v:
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

        private void GroupLeafNodes(TreeRowNode<TItem> tree, GridColumn<TItem> gridColumn, ref long lastId, CellParams<TItem> cellParams)
        {
            var groups = new Dictionary<string, List<TreeRowNode<TItem>>>();
            var order = new List<string>();
            var nullGroup = new List<TreeRowNode<TItem>>();
            foreach (var child in tree.Children!)
            {
                cellParams.RowData = child.Data!.RowData;
                var cellValue = CellData(gridColumn, cellParams);
                if (cellValue == null)
                {
                    nullGroup.Add(child);
                    continue;
                }

                var groupKey = cellValue.ToString()!;
                if (!groups.TryGetValue(groupKey, out var group))
                {
                    group = new List<TreeRowNode<TItem>>();
                    groups[groupKey] = group;
                    order.Add(groupKey);
                }

                group.Add(child);
            }

            var newChildren = new List<TreeRowNode<TItem>>(groups.Count + (nullGroup.Count > 0 ? 1 : 0));
            foreach (var groupValue in order) newChildren.Add(CreateGroupNode(groupValue, groups[groupValue], gridColumn, ref lastId));
            if (nullGroup.Count > 0) newChildren.Add(CreateGroupNode(null, nullGroup, gridColumn, ref lastId));
            tree.Children = newChildren;
        }

        private static TreeRowNode<TItem> CreateGroupNode(string? groupValue, List<TreeRowNode<TItem>> children, GridColumn<TItem> gridColumn, ref long lastId) => new()
        {
            Data = new RowNode<TItem> { IsGroup = true, Show = true, AdvShow = true, RowNodeId = ++lastId },
            Children = children,
            ColumnName = gridColumn.DataField,
            Value = groupValue,
        };

        private static object? CellData(GridColumn<TItem> gridColumn, CellParams<TItem> cellParams) => gridColumn.CellDataFn!(cellParams);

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
            var flattenedNodes = new List<TreeRowNode<TItem>>();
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

            var groups = new Dictionary<string, List<TreeRowNode<TItem>>>();
            var order = new List<string>();
            var nullGroup = new List<TreeRowNode<TItem>>();
            cellParams.GridColumn = subtreeGridColumn;
            foreach (var treeChild in tree.Children)
            foreach (var subtreeChild in treeChild.Children!)
            foreach (var leafNode in subtreeChild.Children!)
            {
                cellParams.RowData = leafNode.Data!.RowData;
                var cellValue = CellData(subtreeGridColumn, cellParams);
                if (cellValue == null)
                {
                    nullGroup.Add(leafNode);
                    continue;
                }

                var groupKey = cellValue.ToString()!;
                if (!groups.TryGetValue(groupKey, out var group))
                {
                    group = new List<TreeRowNode<TItem>>();
                    groups[groupKey] = group;
                    order.Add(groupKey);
                }

                group.Add(leafNode);
            }

            var newChildren = new List<TreeRowNode<TItem>>(groups.Count + (nullGroup.Count > 0 ? 1 : 0));
            foreach (var groupValue in order) newChildren.Add(CreateGroupNode(groupValue, groups[groupValue], subtreeGridColumn, ref lastId));
            if (nullGroup.Count > 0) newChildren.Add(CreateGroupNode(null, nullGroup, subtreeGridColumn, ref lastId));
            tree.Children = newChildren;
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
