using System;
using System.Collections.Generic;
using Dnet.NetWasm.Localization;

namespace Dnet.NetWasm.Showcase.Localization;

/// <summary>
/// The demo application's copy (the Blazor sample's SampleStrings catalog), following the library's
/// language. Reads are tracked, so text updates in place when the language changes.
/// </summary>
public sealed class SampleLocalizer
{
    private static Dictionary<string, string>? sourceKeys;
    private readonly DnetLocalizer language;

    public SampleLocalizer(DnetLocalizer language) => this.language = language;

    public DnetCulture Culture => language.Culture;

    public string this[string key]
    {
        get
        {
            var index = Array.BinarySearch(SampleStringCatalog.Keys, key, StringComparer.Ordinal);
            if (index < 0) return key;
            return language.Culture.Language == "en" && SampleStringCatalog.English[index] is string english
                ? english
                : SampleStringCatalog.Spanish[index];
        }
    }

    public string Format(string key, params object?[] arguments)
    {
        var template = this[key];
        var culture = language.Culture;
        for (var i = 0; i < arguments.Length; i++)
        {
            template = template.Replace("{" + i.ToString() + "}", culture.FormatValue(arguments[i]));
        }

        return template;
    }

    /// <summary>Translates a display label written as its English or Spanish source text.</summary>
    public string Text(string value)
    {
        if (string.IsNullOrEmpty(value)) return value ?? string.Empty;
        var keys = sourceKeys ??= BuildSourceKeys();
        return keys.TryGetValue(value, out var key) ? this[key] : value;
    }

    /// <summary>A value as display text: numbers in the selected culture, known labels translated.</summary>
    public string Display(object? value) => value is string text ? Text(text) : language.Culture.FormatValue(value);

    private static Dictionary<string, string> BuildSourceKeys()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < SampleStringCatalog.Keys.Length; i++)
        {
            if (SampleStringCatalog.English[i] is string english && !map.ContainsKey(english)) map[english] = SampleStringCatalog.Keys[i];
            if (!map.ContainsKey(SampleStringCatalog.Spanish[i])) map[SampleStringCatalog.Spanish[i]] = SampleStringCatalog.Keys[i];
        }

        return map;
    }
}
