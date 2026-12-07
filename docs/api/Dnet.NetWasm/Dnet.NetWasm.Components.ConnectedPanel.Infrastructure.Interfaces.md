# Dnet.NetWasm.Components.ConnectedPanel.Infrastructure.Interfaces

Assembly `Dnet.NetWasm`. [Index](../README.md)

## IConnectedPanelService

```csharp
public interface IConnectedPanelService
```

Opens a panel attached to a trigger. Port of Dnet.Blazor's `IConnectedPanelService`.

- `void Close()`: Closes the last opened panel.
- `void Close(OverlayResult overlayDataResult)`: Closes a panel.
- `OverlayReference Open(Func<OverlayReference, Content> content, Element menuTrigger, ConnectedPanelConfig connectedPanelConfig = null)`: Opens the panel below (or above) the trigger. The content is built here instead of a component Type.
- `OverlayReference ToggleMenu(Func<OverlayReference, Content> content, Element menuTrigger, ConnectedPanelConfig connectedPanelConfig = null)`: Opens the panel, or closes it when it is open (returns null then).
