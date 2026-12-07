using System.Collections.Generic;
using Dnet.NetWasm.Components.Overlay;
using Dnet.NetWasm.Components.Spinner;
using Dnet.NetWasm.Localization;
using Dnet.NetWasm.Showcase.Pages;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using NetWasm.UI.Routing;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase;

/// <summary>The showcase shell: navigation, language and theme, the routed page, the global spinner and the overlay container.</summary>
public sealed class App : Component
{
    // Same routes as the Blazor sample (samples/Dnet.Shared/Pages).
    private static readonly (string Path, string Label)[] Pages =
    [
        ("/Buttons", "Button"),
        ("/Badge", "Badge"),
        ("/Skeleton", "Skeleton"),
        ("/Spinner", "Spinner"),
        ("/SlideToggle", "SlideToggle"),
        ("/Chips", "Chips"),
        ("/Spoiler", "Spoiler"),
        ("/Timeline", "Timeline"),
        ("/Expansion", "Expansion"),
        ("/Tabs", "Tabs"),
        ("/PillTabs", "PillTabs"),
        ("/Checkbox", "Checkbox"),
        ("/RadioButton", "RadioButton"),
        ("/Slider", "Slider"),
        ("/Dialog", "Dialog"),
        ("/Toast", "Toast"),
        ("/Tooltip", "Tooltip"),
        ("/ConnectedPanel", "ConnectedPanel"),
        ("/FloatingPanel", "FloatingPanel"),
        ("/InputText", "InputText"),
        ("/Select", "Select"),
        ("/Autocomplete", "Autocomplete"),
        ("/FormValidation", "FormValidation"),
        ("/List", "List"),
        ("/DoubleList", "DoubleList"),
        ("/PickList", "PickList"),
        ("/Stepper", "Stepper"),
        ("/DatePicker", "DatePicker"),
        ("/TimePicker", "TimePicker"),
        ("/DynamicStepper", "DynamicStepper"),
        ("/Forms", "Forms"),
        ("/Tree", "Tree"),
        ("/Localization", "Localization"),
        ("/theming", "Theming"),
    ];

    private static readonly string[] Themes = ["light", "dark", "liquid-glass", "liquid-glass-dark", "modern", "compact", "high-contrast"];

    protected override Node Build()
    {
        var localizer = Inject<DnetLocalizer>();
        var showcaseTheme = Inject<ShowcaseTheme>();
        var theme = showcaseTheme.Current;

        var nav = new List<Content>();
        foreach (var (path, label) in Pages)
        {
            nav.Add(NavLink(path, "active", label));
        }

        var options = new List<Content> { Id("showcase-theme"), Attr("aria-label", "Theme"),
            OnChange(e => showcaseTheme.Set(e.Value)) };
        foreach (var name in Themes)
        {
            var value = name;
            options.Add(Option(Attr("value", value), Attr("selected", () => theme.Value == value ? "" : null), value));
        }

        return Div(Class("showcase-layout"),
            Header(Class("showcase-header"),
                Strong(Class("showcase-brand"), "Dnet.NetWasm"),
                Nav(Class("showcase-nav"), Spread(nav.ToArray())),
                Div(Class("showcase-preferences"),
                    Button(Id("showcase-language"), Type("button"), Class("showcase-language"),
                        Attr("aria-label", () => localizer.Culture.Language == "es" ? "Switch to English" : "Cambiar a español"),
                        OnClick(() =>
                        {
                            var next = localizer.Culture.Language == "es" ? "en-US" : "es-ES";
                            localizer.SetCulture(next);
                            BrowserPreferences.SetLanguage(next);
                        }),
                        Text(() => localizer.Culture.Language == "es" ? "ES" : "EN")),
                    Select(options.ToArray()))),
            Main(Class("showcase-main dnet-desktop-content"),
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
                    Route("/Stepper", () => new StepperPage().Render()),
                    Route("/DatePicker", () => new DatePickerPage().Render()),
                    Route("/TimePicker", () => new TimePickerPage().Render()),
                    Route("/DynamicStepper", () => new DynamicStepperPage().Render()),
                    Route("/Forms", () => new FormsPage().Render()),
                    Route("/Tree", () => new TreePage().Render()),
                    Route("/Localization", () => new LocalizationPage().Render()),
                    Route("/theming", () => new ThemingPage().Render()))),
            new DnetSpinner { CanRun = true, BindToView = true, ShowMask = true, DebounceTime = 250 },
            // The Blazor sample's MainLayout places <DnetOverlay BaseZindex="1100"> after the layout.
            new DnetOverlay { BaseZindex = 1100 });
    }

    private static Node NotFound() =>
        Section(Class("showcase-not-found"), H1("Not found"),
            P("Nothing lives at ", Code(Text(() => Router.Current!.PathName)), "."), Link("/", "Home"));
}
