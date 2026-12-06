using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Dnet.NetWasm.Components.Form;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Enums;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Services;
using Dnet.NetWasm.Components.Select.Infrastructure.Services;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using NetWasm.UI.Forms;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Select;

/// <summary>
/// A combobox that opens its options in a panel anchored to the field. Port of <c>DnetSelect&lt;TItem, TValue&gt;</c>.
/// </summary>
/// <remarks>
/// Bind it like the form inputs (ADR-0009): a NetWasm.UI <see cref="Field{T}"/>, or
/// <see cref="Value"/>/<see cref="DefaultValue"/>/<see cref="ValueChanged"/>. <see cref="ValueConverter"/> is a
/// function instead of an expression: the selected item is the first whose converted value equals the bound
/// value (Dnet.Blazor finds it by reflection on the expression's property).
/// </remarks>
public sealed class DnetSelect<TItem, TValue> : Component
{
    private Signal<TValue>? uncontrolled;
    private Signal<List<TItem>>? currentItems;
    private Action<List<TItem>>? refresh;

    /// <summary>Controlled value. Ignored when <see cref="Field"/> is set.</summary>
    public Signal<TValue>? Value { get; set; }

    /// <summary>Initial value when neither <see cref="Value"/> nor <see cref="Field"/> is set.</summary>
    public TValue DefaultValue { get; set; } = default!;

    /// <summary>Raised when the user chooses an option.</summary>
    public Action<TValue>? ValueChanged { get; set; }

    /// <summary>The form field the select edits and validates.</summary>
    public Field<TValue>? Field { get; set; }

    /// <summary>The accessible name when no <see cref="AriaLabel"/> is given (Dnet.Blazor also reads the model's display name).</summary>
    public string? DisplayName { get; set; }

    /// <summary>The combobox's <c>aria-label</c> (Dnet.Blazor reads it from the caller's attributes).</summary>
    public Prop<string?> AriaLabel { get; set; } = (string?)null;

    /// <summary>Raised with the chosen item.</summary>
    public Action<TItem>? OnItemSelected { get; set; }

    /// <summary>Raised with the selected items (multi-select).</summary>
    public Action<List<TItem>>? OnSelectionChanged { get; set; }

    /// <summary>The text shown for an item.</summary>
    public Func<TItem, string>? DisplayValueConverter { get; set; }

    /// <summary>The supporting text of an option.</summary>
    public Func<TItem, string>? SupportTextValueConverter { get; set; }

    /// <summary>The value an item stands for. Required unless <see cref="MultiSelect"/>.</summary>
    public Func<TItem, TValue>? ValueConverter { get; set; }

    /// <summary>Whether an item of <see cref="SelectedItems"/> matches an option. Required with <see cref="MultiSelect"/>.</summary>
    public Func<TItem, TItem, bool>? IsSelectedFn { get; set; }

    /// <summary>Content before an option's text.</summary>
    public Slot<TItem>? ItemPrefixContent { get; set; }

    /// <summary>Content after an option's text.</summary>
    public Slot<TItem>? ItemSufixContent { get; set; }

    /// <summary>Replaces an option's text.</summary>
    public Slot<TItem>? ItemChildContent { get; set; }

    /// <summary>Replaces the selected value's text.</summary>
    public Slot<TItem>? ValueDisplayContent { get; set; }

    /// <summary>The options. A new list rebuilds them, as Dnet.Blazor does when the reference changes.</summary>
    public Prop<List<TItem>> Items { get; set; } = new List<TItem>();

    /// <summary>Initially selected items (multi-select).</summary>
    public List<TItem> SelectedItems { get; set; } = new();

    /// <summary>Panel width.</summary>
    public string? Width { get; set; } = "300px";

    /// <summary>Panel height.</summary>
    public string? Height { get; set; } = "300px";

    /// <summary>Panel minimum width.</summary>
    public string? MinWidth { get; set; }

    /// <summary>Panel minimum height.</summary>
    public string? MinHeight { get; set; }

    /// <summary>Panel maximum width.</summary>
    public string? MaxWidth { get; set; }

    /// <summary>Panel maximum height.</summary>
    public string? MaxHeight { get; set; }

    /// <summary>Height of each option, in pixels.</summary>
    public int ItemHeight { get; set; } = 40;

    /// <summary>Kept for compatibility.</summary>
    public string BorderRadius { get; set; } = "5px";

    /// <summary>Space between the field and the panel.</summary>
    public string MarginTop { get; set; } = "5px";

    /// <summary>Kept for compatibility.</summary>
    public bool InputTextToUpper { get; set; }

    /// <summary>Kept for compatibility.</summary>
    public bool ItemAutoSelection { get; set; }

    /// <summary>Disables the select.</summary>
    public Prop<bool> Disabled { get; set; } = false;

    /// <summary>Kept for compatibility.</summary>
    public string? Hint { get; set; }

    /// <summary>Kept for compatibility (Dnet.Blazor 6.2.1 builds a clear button it never renders).</summary>
    public bool DisabledClearButton { get; set; }

    /// <summary>Several options can be selected; the field shows them separated by commas.</summary>
    public bool MultiSelect { get; set; }

    /// <summary>Kept for compatibility.</summary>
    public bool ConfirmButtons { get; set; }

    /// <summary>Kept for compatibility.</summary>
    public bool IsRequired { get; set; }

    /// <summary>Text shown while nothing is selected.</summary>
    public Prop<string?> PlaceHolder { get; set; } = (string?)null;

    /// <summary>The panel's header (and the accessible name fallback).</summary>
    public Prop<string?> ResponsiveLabel { get; set; } = (string?)null;

    /// <summary>Extra class for the overlay pane.</summary>
    public string? OverlayPanelClass { get; set; }

    /// <summary>
    /// Replaces the options, clears a single selection and marks the field changed, as Dnet.Blazor's
    /// <c>RefreshData</c> (dependent selects).
    /// </summary>
    public void RefreshData(List<TItem> items) => refresh?.Invoke(items);

    private static string? FormatValue(TValue value)
    {
        var c = CultureInfo.InvariantCulture;
        return value switch
        {
            null => null,
            string s => s,
            int v => v.ToString(c),
            long v => v.ToString(c),
            short v => v.ToString(c),
            float v => v.ToString(c),
            double v => v.ToString(c),
            decimal v => v.ToString(c),
            uint v => v.ToString(c),
            ushort v => v.ToString(c),
            ulong v => v.ToString(c),
            _ => value.ToString(),
        };
    }

    /// <inheritdoc />
    protected override Node Build()
    {
        if (ValueConverter is null && !MultiSelect)
            throw new InvalidOperationException($"{GetType()} requires a value for the 'ValueConverter' ");
        if (IsSelectedFn is null && MultiSelect)
            throw new InvalidOperationException($"{GetType()} requires a value for the 'IsSelectedFn' ");

        var localizer = DnetLocalization.Resolve();
        var overlays = Inject<IOverlayService>();
        var formField = Use(DnetFormField.Current);
        var events = formField?.Events;
        if (Field is null && Value is null) uncontrolled = new Signal<TValue>(DefaultValue);
        var items = currentItems = new Signal<List<TItem>>(Items.Value ?? new List<TItem>());
        var rows = new Signal<List<RowNode<TItem>>>(new List<RowNode<TItem>>());
        var selectedRows = new Signal<List<RowNode<TItem>>>(new List<RowNode<TItem>>());
        var isOpen = new Signal<bool>(false);
        var service = new SelectService<TItem>();
        OverlayReference? menu = null;
        long nextId = -1;

        TValue Current() => Field is { } f ? f.Value : (Value ?? uncontrolled!).Value;

        void Write(TValue value)
        {
            if (Field is { } f) f.Value = value;
            else if (Value is not null) Value.Value = value;
            else uncontrolled!.Value = value;
        }

        void NotifyFieldChanged()
        {
            if (Field is not { } f) return;
            f.MarkTouched();
            DnetFieldValidation.NotifyFieldChanged(f);
        }

        void BuildRows(List<TItem> source)
        {
            var built = new List<RowNode<TItem>>();
            var selected = new List<RowNode<TItem>>();
            foreach (var data in source)
            {
                var row = new RowNode<TItem> { RowNodeId = ++nextId, RowData = data, Show = true };
                if (MultiSelect)
                {
                    foreach (var candidate in SelectedItems)
                    {
                        if (!IsSelectedFn!(candidate, data)) continue;
                        row.Selected = true;
                        selected.Add(row);
                        break;
                    }
                }

                built.Add(row);
            }

            rows.Value = built;
            selectedRows.Value = selected;
        }

        // A new Items list rebuilds the options (Dnet.Blazor compares the reference on every render).
        var itemsSeen = Items.Value;
        BuildRows(items.Peek());
        new Effect(() =>
        {
            var next = Items.Value;
            if (ReferenceEquals(next, itemsSeen)) return;
            itemsSeen = next;
            items.Value = next ?? new List<TItem>();
            BuildRows(items.Value);
        });

        // The selected item follows the value: chosen by the user, written from code or reset (the 6.2.1
        // rule that values set from code show like typed ones).
        TItem? SelectedItem()
        {
            if (MultiSelect) return default;
            var value = Current();
            if (string.IsNullOrEmpty(FormatValue(value))) return default;
            foreach (var item in items.Value)
            {
                if (EqualityComparer<TValue>.Default.Equals(ValueConverter!(item), value)) return item;
            }

            return default;
        }

        string? DisplayText()
        {
            if (MultiSelect)
            {
                var sb = new StringBuilder();
                foreach (var row in selectedRows.Value)
                {
                    if (DisplayValueConverter is null || row.RowData is null) continue;
                    if (sb.Length > 0) sb.Append(", ");
                    sb.Append(DisplayValueConverter(row.RowData));
                }

                return sb.ToString();
            }

            var selected = SelectedItem();
            return selected is null ? null : DisplayValueConverter?.Invoke(selected) ?? string.Empty;
        }

        // The field's label rises while something is selected.
        if (events is not null)
        {
            new Effect(() => events.RaiseFocus(MultiSelect ? selectedRows.Value.Count > 0 : !string.IsNullOrEmpty(FormatValue(Current()))));
            events.RaiseDisabledEvent(Disabled.Value);
            var disabledSeen = Disabled.Value;
            new Effect(() =>
            {
                var disabled = Disabled.Value;
                if (disabled == disabledSeen) return;
                disabledSeen = disabled;
                events.RaiseDisabledEvent(disabled);
            });
            if (Field is { } bound)
            {
                new Effect(() => events.RaiseError(bound.Error is not null && bound.Touched));
                var reported = FieldValidationState.None;
                new Effect(() =>
                {
                    var state = DnetFieldValidation.GetState(bound);
                    if (state == reported) return;
                    reported = state;
                    events.RaiseValidationState(state);
                });
            }
        }

        void ItemSelected(TItem item)
        {
            Scheduler.Batch(() =>
            {
                if (ValueConverter is not null)
                {
                    var value = ValueConverter(item);
                    Write(value);
                    ValueChanged?.Invoke(value);
                }

                OnItemSelected?.Invoke(item);
                NotifyFieldChanged();
                Detach();
            });
        }

        void SelectionChanged(List<RowNode<TItem>> selected)
        {
            Scheduler.Batch(() =>
            {
                selectedRows.Value = new List<RowNode<TItem>>(selected);
                var data = new List<TItem>();
                foreach (var row in selected) data.Add(row.RowData!);
                OnSelectionChanged?.Invoke(data);
            });
        }

        service.OnItemSelected += ItemSelected;
        service.OnSelectionChange += SelectionChanged;

        refresh = next => Scheduler.Batch(() =>
        {
            if (!MultiSelect)
            {
                var previous = Current();
                Write(default!);
                if (!EqualityComparer<TValue>.Default.Equals(previous, default!)) ValueChanged?.Invoke(default!);
            }

            items.Value = next ?? new List<TItem>();
            NotifyFieldChanged();
            BuildRows(items.Value);
        });

        Element trigger = null!;

        int SelectedRowIndex()
        {
            var list = rows.Peek();
            var index = -1;
            if (MultiSelect) index = list.FindIndex(row => row.Selected);
            else if (SelectedItem() is { } selected) index = list.FindIndex(row => EqualityComparer<TItem?>.Default.Equals(row.RowData, selected));
            return Math.Max(0, index);
        }

        void Attach()
        {
            var positions = new List<ConnectedPosition>
            {
                new() { OriginX = HorizontalConnectionPos.Start, OriginY = VerticalConnectionPos.Bottom, OverlayX = HorizontalConnectionPos.Start, OverlayY = VerticalConnectionPos.Top },
                new() { OriginX = HorizontalConnectionPos.Start, OriginY = VerticalConnectionPos.Top, OverlayX = HorizontalConnectionPos.Start, OverlayY = VerticalConnectionPos.Bottom },
                new() { OriginX = HorizontalConnectionPos.End, OriginY = VerticalConnectionPos.Bottom, OverlayX = HorizontalConnectionPos.End, OverlayY = VerticalConnectionPos.Top },
                new() { OriginX = HorizontalConnectionPos.End, OriginY = VerticalConnectionPos.Top, OverlayX = HorizontalConnectionPos.End, OverlayY = VerticalConnectionPos.Bottom },
            };
            var builder = new FlexibleConnectedPositionStrategyBuilder()
                .WithLockedPosition()
                .WithViewportMargin(8)
                .SetOrigin(formField?.ControlContainer ?? trigger)
                .WithFlexibleDimensions(false)
                .WithPositions(positions);
            var config = new OverlayConfig
            {
                HasBackdrop = true,
                HasTransparentBackdrop = true,
                CloseOnEscape = true,
                ScrollStrategy = OverlayScrollStrategy.Reposition,
                Role = "listbox",
                PositionStrategy = PositionStrategy.FlexibleConnectedTo,
                FlexibleConnectedPositionStrategyBuilder = builder,
                MinWidth = MinWidth,
                MaxWidth = MaxWidth,
                MinHeight = MinHeight,
                MaxHeight = MaxHeight,
                MarginTop = MarginTop,
                Height = Height,
                Width = Width,
                ComponentType = global::Dnet.NetWasm.ComponentType.Select,
                PanelClass = OverlayPanelClass,
            };
            var initialItemIndex = SelectedRowIndex();
            var label = ResponsiveLabel.Value;
            menu = overlays.Attach(r => new DnetSelectPanel<TItem>
            {
                Reference = r,
                Items = rows.Peek(),
                Width = Width ?? "100%",
                Height = Height ?? "200px",
                MinWidth = MinWidth,
                MaxWidth = MaxWidth,
                MinHeight = MinHeight,
                MaxHeight = MaxHeight,
                ItemHeight = ItemHeight,
                BorderRadius = BorderRadius,
                SelectService = service,
                DisplayValueConverter = DisplayValueConverter,
                ItemPrefixContent = ItemPrefixContent,
                ItemSufixContent = ItemSufixContent,
                ChildContent = ItemChildContent,
                MultiSelect = MultiSelect,
                SelectedRowNodes = selectedRows.Peek(),
                Label = label,
                SupportTextValueConverter = SupportTextValueConverter,
                InitialItemIndex = initialItemIndex,
            }.Render(), config);
            menu.Close += _ => Scheduler.Batch(() => isOpen.Value = false);
        }

        void Open()
        {
            if (Disabled.Value || isOpen.Peek()) return;
            Attach();
            isOpen.Value = true;
        }

        void Detach()
        {
            if (!isOpen.Peek() || menu is null) return;
            isOpen.Value = false;
            overlays.Detach(new OverlayResult { OverlayReferenceId = menu.GetOverlayReferenceId(), CloseReason = CloseReason.Cancel });
        }

        OnCleanup(() =>
        {
            service.OnItemSelected -= ItemSelected;
            service.OnSelectionChange -= SelectionChanged;
            if (isOpen.Peek() && menu is not null) overlays.Detach(new OverlayResult { OverlayReferenceId = menu.GetOverlayReferenceId(), CloseReason = CloseReason.Cancel });
        });

        // 0: placeholder, 1: single value, 2: several values. The branch re-renders when it, or the item shown
        // through ValueDisplayContent, changes.
        int Mode() => MultiSelect ? (selectedRows.Value.Count > 0 ? 2 : 0) : (string.IsNullOrEmpty(DisplayText()) ? 0 : 1);

        (int Mode, object? Item) ValueKey()
        {
            var mode = Mode();
            return (mode, mode == 1 && ValueDisplayContent is not null ? SelectedItem() : null);
        }

        Node ValueNode((int Mode, object? Item) key) => key.Mode switch
        {
            1 when ValueDisplayContent is not null && key.Item is TItem item => Div(Class("dnet-select-list-item-prefix"), ValueDisplayContent.With(item)),
            1 => Span(Class("dnet-plain-select-value-text"), Span(Text(() => DisplayText() ?? string.Empty))),
            2 => Div(Class("dnet-select-multi-value-wrapper"), Span(Class("dnet-select-multi-value"), Text(() => DisplayText() ?? string.Empty))),
            _ => Span(Class("dnet-plain-select-value-text"), Span(Text(() => PlaceHolder.Value ?? string.Empty))),
        };

        trigger = Div(Class("dnet-plain-select-trigger"),
            Div(Class("dnet-plain-select-value"), Each(() => new[] { ValueKey() }, key => key, ValueNode)),
            Div(Class("dnet-plain-select-arrow-wrapper"), Div(Class("dnet-plain-select-arrow"))));

        return Div(Class("dnet-plain-select"),
            Attr("role", "combobox"),
            Attr("aria-label", () => AriaLabel.Value ?? DisplayName ?? ResponsiveLabel.Value ?? localizer["Select.Label"]),
            Attr("tabindex", () => Disabled.Value ? "-1" : "0"),
            Attr("aria-haspopup", "listbox"),
            Attr("aria-expanded", () => isOpen.Value ? "true" : "false"),
            Attr("aria-disabled", () => Disabled.Value ? "true" : "false"),
            Html.OnClick(Open),
            OnKeyDown(e =>
            {
                if (e.Key is "Enter" or " " or "ArrowDown") Open();
                else if (e.Key == "Escape") Detach();
            }),
            trigger);
    }
}
