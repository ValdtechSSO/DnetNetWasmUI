using System;
using System.Threading;
using System.Threading.Tasks;
using Dnet.NetWasm.Components.Spinner.Infrastructure;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Spinner;

/// <summary>
/// A loading spinner driven by <see cref="ISpinnerService"/>: it appears after <see cref="DebounceTime"/>
/// once the service counter is above zero and hides as soon as it returns to zero. Port of Dnet.Blazor's
/// <c>DnetSpinner</c>.
/// </summary>
/// <remarks>
/// Dnet.Blazor renders nothing or two sibling elements; NetWasm.UI components have one root, so the
/// mask and spinner live in a <c>display: contents</c> host that takes no box of its own.
/// </remarks>
public sealed partial class DnetSpinner
{
    /// <summary>Whether the spinner may show at all.</summary>
    public Prop<bool> CanRun { get; set; } = false;

    /// <summary>True to cover the viewport (fixed); false to cover the positioned parent (absolute).</summary>
    public Prop<bool> BindToView { get; set; } = false;

    /// <summary>Whether a mask is displayed behind the spinner.</summary>
    public Prop<bool> ShowMask { get; set; } = false;

    /// <summary>Milliseconds the counter must stay above zero before the spinner appears.</summary>
    public int DebounceTime { get; set; } = 250;

    /// <summary>The service to follow. When null, the app's registered <see cref="ISpinnerService"/>.</summary>
    public ISpinnerService? Service { get; set; }

    private DnetLocalizer localizer = DnetLocalizer.SpanishFallback;
    private readonly Signal<bool> visible = new(false);
    private int counter;
    private bool disposed;
    private CancellationTokenSource? pending;
    private int debounce;

    partial void OnInit()
    {
        localizer = DnetLocalization.Resolve();
        var service = Service ?? Inject<ISpinnerService>();
        debounce = Math.Max(0, DebounceTime);
        service.OnCounterReceived += CounterUpdated;
        OnCleanup(() =>
        {
            disposed = true;
            service.OnCounterReceived -= CounterUpdated;
            CancelPending();
        });
    }

    private void CancelPending()
    {
        pending?.Cancel();
        pending?.Dispose();
        pending = null;
    }

    private async void ShowAfterDelay(CancellationTokenSource cancellation)
    {
        try
        {
            await Task.Delay(debounce, cancellation.Token);
            if (!disposed && counter > 0 && ReferenceEquals(pending, cancellation))
            {
                Scheduler.Batch(() => visible.Value = true);
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            if (ReferenceEquals(pending, cancellation))
            {
                pending = null;
                cancellation.Dispose();
            }
        }
    }

    private void CounterUpdated(int change)
    {
        if (disposed) return;
        counter = Math.Max(0, counter + change);
        if (counter == 0)
        {
            CancelPending();
            Scheduler.Batch(() => visible.Value = false);
            return;
        }

        if (visible.Peek() || pending is not null) return;
        pending = new CancellationTokenSource();
        ShowAfterDelay(pending);
    }

    private string Position() => BindToView.Value ? "fixed" : "absolute";

    private string MaskStyle() =>
        "width: " + (BindToView.Value ? "100vw" : "50%") + "; height: " + (BindToView.Value ? "100vh" : "50%") + "; position: " + Position();

    private string SpinnerStyle() => "top:50%; left: 50%; position: " + Position();

    private string LoadingLabel() => localizer["Common.Loading"];
}
