# Dnet.NetWasm.Components.Tree

Assembly `Dnet.NetWasm`. [Index](../README.md)

## DnetTree<TNode>

```csharp
public sealed class DnetTree<TNode> : Component
```

A tree of nested items with expandable nodes, an active node and optional checkbox selection that follows the children. Port of Dnet.Blazor's `DnetTree<TNode>`.

- `public DnetTree()`
- `public bool CheckboxSelection { get; set; }`: Shows a checkbox per node.
- `public Func<TNode, List<TNode>> ChildNodes { get; set; }`: Gives an item's children.
- `public Type ComponentType { get; set; }`: Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).
- `public Func<TNode, string> DisplayValueConverter { get; set; }`: Converts an item to its text.
- `public Slot<TNode> NodeContent { get; set; }`: Replaces each node's text.
- `public Prop<ICollection<TNode>> Nodes { get; set; }`: The root items. Another collection rebuilds the tree.
- `public Action<TNode> OnCheckboxClicked { get; set; }`: Raised with the item whose checkbox the user clicked.
- `public Action<List<TNode>> OnSelectionChange { get; set; }`: Raised with every selected item after a checkbox click.
- `public Action<TNode> OnTreeNodeClicked { get; set; }`: Raised with the item of the node the user clicked.
- `public IDictionary<string, object> Parameters { get; set; }`: Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).
- `public void Expand(bool expand)`: Expands or collapses every node.
- `public void UpdateNodes(ICollection<TNode> newNodes)`: Rebuilds the tree from `newNodes`.

## DnetTreeNode<TNode>

```csharp
public sealed class DnetTreeNode<TNode> : Component
```

A node of a `DnetTree` and its expanded children. Port of Dnet.Blazor's `DnetTreeNode<TNode>`.

- `public DnetTreeNode()`
- `public bool CheckboxSelection { get; set; }`: Shows a checkbox.
- `public Func<TNode, List<TNode>> ChildNodes { get; set; }`: Gives an item's children.
- `public Func<TNode, string> DisplayValueConverter { get; set; }`: Converts an item to its text.
- `public TreeNodeModel<TNode> Node { get; set; }`: The node.
- `public Slot<TNode> NodeContent { get; set; }`: Replaces the node's text.
- `public Action<TNode> OnCheckboxClicked { get; set; }`: Raised with the item whose checkbox the user clicked.
- `public Action<List<TNode>> OnSelectionChange { get; set; }`: Raised with every selected item after a checkbox click.
- `public Action<TNode> OnTreeNodeClicked { get; set; }`: Raised with the item of the node the user clicked.
- `public Action<bool> OnTreeNodeParentToggle { get; set; }`: Raised with the node's new expanded state when its toggle is used.
- `public IDictionary<string, object> Parameters { get; set; }`: Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).

## TreeNodeModel<TNode>

```csharp
public class TreeNodeModel<TNode>
```

A node of a `DnetTree`: its data, children and selection, activation and expansion state.

- `public TreeNodeModel()`
- `public List<TreeNodeModel<TNode>> Children { get; set; }`: The child nodes.
- `public long RowNodeId { get; set; }`: The node's id in the tree.
- `public bool Selectable { get; set; }`: Whether the node can be selected.
- `public bool Show { get; set; }`: Whether the node is shown.
- `public TNode TreeNodeData { get; set; }`: The caller's item.
- `public bool ActiveThisNode(bool newValue)`: Activates or deactivates the node; false when it is already in that state.
- `public bool ExpandNode(bool newValue)`: Expands or collapses the node; false when it is already in that state.
- `public bool IsActive()`: Whether the node is the active (clicked) one.
- `public bool IsExpanded()`: Whether the node is expanded and has children.
- `public bool IsSelected()`: Whether the node is selected.
- `public bool SelectThisNode(bool newValue)`: Selects or clears the node; false when it is not selectable or already in that state.
