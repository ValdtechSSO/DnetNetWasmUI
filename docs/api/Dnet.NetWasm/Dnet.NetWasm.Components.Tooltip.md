# Dnet.NetWasm.Components.Tooltip

Assembly `Dnet.NetWasm`. [Index](../README.md)

## DnetTooltipPanel

```csharp
public sealed class DnetTooltipPanel : Component
```

The tooltip bubble inside its overlay pane. Port of Dnet.Blazor's `DnetTooltipPanel`.

- `public DnetTooltipPanel()`
- `public Slot ContentChild { get; set; }`: Custom content.
- `public string MaxHeight { get; set; }`: Maximum height.
- `public string MaxWidth { get; set; }`: Maximum width.
- `public OverlayReference Reference { get; set; }`: The overlay that hosts the tooltip.
- `public string Text { get; set; }`: The text.
- `public string TooltipClass { get; set; }`: Extra classes.
- `public string TooltipColor { get; set; }`: Inline background.
- `public string TooltipForeground { get; set; }`: Inline text colour.
