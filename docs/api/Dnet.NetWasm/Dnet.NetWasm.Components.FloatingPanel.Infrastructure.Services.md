# Dnet.NetWasm.Components.FloatingPanel.Infrastructure.Services

Assembly `Dnet.NetWasm`. [Index](../README.md)

## FloatingPanelService

```csharp
public sealed class FloatingPanelService : IFloatingPanelService
```

The default `IFloatingPanelService` (global placement, document scroll blocked).

- `public FloatingPanelService(IOverlayService overlayService)`: Creates the service over an overlay service.
- `public void Close(OverlayResult overlayDataResult)`: Closes a panel.
- `public OverlayReference Show(Func<OverlayReference, Content> content, FloatingPanelConfig floatingPanelConfig)`: Shows the panel; the content is built here instead of a component Type. `OverlayReference.UpdateContent` replaces it.
