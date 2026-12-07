using System;
using System.Collections.Generic;
using System.Linq;
using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;
using Dnet.NetWasm.Components.Grid.Infrastructure.Enums;
using Dnet.NetWasm.Components.Grid.Infrastructure.Services;
using NetWasm.UI;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Grid;

/// <summary>
/// The rows of one zone of a <see cref="BlgGrid{TItem}"/> and the selection they make: single, multiple, or a group with its
/// children. Port of Dnet.Blazor's <c>BlgBody&lt;TItem&gt;</c>.
/// </summary>
public sealed partial class BlgBody<TItem>
{
    private Dictionary<long, RowNode<TItem>> selectedRowNodes = new();
    private RowNode<TItem>? previousSelectedRowNode;
    private RowNode<TItem>? previousClickedRowNode;
    private List<RowNode<TItem>>? indexedRows;
    private Dictionary<RowNode<TItem>, int> rowIndexes = new();
    private BlgGrid<TItem>? grid;

    /// <summary>The rows to render.</summary>
    public Prop<List<RowNode<TItem>>> RowNodes { get; set; } = new(new List<RowNode<TItem>>());

    /// <summary>The zone's columns.</summary>
    public Prop<List<GridColumn<TItem>>?> GridColumns { get; set; } = new((List<GridColumn<TItem>>?)null);

    /// <summary>The grouping column.</summary>
    public GridColumn<TItem>? GroupGridColumn { get; set; }

    /// <summary>The grid's options.</summary>
    public GridOptions<TItem> GridOptions
    {
        get => OptionsSource.Value;
        set => OptionsSource = new(value);
    }

    internal Prop<GridOptions<TItem>> OptionsSource { get; set; } = new(new GridOptions<TItem>());

    /// <summary>The grid's API.</summary>
    public GridApi<TItem> GridApi { get; set; } = new();

    /// <summary>The grid is grouped.</summary>
    public Prop<bool> HasGrouping { get; set; } = false;

    /// <summary>The zone.</summary>
    public BlGridMessageEmitter ComponentName { get; set; }

    /// <summary>Raised with a group's id when its toggle is used.</summary>
    public Action<long>? OnChangeExpanded { get; set; }

    /// <summary>Raised with the clicked cell.</summary>
    public Action<CellClikedEventData>? OnCellClicked { get; set; }

    /// <summary>Raised with the clicked row's id.</summary>
    public Action<long>? OnRowClicked { get; set; }

    /// <summary>Raised with the double-clicked row's id.</summary>
    public Action<long>? OnRowDoubleClicked { get; set; }

    /// <summary>Raised with the selected rows' ids after a selection change.</summary>
    public Action<List<long>>? OnSelectionChanged { get; set; }

    /// <summary>Kept for compatibility (Dnet.Blazor 6.2.1 does not raise it).</summary>
    public Action<long>? OnMouseOver { get; set; }

    /// <summary>The zone.</summary>
    public Pinned Pinned { get; set; }

    /// <summary>The selection checkbox is in this zone.</summary>
    public Prop<bool> CheckboxSelectionPinned { get; set; } = false;

    /// <summary>Rows before the first rendered one (virtualization), added to each row's position.</summary>
    public Prop<int> RowIndexOffset { get; set; } = 0;

    /// <summary>Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).</summary>
    public int RowId { get; set; }

    /// <summary>Re-renders the rows (Dnet.Blazor's <c>ActiveRender</c>); the port's rows follow the grid without it.</summary>
    public void ActiveRender() => grid?.Changed();

    partial void OnInit() => grid = Use(BlgGrid<TItem>.Current);

    private List<RowNode<TItem>> Rows()
    {
        _ = grid?.Version;
        return RowNodes.Value;
    }

    private int RowIdOf(RowNode<TItem> rowNode)
    {
        var rows = RowNodes.Value;
        if (!ReferenceEquals(rows, indexedRows))
        {
            indexedRows = rows;
            rowIndexes = new Dictionary<RowNode<TItem>, int>(rows.Count);
            for (var i = 0; i < rows.Count; i++) rowIndexes[rows[i]] = i;
        }

        _ = grid?.Version;
        return RowIndexOffset.Value + (rowIndexes.TryGetValue(rowNode, out var index) ? index : 0) + 1;
    }

    private bool IsInitialFocusCell(RowNode<TItem> rowNode) => Pinned == Pinned.None && RowIdOf(rowNode) == RowIndexOffset.Value + 1;

    /// <summary>Forwards a group's toggle.</summary>
    public void ChangeExpanded(long id) => OnChangeExpanded?.Invoke(id);

    /// <summary>Forwards a cell click.</summary>
    public void CellClicked(CellClikedEventData cellClikedEventData) =>
        OnCellClicked?.Invoke(new CellClikedEventData { RowNodeId = cellClikedEventData.RowNodeId, CellId = cellClikedEventData.CellId });

    private RowNode<TItem>? Find(long rowNodeId) => RowNodes.Value.FirstOrDefault(p => p.RowNodeId == rowNodeId);

    private void RowClicked(long rowNodeId)
    {
        var rowNode = Find(rowNodeId);
        if (!GridOptions.SuppressRowClickSelection)
        {
            ManageSelections(rowNode);
            if (GridOptions.RowSelectionType == RowSelectionType.Single)
            {
                previousClickedRowNode?.ClickThisNode(false);
                previousSelectedRowNode?.SelectThisNode(false);
            }

            previousClickedRowNode = rowNode;
            previousSelectedRowNode = rowNode;
            OnSelectionChanged?.Invoke(selectedRowNodes.Keys.ToList());
        }
        else
        {
            if (previousClickedRowNode != null && previousClickedRowNode.RowNodeId != rowNode?.RowNodeId) previousClickedRowNode.ClickThisNode(false);
            previousClickedRowNode = rowNode;
        }

        OnRowClicked?.Invoke(rowNodeId);
    }

    private void RowDoubleClicked(long rowNodeId) => OnRowDoubleClicked?.Invoke(rowNodeId);

    private void CheckboxClicked(long rowNodeId)
    {
        var rowNode = Find(rowNodeId);
        ManageSelections(rowNode);
        if (GridOptions.RowSelectionType == RowSelectionType.Single) previousSelectedRowNode?.SelectThisNode(false);
        previousSelectedRowNode = rowNode;
        OnSelectionChanged?.Invoke(selectedRowNodes.Keys.ToList());
    }

    private void ManageSelections(RowNode<TItem>? rowNode)
    {
        if (rowNode == null) return;
        var isMultiSelect = GridOptions.RowSelectionType == RowSelectionType.Multiple;
        if (!isMultiSelect)
        {
            if (previousSelectedRowNode != null) selectedRowNodes.Remove(previousSelectedRowNode.RowNodeId);
            if (!selectedRowNodes.ContainsKey(rowNode.RowNodeId)) selectedRowNodes.Add(rowNode.RowNodeId, rowNode);
            return;
        }

        var tree = GridApi.GetTreeRowNodes();

        void HandleParentNode(long rowNodeId, bool isSelected)
        {
            var parentNode = FindParent(tree, rowNodeId);
            if (parentNode == null || !AreAllChildrenInDesiredState(parentNode, isSelected)) return;
            parentNode.Data!.SelectThisNode(isSelected);
            if (isSelected)
            {
                if (!selectedRowNodes.ContainsKey(parentNode.Data.RowNodeId)) selectedRowNodes.Add(parentNode.Data.RowNodeId, parentNode.Data);
            }
            else
            {
                selectedRowNodes.Remove(parentNode.Data.RowNodeId);
            }
        }

        if (rowNode.IsGroup)
        {
            var found = Find(tree, n => n.Data!.RowNodeId == rowNode.RowNodeId);
            foreach (var item in FlattenTree(found!, rowNode.IsSelected()))
            {
                if (rowNode.IsSelected())
                {
                    if (!selectedRowNodes.ContainsKey(item.RowNodeId)) selectedRowNodes.Add(item.RowNodeId, item);
                }
                else
                {
                    selectedRowNodes.Remove(item.RowNodeId);
                }
            }
        }
        else if (rowNode.IsSelected())
        {
            if (!selectedRowNodes.ContainsKey(rowNode.RowNodeId)) selectedRowNodes.Add(rowNode.RowNodeId, rowNode);
        }
        else
        {
            selectedRowNodes.Remove(rowNode.RowNodeId);
        }

        HandleParentNode(rowNode.RowNodeId, rowNode.IsSelected());
    }

    private static TreeRowNode<TItem>? Find(TreeRowNode<TItem> node, Func<TreeRowNode<TItem>, bool> predicate)
    {
        if (predicate(node)) return node;
        foreach (var child in node.Children!)
        {
            var found = Find(child, predicate);
            if (found != null) return found;
        }

        return null;
    }

    private static List<RowNode<TItem>> FlattenTree(TreeRowNode<TItem> tree, bool isSelected)
    {
        var rowNodeList = new List<RowNode<TItem>>();
        if (tree.Data != null)
        {
            tree.Data.SelectThisNode(isSelected);
            rowNodeList.Add(tree.Data);
        }

        foreach (var child in tree.Children!) rowNodeList.AddRange(FlattenTree(child, isSelected));
        return rowNodeList;
    }

    private void MouseOver(long rowNodeId) => OnMouseOver?.Invoke(rowNodeId);

    private static bool AreAllChildrenInDesiredState(TreeRowNode<TItem> parentNode, bool desiredState)
    {
        foreach (var child in parentNode.Children!)
        {
            if (child.Data != null && child.Data.IsSelected() != desiredState) return false;
            if (!AreAllChildrenInDesiredState(child, desiredState)) return false;
        }

        return true;
    }

    private static TreeRowNode<TItem>? FindParent(TreeRowNode<TItem> currentNode, long childRowNodeId)
    {
        foreach (var child in currentNode.Children!)
        {
            if (child.Data != null && child.Data.RowNodeId == childRowNodeId) return currentNode;
            var foundParent = FindParent(child, childRowNodeId);
            if (foundParent != null) return foundParent;
        }

        return null;
    }

    /// <summary>Selects or clears every rendered row (the header checkbox); disabled rows stay unselected.</summary>
    public void SelectallNotify(bool isSelected)
    {
        var tree = GridApi.GetTreeRowNodes();
        if (isSelected)
        {
            foreach (var rowNode in RowNodes.Value) ManageSelectionsForSelectAll(rowNode, true, tree);
        }
        else
        {
            foreach (var rowNode in RowNodes.Value) rowNode.SelectThisNode(false);
            selectedRowNodes = new Dictionary<long, RowNode<TItem>>();
        }
    }

    private void ManageSelectionsForSelectAll(RowNode<TItem> rowNode, bool isSelected, TreeRowNode<TItem> tree)
    {
        ApplySelectAll(rowNode, isSelected);
        if (!rowNode.IsGroup) return;
        var found = Find(tree, n => n.Data!.RowNodeId == rowNode.RowNodeId);
        if (found == null) return;
        foreach (var item in FlattenTree(found, isSelected)) ApplySelectAll(item, isSelected);
        var parentNode = FindParent(tree, rowNode.RowNodeId);
        if (parentNode == null || !AreAllChildrenInDesiredState(parentNode, isSelected)) return;
        parentNode.Data!.SelectThisNode(isSelected);
        if (isSelected) selectedRowNodes[parentNode.Data.RowNodeId] = parentNode.Data;
        else selectedRowNodes.Remove(parentNode.Data.RowNodeId);
    }

    // Disabled rows stay unselected, as in the grid's own select-all walk behind the header checkbox.
    private void ApplySelectAll(RowNode<TItem> rowNode, bool isSelected)
    {
        var selected = isSelected && !IsDisabledRow(rowNode);
        rowNode.SelectThisNode(selected);
        if (selected) selectedRowNodes[rowNode.RowNodeId] = rowNode;
        else selectedRowNodes.Remove(rowNode.RowNodeId);
    }

    private bool IsDisabledRow(RowNode<TItem> rowNode) => rowNode.RowData != null && GridOptions.DisableRow?.Invoke(rowNode.RowData) == true;
}
