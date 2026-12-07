# Dnet.NetWasm.Components.ConnectedPanel.Infrastructure.Services

Assembly `Dnet.NetWasm`. [Index](../README.md)

## ConnectedPanelService

```csharp
public sealed class ConnectedPanelService : IConnectedPanelService
```

The default `IConnectedPanelService`: Dnet.Blazor's four connected positions.

- `public ConnectedPanelService(IOverlayService overlayService)`: Creates the service over an overlay service.
- `public void Close()`: Closes the last opened panel.
- `public void Close(OverlayResult overlayDataResult)`: Closes a panel.
- `public OverlayReference Open(Func<OverlayReference, Content> content, Element menuTrigger, ConnectedPanelConfig connectedPanelConfig = null)`: Opens the panel below (or above) the trigger. The content is built here instead of a component Type.
- `public OverlayReference ToggleMenu(Func<OverlayReference, Content> content, Element menuTrigger, ConnectedPanelConfig connectedPanelConfig = null)`: Opens the panel, or closes it when it is open (returns null then).
