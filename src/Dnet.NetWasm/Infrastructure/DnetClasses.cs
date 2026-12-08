using System.Text;

namespace Dnet.NetWasm.Infrastructure;

/// <summary>
/// Joins CSS class names, skipping empty ones: the small part of Dnet.Blazor's <c>CssBuilder</c> the
/// components need. Callers' classes are not added here; <c>Splat</c> joins them on the element.
/// </summary>
internal static class DnetClasses
{
    internal static string Join(string? first, string? second)
    {
        var hasFirst = !string.IsNullOrEmpty(first);
        var hasSecond = !string.IsNullOrEmpty(second);
        if (hasFirst) return hasSecond ? first + " " + second : first!;
        return hasSecond ? second! : string.Empty;
    }

    internal static string Join(string? first, string? second, string? third)
    {
        var hasFirst = !string.IsNullOrEmpty(first);
        var hasSecond = !string.IsNullOrEmpty(second);
        var hasThird = !string.IsNullOrEmpty(third);
        if (!hasFirst) return Join(second, third);
        if (!hasSecond) return hasThird ? first + " " + third : first!;
        return hasThird ? first + " " + second + " " + third : first + " " + second;
    }

    internal static string Join(string? first, string? second, string? third, string? fourth)
    {
        if (string.IsNullOrEmpty(fourth)) return Join(first, second, third);
        var head = Join(first, second, third);
        return head.Length == 0 ? fourth! : head + " " + fourth;
    }

    internal static string Join(params string?[] classes)
    {
        string? single = null;
        var count = 0;
        var length = 0;
        for (var i = 0; i < classes.Length; i++)
        {
            var name = classes[i];
            if (string.IsNullOrEmpty(name)) continue;
            single = name;
            count++;
            length += name!.Length;
        }

        if (count == 0) return string.Empty;
        if (count == 1) return single!;

        var sb = new StringBuilder(length + count - 1);
        for (var i = 0; i < classes.Length; i++)
        {
            var name = classes[i];
            if (string.IsNullOrEmpty(name)) continue;
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(name);
        }

        return sb.ToString();
    }

    /// <summary>The name when the condition holds, null otherwise.</summary>
    internal static string? When(bool condition, string name) => condition ? name : null;
}
