using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Dnet.NetWasm.Components.DatePicker.Infrastructure.Enums;
using Dnet.NetWasm.Components.DatePicker.Infrastructure.Models;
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
/// A text date input that opens a calendar panel. Its value is the date written with <see cref="Format"/>, as in
/// Dnet.Blazor's <c>DnetDatePicker</c> (a <c>DnetInputBase&lt;string&gt;</c>). net10.0 build only (ADR-0011).
/// </summary>
/// <remarks>
/// <para>Bound like the other Dnet inputs (ADR-0009): a <see cref="Field{T}"/> or <see cref="Value"/>/<see cref="ValueChanged"/>.
/// Typed text is parsed with <see cref="Format"/> and <see cref="Formats"/>; a rejected text stays in the input and the field
/// shows the error.</para>
/// <para>Parsing uses the invariant culture: NetWasm has no culture data (B-01), so the formats must be numeric
/// (<c>dd/MM/yyyy</c>, <c>yyyy-MM-dd</c>…). Dates are written with <see cref="Culture"/> (a <see cref="DnetCulture"/>).
/// The input's accessible name is <see cref="AriaLabel"/>: a caller <c>aria-label</c> attribute cannot be read (B-03).</para>
/// </remarks>
public sealed partial class DnetDatePicker : IDnetInput<string>
{
    private readonly Signal<bool> isOpen = new(false);
    private readonly Signal<string?> panelId = new(null);
    private DnetInputCore<string> core = null!;
    private DnetLocalizer localizer = null!;
    private IOverlayService overlays = null!;
    private FormFieldContext? formField;
    private Func<string?>? themeScope;
    private OverlayReference? menu;
    private DateOnly? pendingDate;
    private bool hasFocus;
    private bool overlayUsesTouch;
    private bool alive = true;
    private DateTime suppressFocusOpenUntilUtc;
    private DnetDatePickerLabels? labels;
    private Computed<DnetDatePickerLabels> resolvedLabels = null!;
    private Computed<string[]> acceptedFormats = null!;

    /// <summary>The date text (controlled). Ignored when <see cref="Field"/> is set.</summary>
    public Signal<string>? Value { get; set; }

    /// <summary>The initial date text when neither <see cref="Value"/> nor <see cref="Field"/> is set.</summary>
    public string DefaultValue { get; set; } = string.Empty;

    /// <summary>Raised once per change the user makes (typing, choosing a day, reset), never for values written from code.</summary>
    public Action<string>? ValueChanged { get; set; }

    /// <summary>The form field the picker edits and validates.</summary>
    public Field<string>? Field { get; set; }

    /// <summary>The name parsing errors use. Defaults to the surrounding field's label.</summary>
    public string? DisplayName { get; set; }

    /// <summary>The input's accessible name. Defaults to the localized "Choose date".</summary>
    public Prop<string?> AriaLabel { get; set; } = (string?)null;

    /// <summary>The native input once built.</summary>
    public Element? Element => inputElement;

    /// <summary>Raised when parsing or date validation fails while typing.</summary>
    public Action<string>? OnError { get; set; }

    /// <summary>Disables the input.</summary>
    public Prop<bool> Disabled { get; set; } = false;

    /// <summary>Makes the input read-only.</summary>
    public Prop<bool> ReadOnly { get; set; } = false;

    /// <summary>Marks the input as required.</summary>
    public Prop<bool> Required { get; set; } = false;

    /// <summary>Disables the calendar's days.</summary>
    public Prop<bool> CalendarDisabled { get; set; } = false;

    /// <summary>Prevents opening the calendar.</summary>
    public Prop<bool> ToggleDisabled { get; set; } = false;

    /// <summary>Opens the calendar when the input gets the focus or is clicked.</summary>
    public bool OpenOnFocus { get; set; } = true;

    /// <summary>The format the value is written with. A new format applies to the next date written or typed.</summary>
    public Prop<string> Format { get; set; } = "yyyy/MM/dd";

    /// <summary>Other formats accepted when typing.</summary>
    public string[] Formats { get; set; } = ["yyyy/MM/dd", "yyyy/M/dd", "yyyy/MM/d"];

    /// <summary>Names and patterns; defaults to the library's language.</summary>
    public Prop<DnetCulture?> Culture { get; set; } = (DnetCulture?)null;

    /// <summary>The last day that can be chosen.</summary>
    public DateTime? MaxDayValue { get; set; }

    /// <summary>The first day that can be chosen.</summary>
    public DateTime? MinDayValue { get; set; }

    /// <summary>The month shown first.</summary>
    public DateTime? FirstDayToShow { get; set; }

    /// <summary>Days for which it returns true are disabled (legacy filter).</summary>
    public Func<CalendarDay, bool>? DatepickerFilter { get; set; }

    /// <summary>Whether a day can be chosen.</summary>
    public Func<DateOnly, bool>? IsDateEnabled { get; set; }

    /// <summary>Raised with the day the user chose (an empty day after a reset).</summary>
    public Action<CalendarDay>? OnDaySelected { get; set; }

    /// <summary>Raised with the text the user typed.</summary>
    public Action<string?>? OnDateInput { get; set; }

    /// <summary>Raised with the day the user chose.</summary>
    public Action<CalendarDay>? OnDateChange { get; set; }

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

    /// <summary>Shows Cancel and Apply in the panel.</summary>
    public bool ShowActions { get; set; }

    /// <summary>Shows Reset in the panel when there are no actions.</summary>
    public bool ShowReset { get; set; } = true;

    /// <summary>Label overrides; unset labels follow the library's language.</summary>
    public DnetDatePickerLabels Labels { get => labels ??= new DnetDatePickerLabels(); set => labels = value; }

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

    /// <summary>Kept for compatibility.</summary>
    public string? BorderRadius { get; set; }

    /// <summary>Space between the field and the panel.</summary>
    public string? MarginTop { get; set; }

    /// <summary>Placeholder text.</summary>
    public Prop<string?> PlaceHolder { get; set; } = (string?)null;

    /// <summary>Kept for compatibility: a bound field always shows its errors here.</summary>
    public bool ShowInternalErrors { get; set; } = true;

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

    Prop<bool> IDnetInput<string>.ImmediateResponse { get; } = true;

    int IDnetInput<string>.DebounceTime => 300;

    Action<string?>? IDnetInput<string>.OnStopTyping => null;

    // The field's clear button: the core has emptied the value; close the calendar and report an empty day, as
    // Dnet.Blazor's ResetAsync does (without a second value change).
    Action<bool>? IDnetInput<string>.OnClearInput => _ => Cleared();

    bool IDnetInput<string>.EmptyIsDefault => false;

    bool IDnetInput<string>.ChangeCommitsWhenImmediate => false;

    partial void OnInit()
    {
        if (string.IsNullOrWhiteSpace(Format.Value)) throw new ArgumentException("DatePicker Format cannot be empty.", nameof(Format));
        if (Min is { } min && Max is { } max && min > max) throw new ArgumentException("DatePicker MinDayValue cannot be later than MaxDayValue.");
        if (ResponsiveBreakpoint < 1) throw new ArgumentOutOfRangeException(nameof(ResponsiveBreakpoint));
        localizer = DnetLocalization.Resolve();
        resolvedLabels = new Computed<DnetDatePickerLabels>(() => Labels.Resolve(localizer));
        acceptedFormats = new Computed<string[]>(() =>
            new[] { Format.Value }.Concat(Formats ?? []).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.Ordinal).ToArray());
        overlays = Inject<IOverlayService>();
        formField = Use(DnetFormField.Current);
        themeScope = Use(global::Dnet.NetWasm.Components.Theme.DnetThemeScope.Current);
        core = new DnetInputCore<string>(this) { ElementClass = "mat-input-element dnet-datepicker-input" };
        hasFocus = !string.IsNullOrWhiteSpace(core.PeekText());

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

    private DateOnly? Min => MinDayValue.HasValue ? DateOnly.FromDateTime(MinDayValue.Value) : null;

    private DateOnly? Max => MaxDayValue.HasValue ? DateOnly.FromDateTime(MaxDayValue.Value) : null;

    private DateOnly? StartAt => FirstDayToShow.HasValue ? DateOnly.FromDateTime(FirstDayToShow.Value) : null;

    private DnetCulture EffectiveCulture => Culture.Value ?? localizer.Culture;

    private string[] AcceptedFormats => acceptedFormats.Value;

    private DnetDatePickerLabels Text() => resolvedLabels.Value;

    private string Write(DateOnly date) => EffectiveCulture.FormatDate(date.ToDateTime(TimeOnly.MinValue), Format.Value);

    bool IDnetInput<string>.TryParseValueFromString(DnetInputCore<string> core, string? value, out string result, out string? validationErrorMessage)
    {
        result = string.Empty;
        if (string.IsNullOrWhiteSpace(value))
        {
            validationErrorMessage = null;
            return true;
        }

        if (!TryParseDate(value, out var date))
        {
            validationErrorMessage = localizer.Format("DatePicker.InvalidDate", string.Join(", ", AcceptedFormats));
            return false;
        }

        if (!ValidateDate(date, out validationErrorMessage)) return false;
        result = Write(date);
        return true;
    }

    string? IDnetInput<string>.FormatValueAsString(string value) => value;

    void IDnetInput<string>.OnNonImmediateInput(DnetInputCore<string> core, string? text)
    {
    }

    void IDnetInput<string>.OnTextAnnounced(DnetInputCore<string> core)
    {
    }

    private void Open()
    {
        if (isOpen.Peek() || Disabled.Value || ToggleDisabled.Value) return;
        var touch = TouchUi || (Responsive && Viewport().Width <= ResponsiveBreakpoint);
        overlayUsesTouch = touch;
        pendingDate = ParseCurrentDate();
        menu = overlays.Attach(BuildPanel, CreateOverlayConfig(touch));
        menu.Close += OverlayClosed;
        Scheduler.Batch(() =>
        {
            isOpen.Value = true;
            panelId.Value = "cdk-overlay-pane-" + menu.GetOverlayReferenceId().ToString(CultureInfo.InvariantCulture);
        });
        OnOpened?.Invoke();
    }

    private OverlayConfig CreateOverlayConfig(bool touch)
    {
        var panelClass = string.Join(" ", new[] { "dnet-datepicker-overlay", touch ? "dnet-datepicker-overlay-touch" : null, PanelClass }.Where(x => !string.IsNullOrWhiteSpace(x)));
        if (touch)
        {
            return new OverlayConfig
            {
                HasBackdrop = true,
                ScrollStrategy = OverlayScrollStrategy.Block,
                CloseOnEscape = true,
                Role = "dialog",
                AriaModal = true,
                AriaLabel = Text().Calendar,
                Direction = "ltr",
                TrapFocus = true,
                RestoreFocus = RestoreFocus,
                InitialFocusSelector = "[role='gridcell'][tabindex='0']",
                PositionStrategy = PositionStrategy.Global,
                GlobalPositionStrategy = new GlobalPositionStrategyBuilder().CenterHorizontally("0").CenterVertically("0"),
                Width = "min(100% - 24px, 360px)",
                MaxHeight = "calc(100dvh - 24px)",
                PanelClass = panelClass,
                PanelStyle = PanelStyle,
                ComponentType = global::Dnet.NetWasm.ComponentType.DatePicker, ThemeScope = themeScope?.Invoke(),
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
            HasBackdrop = true,
            HasTransparentBackdrop = true,
            CloseOnEscape = true,
            ScrollStrategy = OverlayScrollStrategy.Reposition,
            Role = "dialog",
            AriaLabel = Text().Calendar,
            Direction = "ltr",
            RestoreFocus = RestoreFocus,
            PositionStrategy = PositionStrategy.FlexibleConnectedTo,
            FlexibleConnectedPositionStrategyBuilder = new FlexibleConnectedPositionStrategyBuilder()
                .WithLockedPosition().WithViewportMargin(8).SetOrigin(formField?.ControlContainer ?? inputElement)
                .WithFlexibleDimensions(false).WithPositions(positions),
            Width = "var(--dnet-datepicker-panel-width, 296px)",
            MaxHeight = "calc(100vh - 16px)",
            MarginTop = MarginTop,
            PanelClass = panelClass,
            PanelStyle = PanelStyle,
            ComponentType = global::Dnet.NetWasm.ComponentType.DatePicker, ThemeScope = themeScope?.Invoke(),
        };
    }

    private Content BuildPanel(OverlayReference reference) => new DnetDatePickerPanel
    {
        Value = pendingDate,
        Min = Min,
        Max = Max,
        StartAt = StartAt,
        StartView = StartView,
        FirstDayOfWeek = new(() => FirstDayOfWeek.Value),
        Culture = new(() => Culture.Value),
        IsDateEnabled = EffectiveDateFilter,
        DateClass = DateClass,
        Labels = Labels,
        Disabled = new(() => CalendarDisabled.Value),
        TouchUi = overlayUsesTouch,
        ShowActions = ShowActions || overlayUsesTouch,
        ShowReset = ShowReset,
        DayContent = DayContent,
        HeaderContent = HeaderContent,
        FooterContent = FooterContent,
        DateSelected = DateSelectedInPanel,
        YearSelected = OnYearSelected,
        MonthSelected = OnMonthSelected,
        ViewChanged = OnViewChanged,
        DateApplied = ApplyDate,
        Cancel = () => DetachMenu(),
        Reset = Reset,
    }.Render();

    private void DateSelectedInPanel(DateOnly date)
    {
        pendingDate = date;
        if (ShowActions || overlayUsesTouch) return;
        CommitDate(date);
        DetachMenu(CloseReason.Ok);
    }

    private void ApplyDate(DateOnly? date)
    {
        pendingDate = date;
        if (pendingDate is { } pending) CommitDate(pending);
        DetachMenu(CloseReason.Ok);
    }

    private void CommitDate(DateOnly date)
    {
        var text = Write(date);
        Scheduler.Batch(() =>
        {
            core.SetCurrentValueFromComponent(text);
            core.FormEvents?.RaiseCurrentValue(text);
            UpdateFocusState(true);
        });
        var day = DnetDatePickerPanel.ToCalendarDay(date, text);
        OnDaySelected?.Invoke(day);
        OnDateChange?.Invoke(day);
    }

    private void Typed(DomEvent e)
    {
        if (Disabled.Value || ReadOnly.Value) return;
        var text = e.Value;
        core.SetCurrentValueAsString(text);
        core.FormEvents?.RaiseCurrentValue(core.PeekText());
        OnDateInput?.Invoke(text);
        if (!string.IsNullOrWhiteSpace(text) && !((IDnetInput<string>)this).TryParseValueFromString(core, text, out _, out var error) && error is not null)
            OnError?.Invoke(error);
    }

    private void KeyDown(DomEvent e)
    {
        if (Disabled.Value) return;
        if (e.Key == "ArrowDown" && !isOpen.Peek()) Open();
        else if (e.Key == "Escape" && isOpen.Peek()) DetachMenu();
        else if (e.Key == "Enter" && TryParseDate(core.PeekText(), out var date) && ValidateDate(date, out _))
        {
            CommitDate(date);
            if (isOpen.Peek()) DetachMenu(CloseReason.Ok);
        }
    }

    private async void FocusIn()
    {
        if (!OpenOnFocus || DateTime.UtcNow < suppressFocusOpenUntilUtc) return;
        try
        {
            await Task.Delay(50);
            if (!alive || DateTime.UtcNow < suppressFocusOpenUntilUtc) return;
            if (hasFocus && !isOpen.Peek()) Scheduler.Batch(Open);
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
        core.Focus();
        hasFocus = true;
    }

    private void Blurred()
    {
        hasFocus = false;
        core.Blur();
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

    private void Reset()
    {
        pendingDate = null;
        Scheduler.Batch(() =>
        {
            core.SetCurrentValueFromComponent(string.Empty);
            core.FormEvents?.RaiseCurrentValue(string.Empty);
            UpdateFocusState(false);
        });
        OnDaySelected?.Invoke(new CalendarDay());
        DetachMenu(CloseReason.Ok);
    }

    private void Cleared()
    {
        pendingDate = null;
        UpdateFocusState(false);
        OnDaySelected?.Invoke(new CalendarDay());
        DetachMenu(CloseReason.Ok);
    }

    private bool EffectiveDateFilter(DateOnly date)
    {
        if (IsDateEnabled is not null && !IsDateEnabled(date)) return false;
        return DatepickerFilter is null || !DatepickerFilter(DnetDatePickerPanel.ToCalendarDay(date));
    }

    private bool ValidateDate(DateOnly date, out string? error)
    {
        if (Min is { } min && date < min)
        {
            error = localizer.Format("DatePicker.MinimumDate", Write(min));
            return false;
        }

        if (Max is { } max && date > max)
        {
            error = localizer.Format("DatePicker.MaximumDate", Write(max));
            return false;
        }

        if (!EffectiveDateFilter(date))
        {
            error = localizer["DatePicker.UnavailableDate"];
            return false;
        }

        error = null;
        return true;
    }

    // NetWasm has no culture data (B-01): the accepted formats are read with the invariant culture.
    private bool TryParseDate(string? value, out DateOnly date)
    {
        if (DateOnly.TryParseExact(value, AcceptedFormats, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out date)) return true;
        return DateOnly.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out date);
    }

    private DateOnly? ParseCurrentDate() => TryParseDate(core.PeekText(), out var date) ? date : null;

    private void UpdateFocusState(bool focused)
    {
        hasFocus = focused;
        core.FormEvents?.RaiseFocus(focused);
    }

    private void OverlayClosed(OverlayResult result)
    {
        SuppressFocusReopen();
        if (menu is not null)
        {
            menu.Close -= OverlayClosed;
            menu = null;
        }

        Scheduler.Batch(() =>
        {
            isOpen.Value = false;
            panelId.Value = null;
        });
        OnClosed?.Invoke();
    }

    private void DetachMenu(CloseReason reason = CloseReason.Cancel)
    {
        if (menu is null)
        {
            if (isOpen.Peek()) Scheduler.Batch(() => isOpen.Value = false);
            return;
        }

        SuppressFocusReopen();
        var reference = menu;
        reference.Close -= OverlayClosed;
        menu = null;
        Scheduler.Batch(() =>
        {
            isOpen.Value = false;
            panelId.Value = null;
        });
        reference.Detach(reason);
        OnClosed?.Invoke();
    }

    private void SuppressFocusReopen() => suppressFocusOpenUntilUtc = DateTime.UtcNow.AddMilliseconds(300);
}
