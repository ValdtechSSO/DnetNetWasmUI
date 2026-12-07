# Dnet.NetWasm.Components.Autocomplete

Assembly `Dnet.NetWasm`. [Index](../README.md)

## DnetAutocomplete<TItem, TValue>

```csharp
public sealed class DnetAutocomplete<TItem, TValue> : Component
```

A text input that suggests items as the user types, in a panel anchored to the field. Port of `DnetAutocomplete<TItem, TValue>`.

- `public DnetAutocomplete()`
- `public Prop<string> AriaLabel { get; set; }`: The input's `aria-label` (Dnet.Blazor reads it from the caller's attributes).
- `public int DebounceTime { get; set; }`: Pause after a keystroke before filtering.
- `public TValue DefaultValue { get; set; }`: Initial value when neither `DnetAutocomplete.Value` nor `DnetAutocomplete.Field` is set.
- `public Prop<bool> Disabled { get; set; }`: Disables the input.
- `public string DisplayName { get; set; }`: The accessible name when no `DnetAutocomplete.AriaLabel` is given.
- `public Func<TItem, string> DisplayValueConverter { get; set; }`: The text of a suggestion.
- `public bool EnableServerSide { get; set; }`: The caller filters (on `DnetAutocomplete.OnStopTyping`) and supplies suggestions with `DnetAutocomplete.UpdateData`.
- `public Field<TValue> Field { get; set; }`: The form field the autocomplete edits and validates.
- `public CustomFilter<TItem> FilterBy { get; set; }`: Filter of the suggestions. Required unless `DnetAutocomplete.EnableServerSide`.
- `public Slot<TItem> FooterContent { get; set; }`: Kept for compatibility (see `DnetAutocompletePanel.FooterContent`).
- `public string Height { get; set; }`: Panel height.
- `public bool InputTextToUpper { get; set; }`: Kept for compatibility.
- `public bool IsRequired { get; set; }`: Kept for compatibility.
- `public bool ItemAutoSelection { get; set; }`: Kept for compatibility.
- `public Slot<TItem> ItemChildContent { get; set; }`: Replaces a suggestion's text.
- `public int ItemHeight { get; set; }`: Height of each suggestion, in pixels.
- `public Slot<TItem> ItemPrefixContent { get; set; }`: Content before a suggestion's text.
- `public Slot<TItem> ItemSufixContent { get; set; }`: Content after a suggestion's text.
- `public Prop<List<TItem>> Items { get; set; }`: The items. A new list resets the suggestions, as Dnet.Blazor does when the reference changes.
- `public string MarginTop { get; set; }`: Space between the field and the panel.
- `public string MaxHeight { get; set; }`: Panel maximum height.
- `public string MaxWidth { get; set; }`: Panel maximum width.
- `public string MinHeight { get; set; }`: Panel minimum height.
- `public string MinWidth { get; set; }`: Panel minimum width.
- `public Action<bool> OnClearInput { get; set; }`: Raised when the field's clear button empties the input.
- `public Action<string> OnFocus { get; set; }`: Raised with the text when the input gets the focus.
- `public Action<string> OnFocusin { get; set; }`: Raised with the text when the panel opens.
- `public Action<TItem> OnItemSelected { get; set; }`: Raised with the chosen suggestion, or the default when the text matches none.
- `public Action<string> OnStopTyping { get; set; }`: Raised with the text after a pause (server-side search).
- `public string OrderBy { get; set; }`: Kept for compatibility.
- `public bool OrderStartingBySearchedString { get; set; }`: Within each group, items whose first sort key starts with the text come first.
- `public string OverlayPanelClass { get; set; }`: Extra class for the overlay pane.
- `public int OverscanCount { get; set; }`: Suggestions rendered beyond each edge of the visible ones in the panel (the virtualization's overscan).
- `public string PanelLabel { get; set; }`: The panel's header; defaults to the localized "Options".
- `public Prop<string> PlaceHolder { get; set; }`: Placeholder text.
- `public CustomSort<TItem> SortBy { get; set; }`: Sort of the suggestions. Required unless `DnetAutocomplete.EnableServerSide`.
- `public Signal<TValue> Value { get; set; }`: Controlled value. Ignored when `DnetAutocomplete.Field` is set.
- `public Action<TValue> ValueChanged { get; set; }`: Raised when the user types or chooses a suggestion.
- `public Func<TItem, TValue> ValueConverter { get; set; }`: The value a suggestion stands for.
- `public string Width { get; set; }`: Panel width (defaults to the field's).
- `public void UpdateData(List<TItem> items)`: Replaces the items (server-side search), as Dnet.Blazor's `UpdateData`.

## DnetAutocompletePanel<TItem>

```csharp
public sealed class DnetAutocompletePanel<TItem> : Component
```

The suggestion list a `DnetAutocomplete` opens: header, a search field that edits the autocomplete's text, and the suggestions. Port of `DnetAutocompletePanel`.

- `public DnetAutocompletePanel()`
- `public AutoCompleteListService<TItem> AutoCompleteListService { get; set; }`: Channel to the autocomplete (new lists, chosen items, text typed in the search field).
- `public Slot<TItem> ChildContent { get; set; }`: Replaces a suggestion's text.
- `public int ContainerHeight { get; set; }`: Kept for compatibility.
- `public string CurrentValue { get; set; }`: The autocomplete's text when the panel opens (the search field starts with it).
- `public Func<TItem, string> DisplayValueConverter { get; set; }`: The suggestion's headline.
- `public Slot<TItem> FooterContent { get; set; }`: Kept for compatibility (Dnet.Blazor 6.2.1 renders the fragment object, not content, so nothing is rendered).
- `public int ItemHeight { get; set; }`: Height of each suggestion, in pixels.
- `public Slot<TItem> ItemPrefixContent { get; set; }`: Content before a suggestion's text.
- `public Slot<TItem> ItemSufixContent { get; set; }`: Content after a suggestion's text.
- `public List<TItem> Items { get; set; }`: The suggestions shown when the panel opens.
- `public int OverscanCount { get; set; }`: Suggestions rendered beyond each edge of the visible ones (the virtualization's overscan).
- `public string PanelLabel { get; set; }`: The header text; defaults to the localized "Options".
- `public string PlaceHolder { get; set; }`: Placeholder of the search field.
- `public OverlayReference Reference { get; set; }`: The overlay showing the panel.
- `public Func<TItem, string> SupportTextValueConverter { get; set; }`: The suggestion's supporting text.

## DnetAutocompletePanelItem<TItem>

```csharp
public sealed class DnetAutocompletePanelItem<TItem> : Component
```

One suggestion of a `DnetAutocompletePanel`: a row of its `DnetVirtualize`, whose rows are nodes. Part of the panel; Dnet.Blazor writes this markup inline in the panel's Virtualize.

- `public DnetAutocompletePanelItem()`
- `public TItem Item { get; set; }`: The suggestion.
- `public DnetAutocompletePanel<TItem> Panel { get; set; }`: The panel the suggestion belongs to.
