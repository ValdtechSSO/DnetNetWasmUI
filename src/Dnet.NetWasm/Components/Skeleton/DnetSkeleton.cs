using Dnet.NetWasm.Infrastructure;
using NetWasm.UI;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Skeleton;

/// <summary>
/// An animated loading placeholder, standalone or covering content that stays mounted. Port of
/// Dnet.Blazor's <c>DnetSkeleton</c>.
/// </summary>
public sealed partial class DnetSkeleton
{
    /// <summary>Whether the loading placeholder covers the content.</summary>
    public Prop<bool> Visible { get; set; } = true;

    /// <summary>Whether the placeholder pulses. Reduced-motion preferences always disable the animation.</summary>
    public Prop<bool> Animate { get; set; } = true;

    /// <summary>
    /// Whether the placeholder is circular. Height determines its size; percentages use the container
    /// width. Width is ignored.
    /// </summary>
    public Prop<bool> Circle { get; set; } = false;

    /// <summary>An optional CSS width. When omitted, the width token controls the size.</summary>
    public Prop<string?> Width { get; set; } = (string?)null;

    /// <summary>An optional CSS height, or the reference size of a circle.</summary>
    public Prop<string?> Height { get; set; } = (string?)null;

    /// <summary>
    /// Optional content. It stays mounted and preserves its layout and state while hidden and inert during loading.
    /// </summary>
    public Slot? ChildContent { get; set; }

    private bool HasContent => ChildContent is not null;

    // Caller first, as Dnet.Blazor's CombineClassNames does; its style comes before the size properties.
    private Content[] HostAttributes() => DnetAttributes.CallerFirstSet(Attributes,
        () => DnetClasses.Join("dnet-skeleton",
            DnetClasses.When(HasContent, "dnet-skeleton-with-content"),
            DnetClasses.When(Circle.Value, "dnet-skeleton-circle")),
        SizeStyle);

    private string? SizeStyle()
    {
        var width = Width.Value;
        var height = Height.Value;
        var hasWidth = !string.IsNullOrWhiteSpace(width);
        var hasHeight = !string.IsNullOrWhiteSpace(height);
        if (!hasWidth && !hasHeight) return null;
        if (hasWidth && hasHeight) return "--_width: " + width + "; --_height: " + height;
        return hasWidth ? "--_width: " + width : "--_height: " + height;
    }
}
