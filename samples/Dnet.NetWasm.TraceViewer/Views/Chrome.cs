using NetWasm.UI;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.TraceViewer.Views;

/// <summary>The pieces both screens share: the brand, the icons, and the language and theme switches.</summary>
internal static class Chrome
{
    public const string Upload = "M12 16V4m0 0-4 4m4-4 4 4M4 15v4a1 1 0 0 0 1 1h14a1 1 0 0 0 1-1v-4";
    public const string Play = "M8 5.5v13l10.5-6.5z";
    public const string Sun = "M12 3v2m0 14v2m9-9h-2M5 12H3m15.4-6.4-1.4 1.4M7 17l-1.4 1.4m12.8 0L17 17M7 7 5.6 5.6M12 8a4 4 0 1 0 0 8 4 4 0 0 0 0-8z";
    public const string Moon = "M20 14.2A8 8 0 0 1 9.8 4 8 8 0 1 0 20 14.2z";
    public const string Close = "M6 6l12 12M18 6 6 18";
    public const string ChevronRight = "M9 6l6 6-6 6";
    public const string ChevronDown = "M6 9l6 6 6-6";
    public const string Search = "M11 4a7 7 0 1 0 0 14 7 7 0 0 0 0-14zm9 16-4.2-4.2";
    public const string Copy = "M9 9h11v11H9zM5 15V4h11";
    public const string Check = "M5 12.5l4.5 4.5L19 7.5";
    public const string Lock = "M7.5 11V8a4.5 4.5 0 0 1 9 0v3M6 11h12v9H6z";
    public const string Chip = "M9 3v3m6-3v3M9 18v3m6-3v3M3 9h3m-3 6h3m12-6h3m-3 6h3M7 7h10v10H7z";
    public const string Bolt = "M13 3 5 13.5h6L10 21l9-11h-6.2z";
    public const string Expand = "M4 10V4h6M20 14v6h-6M4 4l6 6m10 10-6-6";
    public const string Flame = "M12 3c1 3.5 5 5.5 5 10a5 5 0 0 1-10 0c0-1.8.8-3.2 2-4.2.2 1.7 1 2.7 2 3.2-.5-3 0-6 1-9z";

    public static Node Icon(string path, string className = "tv-icon") =>
        SvgEl("svg", Attr("viewBox", "0 0 24 24"), Attr("class", className), Attr("fill", "none"), Attr("stroke", "currentColor"),
            Attr("stroke-width", "1.8"), Attr("stroke-linecap", "round"), Attr("stroke-linejoin", "round"), Attr("aria-hidden", "true"),
            SvgEl("path", Attr("d", path)));

    /// <summary>The mark is a small flame graph: three stacked frames, the application's code on top.</summary>
    public static Node Brand() =>
        Div(Class("tv-brand"),
            SvgEl("svg", Attr("viewBox", "0 0 28 28"), Attr("class", "tv-brand-mark"), Attr("aria-hidden", "true"),
                SvgEl("rect", Attr("x", "3"), Attr("y", "18"), Attr("width", "22"), Attr("height", "6"), Attr("rx", "1.6"), Attr("class", "tv-mark-framework")),
                SvgEl("rect", Attr("x", "3"), Attr("y", "11"), Attr("width", "15"), Attr("height", "6"), Attr("rx", "1.6"), Attr("class", "tv-mark-app")),
                SvgEl("rect", Attr("x", "3"), Attr("y", "4"), Attr("width", "8"), Attr("height", "6"), Attr("rx", "1.6"), Attr("class", "tv-mark-app"))),
            Span(Class("tv-brand-name"), "Trace Viewer"),
            Span(Class("tv-brand-tag"), ".NET"));

    public static Node LanguageSwitch(Ui ui)
    {
        Node Choice(string language, string label) =>
            Button(Type("button"), Class(() => ui.Language == language ? "is-on" : null),
                Attr("aria-pressed", () => ui.Language == language ? "true" : "false"),
                OnClick(() =>
                {
                    ui.SetLanguage(language);
                    TraceBrowser.SetLanguage(language);
                }), label);
        return Div(Class("tv-segmented"), Attr("role", "group"), Attr("aria-label", () => ui.T("Idioma", "Language")),
            Choice("es", "ES"), Choice("en", "EN"));
    }

    public static Node ThemeSwitch(Ui ui, TraceStore store) =>
        Button(Type("button"), Class("tv-icon-button"),
            Attr("aria-label", () => store.Theme.Value == "dark" ? ui.T("Cambiar al tema claro", "Switch to the light theme") : ui.T("Cambiar al tema oscuro", "Switch to the dark theme")),
            Attr("title", () => store.Theme.Value == "dark" ? ui.T("Tema claro", "Light theme") : ui.T("Tema oscuro", "Dark theme")),
            OnClick(() =>
            {
                store.Theme.Value = store.Theme.Peek() == "dark" ? "light" : "dark";
                TraceBrowser.SetTheme(store.Theme.Peek());
            }),
            When(() => store.Theme.Value == "dark", () => Icon(Sun), () => Icon(Moon)));
}
