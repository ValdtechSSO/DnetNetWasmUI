# Dnet.NetWasm.Components.Chips

Assembly `Dnet.NetWasm`. [Index](../README.md)

## ChipSize

```csharp
public enum ChipSize
```

The chip size. Values match Dnet.Blazor's enum.

- `ExtraSmall = 4`: Extra small (`dnet-chip-size-xs`).
- `Large = 1`: Large (`dnet-chip-size-lg`).
- `Medium = 2`: Medium (`dnet-chip-size-md`).
- `Small = 3`: Small, the default (`dnet-chip-size-sm`).

## DnetChip

```csharp
public sealed class DnetChip : Component
```

A compact choice or tag, selectable and removable, inside a `DnetChipList`. Port of Dnet.Blazor's `DnetChip`: same markup, classes, keyboard and ARIA.

- `public DnetChip()`
- `public Prop<string> AvatarIcon { get; set; }`: A CSS class for a leading icon shown with `DnetChip.Value`.
- `public Prop<string> BackgroungColor { get; set; }`: Inline background colour when not selected (the spelling is Dnet.Blazor's).
- `public Prop<string> BackgroungColorSelected { get; set; }`: Inline background colour when selected.
- `public Slot ChildContent { get; set; }`: Custom content. When unset, the chip shows `DnetChip.AvatarIcon` and `DnetChip.Value`.
- `public Prop<ChipSize> ChipSize { get; set; }`: The chip size.
- `public Prop<string> Color { get; set; }`: Inline text colour when not selected.
- `public Prop<string> ColorSelected { get; set; }`: Inline text colour when selected.
- `public Prop<bool> Disabled { get; set; }`: Whether user interaction with the chip is disabled.
- `public Action<DnetChip> OnRemoved { get; set; }`: Raised after the user removes the chip. The caller removes it from its list.
- `public Action<string> OnSelectionChange { get; set; }`: Declared for API compatibility. Dnet.Blazor 6.2.1 never raises it; neither does this port.
- `public Prop<bool> Removable { get; set; }`: Whether the chip shows a remove button.
- `public Prop<string> RemoveIcon { get; set; }`: A CSS class for the remove icon. Defaults to `dnet-chips-icon-remove`.
- `public Prop<bool> Selectable { get; set; }`: Whether the user can select the chip.
- `public Prop<bool> Selected { get; set; }`: The selection the parent sets; a change re-applies it, as a Blazor parameter update does.
- `public string Value { get; set; }`: The chip's value: its text when there is no content, and its identity in callbacks.
- `public bool IsSelected()`: Whether the chip is selected.
- `public void RemoveChip()`: Removes the chip from its list and raises `DnetChip.OnRemoved`.
- `public bool SelectThisChip(bool newValue)`: Selects or deselects the chip; false when disabled, not selectable or already in that state.

## DnetChipList

```csharp
public sealed class DnetChipList : Component
```

Groups `DnetChip`s and coordinates their selection: one chip at a time unless `DnetChipList.Multi`. Port of Dnet.Blazor's `DnetChipList`.

- `public DnetChipList()`
- `public Slot ChildContent { get; set; }`: The chips.
- `public IReadOnlyList<DnetChip> Chips { get; }`: The chips currently registered, in registration order.
- `public bool Multi { get; set; }`: Whether several chips can be selected at once.
- `public Action<List<DnetChip>> OnSelectionChange { get; set; }`: Raised with the selected chips after the user selects or deselects one.
