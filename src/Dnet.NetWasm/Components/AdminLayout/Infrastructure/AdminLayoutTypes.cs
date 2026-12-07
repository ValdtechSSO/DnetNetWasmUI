using System;
using System.Collections.Generic;
using Dnet.NetWasm.Components.AdminLayout.Infrastructure.Enums;
using Dnet.NetWasm.Components.AdminLayout.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.AdminLayout.Infrastructure.Models;

namespace Dnet.NetWasm.Components.AdminLayout.Infrastructure.Enums
{
    /// <summary>Who sent a layout message.</summary>
    public enum ThemeMessageEmitter
    {
        /// <summary>Any component other than the minifier: the message carries the whole layout state.</summary>
        DefaultComponent = 1,

        /// <summary>The <c>DesktopMinifyMenu</c>: the message carries only the minified state.</summary>
        DesktopMinifyMenu = 2,
    }
}

namespace Dnet.NetWasm.Components.AdminLayout.Infrastructure.Models
{
    /// <summary>A layout message: who sent it and the state it carries.</summary>
    public class ActionMessage<T>
    {
        /// <summary>Who sent the message.</summary>
        public ThemeMessageEmitter Emitter { get; set; }

        /// <summary>The state the message carries.</summary>
        public T Data { get; set; } = default!;
    }

    /// <summary>The layout state a message sets on <c>DesktopLayout</c>.</summary>
    public class ThemeConfigData
    {
        /// <summary>Desktop mode (<c>desktop-layout</c>).</summary>
        public bool IsDesktopMode { get; set; } = true;

        /// <summary>Hides the footer.</summary>
        public bool IsFooterHidden { get; set; }

        /// <summary>Hides the header.</summary>
        public bool IsHeaderHidden { get; set; }

        /// <summary>Hides the navigation column.</summary>
        public bool IsLeftColumnHidden { get; set; }

        /// <summary>The navigation column shows only short texts and icons.</summary>
        public bool IsMinified { get; set; }

        /// <summary>Fixes the header.</summary>
        public bool IsHeaderFixed { get; set; }

        /// <summary>Fixes the navigation column.</summary>
        public bool IsLeftColumnFixed { get; set; }

        /// <summary>Opens the navigation on narrow screens (<c>responsive-menu</c>).</summary>
        public bool IsResponsiveMenu { get; set; }

        /// <summary>Shows the minifier.</summary>
        public bool ShowMinifier { get; set; } = true;
    }

    /// <summary>An element's <c>getBoundingClientRect()</c>. Kept for compatibility with Dnet.Blazor's interop models.</summary>
    public class ClientRectValues
    {
        /// <summary>The left edge.</summary>
        public double X { get; set; }

        /// <summary>The top edge.</summary>
        public double Y { get; set; }

        /// <summary>The width.</summary>
        public double Width { get; set; }

        /// <summary>The height.</summary>
        public double Height { get; set; }

        /// <summary>The top edge.</summary>
        public double Top { get; set; }

        /// <summary>The bottom edge.</summary>
        public double Bottom { get; set; }

        /// <summary>The left edge.</summary>
        public double Left { get; set; }

        /// <summary>The right edge.</summary>
        public double Right { get; set; }
    }

    /// <summary>An element's offset box. Kept for compatibility with Dnet.Blazor's interop models.</summary>
    public class ElementOffsets
    {
        /// <summary>The width.</summary>
        public int OffsetWidth { get; set; }

        /// <summary>The height.</summary>
        public int OffsetHeight { get; set; }

        /// <summary>The top, relative to the offset parent.</summary>
        public int OffsetTop { get; set; }

        /// <summary>The left, relative to the offset parent.</summary>
        public int OffsetLeft { get; set; }
    }
}

namespace Dnet.NetWasm.Components.AdminLayout.Infrastructure.HelperClasses
{
    /// <summary>What Dnet.Blazor's layout keeps in <c>localStorage["DnetBlazor"]</c>. The port reads and writes only <see cref="IsMinified"/>.</summary>
    public class LocalStorageData
    {
        /// <summary>The signed-in user (not used by the layout).</summary>
        public CurrentUser? CurrentUser { get; set; }

        /// <summary>The user's rights (not used by the layout).</summary>
        public Rights? Rights { get; set; }

        /// <summary>The navigation column is minified.</summary>
        public bool IsMinified { get; set; }
    }

    /// <summary>A signed-in user, as Dnet.Blazor declares it.</summary>
    public class CurrentUser
    {
        /// <summary>The user name.</summary>
        public string? UserName { get; set; }

        /// <summary>The first name.</summary>
        public string? Name { get; set; }

        /// <summary>The last name.</summary>
        public string? LastName { get; set; }

        /// <summary>Whether the user has every right.</summary>
        public bool IsInGodRole { get; set; }

        /// <summary>The user's token.</summary>
        public string? Token { get; set; }
    }

    /// <summary>A user's rights, as Dnet.Blazor declares them.</summary>
    public class Rights
    {
        /// <summary>The right names.</summary>
        public List<string> Values { get; set; } = new();
    }
}

namespace Dnet.NetWasm.Components.AdminLayout.Infrastructure.Interfaces
{
    /// <summary>Carries layout messages between the AdminLayout components (header, navigation, minifier, menu) and <c>DesktopLayout</c>.</summary>
    public interface IThemeMessageService<T>
    {
        /// <summary>Raised for every message.</summary>
        event Action<ActionMessage<T>>? OnMessage;

        /// <summary>Sends a message to every subscriber.</summary>
        void SendMessage(ActionMessage<T> actionMessage);
    }
}

namespace Dnet.NetWasm.Components.AdminLayout.Infrastructure.Services
{
    /// <summary>The default <see cref="IThemeMessageService{T}"/>: a plain event.</summary>
    public class ThemeMessageService<T> : IThemeMessageService<T>
    {
        /// <inheritdoc />
        public event Action<ActionMessage<T>>? OnMessage;

        /// <inheritdoc />
        public void SendMessage(ActionMessage<T> actionMessage) => OnMessage?.Invoke(actionMessage);
    }
}
