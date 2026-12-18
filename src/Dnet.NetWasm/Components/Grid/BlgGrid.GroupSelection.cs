using System;
using System.Collections.Generic;
using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;
using Dnet.NetWasm.Components.Grid.Infrastructure.Enums;

namespace Dnet.NetWasm.Components.Grid;

// A group's checkbox is indeterminate while some of its rows are selected and some are not (ADR-0022). Dnet.Blazor shows it
// checked or not, from the group row's own state, which stays what it was: the checkbox's `checked` and the cascade of a click
// do not change.
public sealed partial class BlgGrid<TItem>
{
    // Per group, until the selection or the rows change: scrolling asks again for the groups it mounts.
    private readonly Dictionary<RowNode<TItem>, bool> partlySelectedGroups = new(ReferenceEqualityComparer.Instance);

    internal bool IsGroupPartlySelected(RowNode<TItem> group)
    {
        if (Options.RowSelectionType != RowSelectionType.Multiple) return false;
        if (partlySelectedGroups.TryGetValue(group, out var known)) return known;
        var selected = false;
        var unselected = false;
        var partly = GroupTreeNode(group) is { } node && HasBoth(node, ref selected, ref unselected);
        partlySelectedGroups[group] = partly;
        return partly;
    }

    // The rows the user can select under a node: the walk ends at the first pair of a selected and an unselected one.
    private bool HasBoth(TreeRowNode<TItem> node, ref bool selected, ref bool unselected)
    {
        var children = node.Children;
        if (children is null) return false;
        var disable = Options.DisableRow;
        for (var i = 0; i < children.Count; i++)
        {
            var row = children[i].Data!;
            if (row.IsGroup)
            {
                if (HasBoth(children[i], ref selected, ref unselected)) return true;
                continue;
            }

            if (!row.Selectable || (row.RowData is not null && disable?.Invoke(row.RowData) == true)) continue;
            if (row.IsSelected()) selected = true;
            else unselected = true;
            if (selected && unselected) return true;
        }

        return false;
    }
}
