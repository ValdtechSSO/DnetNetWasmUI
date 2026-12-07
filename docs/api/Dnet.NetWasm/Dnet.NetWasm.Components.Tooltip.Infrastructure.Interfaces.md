# Dnet.NetWasm.Components.Tooltip.Infrastructure.Interfaces

Assembly `Dnet.NetWasm`. [Index](../README.md)

## ITooltipService

```csharp
public interface ITooltipService
```

Shows tooltips next to trigger elements. Port of Dnet.Blazor's `ITooltipService`.

- `void Close(OverlayResult overlayDataResult)`: Hides a tooltip (after its HideDelay), or cancels one still waiting for its ShowDelay.
- `void CloseAll()`: Hides every tooltip now.
- `OverlayReference Show(TooltipConfig tooltipConfig, Element trigger)`: Shows a text tooltip for `trigger` (the same trigger reuses its open tooltip).
- `OverlayReference Show(TooltipConfig tooltipConfig, Func<Content> content, Element trigger)`: Shows a tooltip with custom content. Dnet.Blazor's `Show<TComponent>(config, parameters, trigger)` activates a component type; here the content is built by the caller.
