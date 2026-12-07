# Dnet.NetWasm.Components.ConnectedPanel.Infrastructure.Models

Assembly `Dnet.NetWasm`. [Index](../README.md)

## ConnectedPanelConfig

```csharp
public sealed class ConnectedPanelConfig
```

The options of a connected panel. Port of Dnet.Blazor's `ConnectedPanelConfig`.

- `public ConnectedPanelConfig()`
- `public string BackdropClass { get; set; }`: Extra backdrop classes.
- `public bool CloseOnEscape { get; set; }`: Escape closes the panel.
- `public bool CloseOnOutsidePointer { get; set; }`: Without a backdrop, a pointer down outside closes the panel.
- `public string ConnectedPanelClasses { get; set; }`: Extra classes for the panel container.
- `public bool DisableBackdropClick { get; set; }`: Clicking the backdrop does not close.
- `public bool HasBackdrop { get; set; }`: Whether a backdrop is shown.
- `public bool HasTransparentBackdrop { get; set; }`: A transparent backdrop.
- `public string Height { get; set; }`: Pane height.
- `public string MaxHeight { get; set; }`: Pane maximum height.
- `public string MaxWidth { get; set; }`: Pane maximum width.
- `public string MinHeight { get; set; }`: Pane minimum height.
- `public string MinWidth { get; set; }`: Pane minimum width.
- `public int OverlayReferenceId { get; set; }`: The overlay id, once open.
- `public string PanelStyle { get; set; }`: Extra inline style for the pane.
- `public string ThemeScope { get; set; }`: The theme the panel keeps.
- `public string Width { get; set; }`: Pane width.
