# Dnet.NetWasm.Components.Toast.Infrastructure.Enums

Assembly `Dnet.NetWasm`. [Index](../README.md)

## ToastPostion

```csharp
public enum ToastPostion
```

Where a toast stack appears (the spelling is Dnet.Blazor's).

- `BottomCenter = 5`: Bottom centre.
- `BottomLeft = 6`: Bottom left.
- `BottomRight = 4`: Bottom right (default).
- `LeftCenter = 7`: Left, vertically centred.
- `RightCenter = 8`: Right, vertically centred.
- `TopCenter = 2`: Top centre.
- `TopLeft = 3`: Top left.
- `TopRight = 1`: Top right.

## ToastType

```csharp
public enum ToastType
```

The severity of a toast.

- `Danger = 4`: Danger (assertive).
- `Information = 2`: Information (polite).
- `Success = 1`: Success (polite).
- `Warning = 3`: Warning (assertive).
