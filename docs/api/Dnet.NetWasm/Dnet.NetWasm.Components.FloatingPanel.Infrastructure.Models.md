# Dnet.NetWasm.Components.FloatingPanel.Infrastructure.Models

Assembly `Dnet.NetWasm`. [Index](../README.md)

## FloatingPanelConfig

```csharp
public sealed class FloatingPanelConfig
```

The options of a floating panel. Port of Dnet.Blazor's `FloatingPanelConfig`.

- `public FloatingPanelConfig()`
- `public bool AriaAtomic { get; set; }`: The pane aria-atomic.
- `public string AriaDescribedBy { get; set; }`: The pane aria-describedby.
- `public string AriaLabel { get; set; }`: The pane aria-label.
- `public string AriaLabelledBy { get; set; }`: The pane aria-labelledby.
- `public string AriaLive { get; set; }`: The pane aria-live.
- `public string BackdropClass { get; set; }`: Extra backdrop classes.
- `public bool CloseOnEscape { get; set; }`: Escape closes the panel.
- `public bool CloseOnOutsidePointer { get; set; }`: Without a backdrop, a pointer down outside closes the panel.
- `public bool DisableBackdropClick { get; set; }`: Clicking the backdrop does not close.
- `public string FloatingPanelClass { get; set; }`: Extra classes for the panel container.
- `public bool HasBackdrop { get; set; }`: Whether a backdrop is shown.
- `public bool HasTransparentBackdrop { get; set; }`: A transparent backdrop.
- `public int? Height { get; set; }`: Height in px (full viewport height when null).
- `public string InitialFocusSelector { get; set; }`: The element to focus first.
- `public int Margin { get; set; }`: Extra distance from the vertical edge for some positions.
- `public int? OffsetBottom { get; set; }`: Bottom offset in px.
- `public int? OffsetLeft { get; set; }`: Left offset in px.
- `public int? OffsetRight { get; set; }`: Right offset in px.
- `public int? OffsetTop { get; set; }`: Top offset in px.
- `public string PanelClass { get; set; }`: Extra classes for the pane.
- `public string PanelStyle { get; set; }`: Extra inline style for the pane.
- `public FloatingPanelPostion Postion { get; set; }`: The position.
- `public bool RestoreFocus { get; set; }`: Returns focus on close.
- `public string Role { get; set; }`: The pane role.
- `public string ThemeScope { get; set; }`: The theme the panel keeps.
- `public bool TrapFocus { get; set; }`: Keeps Tab inside the panel.
- `public int? Width { get; set; }`: Width in px (full viewport width when null).
