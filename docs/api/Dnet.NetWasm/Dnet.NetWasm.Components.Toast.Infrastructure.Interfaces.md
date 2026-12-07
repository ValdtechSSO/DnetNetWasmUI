# Dnet.NetWasm.Components.Toast.Infrastructure.Interfaces

Assembly `Dnet.NetWasm`. [Index](../README.md)

## IToastService

```csharp
public interface IToastService
```

Shows Dnet toasts. Port of Dnet.Blazor's `IToastService`.

- `void Close(OverlayResult overlayDataResult)`: Closes a stack.
- `void Show(ToastConfig toastConfig, Func<OverlayReference, Content> content = null)`: Shows a toast in the stack for its position and theme. Custom content replaces the text; Dnet.Blazor takes a component `Type`, parameters or a `RenderFragment`, here it is built from the stack's overlay reference.
