using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Dnet.NetWasm.Components.DatePickerWeek.Infrastructure.Models;
using Dnet.NetWasm.Components.DatePickerWeek.Infrastructure.Services;
using Dnet.NetWasm.Components.Form;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Enums;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Services;
using Dnet.NetWasm.Infrastructure.Enums;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using NetWasm.UI.Dom;
using NetWasm.UI.Forms;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.DatePickerWeek;

/// <summary>
/// A select-like field that opens a <see cref="DnetDatePickerWeekPanel"/> and holds the chosen week as text
/// (<c>2026 / mayo 11 - mayo 17</c>). Port of Dnet.Blazor's <c>DnetDatePickerWeek</c> (a <c>DnetInputBase&lt;string&gt;</c>).
/// </summary>
/// <remarks>
/// <para>Bound like the other Dnet inputs (ADR-0009): a <see cref="Field{T}"/> or <see cref="Value"/>/<see cref="ValueChanged"/>.
/// When the value is empty while building, the picker writes the current week into it, as Dnet.Blazor does; that write and
/// <see cref="UpdateValue"/> come from code, so they do not raise <see cref="ValueChanged"/> nor mark the field touched.</para>
/// <para>A week the picker wrote is shown again with the current language when it changes, without changing the value.
/// Inside a <see cref="DnetFormField"/> the label follows the value and the field follows <see cref="Disabled"/>; like
/// Dnet.Blazor, the picker does not show validation errors, write validation classes or take caller attributes.</para>
/// </remarks>
public sealed partial class DnetDatePickerWeek
{
    private readonly DatePickerWeekService service = new();
    private readonly Signal<bool> isOpen = new(false);
    private readonly Signal<string?> generatedValue = new(null);
    private readonly Signal<List<CalendarDay>> selectedDays = new(new List<CalendarDay>());
    private Signal<string>? uncontrolled;
    private DnetLocalizer localizer = null!;
    private IOverlayService overlays = null!;
    private FormFieldContext? formField;
    private Func<string?>? themeScope;
    private OverlayReference? menu;

    /// <summary>The week text (controlled). Ignored when <see cref="Field"/> is set.</summary>
    public Signal<string>? Value { get; set; }

    /// <summary>The initial week text when neither <see cref="Value"/> nor <see cref="Field"/> is set.</summary>
    public string DefaultValue { get; set; } = string.Empty;

    /// <summary>Raised once each time the user chooses a week, never for values written from code.</summary>
    public Action<string>? ValueChanged { get; set; }

    /// <summary>The form field the picker edits.</summary>
    public Field<string>? Field { get; set; }

    /// <summary>Names and patterns; defaults to the library's language.</summary>
    public Prop<DnetCulture?> Culture { get; set; } = (DnetCulture?)null;

    /// <summary>Prevents opening the panel.</summary>
    public Prop<bool> Disabled { get; set; } = false;

    /// <summary>Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).</summary>
    public string Format { get; set; } = "yyyy/MM/dd";

    /// <summary>Placeholder text shown while the value is empty.</summary>
    public Prop<string?> PlaceHolder { get; set; } = (string?)null;

    /// <summary>The last day that can be chosen.</summary>
    public DateTime? MaxDayValue { get; set; }

    /// <summary>The first day that can be chosen.</summary>
    public DateTime? MinDayValue { get; set; }

    /// <summary>The month the panel shows when the value is empty.</summary>
    public DateTime? FirstDayToShow { get; set; }

    /// <summary>Days for which it returns true cannot be chosen.</summary>
    public Func<CalendarDay, bool>? DatepickerFilter { get; set; }

    /// <summary>Raised with the seven days of the week the user chose.</summary>
    public Action<List<CalendarDay>>? OnWeekSelected { get; set; }

    /// <summary>Kept for compatibility (Dnet.Blazor 6.2.1 does not render it).</summary>
    public Slot? PrefixContent { get; set; }

    /// <summary>Kept for compatibility (Dnet.Blazor 6.2.1 does not render it).</summary>
    public Slot? HintContent { get; set; }

    /// <summary>Kept for compatibility (Dnet.Blazor 6.2.1 does not render it).</summary>
    public Slot? ErrorContent { get; set; }

    /// <summary>Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).</summary>
    public ComponentTheme ComponentTheme { get; set; } = ComponentTheme.Material;

    /// <summary>Gets whether the panel is open.</summary>
    public bool IsOpen => isOpen.Peek();

    /// <summary>
    /// Selects the week of <paramref name="dayValue"/>, a date written with the invariant culture (<c>2026-05-13</c>), and writes
    /// it as the value, as Dnet.Blazor's <c>UpdateValue</c>. An empty text does nothing.
    /// </summary>
    public void UpdateValue(string dayValue)
    {
        if (string.IsNullOrEmpty(dayValue)) return;

        // NetWasm has no culture data (B-01): the date is read with the invariant culture.
        var day = DateTime.Parse(dayValue, CultureInfo.InvariantCulture);
        var monthDays = GetMonthDaysWithFullWeeks(day.Year, day.Month);
        var week = GetWeekDays(monthDays.First(p => p.Date == day.Date), monthDays);
        var value = GetWeekInterval(week);
        Scheduler.Batch(() =>
        {
            selectedDays.Value = week;
            generatedValue.Value = value;
            Write(value);
        });
    }

    /// <summary>The 42 days shown for a month, from the Monday before its first day (Dnet.Blazor's algorithm).</summary>
    public List<CalendarDay> GetMonthDaysWithFullWeeks(int workingYear, int workingMonth)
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

        return result;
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
            result.Add(allDays.Find(d => d.Date.Date == current.Date)!);
            date = date.AddDays(1);
        }

        result.Add(allDays.Find(d => d.Date.Date == date.Date)!);
        return result;
    }

    /// <summary>The week of <paramref name="selectedDays"/> written as <c>year / MMMM dd - MMMM dd</c> with <see cref="Culture"/>.</summary>
    public string GetWeekInterval(List<CalendarDay> selectedDays)
    {
        var date = selectedDays[0].Date;
        while (date.DayOfWeek != DayOfWeek.Monday) date = date.AddDays(-1);
        var start = selectedDays.Find(d => d.Date.Date == date.Date)!;
        while (date.DayOfWeek != DayOfWeek.Sunday) date = date.AddDays(1);
        var end = selectedDays.Find(d => d.Date.Date == date.Date)!;
        var culture = EffectiveCulture();
        return start.Date.Year.ToString(CultureInfo.InvariantCulture) + " / " + culture.FormatDate(start.Date, "MMMM dd") + " - " + culture.FormatDate(end.Date, "MMMM dd");
    }

    partial void OnInit()
    {
        localizer = DnetLocalization.Resolve();
        overlays = Inject<IOverlayService>();
        formField = Use(DnetFormField.Current);
        themeScope = Use(global::Dnet.NetWasm.Components.Theme.DnetThemeScope.Current);
        var events = formField?.Events;
        if (Field is null && Value is null) uncontrolled = new Signal<string>(DefaultValue);

        // Today's week is selected; an empty value receives it, as Dnet.Blazor's OnInitialized.
        var today = DateTime.Now;
        var monthDays = GetMonthDaysWithFullWeeks(today.Year, today.Month);
        var todayCell = monthDays.FirstOrDefault(p => p.IsToday);
        if (todayCell is not null)
        {
            selectedDays.Value = GetWeekDays(todayCell, monthDays);
            if (string.IsNullOrEmpty(Peek()))
            {
                var value = GetWeekInterval(selectedDays.Peek());
                Write(value);
                generatedValue.Value = value;
            }
        }

        service.OnDaySelected += DaySelected;

        if (events is not null)
        {
            // The field's label follows the value (Dnet.Blazor announces each actual change).
            var reported = false;
            string? reportedValue = null;
            new Effect(() =>
            {
                var current = Current();
                if (reported && string.Equals(current, reportedValue, StringComparison.Ordinal)) return;
                reported = true;
                reportedValue = current;
                events.RaiseCurrentValue(current);
            });
            events.RaiseDisabledEvent(Disabled.Value);
            var disabledSeen = Disabled.Value;
            new Effect(() =>
            {
                var disabled = Disabled.Value;
                if (disabled == disabledSeen) return;
                disabledSeen = disabled;
                events.RaiseDisabledEvent(disabled);
            });
        }

        // The open panel's accessible name follows the library's language.
        new Effect(() =>
        {
            var label = localizer["DatePicker.ChooseWeek"];
            if (menu?.Config is not { } config || config.AriaLabel == label) return;
            config.AriaLabel = label;
            overlays.RequestConfigurationUpdate(menu.GetOverlayReferenceId());
        });

        OnCleanup(() =>
        {
            service.OnDaySelected -= DaySelected;
            if (menu is not null)
            {
                menu.Close -= OverlayClosed;
                menu.Detach();
                menu = null;
            }
        });
    }

    private DnetCulture EffectiveCulture() => Culture.Value ?? localizer.Culture;

    private string Current() => (Field is { } f ? f.Value : (Value ?? uncontrolled!).Value) ?? string.Empty;

    private string Peek() => (Field is { } f ? f.Peek() : (Value ?? uncontrolled!).Peek()) ?? string.Empty;

    private void Write(string value)
    {
        if (Field is { } f) f.Value = value;
        else if (Value is not null) Value.Value = value;
        else uncontrolled!.Value = value;
    }

    // A week the picker wrote is written again with the current language; any other text is shown as it is.
    private string DisplayedValue()
    {
        var current = Current();
        var week = selectedDays.Value;
        return generatedValue.Value == current && week.Count > 0 ? GetWeekInterval(week) : current;
    }

    private void ToggleMenu()
    {
        if (Disabled.Value) return;
        if (!isOpen.Peek()) AttachMenu();
        else DetachMenu();
    }

    private void KeyDown(DomEvent e)
    {
        if (Disabled.Value) return;
        if (e.Key is "Enter" or " " or "ArrowDown")
        {
            if (!isOpen.Peek()) AttachMenu();
        }
        else if (e.Key == "Escape" && isOpen.Peek())
        {
            DetachMenu();
        }
    }

    private void AttachMenu()
    {
        var positions = new List<ConnectedPosition>
        {
            new() { OriginX = HorizontalConnectionPos.Start, OriginY = VerticalConnectionPos.Bottom, OverlayX = HorizontalConnectionPos.Start, OverlayY = VerticalConnectionPos.Top },
            new() { OriginX = HorizontalConnectionPos.Start, OriginY = VerticalConnectionPos.Top, OverlayX = HorizontalConnectionPos.Start, OverlayY = VerticalConnectionPos.Bottom },
            new() { OriginX = HorizontalConnectionPos.End, OriginY = VerticalConnectionPos.Bottom, OverlayX = HorizontalConnectionPos.End, OverlayY = VerticalConnectionPos.Top },
            new() { OriginX = HorizontalConnectionPos.End, OriginY = VerticalConnectionPos.Top, OverlayX = HorizontalConnectionPos.End, OverlayY = VerticalConnectionPos.Bottom },
        };
        var config = new OverlayConfig
        {
            HasBackdrop = true,
            HasTransparentBackdrop = true,
            PositionStrategy = PositionStrategy.FlexibleConnectedTo,
            FlexibleConnectedPositionStrategyBuilder = new FlexibleConnectedPositionStrategyBuilder()
                .WithLockedPosition().WithViewportMargin(8).SetOrigin(formField?.ControlContainer ?? trigger)
                .WithFlexibleDimensions(false).WithPositions(positions),
            ComponentType = global::Dnet.NetWasm.ComponentType.DatePickerWeek, ThemeScope = themeScope?.Invoke(),
            AriaLabel = localizer["DatePicker.ChooseWeek"],
        };

        // The panel opens on the selected week, or on today's month (FirstDayToShow's) when the value is empty.
        var week = selectedDays.Peek();
        var now = DateTime.Now;
        var selectedDay = !string.IsNullOrEmpty(Peek()) && week.Count > 0
            ? week[0]
            : new CalendarDay { Year = now.Year, Month = now.Month, DayNumber = !string.IsNullOrEmpty(Peek()) ? now.Day : -1 };

        menu = overlays.Attach(_ => new DnetDatePickerWeekPanel
        {
            DatePickerService = service,
            SelectedDay = selectedDay,
            MaxDayValue = MaxDayValue,
            MinDayValue = MinDayValue,
            DatepickerFilter = DatepickerFilter,
            FirstDayToShow = FirstDayToShow,
            Culture = new(() => Culture.Value),
        }.Render(), config);
        menu.Close += OverlayClosed;
        Scheduler.Batch(() => isOpen.Value = true);
    }

    private void DetachMenu()
    {
        Scheduler.Batch(() => isOpen.Value = false);
        if (menu is null) return;
        var reference = menu;
        reference.Close -= OverlayClosed;
        menu = null;
        reference.Detach(CloseReason.Cancel);
    }

    private void OverlayClosed(OverlayResult result)
    {
        if (menu is not null)
        {
            menu.Close -= OverlayClosed;
            menu = null;
        }

        Scheduler.Batch(() => isOpen.Value = false);
    }

    private void DaySelected(List<CalendarDay> days)
    {
        var value = GetWeekInterval(days);
        Scheduler.Batch(() =>
        {
            selectedDays.Value = days;
            generatedValue.Value = value;
            Write(value);
            if (Field is { } field)
            {
                field.MarkTouched();
                DnetFieldValidation.NotifyFieldChanged(field);
            }
        });
        ValueChanged?.Invoke(value);
        OnWeekSelected?.Invoke(days);
        DetachMenu();
    }

    private static CalendarDay CreateCalendarDay(DateTime date, int index) => new()
    {
        DayNumber = date.Day,
        DayName = DnetDatePickerWeekPanel.DayName(date.DayOfWeek),
        DayWeek = (int)date.DayOfWeek,
        DayIndex = index,
        IsToday = date.Date == DateTime.Today,
        Year = date.Year,
        Month = date.Month,
        Date = date,
        FormattedDate = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        WeekOfYear = CultureInfo.InvariantCulture.Calendar.GetWeekOfYear(date, CalendarWeekRule.FirstDay, DayOfWeek.Monday),
    };
}
