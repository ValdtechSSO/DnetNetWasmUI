using System;
using Dnet.NetWasm.Components.AdminLayout.Infrastructure.Enums;
using Dnet.NetWasm.Components.AdminLayout.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.AdminLayout.Infrastructure.Models;
using NetWasm.UI;
using static NetWasm.UI.Html;
using NetWasm.UI.Reactive;

namespace Dnet.NetWasm.Components.AdminLayout.Menu;

/// <summary>
/// An entry's link: a toggle for an entry with children, otherwise an in-app link that is active on its exact path. The texts
/// follow the layout's minified state. Port of Dnet.Blazor's <c>MenuTreeLink</c>.
/// </summary>
/// <remarks>
/// As in Dnet.Blazor, a layout message (the minifier, the header or navigation buttons, a link) shows the toggle closed again,
/// while the entry's children stay as they were on desktop-wide windows (<see cref="MenuTree"/>).
/// </remarks>
public sealed partial class MenuTreeLink
{
    private readonly Signal<bool> isOpen = new(false);
    private IThemeMessageService<ThemeConfigData> messages = null!;
    private DesktopLayout? layout;

    /// <summary>The entry.</summary>
    public NavigationMenu? Menu { get; set; }

    /// <summary>Raised with the toggle's new state when the user opens or closes an entry with children.</summary>
    public Action<bool>? OnLinkNodeClick { get; set; }

    /// <summary>Closes the navigation on narrow screens. As in Dnet.Blazor, the message carries the default layout state.</summary>
    public void CloseMenuNav() => messages.SendMessage(new ActionMessage<ThemeConfigData>
    {
        Emitter = ThemeMessageEmitter.DefaultComponent,
        Data = new ThemeConfigData { IsResponsiveMenu = false },
    });

    partial void OnInit()
    {
        messages = Inject<IThemeMessageService<ThemeConfigData>>();
        layout = Use(DesktopLayout.Current);
        messages.OnMessage += MessageReceived;
        OnCleanup(() => messages.OnMessage -= MessageReceived);
    }

    private string LinkClass() => Menu is not null && Menu.HasImage ? "dnet-tree-cmp-link" : "dnet-tree-cmp-link no-image";

    private bool HasIcon() => !string.IsNullOrEmpty(Menu!.IconClass);

    private bool HasMinifiedText() => !string.IsNullOrEmpty(Menu!.MinifiedText);

    private string? ImageClass() => HasIcon() ? "has-image" : null;

    // The full text shows unless the menu is minified, where child entries keep it; without a layout only the short text shows.
    private bool ShowsText() => layout is not null && (!layout.GetIsMinified() || !Menu!.IsNode);

    // A toggle entry shows its full text (and tile) only while the layout is not minified.
    private bool Full() => layout is not null && !layout.GetIsMinified();

    // A link's tile shows with the full text, outside the minified menu, when there is no icon or custom content.
    private bool ShowsTile() => ShowsText() && !layout!.GetIsMinified() && HasMinifiedText();

    // NavLink joins the element's class ("" without an icon) and " active".
    private string NavLinkClass() => (HasIcon() ? "has-image" : "") + (MenuLinks.IsActive(Menu!.Link, prefix: false) ? " active" : "");

    private string? AriaCurrent() => MenuLinks.IsActive(Menu!.Link, prefix: false) ? "page" : null;

    // Keep class="" on inactive links without an icon. NwUi's class merge drops empty values.
    private Content[] LinkAttributes() => new[] { Spread(Class(NavLinkClass)), MenuLinks.Navigation(Menu!.Link) };

    private void Toggle()
    {
        if (layout is not null && layout.GetIsMinified()) return;
        isOpen.Value = !isOpen.Peek();
        OnLinkNodeClick?.Invoke(isOpen.Peek());
    }

    private void MessageReceived(ActionMessage<ThemeConfigData> message) => Scheduler.Batch(() => isOpen.Value = false);
}
