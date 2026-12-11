using System;
using System.Collections.Generic;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.PillTabs;

/// <summary>
/// Rounded tabs with optional counters: a tab list with panels when <see cref="ChildContent"/> is set, a
/// group of toggle buttons otherwise. Port of Dnet.Blazor's <c>DnetPillTabs&lt;TValue&gt;</c>. Arrow, Home and
/// End keys and keeping the selection in view come from the vendored <c>&lt;dnet-pill-tabs-viewport&gt;</c>
/// element; load <c>_content/Dnet.NetWasm/assets/dnet.mjs</c>.
/// </summary>
public sealed partial class DnetPillTabs<TValue> where TValue : notnull
{
    /// <summary>The tabs; values must be unique and non-null.</summary>
    public Prop<IReadOnlyList<DnetPillTabItem<TValue>>> Items { get; set; } = new(Array.Empty<DnetPillTabItem<TValue>>());

    /// <summary>The controlled value (<c>@bind-Value</c>). When null, the first enabled tab starts selected.</summary>
    public Signal<TValue?>? Value { get; set; }

    /// <summary>Raised with the value of the tab the user selected.</summary>
    public Action<TValue>? ValueChanged { get; set; }

    /// <summary>The accessible name of the list. Defaults to the localized "Tabs".</summary>
    public Prop<string?> AriaLabel { get; set; } = (string?)null;

    /// <summary>Disables every tab.</summary>
    public Prop<bool> Disabled { get; set; } = false;

    /// <summary>Stretches the tabs to the available width.</summary>
    public Prop<bool> FullWidth { get; set; } = false;

    /// <summary>Custom label content per tab.</summary>
    public Slot<DnetPillTabItem<TValue>>? ItemTemplate { get; set; }

    /// <summary>The panel content per tab. Setting it turns the buttons into a tab list.</summary>
    public Slot<DnetPillTabItem<TValue>>? ChildContent { get; set; }

    private sealed class IndexedTab
    {
        public IndexedTab(DnetPillTabItem<TValue> item, int index, string tabId, string panelId)
        {
            Item = item;
            Index = index;
            TabId = tabId;
            PanelId = panelId;
        }

        public DnetPillTabItem<TValue> Item { get; }
        public int Index { get; }
        public string TabId { get; }
        public string PanelId { get; }
    }

    private static readonly EqualityComparer<TValue> Comparer = EqualityComparer<TValue>.Default;
    private DnetLocalizer localizer = null!;
    private bool controlled;
    private bool tabs;
    private Signal<TValue?> value = null!;
    private readonly Signal<bool> hasInternal = new(false);
    private string prefix = null!;
    private Computed<IReadOnlyList<DnetPillTabItem<TValue>>> items = null!;
    private Computed<IReadOnlyList<IndexedTab>> indexedItems = null!;
    private IReadOnlySignal<IReadOnlyList<IndexedTab>> panelItems = null!;
    private Computed<int> selectedIndex = null!;
    private Computed<int> focusableIndex = null!;

    partial void OnInit()
    {
        localizer = DnetLocalization.Resolve();
        controlled = Value is not null;
        value = Value ?? new Signal<TValue?>(default);
        prefix = UseId("dnet-pill-tabs-");
        tabs = ChildContent is not null;

        items = new Computed<IReadOnlyList<DnetPillTabItem<TValue>>>(() =>
        {
            var list = Items.Value ?? throw new ArgumentNullException(nameof(Items));
            var seen = new HashSet<TValue>();
            foreach (var item in list)
            {
                if (item.Value is null || !seen.Add(item.Value))
                    throw new ArgumentException("DnetPillTabs requires unique, non-null item values.", nameof(Items));
            }

            return list;
        });
        indexedItems = new Computed<IReadOnlyList<IndexedTab>>(() =>
        {
            var list = items.Value;
            var indexed = new IndexedTab[list.Count];
            for (var i = 0; i < list.Count; i++)
                indexed[i] = new IndexedTab(list[i], i, TabId(i), PanelId(i));
            return indexed;
        });
        panelItems = tabs ? indexedItems : new Signal<IReadOnlyList<IndexedTab>>(Array.Empty<IndexedTab>());
        selectedIndex = new Computed<int>(Selected);
        focusableIndex = new Computed<int>(Focusable);

        // Uncontrolled: like OnParametersSet, select the first enabled tab while nothing valid is selected.
        if (!controlled)
        {
            new Effect(() =>
            {
                if (Selected() >= 0) return;
                var first = FirstEnabled();
                Scheduler.Batch(() =>
                {
                    hasInternal.Value = first >= 0;
                    value.Value = first >= 0 ? items.Value[first].Value : default;
                });
            });
        }
    }

    private int FirstEnabled()
    {
        var list = items.Value;
        for (var i = 0; i < list.Count; i++) if (!list[i].Disabled) return i;
        return -1;
    }

    private int Selected()
    {
        if (!controlled && !hasInternal.Value) return -1;
        var list = items.Value;
        var current = value.Value!;
        for (var i = 0; i < list.Count; i++)
            if (!list[i].Disabled && Comparer.Equals(list[i].Value, current)) return i;
        return -1;
    }

    private int Focusable()
    {
        var selected = selectedIndex.Value;
        return selected >= 0 ? selected : FirstEnabled();
    }

    // The rows read the two indexes themselves, not through a Selector: in NetWasm.UI 0.19 a Selector on a Computed makes
    // the other observers of that computed, and of the computeds it reads (items, so the rows and the effect above), miss
    // every second change (blockers.md B-20). A tab list is short, so every row comparing its index costs nothing.
    private bool IsSelected(IndexedTab entry) => selectedIndex.Value == entry.Index;

    private bool IsFocusable(IndexedTab entry) => !IsDisabled(entry.Item) && focusableIndex.Value == entry.Index;

    private bool IsDisabled(DnetPillTabItem<TValue> item) => Disabled.Value || item.Disabled;

    private string TabId(int index) => prefix + "-tab-" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private string PanelId(int index) => prefix + "-panel-" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private void Select(DnetPillTabItem<TValue> item)
    {
        var current = Selected();
        if (Disabled.Value || item.Disabled || (current >= 0 && Comparer.Equals(items.Value[current].Value, item.Value))) return;
        Scheduler.Batch(() =>
        {
            value.Value = item.Value;
            if (!controlled) hasInternal.Value = true;
        });
        ValueChanged?.Invoke(item.Value);
    }
}
