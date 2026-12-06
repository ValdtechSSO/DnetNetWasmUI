using System;
using NetWasm.UI;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Infrastructure;

/// <summary>
/// Applies a component's own class and style together with the caller's attributes. <c>Splat</c> joins
/// every <c>class</c> and <c>style</c> part (static or reactive) into one value in the order given, so
/// each component can keep Dnet.Blazor's order: <c>CssBuilder</c> components put their classes first,
/// <c>CombineClassNames</c> components put the caller's first.
/// </summary>
internal static class DnetAttributes
{
    /// <summary>The component's class (and style) first, then the caller's attributes.</summary>
    internal static Content OwnFirst(Content[] attributes, Func<string?> cssClass, Func<string?>? style = null)
    {
        var items = new Content[attributes.Length + (style is null ? 1 : 2)];
        var i = 0;
        items[i++] = Class(cssClass);
        if (style is not null) items[i++] = Style(style);
        Array.Copy(attributes, 0, items, i, attributes.Length);
        return Splat(items);
    }

    /// <summary>The caller's attributes first, then the component's class (and style).</summary>
    internal static Content CallerFirst(Content[] attributes, Func<string?> cssClass, Func<string?>? style = null)
    {
        var items = new Content[attributes.Length + (style is null ? 1 : 2)];
        Array.Copy(attributes, 0, items, 0, attributes.Length);
        var i = attributes.Length;
        items[i++] = Class(cssClass);
        if (style is not null) items[i] = Style(style);
        return Splat(items);
    }
}
