using System.Collections.Generic;
using NetWasm.UI;

namespace Dnet.NetWasm.Components.AdminLayout.Menu;

/// <summary>An entry of the AdminLayout navigation menu and its children. Port of Dnet.Blazor's <c>NavigationMenu</c>.</summary>
/// <remarks>As in Dnet.Blazor, <see cref="Children"/> must not be null: give an empty list to an entry without children.</remarks>
public class NavigationMenu
{
    /// <summary>The entry's id.</summary>
    public int MenuId { get; set; }

    /// <summary>The parent entry's id.</summary>
    public int ParentId { get; set; }

    /// <summary>A top-level entry: its flyout is placed beside it, and it shows <see cref="MinifiedText"/> when the menu is minified.</summary>
    public bool IsNode { get; set; }

    /// <summary>The entry's text.</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>The short text shown in the minified menu and in the tile.</summary>
    public string MinifiedText { get; set; } = string.Empty;

    /// <summary>The app path the entry opens (entries without children).</summary>
    public string Link { get; set; } = string.Empty;

    /// <summary>Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).</summary>
    public string LinkClass { get; set; } = string.Empty;

    /// <summary>Shows the entry's image (without it the link carries <c>no-image</c>).</summary>
    public bool HasImage { get; set; }

    /// <summary>Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).</summary>
    public string Redirect { get; set; } = string.Empty;

    /// <summary>Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>The icon's classes.</summary>
    public string IconClass { get; set; } = string.Empty;

    /// <summary>The child entries.</summary>
    public List<NavigationMenu>? Children { get; set; }

    /// <summary>Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).</summary>
    public List<string> Rights { get; set; } = new();

    /// <summary>Content shown as the entry's image (Dnet.Blazor's <c>RenderFragment</c>).</summary>
    public Slot? CustomContent { get; set; }
}
