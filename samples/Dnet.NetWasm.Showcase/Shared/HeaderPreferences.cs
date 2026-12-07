using System.Collections.Generic;
using Dnet.NetWasm.Components.Button;
using Dnet.NetWasm.Components.ConnectedPanel.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Enums;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Services;
using Dnet.NetWasm.Localization;
using Dnet.NetWasm.Showcase.Localization;
using NetWasm.UI;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Shared;

/// <summary>Port of samples/Dnet.Shared/Shared/HeaderThemeIcon.razor: the icon of a theme.</summary>
internal static class HeaderThemeIcon
{
    internal static Element Render(string theme)
    {
        Content Path(string d, string? fill = null, string? stroke = null, string? opacity = null) =>
            SvgEl("path", Spread(Attr("d", d), fill is null ? Spread() : Attr("fill", fill), stroke is null ? Spread() : Attr("stroke", stroke),
                opacity is null ? Spread() : Attr("fill-opacity", opacity)));
        Content Circle(string cx, string cy, string r, bool filled = false) =>
            SvgEl("circle", Attr("cx", cx), Attr("cy", cy), Attr("r", r), filled ? Spread(Attr("fill", "currentColor"), Attr("stroke", "none")) : Spread());

        var shapes = theme switch
        {
            "dark" => new[] { Path("M20.5 13.2A8.7 8.7 0 0 1 10.8 3.5a8.7 8.7 0 1 0 9.7 9.7Z") },
            "compact" => new[]
            {
                (Content)SvgEl("rect", Attr("x", "3.5"), Attr("y", "3.5"), Attr("width", "17"), Attr("height", "17"), Attr("rx", "3")),
                Path("M8 8h8M8 12h8M8 16h8"),
            },
            "high-contrast" => new[] { Circle("12", "12", "8.5"), Path("M12 3.5a8.5 8.5 0 0 1 0 17Z", "currentColor", "none") },
            "modern" => new[]
            {
                Path("M12 3.5a8.5 8.5 0 0 0 0 17h1.3a1.8 1.8 0 0 0 1.3-3l-.5-.5a1.3 1.3 0 0 1 .9-2.2h2a3.5 3.5 0 0 0 3.5-3.5A8 8 0 0 0 12 3.5Z"),
                Circle("7.5", "11", "1", true), Circle("10", "7.5", "1", true), Circle("14", "7.5", "1", true), Circle("17", "10.5", "1", true),
            },
            "liquid-glass" => new[] { Path("M12 3.5c3.4 4.1 5.8 7.3 5.8 10.2a5.8 5.8 0 0 1-11.6 0c0-2.9 2.4-6.1 5.8-10.2Z"), Path("M9.3 14.2a2.8 2.8 0 0 0 2.4 2.7") },
            "liquid-glass-dark" => new[]
            {
                Path("M12 3.5c3.4 4.1 5.8 7.3 5.8 10.2a5.8 5.8 0 0 1-11.6 0c0-2.9 2.4-6.1 5.8-10.2Z", "currentColor", null, ".28"),
                Path("M9.3 14.2a2.8 2.8 0 0 0 2.4 2.7"),
            },
            _ => new[] { Circle("12", "12", "4"), Path("M12 2v2m0 16v2M2 12h2m16 0h2M4.9 4.9l1.4 1.4m11.4 11.4 1.4 1.4M4.9 19.1l1.4-1.4M17.7 6.3l1.4-1.4") },
        };

        return SvgEl("svg", Class("header-theme-icon"), Attr("data-theme-icon", theme), Attr("width", "20"), Attr("height", "20"), Attr("viewBox", "0 0 24 24"),
            Attr("fill", "none"), Attr("stroke", "currentColor"), Attr("stroke-width", "1.7"), Attr("stroke-linecap", "round"), Attr("stroke-linejoin", "round"),
            Attr("aria-hidden", "true"), Attr("focusable", "false"), Spread(shapes));
    }
}

/// <summary>
/// Port of samples/Dnet.Shared/Shared/HeaderPreferencePanel.razor: the header's language or theme choices, opened in a connected
/// panel. Choosing closes the panel with the value (<see cref="CloseReason.Ok"/>); Close cancels.
/// </summary>
internal sealed class HeaderPreferencePanel : Component
{
    private sealed record PreferenceOption(string Value, string Spanish, string English);

    private static readonly PreferenceOption[] Languages = [new("es", "Español", "Español"), new("en", "English", "English")];

    private static readonly PreferenceOption[] Themes =
    [
        new("light", "Claro", "Light"),
        new("dark", "Oscuro", "Dark"),
        new("compact", "Compacto", "Compact"),
        new("high-contrast", "Alto contraste", "High contrast"),
        new("modern", "Moderno", "Modern"),
        new("liquid-glass", "Cristal líquido", "Liquid glass"),
        new("liquid-glass-dark", "Cristal líquido oscuro", "Liquid glass dark"),
    ];

    public OverlayReference? Reference { get; set; }

    public bool IsLanguage { get; set; }

    public string SelectedValue { get; set; } = string.Empty;

    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var localizer = Inject<DnetLocalizer>();
        var panels = Inject<IConnectedPanelService>();
        var panelId = IsLanguage ? "header-language-panel" : "header-theme-panel";
        var titleId = panelId + "-title";

        void Close(CloseReason reason, string? value) =>
            panels.Close(new OverlayResult { OverlayReferenceId = Reference?.GetOverlayReferenceId() ?? 0, CloseReason = reason, ComponentData = value! });

        var options = new List<Content>();
        foreach (var option in IsLanguage ? Languages : Themes)
        {
            var value = option.Value;
            var selected = value == SelectedValue || (!IsLanguage && value == "light" && string.IsNullOrEmpty(SelectedValue));
            options.Add(new DnetButton
            {
                Attributes = [Class("header-preference-option"), Attr("data-preference-value", value), Attr("aria-pressed", selected ? "true" : "false")],
                InitialFocus = selected,
                Variant = selected ? DnetButtonVariant.Filled : DnetButtonVariant.Outlined,
                OnClick = () => Close(CloseReason.Ok, value),
                IconContent = new Slot(() => IsLanguage
                    ? Span(Class("header-preference-language-code"), value.ToUpperInvariant())
                    : HeaderThemeIcon.Render(value)),
                ChildContent = new Slot(() => Spread(
                    Span(Class("header-preference-option-label"), Text(() => s.Text(option.English))),
                    selected
                        ? SvgEl("svg", Class("header-preference-selected"), Attr("width", "16"), Attr("height", "16"), Attr("viewBox", "0 0 16 16"), Attr("fill", "none"),
                            Attr("stroke", "currentColor"), Attr("stroke-width", "1.7"), Attr("aria-hidden", "true"), Attr("focusable", "false"),
                            SvgEl("path", Attr("d", "m3 8 3 3 7-7"), Attr("stroke-linecap", "round"), Attr("stroke-linejoin", "round")))
                        : Spread())),
            });
        }

        return Section(Id(panelId), Class("header-preference-panel"), Attr("role", "dialog"), Attr("aria-labelledby", titleId),
            Html.Header(Class("header-preference-heading"),
                P(Text(() => s.Text("Make it yours"))),
                H2(Id(titleId), Text(() => s.Text(IsLanguage ? "Component language" : "Appearance"))),
                Span(Text(() => s.Text(IsLanguage ? "Choose the language used by library controls." : "Choose how the application looks.")))),
            Div(Class("header-preference-options"), Attr("role", "group"), Attr("aria-labelledby", titleId), Spread(options.ToArray())),
            Html.Footer(Class("header-preference-footer"),
                new DnetButton
                {
                    Attributes = [Id(panelId + "-close")], Size = DnetButtonSize.Small, Variant = DnetButtonVariant.Outlined,
                    OnClick = () => Close(CloseReason.Cancel, null), ChildContent = new Slot(() => Text(() => localizer["Common.Close"])),
                }));
    }
}
