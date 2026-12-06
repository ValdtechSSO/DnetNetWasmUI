using System;
using System.Collections.Generic;
using Dnet.NetWasm.Components.Autocomplete.Infrastructure.Services;
using Dnet.NetWasm.Components.Form;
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
/// Dnet.Blazor virtualizes the suggestions with Blazor's <c>Virtualize</c>; the port renders them all (B-13).
/// </remarks>
public sealed class DnetAutocompletePanel<TItem> : Component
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

    /// <summary>Kept for compatibility (no virtualization, B-13).</summary>
    public int OverscanCount { get; set; } = 3;

    /// <summary>Placeholder of the search field.</summary>
    public string PlaceHolder { get; set; } = string.Empty;

    /// <summary>The header text; defaults to the localized "Options".</summary>
    public string? PanelLabel { get; set; }

    /// <summary>The autocomplete's text when the panel opens (the search field starts with it).</summary>
    public string CurrentValue { get; set; } = string.Empty;

    /// <inheritdoc />
    protected override Node Build()
    {
        var localizer = DnetLocalization.Resolve();
        var overlays = Inject<IOverlayService>();
        var reference = Reference ?? Use(Overlay.DnetOverlay.CurrentReference);
        var items = new Signal<List<TItem>>(Items ?? new List<TItem>());
        var search = new Signal<string>(CurrentValue ?? string.Empty);
        var service = AutoCompleteListService;

        void ListUpdated(List<TItem> next) => Scheduler.Batch(() => items.Value = next ?? new List<TItem>());

        if (service is not null)
        {
            service.OnUpdateList += ListUpdated;
            OnCleanup(() => service.OnUpdateList -= ListUpdated);
        }

        void Cancel()
        {
            if (reference is not null) overlays.Detach(new OverlayResult { OverlayReferenceId = reference.GetOverlayReferenceId() });
        }

        var templated = ItemPrefixContent is not null || ItemSufixContent is not null || ChildContent is not null;
        var style = "margin-bottom: 2px; height:" + ItemHeight.ToString(System.Globalization.CultureInfo.InvariantCulture) + "px";

        Node Suggestion(TItem item)
        {
            var content = new List<Content>
            {
                Class("dnet-autocomplete-list-item"),
                Html.OnClick(() => service?.UpdateSelectedItem(item)),
                Style(style),
            };
            if (templated)
            {
                if (ItemPrefixContent is not null) content.Add(Div(Class("dnet-autocomplete-list-item-prefix"), ItemPrefixContent.With(item)));
                content.Add(Div(Class("dnet-autocomplete-list-item-content"),
                    ChildContent is not null
                        ? ChildContent.With(item)
                        : Spread(
                            Span(Class("dnet-autocomplete-list-item-headline"), DisplayValueConverter is not null ? Text(() => DisplayValueConverter(item)) : Spread()),
                            SupportTextValueConverter is not null ? Span(Class("dnet-list-item-supporting-text"), Text(() => SupportTextValueConverter(item))) : Spread())));
                if (ItemSufixContent is not null) content.Add(Div(Class("dnet-autocomplete-list-item-sufix"), ItemSufixContent.With(item)));
            }
            else
            {
                content.Add(Span(Class("dnet-autocomplete-list-item-headline"), DisplayValueConverter is not null ? Text(() => DisplayValueConverter(item)) : Spread()));
                if (SupportTextValueConverter is not null) content.Add(Span(Class("dnet-list-item-supporting-text"), Text(() => SupportTextValueConverter(item))));
            }

            return Div(content.ToArray());
        }

        return Div(Class("dnet-autocomplete-list-wrapper"),
            Div(Class("dnet-autocomplete-list-header"),
                Div(Class("dnet-autocomplete-list-header-content"),
                    Span(Class("dnet-autocomplete-list-header-text"), Text(() => PanelLabel ?? localizer["Autocomplete.Options"]))),
                Div(Class("dnet-autocomplete-list-header-checkall"),
                    Span(Class("dnet-dialog-icon-wrapper"), Attr("role", "button"), Attr("tabindex", "0"), Attr("aria-label", () => localizer["Common.Close"]),
                        Html.OnClick(Cancel),
                        OnKeyDown(e => { if (e.Key is "Enter" or " ") Cancel(); }),
                        Span(Class("dnet-dialog-icon dnet-dialog-close-icon"), Attr("unselectable", "on"))))),
            Div(Class("dnet-autocomplete-list-form"),
                new DnetFormField
                {
                    Label = new(() => localizer["Common.Search"]), UseClearButton = true,
                    PrefixContent = new Slot(() => Span(Class("dnet-list-search-icon dnet-list-search-icon-default"), Attr("unselectable", "on"))),
                    ChildContent = new Slot(() => new DnetInputText
                    {
                        Value = search, PlaceHolder = PlaceHolder,
                        Attributes = [Attr("type", "text"), Attr("aria-label", () => localizer["Common.Search"])],
                        OnStopTyping = _ => service?.UpdateCurrentValue(search.Peek()),
                        OnClearInput = _ => service?.UpdateCurrentValue(string.Empty),
                    }.Render()),
                }),
            Div(Class("dnet-autocomplete-list-items"), Attr("tabindex", "-1"),
                Each(() => items.Value, item => (object)item!, Suggestion)),
            Div(Class("dnet-autocomplete-list-footer")));
    }
}
