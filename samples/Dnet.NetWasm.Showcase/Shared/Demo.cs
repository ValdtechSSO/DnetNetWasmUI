using System;
using Dnet.NetWasm.Showcase.Localization;
using NetWasm.UI;
using NetWasm.UI.Routing;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Shared;

/// <summary>The Blazor sample's DemoPage: one heading, category, description and badge.</summary>
public sealed class DemoPage : Component
{
    public string Id { get; set; } = "";
    public Func<string> Title { get; set; } = () => "";
    public Func<string>? Category { get; set; }
    public Func<string>? Description { get; set; }
    public Func<string>? Badge { get; set; }
    public Slot? ChildContent { get; set; }

    /// <summary>Full width, with the content filling the rest of the page (data grids).</summary>
    public bool Fill { get; set; }

    /// <summary>Controls at the right of the header, after the badge (the Demos pages' "What makes it special").</summary>
    public Slot? Actions { get; set; }

    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var titleId = Id + "-title";
        return Div(Id(Id), Class(Fill ? "demo-page demo-page-fill" : "demo-page"), Attr("data-demo-page", () => Title()), Attr("aria-labelledby", titleId),
            Header(Class("demo-page-header"),
                Div(
                    P(Class("demo-eyebrow"), Text(() => Category?.Invoke() ?? s["Common.Components"])),
                    H1(Id(titleId), Class("demo-page-title"), Text(() => Title())),
                    Description is null ? Spread() : P(Class("demo-page-description"), Text(() => Description()))),
                Badge is null ? Spread() : Span(Class("demo-page-badge"), Text(() => Badge())),
                Actions is null ? Spread() : Div(Class("demo-page-actions"), Actions)),
            Div(Class("demo-page-content"), ChildContent is null ? Spread() : ChildContent));
    }
}

/// <summary>The Blazor sample's DemoCard: a titled surface with body and optional footer.</summary>
public sealed class DemoCard : Component
{
    public string? Id { get; set; }
    public Func<string>? Title { get; set; }
    public Func<string>? Eyebrow { get; set; }
    public Func<string>? Description { get; set; }
    public Slot? ChildContent { get; set; }
    public Slot? Footer { get; set; }

    protected override Node Build()
    {
        var titleId = (Id ?? UseId("demo-card")) + "-title";
        return Section(Id is null ? Spread() : Id(Id), Class("demo-card"),
            Title is null ? Spread() : Spread(Attr("data-demo-card", () => Title()), Attr("aria-labelledby", titleId)),
            Title is null ? Spread() : Html.Header(Class("demo-card-header"),
                Div(
                    Eyebrow is null ? Spread() : P(Class("demo-card-eyebrow"), Text(() => Eyebrow())),
                    H2(Id(titleId), Text(() => Title())),
                    Description is null ? Spread() : P(Class("demo-card-description"), Text(() => Description())))),
            Div(Class("demo-card-body"), ChildContent is null ? Spread() : ChildContent),
            Footer is null ? Spread() : Html.Footer(Class("demo-card-footer"), Footer));
    }
}

/// <summary>Short helpers for the ported demo pages.</summary>
internal static class DemoText
{
    /// <summary>The catalog text for <paramref name="key"/>, updated when the language changes.</summary>
    internal static Content T(this SampleLocalizer s, string key) => Text(() => s[key]);

    /// <summary>A Spanish/English source label translated with the sample catalog.</summary>
    internal static Content D(this SampleLocalizer s, string label) => Text(() => s.Text(label));

    /// <summary>A Slot with catalog text.</summary>
    internal static Slot TS(this SampleLocalizer s, string key) => new(() => Text(() => s[key]));

    /// <summary>
    /// The href of an app path for a plain link (a full page load, as in the Blazor sample): <c>/PillTabs</c> at the root,
    /// <c>/netwasm/PillTabs</c> when the showcase is served under that base path.
    /// </summary>
    internal static Content AppHref(string path) => Href(Router.Current?.Href(path) ?? path);
}
