using System;
using System.Text;
using NetWasm.UI.Reactive;

namespace Dnet.NetWasm.Localization;

/// <summary>
/// Localizes control-owned text and formats for one app scope. Spanish (<c>es-ES</c>) is the default;
/// English and regional variants are supported. The selected culture is a signal: a component that
/// reads <see cref="Culture"/> or an indexer value inside a reactive context updates when the language
/// changes, without being rebuilt and without losing its state.
/// </summary>
/// <remarks>
/// Register one instance per app with <c>new Services().AddDnet()</c>. Components resolve it with
/// <see cref="DnetLocalization.Resolve"/>; without a registration they use an immutable Spanish fallback,
/// as Dnet.Blazor's presentational controls do.
/// </remarks>
public sealed class DnetLocalizer
{
    private static DnetCulture[]? cultures;
    private readonly Signal<DnetCulture> culture;
    private readonly bool readOnly;

    /// <summary>Creates a localizer with the given initial culture.</summary>
    /// <exception cref="ArgumentException">The culture is not Spanish or English.</exception>
    public DnetLocalizer(string defaultCulture = "es-ES")
        : this(ResolveCulture(defaultCulture), readOnly: false)
    {
    }

    private DnetLocalizer(DnetCulture initial, bool readOnly)
    {
        culture = new Signal<DnetCulture>(initial);
        this.readOnly = readOnly;
    }

    /// <summary>The immutable Spanish localizer used when an app registers none.</summary>
    public static DnetLocalizer SpanishFallback { get; } = new(ResolveCulture("es-ES"), readOnly: true);

    /// <summary>The cultures with their own formatting data.</summary>
    public static System.Collections.Generic.IReadOnlyList<DnetCulture> SupportedCultures => Cultures;

    private static DnetCulture[] Cultures => cultures ??= DnetCultureData.Create();

    /// <summary>The selected culture. A tracked read inside a reactive context.</summary>
    public DnetCulture Culture => culture.Value;

    /// <summary>The selected culture as a signal, for APIs that take one.</summary>
    public IReadOnlySignal<DnetCulture> CultureSignal => culture;

    /// <summary>Raised after the selected culture changes.</summary>
    public event Action? Changed;

    /// <summary>
    /// Gets a translated resource: English for an English culture when it has a translation, Spanish
    /// otherwise; an unknown key returns the key itself. A tracked read of the culture.
    /// </summary>
    public string this[string key] => Lookup(key, culture.Value.Language);

    /// <summary>Formats a translated message, replacing <c>{0}</c>, <c>{1}</c>… with culture-formatted arguments.</summary>
    public string Format(string key, params object?[] arguments)
    {
        var current = culture.Value;
        return FormatMessage(Lookup(key, current.Language), current, arguments);
    }

    /// <summary>Selects Spanish or English, optionally with a regional variant (<c>es-MX</c>, <c>en-GB</c>).</summary>
    /// <exception cref="ArgumentException">The culture is not Spanish or English; the selection is unchanged.</exception>
    /// <exception cref="InvalidOperationException">Called on <see cref="SpanishFallback"/>.</exception>
    public void SetCulture(string cultureName)
    {
        if (readOnly)
        {
            throw new InvalidOperationException(
                "Register Dnet with new Services().AddDnet() before changing the control language.");
        }

        var next = ResolveCulture(cultureName);
        if (string.Equals(culture.Peek().Name, next.Name, StringComparison.Ordinal))
        {
            return;
        }

        culture.Value = next;
        Changed?.Invoke();
    }

    /// <summary>Finds the formatting data for a Spanish or English culture name.</summary>
    /// <exception cref="ArgumentException">The name is empty or not Spanish or English.</exception>
    public static DnetCulture ResolveCulture(string cultureName)
    {
        if (string.IsNullOrWhiteSpace(cultureName))
        {
            throw new ArgumentException("A culture name is required.", nameof(cultureName));
        }

        var name = Normalize(cultureName.Trim());
        var language = name.Length >= 2 ? name.Substring(0, 2) : name;
        if (language != "es" && language != "en")
        {
            throw new ArgumentException("Dnet supports Spanish (es) and English (en).", nameof(cultureName));
        }

        DnetCulture? languageDefault = null;
        foreach (var candidate in Cultures)
        {
            if (string.Equals(candidate.Name, name, StringComparison.Ordinal))
            {
                return candidate;
            }

            if (languageDefault is null && candidate.Language == language)
            {
                languageDefault = candidate;
            }
        }

        // A neutral name ("es") or a region without data ("es-UY"): the language's default formats.
        return name.Length == 2 ? languageDefault! : languageDefault!.WithName(name);
    }

    private static string Normalize(string name)
    {
        // "ES-mx" → "es-MX", "es_419" → "es-419".
        var parts = name.Replace('_', '-').Split('-');
        var sb = new StringBuilder();
        for (var i = 0; i < parts.Length; i++)
        {
            if (i > 0) sb.Append('-');
            sb.Append(i == 0 ? Ascii(parts[i], upper: false) : parts[i].Length == 4 ? Title(parts[i]) : Ascii(parts[i], upper: true));
        }

        return sb.ToString();
    }

    private static string Ascii(string text, bool upper)
    {
        var chars = text.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            var c = chars[i];
            if (upper && c >= 'a' && c <= 'z') chars[i] = (char)(c - 32);
            else if (!upper && c >= 'A' && c <= 'Z') chars[i] = (char)(c + 32);
        }

        return new string(chars);
    }

    private static string Title(string text) => Ascii(text.Substring(0, 1), upper: true) + Ascii(text.Substring(1), upper: false);

    internal static string Lookup(string key, string language)
    {
        var index = Array.BinarySearch(DnetStringCatalog.Keys, key, StringComparer.Ordinal);
        if (index < 0)
        {
            return key;
        }

        if (language == "en" && DnetStringCatalog.English[index] is string english)
        {
            return english;
        }

        return DnetStringCatalog.Spanish[index];
    }

    internal static string FormatMessage(string template, DnetCulture culture, object?[] arguments)
    {
        if (arguments.Length == 0 || template.IndexOf('{') < 0)
        {
            return template;
        }

        var sb = new StringBuilder(template.Length + 16);
        for (var i = 0; i < template.Length; i++)
        {
            var c = template[i];
            if (c == '{' && i + 1 < template.Length && template[i + 1] == '{')
            {
                sb.Append('{');
                i++;
                continue;
            }

            if (c == '}' && i + 1 < template.Length && template[i + 1] == '}')
            {
                sb.Append('}');
                i++;
                continue;
            }

            if (c == '{')
            {
                var end = template.IndexOf('}', i + 1);
                if (end > i + 1 && int.TryParse(template.Substring(i + 1, end - i - 1), System.Globalization.NumberStyles.None,
                        System.Globalization.CultureInfo.InvariantCulture, out var index) && index < arguments.Length)
                {
                    sb.Append(culture.FormatValue(arguments[index]));
                    i = end;
                    continue;
                }

                throw new FormatException("Invalid placeholder in \"" + template + "\".");
            }

            sb.Append(c);
        }

        return sb.ToString();
    }
}
