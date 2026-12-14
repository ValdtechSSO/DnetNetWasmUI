using System;
using System.Collections.Generic;
using System.Globalization;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Services;
using Dnet.NetWasm.Components.Select.Infrastructure.Services;
using Dnet.NetWasm.Infrastructure;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using NetWasm.UI.Dom;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Select;

/// <summary>
/// The option list a <see cref="DnetSelect{TItem, TValue}"/> opens in an overlay. Port of <c>DnetSelectPanel</c>.
/// </summary>
/// <remarks>
/// The options are virtualized with <see cref="Virtualize.DnetVirtualize{TItem}"/>, as Dnet.Blazor's with Blazor's <c>Virtualize</c>;
/// the selected one is scrolled to the top of the list on opening (<see cref="InitialItemIndex"/>).
/// </remarks>
public sealed partial class DnetSelectPanel<TItem>
{
    /// <summary>The overlay showing the panel.</summary>
    public OverlayReference? Reference { get; set; }

    /// <summary>The options.</summary>
    public List<RowNode<TItem>>? Items
    {
        get => ItemsSource.Value;
        set => ItemsSource = new(value);
    }

    internal Prop<List<RowNode<TItem>>?> ItemsSource { get; set; } = new((List<RowNode<TItem>>?)null);

    /// <summary>Kept for compatibility (the overlay pane carries the size).</summary>
    public string Width { get; set; } = "200px";

    /// <summary>Kept for compatibility (the overlay pane carries the size).</summary>
    public string Height { get; set; } = "200px";

    /// <summary>Kept for compatibility.</summary>
    public string? MinWidth { get; set; }

    /// <summary>Kept for compatibility.</summary>
    public string? MinHeight { get; set; }

    /// <summary>Kept for compatibility.</summary>
    public string? MaxWidth { get; set; }

    /// <summary>Kept for compatibility.</summary>
    public string? MaxHeight { get; set; }

    /// <summary>Kept for compatibility.</summary>
    public string BorderRadius { get; set; } = "0px";

    /// <summary>Where the panel reports choices.</summary>
    public SelectService<TItem>? SelectService { get; set; }

    /// <summary>The option's headline.</summary>
    public Func<TItem, string>? DisplayValueConverter { get; set; }

    /// <summary>The option's supporting text.</summary>
    public Func<TItem, string>? SupportTextValueConverter { get; set; }

    /// <summary>Replaces the option's text.</summary>
    public Slot<TItem>? ChildContent { get; set; }

    /// <summary>Content before the option's text.</summary>
    public Slot<TItem>? ItemPrefixContent { get; set; }

    /// <summary>Content after the option's text.</summary>
    public Slot<TItem>? ItemSufixContent { get; set; }

    /// <summary>Height of each option, in pixels.</summary>
    public int ItemHeight { get; set; } = 40;

    /// <summary>The option scrolled into view when the panel opens.</summary>
    public int InitialItemIndex { get; set; }

    /// <summary>Kept for compatibility.</summary>
    public int ContainerHeight { get; set; } = 200;

    /// <summary>Shows a checkbox per option and toggles instead of choosing.</summary>
    public bool MultiSelect { get; set; }

    /// <summary>Kept for compatibility (not rendered by Dnet.Blazor 6.2.1).</summary>
    public bool ConfirmButtons { get; set; }

    /// <summary>The selected options (multi-select).</summary>
    public List<RowNode<TItem>>? SelectedRowNodes
    {
        get => SelectionSource.Value;
        set => SelectionSource = new(value);
    }

    internal Prop<List<RowNode<TItem>>?> SelectionSource { get; set; } = new((List<RowNode<TItem>>?)null);

    /// <summary>The header text; defaults to the localized "Options".</summary>
    public string? Label
    {
        get => HeaderLabel.Value;
        set => HeaderLabel = new(value);
    }

    internal Prop<string?> HeaderLabel { get; set; } = new((string?)null);

    internal bool OpenedByKeyboard { get; set; }
    internal Prop<RowNode<TItem>?> CurrentRow { get; set; } = new((RowNode<TItem>?)null);
    internal readonly Signal<string?> ActiveId = new(null);
    internal string? ListboxId => Reference is null ? null : "cdk-overlay-pane-" + Number(Reference.GetOverlayReferenceId());

    private readonly Signal<RowNode<TItem>?> active = new(null);
    private readonly Signal<bool> keyboard = new(false);
    private readonly Dictionary<RowNode<TItem>, Element> elements = new();
    private readonly Dictionary<RowNode<TItem>, Signal<bool>> rowStates = new();
    private DnetLocalizer localizer = null!;
    private IOverlayService overlays = null!;
    private OverlayReference? reference;
    private bool templated;
    private string itemStyle = null!;

    partial void OnInit()
    {
        localizer = DnetLocalization.Resolve();
        overlays = Inject<IOverlayService>();
        reference = Reference ?? Use(Overlay.DnetOverlay.CurrentReference);
        templated = ItemPrefixContent is not null || ItemSufixContent is not null || ChildContent is not null;
        itemStyle = "margin-bottom: 2px; height:" + Number(ItemHeight) + "px";
        keyboard.Value = OpenedByKeyboard;
        var first = true;
        new Effect(() =>
        {
            var items = Items;
            var selected = CurrentRow.Value;
            var row = MultiSelect ? items?.Find(item => item.Selected) : selected;
            if (row is null && items is { Count: > 0 }) row = items[0];
            Activate(row, scroll: !first);
            first = false;
        });
    }

    internal bool Templated => templated;

    private static string Number(int n) => n.ToString(CultureInfo.InvariantCulture);

    private int Index(RowNode<TItem> row) => row.Index >= 0 ? row.Index : Items?.IndexOf(row) ?? -1;

    internal string Position(RowNode<TItem> row) => Number(Index(row) + 1);

    internal string Count() => Number(Items?.Count ?? 0);

    internal string? OptionId(RowNode<TItem> row) => ListboxId is { } id ? id + "-option-" + Position(row) : null;

    internal bool IsActive(RowNode<TItem> row) => ReferenceEquals(row, active.Value);

    internal bool IsSelected(RowNode<TItem> row) => MultiSelect
        ? SelectedRowNodes?.Contains(row) ?? row.Selected
        : ReferenceEquals(row, CurrentRow.Value);

    internal string ItemStyle(RowNode<TItem> row) => IsActive(row) && keyboard.Value
        ? itemStyle + "; outline: auto; outline-offset: -2px" : itemStyle;

    // Virtualized rows are mounted and recycled independently of the logical keyboard cursor.
    // Expose an active descendant only while its element exists.
    internal Content[] Register(RowNode<TItem> row) => [DnetAttributes.OnElement(element =>
    {
        elements[row] = element;
        if (ReferenceEquals(active.Peek(), row)) ActiveId.Value = OptionId(row);
        OnCleanup(() =>
        {
            if (!elements.TryGetValue(row, out var current) || !ReferenceEquals(current, element)) return;
            elements.Remove(row);
            if (ReferenceEquals(active.Peek(), row)) ActiveId.Value = null;
        });
    })];

    private void Activate(RowNode<TItem>? row, bool scroll)
    {
        active.Value = row;
        if (row is not null && elements.TryGetValue(row, out var element))
        {
            ActiveId.Value = OptionId(row);
            if (scroll) element.ScrollIntoView("nearest");
        }
        else
        {
            ActiveId.Value = null;
            if (scroll && row is not null && list is { CanScroll: true })
                _ = list.ScrollToItemAsync(Index(row));
        }
    }

    internal void Navigate(string key)
    {
        if (Items is not { Count: > 0 } items) return;
        int index = active.Peek() is { } row ? Index(row) : 0;
        int last = items.Count - 1;
        int next = key switch
        {
            "Home" => 0,
            "End" => last,
            "ArrowUp" => Math.Max(0, index - 1),
            "ArrowDown" => Math.Min(last, index + 1),
            _ => throw new ArgumentOutOfRangeException(nameof(key)),
        };
        keyboard.Value = true;
        Activate(items[next], scroll: true);
    }

    internal void ChooseActive()
    {
        if (active.Peek() is { } row) SelectItem(row);
    }

    private Node RenderItem(RowNode<TItem> row) => new DnetSelectPanelItem<TItem> { Panel = this, Row = row }.Render();

    internal bool UsesChildContent(RowNode<TItem> row) => templated && ChildContent is not null && row.RowData is not null;

    private void Cancel()
    {
        if (reference is not null) overlays.Detach(new OverlayResult { OverlayReferenceId = reference.GetOverlayReferenceId() });
    }

    private void CloseKeyDown(DomEvent e)
    {
        if (e.Key is "Enter" or " ") Cancel();
    }

    internal Signal<bool> RowState(RowNode<TItem> row)
    {
        OnCleanup(() => rowStates.Remove(row));
        return rowStates[row] = new Signal<bool>(row.Selected);
    }

    internal void CheckboxClicked(RowNode<TItem> row)
    {
        var selected = SelectedRowNodes ??= new List<RowNode<TItem>>();
        row.Selected = !row.Selected;
        if (row.Selected) selected.Add(row);
        else selected.Remove(row);
        if (rowStates.TryGetValue(row, out var state)) state.Value = row.Selected;
        SelectService?.UpdateSelectedItems(selected);
    }

    internal void SelectItem(RowNode<TItem> row)
    {
        if (!row.Selectable) return;
        if (MultiSelect)
        {
            Activate(row, scroll: false);
            CheckboxClicked(row);
            return;
        }

        SelectService?.UpdateSelectedItem(row.RowData!);
    }
}
