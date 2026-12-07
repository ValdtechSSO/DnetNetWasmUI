using Dnet.NetWasm.Components.AdminLayout.Infrastructure.Enums;
using Dnet.NetWasm.Components.AdminLayout.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.AdminLayout.Infrastructure.Models;
using NetWasm.UI;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.AdminLayout;

/// <summary>
/// The navigation of a <see cref="DesktopLayout"/>: company content, the menu and the minifier, with the button that closes it on
/// narrow screens. Port of Dnet.Blazor's <c>DesktopNavigation</c>.
/// </summary>
public sealed partial class DesktopNavigation
{
    private IThemeMessageService<ThemeConfigData> messages = null!;

    /// <summary>The company's logo or name.</summary>
    public Slot? CompanyChildContent { get; set; }

    /// <summary>The menu, usually a <see cref="DesktopNavigationMenu"/>.</summary>
    public Slot? MenuChildContent { get; set; }

    /// <summary>The minifier, usually a <see cref="DesktopMinifyMenu"/>.</summary>
    public Slot? MinifierChildContent { get; set; }

    /// <summary>Closes the navigation on narrow screens. As in Dnet.Blazor, the message carries the default layout state.</summary>
    public void HideMenuNav() => messages.SendMessage(new ActionMessage<ThemeConfigData>
    {
        Emitter = ThemeMessageEmitter.DefaultComponent,
        Data = new ThemeConfigData { IsResponsiveMenu = false },
    });

    partial void OnInit() => messages = Inject<IThemeMessageService<ThemeConfigData>>();
}
