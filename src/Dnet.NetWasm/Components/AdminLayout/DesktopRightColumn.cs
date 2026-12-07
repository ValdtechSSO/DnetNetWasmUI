using NetWasm.UI;

namespace Dnet.NetWasm.Components.AdminLayout;

/// <summary>The right column of a <see cref="DesktopLayout"/>. Port of Dnet.Blazor's <c>DesktopRightColumn</c>.</summary>
public sealed partial class DesktopRightColumn
{
    /// <summary>The column content.</summary>
    public Slot? ChildContent { get; set; }
}
