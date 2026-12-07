# Dnet.NetWasm.Components.PillTabs

Assembly `Dnet.NetWasm`. [Index](../README.md)

## DnetPillTabItem<TValue>

```csharp
public sealed record DnetPillTabItem<TValue>
```

Describes a pill tab with a stable value, a label and an optional count.

- `public DnetPillTabItem(TValue Value, string Label, int? Count = null, bool Disabled = false)`: Describes a pill tab with a stable value, a label and an optional count.
- `public int? Count { get; init; }`: The optional count; zero is displayed.
- `public bool Disabled { get; init; }`: Whether the tab can be selected.
- `public string Label { get; init; }`: The text displayed in the tab.
- `public TValue Value { get; init; }`: The unique value used for selection.

## DnetPillTabs<TValue>

```csharp
public sealed class DnetPillTabs<TValue> : Component
```

Rounded tabs with optional counters: a tab list with panels when `DnetPillTabs.ChildContent` is set, a group of toggle buttons otherwise. Port of Dnet.Blazor's `DnetPillTabs<TValue>`. Arrow, Home and End keys and keeping the selection in view come from the vendored `<dnet-pill-tabs-viewport>` element; load `_content/Dnet.NetWasm/assets/dnet.mjs`.

- `public DnetPillTabs()`
- `public Prop<string> AriaLabel { get; set; }`: The accessible name of the list. Defaults to the localized "Tabs".
- `public Slot<DnetPillTabItem<TValue>> ChildContent { get; set; }`: The panel content per tab. Setting it turns the buttons into a tab list.
- `public Prop<bool> Disabled { get; set; }`: Disables every tab.
- `public Prop<bool> FullWidth { get; set; }`: Stretches the tabs to the available width.
- `public Slot<DnetPillTabItem<TValue>> ItemTemplate { get; set; }`: Custom label content per tab.
- `public Prop<IReadOnlyList<DnetPillTabItem<TValue>>> Items { get; set; }`: The tabs; values must be unique and non-null.
- `public Signal<TValue> Value { get; set; }`: The controlled value (`@bind-Value`). When null, the first enabled tab starts selected.
- `public Action<TValue> ValueChanged { get; set; }`: Raised with the value of the tab the user selected.
