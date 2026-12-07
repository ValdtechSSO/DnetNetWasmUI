# Dnet.NetWasm.Components.AdminLayout

Assembly `Dnet.NetWasm`. [Index](../README.md)

## DesktopContent

```csharp
public sealed class DesktopContent : Component
```

The content area of a `DesktopLayout` (`<main>`). Port of Dnet.Blazor's `DesktopContent`.

- `public DesktopContent()`
- `public Slot ChildContent { get; set; }`: The page content.

## DesktopFooter

```csharp
public sealed class DesktopFooter : Component
```

The footer of a `DesktopLayout`. Port of Dnet.Blazor's `DesktopFooter`.

- `public DesktopFooter()`
- `public Slot ChildContent { get; set; }`: The footer content.

## DesktopHeader

```csharp
public sealed class DesktopHeader : Component
```

The header of a `DesktopLayout`, with the button that opens the navigation on narrow screens. Port of Dnet.Blazor's `DesktopHeader`.

- `public DesktopHeader()`
- `public Slot ChildContent { get; set; }`: The header content.
- `public void ShowMenuNav()`: Opens the navigation (`responsive-menu`). As in Dnet.Blazor, the message carries the default layout state.

## DesktopLayout

```csharp
public sealed class DesktopLayout : Component
```

The dashboard grid of the AdminLayout family: header, navigation column, content, footer and right column, with fixed, hidden, minified and narrow-screen states. Port of Dnet.Blazor's `DesktopLayout`.

- `public DesktopLayout()`
- `public Slot ChildContent { get; set; }`: The layout's parts: `DesktopHeader`, `DesktopLeftColumn`, `DesktopContent`, `DesktopFooter`, `DesktopRightColumn`.
- `public Prop<bool> IsDesktopMode { get; set; }`: Desktop mode (`desktop-layout`).
- `public Prop<bool> IsFooterHidden { get; set; }`: Hides the footer.
- `public Prop<bool> IsHeaderFixed { get; set; }`: Fixes the header.
- `public Prop<bool> IsHeaderHidden { get; set; }`: Hides the header.
- `public Prop<bool> IsLeftColumnFixed { get; set; }`: Fixes the navigation column.
- `public Prop<bool> IsLeftColumnHidden { get; set; }`: Hides the navigation column.
- `public Prop<bool> IsMinified { get; set; }`: The minified state when the minifier is hidden or nothing is stored.
- `public Prop<bool> IsRightColumnHidden { get; set; }`: Hides the right column.
- `public Prop<bool> ShowMinifier { get; set; }`: Shows the minifier; the stored minified state then applies.
- `public DeviceType GetDeviceType()`: The device class of the window width when the layout was mounted (≤768 mobile, ≤1024 tablet).
- `public bool GetIsMinified()`: Whether the navigation column is minified. Reading it in a template or effect follows it.
- `public static readonly Context<DesktopLayout> Current`: The nearest layout (Dnet.Blazor cascades it), or null outside a layout.

## DesktopLeftColumn

```csharp
public sealed class DesktopLeftColumn : Component
```

The navigation column of a `DesktopLayout`. Port of Dnet.Blazor's `DesktopLeftColumn`.

- `public DesktopLeftColumn()`
- `public Slot ChildContent { get; set; }`: The column content, usually a `DesktopNavigation`.

## DesktopMinifyMenu

```csharp
public sealed class DesktopMinifyMenu : Component
```

The minifier of a `DesktopLayout`: a click toggles the navigation column between full and minified. Port of Dnet.Blazor's `DesktopMinifyMenu`.

- `public DesktopMinifyMenu()`
- `public bool AllowMinified { get; set; }`: Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).
- `public void Toggle()`: Toggles the minified state, unless the layout hides the minifier (`ShowMinifier` false).

## DesktopNavigation

```csharp
public sealed class DesktopNavigation : Component
```

The navigation of a `DesktopLayout`: company content, the menu and the minifier, with the button that closes it on narrow screens. Port of Dnet.Blazor's `DesktopNavigation`.

- `public DesktopNavigation()`
- `public Slot CompanyChildContent { get; set; }`: The company's logo or name.
- `public Slot MenuChildContent { get; set; }`: The menu, usually a `DesktopNavigationMenu`.
- `public Slot MinifierChildContent { get; set; }`: The minifier, usually a `DesktopMinifyMenu`.
- `public void HideMenuNav()`: Closes the navigation on narrow screens. As in Dnet.Blazor, the message carries the default layout state.

## DesktopNavigationMenu

```csharp
public sealed class DesktopNavigationMenu : Component
```

The navigation menu: a `MenuTree` per entry. Port of Dnet.Blazor's `DesktopNavigationMenu`.

- `public DesktopNavigationMenu()`
- `public Prop<List<NavigationMenu>> Menus { get; set; }`: The top-level entries.

## DesktopRightColumn

```csharp
public sealed class DesktopRightColumn : Component
```

The right column of a `DesktopLayout`. Port of Dnet.Blazor's `DesktopRightColumn`.

- `public DesktopRightColumn()`
- `public Slot ChildContent { get; set; }`: The column content.
