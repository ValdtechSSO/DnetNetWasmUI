# Dnet.NetWasm.Components.Overlay.Infrastructure.Services

Assembly `Dnet.NetWasm`. [Index](../README.md)

## OverlayResult

```csharp
public sealed class OverlayResult
```

The result an overlay closes with.

- `public OverlayResult()`
- `public CloseReason CloseReason { get; set; }`: Why it closed.
- `public object ComponentData { get; set; }`: Data the content returns.
- `public string CurrentAction { get; set; }`: An action name the content returns.
- `public int OverlayReferenceId { get; set; }`: The overlay's id.

## OverlayService

```csharp
public sealed class OverlayService : IOverlayService
```

The app's overlay service (register one with `AddDnet()`). Keeps the attached overlays in a signal that the `DnetOverlay` container renders, with Dnet.Blazor's z-index scheme.

- `public OverlayService()`
- `public int BaseZindex { get; set; }`: The base z-index; the `DnetOverlay` container sets it from its BaseZindex.
- `public int Count { get; }`: The number of open overlays.
- `public OverlayReference Attach(Func<OverlayReference, Content> overlayContent, OverlayConfig overlayConfig)`: Opens an overlay. Dnet.Blazor takes a `RenderFragment`; here the content is built from the overlay's reference, so it can close itself: `reference => new MyPanel { … }`.
- `public void BackdropClicked(OverlayResult overlayDataResult)`: Closes an overlay because its backdrop was clicked.
- `public void Detach(OverlayResult overlayDataResult)`: Closes an overlay.
- `public void RequestConfigurationUpdate(int overlayReferenceId)`: Asks an overlay to re-read its configuration.
- `public void RequestPositionUpdate(int overlayReferenceId)`: Asks an overlay to reposition.
- `public event Action OnBackdropClicked`: Raised when a backdrop is clicked and its overlay closes.
- `public event Action<int> OnConfigurationUpdate`: Raised when an overlay's configuration changed.
- `public event Action<int> OnPositionUpdate`: Raised when an overlay asks to reposition.
