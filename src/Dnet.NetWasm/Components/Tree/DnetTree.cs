using System;
using System.Collections.Generic;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Tree;

/// <summary>
/// A tree of nested items with expandable nodes, an active node and optional checkbox selection that follows the children.
/// Port of Dnet.Blazor's <c>DnetTree&lt;TNode&gt;</c>.
/// </summary>
/// <remarks>
/// <para>The tree builds a <see cref="TreeNodeModel{TNode}"/> per item from <see cref="Nodes"/> and <see cref="ChildNodes"/>, and
/// rebuilds them when <see cref="Nodes"/> gives another collection, as Dnet.Blazor compares the reference.</para>
/// <para><see cref="ComponentType"/> and <see cref="Parameters"/> are kept for compatibility; Dnet.Blazor 6.2.1 does not use them.
/// <c>aria-selected</c> and <c>aria-expanded</c> carry <c>true</c>/<c>false</c> where Dnet.Blazor renders empty boolean
/// attributes (ADR-0007).</para>
/// </remarks>
public sealed partial class DnetTree<TNode>
{
    internal static readonly Context<DnetTree<TNode>?> Current = new("DnetTree", null);

    private readonly Signal<List<TreeNodeModel<TNode>>> treeNodeModels = new(new List<TreeNodeModel<TNode>>());
    private readonly Signal<long> activeNodeId = new(-1);
    private readonly Dictionary<TreeNodeModel<TNode>, MountedNode> mountedNodes = new();
    private Selector<long> isActiveNode = null!;
    private ICollection<TNode>? nodesSource;
    private long nextId = -1;

    internal sealed class MountedNode(bool expanded, bool selected)
    {
        public Signal<bool> Expanded { get; } = new(expanded);
        public Signal<bool> Selected { get; } = new(selected);
    }

    /// <summary>Replaces each node's text.</summary>
    public Slot<TNode>? NodeContent { get; set; }

    /// <summary>Raised with the item of the node the user clicked.</summary>
    public Action<TNode>? OnTreeNodeClicked { get; set; }

    /// <summary>Raised with the item whose checkbox the user clicked.</summary>
    public Action<TNode>? OnCheckboxClicked { get; set; }

    /// <summary>Raised with every selected item after a checkbox click.</summary>
    public Action<List<TNode>>? OnSelectionChange { get; set; }

    /// <summary>The root items. Another collection rebuilds the tree.</summary>
    public Prop<ICollection<TNode>?> Nodes { get; set; } = new((ICollection<TNode>?)null);

    /// <summary>Converts an item to its text.</summary>
    public Func<TNode, string> DisplayValueConverter { get; set; } = value => value?.ToString() ?? string.Empty;

    /// <summary>Gives an item's children.</summary>
    public Func<TNode, List<TNode>?>? ChildNodes { get; set; }

    /// <summary>Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).</summary>
    public Type? ComponentType { get; set; }

    /// <summary>Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).</summary>
    public IDictionary<string, object>? Parameters { get; set; }

    /// <summary>Shows a checkbox per node.</summary>
    public bool CheckboxSelection { get; set; }

    /// <summary>The node models (Dnet.Blazor's <c>_treeNodeModels</c>).</summary>
    internal IReadOnlyList<TreeNodeModel<TNode>> Models => treeNodeModels.Peek();

    /// <summary>The active node (Dnet.Blazor's <c>_selectedNode</c>).</summary>
    internal TreeNodeModel<TNode> SelectedNode { get; set; } = new();

    internal int MountedNodeCount => mountedNodes.Count;

    internal MountedNode MountNode(TreeNodeModel<TNode> node)
    {
        var mounted = new MountedNode(node.IsExpanded(), node.IsSelected());
        mountedNodes[node] = mounted;
        OnCleanup(() =>
        {
            if (mountedNodes.TryGetValue(node, out var current) && ReferenceEquals(current, mounted)) mountedNodes.Remove(node);
        });
        return mounted;
    }

    internal bool IsActiveNode(long rowNodeId) => isActiveNode.Is(rowNodeId);

    internal void SetActiveNode(TreeNodeModel<TNode> node)
    {
        if (node.RowNodeId != SelectedNode.RowNodeId) SelectedNode.ActiveThisNode(false);
        SelectedNode = node;
        activeNodeId.Value = node.IsActive() ? node.RowNodeId : -1;
    }

    internal void SyncSelected(TreeNodeModel<TNode> node)
    {
        if (mountedNodes.TryGetValue(node, out var mounted)) mounted.Selected.Value = node.IsSelected();
    }

    /// <summary>Expands or collapses every node.</summary>
    public void Expand(bool expand) => Scheduler.Batch(() =>
    {
        ToggleExpand(treeNodeModels.Peek(), expand);
        foreach (var pair in mountedNodes) pair.Value.Expanded.Value = pair.Key.IsExpanded();
    });

    /// <summary>Rebuilds the tree from <paramref name="newNodes"/>.</summary>
    public void UpdateNodes(ICollection<TNode> newNodes) => RebuildNodes(newNodes);

    partial void OnInit()
    {
        isActiveNode = new Selector<long>(activeNodeId);
        Provide(Current, this);
        RebuildNodes(Nodes.Value);
        new Effect(() =>
        {
            var nodes = Nodes.Value;
            if (!ReferenceEquals(nodes, nodesSource)) RebuildNodes(nodes);
        });
    }

    private void RebuildNodes(ICollection<TNode>? nodes)
    {
        Scheduler.Batch(() =>
        {
            nextId = -1;
            nodesSource = nodes;
            SelectedNode = new TreeNodeModel<TNode>();
            activeNodeId.Value = -1;
            mountedNodes.Clear();
            var root = new TreeNodeModel<TNode> { RowNodeId = GetId(), Show = true, Children = new List<TreeNodeModel<TNode>>() };
            treeNodeModels.Value = Traverse(root, (IEnumerable<TNode>?)nodes ?? Array.Empty<TNode>()).Children!;
        });
    }

    private TreeNodeModel<TNode> Traverse(TreeNodeModel<TNode> parent, IEnumerable<TNode> nodes)
    {
        foreach (var node in nodes)
        {
            var model = new TreeNodeModel<TNode> { RowNodeId = GetId(), TreeNodeData = node, Show = true, Children = new List<TreeNodeModel<TNode>>() };
            var children = ChildNodes?.Invoke(node);
            if (children is { Count: > 0 }) Traverse(model, children);
            parent.Children!.Add(model);
        }

        return parent;
    }

    private long GetId() => ++nextId;

    private static void ToggleExpand(IEnumerable<TreeNodeModel<TNode>> nodes, bool expand)
    {
        foreach (var node in nodes)
        {
            node.ExpandNode(expand);
            if (node.Children is { Count: > 0 }) ToggleExpand(node.Children, expand);
        }
    }
}
