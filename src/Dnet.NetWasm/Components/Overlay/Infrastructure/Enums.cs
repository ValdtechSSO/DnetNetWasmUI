namespace Dnet.NetWasm.Components.Overlay.Infrastructure.Enums
{
    /// <summary>Why an overlay closed.</summary>
    public enum CloseReason
    {
        /// <summary>Confirmed.</summary>
        Ok = 1,
        /// <summary>Dismissed (Escape, backdrop, outside pointer, close button).</summary>
        Cancel = 2,
        /// <summary>Applied.</summary>
        Apply = 3,
    }

    /// <summary>The viewport class an overlay adapts to (by window width: ≤768 mobile, ≤1024 tablet).</summary>
    public enum DeviceType
    {
        /// <summary>Up to 768px.</summary>
        Mobile,
        /// <summary>Up to 1024px.</summary>
        Tablet,
        /// <summary>Wider.</summary>
        Desktop,
    }

    /// <summary>A horizontal anchor of an origin or overlay.</summary>
    public enum HorizontalConnectionPos
    {
        /// <summary>The start edge (left in LTR).</summary>
        Start = 1,
        /// <summary>The centre.</summary>
        Center = 2,
        /// <summary>The end edge (right in LTR).</summary>
        End = 3,
    }

    /// <summary>A vertical anchor of an origin or overlay.</summary>
    public enum VerticalConnectionPos
    {
        /// <summary>The top edge.</summary>
        Top = 1,
        /// <summary>The centre.</summary>
        Center = 2,
        /// <summary>The bottom edge.</summary>
        Bottom = 3,
    }

    /// <summary>What happens to an overlay when the document scrolls.</summary>
    public enum OverlayScrollStrategy
    {
        /// <summary>Nothing.</summary>
        Noop,
        /// <summary>Connected overlays follow their origin.</summary>
        Reposition,
        /// <summary>The overlay closes (unless the scroll happens inside it).</summary>
        Close,
        /// <summary>The document cannot scroll while the overlay is open.</summary>
        Block,
    }

    /// <summary>How an overlay is placed.</summary>
    public enum PositionStrategy
    {
        /// <summary>Relative to the viewport (centred, top, left…).</summary>
        Global = 1,
        /// <summary>Next to an origin element, choosing the first preferred position that fits.</summary>
        FlexibleConnectedTo = 2,
    }
}

namespace Dnet.NetWasm
{
    /// <summary>The Dnet component that opened an overlay; it selects the mobile/tablet behaviour.</summary>
    public enum ComponentType
    {
        /// <summary>A dialog.</summary>
        Dialog = 1,
        /// <summary>A select panel.</summary>
        Select = 2,
        /// <summary>An autocomplete panel.</summary>
        Autocomplete = 3,
        /// <summary>A connected floating panel.</summary>
        ConnectedPanel = 4,
        /// <summary>A date picker.</summary>
        DatePicker = 5,
        /// <summary>A week date picker.</summary>
        DatePickerWeek = 6,
        /// <summary>A floating double list.</summary>
        FloatingDoubleList = 7,
        /// <summary>A floating panel.</summary>
        FloatingPanel = 8,
        /// <summary>A tooltip.</summary>
        ToolTip = 9,
        /// <summary>A toast.</summary>
        Toast = 10,
        /// <summary>A time picker.</summary>
        TimePicker = 11,
    }
}
