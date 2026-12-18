using System;
using System.Collections.Generic;
using System.Globalization;
using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;
using Dnet.NetWasm.Components.Grid.Infrastructure.Enums;
using Dnet.NetWasm.Components.Grid.Infrastructure.Models;
using Dnet.NetWasm.Infrastructure.Models.SearchModels;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Grid;

// Column aggregates: the totals row and the group rows' summary cells. Not in Dnet.Blazor (ADR-0020). A column's aggregate reads
// the rows' values with CellDataFn and counts the rows that pass the filters; GroupSum stays the incremental sum of every row of a
// group. Summaries are computed when a cell first shows them and kept until the data, the filters, the groups or the columns change.
public sealed partial class BlgGrid<TItem>
{
    private const string BorderColor = "var(--dnet-grid-border-color, var(--blg-border-color, var(--dnet-sys-border)))";

    private static readonly List<BlgTotalsCell> NoTotalsCells = new();

    private readonly Signal<int> aggregateVersion = new(0);
    private readonly Signal<string> totalsOffset = new("0px");
    private readonly Dictionary<RowNode<TItem>, Dictionary<GridColumn<TItem>, SummaryCellParams<TItem>>> groupSummaries = new();
    private Dictionary<RowNode<TItem>, TreeRowNode<TItem>>? groupTreeNodes;
    private bool groupAggregatesOn;
    private Dictionary<GridColumn<TItem>, SummaryCellParams<TItem>>? totals;
    private object? totalsRows;
    private IReadOnlyDictionary<string, object?>? totalsSource;
    private readonly List<BlgTotalsCell>?[] totalsCells = new List<BlgTotalsCell>?[3];
    private GridLayoutSnapshot<TItem>? totalsLayout;
    private bool totalsHadGrouping;

    /// <summary>
    /// Totals computed by the app, by column <see cref="GridColumn{TItem}.DataField"/>: the totals row shows them in place of
    /// the column's own aggregate. For server-side pagination and filtering, where the grid only has one page.
    /// Not in Dnet.Blazor (ADR-0020).
    /// </summary>
    public Prop<IReadOnlyDictionary<string, object?>?> Totals { get; set; } = new((IReadOnlyDictionary<string, object?>?)null);

    /// <summary>One cell of the totals row: a column's summary, or the empty cell under the checkbox or grouping column.</summary>
    internal sealed class BlgTotalsCell
    {
        public object Key { get; init; } = "";

        public string Class { get; init; } = "blg-header-cell blg-totals-cell";

        public string Style { get; init; } = "";

        public string? Title { get; init; }

        public string Label { get; init; } = "";

        public string Text { get; init; } = "";

        public bool HasText { get; init; }

        public Func<Content>? Template { get; init; }

        public Content Content() => Template is null ? Spread() : Template();
    }

    internal int AggregateVersion => aggregateVersion.Value;

    internal int AggregateRevision => aggregateVersion.Peek();

    internal bool HasGroupAggregates => groupAggregatesOn;

    private static bool HasAggregate(GridColumn<TItem> column) => column.Aggregate != GridAggregate.None || column.AggregateFn != null;

    // The data, the filters, the groups or the columns changed: every summary is computed again when next shown.
    private void ResetAggregates()
    {
        groupSummaries.Clear();
        groupTreeNodes = null;
        partlySelectedGroups.Clear();
        totals = null;
        totalsRows = null;
        Array.Clear(totalsCells, 0, totalsCells.Length);
        groupAggregatesOn = Options.ShowGroupAggregates && !Options.EnableServerSideGrouping
            && gridColumns.Exists(static c => !c.Hide && HasAggregate(c));
        aggregateVersion.Value = aggregateVersion.Peek() + 1;
    }

    // A group row's summary for a column, or null when the column has no aggregate.
    internal SummaryCellParams<TItem>? GroupSummary(RowNode<TItem> group, GridColumn<TItem> column)
    {
        if (!groupAggregatesOn || !HasAggregate(column)) return null;
        if (!groupSummaries.TryGetValue(group, out var byColumn))
        {
            byColumn = SummarizeGroup(group);
            groupSummaries[group] = byColumn;
        }

        return byColumn.TryGetValue(column, out var summary) ? summary : null;
    }

    private Dictionary<GridColumn<TItem>, SummaryCellParams<TItem>> SummarizeGroup(RowNode<TItem> group)
    {
        var rows = new List<RowNode<TItem>>();
        if (GroupTreeNode(group) is { } node) CollectLeaves(node, rows);
        return Summarize(rows, isGroup: true, external: null);
    }

    // A group row's node in the tree, from an index built when a group first needs it.
    private TreeRowNode<TItem>? GroupTreeNode(RowNode<TItem> group)
    {
        if (groupTreeNodes is null)
        {
            groupTreeNodes = new Dictionary<RowNode<TItem>, TreeRowNode<TItem>>();
            if (treeRn is not null) IndexGroups(treeRn, groupTreeNodes);
        }

        return groupTreeNodes.TryGetValue(group, out var node) ? node : null;
    }

    // A level of the tree holds either groups or rows: a level that starts with a row is not walked.
    private static void IndexGroups(TreeRowNode<TItem> node, Dictionary<RowNode<TItem>, TreeRowNode<TItem>> index)
    {
        var children = node.Children;
        if (children is null || children.Count == 0 || !children[0].Data!.IsGroup) return;
        for (var i = 0; i < children.Count; i++)
        {
            var child = children[i];
            if (!child.Data!.IsGroup) continue;
            index[child.Data] = child;
            IndexGroups(child, index);
        }
    }

    // The data rows under a node that pass the simple and the advanced filters, whether their groups are expanded or not.
    private static void CollectLeaves(TreeRowNode<TItem> node, List<RowNode<TItem>> rows)
    {
        var children = node.Children;
        if (children is null) return;
        for (var i = 0; i < children.Count; i++)
        {
            var child = children[i];
            var data = child.Data!;
            if (data.IsGroup) CollectLeaves(child, rows);
            else if (data.Show && data.AdvShow && data.RowData is not null) rows.Add(data);
        }
    }

    private Dictionary<GridColumn<TItem>, SummaryCellParams<TItem>> Summarize(List<RowNode<TItem>> rows, bool isGroup,
        IReadOnlyDictionary<string, object?>? external)
    {
        var result = new Dictionary<GridColumn<TItem>, SummaryCellParams<TItem>>();
        IReadOnlyList<TItem>? items = null;
        foreach (var column in gridColumns)
        {
            if (column.Hide) continue;
            object? given = null;
            var isGiven = external is not null && column.DataField is not null && external.TryGetValue(column.DataField, out given);
            if (!isGiven && !HasAggregate(column)) continue;
            // Only an app function sees the rows: the list of their data is made when a column has one.
            var needsItems = column.AggregateFormatFn is not null || column.SummaryCellTemplateFn is not null || (!isGiven && column.AggregateFn is not null);
            if (needsItems && items is null)
            {
                var list = new List<TItem>(rows.Count);
                for (var i = 0; i < rows.Count; i++) list.Add(rows[i].RowData!);
                items = list;
            }

            var itemsOrNone = needsItems ? items! : Array.Empty<TItem>();
            var value = isGiven ? given : column.AggregateFn is not null ? column.AggregateFn(itemsOrNone) : BuiltInAggregate(column, rows);
            result[column] = new SummaryCellParams<TItem>
            {
                GridColumn = column,
                Value = value,
                Text = column.AggregateFormatFn is not null ? column.AggregateFormatFn(value, itemsOrNone) ?? "" : FormatAggregate(column, value),
                Label = column.AggregateLabel ?? "",
                Rows = itemsOrNone,
                IsGroup = isGroup,
            };
        }

        return result;
    }

    private object? BuiltInAggregate(GridColumn<TItem> column, List<RowNode<TItem>> rows)
    {
        if (column.HasTypedData) return TypedAggregate(column, rows);
        var read = column.CellDataFn;
        if (read is null) return null;
        var aggregate = column.Aggregate;
        var cellParams = new CellParams<TItem> { GridColumn = column, GridApi = gridApi };
        if (aggregate == GridAggregate.Count)
        {
            var filled = 0;
            for (var i = 0; i < rows.Count; i++)
            {
                cellParams.RowNode = rows[i];
                cellParams.RowData = rows[i].RowData;
                var value = read(cellParams);
                if (value is not null && !(value is string text && text.Length == 0)) filled++;
            }

            return filled;
        }

        if (column.CellDataType == CellDataType.Date && aggregate is GridAggregate.Min or GridAggregate.Max)
        {
            DateTime? best = null;
            for (var i = 0; i < rows.Count; i++)
            {
                cellParams.RowNode = rows[i];
                cellParams.RowData = rows[i].RowData;
                if (!TryDate(read(cellParams), out var date)) continue;
                if (best is null || (aggregate == GridAggregate.Min ? date < best : date > best)) best = date;
            }

            return best;
        }

        decimal sum = 0, min = 0, max = 0;
        var count = 0;
        for (var i = 0; i < rows.Count; i++)
        {
            cellParams.RowNode = rows[i];
            cellParams.RowData = rows[i].RowData;
            if (!TryNumber(read(cellParams), out var number)) continue;
            if (count == 0 || number < min) min = number;
            if (count == 0 || number > max) max = number;
            sum += number;
            count++;
        }

        if (count == 0) return null;
        return aggregate switch
        {
            GridAggregate.Sum => sum,
            GridAggregate.Average => sum / count,
            GridAggregate.Min => min,
            GridAggregate.Max => max,
            GridAggregate.None or GridAggregate.Count => null,
            _ => throw new ArgumentOutOfRangeException(nameof(column), aggregate, "Unknown aggregate."),
        };
    }

    // The aggregate of a column with a typed function (ADR-0031): its values, read without an object per row.
    private static object? TypedAggregate(GridColumn<TItem> column, List<RowNode<TItem>> rows)
    {
        var aggregate = column.Aggregate;
        if (aggregate == GridAggregate.Count)
        {
            var filled = 0;
            for (var i = 0; i < rows.Count; i++)
                if (column.TypedHasValue(rows[i].RowData)) filled++;
            return filled;
        }

        decimal sum = 0, min = 0, max = 0;
        var count = 0;
        if (column.IntegerDataFn is { } integers)
        {
            for (var i = 0; i < rows.Count; i++)
            {
                var row = rows[i].RowData;
                if (row is null || integers(row) is not { } value) continue;
                decimal number = value;
                if (count == 0 || number < min) min = number;
                if (count == 0 || number > max) max = number;
                sum += number;
                count++;
            }
        }
        else if (column.DecimalDataFn is { } decimals)
        {
            for (var i = 0; i < rows.Count; i++)
            {
                var row = rows[i].RowData;
                if (row is null || decimals(row) is not { } value || double.IsNaN(value) || Math.Abs(value) >= DecimalLimit) continue;
                var number = (decimal)value;
                if (count == 0 || number < min) min = number;
                if (count == 0 || number > max) max = number;
                sum += number;
                count++;
            }
        }
        else if (column.DateDataFn is { } dates && aggregate is GridAggregate.Min or GridAggregate.Max)
        {
            DateTime? best = null;
            for (var i = 0; i < rows.Count; i++)
            {
                var row = rows[i].RowData;
                if (row is null || dates(row) is not { } date) continue;
                if (best is null || (aggregate == GridAggregate.Min ? date < best : date > best)) best = date;
            }

            return best;
        }

        if (count == 0) return null;
        return aggregate switch
        {
            GridAggregate.Sum => sum,
            GridAggregate.Average => sum / count,
            GridAggregate.Min => min,
            GridAggregate.Max => max,
            GridAggregate.None => null,
            _ => throw new ArgumentOutOfRangeException(nameof(column), aggregate, "Unknown aggregate."),
        };
    }

    // 2^96: a double or a float below it converts to a decimal.
    private const double DecimalLimit = 79228162514264337593543950336.0;

    private static bool TryNumber(object? value, out decimal number)
    {
        switch (value)
        {
            case decimal v: number = v; return true;
            case int v: number = v; return true;
            case long v: number = v; return true;
            case double v when !double.IsNaN(v) && Math.Abs(v) < DecimalLimit: number = (decimal)v; return true;
            case float v when !float.IsNaN(v) && Math.Abs(v) < DecimalLimit: number = (decimal)v; return true;
            case short v: number = v; return true;
            case byte v: number = v; return true;
            case sbyte v: number = v; return true;
            case ushort v: number = v; return true;
            case uint v: number = v; return true;
            case ulong v: number = v; return true;
            default: number = 0; return false;
        }
    }

    private static bool TryDate(object? value, out DateTime date)
    {
        switch (value)
        {
            case DateTime v: date = v; return true;
            case DateOnly v: date = v.ToDateTime(TimeOnly.MinValue); return true;
            case DateTimeOffset v: date = v.DateTime; return true;
            case null: date = default; return false;
            default:
                return DateTime.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
        }
    }

    // Numbers show up to two decimals, a count none; dates use the column's format.
    private string FormatAggregate(GridColumn<TItem> column, object? value)
    {
        if (value is null) return "";
        if (value is DateTime date) return localizer.Culture.FormatDate(date, column.DateFormat);
        if (value is DateOnly day) return localizer.Culture.FormatDate(day.ToDateTime(TimeOnly.MinValue), column.DateFormat);
        if (value is int or long) return Convert.ToString(value, CultureInfo.CurrentCulture) ?? "";
        if (TryNumber(value, out var number)) return number.ToString("0.##", CultureInfo.CurrentCulture);
        return Convert.ToString(value, CultureInfo.CurrentCulture) ?? "";
    }

    // The totals row.

    private bool ShowsTotalsRow()
    {
        Track();
        var given = Totals.Value;
        var options = Options;
        if (options.IsDebugMode) return false;
        if (options.ShowTotalsRow is { } show) return show;
        return given is not null || gridColumns.Exists(static c => !c.Hide && HasAggregate(c));
    }

    private int TotalsRowHeight() => Options.TotalsRowHeight ?? Options.RowHeight;

    private string TotalsRowStyle() =>
        "height: " + Px(TotalsRowHeight() + 1) + "; border-top: 1px solid " + BorderColor + "; border-bottom: 0; font-weight: 600;";

    private string? TotalsRowRole() => string.IsNullOrEmpty(GridOptions.Value.TotalsLabel) ? null : "group";

    private string? TotalsRowLabel() => string.IsNullOrEmpty(GridOptions.Value.TotalsLabel) ? null : GridOptions.Value.TotalsLabel;

    // A zone's grid in the totals row: the columns of the zone's header, in one row.
    private string TotalsZoneStyle(Pinned pinned)
    {
        var layout = Layout();
        var rows = "display: grid; grid-template-rows:" + Px(TotalsRowHeight()) + "; grid-template-columns:";
        switch (pinned)
        {
            case Pinned.Left:
                return rows + layout.PinnedLeftTemplateColumns;
            case Pinned.Right:
                return rows + " " + layout.PinnedRightTemplateColumns;
            case Pinned.None:
                var offset = totalsOffset.Value;
                var style = rows + " " + centerLayout.Value.Template;
                return offset == "0px" ? style : style + "; transform: translateX(" + offset + ")";
            default:
                throw new ArgumentOutOfRangeException(nameof(pinned), pinned, "Unknown zone.");
        }
    }

    private List<BlgTotalsCell> TotalsCells(Pinned pinned)
    {
        Track();
        _ = aggregateVersion.Value;
        var given = Totals.Value;
        if (treeRn is null) return NoTotalsCells;
        var options = Options;
        var layout = layoutSnapshot ??= GridLayoutSnapshot<TItem>.Create(gridColumns, options);
        var hasGrouping = activeGroups > 0;
        // The page scope follows the page's rows; the rest follows the summaries' revision, the layout and the app's totals.
        var rows = options.TotalsScope == GridTotalsScope.Page ? renderedRowNodes : (object)treeRn;
        if (totals is null || !ReferenceEquals(totalsRows, rows) || !ReferenceEquals(totalsSource, given))
        {
            totals = Summarize(TotalsRowNodes(options.TotalsScope), isGroup: false, given);
            totalsRows = rows;
            totalsSource = given;
            Array.Clear(totalsCells, 0, totalsCells.Length);
        }

        if (!ReferenceEquals(totalsLayout, layout) || totalsHadGrouping != hasGrouping)
        {
            totalsLayout = layout;
            totalsHadGrouping = hasGrouping;
            Array.Clear(totalsCells, 0, totalsCells.Length);
        }

        var zone = pinned switch
        {
            Pinned.Left => 0,
            Pinned.None => 1,
            Pinned.Right => 2,
            _ => throw new ArgumentOutOfRangeException(nameof(pinned), pinned, "Unknown zone."),
        };
        return totalsCells[zone] ??= BuildTotalsCells(pinned, layout, options, hasGrouping);
    }

    private List<RowNode<TItem>> TotalsRowNodes(GridTotalsScope scope)
    {
        var rows = new List<RowNode<TItem>>();
        switch (scope)
        {
            case GridTotalsScope.Filtered:
                CollectLeaves(treeRn, rows);
                break;
            case GridTotalsScope.Page:
                foreach (var row in renderedRowNodes)
                {
                    if (!row.IsGroup && !row.IsDetail && row.RowData is not null) rows.Add(row);
                }

                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(scope), scope, "Unknown totals scope.");
        }

        return rows;
    }

    private List<BlgTotalsCell> BuildTotalsCells(Pinned pinned, GridLayoutSnapshot<TItem> layout, GridOptions<TItem> options, bool hasGrouping)
    {
        var cells = new List<BlgTotalsCell>();
        var columns = pinned switch
        {
            Pinned.Left => layout.PinnedLeftColumns,
            Pinned.None => layout.CenterColumns,
            Pinned.Right => layout.PinnedRightColumns,
            _ => throw new ArgumentOutOfRangeException(nameof(pinned), pinned, "Unknown zone."),
        };
        // The tracks before the columns, as in the zone's header: the selection checkbox and the grouping column.
        var hasCheckbox = options.CheckboxSelectionColumn
            && (pinned == Pinned.Left ? options.CheckboxSelectionPinned : pinned == Pinned.None && !options.CheckboxSelectionPinned);
        if (hasCheckbox) cells.Add(new BlgTotalsCell { Key = "checkbox", Style = "border: none;" });
        if (pinned == Pinned.None && hasGrouping) cells.Add(new BlgTotalsCell { Key = "grouping" });
        var labelColumn = TotalsLabelColumn(layout, options);
        foreach (var column in columns)
        {
            var style = "justify-content: " + column.AlingContent + ";";
            if (totals!.TryGetValue(column, out var summary))
            {
                var template = column.SummaryCellTemplateFn;
                cells.Add(new BlgTotalsCell
                {
                    Key = column,
                    Style = style,
                    Title = summary.Label.Length == 0 ? summary.Text : summary.Label + " " + summary.Text,
                    Label = template is null ? summary.Label : "",
                    Text = summary.Text,
                    HasText = template is null,
                    Template = template is null ? null : () => template(summary),
                });
            }
            else if (ReferenceEquals(column, labelColumn))
            {
                cells.Add(new BlgTotalsCell { Key = column, Class = "blg-header-cell blg-totals-cell blg-totals-label", Style = style, Title = options.TotalsLabel, Text = options.TotalsLabel!, HasText = true });
            }
            else
            {
                cells.Add(new BlgTotalsCell { Key = column, Style = style });
            }
        }

        return cells;
    }

    // The totals row's text goes in the first column, left to right across the zones, that shows no summary.
    private GridColumn<TItem>? TotalsLabelColumn(GridLayoutSnapshot<TItem> layout, GridOptions<TItem> options)
    {
        if (string.IsNullOrEmpty(options.TotalsLabel)) return null;
        foreach (var zone in new[] { layout.PinnedLeftColumns, layout.CenterColumns, layout.PinnedRightColumns })
        {
            foreach (var column in zone)
            {
                if (!totals!.ContainsKey(column)) return column;
            }
        }

        return null;
    }
}
