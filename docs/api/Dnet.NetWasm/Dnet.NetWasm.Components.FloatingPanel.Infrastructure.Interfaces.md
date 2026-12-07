# Dnet.NetWasm.Components.FloatingPanel.Infrastructure.Interfaces

Assembly `Dnet.NetWasm`. [Index](../README.md)

## IFloatingPanelService

```csharp
public interface IFloatingPanelService
```

Shows a panel placed against a viewport edge. Port of Dnet.Blazor's `IFloatingPanelService`.

- `void Close(OverlayResult overlayDataResult)`: Closes a panel.
- `OverlayReference Show(Func<OverlayReference, Content> content, FloatingPanelConfig floatingPanelConfig)`: Shows the panel; the content is built here instead of a component Type. `OverlayReference.UpdateContent` replaces it.
