using Dnet.NetWasm.Components.DatePicker;
using Dnet.NetWasm.Components.DatePicker.Infrastructure.Models;
using Dnet.NetWasm.Components.Form;
using Dnet.NetWasm.Components.Overlay;
using NetWasm.UI.Dom;
using NetWasm.UI.Forms;

namespace Dnet.NetWasm.UnitTests;

public class DateRangePickerTests
{
    private sealed class Host(Func<Node> build) : Component
    {
        protected override Node Build() => Div(build(), new DnetOverlay { BaseZindex = 1100 });
    }

    private static TestRenderer Render(Func<Node> build)
    {
        var r = TestRenderer.Render(new Host(build), new Services().AddDnet());
        r.Viewport = new Rect(0, 0, 1280, 800);
        r.DispatchWindow(new DomEvent("resize"));
        Scheduler.Flush();
        return r;
    }

    private static TestElement Day(TestRenderer r, int day) =>
        r.FindAll(".cdk-overlay-pane .dnet-calendar-day")
            .Where(container => !container.GetAttribute("class")!.Contains("dnet-calendar-day-outside"))
            .Select(container => container.Find("[role=gridcell]"))
            .First(cell => cell.Text.Trim() == day.ToString());

    private static DateOnly D(int month, int day) => new(2026, month, day);

    [Fact]
    public void Typed_dates_parse_into_a_range_and_reject_an_end_before_the_start()
    {
        var value = new Signal<DnetDateRange?>(null);
        var typed = new List<DnetDateRange?>();
        var errors = new List<string>();
        using var r = Render(() => new DnetDateRangePicker
        {
            Value = value, Format = "dd/MM/yyyy", OpenOnFocus = false, OnRangeInput = typed.Add, OnError = errors.Add,
            StartPlaceholder = "Start", EndPlaceholder = "End", Attributes = [Id("range")],
        }.Render());

        var group = r.Find("#range");
        Assert.Equal("dnet-date-range-inputs", group.GetAttribute("class"));
        Assert.Equal("group", group.GetAttribute("role"));
        Assert.Equal("Calendario", group.GetAttribute("aria-label"));
        var start = r.Find(".dnet-date-range-start");
        var end = r.Find(".dnet-date-range-end");
        Assert.Equal("Fecha de inicio", start.GetAttribute("aria-label"));
        Assert.Equal("Fecha de fin", end.GetAttribute("aria-label"));
        Assert.Equal("Start", start.GetAttribute("placeholder"));
        Assert.Equal("–", r.Find(".dnet-date-range-separator").Text);

        r.Input(start, "05/06/2026");
        r.Input(end, "09/06/2026");
        Scheduler.Flush();
        Assert.Equal(new DnetDateRange(D(6, 5), D(6, 9)), value.Value);
        Assert.Equal(new DnetDateRange(D(6, 5), D(6, 9)), typed[^1]);

        r.Input(end, "01/06/2026");
        Scheduler.Flush();
        Assert.Equal(new DnetDateRange(D(6, 5), D(6, 9)), value.Value);
        Assert.Equal("La fecha de fin no puede ser anterior a la fecha de inicio.", errors[^1]);
        Assert.Equal("01/06/2026", end.Value);

        // A range written from code reaches the inputs.
        value.Value = new DnetDateRange(D(7, 1), D(7, 3));
        Scheduler.Flush();
        Assert.Equal("01/07/2026", start.Value);
        Assert.Equal("03/07/2026", end.Value);
    }

    [Fact]
    public void The_panel_previews_and_applies_a_range_with_actions()
    {
        var value = new Signal<DnetDateRange?>(null);
        var changes = new List<DnetDateRange?>();
        var errors = new List<string>();
        DnetDateRangePicker picker = null!;
        using var r = Render(() => (picker = new DnetDateRangePicker
        {
            Value = value, Format = "dd/MM/yyyy", StartAt = D(5, 1), OpenOnFocus = false, Responsive = false,
            OnRangeChange = changes.Add, OnError = errors.Add,
        }).Render());

        picker.OpenAsync();
        Scheduler.Flush();
        Assert.Contains("dnet-date-range-overlay", r.Find(".cdk-overlay-pane").GetAttribute("class"));
        Assert.Equal("true", r.Find(".dnet-date-range-start").GetAttribute("aria-expanded"));
        Assert.Empty(r.FindAll(".dnet-datepicker-reset-button-wrapper"));

        r.Click(r.Find(".dnet-datepicker-action-primary"));   // nothing chosen yet
        Scheduler.Flush();
        Assert.Equal("Selecciona una fecha de inicio y una fecha de fin.", errors[^1]);
        Assert.True(picker.IsOpen);

        r.Click(Day(r, 10));
        r.Dispatch(Day(r, 14), new DomEvent("pointerenter"));
        Scheduler.Flush();
        Assert.Contains("dnet-calendar-day-in-preview", Day(r, 12).Parent!.GetAttribute("class"));
        r.Click(Day(r, 14));
        Scheduler.Flush();
        Assert.Contains("dnet-calendar-day-in-range", Day(r, 12).Parent!.GetAttribute("class"));
        Assert.Null(value.Value);   // pending until Apply

        r.Click(r.Find(".dnet-datepicker-action-primary"));
        Scheduler.Flush();
        Assert.Equal(new DnetDateRange(D(5, 10), D(5, 14)), value.Value);
        Assert.Equal(new DnetDateRange(D(5, 10), D(5, 14)), changes[^1]);
        Assert.False(picker.IsOpen);
        Assert.Equal("10/05/2026", r.Find(".dnet-date-range-start").Value);
        Assert.Equal("14/05/2026", r.Find(".dnet-date-range-end").Value);
    }

    [Fact]
    public void Without_actions_a_complete_range_commits_and_the_field_clear_resets()
    {
        var field = new Field<DnetDateRange?>(null);
        var changes = new List<DnetDateRange?>();
        DnetDateRangePicker picker = null!;
        using var r = Render(() => new DnetFormField
        {
            Label = "Travel dates", UseClearButton = true,
            ChildContent = new Slot(() => (picker = new DnetDateRangePicker
            {
                Field = field, StartAt = D(8, 1), ShowActions = false, OpenOnFocus = false, Responsive = false, OnRangeChange = changes.Add,
            }).Render()),
        }.Render());

        Assert.Equal("dnet-date-range-inputs valid", r.Find(".dnet-date-range-inputs").GetAttribute("class"));
        r.KeyDown(r.Find(".dnet-date-range-start"), "ArrowDown");
        Scheduler.Flush();
        r.Click(Day(r, 3));
        Scheduler.Flush();
        Assert.True(picker.IsOpen);
        r.Click(Day(r, 6));
        Scheduler.Flush();
        Assert.False(picker.IsOpen);
        Assert.Equal(new DnetDateRange(D(8, 3), D(8, 6)), field.Value);
        Assert.Equal("dnet-date-range-inputs modified valid", r.Find(".dnet-date-range-inputs").GetAttribute("class"));
        Assert.Contains("dnet-form-field-label-raised", r.Find(".dnet-form-field-plain-wrapper").GetAttribute("class"));

        r.Click(r.Find(".dnet-form-field-plain-control-container .dnet-component-icon-wrapper"));
        Scheduler.Flush();
        Assert.Null(field.Value);
        Assert.Null(changes[^1]);
        Assert.Equal("", r.Find(".dnet-date-range-start").Value);
        Assert.Equal("", r.Find(".dnet-date-range-end").Value);
    }
}
