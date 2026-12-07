# Dnet.NetWasm.Components.AdminLayout.Menu

Assembly `Dnet.NetWasm`. [Index](../README.md)

## MenuTree

```csharp
public sealed class MenuTree : Component
```

An entry of the AdminLayout menu: its link, the flyout used by the minified menu and, when open, its children. Port of Dnet.Blazor's `MenuTree`.

- `public MenuTree()`
- `public NavigationMenu Menu { get; set; }`: The entry.

## MenuTreeLink

```csharp
public sealed class MenuTreeLink : Component
```

An entry's link: a toggle for an entry with children, otherwise an in-app link that is active on its exact path. The texts follow the layout's minified state. Port of Dnet.Blazor's `MenuTreeLink`.

- `public MenuTreeLink()`
- `public NavigationMenu Menu { get; set; }`: The entry.
- `public Action<bool> OnLinkNodeClick { get; set; }`: Raised with the toggle's new state when the user opens or closes an entry with children.
- `public void CloseMenuNav()`: Closes the navigation on narrow screens. As in Dnet.Blazor, the message carries the default layout state.

## MenuTreeLinkHelper

```csharp
public sealed class MenuTreeLinkHelper : Component
```

The header of an entry's flyout in the minified menu: the entry's text, as a toggle or as an in-app link that is active on its path and the paths below it. Port of Dnet.Blazor's `MenuTreeLinkHelper`.

- `public MenuTreeLinkHelper()`
- `public NavigationMenu Menu { get; set; }`: The entry.
- `public Action<bool> OnLinkNodeClick { get; set; }`: Raised with the toggle's new state when the user clicks an entry with children.

## NavigationMenu

```csharp
public class NavigationMenu
```

An entry of the AdminLayout navigation menu and its children. Port of Dnet.Blazor's `NavigationMenu`.

- `public NavigationMenu()`
- `public List<NavigationMenu> Children { get; set; }`: The child entries.
- `public Slot CustomContent { get; set; }`: Content shown as the entry's image (Dnet.Blazor's `RenderFragment`).
- `public bool HasImage { get; set; }`: Shows the entry's image (without it the link carries `no-image`).
- `public string IconClass { get; set; }`: The icon's classes.
- `public bool IsNode { get; set; }`: A top-level entry: its flyout is placed beside it, and it shows `NavigationMenu.MinifiedText` when the menu is minified.
- `public string Link { get; set; }`: The app path the entry opens (entries without children).
- `public string LinkClass { get; set; }`: Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).
- `public int MenuId { get; set; }`: The entry's id.
- `public string MinifiedText { get; set; }`: The short text shown in the minified menu and in the tile.
- `public int ParentId { get; set; }`: The parent entry's id.
- `public string Redirect { get; set; }`: Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).
- `public List<string> Rights { get; set; }`: Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).
- `public string Text { get; set; }`: The entry's text.
- `public string Title { get; set; }`: Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).
