using System;

namespace Dnet.NetWasm.Components.Spinner.Infrastructure;

/// <summary>The default <see cref="ISpinnerService"/>; register one per app (<c>AddDnet</c> does).</summary>
public sealed class SpinnerService : ISpinnerService
{
    /// <inheritdoc />
    public event Action<int>? OnCounterReceived;

    /// <inheritdoc />
    public void Show() => UpdateCounter(1);

    /// <inheritdoc />
    public void Hide() => UpdateCounter(-1);

    /// <inheritdoc />
    public void UpdateCounter(int items) => OnCounterReceived?.Invoke(items);
}
