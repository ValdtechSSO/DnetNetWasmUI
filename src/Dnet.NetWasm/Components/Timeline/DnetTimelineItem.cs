using System;
using Dnet.NetWasm.Infrastructure;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Timeline;

/// <summary>One event of a <see cref="DnetTimeline"/>. Port of Dnet.Blazor's <c>DnetTimelineItem</c>.</summary>
public sealed class DnetTimelineItem : Component
{
    /// <summary>The event title.</summary>
    public Prop<string?> Title { get; set; } = (string?)null;

    /// <summary>A human-readable time.</summary>
    public Prop<string?> Timestamp { get; set; } = (string?)null;

    /// <summary>A machine-readable date for the <c>&lt;time datetime&gt;</c> attribute.</summary>
    public Prop<string?> DateTime { get; set; } = (string?)null;

    /// <summary>The event status.</summary>
    public Prop<DnetTimelineItemStatus> Status { get; set; } = DnetTimelineItemStatus.Pending;

    /// <summary>Overrides the localized status text.</summary>
    public Prop<string?> StatusLabel { get; set; } = (string?)null;

    /// <summary>Custom bullet content.</summary>
    public Slot? BulletContent { get; set; }

    /// <summary>Content on the opposite side of the line.</summary>
    public Slot? OppositeContent { get; set; }

    /// <summary>The event description.</summary>
    public Slot? ChildContent { get; set; }

    /// <inheritdoc />
    protected override Node Build()
    {
        var localizer = DnetLocalization.Resolve();
        var customBullet = BulletContent is not null;
        return Li(
            DnetAttributes.CallerFirst(Attributes, () => DnetClasses.Join(
                "dnet-timeline-item",
                "dnet-timeline-item-" + StatusName(Status.Value),
                DnetClasses.When(customBullet, "dnet-timeline-item-custom-bullet"))),
            Attr("aria-current", () => Status.Value == DnetTimelineItemStatus.Current ? "step" : null),
            Span(Class("dnet-timeline-bullet"), Attr("aria-hidden", "true"), BulletContent is null ? Spread() : BulletContent),
            Div(Class("dnet-timeline-content"),
                Span(Class("dnet-timeline-status"), Text(() => StatusLabel.Value ?? localizer[StatusKey(Status.Value)])),
                When(() => !string.IsNullOrWhiteSpace(Title.Value), () => Div(Class("dnet-timeline-title"), Text(() => Title.Value ?? ""))),
                ChildContent is null ? Spread() : Div(Class("dnet-timeline-body"), ChildContent),
                When(() => HasTimestamp() && !string.IsNullOrWhiteSpace(DateTime.Value),
                    () => El("time", Class("dnet-timeline-timestamp"), Attr("datetime", () => DateTime.Value), Text(() => Timestamp.Value ?? ""))),
                When(() => HasTimestamp() && string.IsNullOrWhiteSpace(DateTime.Value),
                    () => Span(Class("dnet-timeline-timestamp"), Text(() => Timestamp.Value ?? "")))),
            OppositeContent is null ? Spread() : Div(Class("dnet-timeline-opposite"), OppositeContent));
    }

    private bool HasTimestamp() => !string.IsNullOrWhiteSpace(Timestamp.Value);

    internal static string StatusName(DnetTimelineItemStatus status) => status switch
    {
        DnetTimelineItemStatus.Completed => "completed",
        DnetTimelineItemStatus.Current => "current",
        DnetTimelineItemStatus.Pending => "pending",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unknown timeline item status."),
    };

    private static string StatusKey(DnetTimelineItemStatus status) => status switch
    {
        DnetTimelineItemStatus.Completed => "Timeline.Completed",
        DnetTimelineItemStatus.Current => "Timeline.Current",
        _ => "Timeline.Pending",
    };
}
