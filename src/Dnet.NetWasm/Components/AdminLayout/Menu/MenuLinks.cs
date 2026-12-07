using System;
using NetWasm.UI;
using NetWasm.UI.Dom;
using NetWasm.UI.Routing;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.AdminLayout.Menu;

/// <summary>What the menu's links take from Blazor's <c>NavLink</c>: in-app navigation and the active state.</summary>
internal static class MenuLinks
{
    /// <summary>The browser URL of an app path, prefixed with the router's base path.</summary>
    internal static string Href(string link) => Router.Current?.Href(link) ?? link;

    /// <summary>Routes a plain click through the router; modified and middle clicks reach the browser.</summary>
    internal static Content Navigation(string link) => On("click", e =>
    {
        if (e.IsPlainClick) Router.Current?.Navigate(link, false);
    }, ListenerFlags.PreventDefaultPlainClick);

    /// <summary>
    /// Whether the link matches the current path, as Blazor's <c>NavLink</c>: ignoring case, the query and the fragment, and a
    /// trailing slash; with <paramref name="prefix"/> (<c>NavLinkMatch.Prefix</c>) also any path below it, and <c>/</c> matches every
    /// path. Reading it in a binding follows navigation.
    /// </summary>
    internal static bool IsActive(string link, bool prefix)
    {
        var router = Router.Current;
        if (router is null || string.IsNullOrEmpty(link)) return false;
        var path = router.Path.Value;
        var end = path.IndexOfAny(QueryOrFragment);
        if (end >= 0) path = path.Substring(0, end);
        if (Same(path, link) || Same(path + "/", link) || Same(path, link + "/")) return true;
        if (!prefix) return false;
        if (link.EndsWith("/", StringComparison.Ordinal)) return path.StartsWith(link, StringComparison.OrdinalIgnoreCase);
        return path.StartsWith(link + "/", StringComparison.OrdinalIgnoreCase);
    }

    private static readonly char[] QueryOrFragment = { '?', '#' };

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
