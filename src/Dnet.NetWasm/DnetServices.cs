using System;
using Dnet.NetWasm.Components.AdminLayout.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.AdminLayout.Infrastructure.Models;
using Dnet.NetWasm.Components.AdminLayout.Infrastructure.Services;
using Dnet.NetWasm.Components.ConnectedPanel.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.ConnectedPanel.Infrastructure.Services;
using Dnet.NetWasm.Components.Dialog.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Dialog.Infrastructure.Services;
using Dnet.NetWasm.Components.FloatingPanel.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.FloatingPanel.Infrastructure.Services;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Services;
using Dnet.NetWasm.Components.Spinner.Infrastructure;
using Dnet.NetWasm.Components.Toast.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Tooltip.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Tooltip.Infrastructure.Services;
using Dnet.NetWasm.Components.Toast.Infrastructure.Services;
using Dnet.NetWasm.Localization;
using NetWasm.UI;

namespace Dnet.NetWasm;

/// <summary>App registration for Dnet.NetWasm, the counterpart of Dnet.Blazor's <c>AddDnetBlazor</c>.</summary>
public static class DnetServices
{
    /// <summary>
    /// Registers the Dnet services for one app: the localizer (Spanish by default), the spinner service,
    /// the overlay service, the overlay-based services (dialogs, toasts, tooltips, connected and floating panels) and the admin
    /// layout's message service (<c>IThemeMessageService&lt;ThemeConfigData&gt;</c>). Pass the services to
    /// <c>BrowserApp.Start(root, services)</c> and place one <c>DnetOverlay</c> in the root layout.
    /// </summary>
    public static Services AddDnet(this Services services, string defaultCulture = "es-ES")
    {
        if (services is null) throw new ArgumentNullException(nameof(services));
        var overlays = new OverlayService();
        return services
            .AddDnetLocalization(defaultCulture)
            .Add<ISpinnerService>(new SpinnerService())
            .Add<IOverlayService>(overlays)
            .Add<IDialogService>(new DialogService(overlays))
            .Add<IToastService>(new ToastService(overlays))
            .Add<ITooltipService>(new TooltipService(overlays))
            .Add<IConnectedPanelService>(new ConnectedPanelService(overlays))
            .Add<IFloatingPanelService>(new FloatingPanelService(overlays))
            .Add<IThemeMessageService<ThemeConfigData>>(new ThemeMessageService<ThemeConfigData>());
    }
}
