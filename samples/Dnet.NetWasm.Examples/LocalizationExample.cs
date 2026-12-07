using Dnet.NetWasm.Components.Button;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Examples;

public sealed class LocalizationExample : Component
{
    protected override Node Build()
    {
        // <snippet name="culture">
        // AddDnet registers one DnetLocalizer: the components' texts and formats follow it, and so does anything that reads it.
        var localizer = Inject<DnetLocalizer>();
        return Section(
            new DnetButton
            {
                Attributes = [Id("example-language")],
                OnClick = () => localizer.SetCulture(localizer.Culture.Language == "en" ? "es-ES" : "en-US"),
                ChildContent = new Slot(() => Text(() => localizer.Culture.Language == "en" ? "Español" : "English")),
            },
            // Catalog texts (the keys of Dnet.Blazor's .resx) and culture formats are tracked reads: they update in place.
            P(Id("example-apply"), Text(() => localizer["Common.Apply"])),
            P(Id("example-number"), Text(() => localizer.Culture.FormatNumber(1234.5, 2, grouped: true))));
        // </snippet>
    }
}
