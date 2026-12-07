using Dnet.NetWasm.Components.DatePicker;
using Dnet.NetWasm.Components.DatePicker.Infrastructure.Enums;
using Dnet.NetWasm.Components.DatePicker.Infrastructure.Models;
using Dnet.NetWasm.Localization;
using NetWasm.UI.Dom;

namespace Dnet.NetWasm.UnitTests;

public class CalendarTests
{
    private static readonly DnetCulture Spanish = DnetLocalizer.ResolveCulture("es-ES");

    private static TestRenderer Render(DnetCalendar calendar) => TestRenderer.Render(calendar, new Services().AddDnet());

    // The day's button in the displayed month (the grid also shows days of the next and previous months).
    private static TestElement Day(TestRenderer r, int day) =>
        r.FindAll(".dnet-calendar-day")
            .Where(container => !container.GetAttribute("class")!.Contains("dnet-calendar-day-outside"))
            .Select(container => container.Find("[role=gridcell]"))
            .First(cell => cell.Text.Trim() == day.ToString());

    [Fact]
    public void Uses_the_culture_grid_roles_and_keyboard_navigation()
    {
        DateOnly? selected = null;
        var picked = new List<DateOnly>();
        using var r = Render(new DnetCalendar
        {
            StartAt = new DateOnly(2026, 5, 15), Culture = Spanish, ValueChanged = value => selected = value, DateSelected = picked.Add,
        });

        Assert.Equal("Calendario", r.Find(".dnet-calendar").GetAttribute("aria-label"));
        var header = r.Find("[role=columnheader]");
        Assert.Equal("LU", header.Text.Trim());
        Assert.Equal("lunes", header.GetAttribute("aria-label"));
        Assert.Equal(42, r.FindAll("[role=gridcell]").Count);
        Assert.Equal("mayo de 2026", r.Find(".dnet-calendar-period-button .dnet-button-wrapper").Text);
        Assert.Equal("mayo de 2026", r.Find(".dnet-calendar-content-body").GetAttribute("aria-label"));
        Assert.Equal("Elegir mes y año", r.Find(".dnet-calendar-period-button").GetAttribute("aria-label"));
        Assert.Equal("dnet-calendar-arrow dnet-calendar-arrow-down", r.Find(".dnet-calendar-arrow").GetAttribute("class"));

        var active = r.Find("[role=gridcell][tabindex='0']");
        Assert.Equal("15", active.Text);
        Assert.Equal("viernes, 15 de mayo de 2026", active.GetAttribute("aria-label"));
        r.KeyDown(active, "ArrowRight");
        Scheduler.Flush();
        var moved = r.Find("[role=gridcell][tabindex='0']");
        Assert.Equal("16", moved.Text);

        // PageDown moves a month; the grid follows.
        r.KeyDown(moved, "PageDown");
        Scheduler.Flush();
        Assert.Equal("junio de 2026", r.Find(".dnet-calendar-period-button .dnet-button-wrapper").Text);
        Assert.Equal("16", r.Find("[role=gridcell][tabindex='0']").Text);

        r.KeyDown(r.Find("[role=gridcell][tabindex='0']"), "Enter");
        Scheduler.Flush();
        Assert.Equal(new DateOnly(2026, 6, 16), selected);
        Assert.Equal([new DateOnly(2026, 6, 16)], picked);
    }

    [Fact]
    public void Selection_follows_the_value_and_limits_disable_days_and_periods()
    {
        var value = new Signal<DateOnly?>(new DateOnly(2026, 5, 10));
        using var r = Render(new DnetCalendar
        {
            Value = value, Min = new DateOnly(2026, 5, 5), Max = new DateOnly(2026, 6, 20), Culture = Spanish,
            ValueChanged = v => value.Value = v,
            DateClass = date => date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? "sample-weekend" : null,
        });

        var ten = Day(r, 10);
        Assert.Contains("dnet-calendar-day-selected", ten.GetAttribute("class"));
        Assert.Equal("true", ten.GetAttribute("aria-selected"));
        Assert.Contains("sample-weekend", Day(r, 9).GetAttribute("class"));   // a Saturday
        Assert.True(Day(r, 4).HasAttribute("disabled"));
        Assert.Contains("disabled", Day(r, 4).GetAttribute("class"));
        Assert.True(r.Find(".dnet-calendar-previous-button").HasAttribute("disabled"));
        Assert.False(r.Find(".dnet-calendar-next-button").HasAttribute("disabled"));

        r.Click(Day(r, 12));
        Scheduler.Flush();
        Assert.Equal(new DateOnly(2026, 5, 12), value.Value);
        Assert.Contains("dnet-calendar-day-selected", Day(r, 12).GetAttribute("class"));
        Assert.DoesNotContain("dnet-calendar-day-selected", Day(r, 10).GetAttribute("class"));

        r.Click(r.Find(".dnet-calendar-next-button"));
        Scheduler.Flush();
        Assert.Equal("junio de 2026", r.Find(".dnet-calendar-period-button .dnet-button-wrapper").Text);
        Assert.True(r.Find(".dnet-calendar-next-button").HasAttribute("disabled"));
        Assert.True(Day(r, 21).HasAttribute("disabled"));
        Assert.Contains("dnet-calendar-day-outside", r.FindAll(".dnet-calendar-day")[^1].GetAttribute("class"));   // June 2026 starts on a Monday: the trailing days are July's
    }

    [Fact]
    public void Range_selection_previews_and_completes_with_the_default_strategy()
    {
        var range = new Signal<DnetDateRange?>(null);
        var preview = new Signal<DnetDateRange?>(null);
        using var r = Render(new DnetCalendar
        {
            StartAt = new DateOnly(2026, 5, 1), RangeSelection = true, Range = range, PreviewRange = preview, Culture = Spanish,
            RangeChanged = value => range.Value = value, PreviewRangeChanged = value => preview.Value = value,
        });

        r.Click(Day(r, 10));
        Scheduler.Flush();
        Assert.Equal(new DnetDateRange(new DateOnly(2026, 5, 10)), range.Value);
        Assert.Contains("dnet-calendar-day-range-start", Day(r, 10).Parent!.GetAttribute("class"));

        r.Dispatch(Day(r, 13), new DomEvent("pointerenter"));
        Scheduler.Flush();
        Assert.Contains("dnet-calendar-day-in-preview", Day(r, 12).Parent!.GetAttribute("class"));

        r.Click(Day(r, 7));   // before the start: becomes the start, the old start the end
        Scheduler.Flush();
        Assert.Equal(new DnetDateRange(new DateOnly(2026, 5, 7), new DateOnly(2026, 5, 10)), range.Value);
        Assert.Equal(new DnetDateRange(), preview.Value);
        var eight = Day(r, 8).Parent!.GetAttribute("class");
        Assert.Contains("dnet-calendar-day-in-range", eight);
        Assert.Contains("dnet-calendar-day-range-end", Day(r, 10).Parent!.GetAttribute("class"));
        Assert.Equal("true", Day(r, 8).GetAttribute("aria-selected"));
    }

    [Fact]
    public void Year_and_month_views_choose_a_period()
    {
        var views = new List<DnetCalendarView>();
        var years = new List<int>();
        var months = new List<DateOnly>();
        using var r = Render(new DnetCalendar
        {
            StartAt = new DateOnly(2026, 5, 1), Culture = Spanish, Max = new DateOnly(2030, 3, 31),
            ViewChanged = views.Add, YearSelected = years.Add, MonthSelected = months.Add,
        });

        r.Click(r.Find(".dnet-calendar-period-button"));
        Scheduler.Flush();
        Assert.Equal([DnetCalendarView.MultiYear], views);
        Assert.Equal("2017 – 2040", r.Find(".dnet-calendar-period-button .dnet-button-wrapper").Text);
        Assert.Equal(24, r.FindAll(".dnet-calendar-year-content").Count);
        Assert.Equal("dnet-calendar-year-content dnet-calendar-year-selected", r.FindAll(".dnet-calendar-year-content").Single(y => y.Text == "2026").GetAttribute("class"));
        Assert.True(r.FindAll(".dnet-calendar-year-content").Single(y => y.Text == "2031").HasAttribute("disabled"));

        r.Click(r.FindAll(".dnet-calendar-year-content").Single(y => y.Text == "2030"));
        Scheduler.Flush();
        Assert.Equal([2030], years);
        Assert.Equal("2030", r.Find(".dnet-calendar-period-button .dnet-button-wrapper").Text);
        var monthButtons = r.FindAll(".dnet-calendar-month-content");
        Assert.Equal(12, monthButtons.Count);
        Assert.Equal("ene", monthButtons[0].Text);
        Assert.True(monthButtons[3].HasAttribute("disabled"));   // April 2030 is after Max

        r.Click(monthButtons[1]);
        Scheduler.Flush();
        Assert.Equal([new DateOnly(2030, 2, 1)], months);
        Assert.Equal([DnetCalendarView.MultiYear, DnetCalendarView.Year, DnetCalendarView.Month], views);
        Assert.Equal("febrero de 2030", r.Find(".dnet-calendar-period-button .dnet-button-wrapper").Text);
    }

    [Fact]
    public void Custom_day_content_footer_and_escape()
    {
        var escapes = 0;
        var value = new Signal<DateOnly?>(new DateOnly(2026, 5, 3));
        using var r = Render(new DnetCalendar
        {
            Value = value, Culture = Spanish, ValueChanged = v => value.Value = v, EscapePressed = () => escapes++,
            DayContent = new Slot<DnetCalendarCellContext>(context => Span(Class(context.IsSelected ? "mine selected" : "mine"), context.Date.Day.ToString())),
            FooterContent = new Slot(() => Span(Class("foot"), "Footer")),
        });

        Assert.Equal("Footer", r.Find(".dnet-calendar-footer .foot").Text);
        Assert.Equal("mine selected", r.FindAll(".mine").Single(s => s.Text == "3" && s.Parent!.Parent!.GetAttribute("class")!.Contains("dnet-calendar-day") && !s.Parent!.Parent!.GetAttribute("class")!.Contains("outside")).GetAttribute("class"));
        value.Value = new DateOnly(2026, 5, 4);
        Scheduler.Flush();
        Assert.Single(r.FindAll(".mine.selected"));
        Assert.Equal("4", r.Find(".mine.selected").Text);

        r.KeyDown(r.Find("[role=gridcell][tabindex='0']"), "Escape");
        Assert.Equal(1, escapes);
    }
}
