# Localization

Components show Dnet.Blazor's texts (the same catalog keys and translations, Spanish and English) and format numbers, dates and
times in the selected culture. The culture is a signal: switching it updates the page in place, keeping state.

<!-- snippet: culture -->
```csharp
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
```
<!-- /snippet -->

- `AddDnet("en-US")` sets the initial culture; Spanish (`es-ES`) is the default. Regional variants (`es-MX`, `en-GB`, …) use their
  own formats: 15 cultures carry their own data; other `es-*`/`en-*` names use their language's and report `IsApproximation`.
- NetWasm apps run with invariant globalization (B-01): the culture data is generated into the library (ADR-0003). Format with
  `DnetCulture` (`FormatNumber`, `FormatDate`, …) or `DnetLocalizer.Format`, not `string.Format` with a `CultureInfo`.
- Dates are UTC unless the app ships time zone data (B-18): add `NetWasmTimeZone` items (or `NetWasmTimeZoneMode=Full`) and pass the
  browser's zone as `TZ` when opening the module, as the showcase's `app.mjs` does.
- Your own texts: keep them in your catalog and read them in a binding (`Text(() => …)`) so they follow `SetCulture`.
