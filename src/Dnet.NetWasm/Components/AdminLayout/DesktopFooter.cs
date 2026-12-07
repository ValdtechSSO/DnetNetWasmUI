using NetWasm.UI;

namespace Dnet.NetWasm.Components.AdminLayout;

/// <summary>The footer of a <see cref="DesktopLayout"/>. Port of Dnet.Blazor's <c>DesktopFooter</c>.</summary>
public sealed partial class DesktopFooter
{
    /// <summary>The footer content.</summary>
    public Slot? ChildContent { get; set; }
}
