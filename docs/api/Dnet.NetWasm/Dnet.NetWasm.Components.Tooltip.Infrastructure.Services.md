# Dnet.NetWasm.Components.Tooltip.Infrastructure.Services

Assembly `Dnet.NetWasm`. [Index](../README.md)

## TooltipService

```csharp
public sealed class TooltipService : ITooltipService
```

The default `ITooltipService`: a connected overlay with Dnet.Blazor's eight positions, no backdrop, closed by an outside pointer and repositioned on scroll. Tooltips never take focus.

- `public TooltipService(IOverlayService overlayService)`: Creates the service over an overlay service.
- `public void Close(OverlayResult overlayDataResult)`: Hides a tooltip (after its HideDelay), or cancels one still waiting for its ShowDelay.
- `public void CloseAll()`: Hides every tooltip now.
- `public OverlayReference Show(TooltipConfig tooltipConfig, Element trigger)`: Shows a text tooltip for `trigger` (the same trigger reuses its open tooltip).
- `public OverlayReference Show(TooltipConfig tooltipConfig, Func<Content> content, Element trigger)`: Shows a tooltip with custom content. Dnet.Blazor's `Show<TComponent>(config, parameters, trigger)` activates a component type; here the content is built by the caller.
