# Dnet.NetWasm.Components.Tabs

Assembly `Dnet.NetWasm`. [Index](../README.md)

## DnetTab

```csharp
public sealed class DnetTab : Component
```

One tab of a `DnetTabGroup`. It renders nothing where it is placed: the group draws its label in the header and its content in the body. Port of Dnet.Blazor's `DnetTab`.

- `public DnetTab()`
- `public Slot ChildContent { get; set; }`: The tab's content, shown in the group body while the tab is selected.
- `public Prop<bool> Disabled { get; set; }`: Whether the tab cannot be selected.
- `public Func<Component> HeaderTemplate { get; set; }`: Creates a component for the label instead of `DnetTab.Label`. Dnet.Blazor takes a component `Type` and activates it; NetWasm has no reflection, so this is a factory: `() => new MyHeader()`.
- `public int Id { get; set; }`: The tab id: the lowest free number from 1, as Dnet.Blazor assigns it.
- `public Prop<bool> IsHidden { get; set; }`: Hides the tab label.
- `public Prop<string> Label { get; set; }`: The tab label.
- `public int Order { get; set; }`: The label order in the header (stable for equal values).

## DnetTabGroup

```csharp
public sealed class DnetTabGroup : Component
```

Material-style tabs: a header of tab labels with keyboard navigation and scroll buttons when the labels overflow, and the selected tab's content below. Port of Dnet.Blazor's `DnetTabGroup` (same `mat-tab-*` markup). Measurements use the framework's `GetRect` instead of JS interop.

- `public DnetTabGroup()`
- `public Slot ChildContent { get; set; }`: The `DnetTab`s.
- `public Action<TabClikedEventData> OnTabClicked { get; set; }`: Raised after the user selects a tab.
- `public Prop<int> SelectedTabId { get; set; }`: The id of the tab to select; a later change selects that tab.
- `public Prop<bool> TabHeaderBorder { get; set; }`: Draws a border under the header.
- `public List<DnetTab> GetTabs()`: The registered tabs.
- `public void TabClicked(DnetTab tab)`: Selects `tab` as a user click does, unless it is disabled.
