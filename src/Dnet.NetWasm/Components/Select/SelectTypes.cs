using System;
using System.Collections.Generic;

namespace Dnet.NetWasm.Components.Select
{
    /// <summary>An option of a <see cref="DnetSelect{TItem, TValue}"/> and its selection state.</summary>
    public class RowNode<TItem>
    {
        private bool selected;
        internal int Index { get; set; } = -1;

        /// <summary>Whether the option is shown.</summary>
        public bool Show { get; set; }

        /// <summary>Identifier of the option within its select.</summary>
        public long RowNodeId { get; set; }

        /// <summary>The item.</summary>
        public TItem? RowData { get; set; }

        /// <summary>Whether the option can be selected.</summary>
        public bool Selectable { get; set; } = true;

        /// <summary>Whether the option is selected (multi-select). Ignored while not <see cref="Selectable"/>.</summary>
        public bool Selected
        {
            get => selected;
            set
            {
                if (!Selectable || selected == value) return;
                selected = value;
            }
        }
    }
}

namespace Dnet.NetWasm.Components.Select.Infrastructure.Services
{
    /// <summary>Channel from a select's panel back to the select.</summary>
    public class SelectService<TItem>
    {
        /// <summary>The list of items changed.</summary>
        public event Action<List<TItem>>? OnUpdateList;

        /// <summary>An item was chosen (single selection).</summary>
        public event Action<TItem>? OnItemSelected;

        /// <summary>The selected options changed (multi-select).</summary>
        public event Action<List<RowNode<TItem>>>? OnSelectionChange;

        /// <summary>Raises <see cref="OnUpdateList"/> (the misspelling is Dnet.Blazor's).</summary>
        public void UdateList(List<TItem> items) => OnUpdateList?.Invoke(items);

        /// <summary>Raises <see cref="OnItemSelected"/>.</summary>
        public void UpdateSelectedItem(TItem item) => OnItemSelected?.Invoke(item);

        /// <summary>Raises <see cref="OnSelectionChange"/>.</summary>
        public void UpdateSelectedItems(List<RowNode<TItem>> items) => OnSelectionChange?.Invoke(items);
    }
}

namespace Dnet.NetWasm.Components.Select.Infrastructure.Interfaces
{
    /// <summary>Kept for compatibility with Dnet.Blazor.</summary>
    public interface ISelectService<TItem>
    {
        /// <summary>The list of items changed.</summary>
        event Action<List<TItem>> OnUpdateList;

        /// <summary>Raises <see cref="OnUpdateList"/>.</summary>
        void UdateList(List<TItem> items);
    }
}

namespace Dnet.NetWasm.Components.Select.Infrastructure.Models
{
    /// <summary>Kept for compatibility with Dnet.Blazor.</summary>
    public class SelectData<TItem>
    {
        /// <summary>Identifier.</summary>
        public int SelectDataId { get; set; }

        /// <summary>The item.</summary>
        public TItem? Item { get; set; }
    }
}
