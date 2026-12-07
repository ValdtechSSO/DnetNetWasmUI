# Dnet.NetWasm.Components.Button

Assembly `Dnet.NetWasm`. [Index](../README.md)

## DnetButton

```csharp
public sealed class DnetButton : Component
```

An action button: Filled (primary) or Outlined (secondary), in three sizes, with an optional leading icon. Port of Dnet.Blazor's `DnetButton`: same markup, classes and tokens.

- `public DnetButton()`
- `public Prop<string> ButtonType { get; set; }`: The HTML button type.
- `public Slot ChildContent { get; set; }`: The button label.
- `public Slot IconContent { get; set; }`: A decorative leading icon, sized and spaced according to `DnetButton.Size`.
- `public Prop<bool> InitialFocus { get; set; }`: Adds the `dnet-button-initial-focus` class. Like Dnet.Blazor 6.2.1 it does not move focus (see docs/migration/compatibility.md).
- `public Action OnClick { get; set; }`: Raised when the user clicks the button.
- `public Prop<DnetButtonSize> Size { get; set; }`: The button size. Medium is 40px high; Small is 32px and Large is 56px.
- `public Prop<DnetButtonVariant> Variant { get; set; }`: The action style. Filled is the primary default; Outlined is a secondary action.

## DnetButtonSize

```csharp
public enum DnetButtonSize
```

Defines the button's height, horizontal padding and icon spacing.

- `Large = 2`: 56px high, with 24px horizontal padding and 24px icons.
- `Medium = 1`: 40px high, with 16px horizontal padding and 20px icons.
- `Small = 0`: 32px high, with 12px horizontal padding and 20px icons.

## DnetButtonVariant

```csharp
public enum DnetButtonVariant
```

Defines the visual hierarchy of an action button.

- `Filled = 0`: A filled primary action using the theme's primary color.
- `Outlined = 1`: An outlined secondary action with a transparent background.
