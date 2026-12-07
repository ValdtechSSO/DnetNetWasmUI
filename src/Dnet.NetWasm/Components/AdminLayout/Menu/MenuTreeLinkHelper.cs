using System;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.AdminLayout.Menu;

/// <summary>
/// The header of an entry's flyout in the minified menu: the entry's text, as a toggle or as an in-app link that is active on its
/// path and the paths below it. Port of Dnet.Blazor's <c>MenuTreeLinkHelper</c>.
/// </summary>
public sealed partial class MenuTreeLinkHelper
{
    private readonly Signal<bool> isOpen = new(false);

    /// <summary>The entry.</summary>
    public NavigationMenu? Menu { get; set; }

    /// <summary>Raised with the toggle's new state when the user clicks an entry with children.</summary>
    public Action<bool>? OnLinkNodeClick { get; set; }

    private string LinkClass() => Menu is not null && Menu.HasImage ? "dnet-tree-cmp-link" : "dnet-tree-cmp-link no-image";

    // NavLink renders class="active" only while active (the element has no class of its own). Applied on its own so that null
    // removes the attribute (a template's class is joined with the splat and would give class="").
    private string? NavLinkClass() => MenuLinks.IsActive(Menu!.Link, prefix: true) ? "active" : null;

    private string? AriaCurrent() => MenuLinks.IsActive(Menu!.Link, prefix: true) ? "page" : null;

    private Content[] LinkAttributes() => new[] { Spread(Class(NavLinkClass)), MenuLinks.Navigation(Menu!.Link) };

    private void Toggle()
    {
        isOpen.Value = !isOpen.Peek();
        OnLinkNodeClick?.Invoke(isOpen.Peek());
    }
}
