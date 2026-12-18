namespace Dnet.NetWasm.Infrastructure;

/// <summary>A length an app gives as text, for a component's own <c>style</c> attribute (ADR-0029).</summary>
internal static class DnetCssLength
{
    /// <summary>
    /// The value of a <c>height</c> declaration for <paramref name="value"/>, or null when it is empty or not one length. A bare
    /// number is pixels. The text goes into a <c>style</c> attribute, so anything that could end the declaration or start
    /// another is not a length.
    /// </summary>
    internal static string? Height(string? value)
    {
        value = value?.Trim();
        if (string.IsNullOrEmpty(value)) return null;
        var digits = true;
        var dots = 0;
        foreach (var c in value)
        {
            if (c is ';' or '{' or '}' or '<' or '>' or '"' or '\'' or '\\' or '!' or '\n' or '\r') return null;
            if (c == '.') dots++;
            else if (c is < '0' or > '9') digits = false;
        }

        if (!digits) return value;
        return dots <= 1 && value[0] != '.' && value[^1] != '.' ? value + "px" : null;
    }
}
