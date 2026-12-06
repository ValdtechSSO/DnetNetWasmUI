using System.Text;

namespace Dnet.NetWasm.Infrastructure;

/// <summary>
/// Joins CSS class names, skipping empty ones: the small part of Dnet.Blazor's <c>CssBuilder</c> the
/// components need. Callers' classes are not added here; <c>Splat</c> joins them on the element.
/// </summary>
internal static class DnetClasses
{
    internal static string Join(params string?[] classes)
    {
        var sb = new StringBuilder();
        foreach (var name in classes)
        {
            if (string.IsNullOrEmpty(name)) continue;
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(name);
        }

        return sb.ToString();
    }

    /// <summary>The name when the condition holds, null otherwise.</summary>
    internal static string? When(bool condition, string name) => condition ? name : null;
}
