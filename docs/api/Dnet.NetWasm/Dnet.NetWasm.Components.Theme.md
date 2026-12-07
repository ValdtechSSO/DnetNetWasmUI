# Dnet.NetWasm.Components.Theme

Assembly `Dnet.NetWasm`. [Index](../README.md)

## DnetThemeScope

```csharp
public sealed class DnetThemeScope : Component
```

Applies a theme to its content (`data-dnet-theme`) and to the overlays its pickers, selects and autocompletes open, which are placed outside it. Port of Dnet.Blazor's `DnetThemeScope`.

- `public DnetThemeScope()`
- `public Slot ChildContent { get; set; }`: The themed content.
- `public Prop<string> Class { get; set; }`: Extra classes for the root element.
- `public Prop<string> Theme { get; set; }`: The theme applied to the content, such as `dark` or `liquid-glass`.
