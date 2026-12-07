using Dnet.NetWasm.Components.AdminLayout.Infrastructure.Enums;
using Dnet.NetWasm.Components.AdminLayout.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.AdminLayout.Infrastructure.Models;
using NetWasm.UI;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.AdminLayout;

/// <summary>
/// The minifier of a <see cref="DesktopLayout"/>: a click toggles the navigation column between full and minified. Port of
/// Dnet.Blazor's <c>DesktopMinifyMenu</c>.
/// </summary>
/// <remarks>
/// Dnet.Blazor reads the stored state after every render and toggles it; the port toggles the layout's stored state, which the
/// layout keeps up to date. The layout stores the new state when it receives the message.
/// </remarks>
public sealed partial class DesktopMinifyMenu
{
    private IThemeMessageService<ThemeConfigData> messages = null!;
    private DesktopLayout? layout;
    private bool minified;

    /// <summary>Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).</summary>
    public bool AllowMinified { get; set; }

    /// <summary>Toggles the minified state, unless the layout hides the minifier (<c>ShowMinifier</c> false).</summary>
    public void Toggle()
    {
        if (layout is not null && !layout.ShowMinifier.Value) return;
        minified = !(layout?.StoredIsMinified ?? minified);
        messages.SendMessage(new ActionMessage<ThemeConfigData>
        {
            Emitter = ThemeMessageEmitter.DesktopMinifyMenu,
            Data = new ThemeConfigData { IsMinified = minified },
        });
    }

    partial void OnInit()
    {
        messages = Inject<IThemeMessageService<ThemeConfigData>>();
        layout = Use(DesktopLayout.Current);
    }
}
