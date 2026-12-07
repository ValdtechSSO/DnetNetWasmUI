using System.Collections.Generic;
using Dnet.NetWasm.Components.AdminLayout.Menu;
using NetWasm.UI;

namespace Dnet.NetWasm.Components.AdminLayout;

/// <summary>The navigation menu: a <see cref="MenuTree"/> per entry. Port of Dnet.Blazor's <c>DesktopNavigationMenu</c>.</summary>
public sealed partial class DesktopNavigationMenu
{
    /// <summary>The top-level entries.</summary>
    public Prop<List<NavigationMenu>> Menus { get; set; } = new(new List<NavigationMenu>());
}
