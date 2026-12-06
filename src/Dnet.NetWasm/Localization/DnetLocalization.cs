using System;
using NetWasm.UI;

namespace Dnet.NetWasm.Localization;

/// <summary>Registration and lookup of the Dnet localizer.</summary>
public static class DnetLocalization
{
    /// <summary>
    /// Registers a <see cref="DnetLocalizer"/> for the app, optionally with another initial culture.
    /// Equivalent to Dnet.Blazor's <c>AddDnetLocalization</c>.
    /// </summary>
    public static Services AddDnetLocalization(this Services services, string defaultCulture = "es-ES")
    {
        if (services is null) throw new ArgumentNullException(nameof(services));
        return services.Add(new DnetLocalizer(defaultCulture));
    }

    /// <summary>
    /// The registered localizer, or the immutable Spanish fallback when the app registered none.
    /// Call it while a component builds (it reads the component's services).
    /// </summary>
    public static DnetLocalizer Resolve() =>
        Html.TryInject<DnetLocalizer>(out var localizer) ? localizer : DnetLocalizer.SpanishFallback;
}
