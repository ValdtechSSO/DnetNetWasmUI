# Getting started

Dnet.NetWasm brings Dnet.Blazor's components, look and themes to [NetWasm.UI](https://github.com/matengo/NetWasm.UI): signals,
`.nwui` templates and ahead-of-time WebAssembly. It is not Blazor: there is no `ComponentBase`, `RenderFragment`, `EventCallback`
or `IJSRuntime`. Every example in these guides comes from `samples/Dnet.NetWasm.Examples`, an app that is built and run in a
browser against the packages on every CI run.

## Packages

| Package | Target | What |
|---|---|---|
| `Dnet.NetWasm` | `netstandard2.1`, `net10.0` | The components, services, localization and the Dnet stylesheet |
| `Dnet.NetWasm.Themes` | `netstandard2.1` | Dark, compact, high contrast, modern, Liquid Glass and Liquid Glass dark (optional) |
| `Dnet.NetWasm.ImageEditor` | `net10.0-netwasm` | The image editor's browser side and Dnet.Photon (only for `DnetImageEditor`) |

The app targets `net10.0-netwasm` with the NetWasm SDK 0.16.1 and references `NwUi.Browser` 0.21.x. The date and time pickers
and the grid's components are in the `net10.0` build only, which browser apps use.

```xml
<Project Sdk="NetWasm.Sdk/0.16.1">
  <PropertyGroup>
    <TargetFramework>net10.0-netwasm</TargetFramework>
    <OutputType>JsModule</OutputType>
    <NetWasmJavaScriptHosts>page</NetWasmJavaScriptHosts>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="NwUi.Browser" Version="0.21.0" />
    <PackageReference Include="Dnet.NetWasm" Version="0.1.0-preview.1" />
    <PackageReference Include="Dnet.NetWasm.Themes" Version="0.1.0-preview.1" />
  </ItemGroup>
</Project>
```

## The page

`NwUi.Browser` links `dnet-styles.css` (and the themes) into `index.html` at build time. Add Dnet's custom elements when the app
uses overlays, Spoiler, PillTabs, the grid or the AdminLayout dashboard: they are the counterpart of Dnet.Blazor's
`dnet-blazor.js`.

<!-- snippet: index-html -->
```html
<!-- NwUi.Browser links dnet-styles.css and the themes here at build time, before the app's own stylesheet. -->
<link rel="stylesheet" href="/app.css" />
<!-- Dnet's custom elements (focus trap, scroll lock, spoiler, pill tabs, grid behaviour, virtualization, layout storage):
     needed by overlays, Spoiler, PillTabs, the grid, DnetVirtualize (the Select, Autocomplete and List panels too) and the
     AdminLayout dashboard. -->
<script type="module" src="/_content/Dnet.NetWasm/assets/dnet.mjs"></script>
```
<!-- /snippet -->

`app.mjs` opens the generated module and calls the start export:

<!-- snippet: app-mjs -->
```js
import { open } from "/browser/Dnet.NetWasm.Examples.mjs";

const app = await open();
app.start();
```
<!-- /snippet -->

## Start the app

`AddDnet()` registers the localizer (Spanish by default; pass a culture), the overlay services and the spinner service. Register
the image editor's browser side only if the app uses `DnetImageEditor`.

<!-- snippet: start -->
```csharp
public static partial class Program
{
    public static void Main()
    {
    }

    // wwwroot/app.mjs calls it once the module is loaded.
    [JSExport("start")]
    public static void Start()
    {
        var services = new Services()
            .AddDnet("en-US")          // localizer, overlay services (dialogs, toasts, tooltips, panels), spinner
            .AddDnetImageEditor();     // only for DnetImageEditor: its script and Dnet.Photon
        BrowserApp.Start(new App(), services, "#app");
    }
}
```
<!-- /snippet -->

Place one `DnetOverlay` in the root component, as Dnet.Blazor apps place `<DnetOverlay>`:

<!-- snippet: app-shell -->
```csharp
public sealed class App : Component
{
    protected override Node Build() => Div(Class("examples"),
        Nav(Link("/", "Start"), Link("/greeting", "Template"), Link("/overlays", "Overlays"), Link("/forms", "Forms"),
            Link("/grid", "Grid"), Link("/localization", "Language"), Link("/themes", "Themes"), Link("/image-editor", "Image editor"),
            Link("/virtualize", "Long list")),
        Main(Routes(NotFound,
            Route("/", () => new CounterExample().Render()),
            Route("/greeting", () => new GreetingExample().Render()),
            Route("/overlays", () => new OverlaysExample().Render()),
            Route("/forms", () => new FormExample().Render()),
            Route("/grid", () => new GridExample().Render()),
            Route("/localization", () => new LocalizationExample().Render()),
            Route("/themes", () => new ThemesExample().Render()),
            Route("/image-editor", () => new ImageEditorExample().Render()),
            Route("/virtualize", () => new VirtualizeExample().Render()))),
        // One overlay container for the whole app, as Dnet.Blazor's <DnetOverlay>: dialogs, toasts and tooltips render here.
        new DnetOverlay { BaseZindex = 1100 });

    private static Node NotFound() => P("Nothing here.");
}
```
<!-- /snippet -->

## Components in C#

Components are plain objects: set their properties, pass content as `Slot`s, and handle events with `Action`s. Parameters a parent
can change are `Prop<T>`: pass a value, or a getter such as `new(() => count.Value)` to follow a signal.

<!-- snippet: counter-csharp -->
```csharp
public sealed class CounterExample : Component
{
    protected override Node Build()
    {
        var clicks = new Signal<int>(0);
        return Section(
            new DnetBadge
            {
                Content = new(() => clicks.Value),          // a getter: the badge follows the signal
                Hidden = new(() => clicks.Value == 0),
                ChildContent = new Slot(() => H2("Orders")),
            },
            new DnetButton
            {
                Variant = DnetButtonVariant.Outlined,
                Attributes = [Id("example-add")],          // caller attributes land on the <button>
                OnClick = () => clicks.Value++,
                ChildContent = new Slot(() => Text("Add an order")),
            },
            P(Id("example-count"), Text(() => clicks.Value + " orders")));
    }
}
```
<!-- /snippet -->

## Components in `.nwui` templates

A template and its code-behind partial make one component. Pass enums, numbers and booleans with `@`; template expressions are
reactive. Generic Dnet components (`DnetSelect<TItem, TValue>`, `DnetInputNumber<T>`, `BlgGrid<TItem>`, …) cannot be used from an
app's templates yet (B-14): create them in C#, or wrap them in a component of your own.

<!-- snippet: greeting-nwui -->
```razor
<section class="greeting">
    <h2>Hello, @Name.Value</h2>
    <DnetButton Variant="@DnetButtonVariant.Filled" OnClick="@Wave" disabled="@(waves.Value >= 3)" id="example-wave">
        Wave (@waves.Value)
    </DnetButton>
</section>
```
<!-- /snippet -->

<!-- snippet: greeting-code -->
```csharp
/// <summary>A .nwui template (Greeting.nwui) with its code-behind: the props, the state and the handlers the template calls.</summary>
public sealed partial class Greeting
{
    private readonly Signal<int> waves = new(0);

    /// <summary>Who to greet. A Prop, so the parent can pass a value or a getter.</summary>
    public Prop<string> Name { get; set; } = "world";

    private void Wave() => waves.Value++;
}
```
<!-- /snippet -->

## Coming from Dnet.Blazor

- Two-way values are `Signal<T>? Value` (or a form `Field<T>`) with `DefaultValue` and `Action<T>? ValueChanged`, raised once per
  user change and never for programmatic writes.
- `RenderFragment` parameters are `Slot`/`Slot<T>`; component types passed as parameters are factories (`() => new MyHeader()`).
- Services come from `Inject<T>()` (or `TryInject`) inside a component.
- Same classes, ARIA and tokens: Dnet.Blazor's CSS customisations keep working.

Every difference, family by family: [compatibility.md](../migration/compatibility.md). API reference: [docs/api](../api/README.md).
