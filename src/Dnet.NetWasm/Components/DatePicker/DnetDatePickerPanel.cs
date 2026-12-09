using System;
using Dnet.NetWasm.Components.DatePicker.Infrastructure.Enums;
using Dnet.NetWasm.Components.DatePicker.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.DatePicker.Infrastructure.Models;
using Dnet.NetWasm.Components.DatePicker.Infrastructure.Services;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.DatePicker;

/// <summary>
/// The calendar a date picker opens, with Cancel/Apply or Reset. It keeps the pending choice until it is applied.
/// Port of Dnet.Blazor's <c>DnetDatePickerPanel</c> (net10.0 build only, ADR-0011).
/// </summary>
public sealed partial class DnetDatePickerPanel
{
    // A theme can give the popup's buttons another size through these tokens; when unset each falls back to what
    // the button inherits, so the small size and any app-wide --dnet-btn-* values stay as they were.
    private const string ButtonSizeStyle =
        "--dnet-btn-height:var(--dnet-datepicker-button-height, inherit);" +
        "--dnet-btn-padding:var(--dnet-datepicker-button-padding, inherit);" +
        "--dnet-btn-icon-gap:var(--dnet-datepicker-button-icon-gap, inherit);";

    private readonly Signal<DateOnly?> localValue = new(null);
    private readonly Signal<DnetDateRange> localRange = new(new DnetDateRange());
    private readonly Signal<DnetDateRange> localPreview = new(new DnetDateRange());
    private DnetLocalizer localizer = null!;
    private DnetDatePickerLabels? labels;
    private Computed<DnetDatePickerLabels> resolvedLabels = null!;

    /// <summary>The pending day when the panel opens.</summary>
    public DateOnly? Value { get; set; }

    /// <summary>The pending range when the panel opens.</summary>
    public DnetDateRange? Range { get; set; }

    /// <summary>The previewed range when the panel opens.</summary>
    public DnetDateRange? PreviewRange { get; set; }

    /// <summary>A second range shown for comparison.</summary>
    public Prop<DnetDateRange?> ComparisonRange { get; set; } = (DnetDateRange?)null;

    /// <summary>Selects a range instead of one day.</summary>
    public bool RangeSelection { get; set; }

    /// <summary>The first day that can be chosen.</summary>
    public DateOnly? Min { get; set; }

    /// <summary>The last day that can be chosen.</summary>
    public DateOnly? Max { get; set; }

    /// <summary>The month shown first.</summary>
    public DateOnly? StartAt { get; set; }

    /// <summary>The view shown first.</summary>
    public DnetCalendarView StartView { get; set; }

    /// <summary>The first day of the week; defaults to the culture's.</summary>
    public Prop<DayOfWeek?> FirstDayOfWeek { get; set; } = (DayOfWeek?)null;

    /// <summary>Names and patterns; defaults to the library's language.</summary>
    public Prop<DnetCulture?> Culture { get; set; } = (DnetCulture?)null;

    /// <summary>Whether a day can be chosen.</summary>
    public Func<DateOnly, bool>? IsDateEnabled { get; set; }

    /// <summary>An extra class for a day.</summary>
    public Func<DateOnly, string?>? DateClass { get; set; }

    /// <summary>How clicks and previews build a range.</summary>
    public IDnetDateRangeSelectionStrategy? RangeSelectionStrategy { get; set; }

    /// <summary>Label overrides; unset labels follow the library's language.</summary>
    public DnetDatePickerLabels Labels { get => labels ??= new DnetDatePickerLabels(); set => labels = value; }

    /// <summary>Disables the calendar.</summary>
    public Prop<bool> Disabled { get; set; } = false;

    /// <summary>Focuses the active day once shown.</summary>
    public bool AutoFocus { get; set; } = true;

    /// <summary>The touch (modal) layout.</summary>
    public bool TouchUi { get; set; }

    /// <summary>Shows Cancel and Apply; the choice is applied only with Apply.</summary>
    public bool ShowActions { get; set; }

    /// <summary>Shows Reset when there are no actions.</summary>
    public bool ShowReset { get; set; } = true;

    /// <summary>Replaces a day's number.</summary>
    public Slot<DnetCalendarCellContext>? DayContent { get; set; }

    /// <summary>Replaces the calendar's header.</summary>
    public Slot<DnetCalendarHeaderContext>? HeaderContent { get; set; }

    /// <summary>Content under the days.</summary>
    public Slot? FooterContent { get; set; }

    /// <summary>Raised with the chosen day when there are no actions.</summary>
    public Action<DateOnly>? DateSelected { get; set; }

    /// <summary>Raised with a completed range when there are no actions.</summary>
    public Action<DnetDateRange>? RangeChanged { get; set; }

    /// <summary>Kept for compatibility: the panel keeps the preview itself.</summary>
    public Action<DnetDateRange>? PreviewRangeChanged { get; set; }

    /// <summary>Raised with the year the user chose.</summary>
    public Action<int>? YearSelected { get; set; }

    /// <summary>Raised with the month the user chose.</summary>
    public Action<DateOnly>? MonthSelected { get; set; }

    /// <summary>Raised with the new view.</summary>
    public Action<DnetCalendarView>? ViewChanged { get; set; }

    /// <summary>Raised with the pending day when the user applies.</summary>
    public Action<DateOnly?>? DateApplied { get; set; }

    /// <summary>Raised with the pending range when the user applies.</summary>
    public Action<DnetDateRange>? RangeApplied { get; set; }

    /// <summary>Raised after <see cref="DateApplied"/> or <see cref="RangeApplied"/>.</summary>
    public Action? Apply { get; set; }

    /// <summary>Raised when the user cancels (Cancel or Escape).</summary>
    public Action? Cancel { get; set; }

    /// <summary>Raised when the user resets.</summary>
    public Action? Reset { get; set; }

    /// <summary>Legacy panel parameter retained for source compatibility.</summary>
    public DatePickerService? DatePickerService { get; set; }

    /// <summary>Legacy: the selected day, used when <see cref="Value"/> is unset.</summary>
    public CalendarDay? SelectedDay { get; set; }

    /// <summary>Legacy: the last day, used when <see cref="Max"/> is unset.</summary>
    public DateTime? MaxDayValue { get; set; }

    /// <summary>Legacy: the first day, used when <see cref="Min"/> is unset.</summary>
    public DateTime? MinDayValue { get; set; }

    /// <summary>Legacy: the month shown first, used when <see cref="StartAt"/> is unset.</summary>
    public DateTime? FirstDayToShow { get; set; }

    /// <summary>Legacy: days for which it returns true are disabled.</summary>
    public Func<CalendarDay, bool>? DatepickerFilter { get; set; }

    /// <summary>Kept for compatibility.</summary>
    public string? BorderRadius { get; set; }

    partial void OnInit()
    {
        localizer = DnetLocalization.Resolve();
        resolvedLabels = new Computed<DnetDatePickerLabels>(() => Labels.Resolve(localizer));
        var value = Value ?? (SelectedDay is { DayNumber: > 0 } day ? new DateOnly(day.Year, day.Month, day.DayNumber) : null);
        localValue.Value = value;
        localRange.Value = Range ?? new DnetDateRange();
        localPreview.Value = PreviewRange ?? new DnetDateRange();
    }

    private DnetDatePickerLabels Text() => resolvedLabels.Value;

    private DateOnly? EffectiveMin() => Min ?? (MinDayValue.HasValue ? DateOnly.FromDateTime(MinDayValue.Value) : null);

    private DateOnly? EffectiveMax() => Max ?? (MaxDayValue.HasValue ? DateOnly.FromDateTime(MaxDayValue.Value) : null);

    private DateOnly? EffectiveStartAt() => StartAt ?? (FirstDayToShow.HasValue ? DateOnly.FromDateTime(FirstDayToShow.Value) : null);

    private bool EffectiveDateFilter(DateOnly date)
    {
        if (IsDateEnabled is not null && !IsDateEnabled(date)) return false;
        return DatepickerFilter is null || !DatepickerFilter(ToCalendarDay(date));
    }

    // Dnet.Blazor always gives the calendar a footer (empty unless FooterContent is set), so its footer element exists.
    private Slot CalendarFooter() => new(() => FooterContent is null ? Spread() : FooterContent);

    private void HandleDateSelected(DateOnly date)
    {
        localValue.Value = date;
        DatePickerService?.UpdateSelectedDay(ToCalendarDay(date));
        if (!ShowActions) DateSelected?.Invoke(date);
    }

    private void HandleRangeChanged(DnetDateRange range)
    {
        Scheduler.Batch(() =>
        {
            localRange.Value = range;
            localPreview.Value = new DnetDateRange();
        });
        if (!ShowActions && range.IsComplete) RangeChanged?.Invoke(range);
    }

    private void HandlePreviewChanged(DnetDateRange range) => localPreview.Value = range;

    private void CancelPressed() => Cancel?.Invoke();

    private void ResetPressed()
    {
        DatePickerService?.UpdateSelectedDay(new CalendarDay());
        Reset?.Invoke();
    }

    private void ApplySelection()
    {
        if (RangeSelection) RangeApplied?.Invoke(localRange.Peek());
        else DateApplied?.Invoke(localValue.Peek());
        Apply?.Invoke();
    }

    internal static CalendarDay ToCalendarDay(DateOnly date, string? formatted = null) => new()
    {
        Date = date.ToDateTime(TimeOnly.MinValue),
        Year = date.Year,
        Month = date.Month,
        DayNumber = date.Day,
        DayName = DayName(date.DayOfWeek),
        DayIndex = (int)date.DayOfWeek,
        IsToday = date == DateOnly.FromDateTime(DateTime.Today),
        FormattedDate = formatted,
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
}
