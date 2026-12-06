using Dnet.NetWasm.Infrastructure;
using NetWasm.UI;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Skeleton;

/// <summary>
/// An animated loading placeholder, standalone or covering content that stays mounted. Port of
/// Dnet.Blazor's <c>DnetSkeleton</c>.
/// </summary>
public sealed class DnetSkeleton : Component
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

    /// <inheritdoc />
    protected override Node Build()
    {
        var hasContent = ChildContent is not null;
        return Div(
            // Caller first, as Dnet.Blazor's CombineClassNames does; its style comes before the size properties.
            DnetAttributes.CallerFirst(Attributes,
                () => DnetClasses.Join("dnet-skeleton",
                    DnetClasses.When(hasContent, "dnet-skeleton-with-content"),
                    DnetClasses.When(Circle.Value, "dnet-skeleton-circle")),
                SizeStyle),
            Attr("data-visible", () => Visible.Value ? "true" : "false"),
            Attr("data-animate", () => Animate.Value ? "true" : "false"),
            hasContent
                ? Attr("aria-busy", () => Visible.Value ? "true" : "false")
                : Attr("aria-hidden", "true"),
            hasContent
                ? Div(Class("dnet-skeleton-content"),
                    Attr("inert", () => Visible.Value ? "" : null),
                    Attr("aria-hidden", () => Visible.Value ? "true" : null),
                    ChildContent!)
                : Spread());
    }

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
