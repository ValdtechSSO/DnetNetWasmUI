using System;
using System.Collections.Generic;
using System.Linq;
using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;

namespace Dnet.NetWasm.Components.Grid;

public sealed partial class BlgGrid<TItem>
{
    // One accumulator per group, including nested groups. Only opted-in grouped grids
    // need the source-index-to-parent table for incremental replacements.
    private sealed class GroupBalance(GroupBalance? parent, int count)
    {
        internal readonly GroupBalance? Parent = parent;
        internal readonly decimal[] Sums = new decimal[count];
    }

    private readonly Dictionary<RowNode<TItem>, GroupBalance> groupBalances = new();
    private GroupBalance?[] groupParents = [];
    private GridColumn<TItem>[] sumColumns = [];

    internal bool HasGroupSums => groupBalances.Count != 0;

    internal decimal? GroupSumFor(RowNode<TItem> row, GridColumn<TItem> column)
    {
        var index = Array.IndexOf(sumColumns, column);
        return index >= 0 && groupBalances.TryGetValue(row, out var group) ? group.Sums[index] : null;
    }

    private void RebuildGroupSums()
    {
        ResetAggregates();
        groupBalances.Clear();
        groupParents = [];
        sumColumns = [];
        if (Options.EnableServerSideGrouping || !gridColumns.Exists(static c => c.GroupSum != null)
            || treeRn.Children is not { Count: > 0 } children || !children.Exists(static n => n.Data!.IsGroup)) return;
        sumColumns = gridColumns.Where(static c => c.GroupSum != null).ToArray();
        if (sourceTreeNodes != null) groupParents = new GroupBalance?[sourceTreeNodes.Count];
        foreach (var child in children)
            if (child.Data!.IsGroup) SumGroup(child, null);
    }

    private void SumGroup(TreeRowNode<TItem> node, GroupBalance? parent)
    {
        var group = new GroupBalance(parent, sumColumns.Length);
        groupBalances.Add(node.Data!, group);
        foreach (var child in node.Children!)
        {
            var row = child.Data!;
            if (row.IsGroup) SumGroup(child, group);
            else if (row.RowData is { } item)
            {
                if ((uint)row.SourceIndex < (uint)groupParents.Length) groupParents[row.SourceIndex] = group;
                for (var c = 0; c < sumColumns.Length; c++) group.Sums[c] += sumColumns[c].GroupSum!(item) ?? 0;
            }
        }
        if (parent != null)
            for (var c = 0; c < sumColumns.Length; c++) parent.Sums[c] += group.Sums[c];
    }

    private void ApplyGroupSumDelta(int index, TItem oldItem, TItem newItem)
    {
        var parent = groupParents[index];
        for (var c = 0; c < sumColumns.Length; c++)
        {
            var read = sumColumns[c].GroupSum!;
            var delta = (read(newItem) ?? 0) - (read(oldItem) ?? 0);
            for (var group = parent; group != null; group = group.Parent) group.Sums[c] += delta;
        }
    }
}
