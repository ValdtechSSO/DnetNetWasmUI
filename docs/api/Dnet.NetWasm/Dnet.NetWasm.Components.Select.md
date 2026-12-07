# Dnet.NetWasm.Components.Select

Assembly `Dnet.NetWasm`. [Index](../README.md)

## DnetSelect<TItem, TValue>

```csharp
public sealed class DnetSelect<TItem, TValue> : Component
```

A combobox that opens its options in a panel anchored to the field. Port of `DnetSelect<TItem, TValue>`.

- `public DnetSelect()`
- `public Prop<string> AriaLabel { get; set; }`: The combobox's `aria-label` (Dnet.Blazor reads it from the caller's attributes).
- `public string BorderRadius { get; set; }`: Kept for compatibility.
- `public bool ConfirmButtons { get; set; }`: Kept for compatibility.
- `public TValue DefaultValue { get; set; }`: Initial value when neither `DnetSelect.Value` nor `DnetSelect.Field` is set.
- `public Prop<bool> Disabled { get; set; }`: Disables the select.
- `public bool DisabledClearButton { get; set; }`: Kept for compatibility (Dnet.Blazor 6.2.1 builds a clear button it never renders).
- `public string DisplayName { get; set; }`: The accessible name when no `DnetSelect.AriaLabel` is given (Dnet.Blazor also reads the model's display name).
- `public Func<TItem, string> DisplayValueConverter { get; set; }`: The text shown for an item.
- `public Field<TValue> Field { get; set; }`: The form field the select edits and validates.
- `public string Height { get; set; }`: Panel height.
- `public string Hint { get; set; }`: Kept for compatibility.
- `public bool InputTextToUpper { get; set; }`: Kept for compatibility.
- `public bool IsRequired { get; set; }`: Kept for compatibility.
- `public Func<TItem, TItem, bool> IsSelectedFn { get; set; }`: Whether an item of `DnetSelect.SelectedItems` matches an option. Required with `DnetSelect.MultiSelect`.
- `public bool ItemAutoSelection { get; set; }`: Kept for compatibility.
- `public Slot<TItem> ItemChildContent { get; set; }`: Replaces an option's text.
- `public int ItemHeight { get; set; }`: Height of each option, in pixels.
- `public Slot<TItem> ItemPrefixContent { get; set; }`: Content before an option's text.
- `public Slot<TItem> ItemSufixContent { get; set; }`: Content after an option's text.
- `public Prop<List<TItem>> Items { get; set; }`: The options. A new list rebuilds them, as Dnet.Blazor does when the reference changes.
- `public string MarginTop { get; set; }`: Space between the field and the panel.
- `public string MaxHeight { get; set; }`: Panel maximum height.
- `public string MaxWidth { get; set; }`: Panel maximum width.
- `public string MinHeight { get; set; }`: Panel minimum height.
- `public string MinWidth { get; set; }`: Panel minimum width.
- `public bool MultiSelect { get; set; }`: Several options can be selected; the field shows them separated by commas.
- `public Action<TItem> OnItemSelected { get; set; }`: Raised with the chosen item.
- `public Action<List<TItem>> OnSelectionChanged { get; set; }`: Raised with the selected items (multi-select).
- `public string OverlayPanelClass { get; set; }`: Extra class for the overlay pane.
- `public Prop<string> PlaceHolder { get; set; }`: Text shown while nothing is selected.
- `public Prop<string> ResponsiveLabel { get; set; }`: The panel's header (and the accessible name fallback).
- `public List<TItem> SelectedItems { get; set; }`: Initially selected items (multi-select).
- `public Func<TItem, string> SupportTextValueConverter { get; set; }`: The supporting text of an option.
- `public Signal<TValue> Value { get; set; }`: Controlled value. Ignored when `DnetSelect.Field` is set.
- `public Action<TValue> ValueChanged { get; set; }`: Raised when the user chooses an option.
- `public Func<TItem, TValue> ValueConverter { get; set; }`: The value an item stands for. Required unless `DnetSelect.MultiSelect`.
- `public Slot<TItem> ValueDisplayContent { get; set; }`: Replaces the selected value's text.
- `public string Width { get; set; }`: Panel width.
- `public void RefreshData(List<TItem> items)`: Replaces the options, clears a single selection and marks the field changed, as Dnet.Blazor's `RefreshData` (dependent selects).

## DnetSelectPanel<TItem>

```csharp
public sealed class DnetSelectPanel<TItem> : Component
```

The option list a `DnetSelect` opens in an overlay. Port of `DnetSelectPanel`.

- `public DnetSelectPanel()`
- `public string BorderRadius { get; set; }`: Kept for compatibility.
- `public Slot<TItem> ChildContent { get; set; }`: Replaces the option's text.
- `public bool ConfirmButtons { get; set; }`: Kept for compatibility (not rendered by Dnet.Blazor 6.2.1).
- `public int ContainerHeight { get; set; }`: Kept for compatibility.
- `public Func<TItem, string> DisplayValueConverter { get; set; }`: The option's headline.
- `public string Height { get; set; }`: Kept for compatibility (the overlay pane carries the size).
- `public int InitialItemIndex { get; set; }`: The option scrolled into view when the panel opens.
- `public int ItemHeight { get; set; }`: Height of each option, in pixels.
- `public Slot<TItem> ItemPrefixContent { get; set; }`: Content before the option's text.
- `public Slot<TItem> ItemSufixContent { get; set; }`: Content after the option's text.
- `public List<RowNode<TItem>> Items { get; set; }`: The options.
- `public string Label { get; set; }`: The header text; defaults to the localized "Options".
- `public string MaxHeight { get; set; }`: Kept for compatibility.
- `public string MaxWidth { get; set; }`: Kept for compatibility.
- `public string MinHeight { get; set; }`: Kept for compatibility.
- `public string MinWidth { get; set; }`: Kept for compatibility.
- `public bool MultiSelect { get; set; }`: Shows a checkbox per option and toggles instead of choosing.
- `public OverlayReference Reference { get; set; }`: The overlay showing the panel.
- `public SelectService<TItem> SelectService { get; set; }`: Where the panel reports choices.
- `public List<RowNode<TItem>> SelectedRowNodes { get; set; }`: The selected options (multi-select).
- `public Func<TItem, string> SupportTextValueConverter { get; set; }`: The option's supporting text.
- `public string Width { get; set; }`: Kept for compatibility (the overlay pane carries the size).

## DnetSelectPanelItem<TItem>

```csharp
public sealed class DnetSelectPanelItem<TItem> : Component
```

One option of a `DnetSelectPanel`: a row of its `DnetVirtualize`, whose rows are nodes. Part of the panel; Dnet.Blazor writes this markup inline in the panel's Virtualize.

- `public DnetSelectPanelItem()`
- `public DnetSelectPanel<TItem> Panel { get; set; }`: The panel the option belongs to.
- `public RowNode<TItem> Row { get; set; }`: The option.

## RowNode<TItem>

```csharp
public class RowNode<TItem>
```

An option of a `DnetSelect` and its selection state.

- `public RowNode()`
- `public TItem RowData { get; set; }`: The item.
- `public long RowNodeId { get; set; }`: Identifier of the option within its select.
- `public bool Selectable { get; set; }`: Whether the option can be selected.
- `public bool Selected { get; set; }`: Whether the option is selected (multi-select). Ignored while not `RowNode.Selectable`.
- `public bool Show { get; set; }`: Whether the option is shown.
