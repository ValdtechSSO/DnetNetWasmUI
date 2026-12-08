using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Dnet.NetWasm.Components.DatePicker.Infrastructure.Enums;
using Dnet.NetWasm.Components.DatePicker.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.DatePicker.Infrastructure.Models;
using Dnet.NetWasm.Components.DatePicker.Infrastructure.Services;
using Dnet.NetWasm.Infrastructure;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.DatePicker;

/// <summary>
/// A month, year or multi-year calendar with single or range selection, keyboard navigation and custom cells.
/// Port of Dnet.Blazor's <c>DnetCalendar</c> (net10.0 build only: it uses <see cref="DateOnly"/>, ADR-0011).
/// </summary>
/// <remarks>
/// <para>Like Dnet.Blazor's, the calendar shows what its parent gives it and reports choices: pass
/// <see cref="Value"/> or <see cref="Range"/> as a value, a signal or a function, and store what
/// <see cref="ValueChanged"/> or <see cref="RangeChanged"/> report (Dnet.Blazor's <c>@bind-Value</c>).</para>
/// <para><see cref="Culture"/> is a <see cref="DnetCulture"/>: NetWasm has no culture data, so month and day names come
/// from the library's generated tables (B-01). Right-to-left arrow keys are not reversed: no supported culture is
/// right-to-left.</para>
/// </remarks>
public sealed partial class DnetCalendar
{
    private static readonly int[] Months = Enumerable.Range(1, 12).ToArray();
    private readonly IDnetDateRangeSelectionStrategy defaultStrategy = new DefaultDateRangeSelectionStrategy();
    private readonly Signal<DateOnly> displayMonth = new(default);
    private readonly Signal<DateOnly> activeDate = new(default);
    private readonly Signal<DnetCalendarView> view = new(DnetCalendarView.Month);
    private readonly Dictionary<DateOnly, Element> dayElements = new();
    private readonly Dictionary<int, Element> yearElements = new();
    private readonly Dictionary<int, Element> monthElements = new();
    private DnetLocalizer localizer = null!;
    private string id = null!;
    private Computed<DnetCulture> culture = null!;
    private Computed<DnetDatePickerLabels> resolvedLabels = null!;
    private Computed<IReadOnlyList<(string Short, string Full)>> weekdayCaptions = null!;
    private Computed<IReadOnlyList<Week>> weeks = null!;
    private Computed<IReadOnlyList<int>> visibleYears = null!;
    private Computed<IReadOnlyList<DnetCalendarHeaderContext>> headerContexts = null!;
    private Computed<DnetDateRange> normalizedRange = null!;
    private Computed<DnetDateRange> normalizedPreview = null!;
    private Computed<DnetDateRange> normalizedComparison = null!;
    private Selector<DateOnly> isActiveDate = null!;
    private Selector<int> isSelectedDay = null!;
    private Selector<int> isCurrentYear = null!;
    private Selector<int> isCurrentMonth = null!;
    private DnetDatePickerLabels? labels;

    /// <summary>The selected day.</summary>
    public Prop<DateOnly?> Value { get; set; } = (DateOnly?)null;

    /// <summary>The selected range (range selection).</summary>
    public Prop<DnetDateRange?> Range { get; set; } = (DnetDateRange?)null;

    /// <summary>The previewed range while the pointer moves (range selection).</summary>
    public Prop<DnetDateRange?> PreviewRange { get; set; } = (DnetDateRange?)null;

    /// <summary>A second range shown for comparison.</summary>
    public Prop<DnetDateRange?> ComparisonRange { get; set; } = (DnetDateRange?)null;

    /// <summary>Selects a range instead of one day.</summary>
    public bool RangeSelection { get; set; }

    /// <summary>The first day that can be chosen.</summary>
    public Prop<DateOnly?> Min { get; set; } = (DateOnly?)null;

    /// <summary>The last day that can be chosen.</summary>
    public Prop<DateOnly?> Max { get; set; } = (DateOnly?)null;

    /// <summary>The month shown first. Read once.</summary>
    public DateOnly? StartAt { get; set; }

    /// <summary>The view shown first. Read once.</summary>
    public DnetCalendarView StartView { get; set; } = DnetCalendarView.Month;

    /// <summary>The first day of the week; defaults to the culture's.</summary>
    public Prop<DayOfWeek?> FirstDayOfWeek { get; set; } = (DayOfWeek?)null;

    /// <summary>Names and patterns; defaults to the library's language.</summary>
    public Prop<DnetCulture?> Culture { get; set; } = (DnetCulture?)null;

    /// <summary>Whether a day can be chosen.</summary>
    public Func<DateOnly, bool>? IsDateEnabled { get; set; }

    /// <summary>An extra class for a day.</summary>
    public Func<DateOnly, string?>? DateClass { get; set; }

    /// <summary>How clicks and previews build a range. Defaults to start-then-end.</summary>
    public IDnetDateRangeSelectionStrategy? RangeSelectionStrategy { get; set; }

    /// <summary>Label overrides; unset labels follow the library's language.</summary>
    public DnetDatePickerLabels Labels { get => labels ??= new DnetDatePickerLabels(); set => labels = value; }

    /// <summary>Disables every day and the period buttons.</summary>
    public Prop<bool> Disabled { get; set; } = false;

    /// <summary>Focuses the active day once shown.</summary>
    public bool AutoFocus { get; set; }

    /// <summary>Replaces a day's number.</summary>
    public Slot<DnetCalendarCellContext>? DayContent { get; set; }

    /// <summary>Replaces the header.</summary>
    public Slot<DnetCalendarHeaderContext>? HeaderContent { get; set; }

    /// <summary>Content under the days.</summary>
    public Slot? FooterContent { get; set; }

    /// <summary>Raised with the day the user chose (single selection).</summary>
    public Action<DateOnly?>? ValueChanged { get; set; }

    /// <summary>Raised with the day the user chose (single selection), after <see cref="ValueChanged"/>.</summary>
    public Action<DateOnly>? DateSelected { get; set; }

    /// <summary>Raised with the range after the user chose a day (range selection).</summary>
    public Action<DnetDateRange>? RangeChanged { get; set; }

    /// <summary>Raised with the previewed range (range selection).</summary>
    public Action<DnetDateRange>? PreviewRangeChanged { get; set; }

    /// <summary>Raised with the year the user chose.</summary>
    public Action<int>? YearSelected { get; set; }

    /// <summary>Raised with the month the user chose.</summary>
    public Action<DateOnly>? MonthSelected { get; set; }

    /// <summary>Raised with the new view.</summary>
    public Action<DnetCalendarView>? ViewChanged { get; set; }

    /// <summary>Raised when the user presses Escape.</summary>
    public Action? EscapePressed { get; set; }

    private sealed record Cell(DateOnly Date, object Key, DnetCalendarCellContext? Context, bool IsToday);

    private sealed record Week(DateOnly Key, IReadOnlyList<Cell> Cells);

    partial void OnInit()
    {
        localizer = DnetLocalization.Resolve();
        id = UseId("dnet-calendar-");
        culture = new Computed<DnetCulture>(() => Culture.Value ?? localizer.Culture);
        resolvedLabels = new Computed<DnetDatePickerLabels>(() => Labels.Resolve(localizer));
        new Effect(() =>
        {
            if (Min.Value is { } min && Max.Value is { } max && min > max) throw new ArgumentException("Calendar Min cannot be later than Max.");
        });

        var initial = StartAt ?? Value.Value ?? Range.Value?.Start ?? DateOnly.FromDateTime(DateTime.Today);
        displayMonth.Value = StartOfMonth(Clamp(initial));
        activeDate.Value = Clamp(Value.Value ?? Range.Value?.End ?? Range.Value?.Start ?? initial);
        view.Value = StartView;

        weekdayCaptions = new Computed<IReadOnlyList<(string Short, string Full)>>(() =>
        {
            var names = culture.Value;
            var first = EffectiveFirstDay();
            var result = new List<(string, string)>(7);
            for (var offset = 0; offset < 7; offset++)
            {
                var day = (int)(((int)first + offset) % 7);
                result.Add((names.ShortestDayNames[day], names.DayNames[day]));
            }

            return result;
        });

        weeks = new Computed<IReadOnlyList<Week>>(() =>
        {
            var first = StartOfMonth(displayMonth.Value);
            var leading = ((int)first.DayOfWeek - (int)EffectiveFirstDay() + 7) % 7;
            var start = first.AddDays(-leading);
            var today = DateOnly.FromDateTime(DateTime.Today);
            var result = new List<Week>(6);
            for (var w = 0; w < 6; w++)
            {
                var cells = new Cell[7];
                for (var d = 0; d < 7; d++)
                {
                    var date = start.AddDays(w * 7 + d);
                    var isToday = date == today;
                    // With custom day content a cell is rebuilt when its state changes, as Blazor re-renders it.
                    if (DayContent is null)
                    {
                        cells[d] = new Cell(date, date, null, isToday);
                    }
                    else
                    {
                        var ctx = CreateCellContext(date, isToday);
                        cells[d] = new Cell(date, ctx, ctx, isToday);
                    }
                }

                result.Add(new Week(start.AddDays(w * 7), cells));
            }

            return result;
        });

        visibleYears = new Computed<IReadOnlyList<int>>(() => Enumerable.Range(PageStartYear(), 24).ToArray());
        headerContexts = new Computed<IReadOnlyList<DnetCalendarHeaderContext>>(() => HeaderContent is null
            ? Array.Empty<DnetCalendarHeaderContext>()
            : new[] { new DnetCalendarHeaderContext(PeriodLabel(), view.Value, PreviousDisabled(), NextDisabled(), PreviousAsync, NextAsync, ChangeViewAsync) });
        normalizedRange = new Computed<DnetDateRange>(() => Range.Value?.Normalize() ?? new DnetDateRange());
        normalizedPreview = new Computed<DnetDateRange>(() => PreviewRange.Value?.Normalize() ?? new DnetDateRange());
        normalizedComparison = new Computed<DnetDateRange>(() => ComparisonRange.Value?.Normalize() ?? new DnetDateRange());
        isActiveDate = new Selector<DateOnly>(activeDate);
        isSelectedDay = new Selector<int>(new Computed<int>(() => Value.Value?.DayNumber ?? -1));
        isCurrentYear = new Selector<int>(new Computed<int>(() => displayMonth.Value.Year));
        isCurrentMonth = new Selector<int>(new Computed<int>(() => displayMonth.Value.Month));

        if (AutoFocus) OnMount(FocusActive);
    }

    private DnetDatePickerLabels Text() => resolvedLabels.Value;

    private DayOfWeek EffectiveFirstDay() => FirstDayOfWeek.Value ?? culture.Value.FirstDayOfWeek;

    private IDnetDateRangeSelectionStrategy EffectiveStrategy => RangeSelectionStrategy ?? defaultStrategy;

    private int PageStartYear() => displayMonth.Value.Year - ((displayMonth.Value.Year - 1) % 24);

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string DayNumber(DateOnly date) => Number(date.Day);

    private string DayLabel(DateOnly date) => culture.Value.FormatDate(date.ToDateTime(TimeOnly.MinValue), "D");

    private string PeriodLabel() => view.Value switch
    {
        DnetCalendarView.Month => culture.Value.FormatDate(displayMonth.Value.ToDateTime(TimeOnly.MinValue), "Y"),
        DnetCalendarView.Year => Number(displayMonth.Value.Year),
        _ => Number(PageStartYear()) + " – " + Number(PageStartYear() + 23),
    };

    private bool PreviousDisabled() => Disabled.Value || view.Value switch
    {
        DnetCalendarView.Month => Min.Value is { } min && EndOfMonth(displayMonth.Value.AddMonths(-1)) < min,
        DnetCalendarView.Year => Min.Value is { } min && displayMonth.Value.Year - 1 < min.Year,
        _ => Min.Value is { } min && PageStartYear() - 24 + 23 < min.Year,
    };

    private bool NextDisabled() => Disabled.Value || view.Value switch
    {
        DnetCalendarView.Month => Max.Value is { } max && StartOfMonth(displayMonth.Value.AddMonths(1)) > max,
        DnetCalendarView.Year => Max.Value is { } max && displayMonth.Value.Year + 1 > max.Year,
        _ => Max.Value is { } max && PageStartYear() + 24 > max.Year,
    };

    private DnetCalendarCellContext CreateCellContext(DateOnly date, bool isToday)
    {
        var range = normalizedRange.Value;
        var preview = normalizedPreview.Value;
        var comparison = normalizedComparison.Value;
        return new DnetCalendarCellContext(
            date, IsDisabled(date), isToday, isSelectedDay.Is(date.DayNumber),
            range.Start == date, range.End == date, range.Contains(date), preview.Contains(date), comparison.Contains(date));
    }

    private bool IsSelectedOrInRange(DateOnly date) => isSelectedDay.Is(date.DayNumber) || normalizedRange.Value.Contains(date);

    private string DayContainerClass(DateOnly date)
    {
        var range = normalizedRange.Value;
        var preview = normalizedPreview.Value;
        var comparison = normalizedComparison.Value;
        var inRange = range.Contains(date);
        var inComparison = comparison.Contains(date);
        var outside = date.Month != displayMonth.Value.Month;
        var inPreview = preview.Contains(date);
        var rangeStart = range.Start == date;
        var rangeEnd = range.End == date;
        if (!outside && !inRange && !inPreview && !inComparison && !rangeStart && !rangeEnd)
            return "dnet-calendar-day";
        var sb = new System.Text.StringBuilder("dnet-calendar-day", 96);
        if (outside) sb.Append(" dnet-calendar-day-outside");
        if (inRange) sb.Append(" dnet-calendar-day-in-range");
        if (inPreview) sb.Append(" dnet-calendar-day-in-preview");
        if (inComparison) sb.Append(" dnet-calendar-day-in-comparison");
        if (inRange && inComparison) sb.Append(" dnet-calendar-day-in-overlap");
        if (rangeStart) sb.Append(" dnet-calendar-day-range-start");
        if (rangeEnd) sb.Append(" dnet-calendar-day-range-end");
        return sb.ToString();
    }

    private string DayButtonClass(Cell cell)
    {
        var date = cell.Date;
        var range = normalizedRange.Value;
        var custom = DateClass?.Invoke(date);
        return DnetClasses.Join(
            "dnet-calendar-day-content",
            DnetClasses.When(cell.IsToday, "dnet-calendar-day-today"),
            DnetClasses.When(isSelectedDay.Is(date.DayNumber) || range.Start == date || range.End == date, "dnet-calendar-day-selected"),
            DnetClasses.When(IsDisabled(date), "disabled"),
            string.IsNullOrWhiteSpace(custom) ? null : custom);
    }

    private Content[] Register(DateOnly date) => [DnetAttributes.OnElement(element =>
    {
        dayElements[date] = element;
        OnCleanup(() =>
        {
            if (dayElements.TryGetValue(date, out var current) && ReferenceEquals(current, element)) dayElements.Remove(date);
        });
    })];

    private Content[] RegisterYear(int year) => [DnetAttributes.OnElement(element =>
    {
        yearElements[year] = element;
        OnCleanup(() =>
        {
            if (yearElements.TryGetValue(year, out var current) && ReferenceEquals(current, element)) yearElements.Remove(year);
        });
    })];

    private Content[] RegisterMonth(int month) => [DnetAttributes.OnElement(element =>
    {
        monthElements[month] = element;
        OnCleanup(() =>
        {
            if (monthElements.TryGetValue(month, out var current) && ReferenceEquals(current, element)) monthElements.Remove(month);
        });
    })];

    private void SelectDate(DateOnly date)
    {
        if (IsDisabled(date)) return;
        Scheduler.Batch(() =>
        {
            activeDate.Value = date;
            if (RangeSelection)
            {
                RangeChanged?.Invoke(EffectiveStrategy.SelectionFinished(date, Range.Value ?? new DnetDateRange()));
                PreviewRangeChanged?.Invoke(new DnetDateRange());
            }
            else
            {
                ValueChanged?.Invoke(date);
                DateSelected?.Invoke(date);
            }
        });
    }

    private void PreviewDate(DateOnly date)
    {
        if (!RangeSelection || IsDisabled(date)) return;
        PreviewRangeChanged?.Invoke(EffectiveStrategy.CreatePreview(date, Range.Value ?? new DnetDateRange()));
    }

    private void DateKeyDown(DomEvent e, DateOnly date)
    {
        var first = EffectiveFirstDay();
        var target = date;
        switch (e.Key)
        {
            case "ArrowLeft": target = date.AddDays(-1); break;
            case "ArrowRight": target = date.AddDays(1); break;
            case "ArrowUp": target = date.AddDays(-7); break;
            case "ArrowDown": target = date.AddDays(7); break;
            case "Home": target = date.AddDays(-(((int)date.DayOfWeek - (int)first + 7) % 7)); break;
            case "End": target = date.AddDays(6 - (((int)date.DayOfWeek - (int)first + 7) % 7)); break;
            case "PageUp": target = e.Alt ? date.AddYears(-1) : date.AddMonths(-1); break;
            case "PageDown": target = e.Alt ? date.AddYears(1) : date.AddMonths(1); break;
            case "Enter":
            case " ": SelectDate(date); return;
            case "Escape": EscapePressed?.Invoke(); return;
            default: return;
        }

        target = Clamp(target);
        Scheduler.Batch(() =>
        {
            activeDate.Value = target;
            displayMonth.Value = StartOfMonth(target);
        });
        FocusActive();
    }

    private Task PreviousAsync()
    {
        Previous();
        return Task.CompletedTask;
    }

    private Task NextAsync()
    {
        Next();
        return Task.CompletedTask;
    }

    private Task ChangeViewAsync()
    {
        ChangeView();
        return Task.CompletedTask;
    }

    private void Previous()
    {
        if (PreviousDisabled()) return;
        displayMonth.Value = view.Peek() switch
        {
            DnetCalendarView.Month => displayMonth.Peek().AddMonths(-1),
            DnetCalendarView.Year => displayMonth.Peek().AddYears(-1),
            _ => displayMonth.Peek().AddYears(-24),
        };
    }

    private void Next()
    {
        if (NextDisabled()) return;
        displayMonth.Value = view.Peek() switch
        {
            DnetCalendarView.Month => displayMonth.Peek().AddMonths(1),
            DnetCalendarView.Year => displayMonth.Peek().AddYears(1),
            _ => displayMonth.Peek().AddYears(24),
        };
    }

    private void ChangeView()
    {
        view.Value = view.Peek() == DnetCalendarView.MultiYear ? DnetCalendarView.Month : DnetCalendarView.MultiYear;
        ViewChanged?.Invoke(view.Peek());
    }

    private void SelectYear(int year)
    {
        Scheduler.Batch(() =>
        {
            displayMonth.Value = new DateOnly(year, Math.Min(displayMonth.Peek().Month, 12), 1);
            YearSelected?.Invoke(year);
            view.Value = DnetCalendarView.Year;
            ViewChanged?.Invoke(DnetCalendarView.Year);
        });
    }

    private void SelectMonth(int month)
    {
        Scheduler.Batch(() =>
        {
            displayMonth.Value = new DateOnly(displayMonth.Peek().Year, month, 1);
            MonthSelected?.Invoke(displayMonth.Peek());
            view.Value = DnetCalendarView.Month;
            ViewChanged?.Invoke(DnetCalendarView.Month);
        });
    }

    private void YearKeyDown(DomEvent e, int year)
    {
        if (e.Key == "Escape")
        {
            EscapePressed?.Invoke();
            return;
        }

        var pageStart = displayMonth.Peek().Year - ((displayMonth.Peek().Year - 1) % 24);
        int? target = e.Key switch
        {
            "ArrowLeft" => year - 1,
            "ArrowRight" => year + 1,
            "ArrowUp" => year - 4,
            "ArrowDown" => year + 4,
            "Home" => pageStart,
            "End" => pageStart + 23,
            "PageUp" => year - 24,
            "PageDown" => year + 24,
            _ => null,
        };
        if (target is not { } value) return;
        value = Math.Max(Min.Value?.Year ?? 1, Math.Min(value, Max.Value?.Year ?? 9999));
        displayMonth.Value = new DateOnly(value, displayMonth.Peek().Month, 1);
        Scheduler.Flush();
        if (yearElements.TryGetValue(value, out var element)) element.Focus();
    }

    private void MonthKeyDown(DomEvent e, int month)
    {
        if (e.Key == "Escape")
        {
            EscapePressed?.Invoke();
            return;
        }

        var delta = e.Key switch
        {
            "ArrowLeft" => -1,
            "ArrowRight" => 1,
            "ArrowUp" => -4,
            "ArrowDown" => 4,
            "Home" => 1 - month,
            "End" => 12 - month,
            _ => 0,
        };
        if (delta == 0) return;
        var targetMonth = Math.Max(1, Math.Min(month + delta, 12));
        var target = StartOfMonth(Clamp(new DateOnly(displayMonth.Peek().Year, targetMonth, 1)));
        displayMonth.Value = target;
        Scheduler.Flush();
        if (monthElements.TryGetValue(target.Month, out var element)) element.Focus();
    }

    private bool IsDisabled(DateOnly date) =>
        Disabled.Value
        || (Min.Value is { } min && date < min)
        || (Max.Value is { } max && date > max)
        || (IsDateEnabled is not null && !IsDateEnabled(date));

    private bool IsYearDisabled(int year) => (Min.Value is { } min && year < min.Year) || (Max.Value is { } max && year > max.Year);

    private bool IsMonthDisabled(int year, int month)
    {
        var first = new DateOnly(year, month, 1);
        return (Min.Value is { } min && EndOfMonth(first) < min) || (Max.Value is { } max && first > max);
    }

    private DateOnly Clamp(DateOnly date)
    {
        if (Min.Value is { } min && date < min) return min;
        if (Max.Value is { } max && date > max) return max;
        return date;
    }

    // The new active day may be in a month that is only now rendered: flush, then focus its button.
    private void FocusActive()
    {
        Scheduler.Flush();
        if (dayElements.TryGetValue(activeDate.Peek(), out var element)) element.Focus();
    }

    private string CellId(DateOnly date) => id + "-" + date.ToString("yyyyMMdd", CultureInfo.InvariantCulture);

    private string YearCellId(int year) => id + "-year-" + Number(year);

    private string MonthCellId(int month) => id + "-month-" + Number(month);

    private static DateOnly StartOfMonth(DateOnly date) => new(date.Year, date.Month, 1);

    private static DateOnly EndOfMonth(DateOnly date) => new(date.Year, date.Month, DateTime.DaysInMonth(date.Year, date.Month));
}
