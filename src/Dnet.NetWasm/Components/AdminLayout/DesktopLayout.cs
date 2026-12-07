using System;
using Dnet.NetWasm.Components.AdminLayout.Infrastructure.Enums;
using Dnet.NetWasm.Components.AdminLayout.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.AdminLayout.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Enums;
using Dnet.NetWasm.Infrastructure;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.AdminLayout;

/// <summary>
/// The dashboard grid of the AdminLayout family: header, navigation column, content, footer and right column, with fixed,
/// hidden, minified and narrow-screen states. Port of Dnet.Blazor's <c>DesktopLayout</c>.
/// </summary>
/// <remarks>
/// <para>The parameters set the initial state, and set it again when they change. Messages sent through
/// <see cref="IThemeMessageService{T}"/> of <see cref="ThemeConfigData"/> change it afterwards, as in Dnet.Blazor: the header's
/// menu button, the navigation's close button, a menu link and the minifier send them. Dnet.Blazor also re-applies the
/// parameters whenever its parent renders again; here only a changed parameter does.</para>
/// <para>The minified state is kept in <c>localStorage["DnetBlazor"]</c> in Dnet.Blazor's format
/// (<c>{"currentUser":null,"rights":null,"isMinified":false}</c>). The app must load <c>dnet.mjs</c> (ADR-0006); without it the
/// state follows <see cref="IsMinified"/> and is not kept between visits.</para>
/// <para>Child components read the layout through <see cref="Current"/>, Dnet.Blazor's cascading value.</para>
/// </remarks>
public sealed partial class DesktopLayout
{
    /// <summary>The nearest layout (Dnet.Blazor cascades it), or null outside a layout.</summary>
    public static readonly Context<DesktopLayout?> Current = new("DesktopLayout", null);

    private readonly Signal<bool> isHeaderFixed = new(false);
    private readonly Signal<bool> isLeftColumnFixed = new(false);
    private readonly Signal<bool> showMinifier = new(false);
    private readonly Signal<bool> isMinified = new(false);
    private readonly Signal<bool> isHeaderHidden = new(false);
    private readonly Signal<bool> isFooterHidden = new(false);
    private readonly Signal<bool> isLeftColumnHidden = new(false);
    private readonly Signal<bool> isRightColumnHidden = new(false);
    private readonly Signal<bool> isDesktopMode = new(false);
    private readonly Signal<bool> isResponsiveMenu = new(false);
    private readonly Signal<string?> storageWrite = new(null);
    private IThemeMessageService<ThemeConfigData> messages = null!;
    private string? stored;
    private bool storageRead;
    private double windowWidth;

    /// <summary>The layout's parts: <c>DesktopHeader</c>, <c>DesktopLeftColumn</c>, <c>DesktopContent</c>, <c>DesktopFooter</c>, <c>DesktopRightColumn</c>.</summary>
    public Slot? ChildContent { get; set; }

    /// <summary>Fixes the header.</summary>
    public Prop<bool> IsHeaderFixed { get; set; } = false;

    /// <summary>Fixes the navigation column.</summary>
    public Prop<bool> IsLeftColumnFixed { get; set; } = false;

    /// <summary>Shows the minifier; the stored minified state then applies.</summary>
    public Prop<bool> ShowMinifier { get; set; } = false;

    /// <summary>The minified state when the minifier is hidden or nothing is stored.</summary>
    public Prop<bool> IsMinified { get; set; } = false;

    /// <summary>Hides the header.</summary>
    public Prop<bool> IsHeaderHidden { get; set; } = false;

    /// <summary>Hides the footer.</summary>
    public Prop<bool> IsFooterHidden { get; set; } = false;

    /// <summary>Hides the navigation column.</summary>
    public Prop<bool> IsLeftColumnHidden { get; set; } = false;

    /// <summary>Hides the right column.</summary>
    public Prop<bool> IsRightColumnHidden { get; set; } = false;

    /// <summary>Desktop mode (<c>desktop-layout</c>).</summary>
    public Prop<bool> IsDesktopMode { get; set; } = false;

    /// <summary>The minified state as stored, which the minifier toggles.</summary>
    internal bool StoredIsMinified => LayoutStorage.ReadMinified(stored) ?? false;

    /// <summary>Whether the navigation column is minified. Reading it in a template or effect follows it.</summary>
    public bool GetIsMinified() => isMinified.Value;

    /// <summary>The device class of the window width when the layout was mounted (≤768 mobile, ≤1024 tablet).</summary>
    public DeviceType GetDeviceType()
    {
        const int mobileWidth = 768;
        const int tabletWidth = 1024;
        if (windowWidth <= mobileWidth) return DeviceType.Mobile;
        if (windowWidth <= tabletWidth) return DeviceType.Tablet;
        return DeviceType.Desktop;
    }

    partial void OnInit()
    {
        messages = Inject<IThemeMessageService<ThemeConfigData>>();
        Provide(Current, this);
        new Effect(ApplyParameters);
        messages.OnMessage += MessageReceived;
        OnCleanup(() => messages.OnMessage -= MessageReceived);
        OnMount(() => windowWidth = Viewport().Width);
    }

    private void ApplyParameters()
    {
        var headerHidden = IsHeaderHidden.Value;
        var footerHidden = IsFooterHidden.Value;
        var leftHidden = IsLeftColumnHidden.Value;
        var rightHidden = IsRightColumnHidden.Value;
        var desktop = IsDesktopMode.Value;
        var headerFixed = IsHeaderFixed.Value;
        var leftFixed = IsLeftColumnFixed.Value;
        var minifier = ShowMinifier.Value;
        var minified = IsMinified.Value;
        Scheduler.Batch(() =>
        {
            isHeaderHidden.Value = headerHidden;
            isFooterHidden.Value = footerHidden;
            isLeftColumnHidden.Value = leftHidden;
            isRightColumnHidden.Value = rightHidden;
            isDesktopMode.Value = desktop;
            isHeaderFixed.Value = headerFixed;
            isLeftColumnFixed.Value = leftFixed;
            showMinifier.Value = minifier;
            if (!minifier) isMinified.Value = minified;
        });
    }

    // Dnet.Blazor's first OnAfterRenderAsync: the stored state applies when the minifier shows, otherwise the parameter is stored.
    private void StorageRead(DomEvent e)
    {
        if (storageRead) return;
        storageRead = true;
        stored = string.IsNullOrEmpty(e.Value) ? null : e.Value;
        var storedMinified = LayoutStorage.ReadMinified(stored);
        Scheduler.Batch(() =>
        {
            if (storedMinified is { } value && showMinifier.Peek())
            {
                isMinified.Value = value;
            }
            else
            {
                isMinified.Value = IsMinified.Value;
                Store(isMinified.Peek());
            }
        });
    }

    private void MessageReceived(ActionMessage<ThemeConfigData> message)
    {
        var data = message.Data;
        Scheduler.Batch(() =>
        {
            if (message.Emitter == ThemeMessageEmitter.DesktopMinifyMenu)
            {
                isMinified.Value = data.IsMinified;
                Store(data.IsMinified);
                return;
            }

            isHeaderHidden.Value = data.IsHeaderHidden;
            isFooterHidden.Value = data.IsFooterHidden;
            isLeftColumnHidden.Value = data.IsLeftColumnHidden;
            isDesktopMode.Value = data.IsDesktopMode;
            isHeaderFixed.Value = data.IsHeaderFixed && !data.IsHeaderHidden;
            isLeftColumnFixed.Value = data.IsLeftColumnFixed && !data.IsLeftColumnHidden;
            isResponsiveMenu.Value = data.IsResponsiveMenu;
            showMinifier.Value = data.ShowMinifier;
            if (LayoutStorage.ReadMinified(stored) is { } storedMinified) isMinified.Value = storedMinified;
            if (isLeftColumnHidden.Peek()) isMinified.Value = false;
        });
    }

    // Dnet.Blazor stores a new LocalStorageData with only IsMinified set.
    private void Store(bool minified)
    {
        stored = LayoutStorage.Write(minified);
        storageWrite.Value = stored;
    }

    private Content[] ContainerAttributes() => new[] { Spread(Splat(Attributes), Class(ContainerClass)) };

    private string ContainerClass() =>
        "dnet-grid-container " +
        (isResponsiveMenu.Value ? " responsive-menu" : "") +
        (isMinified.Value ? " minified" : "") +
        (isFooterHidden.Value && !isHeaderHidden.Value ? " hidden-footer" : "") +
        (isHeaderHidden.Value && !isFooterHidden.Value ? " hidden-header" : "") +
        (isHeaderHidden.Value && isFooterHidden.Value ? " hidden-footer-and-header" : "") +
        (isLeftColumnHidden.Value && !isRightColumnHidden.Value ? " hidden-left-column" : "") +
        (isRightColumnHidden.Value && !isLeftColumnHidden.Value ? " hidden-right-column" : "") +
        (isRightColumnHidden.Value && isLeftColumnHidden.Value ? " hidden-lateral-columns" : "") +
        (isDesktopMode.Value ? " desktop-layout" : "") +
        (isLeftColumnFixed.Value ? " fixed-left-column" : "") +
        (isHeaderFixed.Value ? " fixed-header" : "") +
        (!showMinifier.Value ? " hidden-minifier" : "");
}

/// <summary>Reads and writes Dnet.Blazor's <c>localStorage["DnetBlazor"]</c> JSON without a serializer.</summary>
internal static class LayoutStorage
{
    private const string Key = "\"isMinified\"";

    /// <summary>The stored <c>isMinified</c>, false when the object lacks it, or null when nothing is stored.</summary>
    internal static bool? ReadMinified(string? json)
    {
        if (json is null) return null;
        var text = json.Trim();
        if (text.Length == 0 || text == "null") return null;
        var at = text.IndexOf(Key, StringComparison.OrdinalIgnoreCase);
        if (at < 0) return false;
        var i = at + Key.Length;
        while (i < text.Length && (char.IsWhiteSpace(text[i]) || text[i] == ':')) i++;
        return string.CompareOrdinal(text, i, "true", 0, 4) == 0;
    }

    /// <summary>The JSON Dnet.Blazor's interop writes for a new <c>LocalStorageData</c> with <paramref name="minified"/>.</summary>
    internal static string Write(bool minified) =>
        "{\"currentUser\":null,\"rights\":null,\"isMinified\":" + (minified ? "true" : "false") + "}";
}
