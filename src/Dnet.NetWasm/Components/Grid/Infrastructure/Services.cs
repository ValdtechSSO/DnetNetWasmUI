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
            var sortOrder = gridColumn.SortStatus == SortOrder.Descending ? -1 : 1;
            cellParams.GridColumn = gridColumn;
            var hyphenMinus = NumberText.HyphenMinus();
            var decimalSeparator = NumberText.ReadableDecimalSeparator();
            return gridColumn.CellDataType switch
            {
                CellDataType.Number when gridColumn.IsDecimalCellDataType => SortByType(nodes, gridColumn, isGroup, cellParams, sortOrder,
                    data => ParseDecimal(data, hyphenMinus, decimalSeparator), decimal.MinValue),
                CellDataType.Number => SortByType(nodes, gridColumn, isGroup, cellParams, sortOrder, data => ParseLong(data, hyphenMinus), long.MinValue),
                CellDataType.Text => SortByType(nodes, gridColumn, isGroup, cellParams, sortOrder, data => data?.ToString() ?? string.Empty, string.Empty),
                CellDataType.Date => SortByType(nodes, gridColumn, isGroup, cellParams, sortOrder, ParseDateTime, DateTime.MinValue),
                CellDataType.Boolean => SortByType(nodes, gridColumn, isGroup, cellParams, sortOrder, ParseBoolean, false),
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
            var hyphenMinus = NumberText.HyphenMinus();
            var validFilters = advancedFilterList.Where(f => IsValidFilter(f, columnDictionary))
                .Select(f => new CompiledFilter(f, columnDictionary[f.Column!], hyphenMinus)).ToArray();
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
            // An integer is the number its invariant text parses to: compared without the text.
            if (filter.Type == CellDataType.Number && NumberText.TryInt32(cellValue, filter.HyphenMinus, out var number))
                return part.HasNumber && CompareNumbers(number, part.Number, part.Operator);
            cellText ??= cellValue.ToString() ?? string.Empty;
            if (cellText.Length == 0) return false;
            return filter.Type switch
            {
                CellDataType.Text => ApplyTextFilter(cellText, part),
                CellDataType.Number => part.HasNumber && int.TryParse(cellText, NumberStyles.Integer, InvariantCulture, out var cellNumber)
                    && CompareNumbers(cellNumber, part.Number, part.Operator),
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

        private static bool CompareNumbers(int cellNumber, int filterNumber, FilterOperator filterOperator) => filterOperator switch
        {
            FilterOperator.Equals => cellNumber == filterNumber,
            FilterOperator.NotEquals => cellNumber != filterNumber,
            FilterOperator.GreaterThan => cellNumber > filterNumber,
            FilterOperator.LessThan => cellNumber < filterNumber,
            FilterOperator.GreaterThanOrEqual => cellNumber >= filterNumber,
            FilterOperator.LessThanOrEqual => cellNumber <= filterNumber,
            _ => true,
        };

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
            public CompiledFilter(AdvancedFilterModel model, GridColumn<TItem> column, bool hyphenMinus)
            {
                Column = column;
                Type = model.Type;
                Condition = model.Condition;
                HyphenMinus = hyphenMinus;
                if (!string.IsNullOrWhiteSpace(model.Value) && model.Operator != FilterOperator.None) First = new FilterPart(model.Value!, model.Operator);
                if (!string.IsNullOrWhiteSpace(model.AdditionalValue) && model.AdditionalOperator != FilterOperator.None)
                    Second = new FilterPart(model.AdditionalValue!, model.AdditionalOperator);
            }

            public GridColumn<TItem> Column { get; }

            public CellDataType Type { get; }

            public FilterCondition Condition { get; }

            public bool HyphenMinus { get; }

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
                HasNumber = int.TryParse(value, NumberStyles.Integer, InvariantCulture, out var number);
                Number = number;
                HasDate = DateTime.TryParse(value, InvariantCulture, DateTimeStyles.None, out var date);
                Date = date;
            }

            public string Value { get; }

            public FilterOperator Operator { get; }

            public string LowerValue { get; }

            public bool IsAscii { get; }

            public string? AsciiUpper { get; }

            public bool HasNumber { get; }

            public int Number { get; }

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

        // The integer that int.TryParse(value.ToString(), Integer, Invariant) gives, without the text; false when it needs the text.
        public static bool TryInt32(object value, bool hyphenMinus, out int number)
        {
            switch (value)
            {
                case int v when v >= 0 || hyphenMinus:
                    number = v;
                    return true;
                case short v when v >= 0 || hyphenMinus:
                    number = v;
                    return true;
                case sbyte v when v >= 0 || hyphenMinus:
                    number = v;
                    return true;
                case byte v:
                    number = v;
                    return true;
                case ushort v:
                    number = v;
                    return true;
                case long v when v is >= 0 and <= int.MaxValue || (hyphenMinus && v is >= int.MinValue and < 0):
                    number = (int)v;
                    return true;
                case uint v when v <= int.MaxValue:
                    number = (int)v;
                    return true;
                default:
                    number = 0;
                    return false;
            }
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
