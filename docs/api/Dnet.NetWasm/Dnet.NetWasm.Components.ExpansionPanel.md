# Dnet.NetWasm.Components.ExpansionPanel

Assembly `Dnet.NetWasm`. [Index](../README.md)

## DnetExpansionPanel

```csharp
public sealed class DnetExpansionPanel : Component
```

An accordion of `DnetExpansionPanelItem`s: several open at once (`DnetExpansionPanel.Multi`) or one at a time. Port of Dnet.Blazor's `DnetExpansionPanel`, including its public methods.

- `public DnetExpansionPanel()`
- `public Slot ChildContent { get; set; }`: The items.
- `public Prop<ExpansionPanelDisplayMode> ExpansionPanelDisplayMode { get; set; }`: Flat (joined) or Spacing (an expanded item separates).
- `public IReadOnlyList<DnetExpansionPanelItem> Items { get; }`: The registered items, in order; an item's id is its 1-based registration number.
- `public bool Multi { get; set; }`: Whether several items can be expanded at once.
- `public Action<DnetExpansionPanelItem> OnExpandedChanged { get; set; }`: Raised after the user expands or collapses an item.
- `public void CloseLastOpenedPanel(DnetExpansionPanelItem item)`: Applies the single-open rule after `item` changed and raises `DnetExpansionPanel.OnExpandedChanged`, as Dnet.Blazor does after a user toggle.
- `public void ExpandAll(bool expand)`: Expands or collapses every item. With `DnetExpansionPanel.Multi` off, expanding all does nothing.
- `public void ExpandPanels(List<int> panelItemIds, bool expand)`: Expands or collapses the items with the given ids. Ignored when `DnetExpansionPanel.Multi` is off.

## DnetExpansionPanelItem

```csharp
public sealed class DnetExpansionPanelItem : Component
```

One collapsible section of a `DnetExpansionPanel`: a header button with `aria-expanded` and a region that stays mounted while hidden. Port of Dnet.Blazor's `DnetExpansionPanelItem`.

- `public DnetExpansionPanelItem()`
- `public Prop<bool> AccordionShadow { get; set; }`: Whether the item keeps its elevation (`dnet-elevation-z` when false).
- `public Slot ChildContent { get; set; }`: The section content.
- `public Prop<string> Description { get; set; }`: The header description.
- `public Slot DescriptionContent { get; set; }`: Header description content; wins over `DnetExpansionPanelItem.Description`.
- `public Prop<bool> Disabled { get; set; }`: Whether the header ignores the user.
- `public Prop<bool> HideToggle { get; set; }`: Hides the expand indicator.
- `public Slot ItemHeaderTemplate { get; set; }`: Replaces the whole header (title, description and indicator).
- `public int Order { get; set; }`: Declared for API compatibility; Dnet.Blazor does not use it either.
- `public Prop<string> Title { get; set; }`: The header title.
- `public Slot TitleContent { get; set; }`: Header title content; wins over `DnetExpansionPanelItem.Title`.
- `public bool Expand(bool newValue)`: Expands or collapses the item; false when disabled or already in that state.
- `public bool IsExpanded()`: Whether the item is expanded.

## ExpansionPanelDisplayMode

```csharp
public enum ExpansionPanelDisplayMode
```

How the panels of a `DnetExpansionPanel` are laid out.

- `Flat = 1`: Panels stay joined.
- `Spacing = 2`: An expanded panel separates from its neighbours.
