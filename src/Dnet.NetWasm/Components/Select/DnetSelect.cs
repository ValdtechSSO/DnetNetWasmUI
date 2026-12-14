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
public sealed partial class DnetSelect<TItem, TValue>
{
    private Signal<TValue>? uncontrolled;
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

    private readonly Signal<List<RowNode<TItem>>> rows = new(new List<RowNode<TItem>>());
    private readonly Signal<List<RowNode<TItem>>> selectedRows = new(new List<RowNode<TItem>>());
    private readonly Signal<bool> isOpen = new(false);
    private readonly SelectService<TItem> service = new();
    private DnetLocalizer localizer = null!;
    private IOverlayService overlays = null!;
    private FormFieldContext? formField;
    private Func<string?>? themeScope;
    private OverlayReference? menu;
    private DnetSelectPanel<TItem>? panel;
    private long nextId = -1;
    private Computed<RowNode<TItem>?> selectedRow = null!;
    private Computed<string?> displayText = null!;
    private Computed<int> mode = null!;
    private Computed<IReadOnlyList<TItem>> templatedItem = null!;

    partial void OnInit()
    {
        if (ValueConverter is null && !MultiSelect)
            throw new InvalidOperationException($"{GetType()} requires a value for the 'ValueConverter' ");
        if (IsSelectedFn is null && MultiSelect)
            throw new InvalidOperationException($"{GetType()} requires a value for the 'IsSelectedFn' ");

        localizer = DnetLocalization.Resolve();
        overlays = Inject<IOverlayService>();
        formField = Use(DnetFormField.Current);
        themeScope = Use(global::Dnet.NetWasm.Components.Theme.DnetThemeScope.Current);
        var events = formField?.Events;
        if (Field is null && Value is null) uncontrolled = new Signal<TValue>(DefaultValue);

        selectedRow = new Computed<RowNode<TItem>?>(() =>
        {
            if (MultiSelect) return null;
            var value = Current();
            if (string.IsNullOrEmpty(FormatValue(value))) return null;
            var list = rows.Value;
            var comparer = EqualityComparer<TValue>.Default;
            for (var i = 0; i < list.Count; i++)
            {
                if (comparer.Equals(ValueConverter!(list[i].RowData!), value)) return list[i];
            }
            return null;
        });

        displayText = new Computed<string?>(() =>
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

            return selectedRow.Value is { RowData: { } item } ? DisplayValueConverter?.Invoke(item) : null;
        });

        mode = new Computed<int>(() =>
            MultiSelect ? (selectedRows.Value.Count > 0 ? 2 : 0) : (string.IsNullOrEmpty(displayText.Value) ? 0 : 1));

        templatedItem = new Computed<IReadOnlyList<TItem>>(() =>
            ValueDisplayContent is not null && mode.Value == 1 && selectedRow.Value is { RowData: { } item }
                ? new[] { item }
                : Array.Empty<TItem>());

        // A new Items list rebuilds the options (Dnet.Blazor compares the reference on every render).
        var itemsSeen = Items.Value;
        BuildRows(itemsSeen);
        new Effect(() =>
        {
            var next = Items.Value;
            if (ReferenceEquals(next, itemsSeen)) return;
            itemsSeen = next;
            BuildRows(next);
        });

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

        new Effect(() =>
        {
            if (Disabled.Value && isOpen.Value) Detach();
        });
        new Effect(() =>
        {
            var label = AccessibleLabel();
            if (menu?.Config is not { } config || config.AriaLabel == label) return;
            config.AriaLabel = label;
            overlays.RequestConfigurationUpdate(menu.GetOverlayReferenceId());
        });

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

            NotifyFieldChanged();
            BuildRows(next);
        });

        OnCleanup(() =>
        {
            service.OnItemSelected -= ItemSelected;
            service.OnSelectionChange -= SelectionChanged;
            if (isOpen.Peek() && menu is not null) overlays.Detach(new OverlayResult { OverlayReferenceId = menu.GetOverlayReferenceId(), CloseReason = CloseReason.Cancel });
        });
    }

    private TValue Current() => Field is { } f ? f.Value : (Value ?? uncontrolled!).Value;

    private void Write(TValue value)
    {
        if (Field is { } f) f.Value = value;
        else if (Value is not null) Value.Value = value;
        else uncontrolled!.Value = value;
    }

    private void NotifyFieldChanged()
    {
        if (Field is not { } f) return;
        f.MarkTouched();
        DnetFieldValidation.NotifyFieldChanged(f);
    }

    private void BuildRows(List<TItem>? source)
    {
        var built = new List<RowNode<TItem>>();
        var selected = new List<RowNode<TItem>>();
        foreach (var data in source ?? new List<TItem>())
        {
            var row = new RowNode<TItem> { RowNodeId = ++nextId, Index = built.Count, RowData = data, Show = true };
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

        Scheduler.Batch(() =>
        {
            rows.Value = built;
            selectedRows.Value = selected;
        });
    }

    // The selected item follows the value: chosen by the user, written from code or reset (the 6.2.1
    // rule that values set from code show like typed ones).
    private RowNode<TItem>? SelectedRow() => selectedRow.Value;

    private string? DisplayText() => displayText.Value;

    // 0: placeholder, 1: single value, 2: several values.
    private int Mode() => mode.Value;

    // The item ValueDisplayContent shows, as a list of zero or one so the template rebuilds it when it changes.
    private IReadOnlyList<TItem> TemplatedItem() => templatedItem.Value;

    private void ItemSelected(TItem item)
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

    private void SelectionChanged(List<RowNode<TItem>> selected)
    {
        Scheduler.Batch(() =>
        {
            selectedRows.Value = new List<RowNode<TItem>>(selected);
            var data = new List<TItem>();
            foreach (var row in selected) data.Add(row.RowData!);
            OnSelectionChanged?.Invoke(data);
        });
    }

    private int SelectedRowIndex()
    {
        var list = rows.Peek();
        var index = -1;
        if (MultiSelect) index = list.FindIndex(row => row.Selected);
        else if (SelectedRow() is { } selected) index = selected.Index;
        return Math.Max(0, index);
    }

    private void Attach(bool fromKeyboard)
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
            AriaLabel = AccessibleLabel(),
            AriaMultiSelectable = MultiSelect,
            PositionStrategy = PositionStrategy.FlexibleConnectedTo,
            FlexibleConnectedPositionStrategyBuilder = builder,
            MinWidth = MinWidth,
            MaxWidth = MaxWidth,
            MinHeight = MinHeight,
            MaxHeight = MaxHeight,
            MarginTop = MarginTop,
            Height = Height,
            Width = Width,
            ComponentType = global::Dnet.NetWasm.ComponentType.Select, ThemeScope = themeScope?.Invoke(),
            PanelClass = OverlayPanelClass,
        };
        var options = new DnetSelectPanel<TItem>
        {
            OpenedByKeyboard = fromKeyboard,
            CurrentRow = new(() => selectedRow.Value),
            ItemsSource = new(() => rows.Value),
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
            SelectionSource = new(() => selectedRows.Value),
            HeaderLabel = ResponsiveLabel,
            SupportTextValueConverter = SupportTextValueConverter,
            InitialItemIndex = SelectedRowIndex(),
        };
        panel = options;
        menu = overlays.Attach(_ => options.Render(), config);
        options.Reference = menu;
        menu.Close += _ => Scheduler.Batch(() =>
        {
            isOpen.Value = false;
            panel = null;
            menu = null;
        });
    }

    private string? AriaInvalid() => Field is { } f && f.ShowError ? "true" : null;

    private string? AriaBusy() => Field is { } f && DnetFieldValidation.IsValidationPending(f) ? "true" : null;

    private void Open() => Open(false);

    private void Open(bool fromKeyboard)
    {
        if (Disabled.Value || isOpen.Peek()) return;
        Scheduler.Batch(() =>
        {
            Attach(fromKeyboard);
            isOpen.Value = true;
        });
    }

    private void Detach()
    {
        if (!isOpen.Peek() || menu is null) return;
        Scheduler.Batch(() =>
        {
            isOpen.Value = false;
            overlays.Detach(new OverlayResult { OverlayReferenceId = menu.GetOverlayReferenceId(), CloseReason = CloseReason.Cancel });
        });
    }

    private string AccessibleLabel() => AriaLabel.Value ?? DisplayName ?? ResponsiveLabel.Value ?? localizer["Select.Label"];

    // NetWasm.UI's listener flags apply to every key. Tab must keep its native focus traversal.
    private string? PreventedKeys() => Disabled.Value ? null : isOpen.Value
        ? "Enter| |ArrowDown|ArrowUp|Home|End|Escape" : "Enter| |ArrowDown|ArrowUp";

    private void KeyDown(DomEvent e)
    {
        if (Disabled.Value || e.IsComposing) return;
        if (!isOpen.Peek())
        {
            if (e.Key is "ArrowDown" or "ArrowUp" || (!e.Repeat && e.Key is ("Enter" or " "))) Open(true);
            return;
        }

        if (e.Key is "Escape" or "Tab") Detach();
        else if (e.Key is "Enter" or " ")
        {
            if (!e.Repeat) panel?.ChooseActive();
        }
        else if (e.Key is "ArrowDown" or "ArrowUp" or "Home" or "End") panel?.Navigate(e.Key);
    }
}
