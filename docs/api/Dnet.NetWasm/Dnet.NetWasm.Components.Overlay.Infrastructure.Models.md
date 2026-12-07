# Dnet.NetWasm.Components.Overlay.Infrastructure.Models

Assembly `Dnet.NetWasm`. [Index](../README.md)

## ClientRect

```csharp
public sealed class ClientRect
```

A rectangle in viewport coordinates.

- `public ClientRect()`
- `public double Bottom { get; set; }`: Bottom.
- `public double Height { get; set; }`: Height.
- `public double Left { get; set; }`: Left.
- `public double Right { get; set; }`: Right.
- `public double Top { get; set; }`: Top.
- `public double Width { get; set; }`: Width.

## ConnectedPosition

```csharp
public sealed class ConnectedPosition
```

One candidate placement of a connected overlay.

- `public ConnectedPosition()`
- `public int ConnectedPositionId { get; set; }`: An optional id.
- `public double? OffsetX { get; set; }`: An extra horizontal offset for this position.
- `public double? OffsetY { get; set; }`: An extra vertical offset for this position.
- `public HorizontalConnectionPos OriginX { get; set; }`: The origin's horizontal anchor.
- `public VerticalConnectionPos OriginY { get; set; }`: The origin's vertical anchor.
- `public HorizontalConnectionPos OverlayX { get; set; }`: The overlay's horizontal anchor.
- `public VerticalConnectionPos OverlayY { get; set; }`: The overlay's vertical anchor.
- `public List<string> PanelClass { get; set; }`: Classes added to the pane while this position is applied.
- `public int Weight { get; set; }`: Kept for API compatibility.

## FlexibleConnectedPositionStrategyBuilder

```csharp
public sealed class FlexibleConnectedPositionStrategyBuilder
```

Places an overlay next to an origin element: the first preferred position that fits the viewport wins, otherwise the one with the largest visible area. Port of Dnet.Blazor's builder; the origin is a NetWasm.UI `Element` instead of an `ElementReference`.

- `public FlexibleConnectedPositionStrategyBuilder()`
- `public int GetOffsetX()`: The default horizontal offset.
- `public int GetOffsetY()`: The default vertical offset.
- `public ClientRect GetOriginRect()`: The origin's rectangle, or null without an origin. Call from an event handler or after mount.
- `public OverlayFit GetOverlayFit(Point point, ClientRect overlay, ClientRect viewport, ConnectedPosition position)`: How well an overlay at `point` fits the viewport (Dnet.Blazor's algorithm).
- `public bool GrowAfterOpen()`: Whether the bounding box may grow after opening.
- `public bool HasExactPosition()`: Whether the overlay uses exact (top/left) placement instead of a flexible bounding box.
- `public bool HasFlexibleDimensions()`: Whether width and height may shrink to fit.
- `public bool IsPushed()`: Kept for API compatibility: Dnet.Blazor never pushes an overlay on screen.
- `public bool IsRtl()`: Whether the overlay is placed for a right-to-left context.
- `public Element Origin()`: The origin element.
- `public List<ConnectedPosition> Positions()`: The preferred positions, in order.
- `public FlexibleConnectedPositionStrategyBuilder SetOrigin(Element originElement)`: Sets the origin element.
- `public int ViewportMargin()`: The minimum distance to the viewport edge.
- `public FlexibleConnectedPositionStrategyBuilder WithDefaultOffsetX(int offset = 0)`: Sets the default horizontal offset.
- `public FlexibleConnectedPositionStrategyBuilder WithDefaultOffsetY(int offset = 0)`: Sets the default vertical offset.
- `public FlexibleConnectedPositionStrategyBuilder WithFlexibleDimensions(bool value = true)`: Lets width and height shrink to fit.
- `public FlexibleConnectedPositionStrategyBuilder WithGrowAfterOpen(bool value = true)`: Lets the bounding box grow after opening.
- `public FlexibleConnectedPositionStrategyBuilder WithLockedPosition(bool value = true)`: Kept for API compatibility.
- `public FlexibleConnectedPositionStrategyBuilder WithPositions(List<ConnectedPosition> connectedPositions)`: Sets the preferred positions (at least one).
- `public FlexibleConnectedPositionStrategyBuilder WithPush(bool value = true)`: Kept for API compatibility (Dnet.Blazor's `withPush`).
- `public FlexibleConnectedPositionStrategyBuilder WithRtl(bool value = true)`: Places the overlay for a right-to-left context.
- `public FlexibleConnectedPositionStrategyBuilder WithViewportMargin(int margin)`: Sets the minimum distance to the viewport edge.

## GlobalPositionStrategyBuilder

```csharp
public sealed class GlobalPositionStrategyBuilder
```

Places an overlay relative to the viewport with a flex wrapper. Port of Dnet.Blazor's builder.

- `public GlobalPositionStrategyBuilder()`
- `public GlobalPositionStrategyBuilder Bottom(string offset)`: Aligns to the bottom with an offset.
- `public GlobalPositionStrategyBuilder CenterHorizontally(string offset)`: Centres horizontally with an offset.
- `public GlobalPositionStrategyBuilder CenterVertically(string offset)`: Centres vertically with an offset.
- `public string GetAlignItems()`: The wrapper's align-items.
- `public string GetBottomOffset()`: The bottom offset.
- `public string GetHeight()`: The height.
- `public string GetJustifyContent()`: The wrapper's justify-content.
- `public string GetLeftOffset()`: The left offset.
- `public string GetRightOffset()`: The right offset.
- `public string GetTopOffset()`: The top offset.
- `public string GetWidth()`: The width.
- `public GlobalPositionStrategyBuilder Height(string value)`: Sets the height.
- `public GlobalPositionStrategyBuilder Left(string offset)`: Aligns to the left with an offset.
- `public GlobalPositionStrategyBuilder Right(string offset)`: Aligns to the right with an offset.
- `public GlobalPositionStrategyBuilder Top(string offset)`: Aligns to the top with an offset.
- `public GlobalPositionStrategyBuilder Width(string value)`: Sets the width.

## OverlayConfig

```csharp
public sealed class OverlayConfig
```

The configuration of one overlay. Port of Dnet.Blazor's `OverlayConfig`.

- `public OverlayConfig()`
- `public bool AriaAtomic { get; set; }`: The pane's aria-atomic.
- `public string AriaDescribedBy { get; set; }`: The pane's aria-describedby.
- `public string AriaLabel { get; set; }`: The pane's aria-label.
- `public string AriaLabelledBy { get; set; }`: The pane's aria-labelledby.
- `public string AriaLive { get; set; }`: The pane's aria-live.
- `public bool AriaModal { get; set; }`: The pane's aria-modal.
- `public string BackdropClass { get; set; }`: Extra classes for the backdrop.
- `public bool CloseOnEscape { get; set; }`: Escape closes the topmost such overlay.
- `public bool CloseOnOutsidePointer { get; set; }`: A pointer down outside closes the topmost such overlay.
- `public bool CloseOnOverlayScroll { get; set; }`: With `OverlayScrollStrategy.Close`, also close when the scroll happens inside the overlay.
- `public ComponentType? ComponentType { get; set; }`: The Dnet component that opened the overlay.
- `public string Direction { get; set; }`: The pane's dir.
- `public bool DisableBackdropClick { get; set; }`: Clicking the backdrop does not close.
- `public FlexibleConnectedPositionStrategyBuilder FlexibleConnectedPositionStrategyBuilder { get; set; }`: The connected placement.
- `public GlobalPositionStrategyBuilder GlobalPositionStrategy { get; set; }`: The global placement.
- `public bool HasBackdrop { get; set; }`: Whether a backdrop is shown.
- `public bool HasTransparentBackdrop { get; set; }`: A transparent backdrop (dark on mobile and tablet).
- `public string Height { get; set; }`: Pane height.
- `public string InitialFocusSelector { get; set; }`: The element to focus first, by CSS selector.
- `public string MarginBottom { get; set; }`: Pane bottom margin.
- `public string MarginTop { get; set; }`: Pane top margin.
- `public string MaxHeight { get; set; }`: Pane maximum height.
- `public string MaxWidth { get; set; }`: Pane maximum width.
- `public string MinHeight { get; set; }`: Pane minimum height.
- `public string MinWidth { get; set; }`: Pane minimum width.
- `public int OverlayReferenceId { get; set; }`: The overlay's id, set when it is attached.
- `public string PanelClass { get; set; }`: Extra classes for the pane.
- `public string PanelStyle { get; set; }`: Extra inline style for the pane (custom properties do not cross the portal otherwise).
- `public PositionStrategy PositionStrategy { get; set; }`: Global or connected placement.
- `public bool RestoreFocus { get; set; }`: Returns focus to the previously focused element on close (with `OverlayConfig.TrapFocus`).
- `public string Role { get; set; }`: The pane's role.
- `public OverlayScrollStrategy ScrollStrategy { get; set; }`: What happens on document scroll.
- `public string ThemeScope { get; set; }`: The `data-dnet-theme` written on the host so the overlay keeps its origin's theme.
- `public bool TrapFocus { get; set; }`: Keeps Tab inside the pane and focuses it on open (needs `assets/dnet.mjs`).
- `public string Width { get; set; }`: Pane width.

## OverlayFit

```csharp
public sealed class OverlayFit
```

How much of an overlay is visible at a candidate position.

- `public OverlayFit()`
- `public bool FitsInViewportHorizontally { get; set; }`: Whether it fits horizontally.
- `public bool FitsInViewportVertically { get; set; }`: Whether it fits vertically.
- `public bool IsCompletelyWithinViewport { get; set; }`: Whether the whole overlay is visible.
- `public double VisibleArea { get; set; }`: The visible area in px².

## OverlayReference

```csharp
public sealed class OverlayReference : IDisposable
```

A handle to an attached overlay: close it, ask it to reposition or resize, and observe its closing. Port of Dnet.Blazor's `OverlayReference`.

- `public OverlayReference(int overlayReferenceId)`: Creates a detached reference (for tests and compatibility).
- `public OverlayConfig Config { get; }`: The overlay's configuration.
- `public bool IsAttached { get; }`: Whether the overlay is open.
- `public void Detach(CloseReason closeReason = 2)`: Closes the overlay.
- `public void Detach(OverlayResult result)`: Closes the overlay with a result.
- `public void Dispose()`: Closes the overlay.
- `public int GetOverlayReferenceId()`: The overlay's id.
- `public void RequestPositionUpdate()`: Asks a connected overlay to measure and place itself again.
- `public bool UpdateContent(Func<OverlayReference, Content> content)`: Replaces the content of an overlay that supports it (floating panels), like Dnet.Blazor's `UpdateContent(Type, parameters)`. False when the overlay is closed or does not support it.
- `public void UpdateSize(OverlaySize size)`: Changes the size limits of the open overlay.
- `public event Action Attached`: Raised when the overlay is attached.
- `public event Action<OverlayResult> Close`: Raised once when the overlay closes, with its result.
- `public event Action<OverlayResult> Detached`: Raised after `OverlayReference.Close`.

## OverlaySize

```csharp
public sealed class OverlaySize
```

New size limits for an open overlay (`OverlayReference.UpdateSize`).

- `public OverlaySize()`
- `public string Height { get; set; }`: Height.
- `public string MaxHeight { get; set; }`: Maximum height.
- `public string MaxWidth { get; set; }`: Maximum width.
- `public string MinHeight { get; set; }`: Minimum height.
- `public string MinWidth { get; set; }`: Minimum width.
- `public string Width { get; set; }`: Width.

## Point

```csharp
public sealed class Point
```

A point in viewport coordinates.

- `public Point()`
- `public double X { get; set; }`: X.
- `public double Y { get; set; }`: Y.
