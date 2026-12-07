using NetWasm.UI;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>
/// The landing page. The Blazor sample's Index redirects to /BlGrid, which is not ported yet (Phase 7); until then the
/// showcase opens here.
/// </summary>
public sealed class HomePage : Component
{
    protected override Node Build() =>
        Section(Class("showcase-home"),
            H1("Dnet.NetWasm"),
            P("The Datalnet component library, native to NetWasm.UI: same look, tokens and themes as Dnet.Blazor, built on signals and compiled ahead of time to WebAssembly."),
            P("Choose a page in the menu. Entries for pages not ported yet (BlGrid, Floating Double list, Image Editor) open the not-found page."),
            P("See docs/migration/component-matrix.md for the status of every family."));
}
