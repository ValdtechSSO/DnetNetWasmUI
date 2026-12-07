using System.Globalization;
using Dnet.NetWasm.Components.DatePickerWeekRaw;
using Dnet.NetWasm.Components.DatePickerWeekRaw.Infrastructure.Models;
using NetWasm.UI.Dom;

namespace Dnet.NetWasm.UnitTests;

public class DatePickerWeekRawTests
{
    private static TestRenderer Render(DnetDatePickerWeekRaw picker) => TestRenderer.Render(picker, new Services().AddDnet());

    private static DateTime Monday(DateTime date) => date.AddDays(-(((int)date.DayOfWeek + 6) % 7));

    [Fact]
    public void Shows_the_month_from_monday_with_this_week_selected()
    {
        var picker = new DnetDatePickerWeekRaw();
        using var r = Render(picker);
        var today = DateTime.Today;
        Assert.Equal(42, picker.Days.Count);
        Assert.Equal(7, picker.Days.Count(d => d.IsSelected));
        var monday = picker.Days.First(d => d.IsSelected);
        var es = Dnet.NetWasm.Localization.DnetLocalizer.ResolveCulture("es-ES");
        Assert.Equal(monday.Date.Year + " " + es.FormatDate(monday.Date, "MMMM dd") + " - " + es.FormatDate(monday.Date.AddDays(6), "MMMM dd"),
            picker.GetWeekInterval(monday, picker.Days.ToList()));
        Assert.Equal("Calendario", r.Find(".dnet-datepickerweek-raw-calendar").GetAttribute("aria-label"));
        var captions = r.FindAll(".dnet-datepickerweekca-raw-content-header-item").Select(e => e.Text).ToArray();
        Assert.Equal(["lun", "mar", "mié", "jue", "vie", "sáb", "dom"], captions);
        Assert.Equal(42, r.FindAll(".dnet-datepickerweekca-raw-day").Count);
        var month = new[] { "ENE", "FEB", "MAR", "ABR", "MAY", "JUN", "JUL", "AGO", "SEPT", "OCT", "NOV", "DIC" }[today.Month - 1];
        Assert.Equal(month + " " + today.Year, r.Find(".dnet-datepickerweekca-raw-period-button .dnet-button-wrapper span").Text);
        Assert.Equal(7, r.FindAll(".dnet-datepickerweekca-raw-day-selected").Count);
        Assert.Single(r.FindAll(".dnet-datepickerweekca-raw-day-today"));
        Assert.Equal("dnet-datepickerweekca-raw-arrow dnet-datepickerweekca-raw-arrow-up", r.Find(".dnet-datepickerweekca-raw-arrow").GetAttribute("class"));
    }

    [Fact]
    public void Choosing_a_day_reports_its_monday_to_sunday_week_and_hover_marks_the_week()
    {
        List<CalendarDay>? week = null;
        using var r = Render(new DnetDatePickerWeekRaw { OnWeekSelected = days => week = days });
        var cells = r.FindAll(".dnet-datepickerweekca-raw-day");
        var target = cells[30];   // a day of the fifth row
        r.Click(target);
        Scheduler.Flush();

        Assert.NotNull(week);
        Assert.Equal(7, week!.Count);
        Assert.Equal(DayOfWeek.Monday, week[0].Date.DayOfWeek);
        Assert.Equal(DayOfWeek.Sunday, week[6].Date.DayOfWeek);
        Assert.Equal("Monday", week[0].DayName);
        Assert.Equal(week[0].Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), week[0].FormattedDate);
        var selected = r.FindAll(".dnet-datepickerweekca-raw-day-selected");
        Assert.Equal(7, selected.Count);
        Assert.Equal(week.Select(d => d.DayNumber.ToString()), selected.Select(s => s.Text));

        r.Dispatch(cells[3], new DomEvent("mouseover"));
        Scheduler.Flush();
        Assert.Equal(7, r.FindAll(".dnet-datepickerweekca-raw-day-content.hovered").Count);
        r.Dispatch(cells[3], new DomEvent("mouseout"));
        Scheduler.Flush();
        Assert.Empty(r.FindAll(".dnet-datepickerweekca-raw-day-content.hovered"));
    }

    [Fact]
    public void Navigates_months_and_chooses_a_year_and_month()
    {
        using var r = Render(new DnetDatePickerWeekRaw());
        var today = DateTime.Today;
        r.Click(r.Find(".dnet-datepickerweekca-raw-next-button"));
        Scheduler.Flush();
        var next = new DateTime(today.Year, today.Month, 1).AddMonths(1);
        Assert.EndsWith(next.Year.ToString(), r.Find(".dnet-datepickerweekca-raw-period-button .dnet-button-wrapper span").Text);
        Assert.Equal(DayOfWeek.Monday, Monday(new DateTime(next.Year, next.Month, 1)).DayOfWeek);

        r.Click(r.Find(".dnet-datepickerweekca-raw-period-button"));
        Scheduler.Flush();
        Assert.Equal(next.Year + " - " + (next.Year + 20), r.Find(".dnet-datepickerweekca-raw-period-button .dnet-button-wrapper").Text.Trim());
        Assert.Equal(21, r.FindAll(".dnet-datepickerweekca-raw-year").Count);
        Assert.Equal("dnet-datepickerweekca-raw-arrow dnet-datepickerweekca-raw-arrow-down", r.Find(".dnet-datepickerweekca-raw-arrow").GetAttribute("class"));

        r.Click(r.FindAll(".dnet-datepickerweekca-raw-year")[2]);
        Scheduler.Flush();
        Assert.True(r.Find(".dnet-datepickerweekca-raw-next-button").HasAttribute("disabled"));
        Assert.Equal((next.Year + 2).ToString(), r.Find(".dnet-datepickerweekca-raw-period-button .dnet-button-wrapper").Text.Trim());
        var months = r.FindAll(".dnet-datepickerweekca-raw-month-content");
        Assert.Equal("ENE", months[0].Text);

        r.Click(r.FindAll(".dnet-datepickerweekca-raw-month")[1]);
        Scheduler.Flush();
        Assert.Equal("FEB " + (next.Year + 2), r.Find(".dnet-datepickerweekca-raw-period-button .dnet-button-wrapper span").Text);
        var firstCell = r.FindAll(".dnet-datepickerweekca-raw-day")[0].GetAttribute("aria-label");
        Assert.StartsWith("lunes", firstCell);
    }
}
