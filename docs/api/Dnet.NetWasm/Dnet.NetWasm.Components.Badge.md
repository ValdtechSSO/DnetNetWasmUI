# Dnet.NetWasm.Components.Badge

Assembly `Dnet.NetWasm`. [Index](../README.md)

## DnetBadge

```csharp
public sealed class DnetBadge : Component
```

A small count or status indicator attached to content. Port of Dnet.Blazor's `DnetBadge`.

- `public DnetBadge()`
- `public Slot ChildContent { get; set; }`: The content decorated by the badge.
- `public Prop<DnetBadgeColor> Color { get; set; }`: The semantic badge color.
- `public Prop<object> Content { get; set; }`: The short text or number shown in the badge, formatted with the selected Dnet culture. Set it with `new(5)`, `new("New")` or a getter such as `new(() => count.Value)`.
- `public Prop<string> Description { get; set; }`: An accessible description of the badge state. The visual indicator is hidden from assistive technologies to avoid duplicate output.
- `public Prop<bool> Disabled { get; set; }`: Whether the badge is visually disabled.
- `public Prop<bool> Hidden { get; set; }`: Whether the visual badge is hidden.
- `public Prop<bool> Overlap { get; set; }`: Whether the badge overlaps the decorated content.
- `public Prop<DnetBadgePosition> Position { get; set; }`: The badge position. The default is above and after.
- `public Prop<DnetBadgeSize> Size { get; set; }`: The visual badge size.

## DnetBadgeColor

```csharp
public enum DnetBadgeColor
```

Specifies the semantic color applied to a badge.

- `Danger = 4`: The danger color.
- `Neutral = 1`: A neutral surface color.
- `Primary = 0`: The primary accent color.
- `Success = 2`: The success color.
- `Warning = 3`: The warning color.

## DnetBadgePosition

```csharp
public enum DnetBadgePosition
```

Specifies where a badge is placed relative to its content.

- `Above = 6`: Shortcut for `DnetBadgePosition.AboveAfter`.
- `AboveAfter = 0`: Places the badge above and after the content.
- `AboveBefore = 1`: Places the badge above and before the content.
- `After = 5`: Shortcut for `DnetBadgePosition.AboveAfter`.
- `Before = 4`: Shortcut for `DnetBadgePosition.AboveBefore`.
- `Below = 7`: Shortcut for `DnetBadgePosition.BelowAfter`.
- `BelowAfter = 3`: Places the badge below and after the content.
- `BelowBefore = 2`: Places the badge below and before the content.

## DnetBadgeSize

```csharp
public enum DnetBadgeSize
```

Specifies the visual size of a badge.

- `Large = 2`: A prominent badge.
- `Medium = 1`: The default badge size.
- `Small = 0`: A compact badge.
