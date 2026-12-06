using System;
using Dnet.NetWasm.Infrastructure;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Badge;

/// <summary>
/// A small count or status indicator attached to content. Port of Dnet.Blazor's <c>DnetBadge</c>.
/// </summary>
public sealed class DnetBadge : Component
{
    /// <summary>The content decorated by the badge.</summary>
    public Slot? ChildContent { get; set; }

    /// <summary>
    /// The short text or number shown in the badge, formatted with the selected Dnet culture.
    /// Set it with <c>new(5)</c>, <c>new("New")</c> or a getter such as <c>new(() => count.Value)</c>.
    /// </summary>
    public Prop<object?> Content { get; set; } = new((object?)null);

    /// <summary>The badge position. The default is above and after.</summary>
    public Prop<DnetBadgePosition> Position { get; set; } = DnetBadgePosition.AboveAfter;

    /// <summary>The visual badge size.</summary>
    public Prop<DnetBadgeSize> Size { get; set; } = DnetBadgeSize.Medium;

    /// <summary>The semantic badge color.</summary>
    public Prop<DnetBadgeColor> Color { get; set; } = DnetBadgeColor.Primary;

    /// <summary>Whether the badge overlaps the decorated content.</summary>
    public Prop<bool> Overlap { get; set; } = true;

    /// <summary>Whether the badge is visually disabled.</summary>
    public Prop<bool> Disabled { get; set; } = false;

    /// <summary>Whether the visual badge is hidden.</summary>
    public Prop<bool> Hidden { get; set; } = false;

    /// <summary>
    /// An accessible description of the badge state. The visual indicator is hidden from assistive
    /// technologies to avoid duplicate output.
    /// </summary>
    public Prop<string?> Description { get; set; } = (string?)null;

    /// <inheritdoc />
    protected override Node Build()
    {
        var localizer = DnetLocalization.Resolve();
        string DisplayContent() => localizer.Culture.FormatValue(Content.Value);
        bool ShouldShowBadge() => !Hidden.Value && !string.IsNullOrWhiteSpace(DisplayContent());

        return Span(
            DnetAttributes.OwnFirst(Attributes, () =>
            {
                var (vertical, horizontal) = ResolvePosition(Position.Value);
                return DnetClasses.Join(
                    "dnet-badge",
                    "dnet-badge-" + vertical,
                    "dnet-badge-" + horizontal,
                    "dnet-badge-size-" + SizeName(Size.Value),
                    "dnet-badge-color-" + ColorName(Color.Value),
                    DnetClasses.When(!Overlap.Value, "dnet-badge-no-overlap"),
                    DnetClasses.When(Disabled.Value, "dnet-badge-disabled"),
                    DnetClasses.When(!ShouldShowBadge(), "dnet-badge-hidden"));
            }),
            Attr("aria-disabled", () => Disabled.Value ? "true" : null),
            ChildContent is null ? Spread() : ChildContent,
            When(ShouldShowBadge, () =>
                Span(Class("dnet-badge-indicator"), Attr("aria-hidden", "true"), Text(DisplayContent))),
            When(() => !string.IsNullOrWhiteSpace(Description.Value), () =>
                Span(Class("dnet-badge-description"), Text(() => Description.Value ?? string.Empty))));
    }

    internal static (string Vertical, string Horizontal) ResolvePosition(DnetBadgePosition position) => position switch
    {
        DnetBadgePosition.AboveBefore or DnetBadgePosition.Before => ("above", "before"),
        DnetBadgePosition.BelowBefore => ("below", "before"),
        DnetBadgePosition.BelowAfter or DnetBadgePosition.Below => ("below", "after"),
        _ => ("above", "after"),
    };

    private static string SizeName(DnetBadgeSize size) => size switch
    {
        DnetBadgeSize.Small => "small",
        DnetBadgeSize.Large => "large",
        _ => "medium",
    };

    private static string ColorName(DnetBadgeColor color) => color switch
    {
        DnetBadgeColor.Neutral => "neutral",
        DnetBadgeColor.Success => "success",
        DnetBadgeColor.Warning => "warning",
        DnetBadgeColor.Danger => "danger",
        _ => "primary",
    };
}
