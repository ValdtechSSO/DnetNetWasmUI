using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Dnet.NetWasm.Components.DatePicker;
using Dnet.NetWasm.Components.DatePicker.Infrastructure.Enums;
using Dnet.NetWasm.Components.DatePicker.Infrastructure.Models;
using Dnet.NetWasm.Components.DatePickerWeek;
using Dnet.NetWasm.Components.DatePickerWeekRaw;
using Dnet.NetWasm.Components.Form;
using Dnet.NetWasm.Infrastructure.Enums;
using Dnet.NetWasm.Showcase.Localization;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;
using WeekDay = Dnet.NetWasm.Components.DatePickerWeek.Infrastructure.Models.CalendarDay;
using RawWeekDay = Dnet.NetWasm.Components.DatePickerWeekRaw.Infrastructure.Models.CalendarDay;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>
/// /DatePicker — port of samples/Dnet.Shared/Pages/DatePicker.razor: a departure day, a trip range, an inline calendar,
/// the display format, a week picker and an inline week calendar.
/// </summary>
public sealed class DatePickerPage : Component
{
    private static readonly string[] DisplayFormats = ["dd/MM/yyyy", "MM/dd/yyyy", "yyyy-MM-dd"];
    private static readonly string[] AcceptedFormats = ["dd/MM/yyyy", "d/M/yyyy", "MM/dd/yyyy", "yyyy-MM-dd", "yyyy/MM/dd", "yyyy/M/d"];

    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var format = new Signal<string>("dd/MM/yyyy");
        var form = new global::NetWasm.UI.Forms.Form();
        var departureDay = form.Field(DateTime.Today.ToString(format.Peek(), CultureInfo.InvariantCulture),
            DnetValidators.Required<string>("DepartureDay", "Choose a departure day."));
        var travelRange = new global::NetWasm.UI.Forms.Field<DnetDateRange?>(null);
        var weekForm = new global::NetWasm.UI.Forms.Form();
        var weekDay = weekForm.Field(string.Empty, DnetValidators.Required<string>("DepartureDay", "Choose a departure day."));
        var inlineDate = new Signal<DateOnly?>(new DateOnly(2026, 8, 15));
        var calendarSelectionStatus = new Signal<string>("Dates after today are unavailable.");
        var today = DateTime.Today;
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        var weekDates = new Signal<(DateTime Start, DateTime End)?>((monday, monday.AddDays(6)));
        var inlineWeekDates = new Signal<(DateTime Start, DateTime End)?>((monday, monday.AddDays(6)));

        string FormatWeek(DateTime start, DateTime end) =>
            s.Culture.FormatDate(start, "dd MMM yyyy") + " – " + s.Culture.FormatDate(end, "dd MMM yyyy");

        string Short(DateOnly? date) => date is { } d ? s.Culture.FormatDate(d.ToDateTime(TimeOnly.MinValue), "dd MMM yyyy") : string.Empty;

        string TravelRangeLabel()
        {
            var range = travelRange.Value;
            if (range is null || range.IsEmpty) return "No travel dates selected";
            if (range.Start is null) return "End: " + Short(range.End) + " · Choose a start date";
            if (range.End is null) return "Start: " + Short(range.Start) + " · Choose an end date";
            return Short(range.Start) + " – " + Short(range.End);
        }

        void ChangeDateFormat(string next) => Scheduler.Batch(() =>
        {
            if (DateTime.TryParseExact(departureDay.Peek(), format.Peek(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var selected))
                departureDay.Value = selected.ToString(next, CultureInfo.InvariantCulture);
            format.Value = next;
        });

        void WeekSelected(List<WeekDay> days)
        {
            if (days.Count > 0) weekDates.Value = (days.Min(day => day.Date), days.Max(day => day.Date));
        }

        void RawWeekSelected(List<RawWeekDay> days)
        {
            if (days.Count > 0) inlineWeekDates.Value = (days.Min(day => day.Date), days.Max(day => day.Date));
        }

        Node Trigger(string labelKey) => Html.Button(Class("dnet-datepicker-icon-wrapper date-picker-trigger"), Attr("type", "button"),
            Attr("aria-label", () => s[labelKey]), Span(Class("dnet-datepicker-icon"), Attr("aria-hidden", "true")));

        return new DemoPage
        {
            Id = "demo-date-picker",
            Title = () => s["DatePicker.DatePicker"],
            Category = () => s["DatePicker.DateAndTime"],
            Description = () => s["DatePicker.ChooseADayPlanADateRangeOr"],
            Badge = () => s["DatePicker.DaysRangesWeeks"],
            ChildContent = new Slot(() => Div(Class("demo-grid"),
                new DemoCard
                {
                    Id = "date-picker-single",
                    Title = () => s["DatePicker.RecordADepartureDay"],
                    Description = () => s["DatePicker.TypeADateOrOpenTheCalendarThis"],
                    ChildContent = new Slot(() => Html.Form(OnSubmit(_ => { }),
                        Div(Class("demo-stack"),
                            new DnetFormField
                            {
                                Label = new(() => s["DatePicker.DepartureDay"]), UseClearButton = true, IsRequired = true,
                                ChildContent = new Slot(() => new DnetDatePicker
                                {
                                    Field = departureDay,
                                    OnDaySelected = day => calendarSelectionStatus.Value = "Picked from the calendar: " + day.FormattedDate,
                                    PlaceHolder = new(() => s["DatePicker.DepartureDay"]),
                                    AriaLabel = new(() => s["DatePicker.DepartureDay"]),
                                    Format = new(() => format.Value),
                                    MaxDayValue = DateTime.Today,
                                    Formats = AcceptedFormats,
                                }.Render()),
                                SufixContent = new Slot(() => Trigger("DatePicker.OpenDepartureCalendar")),
                                ErrorContent = new Slot(() => SampleValidation.Message(s, departureDay)),
                            },
                            P(Class("demo-status"), Attr("role", "status"), Text(() => s.Display(calendarSelectionStatus.Value)))))),
                    Footer = new Slot(() => Span(Class("demo-value"), Attr("role", "status"),
                        Text(() => s.Format("Common.Departure0",
                            s.Text(string.IsNullOrWhiteSpace(departureDay.Value) ? "No date selected" : departureDay.Value))))),
                },
                new DemoCard
                {
                    Id = "date-picker-range",
                    Title = () => s["DatePicker.PlanATrip"],
                    Description = () => s["DatePicker.ChooseTheStartAndEndOfAnUpcoming"],
                    ChildContent = new Slot(() => Html.Form(OnSubmit(_ => { }),
                        new DnetFormField
                        {
                            Label = new(() => s["DatePicker.TravelDates"]), UseClearButton = true,
                            ChildContent = new Slot(() => new DnetDateRangePicker
                            {
                                Field = travelRange,
                                StartPlaceholder = new(() => s["DatePicker.Start"]),
                                EndPlaceholder = new(() => s["DatePicker.End"]),
                                Format = "dd/MM/yyyy",
                                Min = DateOnly.FromDateTime(DateTime.Today),
                                ShowActions = true,
                            }.Render()),
                            SufixContent = new Slot(() => Trigger("DatePicker.OpenTravelDatesCalendar")),
                        })),
                    Footer = new Slot(() => Span(Class("demo-value"), Attr("role", "status"), Text(() => s.Display(TravelRangeLabel())))),
                },
                new DemoCard
                {
                    Title = () => s["DatePicker.CalendarInThePage"],
                    Description = () => s["DatePicker.KeepTheMonthVisibleWhenChoosingADay"],
                    ChildContent = new Slot(() => Div(Class("date-calendar-preview"),
                        new DnetCalendar
                        {
                            Value = new(() => inlineDate.Value),
                            ValueChanged = date => inlineDate.Value = date,
                            StartAt = new DateOnly(2026, 8, 1),
                            StartView = DnetCalendarView.Month,
                            DateClass = date => date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? "sample-weekend" : null,
                        })),
                    Footer = new Slot(() => Span(Class("demo-value"), Attr("role", "status"),
                        Text(() => s.Format("Common.SelectedDay0", inlineDate.Value is { } date
                            ? s.Culture.FormatDate(date.ToDateTime(TimeOnly.MinValue), "dd MMMM yyyy")
                            : s.Text("No date selected"))))),
                },
                new DemoCard
                {
                    Title = () => s["DatePicker.ChooseTheDisplayFormat"],
                    Description = () => s["DatePicker.ChangeHowTheDepartureDayIsWrittenThe"],
                    ChildContent = new Slot(() => Div(Class("demo-stack"),
                        Div(Class("demo-actions"), Attr("role", "group"), Attr("aria-label", () => s["DatePicker.DepartureDateFormat"]),
                            Spread(DisplayFormats.Select(option => (Content)Html.Button(Attr("type", "button"), Class("date-format-option"),
                                Attr("aria-pressed", () => format.Value == option ? "true" : "false"),
                                OnClick(_ => ChangeDateFormat(option)), Text(() => s.Display(option)))).ToArray())),
                        Div(Class("demo-preview"),
                            Span(Class("demo-info"), s.T("DatePicker.ActiveFormat")),
                            P(Class("demo-value"), Text(() => s.Display(format.Value))),
                            Span(Class("demo-muted"), s.T("DatePicker.TheSelectedDayIsPreservedWhenYouChange"))))),
                },
                new DemoCard
                {
                    Id = "date-picker-week",
                    Title = () => s["DatePicker.SelectAWholeWeek"],
                    Description = () => s["DatePicker.OpenTheWeekPickerAndChooseADay"],
                    ChildContent = new Slot(() => Html.Form(OnSubmit(_ => { }),
                        new DnetFormField
                        {
                            Label = new(() => s["DatePicker.CurrentWeek"]),
                            ChildContent = new Slot(() => new DnetDatePickerWeek
                            {
                                Field = weekDay,
                                OnWeekSelected = WeekSelected,
                                PlaceHolder = new(() => s["DatePicker.CurrentWeek"]),
                                Format = format.Peek(),
                                FirstDayToShow = DateTime.Today,
                                DatepickerFilter = day => day.DayIndex == 0,
                                ComponentTheme = ComponentTheme.Raw,
                            }.Render()),
                            ErrorContent = new Slot(() => SampleValidation.Message(s, weekDay)),
                        })),
                    Footer = new Slot(() => Span(Class("demo-value"), Attr("role", "status"),
                        Text(() => s.Display(weekDates.Value is { } w ? FormatWeek(w.Start, w.End) : s.Text("No week selected"))))),
                },
                new DemoCard
                {
                    Id = "date-picker-week-inline",
                    Title = () => s["DatePicker.WeekCalendarInThePage"],
                    Description = () => s["DatePicker.BrowseTheCalendarAndSelectAWeekWithout"],
                    ChildContent = new Slot(() => Div(Class("date-calendar-preview"),
                        new DnetDatePickerWeekRaw { OnWeekSelected = RawWeekSelected, Format = format.Peek() })),
                    Footer = new Slot(() => Span(Class("demo-value"), Attr("role", "status"),
                        Text(() => s.Display(inlineWeekDates.Value is { } w ? FormatWeek(w.Start, w.End) : string.Empty)))),
                })),
        }.Render();
    }
}
