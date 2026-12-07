# Dnet.NetWasm.Components.Timeline

Assembly `Dnet.NetWasm`. [Index](../README.md)

## DnetTimeline

```csharp
public sealed class DnetTimeline : Component
```

An ordered list of activity or progress events. Port of Dnet.Blazor's `DnetTimeline`.

- `public DnetTimeline()`
- `public Prop<DnetTimelineAlignment> Alignment { get; set; }`: Where the items sit relative to the line.
- `public Prop<string> AriaLabel { get; set; }`: The list's accessible name. Defaults to the localized "Timeline".
- `public Slot ChildContent { get; set; }`: The `DnetTimelineItem`s.

## DnetTimelineAlignment

```csharp
public enum DnetTimelineAlignment
```

Controls where timeline events appear relative to the vertical rail.

- `Alternate = 2`: Alternates events around a centered rail, stacking them on narrow screens.
- `End = 1`: Places the rail at the logical end of the timeline.
- `Start = 0`: Places the rail at the logical start of the timeline.

## DnetTimelineItem

```csharp
public sealed class DnetTimelineItem : Component
```

One event of a `DnetTimeline`. Port of Dnet.Blazor's `DnetTimelineItem`.

- `public DnetTimelineItem()`
- `public Slot BulletContent { get; set; }`: Custom bullet content.
- `public Slot ChildContent { get; set; }`: The event description.
- `public Prop<string> DateTime { get; set; }`: A machine-readable date for the `<time datetime>` attribute.
- `public Slot OppositeContent { get; set; }`: Content on the opposite side of the line.
- `public Prop<DnetTimelineItemStatus> Status { get; set; }`: The event status.
- `public Prop<string> StatusLabel { get; set; }`: Overrides the localized status text.
- `public Prop<string> Timestamp { get; set; }`: A human-readable time.
- `public Prop<string> Title { get; set; }`: The event title.

## DnetTimelineItemStatus

```csharp
public enum DnetTimelineItemStatus
```

Describes an event independently of its position in the timeline.

- `Completed = 0`: The event has finished.
- `Current = 1`: The event is the current step.
- `Pending = 2`: The event has not started.
