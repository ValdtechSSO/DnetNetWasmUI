using System;
using System.Collections.Generic;
using Dnet.NetWasm.Components.Autocomplete.Infrastructure.Services;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Services;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Autocomplete;

/// <summary>
/// The suggestion list a <see cref="DnetAutocomplete{TItem, TValue}"/> opens: header, a search field that edits the
/// autocomplete's text, and the suggestions. Port of <c>DnetAutocompletePanel</c>.
/// </summary>
/// <remarks>
/// The suggestions are virtualized with <see cref="Virtualize.DnetVirtualize{TItem}"/>, as Dnet.Blazor's with Blazor's <c>Virtualize</c>.
/// </remarks>
public sealed partial class DnetAutocompletePanel<TItem>
{
    /// <summary>The overlay showing the panel.</summary>
    public OverlayReference? Reference { get; set; }

    /// <summary>The suggestions shown when the panel opens.</summary>
    public List<TItem> Items { get; set; } = new();

    /// <summary>Channel to the autocomplete (new lists, chosen items, text typed in the search field).</summary>
    public AutoCompleteListService<TItem>? AutoCompleteListService { get; set; }

    /// <summary>The suggestion's headline.</summary>
    public Func<TItem, string>? DisplayValueConverter { get; set; }

    /// <summary>The suggestion's supporting text.</summary>
    public Func<TItem, string>? SupportTextValueConverter { get; set; }

    /// <summary>Replaces a suggestion's text.</summary>
    public Slot<TItem>? ChildContent { get; set; }

    /// <summary>Content before a suggestion's text.</summary>
    public Slot<TItem>? ItemPrefixContent { get; set; }

    /// <summary>Content after a suggestion's text.</summary>
    public Slot<TItem>? ItemSufixContent { get; set; }

    /// <summary>Kept for compatibility (Dnet.Blazor 6.2.1 renders the fragment object, not content, so nothing is rendered).</summary>
    public Slot<TItem>? FooterContent { get; set; }

    /// <summary>Height of each suggestion, in pixels.</summary>
    public int ItemHeight { get; set; } = 40;

    /// <summary>Kept for compatibility.</summary>
    public int ContainerHeight { get; set; } = 200;

    /// <summary>Suggestions rendered beyond each edge of the visible ones (the virtualization's overscan).</summary>
    public int OverscanCount { get; set; } = 3;

    /// <summary>Placeholder of the search field.</summary>
    public string PlaceHolder { get; set; } = string.Empty;

    /// <summary>The header text; defaults to the localized "Options".</summary>
    public string? PanelLabel { get; set; }

    /// <summary>The autocomplete's text when the panel opens (the search field starts with it).</summary>
    public string CurrentValue { get; set; } = string.Empty;

    private DnetLocalizer localizer = null!;
    private IOverlayService overlays = null!;
    private OverlayReference? reference;
    private Signal<List<TItem>> items = null!;
    private Signal<string> search = null!;
    private AutoCompleteListService<TItem>? service;
    private bool templated;
    private string itemStyle = null!;

    partial void OnInit()
    {
        localizer = DnetLocalization.Resolve();
        overlays = Inject<IOverlayService>();
        reference = Reference ?? Use(Overlay.DnetOverlay.CurrentReference);
        var list = items = new Signal<List<TItem>>(Items ?? new List<TItem>());
        search = new Signal<string>(CurrentValue ?? string.Empty);
        var channel = service = AutoCompleteListService;
        templated = ItemPrefixContent is not null || ItemSufixContent is not null || ChildContent is not null;
        itemStyle = "margin-bottom: 2px; height:" + ItemHeight.ToString(System.Globalization.CultureInfo.InvariantCulture) + "px";

        void ListUpdated(List<TItem> next) => Scheduler.Batch(() => list.Value = next ?? new List<TItem>());

        if (channel is not null)
        {
            channel.OnUpdateList += ListUpdated;
            OnCleanup(() => channel.OnUpdateList -= ListUpdated);
        }
    }

    internal bool Templated => templated;

    internal string ItemStyle => itemStyle;

    internal void Choose(TItem item) => service?.UpdateSelectedItem(item);

    private Node RenderItem(TItem item) => new DnetAutocompletePanelItem<TItem> { Panel = this, Item = item }.Render();

    private void Cancel()
    {
        if (reference is not null) overlays.Detach(new OverlayResult { OverlayReferenceId = reference.GetOverlayReferenceId() });
    }

    private void CloseKeyDown(DomEvent e)
    {
        if (e.Key is "Enter" or " ") Cancel();
    }
}
