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
    public class Filtering<TItem> : IFiltering<TItem>
    {
        private static readonly CultureInfo InvariantCulture = CultureInfo.InvariantCulture;

        /// <inheritdoc />
        public TreeRowNode<TItem> FilterBy(TreeRowNode<TItem> tree, List<FilterModel> filters, List<GridColumn<TItem>> gridColumns, CellParams<TItem> cellParams)
        {
            // Reset the visibility before applying the filters.
            ResetVisibilityState(tree);
            if (filters == null || filters.Count == 0) return tree;
            var compiledFilters = PrecompileFilters(filters, gridColumns);
            if (compiledFilters.Count > 0)
            {
                foreach (var child in tree.Children!) Show(child, compiledFilters, cellParams);
            }

            return tree;
        }

        private static void ResetVisibilityState(TreeRowNode<TItem> tree)
        {
            if (tree.Data != null) tree.Data.Show = true;
            if (tree.Children == null) return;
            foreach (var child in tree.Children) ResetVisibilityState(child);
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
            cellParams.RowData = tree.Data!.RowData;
            cellParams.RowNode = tree.Data;
            foreach (var filter in compiledFilters)
            {
                cellParams.GridColumn = filter.GridColumn;
                var cellValue = filter.GridColumn.CellDataFn!(cellParams);
                if (cellValue == null) return false;
                if (!EvaluateFilter(cellValue, filter)) return false;
            }

            return true;
        }

        private static bool EvaluateFilter(object cellValue, CompiledFilter filter)
        {
            var cellDataString = cellValue.ToString();
            if (string.IsNullOrEmpty(cellDataString)) return false;
            return filter.FilterType switch
            {
                FilterType.Contains => cellDataString!.IndexOf(filter.ProcessedFilter, StringComparison.OrdinalIgnoreCase) >= 0,
                FilterType.DateEquals => EvaluateDateFilter(cellDataString!, filter),
                _ => true,
            };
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
            return gridColumn.CellDataType switch
            {
                CellDataType.Number when gridColumn.IsDecimalCellDataType => SortByType(nodes, gridColumn, isGroup, cellParams, sortOrder, ParseDecimal, decimal.MinValue),
                CellDataType.Number => SortByType(nodes, gridColumn, isGroup, cellParams, sortOrder, ParseLong, long.MinValue),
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
        private static decimal ParseDecimal(object data) => data switch
        {
            decimal value => value,
            int value => value,
            long value => value,
            short value => value,
            byte value => value,
            _ => ParseDecimalText(data),
        };

        private static long ParseLong(object data) => data switch
        {
            int value => value,
            long value => value,
            short value => value,
            byte value => value,
            sbyte value => value,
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
            ResetAdvancedVisibilityState(tree);
            if (advancedFilterList == null || advancedFilterList.Count == 0) return tree;
            var columnDictionary = gridColumns.ToDictionary(col => col.DataField, col => col);
            var validFilters = advancedFilterList.Where(f => IsValidFilter(f, columnDictionary)).ToList();
            if (validFilters.Count > 0)
            {
                foreach (var child in tree.Children!) ProcessNode(child, validFilters, columnDictionary, cellParams);
            }

            return tree;
        }

        private static void ResetAdvancedVisibilityState(TreeRowNode<TItem> tree)
        {
            if (tree.Data != null) tree.Data.AdvShow = true;
            if (tree.Children == null) return;
            foreach (var child in tree.Children) ResetAdvancedVisibilityState(child);
        }

        private static bool IsValidFilter(AdvancedFilterModel filter, Dictionary<string, GridColumn<TItem>> columnDictionary)
        {
            if (!columnDictionary.ContainsKey(filter.Column!)) return false;
            var hasFirstPart = !string.IsNullOrWhiteSpace(filter.Value) && filter.Operator != FilterOperator.None;
            var hasSecondPart = !string.IsNullOrWhiteSpace(filter.AdditionalValue) && filter.AdditionalOperator != FilterOperator.None;
            return hasFirstPart || hasSecondPart;
        }

        private static bool ProcessNode(TreeRowNode<TItem> tree, List<AdvancedFilterModel> validFilters, Dictionary<string, GridColumn<TItem>> columnDictionary, CellParams<TItem> cellParams)
        {
            if (!tree.Data!.IsGroup)
            {
                tree.Data.AdvShow = EvaluateAllFilters(tree, validFilters, columnDictionary, cellParams);
                return tree.Data.AdvShow;
            }

            var hasVisibleChild = false;
            foreach (var child in tree.Children!)
            {
                if (ProcessNode(child, validFilters, columnDictionary, cellParams)) hasVisibleChild = true;
            }

            tree.Data.AdvShow = hasVisibleChild;
            return tree.Data.AdvShow;
        }

        private static bool EvaluateAllFilters(TreeRowNode<TItem> tree, List<AdvancedFilterModel> validFilters, Dictionary<string, GridColumn<TItem>> columnDictionary, CellParams<TItem> cellParams)
        {
            foreach (var filter in validFilters)
            {
                if (!EvaluateSingleFilter(tree, filter, columnDictionary, cellParams)) return false;
            }

            return true;
        }

        private static bool EvaluateSingleFilter(TreeRowNode<TItem> tree, AdvancedFilterModel filter, Dictionary<string, GridColumn<TItem>> columnDictionary, CellParams<TItem> cellParams)
        {
            var gridColumn = columnDictionary[filter.Column!];
            cellParams.RowData = tree.Data!.RowData;
            cellParams.GridColumn = gridColumn;
            cellParams.RowNode = tree.Data;
            var firstPartResult = true;
            if (!string.IsNullOrWhiteSpace(filter.Value) && filter.Operator != FilterOperator.None)
                firstPartResult = EvaluateFilterPart(gridColumn, cellParams, filter.Value!, filter.Operator, filter.Type);
            var secondPartResult = true;
            if (!string.IsNullOrWhiteSpace(filter.AdditionalValue) && filter.AdditionalOperator != FilterOperator.None)
                secondPartResult = EvaluateFilterPart(gridColumn, cellParams, filter.AdditionalValue!, filter.AdditionalOperator, filter.Type);
            return filter.Condition switch
            {
                FilterCondition.None => firstPartResult,
                FilterCondition.And => firstPartResult && secondPartResult,
                FilterCondition.Or => firstPartResult || secondPartResult,
                _ => true,
            };
        }

        private static bool EvaluateFilterPart(GridColumn<TItem> gridColumn, CellParams<TItem> cellParams, string filterValue, FilterOperator filterOperator, CellDataType cellDataType)
        {
            var cellValue = gridColumn.CellDataFn!(cellParams);
            if (cellValue == null) return false;
            var cellDataString = cellValue.ToString();
            if (string.IsNullOrEmpty(cellDataString)) return false;
            return cellDataType switch
            {
                CellDataType.Text => ApplyTextFilter(cellDataString!, filterValue, filterOperator),
                CellDataType.Number => ApplyNumberFilter(cellDataString!, filterValue, filterOperator),
                CellDataType.Boolean => cellDataString!.IndexOf(filterValue, StringComparison.OrdinalIgnoreCase) >= 0,
                CellDataType.Date => ApplyDateFilter(cellDataString!, filterValue, filterOperator),
                _ => true,
            };
        }

        private static bool ApplyTextFilter(string cellData, string filterValue, FilterOperator filterOperator)
        {
            var cellDataLower = cellData.ToLowerInvariant();
            var filterValueLower = filterValue.ToLowerInvariant();
            return filterOperator switch
            {
                FilterOperator.Contains => cellDataLower.IndexOf(filterValueLower, StringComparison.OrdinalIgnoreCase) >= 0,
                FilterOperator.Equals => string.Equals(cellDataLower, filterValueLower, StringComparison.OrdinalIgnoreCase),
                FilterOperator.NotContains => cellDataLower.IndexOf(filterValueLower, StringComparison.OrdinalIgnoreCase) < 0,
                FilterOperator.NotEquals => !string.Equals(cellDataLower, filterValueLower, StringComparison.OrdinalIgnoreCase),
                FilterOperator.StartsWith => cellDataLower.StartsWith(filterValueLower, StringComparison.OrdinalIgnoreCase),
                FilterOperator.EndsWith => cellDataLower.EndsWith(filterValueLower, StringComparison.OrdinalIgnoreCase),
                _ => true,
            };
        }

        private static bool ApplyNumberFilter(string cellData, string filterValue, FilterOperator filterOperator)
        {
            if (!int.TryParse(cellData, NumberStyles.Integer, InvariantCulture, out var cellNumber) ||
                !int.TryParse(filterValue, NumberStyles.Integer, InvariantCulture, out var filterNumber))
                return false;
            return filterOperator switch
            {
                FilterOperator.Equals => cellNumber == filterNumber,
                FilterOperator.NotEquals => cellNumber != filterNumber,
                FilterOperator.GreaterThan => cellNumber > filterNumber,
                FilterOperator.LessThan => cellNumber < filterNumber,
                FilterOperator.GreaterThanOrEqual => cellNumber >= filterNumber,
                FilterOperator.LessThanOrEqual => cellNumber <= filterNumber,
                _ => true,
            };
        }

        private static bool ApplyDateFilter(string cellData, string filterValue, FilterOperator filterOperator)
        {
            if (!DateTime.TryParse(cellData, InvariantCulture, DateTimeStyles.None, out var cellDate) ||
                !DateTime.TryParse(filterValue, InvariantCulture, DateTimeStyles.None, out var filterDate))
                return false;
            return filterOperator switch
            {
                FilterOperator.Equals => cellDate.Date == filterDate.Date,
                FilterOperator.NotEquals => cellDate.Date != filterDate.Date,
                FilterOperator.GreaterThan => cellDate > filterDate,
                FilterOperator.LessThan => cellDate < filterDate,
                FilterOperator.GreaterThanOrEqual => cellDate >= filterDate,
                FilterOperator.LessThanOrEqual => cellDate <= filterDate,
                _ => true,
            };
        }
    }

    /// <summary>The grid's grouping: group rows by a column's value, nested in order. Port of Dnet.Blazor's <c>Grouping&lt;TItem&gt;</c>.</summary>
    public class Grouping<TItem> : IGrouping<TItem>
    {
        // Avoids calling CellDataFn more than once for the same row and column within one operation.
        private readonly Dictionary<string, object?> cellDataCache = new();

        /// <inheritdoc />
        public TreeRowNode<TItem> AddGroupByColumn(TreeRowNode<TItem> tree, GridColumn<TItem> gridColumn, List<GridColumn<TItem>> gridColumns, ref long lastId, CellParams<TItem> cellParams)
        {
            cellDataCache.Clear();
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
                var cellValue = GetCachedCellData(gridColumn, cellParams);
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

        private object? GetCachedCellData(GridColumn<TItem> gridColumn, CellParams<TItem> cellParams)
        {
            // Dnet.Blazor's key: the column and the row data's hash code.
            var cacheKey = gridColumn.DataField + "_" + (cellParams.RowData?.GetHashCode() ?? 0).ToString(CultureInfo.InvariantCulture);
            if (!cellDataCache.TryGetValue(cacheKey, out var cachedValue))
            {
                cachedValue = gridColumn.CellDataFn!(cellParams);
                cellDataCache[cacheKey] = cachedValue;
            }

            return cachedValue;
        }

        /// <inheritdoc />
        public TreeRowNode<TItem> RemoveGroupByColumn(TreeRowNode<TItem> tree, GridColumn<TItem> gridColumn, List<GridColumn<TItem>> gridColumns, ref long lastId, CellParams<TItem> cellParams)
        {
            cellDataCache.Clear();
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
                var cellValue = GetCachedCellData(subtreeGridColumn, cellParams);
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
