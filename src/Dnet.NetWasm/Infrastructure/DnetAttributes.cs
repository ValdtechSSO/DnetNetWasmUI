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

    /// <summary>
    /// For <c>@attributes="…"</c> in a template: the caller's attributes first, then the component's class (and
    /// style). A template's own <c>class</c> is always joined before the splat, so components that keep
    /// Dnet.Blazor's caller-first order (<c>CombineClassNames</c>) pass their class through this instead.
    /// </summary>
    internal static Content[] CallerFirstSet(Content[] attributes, Func<string?> cssClass, Func<string?>? style = null) =>
        new[] { CallerFirst(attributes, cssClass, style) };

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

    /// <summary>
    /// For <c>@attributes="…"</c> in a template, for Dnet.Blazor markup <c>class="…" @attributes="…"</c>: a class the
    /// caller passes replaces the component's (Blazor keeps the later attribute). A template's own <c>class</c> would
    /// be joined with the caller's instead.
    /// </summary>
    internal static Content[] ClassBeforeAttributes(string cssClass, Content[] attributes) =>
        new[] { Spread(Class(cssClass)), Splat(attributes) };

    /// <summary>
    /// For <c>@attributes="…"</c> in a template, for Dnet.Blazor components that add their class after the caller's
    /// attributes: the component's class replaces a class the caller passes.
    /// </summary>
    internal static Content[] ClassAfterAttributes(Content[] attributes, string cssClass) =>
        new[] { Spread(Splat(attributes), Class(cssClass)) };

    /// <summary>
    /// For <c>@attributes="…"</c> in a template: the component's inline style, applied on its own so that a null
    /// value removes the attribute as in Dnet.Blazor, then the caller's attributes. (A template joins its own
    /// <c>style</c> with the caller's and writes <c>style=""</c> when every part is empty.)
    /// </summary>
    internal static Content[] WithOwnStyle(Func<string?> style, Content[] attributes) =>
        new[] { Spread(Style(style)), Splat(attributes) };

    /// <summary>
    /// For <c>@attributes="…"</c> in a template: hands the element to <paramref name="onElement"/> when it is built,
    /// where <c>@ref</c> cannot be used (each row of an <c>@foreach</c> needs its own element).
    /// </summary>
    internal static Content OnElement(Action<Element> onElement) => Content.Of(new ElementCapture(onElement));

    private sealed class ElementCapture : IContent
    {
        private readonly Action<Element> onElement;

        public ElementCapture(Action<Element> onElement) => this.onElement = onElement;

        public void ApplyTo(Element parent) => onElement(parent);
    }
}
