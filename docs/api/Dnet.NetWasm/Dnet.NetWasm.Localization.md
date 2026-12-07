# Dnet.NetWasm.Localization

Assembly `Dnet.NetWasm`. [Index](../README.md)

## DnetCulture

```csharp
public sealed class DnetCulture
```

Formatting data for one culture. NetWasm runs in invariant globalization mode (no named cultures, no ICU), so Dnet carries the data it needs for the cultures it supports, generated at build time from desktop .NET (see ADR-0003). Formatting follows the .NET custom date/number patterns.

- `public string[] AbbreviatedDayNames { get; }`: Abbreviated day names, Sunday first.
- `public string[] AbbreviatedMonthGenitiveNames { get; }`: Abbreviated month names used next to a day number.
- `public string[] AbbreviatedMonthNames { get; }`: Abbreviated month names, January first.
- `public string AmDesignator { get; }`: The AM designator.
- `public string DateSeparator { get; }`: The date separator that `/` stands for in a pattern.
- `public string[] DayNames { get; }`: Day names, Sunday first.
- `public string DecimalSeparator { get; }`: The decimal separator.
- `public DayOfWeek FirstDayOfWeek { get; }`: The first day of the week.
- `public string GroupSeparator { get; }`: The digit group separator.
- `public int[] GroupSizes { get; }`: Digits per group, from the decimal point leftwards; the last size repeats and 0 stops grouping (.NET's `NumberGroupSizes`: `3` in most cultures, `3, 2` in en-IN).
- `public bool IsApproximation { get; }`: True when the name has no data of its own and uses its language's default formats.
- `public string Language { get; }`: The two-letter language: `es` or `en`.
- `public string LongDatePattern { get; }`: The long date pattern (`D`).
- `public string LongTimePattern { get; }`: The long time pattern (`T`).
- `public string MonthDayPattern { get; }`: The month-day pattern (`m`).
- `public string[] MonthGenitiveNames { get; }`: Month names used next to a day number.
- `public string[] MonthNames { get; }`: Month names, January first.
- `public string Name { get; }`: The culture name, such as `es-ES`.
- `public string NativeName { get; }`: The culture's own display name.
- `public string NegativeSign { get; }`: The negative sign.
- `public int PercentPattern { get; }`: .NET's `PercentPositivePattern`: 0 is `n %`, 1 is `n%`, 2 is `%n`, 3 is `% n`.
- `public string PmDesignator { get; }`: The PM designator.
- `public string ShortDatePattern { get; }`: The short date pattern (`d`).
- `public string ShortTimePattern { get; }`: The short time pattern (`t`).
- `public string[] ShortestDayNames { get; }`: The shortest day names, Sunday first.
- `public string TimeSeparator { get; }`: The time separator that `:` stands for in a pattern.
- `public string YearMonthPattern { get; }`: The year-month pattern (`y`).
- `public string FormatDate(DateTime value, string format)`: Formats a date with a standard format letter (`d`, `D`, `t`, `T`, `g`, `G`, `f`, `F`, `y`, `m`) or a .NET custom pattern.
- `public string FormatInteger(long value, bool grouped = false)`: Formats a whole number, with group separators when `grouped` is true.
- `public string FormatNumber(decimal value, int? decimals = null, bool grouped = false)`: Formats a decimal like `DnetCulture.FormatNumber`.
- `public string FormatNumber(double value, int? decimals = null, bool grouped = false)`: Formats a number like .NET's `N`/`F` format: `decimals` fixed decimals, or, when null, the shortest round-trip digits. Group separators when `grouped` is true.
- `public string FormatValue(object value)`: Formats a value for display in this culture: numbers with this culture's separators (no grouping, as `Convert.ToString(value, culture)` does), dates with the short date and time patterns, anything else with its own `ToString()`.
- `public string FromInvariantNumber(string invariant)`: Converts a number formatted with the invariant culture (for example with a custom pattern such as `0.########`) to this culture's decimal separator and negative sign.

## DnetLocalization

```csharp
public static class DnetLocalization
```

Registration and lookup of the Dnet localizer.

- `public static Services AddDnetLocalization(this Services services, string defaultCulture = "es-ES")`: Registers a `DnetLocalizer` for the app, optionally with another initial culture. Equivalent to Dnet.Blazor's `AddDnetLocalization`.
- `public static DnetLocalizer Resolve()`: The registered localizer, or the immutable Spanish fallback when the app registered none. Call it while a component builds (it reads the component's services).

## DnetLocalizer

```csharp
public sealed class DnetLocalizer
```

Localizes control-owned text and formats for one app scope. Spanish (`es-ES`) is the default; English and regional variants are supported. The selected culture is a signal: a component that reads `DnetLocalizer.Culture` or an indexer value inside a reactive context updates when the language changes, without being rebuilt and without losing its state.

- `public DnetLocalizer(string defaultCulture = "es-ES")`: Creates a localizer with the given initial culture.
- `public DnetCulture Culture { get; }`: The selected culture. A tracked read inside a reactive context.
- `public IReadOnlySignal<DnetCulture> CultureSignal { get; }`: The selected culture as a signal, for APIs that take one.
- `public static DnetLocalizer SpanishFallback { get; }`: The immutable Spanish localizer used when an app registers none.
- `public static IReadOnlyList<DnetCulture> SupportedCultures { get; }`: The cultures with their own formatting data.
- `public string this[string] { get; }`: Gets a translated resource: English for an English culture when it has a translation, Spanish otherwise; an unknown key returns the key itself. A tracked read of the culture.
- `public string Format(string key, params object[] arguments)`: Formats a translated message, replacing `{0}`, `{1}`… with culture-formatted arguments.
- `public static DnetCulture ResolveCulture(string cultureName)`: Finds the formatting data for a Spanish or English culture name.
- `public void SetCulture(string cultureName)`: Selects Spanish or English, optionally with a regional variant (`es-MX`, `en-GB`).
- `public event Action Changed`: Raised after the selected culture changes.
