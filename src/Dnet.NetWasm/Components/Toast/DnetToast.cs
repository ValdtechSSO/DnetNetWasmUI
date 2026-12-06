using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Dnet.NetWasm.Components.Button;
using Dnet.NetWasm.Components.Overlay;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Services;
using Dnet.NetWasm.Components.Toast.Infrastructure.Enums;
using Dnet.NetWasm.Components.Toast.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Toast.Infrastructure.Models;
using Dnet.NetWasm.Components.Toast.Infrastructure.Services;
using Dnet.NetWasm.Infrastructure;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using NetWasm.UI.Dom;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Toast;

/// <summary>A stack of toasts in one overlay, split into a polite and an assertive live region. Port of <c>DnetToastStack</c>.</summary>
public sealed class DnetToastStack : Component
{
    internal ToastService Service { get; set; } = null!;
    internal ToastStackState State { get; set; } = null!;
    internal OverlayReference? Reference { get; set; }

    /// <summary>The stack width in px.</summary>
    public int Width { get; set; } = 392;

    /// <inheritdoc />
    protected override Node Build()
    {
        var state = State;
        var polite = new Computed<IReadOnlyList<ToastEntry>>(() => Filter(state.Visible.Value, true));
        var assertive = new Computed<IReadOnlyList<ToastEntry>>(() => Filter(state.Visible.Value, false));
        Node Render(ToastEntry entry) => new DnetToast
        {
            Title = entry.Title, Text = entry.Text, TextLocalizer = entry.TextLocalizer, ToastType = entry.ToastType,
            TypeIconClass = entry.TypeIconClass, CloseIconClass = entry.CloseIconClass, ToastTypeColor = entry.ToastTypeColor,
            ToastClass = entry.ToastClass, DurationMilliseconds = entry.DurationMilliseconds, Actions = entry.Actions, Strings = entry.Strings,
            ContentChild = entry.Content is { } content && Reference is { } reference ? new Slot(() => content(reference)) : null,
            Dismissed = () => Service.CompleteClose(state, entry.Id),
        }.Render();

        return Div(Class("dnet-toast-stack"), Attr("data-position", PositionName(state.Position)),
            Width > 0 ? Attr("style", "--dnet-toast-width:" + Width.ToString(System.Globalization.CultureInfo.InvariantCulture) + "px") : Spread(),
            Div(Class("dnet-toast-region"), Attr("role", "status"), Attr("aria-live", "polite"), Each(polite, e => e.Id, Render)),
            Div(Class("dnet-toast-region"), Attr("role", "alert"), Attr("aria-live", "assertive"), Each(assertive, e => e.Id, Render)));
    }

    private static IReadOnlyList<ToastEntry> Filter(IReadOnlyList<ToastEntry> entries, bool polite)
    {
        var list = new List<ToastEntry>();
        foreach (var e in entries) if ((e.ToastType is ToastType.Information or ToastType.Success) == polite) list.Add(e);
        return list;
    }

    internal static string PositionName(ToastPostion position) => position switch
    {
        ToastPostion.TopRight => "top-end",
        ToastPostion.TopCenter => "top-center",
        ToastPostion.TopLeft => "top-start",
        ToastPostion.BottomCenter => "bottom-center",
        ToastPostion.BottomLeft => "bottom-start",
        ToastPostion.LeftCenter => "left-center",
        ToastPostion.RightCenter => "right-center",
        _ => "bottom-end",
    };
}

/// <summary>
/// One toast: severity icon, title, message or custom content, up to two actions, a close button and a
/// progress bar; the countdown pauses on hover and focus and Escape closes it. Port of <c>DnetToast</c>.
/// </summary>
public sealed class DnetToast : Component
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

    /// <inheritdoc />
    protected override Node Build()
    {
        var localizer = DnetLocalization.Resolve();
        TryInject<ToastStrings>(out var registeredStrings);
        var reference = Use(DnetOverlay.CurrentReference);
        var toastService = TryInject<IToastService>(out var ts) ? ts : null;
        var state = new Signal<string>("open");
        var dismissed = false;
        var alive = true;
        var hovered = false;
        var focused = false;
        var stopwatch = new Stopwatch();
        CancellationTokenSource? countdown = null;
        CancellationTokenSource? fallback = null;
        string Localize(string value) => TextLocalizer?.Invoke(value) ?? value;

        var actions = new List<ToastAction>();
        if (Actions is not null) foreach (var a in Actions) if (actions.Count < 2 && !string.IsNullOrWhiteSpace(a.Label)) actions.Add(a);
        var hasActions = actions.Count > 0;
        int? duration = DurationMilliseconds is > 0 ? DurationMilliseconds : ExcutionTime > 0 ? checked(ExcutionTime * 1000) : null;
        var remaining = TimeSpan.FromMilliseconds(duration ?? 0);
        var standalone = Dismissed is null;
        var assertive = ToastType is ToastType.Warning or ToastType.Danger;
        var compact = string.IsNullOrWhiteSpace(Text) && ContentChild is null && !hasActions;
        var typeIcon = !string.IsNullOrWhiteSpace(TypeIconClass) ? TypeIconClass
            : !string.IsNullOrWhiteSpace(ToastTypeIconClass) ? ToastTypeIconClass
            : ToastType switch
            {
                ToastType.Success => "dnet-toast-success-icon",
                ToastType.Warning => "dnet-toast-warning-icon",
                ToastType.Danger => "dnet-toast-danger-icon",
                _ => "dnet-toast-info-icon",
            };
        var closeIcon = !string.IsNullOrWhiteSpace(CloseIconClass) ? CloseIconClass : "dnet-toast-close-icon";
        var styles = new List<string>();
        if (duration is { } d) styles.Add("--_duration:" + d.ToString(System.Globalization.CultureInfo.InvariantCulture) + "ms");
        if (!string.IsNullOrWhiteSpace(ToastTypeColor)) styles.Add("--_accent:" + ToastTypeColor);

        void CancelCountdown()
        {
            countdown?.Cancel();
            countdown?.Dispose();
            countdown = null;
        }

        void Complete()
        {
            if (dismissed) return;
            dismissed = true;
            fallback?.Cancel();
            if (Dismissed is { } done) done();
            else if (reference is not null) toastService?.Close(new OverlayResult { OverlayReferenceId = reference.GetOverlayReferenceId() });
        }

        async void BeginClosing()
        {
            if (state.Peek() == "closing" || dismissed) return;
            Scheduler.Batch(() => state.Value = "closing");
            CancelCountdown();
            fallback?.Cancel();
            fallback = new CancellationTokenSource();
            var token = fallback.Token;
            try
            {
                await Task.Delay(300, token);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            if (alive) Scheduler.Batch(Complete);
        }

        async void StartCountdown()
        {
            if (duration is not > 0 || remaining <= TimeSpan.Zero || state.Peek() == "closing" || dismissed) return;
            CancelCountdown();
            countdown = new CancellationTokenSource();
            var token = countdown.Token;
            stopwatch.Restart();
            try
            {
                await Task.Delay(remaining, token);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            if (alive) BeginClosing();
        }

        void Pause()
        {
            if (countdown is null) return;
            var elapsed = stopwatch.Elapsed;
            remaining = elapsed >= remaining ? TimeSpan.Zero : remaining - elapsed;
            CancelCountdown();
        }

        void ResumeIfNeeded()
        {
            if (!hovered && !focused) StartCountdown();
        }

        OnMount(StartCountdown);
        OnCleanup(() =>
        {
            alive = false;
            CancelCountdown();
            fallback?.Cancel();
            fallback?.Dispose();
        });

        return Div(
            Class(DnetClasses.Join("dnet-toast dnet-toast-container", string.IsNullOrWhiteSpace(ToastClass) ? null : ToastClass)),
            Attr("data-severity", ToastType switch { ToastType.Success => "success", ToastType.Warning => "warning", ToastType.Danger => "error", _ => "info" }),
            Attr("data-state", () => state.Value),
            compact ? Attr("data-compact", "true") : Spread(),
            ShowExcutionTime ? Attr("data-show-execution-time", "true") : Spread(),
            styles.Count > 0 ? Attr("style", string.Join(";", styles)) : Spread(),
            standalone ? Spread(Attr("role", assertive ? "alert" : "status"), Attr("aria-live", assertive ? "assertive" : "polite"), Attr("aria-atomic", "true")) : Spread(),
            hasActions ? Attr("tabindex", "0") : Spread(),
            On("mouseenter", () => { hovered = true; Pause(); }),
            On("mouseleave", () => { hovered = false; ResumeIfNeeded(); }),
            On("focusin", () => { focused = true; Pause(); }),
            On("focusout", () => { focused = false; ResumeIfNeeded(); }),
            OnKeyDown(e => { if (e.Key == "Escape") BeginClosing(); }),
            Span(Class("dnet-toast__icon"), Attr("aria-hidden", "true"),
                Span(Class("dnet-toast-icon " + typeIcon), Attr("unselectable", "on"))),
            Div(Class("dnet-toast__body"),
                string.IsNullOrWhiteSpace(Title) ? Spread() : P(Class("dnet-toast__title"), Text(() => Localize(Title!))),
                ContentChild is not null ? Div(Class("dnet-toast__message"), ContentChild)
                    : string.IsNullOrWhiteSpace(Text) ? Spread() : P(Class("dnet-toast__message"), Text(() => Localize(Text!))),
                hasActions
                    ? Div(Class("dnet-toast__actions"), Spread(actions.ConvertAll(action => (Content)new DnetButton
                    {
                        ButtonType = "button", Size = DnetButtonSize.Small, Variant = DnetButtonVariant.Outlined,
                        Attributes = [Class("dnet-toast__action"),
                            Attr("style", "--dnet-btn-foreground:var(--dnet-toast-action-foreground, currentColor);--dnet-btn-border-color:var(--dnet-toast-action-border-color, currentColor)"),
                            action.Quiet ? Attr("data-quiet", "true") : Spread()],
                        OnClick = async () =>
                        {
                            if (action.OnClick is not null) await action.OnClick();
                            BeginClosing();
                        },
                        ChildContent = new Slot(() => Text(() => Localize(action.Label))),
                    }).ToArray()))
                    : Spread()),
            Html.Button(Type("button"), Class("dnet-toast__close"), OnClick(BeginClosing),
                Attr("aria-label", () => ToastStrings.ResolveCloseLabel(Strings, registeredStrings, localizer)),
                Span(Class("dnet-toast-icon " + closeIcon), Attr("aria-hidden", "true"), Attr("unselectable", "on"))),
            duration is > 0
                // Dnet.Blazor 6.2.1 writes @onanimationend on the bar, but Blazor has no animationend event, so the
                // directive is rendered as a literal attribute and never runs: toasts close on their timer only. The
                // port keeps that observable behaviour (blockers.md, B-10).
                ? Span(Class("dnet-toast__progress"), Attr("aria-hidden", "true"),
                    Span(Class("dnet-toast__progress-bar")))
                : Spread());
    }
}
