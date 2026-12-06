using System;
using Dnet.NetWasm.Components.Spinner.Infrastructure;
using Dnet.NetWasm.Localization;
using NetWasm.UI;

namespace Dnet.NetWasm;

/// <summary>App registration for Dnet.NetWasm, the counterpart of Dnet.Blazor's <c>AddDnetBlazor</c>.</summary>
public static class DnetServices
{
    /// <summary>
    /// Registers the Dnet services for one app: the localizer (Spanish by default) and the spinner
    /// service. Pass the services to
    /// <c>BrowserApp.Start(root, services)</c>.
    /// </summary>
    public static Services AddDnet(this Services services, string defaultCulture = "es-ES")
    {
        if (services is null) throw new ArgumentNullException(nameof(services));
        return services
            .AddDnetLocalization(defaultCulture)
            .Add<ISpinnerService>(new SpinnerService());
    }
}
