using System;
using Dnet.NetWasm.Infrastructure;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Timeline;

/// <summary>An ordered list of activity or progress events. Port of Dnet.Blazor's <c>DnetTimeline</c>.</summary>
public sealed partial class DnetTimeline
{
    /// <summary>Where the items sit relative to the line.</summary>
    public Prop<DnetTimelineAlignment> Alignment { get; set; } = DnetTimelineAlignment.Start;

    /// <summary>The list's accessible name. Defaults to the localized "Timeline".</summary>
    public Prop<string?> AriaLabel { get; set; } = (string?)null;

    /// <summary>The <see cref="DnetTimelineItem"/>s.</summary>
    public Slot? ChildContent { get; set; }

    private DnetLocalizer localizer = DnetLocalizer.SpanishFallback;

    partial void OnInit() => localizer = DnetLocalization.Resolve();

    private Content[] HostAttributes() => DnetAttributes.CallerFirstSet(Attributes, () => "dnet-timeline dnet-timeline-align-" + AlignmentName(Alignment.Value));

    private string Label() => AriaLabel.Value ?? localizer["Timeline.Label"];

    internal static string AlignmentName(DnetTimelineAlignment alignment) => alignment switch
    {
        DnetTimelineAlignment.Start => "start",
        DnetTimelineAlignment.End => "end",
        DnetTimelineAlignment.Alternate => "alternate",
        _ => throw new ArgumentOutOfRangeException(nameof(alignment), alignment, "Unknown timeline alignment."),
    };
}
