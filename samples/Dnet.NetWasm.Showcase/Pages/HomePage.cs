using NetWasm.UI;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>The landing page: what is ported so far, with links.</summary>
public sealed class HomePage : Component
{
    protected override Node Build() =>
        Section(Class("showcase-home"),
            H1("Dnet.NetWasm"),
            P("The Datalnet component library, native to NetWasm.UI: same look, tokens and themes as Dnet.Blazor, built on signals and compiled ahead of time to WebAssembly."),
            P("Ported so far (preview): ",
                Link("/Buttons", "Button"), ", ", Link("/Badge", "Badge"), ", ", Link("/Skeleton", "Skeleton"), ", ",
                Link("/Spinner", "Spinner"), ", ", Link("/SlideToggle", "SlideToggle"), ", ", Link("/Chips", "Chips"), ", ",
                Link("/Spoiler", "Spoiler"), ", ", Link("/Timeline", "Timeline"), ", ", Link("/Expansion", "Expansion"), ", ",
                Link("/Tabs", "Tabs"), ", ", Link("/PillTabs", "PillTabs"), ", ", Link("/Checkbox", "Checkbox"), ", ",
                Link("/RadioButton", "RadioButton"), ", ", Link("/Slider", "Slider"), "."),
            P("See docs/migration/component-matrix.md for the status of every family."));
}
