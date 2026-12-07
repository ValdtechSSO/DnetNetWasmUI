using NetWasm.UI;

namespace Dnet.NetWasm.Components.AdminLayout;

/// <summary>The navigation column of a <see cref="DesktopLayout"/>. Port of Dnet.Blazor's <c>DesktopLeftColumn</c>.</summary>
public sealed partial class DesktopLeftColumn
{
    /// <summary>The column content, usually a <see cref="DesktopNavigation"/>.</summary>
    public Slot? ChildContent { get; set; }
}
