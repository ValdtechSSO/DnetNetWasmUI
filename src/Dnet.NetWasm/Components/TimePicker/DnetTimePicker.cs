using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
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

namespace Dnet.NetWasm.Components.TimePicker;

/// <summary>
/// A time input that opens a list of times or a clock face. Port of Dnet.Blazor's <c>DnetTimePicker</c>
/// (a <c>DnetInputBase&lt;TimeOnly?&gt;</c>). net10.0 build only: it uses <see cref="TimeOnly"/> (ADR-0011).
/// </summary>
/// <remarks>
/// <para>Bound like the other Dnet inputs (ADR-0009): a <see cref="Field{T}"/> or <see cref="Value"/>/<see cref="ValueChanged"/>.
/// A rejected text stays in the input and the field shows the error.</para>
/// <para>NetWasm has no culture data (B-01): times are written with <see cref="Culture"/>, a <see cref="DnetCulture"/>, and read
/// with the invariant culture after the culture's AM and PM designators. The input's accessible name is <see cref="AriaLabel"/>,
/// and the panel's style tokens go in <see cref="PanelStyle"/>: caller attributes cannot be read (B-03).</para>
/// </remarks>
public sealed partial class DnetTimePicker : IDnetInput<TimeOnly?>
{
    private static int instances;
    private readonly string optionIdPrefix = "dnet-timepicker-option-" + Interlocked.Increment(ref instances).ToString(CultureInfo.InvariantCulture);
    private readonly Signal<bool> isOpen = new(false);
    private readonly Signal<string?> listboxId = new(null);
    private readonly Signal<int> activeIndex = new(-1);
    private DnetInputCore<TimeOnly?> core = null!;
    private DnetLocalizer localizer = null!;
    private IOverlayService overlays = null!;
    private FormFieldContext? formField;
    private Func<string?>? themeScope;
    private OverlayReference? menu;
    private IReadOnlyList<TimeOnly> resolvedOptions = Array.Empty<TimeOnly>();
    private DateTime suppressFocusOpenUntilUtc;
    private Computed<string[]> acceptedFormats = null!;

    /// <summary>The time (controlled). Ignored when <see cref="Field"/> is set.</summary>
    public Signal<TimeOnly?>? Value { get; set; }

    /// <summary>The initial time when neither <see cref="Value"/> nor <see cref="Field"/> is set.</summary>
    public TimeOnly? DefaultValue { get; set; }

    /// <summary>Raised once per change the user makes (typing, choosing, clearing), never for values written from code.</summary>
    public Action<TimeOnly?>? ValueChanged { get; set; }

    /// <summary>The form field the picker edits and validates.</summary>
    public Field<TimeOnly?>? Field { get; set; }

    /// <summary>The name parsing errors use. Defaults to the surrounding field's label.</summary>
    public string? DisplayName { get; set; }

    /// <summary>The input's accessible name. Defaults to <see cref="OptionsAriaLabel"/>.</summary>
    public Prop<string?> AriaLabel { get; set; } = (string?)null;

    /// <summary>The native input once built.</summary>
    public Element? Element => inputElement;

    /// <summary>Disables the input.</summary>
    public Prop<bool> Disabled { get; set; } = false;

    /// <summary>Makes the input read-only.</summary>
    public Prop<bool> ReadOnly { get; set; } = false;

    /// <summary>Marks the input as required.</summary>
    public Prop<bool> Required { get; set; } = false;

    /// <summary>Placeholder text.</summary>
    public Prop<string?> Placeholder { get; set; } = (string?)null;

    /// <summary>The format times are written and read with. A new format applies to the text shown and the next time typed.</summary>
    public Prop<string> Format { get; set; } = "HH:mm";

    /// <summary>Other formats accepted when typing.</summary>
    public IReadOnlyList<string>? Formats { get; set; }

    /// <summary>Names and designators; defaults to the library's language.</summary>
    public Prop<DnetCulture?> Culture { get; set; } = (DnetCulture?)null;

    /// <summary>The earliest time that can be chosen.</summary>
    public TimeOnly? Min { get; set; }

    /// <summary>The latest time that can be chosen.</summary>
    public TimeOnly? Max { get; set; }

    /// <summary>The step of the generated times when <see cref="TimeOptions"/> is not given (one minute to one day).</summary>
    public TimeSpan Interval { get; set; } = TimeSpan.FromMinutes(30);

    /// <summary>Explicit times; they replace the generated ones and are filtered by <see cref="Min"/> and <see cref="Max"/>.</summary>
    public IReadOnlyList<TimeOnly>? TimeOptions { get; set; }

    /// <summary>A list (the default) or a clock face in a centred dialog.</summary>
    public DnetTimePickerMode Mode { get; set; } = DnetTimePickerMode.List;

    /// <summary>The list's accessible name and the dialogs' title. Defaults to the localized "Choose time".</summary>
    public string? OptionsAriaLabel { get; set; }

    /// <summary>The dialogs' Cancel label. Defaults to the localized "Cancel".</summary>
    public string? CancelLabel { get; set; }

    /// <summary>An extra class for the overlay pane.</summary>
    public string? PanelClass { get; set; }

    /// <summary>An extra style for the overlay pane, such as <c>--dnet-timepicker-*</c> tokens.</summary>
    public string? PanelStyle { get; set; }

    /// <summary>Always opens the touch (modal) list.</summary>
    public bool TouchUi { get; set; }

    /// <summary>Opens the touch list when the window is at most <see cref="ResponsiveBreakpoint"/> pixels wide.</summary>
    public bool Responsive { get; set; } = true;

    /// <summary>The width, in pixels, under which the touch list opens.</summary>
    public int ResponsiveBreakpoint { get; set; } = 600;

    /// <summary>Returns the focus to the input when a dialog closes.</summary>
    public bool RestoreFocus { get; set; } = true;

    /// <summary>Gets whether the list or the dial is open.</summary>
    public bool IsOpen => isOpen.Peek();

    Prop<bool> IDnetInput<TimeOnly?>.ImmediateResponse { get; } = true;

    int IDnetInput<TimeOnly?>.DebounceTime => 300;

    Action<string?>? IDnetInput<TimeOnly?>.OnStopTyping => null;

    // The field's clear button: the core has emptied the value; close the panel, as Dnet.Blazor's ClearInput.
    Action<bool>? IDnetInput<TimeOnly?>.OnClearInput => _ => Cleared();

    bool IDnetInput<TimeOnly?>.EmptyIsDefault => true;

    bool IDnetInput<TimeOnly?>.ChangeCommitsWhenImmediate => false;

    /// <summary>Writes <paramref name="time"/> with <paramref name="format"/> and <paramref name="culture"/>, as <c>TimeOnly.ToString</c>.</summary>
    internal static string FormatTime(TimeOnly time, string format, DnetCulture culture) =>
        culture.FormatDate(DateTime.MinValue.Add(time.ToTimeSpan()), format);

    partial void OnInit()
    {
        if (string.IsNullOrWhiteSpace(Format.Value)) throw new ArgumentException("TimePicker Format cannot be empty.", nameof(Format));
        if (Min is not null && Max is not null && Min > Max) throw new ArgumentException("TimePicker Min cannot be later than Max.", nameof(Min));
        if (TimeOptions is null && (Interval < TimeSpan.FromMinutes(1) || Interval > TimeSpan.FromDays(1)))
            throw new ArgumentOutOfRangeException(nameof(Interval), "TimePicker Interval must be between one minute and one day.");
        if (ResponsiveBreakpoint < 1) throw new ArgumentOutOfRangeException(nameof(ResponsiveBreakpoint));
        localizer = DnetLocalization.Resolve();
        acceptedFormats = new Computed<string[]>(() =>
            new[] { Format.Value }.Concat(Formats ?? Array.Empty<string>())
                .Where(candidate => !string.IsNullOrWhiteSpace(candidate)).Distinct(StringComparer.Ordinal).ToArray());
        overlays = Inject<IOverlayService>();
        formField = Use(DnetFormField.Current);
        themeScope = Use(global::Dnet.NetWasm.Components.Theme.DnetThemeScope.Current);
        core = new DnetInputCore<TimeOnly?>(this) { ElementClass = "mat-input-element dnet-timepicker-input" };
        resolvedOptions = ResolveOptions();

        var events = core.FormEvents;
        if (events is not null) events.OnSufixContentClicked += SuffixClicked;

        new Effect(() =>
        {
            if (Disabled.Value || ReadOnly.Value) DetachMenu();
        });

        // The open panel's accessible name follows the library's language.
        new Effect(() =>
        {
            var label = EffectiveOptionsAriaLabel();
            if (menu?.Config is not { } config || config.AriaLabel == label) return;
            config.AriaLabel = label;
            overlays.RequestConfigurationUpdate(menu.GetOverlayReferenceId());
        });

        OnCleanup(() =>
        {
            if (events is not null) events.OnSufixContentClicked -= SuffixClicked;
            if (menu is not null)
            {
                menu.Close -= OverlayClosed;
                menu.Detach();
                menu = null;
            }
        });
    }

    private bool IsDial => Mode == DnetTimePickerMode.Dial;

    // A format with "h" reads the hour on a 12-hour clock; anything else is 24-hour.
    private bool UsesTwentyFourHourClock => Format.Value.IndexOf('h') < 0;

    private DnetCulture EffectiveCulture => Culture.Value ?? localizer.Culture;

    private string EffectiveOptionsAriaLabel() => OptionsAriaLabel ?? localizer["TimePicker.ChooseTime"];

    private string? ActiveOptionId() => isOpen.Value && activeIndex.Value >= 0
        ? optionIdPrefix + "-" + activeIndex.Value.ToString(CultureInfo.InvariantCulture)
        : null;

    private string[] AcceptedFormats => acceptedFormats.Value;

    string? IDnetInput<TimeOnly?>.FormatValueAsString(TimeOnly? value) =>
        value is { } time ? FormatTime(time, Format.Value, EffectiveCulture) : null;

    bool IDnetInput<TimeOnly?>.TryParseValueFromString(DnetInputCore<TimeOnly?> core, string? value, out TimeOnly? result, out string? validationErrorMessage)
    {
        result = null;
        if (!TryParseTime(value, out var parsed))
        {
            validationErrorMessage = localizer.Format("TimePicker.InvalidTime", Format.Value);
            return false;
        }

        if (Min is { } min && parsed < min)
        {
            validationErrorMessage = localizer.Format("TimePicker.MinimumTime", FormatTime(min, Format.Value, EffectiveCulture));
            return false;
        }

        if (Max is { } max && parsed > max)
        {
            validationErrorMessage = localizer.Format("TimePicker.MaximumTime", FormatTime(max, Format.Value, EffectiveCulture));
            return false;
        }

        result = parsed;
        validationErrorMessage = null;
        return true;
    }

    void IDnetInput<TimeOnly?>.OnNonImmediateInput(DnetInputCore<TimeOnly?> core, string? text)
    {
    }

    void IDnetInput<TimeOnly?>.OnTextAnnounced(DnetInputCore<TimeOnly?> core)
    {
    }

    // NetWasm has no culture data (B-01): the culture's designators are read as AM and PM, then the formats with the
    // invariant culture.
    private bool TryParseTime(string? value, out TimeOnly time)
    {
        var text = value ?? string.Empty;
        var culture = EffectiveCulture;
        if (!string.IsNullOrWhiteSpace(culture.AmDesignator)) text = Replace(text, culture.AmDesignator, "AM");
        if (!string.IsNullOrWhiteSpace(culture.PmDesignator)) text = Replace(text, culture.PmDesignator, "PM");
        return TimeOnly.TryParseExact(text, AcceptedFormats, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out time) ||
               TimeOnly.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out time);
    }

    private static string Replace(string text, string designator, string invariant)
    {
        var index = text.IndexOf(designator, StringComparison.OrdinalIgnoreCase);
        return index < 0 ? text : text.Substring(0, index) + invariant + text.Substring(index + designator.Length);
    }

    private void Typed(DomEvent e)
    {
        if (Disabled.Value || ReadOnly.Value) return;
        core.SetCurrentValueAsString(e.Value);
        core.FormEvents?.RaiseCurrentValue(core.PeekText());
    }

    private void FocusIn()
    {
        if (DateTime.UtcNow < suppressFocusOpenUntilUtc) return;
        Open();
    }

    private void Focused() => core.Focus();

    private void Blurred() => core.Blur();

    private void KeyDown(DomEvent e)
    {
        if (Disabled.Value || ReadOnly.Value) return;
        if (IsDial)
        {
            if (!isOpen.Peek() && e.Key is "ArrowDown" or "ArrowUp" or "Enter") Open();
            return;
        }

        var open = isOpen.Peek();
        switch (e.Key)
        {
            case "ArrowDown":
                if (!open) Open();
                else MoveActive(1);
                break;
            case "ArrowUp":
                if (!open) Open(preferLast: true);
                else MoveActive(-1);
                break;
            case "Home" when open:
                SetActive(0);
                break;
            case "End" when open:
                SetActive(resolvedOptions.Count - 1);
                break;
            case "Enter" when open && activeIndex.Peek() >= 0:
                SelectTime(resolvedOptions[activeIndex.Peek()]);
                break;
            case "Escape" when open:
                DetachMenu();
                break;
        }
    }

    private void Open(bool preferLast = false)
    {
        if (isOpen.Peek() || Disabled.Value || ReadOnly.Value || (!IsDial && resolvedOptions.Count == 0)) return;
        if (IsDial)
        {
            OpenDial();
            return;
        }

        var current = core.PeekValue();
        var selectedIndex = current is { } time ? IndexOf(time) : -1;
        var touch = TouchUi || (Responsive && Viewport().Width <= ResponsiveBreakpoint);
        var format = Format.Value;
        menu = overlays.Attach(_ => new DnetTimePickerPanel
        {
            Options = new(resolvedOptions),
            Selected = new(() => core.CurrentValue),
            ActiveIndex = new(() => activeIndex.Value),
            Format = format,
            Culture = new(() => Culture.Value),
            OptionIdPrefix = optionIdPrefix,
            OptionsAriaLabel = OptionsAriaLabel,
            TouchUi = touch,
            CancelLabel = CancelLabel,
            Cancel = () => DetachMenu(),
            OptionSelected = SelectTime,
        }.Render(), CreateOverlayConfig(touch));
        menu.Close += OverlayClosed;
        Scheduler.Batch(() =>
        {
            activeIndex.Value = selectedIndex >= 0 ? selectedIndex : preferLast ? resolvedOptions.Count - 1 : 0;
            isOpen.Value = true;
            listboxId.Value = "cdk-overlay-pane-" + menu.GetOverlayReferenceId().ToString(CultureInfo.InvariantCulture);
        });
    }

    private void OpenDial()
    {
        var value = core.PeekValue();
        var use24Hour = UsesTwentyFourHourClock;
        menu = overlays.Attach(_ => new DnetTimePickerDial
        {
            Value = value,
            Use24Hour = use24Hour,
            Min = Min,
            Max = Max,
            Culture = new(() => Culture.Value),
            Title = OptionsAriaLabel,
            CancelLabel = CancelLabel,
            Cancel = () => DetachMenu(),
            Confirm = SelectTime,
        }.Render(), CreateDialOverlayConfig());
        menu.Close += OverlayClosed;
        Scheduler.Batch(() => isOpen.Value = true);
    }

    private string JoinPanelClass(params string?[] classes) => string.Join(" ", classes.Append(PanelClass).Where(value => !string.IsNullOrWhiteSpace(value)));

    // The dial is a modal dialog, centred at every width, with the backdrop dimming the page behind it.
    private OverlayConfig CreateDialOverlayConfig() => new()
    {
        HasBackdrop = true,
        CloseOnEscape = true,
        ScrollStrategy = OverlayScrollStrategy.Block,
        Role = "dialog",
        AriaModal = true,
        AriaLabel = EffectiveOptionsAriaLabel(),
        Direction = "ltr",
        TrapFocus = true,
        RestoreFocus = RestoreFocus,
        InitialFocusSelector = ".dnet-timepicker-dial-face",
        PositionStrategy = PositionStrategy.Global,
        GlobalPositionStrategy = new GlobalPositionStrategyBuilder().CenterHorizontally("0").CenterVertically("0"),
        Width = "min(100% - 24px, 328px)",
        MaxHeight = "calc(100dvh - 24px)",
        PanelClass = JoinPanelClass("dnet-timepicker-overlay", "dnet-timepicker-overlay-dial"),
        PanelStyle = string.IsNullOrWhiteSpace(PanelStyle) ? null : PanelStyle,
        ThemeScope = themeScope?.Invoke(),
    };

    private OverlayConfig CreateOverlayConfig(bool touch)
    {
        var panelClass = JoinPanelClass("dnet-timepicker-overlay", touch ? "dnet-timepicker-overlay-touch" : null);
        var panelStyle = string.IsNullOrWhiteSpace(PanelStyle) ? null : PanelStyle;
        if (touch)
        {
            return new OverlayConfig
            {
                HasBackdrop = true,
                CloseOnEscape = true,
                ScrollStrategy = OverlayScrollStrategy.Block,
                Role = "dialog",
                AriaModal = true,
                AriaLabel = EffectiveOptionsAriaLabel(),
                Direction = "ltr",
                TrapFocus = true,
                RestoreFocus = RestoreFocus,
                InitialFocusSelector = ".dnet-timepicker-option-active, .dnet-timepicker-option-selected, .dnet-timepicker-option",
                PositionStrategy = PositionStrategy.Global,
                GlobalPositionStrategy = new GlobalPositionStrategyBuilder().CenterHorizontally("0").CenterVertically("0"),
                Width = "min(100% - 24px, 360px)",
                MaxHeight = "calc(100dvh - 24px)",
                PanelClass = panelClass,
                PanelStyle = panelStyle,
                ComponentType = global::Dnet.NetWasm.ComponentType.TimePicker, ThemeScope = themeScope?.Invoke(),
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
            Role = "listbox",
            AriaLabel = EffectiveOptionsAriaLabel(),
            Direction = "ltr",
            RestoreFocus = RestoreFocus,
            PositionStrategy = PositionStrategy.FlexibleConnectedTo,
            FlexibleConnectedPositionStrategyBuilder = new FlexibleConnectedPositionStrategyBuilder()
                .WithLockedPosition().WithViewportMargin(8).SetOrigin(formField?.ControlContainer ?? inputElement)
                .WithFlexibleDimensions(false).WithPositions(positions),
            Width = "var(--dnet-timepicker-panel-width, 280px)",
            MaxHeight = "min(320px, calc(100vh - 16px))",
            PanelClass = panelClass,
            PanelStyle = panelStyle,
            ComponentType = global::Dnet.NetWasm.ComponentType.TimePicker, ThemeScope = themeScope?.Invoke(),
        };
    }

    private void SelectTime(TimeOnly time)
    {
        Scheduler.Batch(() =>
        {
            core.SetCurrentValueFromComponent(time);
            activeIndex.Value = IndexOf(time);
            core.FormEvents?.RaiseFocus(true);
            core.FormEvents?.RaiseCurrentValue(core.PeekText());
        });
        DetachMenu(CloseReason.Ok);
    }

    private void Cleared()
    {
        Scheduler.Batch(() =>
        {
            activeIndex.Value = -1;
            core.FormEvents?.RaiseFocus(false);
        });
        DetachMenu();
    }

    private void SuffixClicked()
    {
        if (Disabled.Value || ReadOnly.Value) return;
        Scheduler.Batch(() =>
        {
            if (isOpen.Peek()) DetachMenu();
            else Open();
        });
    }

    private void MoveActive(int delta)
    {
        if (resolvedOptions.Count == 0) return;
        var next = activeIndex.Peek() + delta;
        if (next < 0) next = resolvedOptions.Count - 1;
        else if (next >= resolvedOptions.Count) next = 0;
        SetActive(next);
    }

    private void SetActive(int index)
    {
        if (index < 0 || index >= resolvedOptions.Count) return;
        activeIndex.Value = index;
        menu?.RequestPositionUpdate();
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
            listboxId.Value = null;
        });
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
            listboxId.Value = null;
        });
        reference.Detach(reason);
    }

    private void SuppressFocusReopen() => suppressFocusOpenUntilUtc = DateTime.UtcNow.AddMilliseconds(300);

    private IReadOnlyList<TimeOnly> ResolveOptions()
    {
        IEnumerable<TimeOnly> options;
        if (TimeOptions is not null)
        {
            options = TimeOptions;
        }
        else
        {
            var start = Min ?? TimeOnly.MinValue;
            var end = Max ?? new TimeOnly(23, 59, 59);
            var step = Interval.Ticks;
            var generated = new List<TimeOnly>();
            for (var ticks = start.Ticks; ticks <= end.Ticks; ticks += step)
            {
                generated.Add(new TimeOnly(ticks));
                if (long.MaxValue - ticks < step) break;
            }

            options = generated;
        }

        return options.Where(option => Min is null || option >= Min).Where(option => Max is null || option <= Max)
            .Distinct().OrderBy(option => option).ToArray();
    }

    private int IndexOf(TimeOnly time)
    {
        for (var index = 0; index < resolvedOptions.Count; index++)
        {
            if (resolvedOptions[index] == time) return index;
        }

        return -1;
    }
}
