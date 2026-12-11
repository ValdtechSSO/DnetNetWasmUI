using System;
using Dnet.NetWasm.Localization;

namespace Dnet.NetWasm.TraceViewer;

/// <summary>
/// The interface's language and number formats, on top of the library's localizer: reads are tracked, so text written with
/// <see cref="T"/> inside a reactive expression changes in place when the language does.
/// </summary>
internal sealed class Ui(DnetLocalizer localizer)
{
    public string Language => localizer.Culture.Language == "en" ? "en" : "es";

    public void SetLanguage(string language) => localizer.SetCulture(language == "en" ? "en-US" : "es-ES");

    public string T(string spanish, string english) => localizer.Culture.Language == "en" ? english : spanish;

    public string Integer(double value) => localizer.Culture.FormatInteger((long)Math.Round(value), grouped: true);

    public string Number(double value, int decimals) => localizer.Culture.FormatNumber(value, decimals, grouped: true);

    public string Duration(double ms) =>
        ms >= 60_000 ? Number(ms / 60_000, 1) + " min" : ms >= 1000 ? Number(ms / 1000, 2) + " s" : Number(ms, ms < 10 ? 1 : 0) + " ms";

    public string Megabytes(double bytes) =>
        bytes >= 1 << 30 ? Number(bytes / (1 << 30), 2) + " GB" : Number(bytes / (1 << 20), 1) + " MB";

    public string Percent(double part, double whole) => Number(whole > 0 ? part / whole * 100 : 0, 1) + " %";

    /// <summary>A method's name: the two pseudo-methods have no name of their own.</summary>
    public string Method(int method, string[] names) => method switch
    {
        < 0 => T("Inicio del hilo", "Thread start"),
        0 => T("[código nativo o en espera]", "[native code or waiting]"),
        1 => T("[sin símbolos]", "[no symbols]"),
        _ => method < names.Length ? names[method] : "",
    };

    /// <summary>
    /// Splits "System.Linq.Enumerable.ToList (lambda)" into the namespace ("System.Linq.") and what a reader looks for
    /// ("Enumerable.ToList (lambda)"): the last two parts, with generic arguments kept whole.
    /// </summary>
    public static (string Scope, string Name) Split(string name)
    {
        var end = name.IndexOf(" (", StringComparison.Ordinal);
        if (end < 0) end = name.Length;
        int depth = 0, dots = 0;
        for (var i = end - 1; i >= 0; i--)
        {
            var c = name[i];
            if (c == '>') depth++;
            else if (c == '<') depth--;
            else if (c == '.' && depth == 0 && ++dots == 2) return (name.Substring(0, i + 1), name.Substring(i + 1));
        }

        return ("", name);
    }
}
