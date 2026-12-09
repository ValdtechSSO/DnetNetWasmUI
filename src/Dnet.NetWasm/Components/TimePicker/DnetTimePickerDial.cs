using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Dnet.NetWasm.Infrastructure;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.TimePicker;

/// <summary>
/// The clock face a <see cref="DnetTimePicker"/> in <see cref="DnetTimePickerMode.Dial"/> opens: the hours, then the minutes,
/// with the minutes between the five-minute marks reached through an arc outside the dial. Port of Dnet.Blazor's
/// <c>DnetTimePickerDial</c> (net10.0 build only: it uses <see cref="TimeOnly"/>, ADR-0011).
/// </summary>
/// <remarks>
/// <see cref="Value"/>, <see cref="Min"/> and <see cref="Max"/> are read once, when the dial is built, as Dnet.Blazor reads them
/// the first time its parameters are set. The marks are reused by position when the view changes, as Blazor's diff reuses them.
/// </remarks>
public sealed partial class DnetTimePickerDial
{
    // The geometry of the clock, in pixels on the 320px stage: the dial is 240px across with room for the arc around it.
    private const double Center = 160;
    private const double OuterRadius = 96;
    private const double InnerRadius = 60;
    private const double DotRadius = 112;
    private const double ArcInnerRadius = 124;
    private const double ArcOuterRadius = 156;
    private const double ArcMiddleRadius = (ArcInnerRadius + ArcOuterRadius) / 2;
    private const double ArcStep = 13;

    private const string ButtonSizeStyle =
        "--dnet-btn-height:var(--dnet-timepicker-button-height, inherit);" +
        "--dnet-btn-padding:var(--dnet-timepicker-button-padding, inherit);" +
        "--dnet-btn-icon-gap:var(--dnet-timepicker-button-icon-gap, inherit);";

    private static readonly int[] AllDotMinutes = Enumerable.Range(1, 59).Where(minute => minute % 5 != 0).ToArray();
    private static readonly int[] NoMinutes = [];
    private static readonly int[] Positions12 = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11];
    private static readonly int[] Positions24 = Enumerable.Range(0, 24).ToArray();
    private static readonly int[][] CachedArcMinutes = Enumerable.Range(0, 12).Select(r => Enumerable.Range(r * 5 + 1, 4).ToArray()).ToArray();

    private readonly Signal<bool> hoursView = new(true);
    private readonly Signal<int> hour = new(0);
    private readonly Signal<int> minute = new(0);
    private readonly Signal<int?> arcRange = new(null);
    private readonly Signal<double> handAngle = new(0);
    private DnetLocalizer localizer = null!;
    private Computed<Mark[]> marks = null!;
    private Computed<IReadOnlyList<int>> markPositions = null!;
    private Selector<int> isSelectedMarkValue = null!;
    private Selector<int> isActiveArcRange = null!;
    private Selector<int> isSelectedMinute = null!;

    private enum Ring
    {
        Outer,
        Inner,
    }

    private readonly record struct Mark(string Label, int Value, double Angle, double Radius, Ring Ring);

    /// <summary>The time the dial starts from.</summary>
    public TimeOnly? Value { get; set; }

    /// <summary>Shows 24 hours on two rings instead of 12 with AM and PM.</summary>
    public bool Use24Hour { get; set; } = true;

    /// <summary>The earliest time that can be chosen.</summary>
    public TimeOnly? Min { get; set; }

    /// <summary>The latest time that can be chosen.</summary>
    public TimeOnly? Max { get; set; }

    /// <summary>The culture of the AM and PM designators; defaults to the library's language.</summary>
    public Prop<DnetCulture?> Culture { get; set; } = (DnetCulture?)null;

    /// <summary>The dialog title. Defaults to the localized "Choose time".</summary>
    public string? Title { get; set; }

    /// <summary>The Cancel label. Defaults to the localized "Cancel".</summary>
    public string? CancelLabel { get; set; }

    /// <summary>The OK label. Defaults to the localized "OK".</summary>
    public string? OkLabel { get; set; }

    /// <summary>Raised when the user cancels the dialog.</summary>
    public Action? Cancel { get; set; }

    /// <summary>Raised with the chosen time when the user confirms it.</summary>
    public Action<TimeOnly>? Confirm { get; set; }

    partial void OnInit()
    {
        localizer = DnetLocalization.Resolve();
        var start = Value ?? Min ?? new TimeOnly(0, 0);
        hour.Value = start.Hour;
        minute.Value = start.Minute;
        marks = new Computed<Mark[]>(BuildMarks);
        markPositions = new Computed<IReadOnlyList<int>>(() => marks.Value.Length == 24 ? Positions24 : Positions12);
        isSelectedMarkValue = new Selector<int>(new Computed<int>(() => hoursView.Value ? hour.Value : minute.Value));
        isActiveArcRange = new Selector<int>(new Computed<int>(() => arcRange.Value ?? -1));
        isSelectedMinute = new Selector<int>(minute);
        handAngle.Value = TargetAngle();
    }

    private string EffectiveTitle() => Title ?? localizer["TimePicker.ChooseTime"];

    private string EffectiveCancelLabel() => CancelLabel ?? localizer["Common.Cancel"];

    private string EffectiveOkLabel() => OkLabel ?? localizer["Common.Ok"];

    private DnetCulture EffectiveCulture() => Culture.Value ?? localizer.Culture;

    private string AmText() => Designator(EffectiveCulture().AmDesignator, "AM");

    private string PmText() => Designator(EffectiveCulture().PmDesignator, "PM");

    private bool IsHoursView() => hoursView.Value;

    private bool IsPm() => hour.Value >= 12;

    private int DisplayHour() => Use24Hour ? hour.Value : (hour.Value % 12 == 0 ? 12 : hour.Value % 12);

    private string HourText() => Two(DisplayHour());

    private string MinuteText() => Two(minute.Value);

    private int MinMinutes => Min is { } min ? min.Hour * 60 + min.Minute : 0;

    private int MaxMinutes => Max is { } max ? max.Hour * 60 + max.Minute : 24 * 60 - 1;

    private bool IsWithinRange() => IsTimeEnabled(hour.Value * 60 + minute.Value);

    private int ValueMin() => !hoursView.Value ? 0 : Use24Hour ? 0 : 1;

    private int ValueMax() => !hoursView.Value ? 59 : Use24Hour ? 23 : 12;

    private int ValueNow() => !hoursView.Value ? minute.Value : DisplayHour();

    // The marks of the current view, as Dnet.Blazor's Marks: twelve minutes, twelve hours, or twenty-four on two rings.
    private Mark[] BuildMarks()
    {
        if (!hoursView.Value)
        {
            var minuteMarks = new Mark[12];
            for (var i = 0; i < 12; i++)
                minuteMarks[i] = new Mark(Two(i * 5), i * 5, i * 30, OuterRadius, Ring.Outer);
            return minuteMarks;
        }

        var pm = !Use24Hour && IsPm();
        var count = Use24Hour ? 24 : 12;
        var result = new Mark[count];
        for (var label = 1; label <= 12; label++)
        {
            var value = Use24Hour ? label : label % 12 + (pm ? 12 : 0);
            result[label - 1] = new Mark(label.ToString(CultureInfo.InvariantCulture), value, label % 12 * 30, OuterRadius, Ring.Outer);
        }

        if (Use24Hour)
        {
            for (var offset = 0; offset < 12; offset++)
            {
                var value = offset == 0 ? 0 : offset + 12;
                result[12 + offset] = new Mark(offset == 0 ? "00" : value.ToString(CultureInfo.InvariantCulture), value, offset * 30, InnerRadius, Ring.Inner);
            }
        }

        return result;
    }

    private Mark[] Marks() => marks.Value;

    private IReadOnlyList<int> MarkPositions() => markPositions.Value;

    private Mark MarkAt(int index)
    {
        var current = marks.Value;
        return index < current.Length ? current[index] : current[current.Length - 1];
    }

    private string MarkLabel(int index) => MarkAt(index).Label;

    private string MarkStyle(int index)
    {
        var mark = MarkAt(index);
        return PointStyle(mark.Radius, mark.Angle);
    }

    private IReadOnlyList<int> DotMinutes() => hoursView.Value ? NoMinutes : AllDotMinutes;

    private IReadOnlyList<int> ArcRanges() => !hoursView.Value && arcRange.Value is int range ? [range] : NoMinutes;

    private static IReadOnlyList<int> ArcMinutes(int range) =>
        (uint)range < (uint)CachedArcMinutes.Length ? CachedArcMinutes[range] : Enumerable.Range(range * 5 + 1, 4).ToArray();

    private bool IsTimeEnabled(int minutesOfDay) => minutesOfDay >= MinMinutes && minutesOfDay <= MaxMinutes;

    private bool IsHourEnabled(int value) => value * 60 + 59 >= MinMinutes && value * 60 <= MaxMinutes;

    private bool IsMinuteEnabled(int value) => IsTimeEnabled(hour.Value * 60 + value);

    private bool IsRangeEnabled(int range)
    {
        var start = range * 5 + 1;
        for (var i = 0; i < 4; i++)
            if (IsMinuteEnabled(start + i)) return true;
        return false;
    }

    private bool IsMarkEnabled(Mark mark) => hoursView.Value ? IsHourEnabled(mark.Value) : IsMinuteEnabled(mark.Value);

    private bool IsMarkSelected(Mark mark) => isSelectedMarkValue.Is(mark.Value);

    private void ShowHours() => ShowView(true);

    private void ShowMinutes() => ShowView(false);

    private void ShowView(bool hours) => Scheduler.Batch(() =>
    {
        hoursView.Value = hours;
        arcRange.Value = !hours && minute.Peek() % 5 != 0 ? minute.Peek() / 5 : null;
        MoveHand();
    });

    private void SelectMark(int index)
    {
        var mark = MarkAt(index);
        if (!IsMarkEnabled(mark)) return;
        if (hoursView.Peek())
        {
            Scheduler.Batch(() =>
            {
                hour.Value = mark.Value;
                ShowView(false);
            });
            return;
        }

        SelectMinute(mark.Value, keepArc: false);
    }

    private void SelectMinute(int value, bool keepArc)
    {
        if (!IsMinuteEnabled(value)) return;
        Scheduler.Batch(() =>
        {
            minute.Value = value;
            if (!keepArc) arcRange.Value = null;
            MoveHand();
        });
    }

    private void OpenArc(int range)
    {
        if (IsRangeEnabled(range)) arcRange.Value = range;
    }

    private void SetAm() => SetPeriod(false);

    private void SetPm() => SetPeriod(true);

    private void SetPeriod(bool pm)
    {
        if (pm == IsPm()) return;
        Scheduler.Batch(() =>
        {
            hour.Value = pm ? hour.Peek() + 12 : hour.Peek() - 12;
            MoveHand();
        });
    }

    private void DialKeyDown(DomEvent e) => Scheduler.Batch(() =>
    {
        if (hoursView.Peek())
        {
            var pmBase = IsPm() ? 12 : 0;
            switch (e.Key)
            {
                case "ArrowUp" or "ArrowRight":
                    StepHour(1);
                    break;
                case "ArrowDown" or "ArrowLeft":
                    StepHour(-1);
                    break;
                case "Home":
                    StepHourTo(Use24Hour ? 0 : pmBase + 1, 1);
                    break;
                case "End":
                    StepHourTo(Use24Hour ? 23 : pmBase, -1);
                    break;
                case "Enter" or " ":
                    ShowView(false);
                    break;
            }

            return;
        }

        switch (e.Key)
        {
            case "ArrowUp" or "ArrowRight":
                StepMinute(1);
                break;
            case "ArrowDown" or "ArrowLeft":
                StepMinute(-1);
                break;
            case "PageUp":
                StepMinute(5);
                break;
            case "PageDown":
                StepMinute(-5);
                break;
            case "Home":
                StepMinuteTo(0, 1);
                break;
            case "End":
                StepMinuteTo(59, -1);
                break;
        }
    });

    // In 12-hour mode the arrows go round the twelve hours of the period shown.
    private void StepHour(int delta)
    {
        var count = Use24Hour ? 24 : 12;
        var baseHour = Use24Hour ? 0 : (IsPm() ? 12 : 0);
        var position = hour.Peek() - baseHour;
        for (var step = 1; step <= count; step++)
        {
            var candidate = baseHour + ((position + delta * step) % count + count) % count;
            if (!IsHourEnabled(candidate)) continue;
            hour.Value = candidate;
            MoveHand();
            return;
        }
    }

    private void StepHourTo(int target, int direction)
    {
        var count = Use24Hour ? 24 : 12;
        var baseHour = Use24Hour ? 0 : (IsPm() ? 12 : 0);
        for (var step = 0; step < count; step++)
        {
            var candidate = baseHour + ((target - baseHour + direction * step) % count + count) % count;
            if (!IsHourEnabled(candidate)) continue;
            hour.Value = candidate;
            MoveHand();
            return;
        }
    }

    private void StepMinute(int delta)
    {
        for (var step = 1; step <= 60; step++)
        {
            var candidate = ((minute.Peek() + delta * step) % 60 + 60) % 60;
            if (!IsMinuteEnabled(candidate)) continue;
            FollowMinute(candidate);
            return;
        }
    }

    private void StepMinuteTo(int target, int direction)
    {
        for (var step = 0; step < 60; step++)
        {
            var candidate = ((target + direction * step) % 60 + 60) % 60;
            if (!IsMinuteEnabled(candidate)) continue;
            FollowMinute(candidate);
            return;
        }
    }

    // From the keyboard the arc follows the minute, so the value is always in view.
    private void FollowMinute(int value)
    {
        minute.Value = value;
        arcRange.Value = value % 5 != 0 ? value / 5 : null;
        MoveHand();
    }

    private void CancelPressed() => Cancel?.Invoke();

    private void ConfirmPressed()
    {
        if (IsWithinRange()) Confirm?.Invoke(new TimeOnly(hour.Peek(), minute.Peek()));
    }

    // The hand turns the short way round, so it never spins back across the dial.
    private void MoveHand()
    {
        var target = TargetAngle();
        var current = (handAngle.Peek() % 360 + 360) % 360;
        var delta = ((target - current) % 360 + 540) % 360 - 180;
        handAngle.Value = handAngle.Peek() + delta;
    }

    private double TargetAngle() => hoursView.Peek() ? hour.Peek() % 12 * 30 : minute.Peek() * 6;

    private double HandLength() => hoursView.Value
        ? (Use24Hour && (hour.Value == 0 || hour.Value > 12) ? InnerRadius : OuterRadius)
        : minute.Value % 5 == 0 ? OuterRadius : DotRadius;

    private string HandStyle() => "transform:rotate(" + Number(handAngle.Value) + "deg)";

    private string HandLineStyle() => "height:" + Number(HandLength()) + "px";

    private string SelectorStyle() => "top:" + Number(-HandLength()) + "px";

    private string SelectorClass()
    {
        var size = !hoursView.Value && minute.Value % 5 != 0
            ? "dnet-timepicker-dial-selector-dot"
            : HandLength() == InnerRadius ? "dnet-timepicker-dial-selector-inner" : null;
        return size is null ? "dnet-timepicker-dial-selector" : "dnet-timepicker-dial-selector " + size;
    }

    private static string PointStyle(double radius, double angle)
    {
        var radians = angle * Math.PI / 180;
        return "left:" + Number(Center + radius * Math.Sin(radians)) + "px;top:" + Number(Center - radius * Math.Cos(radians)) + "px";
    }

    private static double ArcAngle(int range, int index) => (range * 5 + 2.5) * 6 + (index - 1.5) * ArcStep;

    // The arc is a band with round ends that follows the dial 4px outside it, only as long as its four minutes need.
    private static string ArcClipStyle(int range)
    {
        var start = ArcAngle(range, 0);
        var end = ArcAngle(range, 3);
        var cap = (ArcOuterRadius - ArcInnerRadius) / 2;
        return "clip-path:path('" +
               "M " + Point(ArcOuterRadius, start) + " " +
               "A " + Number(ArcOuterRadius) + " " + Number(ArcOuterRadius) + " 0 0 1 " + Point(ArcOuterRadius, end) + " " +
               "A " + Number(cap) + " " + Number(cap) + " 0 0 1 " + Point(ArcInnerRadius, end) + " " +
               "A " + Number(ArcInnerRadius) + " " + Number(ArcInnerRadius) + " 0 0 0 " + Point(ArcInnerRadius, start) + " " +
               "A " + Number(cap) + " " + Number(cap) + " 0 0 1 " + Point(ArcOuterRadius, start) + " Z')";
    }

    private static string Point(double radius, double angle)
    {
        var radians = angle * Math.PI / 180;
        return Number(Center + radius * Math.Sin(radians)) + " " + Number(Center - radius * Math.Cos(radians));
    }

    private static string Number(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    private static string Two(int value) => value.ToString("00", CultureInfo.InvariantCulture);

    private static string Designator(string value, string fallback) => string.IsNullOrWhiteSpace(value) ? fallback : value;

    private static string FieldClass(bool selected) => selected
        ? "dnet-timepicker-dial-field dnet-timepicker-dial-field-selected"
        : "dnet-timepicker-dial-field";

    private static string PeriodClass(bool selected) => selected
        ? "dnet-timepicker-dial-period-option dnet-timepicker-dial-period-option-selected"
        : "dnet-timepicker-dial-period-option";

    private string MarkClass(int index)
    {
        var mark = MarkAt(index);
        return DnetClasses.Join("dnet-timepicker-dial-number",
            DnetClasses.When(mark.Ring == Ring.Inner, "dnet-timepicker-dial-number-inner"),
            DnetClasses.When(IsMarkSelected(mark), "dnet-timepicker-dial-number-selected"),
            DnetClasses.When(!IsMarkEnabled(mark), "dnet-timepicker-dial-number-disabled"));
    }

    private string DotClass(int value)
    {
        var range = value / 5;
        return DnetClasses.Join("dnet-timepicker-dial-dot",
            DnetClasses.When(isActiveArcRange.Is(range), "dnet-timepicker-dial-dot-active"),
            DnetClasses.When(!IsRangeEnabled(range), "dnet-timepicker-dial-dot-disabled"));
    }

    private string ArcNumberClass(int value) => DnetClasses.Join("dnet-timepicker-dial-arc-number",
        DnetClasses.When(isSelectedMinute.Is(value), "dnet-timepicker-dial-arc-number-selected"),
        DnetClasses.When(!IsMinuteEnabled(value), "dnet-timepicker-dial-arc-number-disabled"));
}
