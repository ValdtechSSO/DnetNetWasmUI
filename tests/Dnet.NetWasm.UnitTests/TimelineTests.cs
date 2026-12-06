using Dnet.NetWasm.Components.Timeline;

namespace Dnet.NetWasm.UnitTests;

public class TimelineTests
{
    [Fact]
    public void Renders_an_ordered_list_with_localized_label_and_items()
    {
        using var r = TestRenderer.Render(new DnetTimeline
        {
            Alignment = DnetTimelineAlignment.Alternate,
            Attributes = [Class("mine")],
            ChildContent = new Slot(() => Spread(
                new DnetTimelineItem { Title = "Creado", Status = DnetTimelineItemStatus.Completed, Timestamp = "Ayer", DateTime = "2026-12-05" },
                new DnetTimelineItem { Title = "Revisión", Status = DnetTimelineItemStatus.Current, Timestamp = "Ahora", ChildContent = new Slot(() => Text("Detalle")) },
                new DnetTimelineItem { StatusLabel = "Próximo", BulletContent = new Slot(() => Span("★")), OppositeContent = new Slot(() => Text("Lado")) })),
        });

        var list = r.Find("ol");
        Assert.Equal("mine dnet-timeline dnet-timeline-align-alternate", list.GetAttribute("class"));
        Assert.Equal("list", list.GetAttribute("role"));
        Assert.Equal("Cronología", list.GetAttribute("aria-label"));

        var items = r.FindAll("li");
        Assert.Equal("dnet-timeline-item dnet-timeline-item-completed", items[0].GetAttribute("class"));
        Assert.False(items[0].HasAttribute("aria-current"));
        Assert.Equal("2026-12-05", items[0].Find("time.dnet-timeline-timestamp").GetAttribute("datetime"));
        Assert.Equal("step", items[1].GetAttribute("aria-current"));
        Assert.Equal("Ahora", items[1].Find("span.dnet-timeline-timestamp").Text);
        Assert.Equal("Detalle", items[1].Find(".dnet-timeline-body").Text);
        Assert.Equal("dnet-timeline-item dnet-timeline-item-pending dnet-timeline-item-custom-bullet", items[2].GetAttribute("class"));
        Assert.Equal("Próximo", items[2].Find(".dnet-timeline-status").Text);
        Assert.Empty(items[2].FindAll(".dnet-timeline-title"));
        Assert.Empty(items[2].FindAll(".dnet-timeline-timestamp"));
        Assert.Equal("Lado", items[2].Find(".dnet-timeline-opposite").Text);
        Assert.Equal("true", items[2].Find(".dnet-timeline-bullet").GetAttribute("aria-hidden"));
    }

    [Fact]
    public void Status_text_comes_from_the_catalog_and_follows_the_status()
    {
        var status = new Signal<DnetTimelineItemStatus>(DnetTimelineItemStatus.Pending);
        using var r = TestRenderer.Render(new DnetTimelineItem { Status = status });
        var pending = r.Find(".dnet-timeline-status").Text;
        status.Value = DnetTimelineItemStatus.Completed;
        Assert.NotEqual(pending, r.Find(".dnet-timeline-status").Text);
        Assert.Contains("dnet-timeline-item-completed", r.Find("li").GetAttribute("class"));
    }

    [Fact]
    public void Undefined_values_are_rejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => DnetTimeline.AlignmentName((DnetTimelineAlignment)9));
        Assert.Throws<ArgumentOutOfRangeException>(() => DnetTimelineItem.StatusName((DnetTimelineItemStatus)9));
    }
}
