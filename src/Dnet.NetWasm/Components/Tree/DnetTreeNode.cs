using System;
using System.Collections.Generic;
using System.Linq;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Tree;

/// <summary>A node of a <see cref="DnetTree{TNode}"/> and its expanded children. Port of Dnet.Blazor's <c>DnetTreeNode&lt;TNode&gt;</c>.</summary>
public sealed partial class DnetTreeNode<TNode>
{
    private static readonly IReadOnlyList<TreeNodeModel<TNode>> NoChildren = Array.Empty<TreeNodeModel<TNode>>();
    private readonly Signal<bool> selected = new(false);
    private DnetTree<TNode>? tree;
    private DnetLocalizer localizer = null!;

    /// <summary>Replaces the node's text.</summary>
    public Slot<TNode>? NodeContent { get; set; }

    /// <summary>Raised with the node's new expanded state when its toggle is used.</summary>
    public Action<bool>? OnTreeNodeParentToggle { get; set; }

    /// <summary>Raised with the item of the node the user clicked.</summary>
    public Action<TNode>? OnTreeNodeClicked { get; set; }

    /// <summary>Raised with the item whose checkbox the user clicked.</summary>
    public Action<TNode>? OnCheckboxClicked { get; set; }

    /// <summary>Raised with every selected item after a checkbox click.</summary>
    public Action<List<TNode>>? OnSelectionChange { get; set; }

    /// <summary>The node.</summary>
    public TreeNodeModel<TNode> Node { get; set; } = null!;

    /// <summary>Gives an item's children.</summary>
    public Func<TNode, List<TNode>?>? ChildNodes { get; set; }

    /// <summary>Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).</summary>
    public IDictionary<string, object>? Parameters { get; set; }

    /// <summary>Converts an item to its text.</summary>
    public Func<TNode, string> DisplayValueConverter { get; set; } = value => value?.ToString() ?? string.Empty;

    /// <summary>Shows a checkbox.</summary>
    public bool CheckboxSelection { get; set; }

    partial void OnInit()
    {
        localizer = DnetLocalization.Resolve();
        tree = Use(DnetTree<TNode>.Current);
        new Effect(() =>
        {
            _ = Track();
            selected.Value = Node.IsSelected();
        });
    }

    // Reads the tree's version so a binding follows the node models' state.
    private int Track() => tree?.Version ?? 0;

    private bool HasChildren() => Node.Children is { Count: > 0 };

    private bool IsExpanded()
    {
        _ = Track();
        return HasChildren() && Node.IsExpanded();
    }

    private IReadOnlyList<TreeNodeModel<TNode>> ChildModels() => Node.Children ?? (IReadOnlyList<TreeNodeModel<TNode>>)NoChildren;

    private string? AriaExpanded() => HasChildren() ? (IsExpanded() ? "true" : "false") : null;

    private string AriaSelected()
    {
        _ = Track();
        return Node.IsSelected() ? "true" : "false";
    }

    private string ToggleLabel() => localizer[IsExpanded() ? "Tree.CollapseNode" : "Tree.ExpandNode"];

    private string IconClass() => IsExpanded() ? "dnet-tree-icon dnet-icon-node-open" : "dnet-tree-icon dnet-icon-node-close";

    private string ContentClass()
    {
        _ = Track();
        return Node.IsActive() ? "dnet-tree-content active" : "dnet-tree-content";
    }

    private string DisplayText() => DisplayValueConverter(Node.TreeNodeData!);

    private string CheckboxLabel() => localizer.Format("Tree.SelectNode", DisplayText());

    private void Toggle()
    {
        Node.ExpandNode(!Node.IsExpanded());
        tree?.Changed();
        OnTreeNodeParentToggle?.Invoke(Node.IsExpanded());
    }

    private void TreeNodeClicked()
    {
        Node.ActiveThisNode(!Node.IsActive());
        if (tree is not null)
        {
            if (Node.RowNodeId != tree.SelectedNode.RowNodeId) tree.SelectedNode.ActiveThisNode(false);
            tree.SelectedNode = Node;
            tree.Changed();
        }

        OnTreeNodeClicked?.Invoke(Node.TreeNodeData!);
    }

    // Order matters, as in Dnet.Blazor: the node, then its children, then the selected items are collected.
    private void CheckboxClicked(bool value)
    {
        Node.SelectThisNode(!Node.IsSelected());
        ManageSelection(Node.Children);
        var rowData = new List<TreeNodeModel<TNode>>();
        if (tree is not null) GetSelectedNodes(tree.Models, rowData);
        tree?.Changed();
        OnCheckboxClicked?.Invoke(Node.TreeNodeData!);
        OnSelectionChange?.Invoke(rowData.Select(p => p.TreeNodeData!).ToList());
    }

    private void KeyDown(DomEvent e)
    {
        switch (e.Key)
        {
            case "Enter" or " ":
                TreeNodeClicked();
                break;
            case "ArrowRight" when HasChildren() && !Node.IsExpanded():
            case "ArrowLeft" when HasChildren() && Node.IsExpanded():
                Toggle();
                break;
        }
    }

    private void ManageSelection(IEnumerable<TreeNodeModel<TNode>>? nodes)
    {
        if (nodes is null) return;
        foreach (var node in nodes)
        {
            node.SelectThisNode(Node.IsSelected());
            if (node.Children is { Count: > 0 }) ManageSelection(node.Children);
        }
    }

    private static void GetSelectedNodes(IEnumerable<TreeNodeModel<TNode>> nodes, List<TreeNodeModel<TNode>> result)
    {
        foreach (var node in nodes)
        {
            if (node.IsSelected()) result.Add(node);
            if (node.Children is { Count: > 0 }) GetSelectedNodes(node.Children, result);
        }
    }
}
