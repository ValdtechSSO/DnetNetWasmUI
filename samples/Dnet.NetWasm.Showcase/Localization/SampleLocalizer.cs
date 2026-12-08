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
    private static MessagePattern[]? messagePatterns;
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

    /// <summary>A value as display text: numbers in the selected culture, known labels and messages translated.</summary>
    public string Display(object? value) => value is string text ? Message(text) : language.Culture.FormatValue(value);

    /// <summary>
    /// Translates a composed message (the sample's <c>SampleLocalizer.Message</c>): a known label, or a text that
    /// matches one of the catalog's templates in either language, formatted again in the selected language.
    /// </summary>
    public string Message(string value)
    {
        var translated = Text(value);
        if (translated != value || string.IsNullOrEmpty(value) || value.Length > 4096) return translated;
        foreach (var pattern in messagePatterns ??= BuildMessagePatterns())
        {
            if (!pattern.TryMatch(value, out var groups)) continue;
            var arguments = new object?[pattern.ArgumentCount];
            for (var i = 0; i < pattern.Positions.Length; i++)
                arguments[pattern.Positions[i]] = pattern.LocalizeArguments ? Text(groups[i]) : groups[i];
            return Format(pattern.Key, arguments);
        }

        return value;
    }

    // The sample builds one regular expression per template; this matches the same literal segments in order
    // (shortest captures first), with the most specific template winning, without System.Text.RegularExpressions.
    private static MessagePattern[] BuildMessagePatterns()
    {
        var patterns = new List<MessagePattern>();
        for (var i = 0; i < SampleStringCatalog.Keys.Length; i++)
        {
            var original = SampleStringCatalog.English[i] ?? SampleStringCatalog.Spanish[i];
            var localizeArguments = !original.StartsWith("Saved:", StringComparison.Ordinal)
                && !original.EndsWith("removed from the project.", StringComparison.Ordinal);
            foreach (var text in new[] { SampleStringCatalog.English[i], SampleStringCatalog.Spanish[i] })
            {
                if (text is not null && MessagePattern.TryCreate(SampleStringCatalog.Keys[i], text, localizeArguments) is { } pattern) patterns.Add(pattern);
            }
        }

        patterns.Sort((a, b) => b.Specificity.CompareTo(a.Specificity));
        return patterns.ToArray();
    }

    private sealed class MessagePattern
    {
        private readonly string[] literals;

        private MessagePattern(string key, string[] literals, int[] positions, bool localizeArguments)
        {
            Key = key;
            this.literals = literals;
            Positions = positions;
            LocalizeArguments = localizeArguments;
            var specificity = 0;
            foreach (var literal in literals) specificity += literal.Length;
            Specificity = specificity;
            var max = 0;
            foreach (var position in positions) max = Math.Max(max, position);
            ArgumentCount = max + 1;
        }

        internal string Key { get; }

        internal int[] Positions { get; }

        internal bool LocalizeArguments { get; }

        internal int Specificity { get; }

        internal int ArgumentCount { get; }

        internal static MessagePattern? TryCreate(string key, string text, bool localizeArguments)
        {
            var literals = new List<string>();
            var positions = new List<int>();
            var offset = 0;
            for (var open = text.IndexOf('{'); open >= 0; open = text.IndexOf('{', open + 1))
            {
                var close = text.IndexOf('}', open);
                if (close < 0 || close == open + 1 || !int.TryParse(text.Substring(open + 1, close - open - 1), out var position)) continue;
                literals.Add(text.Substring(offset, open - offset));
                positions.Add(position);
                offset = close + 1;
                open = close;
            }

            if (positions.Count == 0) return null;
            literals.Add(text.Substring(offset));
            return new MessagePattern(key, literals.ToArray(), positions.ToArray(), localizeArguments);
        }

        internal bool TryMatch(string value, out string[] groups)
        {
            var last = literals[literals.Length - 1];
            if (!value.StartsWith(literals[0], StringComparison.Ordinal) || !value.EndsWith(last, StringComparison.Ordinal))
            {
                groups = Array.Empty<string>();
                return false;
            }

            var position = literals[0].Length;
            var end = value.Length - last.Length;
            if (end < position)
            {
                groups = Array.Empty<string>();
                return false;
            }

            groups = new string[Positions.Length];
            for (var i = 0; i < Positions.Length; i++)
            {
                if (i == Positions.Length - 1)
                {
                    groups[i] = value.Substring(position, end - position);
                    return true;
                }

                var next = value.IndexOf(literals[i + 1], position, StringComparison.Ordinal);
                if (next < 0 || next > end) return false;
                groups[i] = value.Substring(position, next - position);
                position = next + literals[i + 1].Length;
            }

            return true;
        }
    }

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
