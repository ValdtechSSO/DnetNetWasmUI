using System;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Theme;

/// <summary>
/// Applies a theme to its content (<c>data-dnet-theme</c>) and to the overlays its pickers, selects and autocompletes open,
/// which are placed outside it. Port of Dnet.Blazor's <c>DnetThemeScope</c>.
/// </summary>
/// <remarks>Dnet.Blazor cascades the theme name as <c>DnetThemeScope</c>; the port provides it as a context.</remarks>
public sealed partial class DnetThemeScope
{
    /// <summary>The theme name of the nearest scope, read when an overlay opens.</summary>
    internal static readonly Context<Func<string?>?> Current = new("DnetThemeScope", null);

    /// <summary>The theme applied to the content, such as <c>dark</c> or <c>liquid-glass</c>.</summary>
    public Prop<string?> Theme { get; set; } = (string?)null;

    /// <summary>Extra classes for the root element.</summary>
    public Prop<string?> Class { get; set; } = (string?)null;

    /// <summary>The themed content.</summary>
    public Slot? ChildContent { get; set; }

    partial void OnInit() => Provide(Current, () => Theme.Value);
}
