using System;
using System.Threading.Tasks;
using Dnet.NetWasm.Components.DatePicker.Infrastructure.Enums;
using Dnet.NetWasm.Localization;

namespace Dnet.NetWasm.Components.DatePicker.Infrastructure.Models;

/// <summary>A day of Dnet.Blazor's earlier picker API (the legacy panel parameters and <c>OnDaySelected</c>).</summary>
public class CalendarDay
{
    /// <summary>The day of the month.</summary>
    public int DayNumber { get; set; }

    /// <summary>The day's name.</summary>
    public string? DayName { get; set; }

    /// <summary>The week.</summary>
    public int DayWeek { get; set; }

    /// <summary>The day of the week (0 = Sunday).</summary>
    public int DayIndex { get; set; }

    /// <summary>Whether it is today.</summary>
    public bool IsToday { get; set; }

    /// <summary>Whether it is selected.</summary>
    public bool IsSelected { get; set; }

    /// <summary>The year.</summary>
    public int Year { get; set; }

    /// <summary>The month.</summary>
    public int Month { get; set; }

    /// <summary>The date.</summary>
    public DateTime Date { get; set; }

    /// <summary>The date as the picker's format writes it.</summary>
    public string? FormattedDate { get; set; }
}

/// <summary>Kept for compatibility with Dnet.Blazor's earlier picker.</summary>
public class DatePickerConfig
{
    /// <summary>The title.</summary>
    public string? Title { get; set; }

    /// <summary>The dialog class.</summary>
    public string? DialogClass { get; set; }

    /// <summary>The overlay reference id.</summary>
    public int OverlayReferenceId { get; set; }

    /// <summary>The panel class.</summary>
    public string? PanelClass { get; set; }

    /// <summary>Whether the overlay has a backdrop.</summary>
    public bool HasBackdrop { get; set; } = true;

    /// <summary>Whether the backdrop is transparent.</summary>
    public bool HasTransparentBackdrop { get; set; }

    /// <summary>The backdrop class.</summary>
    public string? BackdropClass { get; set; }

    /// <summary>The width.</summary>
    public string Width { get; set; } = "100%";

    /// <summary>The height.</summary>
    public string Height { get; set; } = "100%";

    /// <summary>The minimum width.</summary>
    public string? MinWidth { get; set; }

    /// <summary>The minimum height.</summary>
    public string? MinHeight { get; set; }

    /// <summary>The maximum width.</summary>
    public string? MaxWidth { get; set; }

    /// <summary>The maximum height.</summary>
    public string? MaxHeight { get; set; }
}

/// <summary>Describes a day cell rendered by <see cref="DnetCalendar"/>.</summary>
/// <param name="Date">The day.</param>
/// <param name="IsDisabled">Whether it cannot be chosen.</param>
/// <param name="IsToday">Whether it is today.</param>
/// <param name="IsSelected">Whether it is the selected value.</param>
/// <param name="IsRangeStart">Whether it starts the range.</param>
/// <param name="IsRangeEnd">Whether it ends the range.</param>
/// <param name="IsInRange">Whether it is inside the completed range.</param>
/// <param name="IsInPreview">Whether it is inside the previewed range.</param>
/// <param name="IsInComparisonRange">Whether it is inside the comparison range.</param>
public sealed record DnetCalendarCellContext(
    DateOnly Date,
    bool IsDisabled,
    bool IsToday,
    bool IsSelected,
    bool IsRangeStart,
    bool IsRangeEnd,
    bool IsInRange,
    bool IsInPreview,
    bool IsInComparisonRange);

/// <summary>Provides state and commands to a custom calendar header.</summary>
/// <param name="PeriodLabel">The displayed period.</param>
/// <param name="View">The current view.</param>
/// <param name="PreviousDisabled">Whether the previous period is unavailable.</param>
/// <param name="NextDisabled">Whether the next period is unavailable.</param>
/// <param name="Previous">Moves to the previous period.</param>
/// <param name="Next">Moves to the next period.</param>
/// <param name="ChangeView">Switches between days and years.</param>
public sealed record DnetCalendarHeaderContext(
    string PeriodLabel,
    DnetCalendarView View,
    bool PreviousDisabled,
    bool NextDisabled,
    Func<Task> Previous,
    Func<Task> Next,
    Func<Task> ChangeView);

/// <summary>Contains optional localizable label overrides used by date pickers and calendars.</summary>
public sealed class DnetDatePickerLabels
{
    // Unset properties remain distinct from explicit overrides, including an explicit English label.
    private string? openCalendar;
    private string? calendar;
    private string? previousPeriod;
    private string? nextPeriod;
    private string? chooseMonthAndYear;
    private string? chooseDate;
    private string? startDate;
    private string? endDate;
    private string? apply;
    private string? cancel;
    private string? reset;

    /// <summary>The open-calendar button's label.</summary>
    public string OpenCalendar { get => openCalendar ?? "Open calendar"; set => openCalendar = value; }

    /// <summary>The calendar's label.</summary>
    public string Calendar { get => calendar ?? "Calendar"; set => calendar = value; }

    /// <summary>The previous-period button's label.</summary>
    public string PreviousPeriod { get => previousPeriod ?? "Previous period"; set => previousPeriod = value; }

    /// <summary>The next-period button's label.</summary>
    public string NextPeriod { get => nextPeriod ?? "Next period"; set => nextPeriod = value; }

    /// <summary>The period button's label.</summary>
    public string ChooseMonthAndYear { get => chooseMonthAndYear ?? "Choose month and year"; set => chooseMonthAndYear = value; }

    /// <summary>The date input's label.</summary>
    public string ChooseDate { get => chooseDate ?? "Choose date"; set => chooseDate = value; }

    /// <summary>The range start input's label.</summary>
    public string StartDate { get => startDate ?? "Start date"; set => startDate = value; }

    /// <summary>The range end input's label.</summary>
    public string EndDate { get => endDate ?? "End date"; set => endDate = value; }

    /// <summary>The apply action.</summary>
    public string Apply { get => apply ?? "Apply"; set => apply = value; }

    /// <summary>The cancel action.</summary>
    public string Cancel { get => cancel ?? "Cancel"; set => cancel = value; }

    /// <summary>The reset action.</summary>
    public string Reset { get => reset ?? "Reset"; set => reset = value; }

    internal DnetDatePickerLabels Resolve(DnetLocalizer localizer) => new()
    {
        OpenCalendar = openCalendar ?? localizer["DatePicker.OpenCalendar"],
        Calendar = calendar ?? localizer["DatePicker.Calendar"],
        PreviousPeriod = previousPeriod ?? localizer["DatePicker.PreviousPeriod"],
        NextPeriod = nextPeriod ?? localizer["DatePicker.NextPeriod"],
        ChooseMonthAndYear = chooseMonthAndYear ?? localizer["DatePicker.ChooseMonthAndYear"],
        ChooseDate = chooseDate ?? localizer["DatePicker.ChooseDate"],
        StartDate = startDate ?? localizer["DatePicker.StartDate"],
        EndDate = endDate ?? localizer["DatePicker.EndDate"],
        Apply = apply ?? localizer["Common.Apply"],
        Cancel = cancel ?? localizer["Common.Cancel"],
        Reset = reset ?? localizer["Common.Reset"],
    };
}

/// <summary>Represents a date range whose start and end may be selected independently.</summary>
/// <param name="Start">The first day.</param>
/// <param name="End">The last day.</param>
public sealed record DnetDateRange(DateOnly? Start = null, DateOnly? End = null)
{
    /// <summary>Gets whether both range boundaries have been selected.</summary>
    public bool IsComplete => Start.HasValue && End.HasValue;

    /// <summary>Gets whether neither boundary has been selected.</summary>
    public bool IsEmpty => !Start.HasValue && !End.HasValue;

    /// <summary>Returns the range with its boundaries in chronological order.</summary>
    public DnetDateRange Normalize() => Start.HasValue && End.HasValue && Start > End ? new DnetDateRange(End, Start) : this;

    /// <summary>Gets whether the supplied date is inside the completed range.</summary>
    public bool Contains(DateOnly date)
    {
        var range = Normalize();
        return range.Start.HasValue && range.End.HasValue && date >= range.Start && date <= range.End;
    }
}
