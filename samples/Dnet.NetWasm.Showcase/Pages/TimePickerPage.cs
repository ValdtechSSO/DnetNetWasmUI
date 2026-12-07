using System;
using Dnet.NetWasm.Components.Form;
using Dnet.NetWasm.Components.TimePicker;
using Dnet.NetWasm.Showcase.Localization;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>
/// /TimePicker — port of samples/Dnet.Shared/Pages/TimePicker.razor: 24- and 12-hour dials, the default list, business
/// hours, curated departures, a 12-hour list, a disabled field and the keyboard notes.
/// </summary>
public sealed class TimePickerPage : Component
{
    private static readonly string[] TwelveHourFormats = ["h:mm tt", "hh:mm tt"];
    private static readonly TimeOnly[] DepartureOptions = [new(8, 10), new(10, 40), new(14, 20), new(18, 50)];

    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var meetingTime = new Signal<TimeOnly?>(new TimeOnly(10, 30));
        var businessTime = new Signal<TimeOnly?>(new TimeOnly(9, 15));
        var departureTime = new Signal<TimeOnly?>(new TimeOnly(14, 20));
        var lunchTime = new Signal<TimeOnly?>(new TimeOnly(13, 0));
        var unavailableTime = new Signal<TimeOnly?>(new TimeOnly(17, 30));
        var clockTime = new Signal<TimeOnly?>(new TimeOnly(7, 42));
        var clockTime12 = new Signal<TimeOnly?>(new TimeOnly(19, 0));

        string FormatTime(TimeOnly? value, string format = "HH:mm") =>
            value is { } time ? s.Culture.FormatDate(DateTime.MinValue.Add(time.ToTimeSpan()), format) : s.Text("No time selected");

        Node Trigger(bool disabled = false) => Html.Button(Class("dnet-timepicker-icon-wrapper"), Attr("aria-label", () => s["TimePicker.OpenTimePicker"]),
            Attr("type", "button"), disabled ? Attr("disabled", "") : Spread(), Span(Class("dnet-timepicker-icon"), Attr("aria-hidden", "true")));

        DnetFormField Field(string labelKey, DnetTimePicker picker, bool clear = true, bool disabledTrigger = false) => new()
        {
            Label = new(() => s[labelKey]), UseClearButton = clear,
            ChildContent = new Slot(() => picker.Render()),
            SufixContent = new Slot(() => Trigger(disabledTrigger)),
        };

        Slot Status(Func<string> text) => new(() => Span(Class("demo-value"), Attr("role", "status"), Text(text)));

        return new DemoPage
        {
            Id = "demo-time-picker",
            Title = () => s["TimePicker.TimePicker"],
            Category = () => s["DatePicker.DateAndTime"],
            Description = () => s["TimePicker.TypeATimeOrChooseFromAnAccessible"],
            Badge = () => s["TimePicker.TimeOnlyValues"],
            ChildContent = new Slot(() => Div(Class("demo-grid"),
                new DemoCard
                {
                    Id = "time-picker-dial", Title = () => s["TimePicker.PickOnAClock"], Description = () => s["TimePicker.ChooseTheHourThenTheMinutes"],
                    ChildContent = new Slot(() => Field("TimePicker.ClockTime", new DnetTimePicker
                    {
                        Value = clockTime, AriaLabel = new(() => s["TimePicker.ClockTime"]), Mode = DnetTimePickerMode.Dial,
                    }).Render()),
                    Footer = Status(() => s.Format("TimePicker.Chosen0", FormatTime(clockTime.Value))),
                },
                new DemoCard
                {
                    Id = "time-picker-dial-12", Title = () => s["TimePicker.AClockWithAmAndPm"], Description = () => s["TimePicker.WithA12HourFormatTheClock"],
                    ChildContent = new Slot(() => Field("TimePicker.ClockTime12Hour", new DnetTimePicker
                    {
                        Value = clockTime12, AriaLabel = new(() => s["TimePicker.ClockTime12Hour"]), Mode = DnetTimePickerMode.Dial,
                        Format = "hh:mm tt", Formats = TwelveHourFormats,
                    }).Render()),
                    Footer = Status(() => s.Format("TimePicker.Chosen0", FormatTime(clockTime12.Value, "hh:mm tt"))),
                },
                new DemoCard
                {
                    Id = "time-picker-basic", Title = () => s["TimePicker.ScheduleAMeeting"], Description = () => s["TimePicker.ChooseAnyTimeUsingTheDefault24Hour"],
                    ChildContent = new Slot(() => Field("TimePicker.MeetingTime", new DnetTimePicker
                    {
                        Value = meetingTime, AriaLabel = new(() => s["TimePicker.MeetingTime"]), Placeholder = new(() => s["TimePicker.HHMm"]),
                    }).Render()),
                    Footer = Status(() => s.Format("Common.MeetingTime0", FormatTime(meetingTime.Value))),
                },
                new DemoCard
                {
                    Title = () => s["TimePicker.StayWithinBusinessHours"], Description = () => s["TimePicker.AvailableTimesRunFrom0800To18"],
                    ChildContent = new Slot(() => Field("TimePicker.BusinessHours15MinuteSteps", new DnetTimePicker
                    {
                        Value = businessTime, AriaLabel = new(() => s["TimePicker.BusinessTime"]), Min = new TimeOnly(8, 0), Max = new TimeOnly(18, 0),
                        Interval = TimeSpan.FromMinutes(15),
                    }).Render()),
                    Footer = Status(() => s.Format("Common.Appointment0", FormatTime(businessTime.Value))),
                },
                new DemoCard
                {
                    Title = () => s["TimePicker.ChooseADeparture"], Description = () => s["TimePicker.OfferAShortCuratedListWhenOnlySpecific"],
                    ChildContent = new Slot(() => Field("TimePicker.SuggestedDepartures", new DnetTimePicker
                    {
                        Value = departureTime, AriaLabel = new(() => s["TimePicker.DepartureTime"]), TimeOptions = DepartureOptions,
                    }).Render()),
                    Footer = Status(() => s.Format("Common.Departure0", FormatTime(departureTime.Value))),
                },
                new DemoCard
                {
                    Title = () => s["TimePicker.UseA12HourClock"], Description = () => s["TimePicker.DisplayAMOrPMWhileKeepingTheSelected"],
                    ChildContent = new Slot(() => Field("TimePicker.12HourFormat", new DnetTimePicker
                    {
                        Value = lunchTime, AriaLabel = new(() => s["TimePicker.LunchTime"]), Format = "h:mm tt", Formats = TwelveHourFormats,
                        Interval = TimeSpan.FromMinutes(30),
                    }).Render()),
                    Footer = Status(() => s.Format("Common.Lunch0", FormatTime(lunchTime.Value, "h:mm tt"))),
                },
                new DemoCard
                {
                    Title = () => s["TimePicker.AFixedReservation"], Description = () => s["TimePicker.ADisabledFieldCanShowAnExistingTime"],
                    ChildContent = new Slot(() => Field("TimePicker.Unavailable", new DnetTimePicker
                    {
                        Value = unavailableTime, AriaLabel = new(() => s["TimePicker.UnavailableTime"]), Disabled = true,
                    }, clear: false, disabledTrigger: true).Render()),
                    Footer = new Slot(() => Span(Class("demo-value"), Text(() => s.Format("Common.ReservedFor0", FormatTime(unavailableTime.Value))))),
                },
                new DemoCard
                {
                    Title = () => s["TimePicker.TypingAndKeyboardSupport"], Description = () => s["TimePicker.TheSameControlSupportsDirectEntryAndChoosing"],
                    ChildContent = new Slot(() => Ul(Class("demo-bullets"),
                        Li(s.T("TimePicker.TypeATimeInTheFormatShownBy")),
                        Li(s.T("TimePicker.OpenTheClockPanelToBrowseTheAvailable")),
                        Li(s.T("TimePicker.UseTheArrowKeysToMoveEnterTo")),
                        Li(s.T("TimePicker.UseTheClearActionToRemoveAnOptional")))),
                })),
        }.Render();
    }
}
