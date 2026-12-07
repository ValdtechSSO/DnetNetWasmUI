# Dnet.NetWasm.Components.Toast.Infrastructure.Services

Assembly `Dnet.NetWasm`. [Index](../README.md)

## ToastService

```csharp
public sealed class ToastService : IToastService
```

The default `IToastService`: one overlay per position and theme, at most `ToastConfig.MaxVisible` toasts visible, the rest queued.

- `public ToastService(IOverlayService overlayService)`: Creates the service over an overlay service.
- `public void Close(OverlayResult overlayDataResult)`: Closes a stack.
- `public void Show(ToastConfig toastConfig, Func<OverlayReference, Content> content = null)`: Shows a toast in the stack for its position and theme. Custom content replaces the text; Dnet.Blazor takes a component `Type`, parameters or a `RenderFragment`, here it is built from the stack's overlay reference.
