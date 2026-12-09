using System;
using System.Globalization;
using Dnet.NetWasm.Components.AdminLayout.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.AdminLayout.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Enums;
using NetWasm.UI;
using static NetWasm.UI.Html;
using NetWasm.UI.Reactive;

namespace Dnet.NetWasm.Components.AdminLayout.Menu;

/// <summary>
/// An entry of the AdminLayout menu: its link, the flyout used by the minified menu and, when open, its children. Port of
/// Dnet.Blazor's <c>MenuTree</c>.
/// </summary>
/// <remarks>
/// On pointer over, the flyout is placed beside the entry: a top-level entry (<see cref="NavigationMenu.IsNode"/>) uses its
/// viewport rectangle, as Dnet.Blazor's <c>getBoundingClientRect</c>; a child entry uses its offset from the parent entry's flyout,
/// where Dnet.Blazor reads <c>offsetTop</c>/<c>offsetLeft</c> from the element's offset parent.
/// </remarks>
public sealed partial class MenuTree
{
    internal static readonly Context<MenuTree?> Parent = new("MenuTree", null);

    private readonly Signal<bool> isOpen = new(false);
    private readonly Signal<string?> top = new(null);
    private readonly Signal<string?> left = new(null);
    private IThemeMessageService<ThemeConfigData> messages = null!;
    private DesktopLayout? layout;
    private MenuTree? parentTree;

    /// <summary>The entry.</summary>
    public NavigationMenu? Menu { get; set; }

    partial void OnInit()
    {
        messages = Inject<IThemeMessageService<ThemeConfigData>>();
        layout = Use(DesktopLayout.Current);
        parentTree = Use(Parent);
        Provide(Parent, this);
        messages.OnMessage += MessageReceived;
        OnCleanup(() => messages.OnMessage -= MessageReceived);
    }

    private bool HasChildren() => Menu is not null && Menu.Children!.Count > 0;

    private string HelperClass() => "positioning-helper" + (isOpen.Value ? " open" : "");

    private string HelperStyle() => "top: " + top.Value + "; left: " + left.Value;

    private void GetParentPosition()
    {
        if (Menu is not null && Menu.IsNode)
        {
            var rect = parent.GetRect();
            Set(Px(rect.Top), Px(rect.Left + rect.Width));
            return;
        }

        var box = parent.GetRect();
        var origin = parentTree?.helper.GetRect() ?? new global::NetWasm.UI.Dom.Rect(0, 0, 0, 0);
        var offsetTop = (int)Math.Round(box.Top - origin.Top);
        var offsetLeft = (int)Math.Round(box.Left - origin.Left);
        var offsetWidth = (int)Math.Round(box.Width);
        Set(offsetTop.ToString(CultureInfo.InvariantCulture) + "px", (offsetLeft + offsetWidth).ToString(CultureInfo.InvariantCulture) + "px");
    }

    private void Set(string newTop, string newLeft) => Scheduler.Batch(() =>
    {
        top.Value = newTop;
        left.Value = newLeft;
    });

    private static string Px(double value) => value.ToString(CultureInfo.InvariantCulture) + "px";

    private void OnLinkNodeClicked(bool isNodeOpen) => isOpen.Value = isNodeOpen;

    // Dnet.Blazor closes the entry on any layout message, except on desktop-wide windows.
    private void MessageReceived(ActionMessage<ThemeConfigData> message)
    {
        if (layout is not null && layout.GetDeviceType() != DeviceType.Desktop) Scheduler.Batch(() => isOpen.Value = false);
    }
}
