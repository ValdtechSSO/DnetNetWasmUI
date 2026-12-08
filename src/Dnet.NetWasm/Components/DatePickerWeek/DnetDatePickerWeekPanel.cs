using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Dnet.NetWasm.Components.DatePickerWeek.Infrastructure.Enums;
using Dnet.NetWasm.Components.DatePickerWeek.Infrastructure.Models;
using Dnet.NetWasm.Components.DatePickerWeek.Infrastructure.Services;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.DatePickerWeek;

/// <summary>
/// The calendar a <see cref="DnetDatePickerWeek"/> opens: a Monday-first month that selects a whole week, with year and month
/// views and a Reset button. Port of Dnet.Blazor's <c>DnetDatePickerWeekPanel</c>.
/// </summary>
/// <remarks>
/// It reports the chosen week through <see cref="DatePickerService"/>. The parameters other than <see cref="Culture"/> are read
/// once, when the panel is built, as Dnet.Blazor reads them in <c>OnInitialized</c>. Names come from a <see cref="DnetCulture"/>
/// (NetWasm has no culture data, B-01); weeks of the year use the Gregorian calendar with weeks starting on Monday and the first
/// week containing January 1.
/// </remarks>
public sealed partial class DnetDatePickerWeekPanel
{
    // A theme can give the popup's buttons another size through these tokens; when unset each falls back to what
    // the button inherits.
    private const string ButtonSizeStyle =
        "--dnet-btn-height:var(--dnet-datepicker-button-height, inherit);" +
        "--dnet-btn-padding:var(--dnet-datepicker-button-padding, inherit);" +
        "--dnet-btn-icon-gap:var(--dnet-datepicker-button-icon-gap, inherit);";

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
    private CalendarDay? minCalendarDay;
    private CalendarDay? maxCalendarDay;
    private DnetLocalizer localizer = null!;
    private Computed<IReadOnlyList<string>> dayCaptions = null!;

    /// <summary>Names and patterns; defaults to the library's language.</summary>
    public Prop<DnetCulture?> Culture { get; set; } = (DnetCulture?)null;

    /// <summary>The channel the chosen week is reported through.</summary>
    public DatePickerWeekService? DatePickerService { get; set; }

    /// <summary>A day of the week shown selected first; with no day number the panel opens on today's week.</summary>
    public CalendarDay? SelectedDay { get; set; }

    /// <summary>The last day that can be chosen.</summary>
    public DateTime? MaxDayValue { get; set; }

    /// <summary>The first day that can be chosen.</summary>
    public DateTime? MinDayValue { get; set; }

    /// <summary>The month shown first when there is no <see cref="SelectedDay"/>.</summary>
    public DateTime? FirstDayToShow { get; set; }

    /// <summary>Days for which it returns true cannot be chosen.</summary>
    public Func<CalendarDay, bool>? DatepickerFilter { get; set; }

    /// <summary>The 42 days shown (Dnet.Blazor's <c>_days</c>). Tracked.</summary>
    public IReadOnlyList<CalendarDay> Days => days.Value;

    partial void OnInit()
    {
        localizer = DnetLocalization.Resolve();
        isHoveredWeek = new Selector<int>(new Computed<int>(() => hoveredWeek.Value ?? -1));
        isWorkingYear = new Selector<int>(workingYear);
        isTempWorkingYear = new Selector<int>(tempWorkingYear);
        dayCaptions = new Computed<IReadOnlyList<string>>(() =>
            Enumerable.Range(0, 7).Select(offset => EffectiveCulture().AbbreviatedDayNames[(offset + 1) % 7]).ToArray());
        var today = FirstDayToShow ?? DateTime.Now;
        if (MinDayValue is { } min) minCalendarDay = GetCalendarDay(min);
        if (MaxDayValue is { } max) maxCalendarDay = GetCalendarDay(max);
        var hasSelectedDay = SelectedDay is not null && SelectedDay.DayNumber > 0;
        workingYear.Value = hasSelectedDay ? SelectedDay!.Year : today.Year;
        workingMonth.Value = hasSelectedDay ? SelectedDay!.Month : today.Month;
        GetMonthDaysWithFullWeeks(workingYear.Peek(), workingMonth.Peek());
        var selected = hasSelectedDay
            ? SelectedDay
            : days.Peek().FirstOrDefault(p => p.IsToday) ?? days.Peek().FirstOrDefault(p => p.Month == workingMonth.Peek());
        if (selected is not null)
        {
            SelectWeekDays(selected);
            selectedDays = GetWeekDays(selected, days.Peek().ToList());
        }

        SetYears(workingYear.Peek());
        yearLabelInMonths.Value = workingYear.Peek();
    }

    /// <summary>Shows the 42 days from the Monday before the first of <paramref name="workingMonth"/> (Dnet.Blazor's algorithm).</summary>
    public void GetMonthDaysWithFullWeeks(int workingYear, int workingMonth)
    {
        var result = new List<CalendarDay>();
        var first = new DateTime(workingYear, workingMonth, 1);
        var index = 0;
        var previous = new List<CalendarDay>();
        while (first.DayOfWeek != DayOfWeek.Monday)
        {
            first = first.AddDays(-1);
            previous.Add(CreateCalendarDay(first, index++));
        }

        previous.Reverse();
        result.AddRange(previous);
        var day = new DateTime(workingYear, workingMonth, 1);
        while (day.Month == workingMonth)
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
            var day = allDays.Find(d => d.Date.Date == current.Date);
            if (day is not null) result.Add(day);
            date = date.AddDays(1);
        }

        var last = allDays.Find(d => d.Date.Date == date.Date);
        if (last is not null) result.Add(last);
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
        var start = allDays.Find(d => d.Date.Date == date.Date)!;
        while (date.DayOfWeek != DayOfWeek.Sunday) date = date.AddDays(1);
        var end = allDays.Find(d => d.Date.Date == date.Date)!;
        var culture = EffectiveCulture();
        return Number(start.Date.Year) + " " + culture.FormatDate(start.Date, "MMMM dd") + " - " + culture.FormatDate(end.Date, "MMMM dd");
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
            "dnet-datepickerweekca-day-content",
            global::Dnet.NetWasm.Infrastructure.DnetClasses.When(day.IsToday, "dnet-datepickerweekca-day-today"),
            global::Dnet.NetWasm.Infrastructure.DnetClasses.When(day.IsSelected, "dnet-datepickerweekca-day-selected"),
            global::Dnet.NetWasm.Infrastructure.DnetClasses.When(isHoveredWeek.Is(day.WeekOfYear), "hovered"));
    }

    private string YearClass(int year) =>
        global::Dnet.NetWasm.Infrastructure.DnetClasses.Join(
            "dnet-datepickerweekca-year-content",
            global::Dnet.NetWasm.Infrastructure.DnetClasses.When(isWorkingYear.Is(year), "dnet-datepickerweekca-year-today"),
            global::Dnet.NetWasm.Infrastructure.DnetClasses.When(isTempWorkingYear.Is(year), "dnet-datepickerweekca-year-selected"),
            global::Dnet.NetWasm.Infrastructure.DnetClasses.When((minCalendarDay is not null && year < minCalendarDay.Year) || (maxCalendarDay is not null && year > maxCalendarDay.Year), "disabled"));

    private string MonthClass(int month) =>
        EvaluateMinMaxMonths(month, tempWorkingYear.Value) ? "dnet-datepickerweekca-month-content disabled" : "dnet-datepickerweekca-month-content";

    private void SelectDay(CalendarDay selected)
    {
        if (EvaluateMinMaxDates(selected)) return;
        Scheduler.Batch(() =>
        {
            foreach (var item in days.Peek()) item.IsSelected = false;
            SelectWeekDays(selected);
            selectedDays = GetWeekDays(selected, days.Peek().ToList());
        });
        DatePickerService?.UpdateSelectedDay(selectedDays);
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
    internal static string DayName(DayOfWeek day) => day switch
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

    private static CalendarDay GetCalendarDay(DateTime date) => new()
    {
        DayNumber = date.Day,
        DayName = DayName(date.DayOfWeek),
        Year = date.Year,
        Month = date.Month,
    };

    private void ReselectVisibleDays()
    {
        foreach (var item in selectedDays)
        {
            var visible = days.Peek().FirstOrDefault(p => p.Year == item.Year && p.Month == item.Month && p.DayNumber == item.DayNumber);
            if (visible is not null) visible.IsSelected = true;
        }

        selectionVersion.Value++;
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

    private void SelectYear(int year)
    {
        if ((minCalendarDay is not null && year < minCalendarDay.Year) || (maxCalendarDay is not null && year > maxCalendarDay.Year)) return;
        Scheduler.Batch(() =>
        {
            tempWorkingYear.Value = year;
            activeView.Value = (int)ActiveViewType.Month;
            SetActiveView();
        });
    }

    private void SelectMonth(int month)
    {
        if (EvaluateMinMaxMonths(month, tempWorkingYear.Peek())) return;
        Scheduler.Batch(() =>
        {
            activeView.Value = (int)ActiveViewType.Day;
            if (tempWorkingYear.Peek() > 0) workingYear.Value = tempWorkingYear.Peek();
            workingMonth.Value = month;
            SetActiveView();
        });
    }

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

    // Dnet.Blazor's ResetCalendar: shows the working month again and reports today's week when it is in view.
    private void ResetCalendar()
    {
        List<CalendarDay>? week = null;
        Scheduler.Batch(() =>
        {
            GetMonthDaysWithFullWeeks(workingYear.Peek(), workingMonth.Peek());
            var today = days.Peek().FirstOrDefault(p => p.IsToday);
            if (today is null) return;
            SelectWeekDays(today);
            week = GetWeekDays(today, days.Peek().ToList());
        });
        if (week is not null) DatePickerService?.UpdateSelectedDay(week);
    }

    private bool EvaluateMinMaxDates(CalendarDay day)
    {
        var min = minCalendarDay is { } lower &&
            ((day.DayNumber < lower.DayNumber && day.Year == lower.Year && day.Month == lower.Month) || day.Year < lower.Year ||
             (day.Month < lower.Month && day.Year == lower.Year));
        var max = maxCalendarDay is { } upper &&
            ((day.DayNumber > upper.DayNumber && day.Year == upper.Year && day.Month == upper.Month) || day.Year > upper.Year ||
             (day.Month > upper.Month && day.Year == upper.Year));
        var filtered = DatepickerFilter is not null && DatepickerFilter(day);
        return min || max || filtered;
    }

    private bool EvaluateMinMaxMonths(int month, int year)
    {
        var min = minCalendarDay is not null && month < minCalendarDay.Month && year == minCalendarDay.Year;
        var max = maxCalendarDay is not null && month > maxCalendarDay.Month && year == maxCalendarDay.Year;
        return min || max;
    }
}
