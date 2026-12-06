using Dnet.NetWasm.Components.DatePickerWeek;
using Dnet.NetWasm.Components.DatePickerWeek.Infrastructure.Models;
using Dnet.NetWasm.Components.DatePickerWeek.Infrastructure.Services;
using Dnet.NetWasm.Components.Form;
using Dnet.NetWasm.Components.Overlay;
using Dnet.NetWasm.Localization;
using NetWasm.UI.Dom;
using NetWasm.UI.Forms;

namespace Dnet.NetWasm.UnitTests;

/// <summary>Dnet.Blazor's DatePickerWeekFieldTests and the week cases of DateTimeLocalizationTests, plus the panel's limits.</summary>
public class DatePickerWeekTests
{
    private sealed class Host(Func<Node> build) : Component
    {
        protected override Node Build() => Div(build(), new DnetOverlay { BaseZindex = 1100 });
    }

    private static readonly DnetCulture Spanish = DnetLocalizer.ResolveCulture("es-ES");

    private static TestRenderer Render(Func<Node> build, DnetLocalizer? localizer = null)
    {
        var services = new Services().AddDnet();
        if (localizer is not null) services.Add(localizer);
        var r = TestRenderer.Render(new Host(build), services);
        r.Viewport = new Rect(0, 0, 1280, 800);
        r.DispatchWindow(new DomEvent("resize"));
        Scheduler.Flush();
        return r;
    }

    private static DateTime Monday(DateTime date) => date.AddDays(-(((int)date.DayOfWeek + 6) % 7)).Date;

    private static string Week(DateTime monday, DnetCulture? culture = null) =>
        monday.Year + " / " + (culture ?? Spanish).FormatDate(monday, "MMMM dd") + " - " + (culture ?? Spanish).FormatDate(monday.AddDays(6), "MMMM dd");

    [Fact]
    public void An_empty_value_receives_this_week_without_a_change_event()
    {
        var value = new Signal<string>("");
        var changes = new List<string>();
        using var r = Render(() => new DnetDatePickerWeek { Value = value, ValueChanged = changes.Add, PlaceHolder = "Choose a week" }.Render());

        var expected = Week(Monday(DateTime.Today));
        Assert.Equal(expected, value.Value);
        Assert.Empty(changes);
        var root = r.Find(".mat-select");
        Assert.Equal("mat-select dnet-plain-select", root.GetAttribute("class"));
        Assert.Equal("Elegir semana", root.GetAttribute("aria-label"));
        Assert.Equal(expected, r.Find(".mat-select-value-text .mat-select-min-line").Text.Trim());
        Assert.Empty(r.FindAll(".mat-select-placeholder"));
        Assert.Single(r.FindAll(".dnet-plain-select-arrow-wrapper .dnet-plain-select-arrow"));

        // Text written from code is shown as it is; an empty value shows the placeholder.
        value.Value = "";
        Scheduler.Flush();
        Assert.Equal("Choose a week", r.Find(".mat-select-placeholder").Text);
        Assert.Empty(r.FindAll(".mat-select-value-text"));
        value.Value = "Saved week selection";
        Scheduler.Flush();
        Assert.Equal("Saved week selection", r.Find(".mat-select-value-text").Text.Trim());
        Assert.Empty(changes);
    }

    [Theory]
    [InlineData("Saved week selection")]
    [InlineData("")]
    public void In_a_form_field_the_label_follows_the_value(string initial)
    {
        var field = new Field<string>(initial);
        DnetDatePickerWeek picker = null!;
        using var r = Render(() => new DnetFormField
        {
            Label = "Current week",
            ChildContent = new Slot(() => (picker = new DnetDatePickerWeek { Field = field, PlaceHolder = "Choose a week" }).Render()),
        }.Render());

        Assert.False(string.IsNullOrWhiteSpace(field.Value));
        if (initial.Length > 0) Assert.Equal(initial, field.Value);
        Assert.False(field.Touched);
        Assert.Equal(field.Value, r.Find(".mat-select-value-text").Text.Trim());
        Assert.Equal("Current week", r.Find("label").Text);
        Assert.Contains("dnet-form-field-label-raised", r.Find(".dnet-form-field-plain-wrapper").GetAttribute("class"));

        field.Value = "";
        Scheduler.Flush();
        Assert.DoesNotContain("dnet-form-field-label-raised", r.Find(".dnet-form-field-plain-wrapper").GetAttribute("class"));
        Assert.Equal("Choose a week", r.Find(".mat-select-placeholder").Text.Trim());

        // UpdateValue writes the week of a date from code.
        picker.UpdateValue("2026-05-13");
        Scheduler.Flush();
        Assert.Equal(Week(new DateTime(2026, 5, 11)), field.Value);
        Assert.Equal("2026 / mayo 11 - mayo 17", field.Value);
        Assert.Equal(field.Value, r.Find(".mat-select-value-text").Text.Trim());
        Assert.Contains("dnet-form-field-label-raised", r.Find(".dnet-form-field-plain-wrapper").GetAttribute("class"));
        Assert.False(field.Touched);
    }

    [Fact]
    public void The_panel_opens_on_the_selected_week_and_a_chosen_day_sets_its_week()
    {
        var field = new Field<string>("");
        var changes = new List<string>();
        List<CalendarDay>? week = null;
        DnetDatePickerWeek picker = null!;
        using var r = Render(() => new DnetFormField
        {
            Label = "Current week",
            ChildContent = new Slot(() => (picker = new DnetDatePickerWeek
            {
                Field = field, ValueChanged = changes.Add, OnWeekSelected = days => week = days,
            }).Render()),
        }.Render());

        picker.UpdateValue("2026-05-13");
        Scheduler.Flush();
        r.Click(r.Find(".mat-select"));
        Scheduler.Flush();
        Assert.True(picker.IsOpen);
        var pane = r.Find(".cdk-overlay-pane");
        Assert.Equal("Elegir semana", pane.GetAttribute("aria-label"));
        Assert.Single(r.FindAll(".cdk-overlay-transparent-backdrop"));
        Assert.Equal("MAY 2026", r.Find(".dnet-datepickerweekca-period-button .dnet-button-wrapper span").Text);
        var selected = r.FindAll(".dnet-datepickerweekca-day-selected");
        Assert.Equal(["11", "12", "13", "14", "15", "16", "17"], selected.Select(s => s.Text));
        Assert.Equal("Restablecer", r.Find(".dnet-datepicker-reset-button-wrapper").Text.Trim());

        r.Click(r.FindAll(".dnet-datepickerweekca-day").First(cell => cell.Text.Trim() == "20"));
        Scheduler.Flush();
        Assert.Equal("2026 / mayo 18 - mayo 24", field.Value);
        Assert.Equal(["2026 / mayo 18 - mayo 24"], changes);
        Assert.True(field.Touched);
        Assert.NotNull(week);
        Assert.Equal(7, week!.Count);
        Assert.Equal(new DateTime(2026, 5, 18), week[0].Date);
        Assert.Equal("Monday", week[0].DayName);
        Assert.Equal("2026-05-24", week[6].FormattedDate);
        Assert.False(picker.IsOpen);
        Assert.Empty(r.FindAll(".cdk-overlay-pane"));
        Assert.Equal(field.Value, r.Find(".mat-select-value-text").Text.Trim());

        // An external clear, then a choice in the panel, raise the label again.
        field.Value = "";
        Scheduler.Flush();
        Assert.DoesNotContain("dnet-form-field-label-raised", r.Find(".dnet-form-field-plain-wrapper").GetAttribute("class"));
        r.Click(r.Find(".mat-select"));
        Scheduler.Flush();
        var today = DateTime.Today;
        Assert.Equal(Spanish.AbbreviatedMonthNames[today.Month - 1].ToUpperInvariant() + " " + today.Year,
            r.Find(".dnet-datepickerweekca-period-button .dnet-button-wrapper span").Text);
        r.Click(r.FindAll(".dnet-datepickerweekca-day").First(cell => cell.Text.Trim() == "12"));
        Scheduler.Flush();
        Assert.Equal(Week(Monday(new DateTime(today.Year, today.Month, 12))), field.Value);
        Assert.Contains("dnet-form-field-label-raised", r.Find(".dnet-form-field-plain-wrapper").GetAttribute("class"));
        Assert.Equal(2, changes.Count);
    }

    [Fact]
    public void A_language_change_rewrites_the_shown_week_but_not_the_value()
    {
        var localizer = new DnetLocalizer("es-ES");
        var value = new Signal<string>("");
        var changes = 0;
        DnetDatePickerWeek picker = null!;
        using var r = Render(() => (picker = new DnetDatePickerWeek { Value = value, ValueChanged = _ => changes++ }).Render(), localizer);
        var saved = value.Value;

        r.Click(r.Find(".mat-select"));
        Scheduler.Flush();
        Assert.Equal("lun", r.Find(".dnet-datepickerweekca-content-header-item").Text);
        var selected = r.FindAll(".dnet-datepickerweekca-day-selected").Select(s => s.Text).ToArray();

        localizer.SetCulture("en-US");
        Scheduler.Flush();
        Assert.Equal("Choose week", r.Find(".mat-select").GetAttribute("aria-label"));
        Assert.Equal("Choose week", r.Find(".cdk-overlay-pane").GetAttribute("aria-label"));
        Assert.Equal("Mon", r.Find(".dnet-datepickerweekca-content-header-item").Text);
        Assert.Equal("Reset", r.Find(".dnet-datepicker-reset-button-wrapper").Text.Trim());
        Assert.Equal(selected, r.FindAll(".dnet-datepickerweekca-day-selected").Select(s => s.Text));
        Assert.Equal(saved, value.Value);
        Assert.Equal(0, changes);
        Assert.Equal(Week(Monday(DateTime.Today), DnetLocalizer.ResolveCulture("en-US")), r.Find(".mat-select-value-text").Text.Trim());
        Assert.Contains(DnetLocalizer.ResolveCulture("en-US").MonthNames[DateTime.Today.Month - 1], r.Find(".mat-select-value-text").Text);
    }

    [Fact]
    public void Disabled_does_not_open_and_reaches_the_form_field()
    {
        var disabled = new Signal<bool>(true);
        DnetDatePickerWeek picker = null!;
        using var r = Render(() => new DnetFormField
        {
            Label = "Current week",
            ChildContent = new Slot(() => (picker = new DnetDatePickerWeek { Disabled = new(() => disabled.Value) }).Render()),
        }.Render());

        Assert.Contains("dnet-control-disable", r.Find(".dnet-form-field-plain-control-container").GetAttribute("class"));
        r.Click(r.Find(".mat-select"));
        Scheduler.Flush();
        Assert.False(picker.IsOpen);

        disabled.Value = false;
        Scheduler.Flush();
        Assert.DoesNotContain("dnet-control-disable", r.Find(".dnet-form-field-plain-control-container").GetAttribute("class"));
        r.Click(r.Find(".mat-select"));
        Scheduler.Flush();
        Assert.True(picker.IsOpen);
        r.Click(r.Find(".cdk-overlay-backdrop"));
        Scheduler.Flush();
        Assert.False(picker.IsOpen);
    }

    [Fact]
    public void The_panel_honours_limits_the_filter_and_reset()
    {
        var service = new DatePickerWeekService();
        var reported = new List<List<CalendarDay>>();
        service.OnDaySelected += reported.Add;
        DnetDatePickerWeekPanel panel = null!;
        using var r = Render(() => (panel = new DnetDatePickerWeekPanel
        {
            DatePickerService = service,
            SelectedDay = new CalendarDay { Date = new DateTime(2026, 5, 13), Year = 2026, Month = 5, DayNumber = 13 },
            MinDayValue = new DateTime(2026, 4, 29),
            MaxDayValue = new DateTime(2027, 2, 10),
            DatepickerFilter = day => day.DayIndex == 0,
        }).Render());

        Assert.Equal(42, panel.Days.Count);
        Assert.Equal(new DateTime(2026, 4, 27), panel.Days[0].Date);
        Assert.Equal(["11", "12", "13", "14", "15", "16", "17"], r.FindAll(".dnet-datepickerweekca-day-selected").Select(s => s.Text));
        Assert.All(panel.Days, day => Assert.Equal(day.Date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), day.FormattedDate));
        Assert.Equal("lunes, 27 de abril de 2026", r.FindAll(".dnet-datepickerweekca-day")[0].GetAttribute("aria-label"));
        Assert.Equal("2026 abril 27 - mayo 03", panel.GetWeekInterval(panel.Days[3], panel.Days.ToList()));

        // Dnet.Blazor numbers the leading days of the previous month backwards: April 30 has DayIndex 0, so the
        // sample's filter disables it; April 28 is before the minimum.
        Assert.Equal(0, panel.Days[3].DayIndex);
        Assert.Equal(3, panel.Days[0].DayIndex);
        var cells = r.FindAll(".dnet-datepickerweekca-day");
        r.Click(cells[3]);
        r.Click(cells[1]);
        Scheduler.Flush();
        Assert.Empty(reported);
        r.Click(cells[2]);   // April 29, the minimum
        Scheduler.Flush();
        Assert.Single(reported);
        Assert.Equal(new DateTime(2026, 4, 27), reported[0][0].Date);
        Assert.Equal(["27", "28", "29", "30", "1", "2", "3"], r.FindAll(".dnet-datepickerweekca-day-selected").Select(c => c.Text));

        // Years and months outside the limits are marked and ignored.
        r.Click(r.Find(".dnet-datepickerweekca-period-button"));
        Scheduler.Flush();
        var years = r.FindAll(".dnet-datepickerweekca-year-content");
        Assert.Equal("dnet-datepickerweekca-year-content dnet-datepickerweekca-year-today", years[0].GetAttribute("class"));
        Assert.Equal("dnet-datepickerweekca-year-content disabled", years[2].GetAttribute("class"));
        r.Click(years[2].Parent!);
        Scheduler.Flush();
        Assert.Equal(21, r.FindAll(".dnet-datepickerweekca-year").Count);
        r.Click(r.FindAll(".dnet-datepickerweekca-year")[1]);
        Scheduler.Flush();
        var months = r.FindAll(".dnet-datepickerweekca-month-content");
        Assert.Equal("ENE", months[0].Text);
        Assert.Equal("dnet-datepickerweekca-month-content", months[1].GetAttribute("class"));
        Assert.Equal("dnet-datepickerweekca-month-content disabled", months[2].GetAttribute("class"));
        r.Click(months[2].Parent!);
        Scheduler.Flush();
        Assert.Equal(12, r.FindAll(".dnet-datepickerweekca-month").Count);
        r.Click(months[1].Parent!);
        Scheduler.Flush();
        Assert.Equal("FEB 2027", r.Find(".dnet-datepickerweekca-period-button .dnet-button-wrapper span").Text);

        // Reset shows the working month again and reports today's week only when it is in view.
        r.Click(r.Find(".dnet-datepicker-reset-button-wrapper"));
        Scheduler.Flush();
        Assert.Single(reported);
        Assert.Empty(r.FindAll(".dnet-datepickerweekca-day-selected"));
    }

    [Fact]
    public void Reset_reports_todays_week_when_it_is_shown()
    {
        var service = new DatePickerWeekService();
        var reported = new List<List<CalendarDay>>();
        service.OnDaySelected += reported.Add;
        using var r = Render(() => new DnetDatePickerWeekPanel { DatePickerService = service, SelectedDay = new CalendarDay { DayNumber = -1 } }.Render());

        Assert.Equal(7, r.FindAll(".dnet-datepickerweekca-day-selected").Count);
        Assert.Single(r.FindAll(".dnet-datepickerweekca-day-today"));
        r.Click(r.Find(".dnet-datepicker-reset-button-wrapper"));
        Scheduler.Flush();
        Assert.Single(reported);
        Assert.Equal(Monday(DateTime.Today), reported[0][0].Date);
        Assert.Equal(7, reported[0].Count);
    }
}
