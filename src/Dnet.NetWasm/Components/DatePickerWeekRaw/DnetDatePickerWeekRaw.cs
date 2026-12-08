using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Dnet.NetWasm.Components.DatePickerWeekRaw.Infrastructure.Enums;
using Dnet.NetWasm.Components.DatePickerWeekRaw.Infrastructure.Models;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.DatePickerWeekRaw;

/// <summary>
/// An inline calendar that selects a whole week (Monday to Sunday). Port of Dnet.Blazor's <c>DnetDatePickerWeekRaw</c>.
/// </summary>
/// <remarks>
/// Names come from <see cref="Culture"/>, a <see cref="DnetCulture"/> (NetWasm has no culture data, B-01). Weeks of the year
/// use the Gregorian calendar with weeks starting on Monday and the first week containing January 1, as Dnet.Blazor computes
/// them with every supported culture.
/// </remarks>
public sealed partial class DnetDatePickerWeekRaw
{
    private static readonly int[] Months = Enumerable.Range(1, 12).ToArray();
    private readonly Signal<int> workingYear = new(0);
    private readonly Signal<int> workingMonth = new(0);
    private readonly Signal<int> tempWorkingYear = new(0);
    private readonly Signal<int> activeView = new((int)ActiveViewType.Day);
    private readonly Signal<int?> hoveredWeek = new(null);
    private readonly Signal<IReadOnlyList<CalendarDay>> days = new(Array.Empty<CalendarDay>());
    private readonly Signal<IReadOnlyList<int>> years = new(Array.Empty<int>());
    private readonly Signal<int> yearLabelInMonths = new(0);
    private readonly Signal<int> selectionVersion = new(0);
    private Selector<int> isHoveredWeek = null!;
    private Selector<int> isWorkingYear = null!;
    private Selector<int> isTempWorkingYear = null!;
    private List<CalendarDay> selectedDays = new();
    private DnetLocalizer localizer = null!;
    private Computed<IReadOnlyList<string>> dayCaptions = null!;

    /// <summary>Names and patterns; defaults to the library's language.</summary>
    public Prop<DnetCulture?> Culture { get; set; } = (DnetCulture?)null;

    /// <summary>Raised with the seven days of the week the user chose.</summary>
    public Action<List<CalendarDay>>? OnWeekSelected { get; set; }

    /// <summary>Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).</summary>
    public string Format { get; set; } = "yyyy/MM/dd";

    /// <summary>The 42 days shown (Dnet.Blazor's <c>_days</c>). Tracked.</summary>
    public IReadOnlyList<CalendarDay> Days => days.Value;

    /// <summary>Selects the week of <paramref name="dayValue"/> (a date the culture can read), as Dnet.Blazor's <c>UpdateValue</c>.</summary>
    public void UpdateValue(string dayValue)
    {
        if (string.IsNullOrEmpty(dayValue)) return;
        var day = DateTime.Parse(dayValue, CultureInfo.InvariantCulture);
        Scheduler.Batch(() =>
        {
            workingYear.Value = day.Year;
            workingMonth.Value = day.Month;
            GetMonthDaysWithFullWeeks(day.Year, day.Month);
            var selected = days.Peek().FirstOrDefault(p => p.Date == day.Date);
            if (selected is not null)
            {
                SelectWeekDays(selected);
                selectedDays = GetWeekDays(selected, days.Peek().ToList());
            }

            SetYears(day.Year);
            yearLabelInMonths.Value = day.Year;
        });
    }

    partial void OnInit()
    {
        localizer = DnetLocalization.Resolve();
        isHoveredWeek = new Selector<int>(new Computed<int>(() => hoveredWeek.Value ?? -1));
        isWorkingYear = new Selector<int>(workingYear);
        isTempWorkingYear = new Selector<int>(tempWorkingYear);
        dayCaptions = new Computed<IReadOnlyList<string>>(() =>
            Enumerable.Range(0, 7).Select(offset => EffectiveCulture().AbbreviatedDayNames[(offset + 1) % 7]).ToArray());
        var today = DateTime.Now;
        workingYear.Value = today.Year;
        workingMonth.Value = today.Month;
        GetMonthDaysWithFullWeeks(today.Year, today.Month);
        var selected = days.Peek().FirstOrDefault(p => p.IsToday);
        if (selected is not null)
        {
            SelectWeekDays(selected);
            selectedDays = GetWeekDays(selected, days.Peek().ToList());
        }

        SetYears(today.Year);
        yearLabelInMonths.Value = today.Year;
    }

    private DnetCulture EffectiveCulture() => Culture.Value ?? localizer.Culture;

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private string MonthName(int year, int month) => month < 1 ? string.Empty : EffectiveCulture().AbbreviatedMonthNames[month - 1].ToUpperInvariant();

    private string PeriodText() => activeView.Value switch
    {
        2 => years.Value.Count == 0 ? string.Empty : Number(years.Value[0]) + " - " + Number(years.Value[years.Value.Count - 1]),
        3 => Number(yearLabelInMonths.Value),
        _ => string.Empty,
    };

    private string DayLabel(CalendarDay day) => EffectiveCulture().FormatDate(day.Date, "D");

    private string DayClass(CalendarDay day)
    {
        _ = selectionVersion.Value;
        return global::Dnet.NetWasm.Infrastructure.DnetClasses.Join(
            "dnet-datepickerweekca-raw-day-content",
            global::Dnet.NetWasm.Infrastructure.DnetClasses.When(day.IsToday, "dnet-datepickerweekca-raw-day-today"),
            global::Dnet.NetWasm.Infrastructure.DnetClasses.When(day.IsSelected, "dnet-datepickerweekca-raw-day-selected"),
            global::Dnet.NetWasm.Infrastructure.DnetClasses.When(isHoveredWeek.Is(day.WeekOfYear), "hovered"));
    }

    private string YearClass(int year) =>
        global::Dnet.NetWasm.Infrastructure.DnetClasses.Join(
            "dnet-datepickerweekca-raw-year-content",
            global::Dnet.NetWasm.Infrastructure.DnetClasses.When(isWorkingYear.Is(year), "dnet-datepickerweekca-raw-year-today"),
            global::Dnet.NetWasm.Infrastructure.DnetClasses.When(isTempWorkingYear.Is(year), "dnet-datepickerweekca-raw-year-selected"));

    private void SelectDay(CalendarDay selected)
    {
        Scheduler.Batch(() =>
        {
            foreach (var item in days.Peek()) item.IsSelected = false;
            SelectWeekDays(selected);
            selectedDays = GetWeekDays(selected, days.Peek().ToList());
        });
        OnWeekSelected?.Invoke(selectedDays);
    }

    /// <summary>Shows the 42 days from the Monday before the first of <paramref name="month"/> (Dnet.Blazor's algorithm).</summary>
    public void GetMonthDaysWithFullWeeks(int year, int month)
    {
        var result = new List<CalendarDay>();
        var first = new DateTime(year, month, 1);
        var index = 0;
        var previous = new List<CalendarDay>();
        while (first.DayOfWeek != DayOfWeek.Monday)
        {
            first = first.AddDays(-1);
            previous.Add(CreateCalendarDay(first, index++));
        }

        previous.Reverse();
        result.AddRange(previous);
        var day = new DateTime(year, month, 1);
        while (day.Month == month)
        {
            result.Add(CreateCalendarDay(day, index++));
            day = day.AddDays(1);
        }

        while (day.DayOfWeek != DayOfWeek.Sunday)
        {
            result.Add(CreateCalendarDay(day, index++));
            day = day.AddDays(1);
        }

        result.Add(CreateCalendarDay(day, index));
        while (result.Count < 42)
        {
            day = day.AddDays(1);
            result.Add(CreateCalendarDay(day, index++));
        }

        days.Value = result;
    }

    /// <summary>The days of <paramref name="allDays"/> in the Monday-to-Sunday week of <paramref name="selectedDay"/>.</summary>
    public List<CalendarDay> GetWeekDays(CalendarDay selectedDay, List<CalendarDay> allDays)
    {
        var result = new List<CalendarDay>();
        var date = selectedDay.Date;
        while (date.DayOfWeek != DayOfWeek.Monday) date = date.AddDays(-1);
        while (date.DayOfWeek != DayOfWeek.Sunday)
        {
            var current = date;
            result.Add(allDays.First(d => d.Date.Date == current.Date));
            date = date.AddDays(1);
        }

        result.Add(allDays.First(d => d.Date.Date == date.Date));
        return result;
    }

    /// <summary>Marks the shown days of the week of <paramref name="selectedDay"/> as selected.</summary>
    public void SelectWeekDays(CalendarDay selectedDay)
    {
        if (selectedDay is null) return;
        foreach (var day in GetWeekDays(selectedDay, days.Peek().ToList())) day.IsSelected = true;
        selectionVersion.Value++;
    }

    /// <summary>The week of <paramref name="selectedDay"/> written as <c>year MMMM dd - MMMM dd</c> with <see cref="Culture"/>.</summary>
    public string GetWeekInterval(CalendarDay selectedDay, List<CalendarDay> allDays)
    {
        var date = selectedDay.Date;
        while (date.DayOfWeek != DayOfWeek.Monday) date = date.AddDays(-1);
        var start = allDays.First(d => d.Date.Date == date.Date);
        while (date.DayOfWeek != DayOfWeek.Sunday) date = date.AddDays(1);
        var end = allDays.First(d => d.Date.Date == date.Date);
        var culture = EffectiveCulture();
        return Number(start.Date.Year) + " " + culture.FormatDate(start.Date, "MMMM dd") + " - " + culture.FormatDate(end.Date, "MMMM dd");
    }

    private static CalendarDay CreateCalendarDay(DateTime date, int index) => new()
    {
        DayNumber = date.Day,
        DayName = DayName(date.DayOfWeek),
        DayWeek = (int)date.DayOfWeek,
        DayIndex = index,
        IsToday = date.Date == DateTime.Today,
        Year = date.Year,
        Month = date.Month,
        Date = date,
        FormattedDate = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        WeekOfYear = CultureInfo.InvariantCulture.Calendar.GetWeekOfYear(date, CalendarWeekRule.FirstDay, DayOfWeek.Monday),
    };

    // DayOfWeek.ToString() needs enum names (no reflection metadata in NetWasm apps).
    private static string DayName(DayOfWeek day) => day switch
    {
        DayOfWeek.Sunday => "Sunday",
        DayOfWeek.Monday => "Monday",
        DayOfWeek.Tuesday => "Tuesday",
        DayOfWeek.Wednesday => "Wednesday",
        DayOfWeek.Thursday => "Thursday",
        DayOfWeek.Friday => "Friday",
        DayOfWeek.Saturday => "Saturday",
        _ => throw new ArgumentOutOfRangeException(nameof(day), day, "Unknown day of the week."),
    };

    private void ReselectVisibleDays()
    {
        foreach (var item in selectedDays)
        {
            var visible = days.Peek().FirstOrDefault(p => p.Year == item.Year && p.Month == item.Month && p.DayNumber == item.DayNumber);
            if (visible is not null) visible.IsSelected = true;
        }
    }

    private void CalendarPrevious() => Scheduler.Batch(() =>
    {
        switch (activeView.Peek())
        {
            case (int)ActiveViewType.Day:
                var previous = new DateTime(workingYear.Peek(), workingMonth.Peek(), 1).AddMonths(-1);
                workingYear.Value = previous.Year;
                workingMonth.Value = previous.Month;
                break;
            case (int)ActiveViewType.Year:
                SetYears(years.Peek()[0] - 24);
                break;
            case (int)ActiveViewType.Month:
                yearLabelInMonths.Value = workingYear.Peek();
                break;
        }

        GetMonthDaysWithFullWeeks(workingYear.Peek(), workingMonth.Peek());
        ReselectVisibleDays();
    });

    private void CalendarNext() => Scheduler.Batch(() =>
    {
        switch (activeView.Peek())
        {
            case (int)ActiveViewType.Day:
                var next = new DateTime(workingYear.Peek(), workingMonth.Peek(), 1).AddMonths(1);
                workingYear.Value = next.Year;
                workingMonth.Value = next.Month;
                break;
            case (int)ActiveViewType.Year:
                SetYears(years.Peek()[years.Peek().Count - 1] + 1);
                break;
            case (int)ActiveViewType.Month:
                yearLabelInMonths.Value = workingYear.Peek();
                break;
        }

        GetMonthDaysWithFullWeeks(workingYear.Peek(), workingMonth.Peek());
        ReselectVisibleDays();
    });

    private void SetYears(int first) => years.Value = Enumerable.Range(first, 21).ToArray();

    private void SelectYear(int year) => Scheduler.Batch(() =>
    {
        tempWorkingYear.Value = year;
        activeView.Value = (int)ActiveViewType.Month;
        SetActiveView();
    });

    private void SelectMonth(int month) => Scheduler.Batch(() =>
    {
        activeView.Value = (int)ActiveViewType.Day;
        if (tempWorkingYear.Peek() > 0) workingYear.Value = tempWorkingYear.Peek();
        workingMonth.Value = month;
        SetActiveView();
    });

    private void ChangeView() => Scheduler.Batch(() =>
    {
        if (activeView.Peek() == (int)ActiveViewType.Day)
        {
            activeView.Value = (int)ActiveViewType.Year;
            SetActiveView();
            return;
        }

        activeView.Value = activeView.Peek() - 1;
        if (activeView.Peek() == (int)ActiveViewType.Day) tempWorkingYear.Value = 0;
        SetActiveView();
    });

    private void SetActiveView()
    {
        switch (activeView.Peek())
        {
            case (int)ActiveViewType.Day:
                GetMonthDaysWithFullWeeks(workingYear.Peek(), workingMonth.Peek());
                ReselectVisibleDays();
                break;
            case (int)ActiveViewType.Year:
                SetYears(workingYear.Peek());
                break;
            case (int)ActiveViewType.Month:
                yearLabelInMonths.Value = tempWorkingYear.Peek();
                break;
        }
    }
}
