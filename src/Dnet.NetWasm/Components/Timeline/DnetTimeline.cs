using System;
using Dnet.NetWasm.Infrastructure;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Timeline;

/// <summary>An ordered list of activity or progress events. Port of Dnet.Blazor's <c>DnetTimeline</c>.</summary>
public sealed class DnetTimeline : Component
{
    /// <summary>Where the items sit relative to the line.</summary>
    public Prop<DnetTimelineAlignment> Alignment { get; set; } = DnetTimelineAlignment.Start;

    /// <summary>The list's accessible name. Defaults to the localized "Timeline".</summary>
    public Prop<string?> AriaLabel { get; set; } = (string?)null;

    /// <summary>The <see cref="DnetTimelineItem"/>s.</summary>
    public Slot? ChildContent { get; set; }

    /// <inheritdoc />
    protected override Node Build()
    {
        var localizer = DnetLocalization.Resolve();
        return Ol(
            DnetAttributes.CallerFirst(Attributes, () => "dnet-timeline dnet-timeline-align-" + AlignmentName(Alignment.Value)),
            Attr("role", "list"),
            Attr("aria-label", () => AriaLabel.Value ?? localizer["Timeline.Label"]),
            ChildContent is null ? Spread() : ChildContent);
    }

    internal static string AlignmentName(DnetTimelineAlignment alignment) => alignment switch
    {
        DnetTimelineAlignment.Start => "start",
        DnetTimelineAlignment.End => "end",
        DnetTimelineAlignment.Alternate => "alternate",
        _ => throw new ArgumentOutOfRangeException(nameof(alignment), alignment, "Unknown timeline alignment."),
    };
}
