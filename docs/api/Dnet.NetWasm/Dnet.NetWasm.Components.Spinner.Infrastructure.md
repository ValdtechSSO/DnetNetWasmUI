# Dnet.NetWasm.Components.Spinner.Infrastructure

Assembly `Dnet.NetWasm`. [Index](../README.md)

## ISpinnerService

```csharp
public interface ISpinnerService
```

Counts pending work; a `DnetSpinner` shows while the count is above zero.

- `void Hide()`: Removes one pending operation.
- `void Show()`: Adds one pending operation.
- `void UpdateCounter(int items)`: Adds (positive) or removes (negative) pending operations.
- `event Action<int> OnCounterReceived`: Raised with each counter change (+n or -n).

## SpinnerService

```csharp
public sealed class SpinnerService : ISpinnerService
```

The default `ISpinnerService`; register one per app (`AddDnet` does).

- `public SpinnerService()`
- `public void Hide()`: Removes one pending operation.
- `public void Show()`: Adds one pending operation.
- `public void UpdateCounter(int items)`: Adds (positive) or removes (negative) pending operations.
- `public event Action<int> OnCounterReceived`: Raised with each counter change (+n or -n).
