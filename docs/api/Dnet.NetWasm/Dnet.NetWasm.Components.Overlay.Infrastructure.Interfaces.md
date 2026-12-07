# Dnet.NetWasm.Components.Overlay.Infrastructure.Interfaces

Assembly `Dnet.NetWasm`. [Index](../README.md)

## IOverlayService

```csharp
public interface IOverlayService
```

Attaches and detaches overlays for one app. Port of Dnet.Blazor's `IOverlayService`.

- `OverlayReference Attach(Func<OverlayReference, Content> overlayContent, OverlayConfig overlayConfig)`: Opens an overlay. Dnet.Blazor takes a `RenderFragment`; here the content is built from the overlay's reference, so it can close itself: `reference => new MyPanel { … }`.
- `void BackdropClicked(OverlayResult overlayDataResult)`: Closes an overlay because its backdrop was clicked.
- `void Detach(OverlayResult overlayDataResult)`: Closes an overlay.
- `void RequestConfigurationUpdate(int overlayReferenceId)`: Asks an overlay to re-read its configuration.
- `void RequestPositionUpdate(int overlayReferenceId)`: Asks an overlay to reposition.
- `event Action OnBackdropClicked`: Raised when a backdrop is clicked and its overlay closes.
- `event Action<int> OnConfigurationUpdate`: Raised when an overlay's configuration changed.
- `event Action<int> OnPositionUpdate`: Raised when an overlay asks to reposition.
