using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Dnet.NetWasm.Components.DatePicker.Infrastructure.Enums;
using Dnet.NetWasm.Components.DatePicker.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.DatePicker.Infrastructure.Models;
using Dnet.NetWasm.Components.DatePicker.Infrastructure.Services;
using Dnet.NetWasm.Components.Form;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Enums;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Services;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using NetWasm.UI.Forms;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.DatePicker;

/// <summary>
/// Start and end date inputs that open a range calendar. Port of Dnet.Blazor's <c>DnetDateRangePicker</c>
/// (a <c>DnetInputBase&lt;DnetDateRange?&gt;</c>). net10.0 build only (ADR-0011).
/// </summary>
/// <remarks>
/// Bound like the other Dnet inputs (ADR-0009): a <see cref="Field{T}"/> or <see cref="Value"/>/<see cref="ValueChanged"/>.
/// Typed dates are read with the invariant culture (B-01), so <see cref="Format"/> and <see cref="Formats"/> must be numeric.
/// </remarks>
public sealed partial class DnetDateRangePicker : IDnetInput<DnetDateRange?>
{
    private const char Separator = '|';
    private readonly IDnetDateRangeSelectionStrategy defaultStrategy = new DefaultDateRangeSelectionStrategy();
    private readonly Signal<bool> isOpen = new(false);
    private readonly Signal<string> startText = new(string.Empty);
    private readonly Signal<string> endText = new(string.Empty);
    private DnetInputCore<DnetDateRange?> core = null!;
    private DnetLocalizer localizer = null!;
    private IOverlayService overlays = null!;
    private FormFieldContext? formField;
    private Func<string?>? themeScope;
    private OverlayReference? menu;
    private DnetDateRange pendingRange = new();
    private DnetDateRange? lastValue;
    private bool overlayUsesTouch;
    private bool hasInputFocus;
    private bool hasInvalidInput;
    private bool alive = true;
    private DateTime suppressFocusOpenUntilUtc;
    private DnetDatePickerLabels? labels;
    private Computed<DnetDatePickerLabels> resolvedLabels = null!;
    private string[] acceptedFormats = Array.Empty<string>();

    /// <summary>The range (controlled). Ignored when <see cref="Field"/> is set.</summary>
    public Signal<DnetDateRange?>? Value { get; set; }

    /// <summary>The initial range when neither <see cref="Value"/> nor <see cref="Field"/> is set.</summary>
    public DnetDateRange? DefaultValue { get; set; }

    /// <summary>Raised once per change the user makes, never for values written from code.</summary>
    public Action<DnetDateRange?>? ValueChanged { get; set; }

    /// <summary>The form field the picker edits and validates.</summary>
    public Field<DnetDateRange?>? Field { get; set; }

    /// <summary>The name parsing errors use. Defaults to the surrounding field's label.</summary>
    public string? DisplayName { get; set; }

    /// <summary>The start input once built.</summary>
    public Element? StartElement => startElement;

    /// <summary>Disables the inputs.</summary>
    public Prop<bool> Disabled { get; set; } = false;

    /// <summary>Makes the inputs read-only.</summary>
    public Prop<bool> ReadOnly { get; set; } = false;

    /// <summary>Marks the inputs as required.</summary>
    public Prop<bool> Required { get; set; } = false;

    /// <summary>Disables the calendar's days.</summary>
    public Prop<bool> CalendarDisabled { get; set; } = false;

    /// <summary>Prevents opening the calendar.</summary>
    public Prop<bool> ToggleDisabled { get; set; } = false;

    /// <summary>Opens the calendar when an input gets the focus or is clicked.</summary>
    public bool OpenOnFocus { get; set; } = true;

    /// <summary>The format the dates are written with.</summary>
    public string Format { get; set; } = "yyyy/MM/dd";

    /// <summary>Other formats accepted when typing.</summary>
    public IReadOnlyList<string>? Formats { get; set; }

    /// <summary>Names and patterns; defaults to the library's language.</summary>
    public Prop<DnetCulture?> Culture { get; set; } = (DnetCulture?)null;

    /// <summary>The first day that can be chosen.</summary>
    public DateOnly? Min { get; set; }

    /// <summary>The last day that can be chosen.</summary>
    public DateOnly? Max { get; set; }

    /// <summary>The month shown first.</summary>
    public DateOnly? StartAt { get; set; }

    /// <summary>Whether a day can be chosen.</summary>
    public Func<DateOnly, bool>? IsDateEnabled { get; set; }

    /// <summary>A second range shown for comparison.</summary>
    public Prop<DnetDateRange?> ComparisonRange { get; set; } = (DnetDateRange?)null;

    /// <summary>How clicks and previews build the range. Defaults to start-then-end.</summary>
    public IDnetDateRangeSelectionStrategy? SelectionStrategy { get; set; }

    /// <summary>The calendar's first view.</summary>
    public DnetCalendarView StartView { get; set; } = DnetCalendarView.Month;

    /// <summary>The first day of the week; defaults to the culture's.</summary>
    public Prop<DayOfWeek?> FirstDayOfWeek { get; set; } = (DayOfWeek?)null;

    /// <summary>An extra class for a day.</summary>
    public Func<DateOnly, string?>? DateClass { get; set; }

    /// <summary>Replaces a day's number.</summary>
    public Slot<DnetCalendarCellContext>? DayContent { get; set; }

    /// <summary>Replaces the calendar's header.</summary>
    public Slot<DnetCalendarHeaderContext>? HeaderContent { get; set; }

    /// <summary>Content under the days.</summary>
    public Slot? FooterContent { get; set; }

    /// <summary>The start input's placeholder.</summary>
    public Prop<string?> StartPlaceholder { get; set; } = (string?)null;

    /// <summary>The end input's placeholder.</summary>
    public Prop<string?> EndPlaceholder { get; set; } = (string?)null;

    /// <summary>Label overrides; unset labels follow the library's language.</summary>
    public DnetDatePickerLabels Labels { get => labels ??= new DnetDatePickerLabels(); set => labels = value; }

    /// <summary>Shows Cancel and Apply in the panel; the range is applied only with Apply.</summary>
    public bool ShowActions { get; set; } = true;

    /// <summary>Always opens the touch (modal) layout.</summary>
    public bool TouchUi { get; set; }

    /// <summary>Opens the touch layout when the window is at most <see cref="ResponsiveBreakpoint"/> pixels wide.</summary>
    public bool Responsive { get; set; } = true;

    /// <summary>The width, in pixels, under which the touch layout opens.</summary>
    public int ResponsiveBreakpoint { get; set; } = 600;

    /// <summary>Returns the focus to the input when the calendar closes.</summary>
    public bool RestoreFocus { get; set; } = true;

    /// <summary>An extra class for the overlay pane.</summary>
    public string? PanelClass { get; set; }

    /// <summary>An extra style for the overlay pane.</summary>
    public string? PanelStyle { get; set; }

    /// <summary>Raised with the range the user typed when it is valid.</summary>
    public Action<DnetDateRange?>? OnRangeInput { get; set; }

    /// <summary>Raised with the range the user applied or reset.</summary>
    public Action<DnetDateRange?>? OnRangeChange { get; set; }

    /// <summary>Raised with the applied start.</summary>
    public Action<DateOnly?>? OnStartDateChange { get; set; }

    /// <summary>Raised with the applied end.</summary>
    public Action<DateOnly?>? OnEndDateChange { get; set; }

    /// <summary>Raised with the year chosen in the calendar.</summary>
    public Action<int>? OnYearSelected { get; set; }

    /// <summary>Raised with the month chosen in the calendar.</summary>
    public Action<DateOnly>? OnMonthSelected { get; set; }

    /// <summary>Raised with the calendar's new view.</summary>
    public Action<DnetCalendarView>? OnViewChanged { get; set; }

    /// <summary>Raised when the calendar opens.</summary>
    public Action? OnOpened { get; set; }

    /// <summary>Raised when the calendar closes.</summary>
    public Action? OnClosed { get; set; }

    /// <summary>Raised when a typed date is invalid or Apply is pressed with an incomplete range.</summary>
    public Action<string>? OnError { get; set; }

    /// <summary>Gets whether the calendar overlay is currently open.</summary>
    public bool IsOpen => isOpen.Peek();

    /// <summary>Opens the calendar.</summary>
    public Task OpenAsync()
    {
        Open();
        return Task.CompletedTask;
    }

    /// <summary>Closes the calendar.</summary>
    public Task CloseAsync()
    {
        DetachMenu();
        return Task.CompletedTask;
    }

    /// <summary>Opens or closes the calendar.</summary>
    public Task ToggleAsync() => IsOpen ? CloseAsync() : OpenAsync();

    Prop<bool> IDnetInput<DnetDateRange?>.ImmediateResponse { get; } = true;

    int IDnetInput<DnetDateRange?>.DebounceTime => 300;

    Action<string?>? IDnetInput<DnetDateRange?>.OnStopTyping => null;

    // The field's clear button: the core has emptied the value; clear the inputs, report it and close, as ResetAsync.
    Action<bool>? IDnetInput<DnetDateRange?>.OnClearInput => _ => Cleared();

    bool IDnetInput<DnetDateRange?>.EmptyIsDefault => false;

    bool IDnetInput<DnetDateRange?>.ChangeCommitsWhenImmediate => false;

    partial void OnInit()
    {
        if (string.IsNullOrWhiteSpace(Format)) throw new ArgumentException("DateRangePicker Format cannot be empty.", nameof(Format));
        if (Min is { } min && Max is { } max && min > max) throw new ArgumentException("DateRangePicker Min cannot be later than Max.");
        if (ResponsiveBreakpoint < 1) throw new ArgumentOutOfRangeException(nameof(ResponsiveBreakpoint));
        localizer = DnetLocalization.Resolve();
        resolvedLabels = new Computed<DnetDatePickerLabels>(() => Labels.Resolve(localizer));
        acceptedFormats = new[] { Format }.Concat(Formats ?? Array.Empty<string>()).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.Ordinal).ToArray();
        overlays = Inject<IOverlayService>();
        formField = Use(DnetFormField.Current);
        themeScope = Use(global::Dnet.NetWasm.Components.Theme.DnetThemeScope.Current);
        core = new DnetInputCore<DnetDateRange?>(this) { ElementClass = "dnet-date-range-inputs", WritesAriaState = false };

        // A range given from code (or changed elsewhere) is written in the inputs, as OnParametersSet does.
        new Effect(() =>
        {
            var value = core.CurrentValue;
            if (Equals(lastValue, value)) return;
            lastValue = value;
            hasInvalidInput = false;
            Scheduler.Batch(() =>
            {
                startText.Value = FormatDate(value?.Start);
                endText.Value = FormatDate(value?.End);
            });
        });

        var events = core.FormEvents;
        if (events is not null) events.OnSufixContentClicked += SuffixClicked;
        new Effect(() =>
        {
            if (Disabled.Value) DetachMenu();
        });
        OnCleanup(() =>
        {
            alive = false;
            if (events is not null) events.OnSufixContentClicked -= SuffixClicked;
            if (menu is not null)
            {
                menu.Close -= OverlayClosed;
                menu.Detach();
                menu = null;
            }
        });
    }

    private DnetCulture EffectiveCulture => Culture.Value ?? localizer.Culture;

    private string[] AcceptedFormats => acceptedFormats;

    private DnetDatePickerLabels Text() => resolvedLabels.Value;

    private string? AriaInvalid() => Field is { } f && f.ShowError ? "true" : null;

    private string? AriaBusy() => Field is { } f && DnetFieldValidation.IsValidationPending(f) ? "true" : null;

    private string FormatDate(DateOnly? date) => date is { } value ? EffectiveCulture.FormatDate(value.ToDateTime(TimeOnly.MinValue), Format) : string.Empty;

    string? IDnetInput<DnetDateRange?>.FormatValueAsString(DnetDateRange? value) =>
        value is null ? string.Empty : FormatDate(value.Start) + Separator + FormatDate(value.End);

    bool IDnetInput<DnetDateRange?>.TryParseValueFromString(DnetInputCore<DnetDateRange?> core, string? value, out DnetDateRange? result, out string? validationErrorMessage)
    {
        var parts = (value ?? string.Empty).Split(new[] { Separator }, 2);
        var start = parts.Length > 0 ? parts[0] : string.Empty;
        var end = parts.Length > 1 ? parts[1] : string.Empty;
        result = null;
        if (!TryParseOptionalDate(start, out var startDate, out validationErrorMessage) || !TryParseOptionalDate(end, out var endDate, out validationErrorMessage))
            return false;
        if (startDate.HasValue && endDate.HasValue && startDate > endDate)
        {
            validationErrorMessage = localizer["DatePicker.EndBeforeStart"];
            return false;
        }

        result = new DnetDateRange(startDate, endDate);
        validationErrorMessage = null;
        return true;
    }

    void IDnetInput<DnetDateRange?>.OnNonImmediateInput(DnetInputCore<DnetDateRange?> core, string? text)
    {
    }

    void IDnetInput<DnetDateRange?>.OnTextAnnounced(DnetInputCore<DnetDateRange?> core)
    {
    }

    private void Open()
    {
        if (isOpen.Peek() || Disabled.Value || ToggleDisabled.Value) return;
        var touch = TouchUi || (Responsive && Viewport().Width <= ResponsiveBreakpoint);
        overlayUsesTouch = touch;
        pendingRange = core.CurrentValue ?? new DnetDateRange();
        menu = overlays.Attach(BuildPanel, CreateOverlayConfig(touch));
        menu.Close += OverlayClosed;
        isOpen.Value = true;
        OnOpened?.Invoke();
    }

    private OverlayConfig CreateOverlayConfig(bool touch)
    {
        var panelClass = string.Join(" ", new[] { "dnet-datepicker-overlay dnet-date-range-overlay", touch ? "dnet-datepicker-overlay-touch" : null, PanelClass }.Where(x => !string.IsNullOrWhiteSpace(x)));
        if (touch)
        {
            return new OverlayConfig
            {
                HasBackdrop = true, ScrollStrategy = OverlayScrollStrategy.Block, CloseOnEscape = true,
                Role = "dialog", AriaModal = true, AriaLabel = Text().Calendar, TrapFocus = true, Direction = "ltr",
                RestoreFocus = RestoreFocus, InitialFocusSelector = "[role='gridcell'][tabindex='0']",
                PositionStrategy = PositionStrategy.Global,
                GlobalPositionStrategy = new GlobalPositionStrategyBuilder().CenterHorizontally("0").CenterVertically("0"),
                Width = "min(100% - 24px, 360px)", MaxHeight = "calc(100dvh - 24px)",
                PanelClass = panelClass, PanelStyle = PanelStyle, ComponentType = global::Dnet.NetWasm.ComponentType.DatePicker, ThemeScope = themeScope?.Invoke(),
            };
        }

        var positions = new List<ConnectedPosition>
        {
            new() { OriginX = HorizontalConnectionPos.Start, OriginY = VerticalConnectionPos.Bottom, OverlayX = HorizontalConnectionPos.Start, OverlayY = VerticalConnectionPos.Top, OffsetY = 6 },
            new() { OriginX = HorizontalConnectionPos.Start, OriginY = VerticalConnectionPos.Top, OverlayX = HorizontalConnectionPos.Start, OverlayY = VerticalConnectionPos.Bottom, OffsetY = -6 },
            new() { OriginX = HorizontalConnectionPos.End, OriginY = VerticalConnectionPos.Bottom, OverlayX = HorizontalConnectionPos.End, OverlayY = VerticalConnectionPos.Top, OffsetY = 6 },
        };
        return new OverlayConfig
        {
            HasBackdrop = true, HasTransparentBackdrop = true, CloseOnEscape = true,
            ScrollStrategy = OverlayScrollStrategy.Reposition, Role = "dialog", AriaLabel = Text().Calendar, Direction = "ltr",
            RestoreFocus = RestoreFocus, PositionStrategy = PositionStrategy.FlexibleConnectedTo,
            FlexibleConnectedPositionStrategyBuilder = new FlexibleConnectedPositionStrategyBuilder()
                .WithLockedPosition().WithViewportMargin(8).SetOrigin(formField?.ControlContainer ?? startElement)
                .WithFlexibleDimensions(false).WithPositions(positions),
            Width = "var(--dnet-datepicker-panel-width, 296px)", MaxHeight = "calc(100vh - 16px)",
            PanelClass = panelClass, PanelStyle = PanelStyle, ComponentType = global::Dnet.NetWasm.ComponentType.DatePicker, ThemeScope = themeScope?.Invoke(),
        };
    }

    private Content BuildPanel(OverlayReference reference) => new DnetDatePickerPanel
    {
        Range = pendingRange,
        PreviewRange = new DnetDateRange(),
        ComparisonRange = new(() => ComparisonRange.Value),
        RangeSelection = true,
        Min = Min,
        Max = Max,
        StartAt = StartAt,
        StartView = StartView,
        FirstDayOfWeek = new(() => FirstDayOfWeek.Value),
        Culture = new(() => Culture.Value),
        IsDateEnabled = IsDateEnabled,
        DateClass = DateClass,
        RangeSelectionStrategy = SelectionStrategy ?? defaultStrategy,
        Labels = Labels,
        Disabled = new(() => CalendarDisabled.Value),
        TouchUi = overlayUsesTouch,
        ShowActions = ShowActions || overlayUsesTouch,
        ShowReset = false,
        DayContent = DayContent,
        HeaderContent = HeaderContent,
        FooterContent = FooterContent,
        RangeChanged = RangeSelected,
        YearSelected = OnYearSelected,
        MonthSelected = OnMonthSelected,
        ViewChanged = OnViewChanged,
        RangeApplied = ApplyRange,
        Cancel = () => DetachMenu(),
    }.Render();

    // Without actions the panel reports only complete ranges, which commit and close.
    private void RangeSelected(DnetDateRange range)
    {
        pendingRange = range;
        if (!range.IsComplete || ShowActions || overlayUsesTouch) return;
        CommitRange(range);
        DetachMenu(CloseReason.Ok);
    }

    private void ApplyRange(DnetDateRange range)
    {
        pendingRange = range;
        if (!pendingRange.IsComplete)
        {
            OnError?.Invoke(localizer["DatePicker.IncompleteRange"]);
            return;
        }

        CommitRange(pendingRange.Normalize());
        DetachMenu(CloseReason.Ok);
    }

    private void CommitRange(DnetDateRange range)
    {
        Scheduler.Batch(() =>
        {
            core.SetCurrentValueFromComponent(range);
            lastValue = range;
            hasInvalidInput = false;
            startText.Value = FormatDate(range.Start);
            endText.Value = FormatDate(range.End);
            core.FormEvents?.RaiseCurrentValue(((IDnetInput<DnetDateRange?>)this).FormatValueAsString(range));
        });
        OnStartDateChange?.Invoke(range.Start);
        OnEndDateChange?.Invoke(range.End);
        OnRangeChange?.Invoke(range);
    }

    private void StartTyped(DomEvent e)
    {
        if (Disabled.Value || ReadOnly.Value) return;
        startText.Value = e.Value ?? string.Empty;
        ParseTypedRange();
    }

    private void EndTyped(DomEvent e)
    {
        if (Disabled.Value || ReadOnly.Value) return;
        endText.Value = e.Value ?? string.Empty;
        ParseTypedRange();
    }

    private void ParseTypedRange()
    {
        var combined = startText.Peek() + Separator + endText.Peek();
        var valid = ((IDnetInput<DnetDateRange?>)this).TryParseValueFromString(core, combined, out var range, out var error);
        hasInvalidInput = !valid;
        if (valid) lastValue = range;
        Scheduler.Batch(() =>
        {
            core.SetCurrentValueAsString(combined);
            core.FormEvents?.RaiseCurrentValue(combined);
        });
        if (valid)
        {
            OnRangeInput?.Invoke(range);
        }
        else if (error is not null)
        {
            OnError?.Invoke(error);
        }
    }

    private void KeyDown(DomEvent e)
    {
        if (Disabled.Value) return;
        if (e.Key == "ArrowDown" && !isOpen.Peek()) Open();
        else if (e.Key == "Escape" && isOpen.Peek()) DetachMenu();
        else if (e.Key == "Enter" && ((IDnetInput<DnetDateRange?>)this).TryParseValueFromString(core, startText.Peek() + Separator + endText.Peek(), out var range, out _) && range is not null)
        {
            CommitRange(range);
            if (range.IsComplete) DetachMenu(CloseReason.Ok);
        }
    }

    private async void FocusIn()
    {
        if (!OpenOnFocus || DateTime.UtcNow < suppressFocusOpenUntilUtc) return;
        try
        {
            await Task.Delay(50);
            if (!alive || DateTime.UtcNow < suppressFocusOpenUntilUtc) return;
            if (hasInputFocus && !isOpen.Peek()) Scheduler.Batch(Open);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
        }
    }

    private void InputClicked()
    {
        if (OpenOnFocus) Open();
    }

    private void Focused()
    {
        hasInputFocus = true;
        core.FormEvents?.RaiseFocus(true);
    }

    private void Blurred()
    {
        hasInputFocus = false;
        core.FormEvents?.RaiseFocus(!string.IsNullOrWhiteSpace(startText.Peek()) || !string.IsNullOrWhiteSpace(endText.Peek()));
    }

    private void SuffixClicked()
    {
        if (Disabled.Value || ToggleDisabled.Value) return;
        Scheduler.Batch(() =>
        {
            if (isOpen.Peek()) DetachMenu();
            else Open();
        });
    }

    private void Cleared()
    {
        lastValue = null;
        hasInvalidInput = false;
        pendingRange = new DnetDateRange();
        Scheduler.Batch(() =>
        {
            startText.Value = string.Empty;
            endText.Value = string.Empty;
            core.FormEvents?.RaiseCurrentValue(string.Empty);
            core.FormEvents?.RaiseFocus(false);
        });
        OnRangeChange?.Invoke(null);
        DetachMenu(CloseReason.Ok);
    }

    // NetWasm has no culture data (B-01): typed dates are read with the invariant culture.
    private bool TryParseOptionalDate(string text, out DateOnly? result, out string? error)
    {
        result = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            error = null;
            return true;
        }

        if (!DateOnly.TryParseExact(text, AcceptedFormats, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var date)
            && !DateOnly.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out date))
        {
            error = localizer.Format("DatePicker.InvalidDate", string.Join(", ", AcceptedFormats));
            return false;
        }

        if (Min is { } min && date < min)
        {
            error = localizer.Format("DatePicker.MinimumDate", FormatDate(min));
            return false;
        }

        if (Max is { } max && date > max)
        {
            error = localizer.Format("DatePicker.MaximumDate", FormatDate(max));
            return false;
        }

        if (IsDateEnabled is not null && !IsDateEnabled(date))
        {
            error = localizer["DatePicker.UnavailableDate"];
            return false;
        }

        result = date;
        error = null;
        return true;
    }

    private void OverlayClosed(OverlayResult result)
    {
        SuppressFocusReopen();
        if (menu is not null)
        {
            menu.Close -= OverlayClosed;
            menu = null;
        }

        isOpen.Value = false;
        OnClosed?.Invoke();
    }

    private void DetachMenu(CloseReason reason = CloseReason.Cancel)
    {
        if (menu is null)
        {
            if (isOpen.Peek()) isOpen.Value = false;
            return;
        }

        SuppressFocusReopen();
        var reference = menu;
        reference.Close -= OverlayClosed;
        menu = null;
        isOpen.Value = false;
        reference.Detach(reason);
        OnClosed?.Invoke();
    }

    private void SuppressFocusReopen() => suppressFocusOpenUntilUtc = DateTime.UtcNow.AddMilliseconds(300);
}
