using System;
using System.Collections.Generic;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Enums;
using NetWasm.UI;

namespace Dnet.NetWasm.Components.Overlay.Infrastructure.Models
{
    /// <summary>A point in viewport coordinates.</summary>
    public sealed class Point
    {
        /// <summary>X.</summary>
        public double X { get; set; }
        /// <summary>Y.</summary>
        public double Y { get; set; }
    }

    /// <summary>A rectangle in viewport coordinates.</summary>
    public sealed class ClientRect
    {
        /// <summary>Top.</summary>
        public double Top { get; set; }
        /// <summary>Left.</summary>
        public double Left { get; set; }
        /// <summary>Bottom.</summary>
        public double Bottom { get; set; }
        /// <summary>Right.</summary>
        public double Right { get; set; }
        /// <summary>Width.</summary>
        public double Width { get; set; }
        /// <summary>Height.</summary>
        public double Height { get; set; }
    }

    /// <summary>How much of an overlay is visible at a candidate position.</summary>
    public sealed class OverlayFit
    {
        /// <summary>Whether the whole overlay is visible.</summary>
        public bool IsCompletelyWithinViewport { get; set; }
        /// <summary>Whether it fits vertically.</summary>
        public bool FitsInViewportVertically { get; set; }
        /// <summary>Whether it fits horizontally.</summary>
        public bool FitsInViewportHorizontally { get; set; }
        /// <summary>The visible area in px².</summary>
        public double VisibleArea { get; set; }
    }

    /// <summary>One candidate placement of a connected overlay.</summary>
    public sealed class ConnectedPosition
    {
        /// <summary>An optional id.</summary>
        public int ConnectedPositionId { get; set; }
        /// <summary>The origin's horizontal anchor.</summary>
        public HorizontalConnectionPos OriginX { get; set; }
        /// <summary>The origin's vertical anchor.</summary>
        public VerticalConnectionPos OriginY { get; set; }
        /// <summary>The overlay's horizontal anchor.</summary>
        public HorizontalConnectionPos OverlayX { get; set; }
        /// <summary>The overlay's vertical anchor.</summary>
        public VerticalConnectionPos OverlayY { get; set; }
        /// <summary>Kept for API compatibility.</summary>
        public int Weight { get; set; }
        /// <summary>An extra horizontal offset for this position.</summary>
        public double? OffsetX { get; set; }
        /// <summary>An extra vertical offset for this position.</summary>
        public double? OffsetY { get; set; }
        /// <summary>Classes added to the pane while this position is applied.</summary>
        public List<string>? PanelClass { get; set; }
    }

    /// <summary>New size limits for an open overlay (<see cref="OverlayReference.UpdateSize"/>).</summary>
    public sealed class OverlaySize
    {
        /// <summary>Width.</summary>
        public string? Width { get; set; }
        /// <summary>Height.</summary>
        public string? Height { get; set; }
        /// <summary>Minimum width.</summary>
        public string? MinWidth { get; set; }
        /// <summary>Minimum height.</summary>
        public string? MinHeight { get; set; }
        /// <summary>Maximum width.</summary>
        public string? MaxWidth { get; set; }
        /// <summary>Maximum height.</summary>
        public string? MaxHeight { get; set; }
    }

    /// <summary>Places an overlay relative to the viewport with a flex wrapper. Port of Dnet.Blazor's builder.</summary>
    public sealed class GlobalPositionStrategyBuilder
    {
        private string? topOffset, bottomOffset, leftOffset, rightOffset, alignItems, justifyContent, width, height;

        /// <summary>Aligns to the top with an offset.</summary>
        public GlobalPositionStrategyBuilder Top(string offset) { bottomOffset = ""; topOffset = offset; alignItems = "flex-start"; return this; }
        /// <summary>Aligns to the bottom with an offset.</summary>
        public GlobalPositionStrategyBuilder Bottom(string offset) { topOffset = ""; bottomOffset = offset; alignItems = "flex-end"; return this; }
        /// <summary>Aligns to the left with an offset.</summary>
        public GlobalPositionStrategyBuilder Left(string offset) { rightOffset = ""; leftOffset = offset; justifyContent = "flex-start"; return this; }
        /// <summary>Aligns to the right with an offset.</summary>
        public GlobalPositionStrategyBuilder Right(string offset) { leftOffset = ""; rightOffset = offset; justifyContent = "flex-end"; return this; }
        /// <summary>Centres horizontally with an offset.</summary>
        public GlobalPositionStrategyBuilder CenterHorizontally(string offset) { rightOffset = ""; leftOffset = offset; justifyContent = "center"; return this; }
        /// <summary>Centres vertically with an offset.</summary>
        public GlobalPositionStrategyBuilder CenterVertically(string offset) { bottomOffset = ""; topOffset = offset; alignItems = "center"; return this; }
        /// <summary>Sets the width.</summary>
        public GlobalPositionStrategyBuilder Width(string value) { width = value; return this; }
        /// <summary>Sets the height.</summary>
        public GlobalPositionStrategyBuilder Height(string value) { height = value; return this; }
        /// <summary>The wrapper's justify-content.</summary>
        public string? GetJustifyContent() => justifyContent;
        /// <summary>The wrapper's align-items.</summary>
        public string? GetAlignItems() => alignItems;
        /// <summary>The top offset.</summary>
        public string? GetTopOffset() => topOffset;
        /// <summary>The bottom offset.</summary>
        public string? GetBottomOffset() => bottomOffset;
        /// <summary>The right offset.</summary>
        public string? GetRightOffset() => rightOffset;
        /// <summary>The left offset.</summary>
        public string? GetLeftOffset() => leftOffset;
        /// <summary>The width.</summary>
        public string? GetWidth() => width;
        /// <summary>The height.</summary>
        public string? GetHeight() => height;
    }

    /// <summary>
    /// Places an overlay next to an origin element: the first preferred position that fits the viewport
    /// wins, otherwise the one with the largest visible area. Port of Dnet.Blazor's builder; the origin is a
    /// NetWasm.UI <see cref="Element"/> instead of an <c>ElementReference</c>.
    /// </summary>
    public sealed class FlexibleConnectedPositionStrategyBuilder
    {
        private List<ConnectedPosition> positions = new();
        private Element? origin;
        private int viewportMargin, offsetX, offsetY;
        private bool flexibleDimensions, growAfterOpen, canPush, locked, rtl;

        /// <summary>The preferred positions, in order.</summary>
        public List<ConnectedPosition> Positions() => positions;
        /// <summary>The minimum distance to the viewport edge.</summary>
        public int ViewportMargin() => viewportMargin;
        /// <summary>Whether the bounding box may grow after opening.</summary>
        public bool GrowAfterOpen() => growAfterOpen;
        /// <summary>Whether width and height may shrink to fit.</summary>
        public bool HasFlexibleDimensions() => flexibleDimensions;
        /// <summary>Kept for API compatibility: Dnet.Blazor never pushes an overlay on screen.</summary>
        public bool IsPushed() => false;
        /// <summary>The default horizontal offset.</summary>
        public int GetOffsetX() => offsetX;
        /// <summary>The default vertical offset.</summary>
        public int GetOffsetY() => offsetY;
        /// <summary>Whether the overlay is placed for a right-to-left context.</summary>
        public bool IsRtl() => rtl;
        /// <summary>The origin element.</summary>
        public Element? Origin() => origin;

        /// <summary>Sets the preferred positions (at least one).</summary>
        public FlexibleConnectedPositionStrategyBuilder WithPositions(List<ConnectedPosition> connectedPositions)
        {
            if (connectedPositions is null || connectedPositions.Count == 0)
                throw new ArgumentException("FlexibleConnectedPositionStrategy: at least one position is required.", nameof(connectedPositions));
            positions = connectedPositions;
            return this;
        }

        /// <summary>Sets the minimum distance to the viewport edge.</summary>
        public FlexibleConnectedPositionStrategyBuilder WithViewportMargin(int margin) { viewportMargin = margin; return this; }
        /// <summary>Lets width and height shrink to fit.</summary>
        public FlexibleConnectedPositionStrategyBuilder WithFlexibleDimensions(bool value = true) { flexibleDimensions = value; return this; }
        /// <summary>Lets the bounding box grow after opening.</summary>
        public FlexibleConnectedPositionStrategyBuilder WithGrowAfterOpen(bool value = true) { growAfterOpen = value; return this; }
        /// <summary>Kept for API compatibility (Dnet.Blazor's <c>withPush</c>).</summary>
        public FlexibleConnectedPositionStrategyBuilder WithPush(bool value = true) { canPush = value; return this; }
        /// <summary>Kept for API compatibility.</summary>
        public FlexibleConnectedPositionStrategyBuilder WithLockedPosition(bool value = true) { locked = value; return this; }
        /// <summary>Sets the default horizontal offset.</summary>
        public FlexibleConnectedPositionStrategyBuilder WithDefaultOffsetX(int offset = 0) { offsetX = offset; return this; }
        /// <summary>Sets the default vertical offset.</summary>
        public FlexibleConnectedPositionStrategyBuilder WithDefaultOffsetY(int offset = 0) { offsetY = offset; return this; }
        /// <summary>Places the overlay for a right-to-left context.</summary>
        public FlexibleConnectedPositionStrategyBuilder WithRtl(bool value = true) { rtl = value; return this; }
        /// <summary>Sets the origin element.</summary>
        public FlexibleConnectedPositionStrategyBuilder SetOrigin(Element originElement) { origin = originElement; return this; }

        internal bool CanPush => canPush;
        internal bool Locked => locked;

        /// <summary>The origin's rectangle, or null without an origin. Call from an event handler or after mount.</summary>
        public ClientRect? GetOriginRect()
        {
            if (origin is null) return null;
            var r = origin.GetRect();
            return new ClientRect { Top = r.Top, Left = r.Left, Right = r.Left + r.Width, Bottom = r.Top + r.Height, Width = r.Width, Height = r.Height };
        }

        /// <summary>How well an overlay at <paramref name="point"/> fits the viewport (Dnet.Blazor's algorithm).</summary>
        public OverlayFit GetOverlayFit(Point point, ClientRect overlay, ClientRect viewport, ConnectedPosition position)
        {
            var x = point.X + (position.OffsetX ?? offsetX);
            var y = point.Y + (position.OffsetY ?? offsetY);
            var visibleWidth = SubtractOverflows(overlay.Width, -x, x + overlay.Width - viewport.Width);
            var visibleHeight = SubtractOverflows(overlay.Height, -y, y + overlay.Height - viewport.Height);
            var visibleArea = visibleWidth * visibleHeight;
            return new OverlayFit
            {
                VisibleArea = visibleArea,
                IsCompletelyWithinViewport = overlay.Width * overlay.Height == visibleArea,
                FitsInViewportVertically = visibleHeight == overlay.Height,
                FitsInViewportHorizontally = visibleWidth == overlay.Width,
            };
        }

        /// <summary>Whether the overlay uses exact (top/left) placement instead of a flexible bounding box.</summary>
        public bool HasExactPosition() => !flexibleDimensions;

        private static double SubtractOverflows(double length, params double[] overflows)
        {
            foreach (var overflow in overflows) length -= Math.Max(overflow, 0);
            return length;
        }
    }

    /// <summary>The configuration of one overlay. Port of Dnet.Blazor's <c>OverlayConfig</c>.</summary>
    public sealed class OverlayConfig
    {
        /// <summary>The overlay's id, set when it is attached.</summary>
        public int OverlayReferenceId { get; set; }
        /// <summary>Extra classes for the pane.</summary>
        public string? PanelClass { get; set; }
        /// <summary>Extra inline style for the pane (custom properties do not cross the portal otherwise).</summary>
        public string? PanelStyle { get; set; }
        /// <summary>The <c>data-dnet-theme</c> written on the host so the overlay keeps its origin's theme.</summary>
        public string? ThemeScope { get; set; }
        internal int? PanelZindex { get; set; }
        internal int? HostZindex { get; set; }
        internal int LastZindex { get; set; }
        /// <summary>Whether a backdrop is shown.</summary>
        public bool HasBackdrop { get; set; } = true;
        /// <summary>A transparent backdrop (dark on mobile and tablet).</summary>
        public bool HasTransparentBackdrop { get; set; }
        /// <summary>Clicking the backdrop does not close.</summary>
        public bool DisableBackdropClick { get; set; }
        /// <summary>Escape closes the topmost such overlay.</summary>
        public bool CloseOnEscape { get; set; }
        /// <summary>A pointer down outside closes the topmost such overlay.</summary>
        public bool CloseOnOutsidePointer { get; set; }
        /// <summary>What happens on document scroll.</summary>
        public OverlayScrollStrategy ScrollStrategy { get; set; } = OverlayScrollStrategy.Noop;
        /// <summary>With <see cref="OverlayScrollStrategy.Close"/>, also close when the scroll happens inside the overlay.</summary>
        public bool CloseOnOverlayScroll { get; set; }
        /// <summary>The pane's role.</summary>
        public string? Role { get; set; }
        internal bool AriaMultiSelectable { get; set; }
        /// <summary>The pane's aria-label.</summary>
        public string? AriaLabel { get; set; }
        /// <summary>The pane's aria-labelledby.</summary>
        public string? AriaLabelledBy { get; set; }
        /// <summary>The pane's aria-describedby.</summary>
        public string? AriaDescribedBy { get; set; }
        /// <summary>The pane's aria-live.</summary>
        public string? AriaLive { get; set; }
        /// <summary>The pane's aria-atomic.</summary>
        public bool AriaAtomic { get; set; }
        /// <summary>The pane's aria-modal.</summary>
        public bool AriaModal { get; set; }
        /// <summary>The pane's dir.</summary>
        public string? Direction { get; set; }
        /// <summary>Keeps Tab inside the pane and focuses it on open (needs <c>assets/dnet.mjs</c>).</summary>
        public bool TrapFocus { get; set; }
        /// <summary>Returns focus to the previously focused element on close (with <see cref="TrapFocus"/>).</summary>
        public bool RestoreFocus { get; set; } = true;
        /// <summary>The element to focus first, by CSS selector.</summary>
        public string? InitialFocusSelector { get; set; }
        /// <summary>Extra classes for the backdrop.</summary>
        public string? BackdropClass { get; set; }
        /// <summary>Pane width.</summary>
        public string? Width { get; set; }
        /// <summary>Pane height.</summary>
        public string? Height { get; set; }
        /// <summary>Pane minimum width.</summary>
        public string? MinWidth { get; set; }
        /// <summary>Pane minimum height.</summary>
        public string? MinHeight { get; set; }
        /// <summary>Pane maximum width.</summary>
        public string? MaxWidth { get; set; }
        /// <summary>Pane maximum height.</summary>
        public string? MaxHeight { get; set; }
        /// <summary>Pane top margin.</summary>
        public string? MarginTop { get; set; }
        /// <summary>Pane bottom margin.</summary>
        public string? MarginBottom { get; set; }
        /// <summary>The Dnet component that opened the overlay.</summary>
        public ComponentType? ComponentType { get; set; }
        /// <summary>Global or connected placement.</summary>
        public PositionStrategy PositionStrategy { get; set; } = PositionStrategy.Global;
        /// <summary>The global placement.</summary>
        public GlobalPositionStrategyBuilder GlobalPositionStrategy { get; set; } = new();
        /// <summary>The connected placement.</summary>
        public FlexibleConnectedPositionStrategyBuilder FlexibleConnectedPositionStrategyBuilder { get; set; } = new();
    }
}

namespace Dnet.NetWasm.Components.Overlay.Infrastructure.Services
{
    using Dnet.NetWasm.Components.Overlay.Infrastructure.Enums;

    /// <summary>The result an overlay closes with.</summary>
    public sealed class OverlayResult
    {
        /// <summary>Why it closed.</summary>
        public CloseReason CloseReason { get; set; }
        /// <summary>Data the content returns.</summary>
        public object? ComponentData { get; set; }
        /// <summary>The overlay's id.</summary>
        public int OverlayReferenceId { get; set; }
        /// <summary>An action name the content returns.</summary>
        public string? CurrentAction { get; set; }
    }
}
