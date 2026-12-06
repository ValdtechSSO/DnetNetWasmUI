using System;
using System.Collections.Generic;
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
/// Dnet.Blazor renders the options through Blazor's <c>Virtualize</c>; NetWasm.UI exposes no scroll position, so
/// the port renders every option (blockers.md, B-13) and scrolls the selected one into view when the list can
/// scroll, as Dnet.Blazor does after its first render.
/// </remarks>
public sealed partial class DnetSelectPanel<TItem>
{
    /// <summary>The overlay showing the panel.</summary>
    public OverlayReference? Reference { get; set; }

    /// <summary>The options.</summary>
    public List<RowNode<TItem>>? Items { get; set; }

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
    public List<RowNode<TItem>>? SelectedRowNodes { get; set; }

    /// <summary>The header text; defaults to the localized "Options".</summary>
    public string? Label { get; set; }

    private readonly Dictionary<RowNode<TItem>, Signal<bool>> rowStates = new();
    private DnetLocalizer localizer = null!;
    private IOverlayService overlays = null!;
    private OverlayReference? reference;
    private List<RowNode<TItem>> items = null!;
    private List<RowNode<TItem>> selected = null!;
    private bool templated;
    private string itemStyle = null!;
    private RowNode<TItem>? initialRow;
    private Element? initialItem;

    partial void OnInit()
    {
        localizer = DnetLocalization.Resolve();
        overlays = Inject<IOverlayService>();
        reference = Reference ?? Use(Overlay.DnetOverlay.CurrentReference);
        items = Items ?? new List<RowNode<TItem>>();
        selected = SelectedRowNodes ?? new List<RowNode<TItem>>();
        templated = ItemPrefixContent is not null || ItemSufixContent is not null || ChildContent is not null;
        itemStyle = "margin-bottom: 2px; height:" + ItemHeight.ToString(System.Globalization.CultureInfo.InvariantCulture) + "px";
        initialRow = InitialItemIndex > 0 && InitialItemIndex < items.Count ? items[InitialItemIndex] : null;
    }

    private bool UsesChildContent(RowNode<TItem> row) => templated && ChildContent is not null && row.RowData is not null;

    private void Cancel()
    {
        if (reference is not null) overlays.Detach(new OverlayResult { OverlayReferenceId = reference.GetOverlayReferenceId() });
    }

    private void CloseKeyDown(DomEvent e)
    {
        if (e.Key is "Enter" or " ") Cancel();
    }

    private static void StopClick()
    {
    }

    private Signal<bool> RowState(RowNode<TItem> row) => rowStates[row] = new Signal<bool>(row.Selected);

    private void CheckboxClicked(RowNode<TItem> row)
    {
        row.Selected = !row.Selected;
        if (row.Selected) selected.Add(row);
        else selected.Remove(row);
        if (rowStates.TryGetValue(row, out var state)) state.Value = row.Selected;
        SelectService?.UpdateSelectedItems(selected);
    }

    private void SelectItem(RowNode<TItem> row)
    {
        if (MultiSelect)
        {
            CheckboxClicked(row);
            return;
        }

        SelectService?.UpdateSelectedItem(row.RowData!);
    }

    private Content[] CaptureInitialItem(RowNode<TItem> row) =>
        ReferenceEquals(row, initialRow) ? [DnetAttributes.OnElement(element => initialItem = element)] : [];

    // Scroll the selection into view once the list has its final size (the pane is placed after it renders).
    private Content[] ScrollToInitialItem()
    {
        if (initialRow is null) return [];
        var attempts = 0;
        return [DnetAttributes.OnElement(list => OnResize(list, _ =>
        {
            if (initialItem is { } target && attempts++ < 3) target.ScrollIntoView("nearest");
        }))];
    }
}
