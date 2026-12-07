using System;

namespace Dnet.NetWasm.Components.Spinner.Infrastructure;

/// <summary>Counts pending work; a <see cref="DnetSpinner"/> shows while the count is above zero.</summary>
public interface ISpinnerService
{
    /// <summary>Raised with each counter change (+n or -n).</summary>
    event Action<int>? OnCounterReceived;

    /// <summary>Adds one pending operation.</summary>
    void Show();

    /// <summary>Removes one pending operation.</summary>
    void Hide();

    /// <summary>Adds (positive) or removes (negative) pending operations.</summary>
    void UpdateCounter(int items);
}
