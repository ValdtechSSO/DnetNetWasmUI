using Dnet.NetWasm.Components.AdminLayout.Infrastructure.Enums;
using Dnet.NetWasm.Components.AdminLayout.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.AdminLayout.Infrastructure.Models;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.AdminLayout;

/// <summary>
/// The header of a <see cref="DesktopLayout"/>, with the button that opens the navigation on narrow screens. Port of Dnet.Blazor's
/// <c>DesktopHeader</c>.
/// </summary>
public sealed partial class DesktopHeader
{
    private DnetLocalizer localizer = null!;
    private IThemeMessageService<ThemeConfigData> messages = null!;

    /// <summary>The header content.</summary>
    public Slot? ChildContent { get; set; }

    /// <summary>Opens the navigation (<c>responsive-menu</c>). As in Dnet.Blazor, the message carries the default layout state.</summary>
    public void ShowMenuNav() => messages.SendMessage(new ActionMessage<ThemeConfigData>
    {
        Emitter = ThemeMessageEmitter.DefaultComponent,
        Data = new ThemeConfigData { IsResponsiveMenu = true },
    });

    partial void OnInit()
    {
        localizer = DnetLocalization.Resolve();
        messages = Inject<IThemeMessageService<ThemeConfigData>>();
    }
}
