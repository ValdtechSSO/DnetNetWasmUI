using NetWasm.UI;

namespace Dnet.NetWasm.Components.AdminLayout;

/// <summary>The content area of a <see cref="DesktopLayout"/> (<c>&lt;main&gt;</c>). Port of Dnet.Blazor's <c>DesktopContent</c>.</summary>
public sealed partial class DesktopContent
{
    /// <summary>The page content.</summary>
    public Slot? ChildContent { get; set; }
}
