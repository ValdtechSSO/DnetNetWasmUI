using System.Collections.Generic;
using Dnet.NetWasm.Components.AdminLayout;
using Dnet.NetWasm.Components.AdminLayout.Menu;
using Dnet.NetWasm.Components.Button;
using Dnet.NetWasm.Components.ConnectedPanel.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.ConnectedPanel.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Enums;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Services;
using Dnet.NetWasm.Components.Spinner;
using Dnet.NetWasm.Localization;
using Dnet.NetWasm.Showcase.Localization;
using Dnet.NetWasm.Showcase.Pages;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using NetWasm.UI.Routing;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase;

/// <summary>
/// The showcase shell, a port of samples/Dnet.Shared/Shared/MainLayout.razor: the overlay container, then the AdminLayout dashboard
/// with the sample's menu, the header's language and theme panels, the routed page with the global spinner, and the footer.
/// </summary>
/// <remarks>
/// The root is a <c>display: contents</c> element (a component has one root), so the overlay container and the dashboard grid lay
/// out as the direct children of <c>#app</c> that they are in the Blazor sample.
/// </remarks>
public sealed class App : Component
{
    private const string AppVersion = "0.1.0-preview.1";
    private const string PreferenceButtonStyle = "--dnet-btn-height:44px;--dnet-btn-min-width:44px;--dnet-btn-padding:0;--dnet-btn-radius:50%;";

    protected override Node Build()
    {
        var localizer = Inject<DnetLocalizer>();
        var s = Inject<SampleLocalizer>();
        var showcaseTheme = Inject<ShowcaseTheme>();
        var panels = Inject<IConnectedPanelService>();
        var theme = showcaseTheme.Current;
        var openPreference = new Signal<string?>(null);   // "language", "theme" or null
        OverlayReference? preferencePanel = null;
        var disposed = false;

        string Language() => localizer.Culture.Language == "en" ? "en" : "es";
        string LanguageName(string language) => language == "en" ? "English" : "Español";
        string ThemeName(string name) => name switch
        {
            "light" => s.Text("Light"),
            "dark" => s.Text("Dark"),
            "compact" => s.Text("Compact"),
            "high-contrast" => s.Text("High contrast"),
            "modern" => s.Text("Modern"),
            "liquid-glass" => s.Text("Liquid glass"),
            "liquid-glass-dark" => s.Text("Liquid glass dark"),
            _ => name,
        };

        void PreferenceClosed(OverlayResult result, bool isLanguage)
        {
            preferencePanel = null;
            if (disposed) return;
            Scheduler.Batch(() =>
            {
                openPreference.Value = null;
                if (result.CloseReason != CloseReason.Ok || result.ComponentData is not string selected) return;
                if (isLanguage)
                {
                    if (selected is not ("es" or "en")) return;
                    localizer.SetCulture(selected == "en" ? "en-US" : "es-ES");
                    BrowserPreferences.SetLanguage(localizer.Culture.Name);
                }
                else
                {
                    showcaseTheme.Set(selected);
                }
            });
        }

        void TogglePreference(bool isLanguage, Element trigger)
        {
            var wasOpen = preferencePanel?.IsAttached == true && openPreference.Peek() == (isLanguage ? "language" : "theme");
            preferencePanel?.Detach();
            if (wasOpen) return;

            var selected = isLanguage ? Language() : theme.Peek();
            var reference = panels.Open(r => new HeaderPreferencePanel { Reference = r, IsLanguage = isLanguage, SelectedValue = selected }.Render(), trigger,
                new ConnectedPanelConfig { Width = "280px", Height = "auto" });
            if (reference.Config is { } config)
            {
                config.TrapFocus = true;
                config.InitialFocusSelector = ".header-preference-option[aria-pressed=true]";
            }

            reference.Close += result => PreferenceClosed(result, isLanguage);
            preferencePanel = reference;
            openPreference.Value = isLanguage ? "language" : "theme";
        }

        // The sample's SyncUrlAsync, after every navigation and preference change.
        new Effect(() =>
        {
            _ = Router.Current?.Path.Value;
            BrowserPreferences.SyncPreferencesUrl(theme.Value, Language());
        });

        OnCleanup(() =>
        {
            disposed = true;
            preferencePanel?.Dispose();
        });

        Element languageTrigger = null!;
        Element themeTrigger = null!;
        languageTrigger = Div(Id("dnet-language-selector"), Class("dnet-dashboard-preference"),
            new DnetButton
            {
                Variant = DnetButtonVariant.Outlined, OnClick = () => TogglePreference(true, languageTrigger),
                Attributes =
                [
                    Style(PreferenceButtonStyle), Attr("aria-label", () => s.Text("Component language")),
                    Attr("title", () => s.Text("Language") + ": " + LanguageName(Language())), Attr("aria-haspopup", "dialog"),
                    Attr("aria-expanded", () => openPreference.Value == "language" ? "true" : "false"),
                    Attr("aria-controls", () => openPreference.Value == "language" ? "header-language-panel" : null),
                ],
                ChildContent = new Slot(() => Span(Class("dnet-dashboard-language-code"), Text(() => Language().ToUpperInvariant()))),
            });
        themeTrigger = Div(Id("dnet-theme-selector"), Class("dnet-dashboard-preference"),
            new DnetButton
            {
                Variant = DnetButtonVariant.Outlined, OnClick = () => TogglePreference(false, themeTrigger),
                Attributes =
                [
                    Style(PreferenceButtonStyle), Attr("aria-label", () => s.Text("Application theme")),
                    Attr("title", () => s.Text("Theme") + ": " + ThemeName(theme.Value)), Attr("aria-haspopup", "dialog"),
                    Attr("aria-expanded", () => openPreference.Value == "theme" ? "true" : "false"),
                    Attr("aria-controls", () => openPreference.Value == "theme" ? "header-theme-panel" : null),
                ],
                ChildContent = new Slot(() => Each(() => new[] { theme.Value }, name => name, HeaderThemeIcon.Render)),
            });

        return Div(Style("display: contents"), Attr("data-showcase-root", "true"),
            // The Blazor sample's MainLayout places <DnetOverlay BaseZindex="1100"> before the layout.
            new DnetOverlay { BaseZindex = 1100 },
            new DesktopLayout
            {
                IsLeftColumnHidden = false, IsRightColumnHidden = true, IsFooterHidden = false, IsHeaderHidden = false, ShowMinifier = true, IsDesktopMode = true,
                Attributes = [Style("--dnet-dash-header-height:65px;")],
                ChildContent = new Slot(() => Spread(
                    new DesktopLeftColumn
                    {
                        ChildContent = new Slot(() => new DesktopNavigation
                        {
                            CompanyChildContent = null,
                            MenuChildContent = new Slot(() => new DesktopNavigationMenu { Menus = BuildMenu() }.Render()),
                            MinifierChildContent = new Slot(() => new DesktopMinifyMenu().Render()),
                        }.Render()),
                    },
                    new DesktopHeader
                    {
                        ChildContent = new Slot(() => Div(Class("dnet-desktop-header-content"),
                            Div(Class("dnet-desktop-header-left"),
                                Div(Id("logo-group"), Class("dnet-dashboard-left-container"),
                                    Div(
                                        Div(Id("app-tenant-dp"), Span("Datalnet NetWasm.UI Components")),
                                        Div(Id("app-tenant-name"), Style("font-size: 0.625rem;display: flex;justify-content: flex-start;"), Span(AppVersion))))),
                            Div(Class("dnet-desktop-header-right"),
                                Div(Class("dnet-dashboard-right-container"),
                                    Div(Class("dnet-dashboard-preferences"), languageTrigger, themeTrigger),
                                    Div(Class("dnet-dashboard-user-data"),
                                        Div(Style("display: flex;justify-content: flex-end;"), Span(Class("dnet-dashboard-person-name"), "PersonName")),
                                        Div(Style("display: flex;justify-content: flex-end;"), Span(Class("dnet-dashboard-user-name"), "UserName"))),
                                    Div(Class("dnet-dashboard-icon-wrapper"),
                                        Span(Class("dnet-dashboard-icon dnet-dashboard-icon-default"), Attr("unselectable", "on"))))))),
                    },
                    new DesktopContent
                    {
                        ChildContent = new Slot(() => Spread(
                            new DnetSpinner { CanRun = true, BindToView = true, ShowMask = true, DebounceTime = 250 },
                            Pages())),
                    },
                    new DesktopFooter { ChildContent = new Slot(() => Footer()) },
                    new DesktopRightColumn())),
            });
    }

    private static Routes Pages() =>
        Routes(NotFound,
            Route("/", () => new HomePage().Render()),
            Route("/Buttons", () => new ButtonsPage().Render()),
            Route("/Badge", () => new BadgePage().Render()),
            Route("/Skeleton", () => new SkeletonPage().Render()),
            Route("/Spinner", () => new SpinnerPage().Render()),
            Route("/SlideToggle", () => new SlideTogglePage().Render()),
            Route("/Chips", () => new ChipsPage().Render()),
            Route("/Spoiler", () => new SpoilerPage().Render()),
            Route("/Timeline", () => new TimelinePage().Render()),
            Route("/Expansion", () => new ExpansionPage().Render()),
            Route("/Tabs", () => new TabsPage().Render()),
            Route("/PillTabs", () => new PillTabsPage().Render()),
            Route("/Checkbox", () => new CheckboxPage().Render()),
            Route("/RadioButton", () => new RadioButtonPage().Render()),
            Route("/Slider", () => new SliderPage().Render()),
            Route("/Dialog", () => new DialogPage().Render()),
            Route("/Toast", () => new ToastPage().Render()),
            Route("/Tooltip", () => new TooltipPage().Render()),
            Route("/ConnectedPanel", () => new ConnectedPanelPage().Render()),
            Route("/FloatingPanel", () => new FloatingPanelPage().Render()),
            Route("/InputText", () => new InputTextPage().Render()),
            Route("/Select", () => new SelectPage().Render()),
            Route("/Autocomplete", () => new AutocompletePage().Render()),
            Route("/FormValidation", () => new FormValidationPage().Render()),
            Route("/List", () => new ListPage().Render()),
            Route("/DoubleList", () => new DoubleListPage().Render()),
            Route("/PickList", () => new PickListPage().Render()),
            Route("/PickList/controlled-rejection", () => new PickListControlledInputProbePage().Render()),
            Route("/PickList/selection-filter", () => new PickListSelectionFilterPage().Render()),
            Route("/List/fixed-height", () => new ListHeightPage().Render()),
            Route("/Stepper", () => new StepperPage().Render()),
            Route("/DatePicker", () => new DatePickerPage().Render()),
            Route("/TimePicker", () => new TimePickerPage().Render()),
            Route("/DynamicStepper", () => new DynamicStepperPage().Render()),
            Route("/Forms", () => new FormsPage().Render()),
            Route("/Tree", () => new TreePage().Render()),
            Route("/ImageEditor", () => new ImageEditorPage().Render()),
            Route("/Localization", () => new LocalizationPage().Render()),
            Route("/theming", () => new ThemingPage().Render()),
            Route("/BlGrid", () => new BlGridPage().Render()),
            Route("/BlGrid/performance/1000", () => new GridPerformancePage(1_000).Render()),
            Route("/BlGrid/performance/10000", () => new GridPerformancePage(10_000).Render()),
            Route("/BlGrid/performance/50000", () => new GridPerformancePage(50_000).Render()),
            Route("/BlGrid/performance/500000", () => new GridPerformancePage(500_000).Render()),
            Route("/BlGrid/performance/500000x20", () => new GridPerformancePage(500_000, wide: true).Render()),
            Route("/BlGrid/performance/1000000", () => new GridPerformancePage(1_000_000).Render()),
            Route("/BlGrid/performance/1000000x20", () => new GridPerformancePage(1_000_000, wide: true).Render()),
            Route("/BlGrid/performance/500000x20-typed", () => new GridPerformancePage(500_000, wide: true, typed: true).Render()),
            Route("/BlGrid/performance/1000000x20-typed", () => new GridPerformancePage(1_000_000, wide: true, typed: true).Render()),
            Route("/FilteringExample", () => new FilteringExamplePage().Render()),
            Route("/RowSelectionExample", () => new RowSelectionExamplePage().Render()),
            Route("/MultipleRowSelectionExample", () => new MultipleRowSelectionExamplePage().Render()),
            Route("/AdvancedFilteringExample", () => new AdvancedFilteringExamplePage().Render()),
            Route("/GroupingExample", () => new GroupingExamplePage().Render()),
            Route("/CellTemplatesExample", () => new CellTemplatesExamplePage().Render()),
            Route("/SortingExample", () => new SortingExamplePage().Render()),
            Route("/TotalsAndDetailExample", () => new GridTotalsDetailPage().Render()),
            Route("/MillionRowsExample", () => new GridMillionRowsPage().Render()),
            Route("/Live120FpsExample", () => new GridLive120FpsPage().Render()),
            Route("/TradingDesk", () => new TradingDeskPage().Render()),
            Route("/RushHour", () => new RushHourPage().Render()),
            Route("/Desktop", () => new DesktopPage().Render()),
            Route("/AirTraffic", () => new AirTrafficPage().Render()));

    private static Node NotFound() =>
        Section(Class("showcase-not-found"), H1("Not found"),
            P("Nothing lives at ", Code(Text(() => Router.Current!.PathName)), "."), Link("/", "Home"));

    // The sample's footer, as written in MainLayout.razor.
    private static Node Footer() =>
        Div(Style("height:100%; width:100%; display: flex; justify-content:space-between; align-items: center"),
            Div(Style("display:flex; align-items: center; justify-content:start; padding-left: 20px;"), Span(Style("font-size:.75rem;"), "2023 © Datalnet")),
            Div(Style("display:flex; align-items: center; justify-content:start; padding-right: 20px;"),
                Div(Class("widget"),
                    A(Class("btn"), Href("https://github.com/ValdtechSSO/DnetBlazor"), Attr("rel", "noopener"), Attr("target", "_blank"), Attr("aria-label", "Star"),
                        Style("display:flex;align-items:center;text-decoration: none;"),
                        SvgEl("svg", Attr("xmlns", "http://www.w3.org/2000/svg"), Attr("width", "16"), Attr("height", "16"), Attr("fill", "currentColor"), Class("bi bi-github"), Attr("viewBox", "0 0 16 16"),
                            SvgEl("path", Attr("d", "M8 0C3.58 0 0 3.58 0 8c0 3.54 2.29 6.53 5.47 7.59.4.07.55-.17.55-.38 0-.19-.01-.82-.01-1.49-2.01.37-2.53-.49-2.69-.94-.09-.23-.48-.94-.82-1.13-.28-.15-.68-.52-.01-.53.63-.01 1.08.58 1.23.82.72 1.21 1.87.87 2.33.66.07-.52.28-.87.51-1.07-1.78-.2-3.64-.89-3.64-3.95 0-.87.31-1.59.82-2.15-.08-.2-.36-1.02.08-2.12 0 0 .67-.21 2.2.82.64-.18 1.32-.27 2-.27.68 0 1.36.09 2 .27 1.53-1.04 2.2-.82 2.2-.82.44 1.1.16 1.92.08 2.12.51.56.82 1.27.82 2.15 0 3.07-1.87 3.75-3.65 3.95.29.25.54.73.54 1.48 0 1.07-.01 1.93-.01 2.2 0 .21.15.46.55.38A8.012 8.012 0 0 0 16 8c0-4.42-3.58-8-8-8z"))),
                        Span(Style("padding-bottom:0px;margin-left:5px;font-size:.75rem;padding-top:2px"), "Github"))),
                Div(Class("widget"),
                    A(Class("btn"), Href("https://twitter.com/datalnet"), Attr("rel", "noopener"), Attr("target", "_blank"), Attr("aria-label", "Star"),
                        Style("display:flex;align-items:center;text-decoration: none;"),
                        SvgEl("svg", Attr("xmlns", "http://www.w3.org/2000/svg"), Attr("width", "22"), Attr("height", "22"), Attr("viewBox", "0 0 512 512"), Attr("role", "img"), Attr("fill", "currentColor"), Attr("aria-label", "Twitter Logo"), Attr("q:key", "6N_0"),
                            SvgEl("path", Attr("d", "M496 109.5a201.8 201.8 0 01-56.55 15.3 97.51 97.51 0 0043.33-53.6 197.74 197.74 0 01-62.56 23.5A99.14 99.14 0 00348.31 64c-54.42 0-98.46 43.4-98.46 96.9a93.21 93.21 0 002.54 22.1 280.7 280.7 0 01-203-101.3A95.69 95.69 0 0036 130.4c0 33.6 17.53 63.3 44 80.7A97.5 97.5 0 0135.22 199v1.2c0 47 34 86.1 79 95a100.76 100.76 0 01-25.94 3.4 94.38 94.38 0 01-18.51-1.8c12.51 38.5 48.92 66.5 92.05 67.3A199.59 199.59 0 0139.5 405.6a203 203 0 01-23.5-1.4A278.68 278.68 0 00166.74 448c181.36 0 280.44-147.7 280.44-275.8 0-4.2-.11-8.4-.31-12.5A198.48 198.48 0 00496 109.5z"))),
                        Span(Style("padding-bottom:0px;margin-left:5px;font-size:.75rem;padding-top:2px"), "Twitter")))));

    // The sample's BuildMenu: the same entries in the same order. The Floating Double list's entry, a family out of scope, opens
    // the not-found page.
    private static List<NavigationMenu> BuildMenu()
    {
        NavigationMenu Entry(string link, string text, string minified, int id = 11) => new()
        {
            MenuId = id, Link = link, ParentId = 0, Text = text, MinifiedText = minified, IconClass = "", Children = new List<NavigationMenu>(),
            IsNode = true, Rights = new List<string> { "CanReadDashboard" },
        };

        NavigationMenu Child(string link, string text) => new()
        {
            MenuId = 11, Link = link, ParentId = 0, Text = text, IconClass = "", Children = new List<NavigationMenu>(), IsNode = false,
            Rights = new List<string> { "CanReadDashboard" },
        };

        return new List<NavigationMenu>
        {
            new()
            {
                MenuId = 10, Link = "/", ParentId = 0, Text = "Home", IconClass = "blg-menu-img blg-icon-dashboard", Children = new List<NavigationMenu>(),
                IsNode = true, Rights = new List<string> { "CanReadDashboard" }, HasImage = true,
            },
            Entry("/Buttons", "Buttons", "Bt", 44),
            Entry("/Localization", "Idiomas / Languages", "Idi", 45),
            new()
            {
                MenuId = 10, Link = "/BlGrid", ParentId = 0, Text = "BlGrid", MinifiedText = "Blg", IconClass = "",
                Children = new List<NavigationMenu>
                {
                    Child("/BlGrid", "Complex example"),
                    Child("/FilteringExample", "Filtering Example"),
                    Child("/RowSelectionExample", "Row Selection"),
                    Child("/MultipleRowSelectionExample", "Multiple Row Selection"),
                    Child("/AdvancedFilteringExample", "Advanced Filtering"),
                    Child("/GroupingExample", "Grouping"),
                    Child("/CellTemplatesExample", "Cell Templates"),
                    Child("/SortingExample", "Sorting"),
                    Child("/TotalsAndDetailExample", "Totals & Row Detail"),
                    Child("/MillionRowsExample", "1,000,000 Rows"),
                    Child("/Live120FpsExample", "Live 120 FPS"),
                },
                IsNode = true, Rights = new List<string> { "CanReadDashboard" }, HasImage = true,
            },
            Entry("/theming", "Theming", "Th"),
            new()
            {
                MenuId = 46, Link = "/TradingDesk", ParentId = 0, Text = "Demos", MinifiedText = "Dm", IconClass = "",
                Children = new List<NavigationMenu>
                {
                    Child("/AirTraffic", "Air Traffic Control"),
                    Child("/Desktop", "Liquid Glass Desktop"),
                    Child("/TradingDesk", "Live Trading Desk"),
                    Child("/RushHour", "Rush Hour City"),
                    Child("/MillionRowsExample", "1,000,000 Rows"),
                    Child("/Live120FpsExample", "Live 120 FPS"),
                },
                IsNode = true, Rights = new List<string> { "CanReadDashboard" }, HasImage = true,
            },
            Entry("/Dialog", "Dialog", "Dg"),
            Entry("/Forms", "Forms", "Fs"),
            Entry("/FormValidation", "Form Validation", "Fv"),
            Entry("/Autocomplete", "Autocomplete", "Au"),
            Entry("/Select", "Select", "St"),
            Entry("/ConnectedPanel", "ConnectedPanel", "Cl"),
            Entry("/FloatingPanel", "FloatingPanel", "Fl"),
            Entry("/DatePicker", "DatePicker", "Dr"),
            Entry("/TimePicker", "Time Picker", "Ti"),
            Entry("/Tabs", "Tabs", "Ts"),
            Entry("/PillTabs", "Pill Tabs", "PT", 40),
            Entry("/Spoiler", "Spoiler", "Sp", 41),
            Entry("/Timeline", "Timeline", "Tl", 42),
            Entry("/Skeleton", "Skeleton", "Sk", 43),
            Entry("/Stepper", "Stepper", "Sr"),
            Entry("/DynamicStepper", "Dynamic Stepper", "Sr"),
            Entry("/Toast", "Toast", "Tt"),
            Entry("/Tooltip", "Tooltip", "Tp"),
            Entry("/Spinner", "Spinner", "Sp"),
            Entry("/List", "List", "Ls"),
            Entry("/PickList", "PickList", "Pl"),
            Entry("/PickList/selection-filter", "PickList filter", "Pf"),
            Entry("/List/fixed-height", "List height", "Lh"),
            Entry("/DoubleList", "Double list", "Dt"),
            Entry("/FloatingDoubleList", "Floating Double list", "Fdl"),
            Entry("/Tree", "Tree", "T"),
            Entry("/Expansion", "Expansion Panel", "El"),
            Entry("/RadioButton", "Radio Button", "Rn"),
            Entry("/Checkbox", "Checkbox", "Cx"),
            Entry("/SlideToggle", "Slide Toggle", "St"),
            Entry("/Badge", "Badge", "Bg"),
            Entry("/Slider", "Slider", "Sl"),
            Entry("/ImageEditor", "Image Editor", "Ir"),
            Entry("/Chips", "Chips", "Cs"),
        };
    }
}
