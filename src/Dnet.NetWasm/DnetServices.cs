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
    /// layout's message service (<c>IThemeMessageService&lt;ThemeConfigData&gt;</c>). Services other than the localizer are
    /// created lazily on first injection. Pass the services to <c>BrowserApp.Start(root, services)</c> and place one
    /// <c>DnetOverlay</c> in the root layout.
    /// </summary>
    public static Services AddDnet(this Services services, string defaultCulture = "es-ES")
    {
        if (services is null) throw new ArgumentNullException(nameof(services));
        return services
            .AddDnetLocalization(defaultCulture)
            .AddDnetSpinner()
            .AddDnetOverlays()
            .AddDnetAdminLayout();
    }

    /// <summary>Registers the global <see cref="ISpinnerService"/> lazily on first injection.</summary>
    public static Services AddDnetSpinner(this Services services)
    {
        if (services is null) throw new ArgumentNullException(nameof(services));
        return services.AddLazy<ISpinnerService>(() => new SpinnerService());
    }

    /// <summary>
    /// Registers <see cref="IOverlayService"/> and the overlay-based services (<see cref="IDialogService"/>,
    /// <see cref="IToastService"/>, <see cref="ITooltipService"/>, <see cref="IConnectedPanelService"/> and
    /// <see cref="IFloatingPanelService"/>) lazily on first injection.
    /// </summary>
    public static Services AddDnetOverlays(this Services services)
    {
        if (services is null) throw new ArgumentNullException(nameof(services));
        return services
            .AddLazy<IOverlayService>(() => new OverlayService())
            .AddLazy<IDialogService>(() => new DialogService(Html.Inject<IOverlayService>()))
            .AddLazy<IToastService>(() => new ToastService(Html.Inject<IOverlayService>()))
            .AddLazy<ITooltipService>(() => new TooltipService(Html.Inject<IOverlayService>()))
            .AddLazy<IConnectedPanelService>(() => new ConnectedPanelService(Html.Inject<IOverlayService>()))
            .AddLazy<IFloatingPanelService>(() => new FloatingPanelService(Html.Inject<IOverlayService>()));
    }

    /// <summary>Registers the admin layout's theme message service lazily on first injection.</summary>
    public static Services AddDnetAdminLayout(this Services services)
    {
        if (services is null) throw new ArgumentNullException(nameof(services));
        return services.AddLazy<IThemeMessageService<ThemeConfigData>>(() => new ThemeMessageService<ThemeConfigData>());
    }
}
