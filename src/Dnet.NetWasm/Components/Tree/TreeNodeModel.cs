using System.Collections.Generic;

namespace Dnet.NetWasm.Components.Tree
{
    /// <summary>A node of a <see cref="DnetTree{TNode}"/>: its data, children and selection, activation and expansion state.</summary>
    public class TreeNodeModel<TNode>
    {
        private bool selected;
        private bool active;
        private bool expanded;

        /// <summary>Whether the node is shown.</summary>
        public bool Show { get; set; }

        /// <summary>The node's id in the tree.</summary>
        public long RowNodeId { get; set; }

        /// <summary>The caller's item.</summary>
        public TNode? TreeNodeData { get; set; }

        /// <summary>The child nodes.</summary>
        public List<TreeNodeModel<TNode>>? Children { get; set; }

        /// <summary>Whether the node can be selected.</summary>
        public bool Selectable { get; set; } = true;

        /// <summary>Whether the node is selected.</summary>
        public bool IsSelected() => selected;

        /// <summary>Selects or clears the node; false when it is not selectable or already in that state.</summary>
        public bool SelectThisNode(bool newValue)
        {
            if (!Selectable || selected == newValue) return false;
            selected = newValue;
            return true;
        }

        /// <summary>Whether the node is the active (clicked) one.</summary>
        public bool IsActive() => active;

        /// <summary>Activates or deactivates the node; false when it is already in that state.</summary>
        public bool ActiveThisNode(bool newValue)
        {
            if (active == newValue) return false;
            active = newValue;
            return true;
        }

        /// <summary>Whether the node is expanded and has children.</summary>
        public bool IsExpanded() => expanded && Children is { Count: > 0 };

        /// <summary>Expands or collapses the node; false when it is already in that state.</summary>
        public bool ExpandNode(bool newValue)
        {
            if (expanded == newValue) return false;
            expanded = newValue;
            return true;
        }
    }
}
