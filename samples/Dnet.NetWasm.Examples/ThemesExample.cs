using System.Runtime.InteropServices.JavaScript;
using Dnet.NetWasm.Components.Button;
using Dnet.NetWasm.Components.Theme;
using NetWasm.UI;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Examples;

public sealed partial class ThemesExample : Component
{
    // <snippet name="theme-switch">
    // examples.mjs: export function setTheme(name) { document.documentElement.dataset.dnetTheme = name; }
    [JSImport("setTheme", "examples.browser")]
    private static partial void SetTheme(string name);
    // </snippet>

    protected override Node Build()
    {
        return Section(
            new DnetButton { Attributes = [Id("example-theme-dark")], OnClick = () => SetTheme("dark"), ChildContent = new Slot(() => Text("Dark")) },
            new DnetButton { Attributes = [Id("example-theme-light")], OnClick = () => SetTheme(""), ChildContent = new Slot(() => Text("Light")) },
            // <snippet name="theme-scope">
            // A themed region: its content, and the overlays its pickers and selects open, use Liquid Glass whatever the page theme.
            new DnetThemeScope
            {
                Theme = "liquid-glass",
                ChildContent = new Slot(() => new DnetButton { Attributes = [Id("example-scoped")], ChildContent = new Slot(() => Text("Glass")) }.Render()),
            },
            // </snippet>
            // <snippet name="theme-tokens">
            // One instance with its own shape and spacing, through the component's public tokens.
            new DnetButton
            {
                Attributes = [Id("example-square"), Style("--dnet-btn-radius: 4px; --dnet-btn-padding: 0 32px")],
                ChildContent = new Slot(() => Text("Square")),
            });
            // </snippet>
    }
}
