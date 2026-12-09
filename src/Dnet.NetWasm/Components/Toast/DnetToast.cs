using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Dnet.NetWasm.Components.Overlay;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Services;
using Dnet.NetWasm.Components.Toast.Infrastructure.Enums;
using Dnet.NetWasm.Components.Toast.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Toast.Infrastructure.Models;
using Dnet.NetWasm.Infrastructure;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Toast;

/// <summary>
/// One toast: severity icon, title, message or custom content, up to two actions, a close button and a
/// progress bar; the countdown pauses on hover and focus and Escape closes it. Port of <c>DnetToast</c>.
/// </summary>
public sealed partial class DnetToast
{
    /// <summary>Translates title, text and action labels.</summary>
    public Func<string, string>? TextLocalizer { get; set; }
    /// <summary>Custom message content.</summary>
    public Slot? ContentChild { get; set; }
    /// <summary>The title.</summary>
    public string? Title { get; set; }
    /// <summary>The message.</summary>
    public string? Text { get; set; }
    /// <summary>The severity.</summary>
    public ToastType ToastType { get; set; } = ToastType.Information;
    /// <summary>The icon class.</summary>
    public string? TypeIconClass { get; set; }
    /// <summary>The icon class (legacy name).</summary>
    public string? ToastTypeIconClass { get; set; }
    /// <summary>The close icon class.</summary>
    public string? CloseIconClass { get; set; }
    /// <summary>An accent colour.</summary>
    public string? ToastTypeColor { get; set; }
    /// <summary>Extra classes.</summary>
    public string? ToastClass { get; set; }
    /// <summary>Seconds before closing.</summary>
    public int ExcutionTime { get; set; }
    /// <summary>Marks the toast with <c>data-show-execution-time</c>.</summary>
    public bool ShowExcutionTime { get; set; }
    /// <summary>Milliseconds before closing.</summary>
    public int? DurationMilliseconds { get; set; }
    /// <summary>Up to two actions.</summary>
    public IReadOnlyList<ToastAction>? Actions { get; set; }
    /// <summary>Text overrides.</summary>
    public ToastStrings? Strings { get; set; }
    /// <summary>Called after the closing animation; without it the toast closes its overlay.</summary>
    public Action? Dismissed { get; set; }

    private readonly Signal<string> state = new("open");
    private readonly Stopwatch stopwatch = new();
    private readonly List<ToastAction> actions = new();
    private DnetLocalizer localizer = null!;
    private ToastStrings? registeredStrings;
    private OverlayReference? reference;
    private IToastService? toastService;
    private bool dismissed;
    private bool alive = true;
    private bool hovered;
    private bool focused;
    private CancellationTokenSource? countdown;
    private CancellationTokenSource? fallback;
    private int? duration;
    private TimeSpan remaining;
    private bool standalone;
    private bool assertive;
    private bool compact;
    private string typeIcon = null!;
    private string closeIcon = null!;
    private string? style;

    partial void OnInit()
    {
        localizer = DnetLocalization.Resolve();
        TryInject(out registeredStrings);
        reference = Use(DnetOverlay.CurrentReference);
        toastService = TryInject<IToastService>(out var ts) ? ts : null;

        if (Actions is not null) foreach (var a in Actions) if (actions.Count < 2 && !string.IsNullOrWhiteSpace(a.Label)) actions.Add(a);
        duration = DurationMilliseconds is > 0 ? DurationMilliseconds : ExcutionTime > 0 ? checked(ExcutionTime * 1000) : null;
        remaining = TimeSpan.FromMilliseconds(duration ?? 0);
        standalone = Dismissed is null;
        assertive = ToastType is ToastType.Warning or ToastType.Danger;
        compact = string.IsNullOrWhiteSpace(Text) && ContentChild is null && actions.Count == 0;
        typeIcon = !string.IsNullOrWhiteSpace(TypeIconClass) ? TypeIconClass!
            : !string.IsNullOrWhiteSpace(ToastTypeIconClass) ? ToastTypeIconClass!
            : ToastType switch
            {
                ToastType.Success => "dnet-toast-success-icon",
                ToastType.Warning => "dnet-toast-warning-icon",
                ToastType.Danger => "dnet-toast-danger-icon",
                _ => "dnet-toast-info-icon",
            };
        closeIcon = !string.IsNullOrWhiteSpace(CloseIconClass) ? CloseIconClass! : "dnet-toast-close-icon";
        var styles = new List<string>();
        if (duration is { } d) styles.Add("--_duration:" + d.ToString(System.Globalization.CultureInfo.InvariantCulture) + "ms");
        if (!string.IsNullOrWhiteSpace(ToastTypeColor)) styles.Add("--_accent:" + ToastTypeColor);
        style = styles.Count > 0 ? string.Join(";", styles) : null;

        OnMount(StartCountdown);
        OnCleanup(() =>
        {
            alive = false;
            CancelCountdown();
            CancelFallback();
        });
    }

    private string Localize(string value) => TextLocalizer?.Invoke(value) ?? value;

    private string ToastCssClass() => DnetClasses.Join("dnet-toast dnet-toast-container", string.IsNullOrWhiteSpace(ToastClass) ? null : ToastClass);

    private string Severity() => ToastType switch
    {
        ToastType.Success => "success",
        ToastType.Warning => "warning",
        ToastType.Danger => "error",
        _ => "info",
    };

    private void CancelCountdown()
    {
        countdown?.Cancel();
        countdown?.Dispose();
        countdown = null;
    }

    private void CancelFallback()
    {
        fallback?.Cancel();
        fallback?.Dispose();
        fallback = null;
    }

    private void Complete()
    {
        if (dismissed) return;
        dismissed = true;
        CancelFallback();
        if (Dismissed is { } done) done();
        else if (reference is not null) toastService?.Close(new OverlayResult { OverlayReferenceId = reference.GetOverlayReferenceId() });
    }

    private async void BeginClosing()
    {
        if (!alive || state.Peek() == "closing" || dismissed) return;
        Scheduler.Batch(() => state.Value = "closing");
        CancelCountdown();
        CancelFallback();
        var cts = new CancellationTokenSource();
        fallback = cts;
        try
        {
            await Task.Delay(300, cts.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        finally
        {
            if (ReferenceEquals(fallback, cts)) fallback = null;
            cts.Dispose();
        }

        if (alive) Scheduler.Batch(Complete);
    }

    private async void StartCountdown()
    {
        if (!alive || duration is not > 0 || remaining <= TimeSpan.Zero || state.Peek() == "closing" || dismissed) return;
        CancelCountdown();
        var cts = new CancellationTokenSource();
        countdown = cts;
        stopwatch.Restart();
        try
        {
            await Task.Delay(remaining, cts.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        finally
        {
            if (ReferenceEquals(countdown, cts)) countdown = null;
            cts.Dispose();
        }

        if (alive) BeginClosing();
    }

    private void Pause()
    {
        if (countdown is null) return;
        var elapsed = stopwatch.Elapsed;
        remaining = elapsed >= remaining ? TimeSpan.Zero : remaining - elapsed;
        CancelCountdown();
    }

    private void ResumeIfNeeded()
    {
        if (!hovered && !focused) StartCountdown();
    }

    private void MouseEnter()
    {
        hovered = true;
        Pause();
    }

    private void MouseLeave()
    {
        hovered = false;
        ResumeIfNeeded();
    }

    private void FocusIn()
    {
        focused = true;
        Pause();
    }

    private void FocusOut()
    {
        focused = false;
        ResumeIfNeeded();
    }

    private void KeyDown(DomEvent e)
    {
        if (e.Key == "Escape") BeginClosing();
    }

    private async void RunAction(ToastAction action)
    {
        try
        {
            if (action.OnClick is not null) await action.OnClick();
            if (alive) BeginClosing();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"DnetToast.RunAction: {ex}");
        }
    }
}
