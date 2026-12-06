using System;
using System.Collections.Generic;
using Dnet.NetWasm.Components.Checkbox;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Services;
using Dnet.NetWasm.Components.Select.Infrastructure.Services;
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
public sealed class DnetSelectPanel<TItem> : Component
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

    /// <inheritdoc />
    protected override Node Build()
    {
        var localizer = DnetLocalization.Resolve();
        var overlays = Inject<IOverlayService>();
        var reference = Reference ?? Use(Overlay.DnetOverlay.CurrentReference);
        var items = Items ?? new List<RowNode<TItem>>();
        var selected = SelectedRowNodes ?? new List<RowNode<TItem>>();
        var rowStates = new Dictionary<RowNode<TItem>, Signal<bool>>();

        void Cancel()
        {
            if (reference is not null) overlays.Detach(new OverlayResult { OverlayReferenceId = reference.GetOverlayReferenceId() });
        }

        void CheckboxClicked(RowNode<TItem> row)
        {
            row.Selected = !row.Selected;
            if (row.Selected) selected.Add(row);
            else selected.Remove(row);
            if (rowStates.TryGetValue(row, out var state)) state.Value = row.Selected;
            SelectService?.UpdateSelectedItems(selected);
        }

        void SelectItem(RowNode<TItem> row)
        {
            if (MultiSelect)
            {
                CheckboxClicked(row);
                return;
            }

            SelectService?.UpdateSelectedItem(row.RowData!);
        }

        Node Checkbox(RowNode<TItem> row, string wrapperClass)
        {
            var state = rowStates[row] = new Signal<bool>(row.Selected);
            // The checkbox toggles through its own change; its click must not also reach the option, which
            // toggles too (both handlers toggle in Dnet.Blazor's code; no sample uses a multi-select select).
            return Div(Class(wrapperClass), On("click", _ => { }, ListenerFlags.StopPropagation),
                new DnetInputCheckbox { Value = state, ValueChanged = _ => CheckboxClicked(row), Attributes = [Class("dnet-m-r-5")] });
        }

        var templated = ItemPrefixContent is not null || ItemSufixContent is not null || ChildContent is not null;
        var height = ItemHeight.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Element? initialItem = null;

        Node Option(RowNode<TItem> row, int index)
        {
            var data = row.RowData;
            var content = new List<Content>
            {
                Class("dnet-select-list-item"),
                Html.OnClick(() => SelectItem(row)),
                Style("margin-bottom: 2px; height:" + height + "px"),
            };
            if (MultiSelect) content.Add(Checkbox(row, templated ? "dnet-autoc-prefix-content" : "dnet-select-list-item-prefix"));
            if (templated && ItemPrefixContent is not null && data is not null)
                content.Add(Div(Class("dnet-select-list-item-prefix"), ItemPrefixContent.With(data)));
            content.Add(Div(Class("dnet-select-list-item-content"),
                templated && ChildContent is not null && data is not null
                    ? ChildContent.With(data)
                    : Spread(
                        Span(Class("dnet-select-list-item-headline"), DisplayValueConverter is not null && data is not null ? Text(() => DisplayValueConverter(data)) : Spread()),
                        SupportTextValueConverter is not null && data is not null
                            ? Span(Class("dnet-list-item-supporting-text"), Text(() => SupportTextValueConverter(data)))
                            : Spread())));
            if (templated && ItemSufixContent is not null && data is not null)
                content.Add(Div(Class("dnet-select-list-item-sufix"), ItemSufixContent.With(data)));
            var element = Div(content.ToArray());
            if (index == InitialItemIndex) initialItem = element;
            return element;
        }

        var options = new List<Content>();
        for (var i = 0; i < items.Count; i++) options.Add(Option(items[i], i));
        var list = Div(Class("dnet-select-list-items"), Attr("tabindex", "-1"), Spread(options.ToArray()));

        // Scroll the selection into view once the list has its final size (the pane is placed after it renders).
        if (InitialItemIndex > 0 && initialItem is not null)
        {
            var target = initialItem;
            var attempts = 0;
            OnResize(list, _ =>
            {
                if (attempts++ < 3) target.ScrollIntoView("nearest");
            });
        }

        return Div(Class("dnet-select-list-wrapper"),
            Div(Class("dnet-select-list-header"),
                Div(Class("dnet-select-list-header-content"),
                    Span(Class("dnet-select-list-header-text"), Text(() => Label ?? localizer["Select.Options"]))),
                Div(Class("dnet-select-list-header-checkall"),
                    Span(Class("dnet-dialog-icon-wrapper"), Attr("role", "button"), Attr("tabindex", "0"),
                        Attr("aria-label", () => localizer["Common.Close"]),
                        Html.OnClick(Cancel),
                        OnKeyDown(e => { if (e.Key is "Enter" or " ") Cancel(); }),
                        Span(Class("dnet-dialog-icon dnet-dialog-close-icon"), Attr("unselectable", "on"))))),
            list,
            Div(Class("dnet-select-list-footer")));
    }
}
