using System;
using System.Collections.Generic;
using System.Globalization;
using Dnet.NetWasm.Components.Button;
using Dnet.NetWasm.Components.Form;
using Dnet.NetWasm.Components.Select;
using Dnet.NetWasm.Components.Theme;
using Dnet.NetWasm.Showcase.Localization;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>
/// /theming — port of samples/Dnet.Shared/Pages/Theming.razor: the theme studio. It reads the document's theme settings,
/// overrides the primary colour, the space unit and the button radius on &lt;html&gt;, previews them and writes the CSS.
/// </summary>
/// <remarks>The Blazor sample watches <c>data-dnet-theme</c> with a MutationObserver; here the header and the studio share
/// <see cref="ShowcaseTheme"/>.</remarks>
public sealed class ThemingPage : Component
{
    private sealed record ThemeOption(string Value, string LabelKey);

    // The light theme is the document without a theme; the select needs a value it can show.
    private const string LightOption = "light";

    private static readonly (string Name, string Color)[] ColorPresets =
    [
        ("Indigo", "#5b5ce0"), ("Sky blue", "#4fc3f7"), ("Teal", "#0d9488"), ("Rose", "#e11d48"), ("Amber", "#d97706"),
    ];

    private static readonly List<ThemeOption> ThemeOptions =
    [
        new(LightOption, "Theming.Light"),
        new("dark", "Theming.Dark"),
        new("compact", "Theming.Compact"),
        new("high-contrast", "Theming.HighContrast"),
        new("modern", "Theming.Modern"),
        new("liquid-glass", "Theming.LiquidGlass"),
        new("liquid-glass-dark", "Theming.LiquidGlassDark"),
    ];

    private static readonly Template CopyIcon = new("<svg width=\"16\" height=\"16\" viewBox=\"0 0 24 24\" fill=\"none\" stroke=\"currentColor\" stroke-width=\"1.6\" aria-hidden=\"true\"><rect x=\"8\" y=\"8\" width=\"12\" height=\"12\" rx=\"2\" /><path d=\"M16 8V5a2 2 0 0 0-2-2H5a2 2 0 0 0-2 2v9a2 2 0 0 0 2 2h3\" /></svg>");

    private static bool IsSupportedTheme(string? theme) => theme is "" or "dark" or "compact" or "high-contrast" or "modern" or "liquid-glass" or "liquid-glass-dark";

    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var showcaseTheme = Inject<ShowcaseTheme>();

        // The studio first renders the code defaults; data-settings-ready marks when it shows the document's values.
        var theme = new Signal<string>("liquid-glass");
        var primaryColor = new Signal<string>("#5b5ce0");
        var spaceUnit = new Signal<int>(4);
        var radius = new Signal<int>(9999);
        var copyStatus = new Signal<string>(string.Empty);
        var workspaceName = new Signal<string>("Design system");
        var contactEmail = new Signal<string>("design@acme.com");
        var previewStatus = new Signal<string>(string.Empty);
        var settingsRead = new Signal<bool>(false);
        var alive = true;
        OnCleanup(() => alive = false);

        void ReadSettings() => Scheduler.Batch(() =>
        {
            var parts = ThemeStudioBrowser.ReadSettings().Split('|');
            theme.Value = parts[0];
            primaryColor.Value = parts[1];
            if (int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var space)) spaceUnit.Value = space;
            if (int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var corner)) radius.Value = corner;
            settingsRead.Value = true;
        });

        OnMount(ReadSettings);

        // The theme changed in the header (or here): show the document's values again (Blazor's OnThemeChanged).
        var seenTheme = showcaseTheme.Current.Peek();
        new Effect(() =>
        {
            var current = showcaseTheme.Current.Value;
            if (current == seenTheme) return;
            seenTheme = current;
            Scheduler.Batch(() =>
            {
                ReadSettings();
                copyStatus.Value = string.Empty;
            });
        });

        string ThemeName() => theme.Value switch
        {
            "dark" => "Dark", "compact" => "Compact", "high-contrast" => "High contrast", "modern" => "Modern",
            "liquid-glass" => "Liquid glass", "liquid-glass-dark" => "Liquid glass dark", _ => "Light",
        };

        string ThemeCss() =>
            (string.IsNullOrEmpty(theme.Value) ? ":root" : $"[data-dnet-theme=\"{theme.Value}\"]") + " {\n" +
            $"  --dnet-sys-primary: {primaryColor.Value};\n" +
            $"  --dnet-sys-space-unit: {spaceUnit.Value.ToString(CultureInfo.InvariantCulture)}px;\n" +
            $"  --dnet-btn-radius: {radius.Value.ToString(CultureInfo.InvariantCulture)}px;\n}}";

        string PrimaryForeground()
        {
            static double Channel(int value)
            {
                var n = value / 255d;
                return n <= .04045 ? n / 12.92 : Math.Pow((n + .055) / 1.055, 2.4);
            }

            var hex = primaryColor.Value;
            if (hex.Length <= 1 || !int.TryParse(hex.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb)) return "#ffffff";
            var luminance = .2126 * Channel((rgb >> 16) & 255) + .7152 * Channel((rgb >> 8) & 255) + .0722 * Channel(rgb & 255);
            return luminance > .179 ? "#000000" : "#ffffff";
        }

        string PrimaryButtonStyle() =>
            "--dnet-btn-background:var(--dnet-sys-primary);--dnet-btn-background-hover:color-mix(in srgb,var(--dnet-sys-primary) 85%,var(--dnet-sys-on-surface));" +
            $"--dnet-btn-foreground:{PrimaryForeground()};--dnet-btn-height:40px;";

        void ChangeTheme(string? selected)
        {
            var next = selected ?? string.Empty;
            if (!IsSupportedTheme(next)) return;
            var targetTheme = next.Length == 0 ? LightOption : next;
            var changed = !string.Equals(showcaseTheme.Current.Peek(), targetTheme, StringComparison.Ordinal);
            Scheduler.Batch(() =>
            {
                theme.Value = next;
                showcaseTheme.Set(targetTheme);
                if (!changed) ReadSettings();
                copyStatus.Value = string.Empty;
            });
        }

        void SetPrimaryColor(string? color)
        {
            if (color is null || color.Length != 7 || color[0] != '#'
                || !int.TryParse(color.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _)) return;
            Scheduler.Batch(() =>
            {
                primaryColor.Value = color.ToLowerInvariant();
                ThemeStudioBrowser.SetProperty("--dnet-sys-primary", primaryColor.Peek());
                copyStatus.Value = string.Empty;
            });
        }

        void ChangeSpaceUnit(string? value)
        {
            if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var unit)) return;
            Scheduler.Batch(() =>
            {
                spaceUnit.Value = Math.Clamp(unit, 2, 8);
                ThemeStudioBrowser.SetProperty("--dnet-sys-space-unit", spaceUnit.Peek().ToString(CultureInfo.InvariantCulture) + "px");
                copyStatus.Value = string.Empty;
            });
        }

        void SetRadius(int value) => Scheduler.Batch(() =>
        {
            radius.Value = value;
            ThemeStudioBrowser.SetProperty("--dnet-btn-radius", value.ToString(CultureInfo.InvariantCulture) + "px");
            copyStatus.Value = string.Empty;
        });

        void ResetTheme() => Scheduler.Batch(() =>
        {
            ThemeStudioBrowser.ResetOverrides();
            ReadSettings();
            copyStatus.Value = "Theme defaults restored.";
        });

        async void CopyTheme()
        {
            var css = ThemeCss();
            string status;
            try
            {
                await ThemeStudioBrowser.CopyText(css);
                status = "CSS copied to clipboard.";
            }
            catch (Exception)
            {
                status = "Could not copy. Select the CSS above to copy it manually.";
            }

            if (alive) Scheduler.Batch(() => copyStatus.Value = status);
        }

        void ResetPreview() => Scheduler.Batch(() =>
        {
            workspaceName.Value = "Design system";
            contactEmail.Value = "design@acme.com";
            previewStatus.Value = string.Empty;
        });

        // Keyed on the theme, as in the sample: the select reads its value when it is built.
        Node ThemeSelect(string current) => new DnetSelect<ThemeOption, string>
        {
            DefaultValue = string.IsNullOrEmpty(current) ? LightOption : current,
            ValueChanged = option => ChangeTheme(option == LightOption ? string.Empty : option),
            Items = ThemeOptions, ValueConverter = option => option.Value, DisplayValueConverter = option => s[option.LabelKey],
            DisabledClearButton = true, Width = null, ResponsiveLabel = new(() => s["Theming.Theme"]), AriaLabel = new(() => s["Theming.Theme"]),
        }.Render();

        Node ShapeOption(string id, int value, string sampleClass, string labelKey, Func<bool> pressed) =>
            Html.Button(Id(id), Attr("type", "button"), Class("theme-shape-option"), Attr("aria-pressed", () => pressed() ? "true" : "false"),
                OnClick(_ => SetRadius(value)), Span(Class("theme-shape-sample " + sampleClass), Attr("aria-hidden", "true")), s.T(labelKey));

        Node PaletteItem(string background, string nameKey, Func<string> value) =>
            Div(Class("theme-palette-item"), Div(Class("theme-palette-swatch"), Attr("style", "background:" + background + ";")),
                Span(Class("theme-palette-name"), s.T(nameKey)), Span(Class("theme-palette-value"), Text(value)));

        return El("section", Id("theme-studio"), Class("theme-studio"), Attr("aria-labelledby", "theme-studio-title"),
            Attr("data-settings-ready", () => settingsRead.Value ? "true" : null),
            Html.Header(Class("theme-studio-header"),
                Div(P(Class("theme-eyebrow"), s.T("Theming.DesignSystem")),
                    H1(Id("theme-studio-title"), Class("theme-title"), s.T("Theming.ThemeStudio")),
                    P(Class("theme-description"), s.T("Theming.CustomizeColorsSpacingAndShapePreviewChangesAs"))),
                Div(Class("theme-header-actions"),
                    new DnetButton
                    {
                        Variant = DnetButtonVariant.Outlined, OnClick = ResetTheme, Attributes = [Id("theme-reset"), Class("theme-secondary-action")],
                        ChildContent = s.TS("Theming.ResetChanges"),
                    },
                    new DnetButton
                    {
                        OnClick = CopyTheme, Attributes = [Id("theme-copy"), Class("theme-primary-action"), Attr("style", PrimaryButtonStyle)],
                        ChildContent = new Slot(() => Spread(CopyIcon.Clone().Root,
                            Span(Text(() => s.Display(copyStatus.Value.StartsWith("CSS copied", StringComparison.Ordinal) ? "Copied!" : "Copy CSS"))))),
                    })),
            Div(Class("theme-studio-layout"),
                El("aside", Class("theme-controls"), Attr("aria-labelledby", "theme-controls-title"),
                    Div(Class("theme-card"),
                        Div(Class("theme-card-header"),
                            H2(Id("theme-controls-title"), Class("theme-card-title"), s.T("Theming.Appearance")),
                            P(Class("theme-card-description"), s.T("Theming.StartWithAThemeThenMakeItYours"))),
                        Div(Id("theme-select"), Class("theme-control-group"), Attr("data-theme-value", () => theme.Value),
                            new DnetFormField
                            {
                                Label = new(() => s["Theming.Theme"]),
                                ChildContent = new Slot(() => Spread(Each(() => new[] { theme.Value }, current => current, ThemeSelect))),
                            }),
                        Div(Class("theme-control-group"),
                            Label(Class("theme-control-label"), Attr("for", "theme-primary-color"), s.T("Theming.PrimaryColor")),
                            Div(Class("theme-color-control"),
                                Input(Id("theme-primary-color"), Class("theme-color-input"), Attr("type", "color"), Value(() => primaryColor.Value),
                                    On("input", e => SetPrimaryColor(e.Value))),
                                Span(Class("theme-color-value"), Text(() => primaryColor.Value.ToUpperInvariant()))),
                            Div(Class("theme-color-presets"), Attr("aria-label", () => s["Theming.ColorPresets"]),
                                Spread(Array.ConvertAll(ColorPresets, preset => (Content)Html.Button(Attr("type", "button"), Class("theme-color-preset"),
                                    Attr("style", "background-color:" + preset.Color + ";"), Attr("aria-label", () => s.Text(preset.Name)),
                                    Attr("aria-pressed", () => primaryColor.Value.Equals(preset.Color, StringComparison.OrdinalIgnoreCase) ? "true" : "false"),
                                    OnClick(_ => SetPrimaryColor(preset.Color))))))),
                        El("hr", Class("theme-control-divider")),
                        Div(Class("theme-control-group"),
                            Label(Class("theme-control-label"), Attr("for", "theme-density"), s.T("Theming.DensityUnit"), " ",
                                Span(Class("theme-value-badge"), Text(() => s.Display(spaceUnit.Value) + " px"))),
                            Div(Class("theme-range-row"),
                                Input(Id("theme-density"), Class("theme-range"),
                                    Attr("style", () => "--_theme-density-fill:" + ((spaceUnit.Value - 2) * 100 / 6).ToString(CultureInfo.InvariantCulture) + "%;"),
                                    Attr("type", "range"), Attr("min", "2"), Attr("max", "8"), Attr("step", "1"),
                                    Value(() => spaceUnit.Value.ToString(CultureInfo.InvariantCulture)), On("input", e => ChangeSpaceUnit(e.Value)))),
                            Div(Class("theme-range-labels"), Span(s.T("Theming.Compact")), Span(s.T("Theming.Spacious")))),
                        Div(Class("theme-control-group"),
                            Span(Id("theme-shape-label"), Class("theme-control-label"), s.T("Theming.ButtonShape"), " ",
                                Span(Class("theme-value-badge"), Text(() => radius.Value >= 100 ? s.Text("Pill") : radius.Value.ToString(CultureInfo.InvariantCulture) + " px"))),
                            Div(Class("theme-shape-options"), Attr("role", "group"), Attr("aria-labelledby", "theme-shape-label"),
                                ShapeOption("theme-radius-square", 0, "theme-shape-square", "Theming.Square", () => radius.Value == 0),
                                ShapeOption("theme-radius-soft", 6, "theme-shape-soft", "Theming.Soft", () => radius.Value > 0 && radius.Value < 100),
                                ShapeOption("theme-radius-pill", 999, "theme-shape-pill", "Theming.Pill", () => radius.Value >= 100)))),
                    P(Class("theme-settings-note"), s.T("Theming.ChangesApplyAcrossTheExampleAppResetRestores"))),
                Div(Class("theme-preview-column"),
                    Div(Class("theme-preview-header"),
                        Span(Class("theme-preview-label"), s.T("Theming.ComponentPreview")),
                        Span(Class("theme-live-badge"), Span(Class("theme-live-dot"), Attr("aria-hidden", "true")), s.T("Theming.LivePreview"))),
                    Div(Class("theming-preview theme-preview-surface"),
                        Div(Class("theme-preview-toolbar"),
                            Div(Class("theme-preview-brand"), Span(Class("theme-preview-logo"), Attr("aria-hidden", "true"), s.T("Theming.D")), s.T("Theming.DnetWorkspace")),
                            Span(Class("theme-preview-theme"), Text(() => s.Display(ThemeName())))),
                        Div(Class("theme-preview-content"),
                            H2(Class("theme-preview-title"), s.T("Theming.WorkspaceSettings")),
                            P(Class("theme-preview-description"), s.T("Theming.AFewFamiliarComponentsStyledWithYourCurrent")),
                            Div(Class("theme-preview-form"),
                                new DnetFormField
                                {
                                    Label = new(() => s["Theming.WorkspaceName"]),
                                    ChildContent = new Slot(() => new DnetInputText { Value = workspaceName, Attributes = [Attr("aria-label", () => s["Theming.WorkspaceName"])] }.Render()),
                                },
                                new DnetFormField
                                {
                                    Label = new(() => s["Theming.ContactEmail"]),
                                    ChildContent = new Slot(() => new DnetInputText { Value = contactEmail, Attributes = [Attr("aria-label", () => s["Theming.ContactEmail"])] }.Render()),
                                }),
                            Div(Class("theme-preview-actions"),
                                new DnetButton
                                {
                                    OnClick = () => previewStatus.Value = "Preview saved.",
                                    Attributes = [Id("theme-preview-primary"), Class("theme-example-primary"), Attr("style", PrimaryButtonStyle)],
                                    ChildContent = s.TS("Theming.SaveChanges"),
                                },
                                new DnetButton
                                {
                                    Variant = DnetButtonVariant.Outlined, OnClick = ResetPreview,
                                    Attributes = [Id("theme-preview-secondary"), Class("theme-example-secondary")], ChildContent = s.TS("Theming.Cancel"),
                                },
                                Span(Class("theme-preview-status"), Attr("role", "status"), Text(() => s.Display(previewStatus.Value)))),
                            Div(Class("theme-palette"), Attr("aria-label", () => s["Theming.ThemePalette"]),
                                PaletteItem("var(--dnet-sys-primary)", "Theming.Primary", () => primaryColor.Value.ToUpperInvariant()),
                                PaletteItem("var(--dnet-sys-surface-raised)", "Theming.Surface", () => s["Theming.Raised"]),
                                PaletteItem("var(--dnet-sys-on-surface)", "Theming.Content", () => s["Theming.OnSurface"])))),
                    Div(Class("theme-scope-examples"),
                        El("article", Class("theme-scope-example"),
                            H2(Class("theme-scope-heading"), s.T("Theming.LocalOverrides")),
                            P(Class("theme-scope-description"), s.T("Theming.CustomizeASectionOrJustOneComponent")),
                            Div(Class("theme-scope-actions"), Attr("style", "--dnet-btn-background:#dfeff7;--dnet-btn-foreground:#12334a;"),
                                new DnetButton { ChildContent = s.TS("Theming.SubtreeOverride") },
                                new DnetButton
                                {
                                    Attributes = [Attr("style", "--dnet-btn-background:#a63636;--dnet-btn-foreground:#ffffff;")],
                                    ChildContent = s.TS("Theming.InstanceOverride"),
                                })),
                        new DnetThemeScope
                        {
                            Theme = "dark", Class = "theme-dark-example",
                            ChildContent = new Slot(() => El("article", Class("theme-scope-example"),
                                H2(Class("theme-scope-heading"), s.T("Theming.AnIndependentTheme")),
                                P(Class("theme-scope-description"), s.T("Theming.ADarkSectionEvenInsideALightInterface")),
                                Div(Class("theme-scope-actions"), new DnetButton { Variant = DnetButtonVariant.Outlined, ChildContent = s.TS("Theming.NestedDarkScope") }))),
                        }),
                    El("section", Class("theme-code-card"), Attr("aria-labelledby", "theme-code-title"),
                        Div(Class("theme-code-header"),
                            H2(Id("theme-code-title"), Class("theme-card-title"), s.T("Theming.YourThemeCSS")),
                            Span(Class("theme-preview-badge"), Text(() => s.Display(ThemeName())))),
                        El("pre", Id("theme-css-output"), Class("theme-code-output"), El("code", Text(ThemeCss))),
                        Div(Id("theme-copy-status"), Class("theme-copy-status"), Attr("role", "status"), Attr("aria-live", "polite"),
                            Text(() => s.Display(copyStatus.Value)))))));
    }
}
