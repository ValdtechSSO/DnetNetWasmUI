# Dnet.NetWasm.Components.Overlay

Assembly `Dnet.NetWasm`. [Index](../README.md)

## DnetOverlay

```csharp
public sealed class DnetOverlay : Component
```

The overlay container: place one in the app's root layout, as Dnet.Blazor's sample places `<DnetOverlay BaseZindex="1100" />` in its MainLayout. It renders every overlay the app's `IOverlayService` attaches with Dnet.Blazor's markup (`cdk-overlay-container`, backdrops, hosts and panes), places them globally or next to an origin, and closes them on Escape, outside pointer, backdrop click and scroll as configured.

- `public DnetOverlay()`
- `public int BaseZindex { get; set; }`: The z-index the overlays stack from.
- `public DeviceType GetDeviceType()`: The device class for the current window width (≤768 mobile, ≤1024 tablet).
- `public Element GetElement()`: The container element.
- `public static readonly Context<OverlayReference> CurrentReference`: The overlay currently being built, for content that needs its reference.
