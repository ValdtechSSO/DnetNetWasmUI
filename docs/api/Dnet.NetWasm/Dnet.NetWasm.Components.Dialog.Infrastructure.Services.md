# Dnet.NetWasm.Components.Dialog.Infrastructure.Services

Assembly `Dnet.NetWasm`. [Index](../README.md)

## DialogService

```csharp
public sealed class DialogService : IDialogService
```

The default `IDialogService`: a centred, modal overlay that blocks document scroll.

- `public DialogService(IOverlayService overlayService)`: Creates the service over an overlay service.
- `public void Close(OverlayResult overlayDataResult)`: Closes a dialog.
- `public OverlayReference Open(Func<OverlayReference, Content> content, DialogConfig dialogConfig)`: Opens a dialog with the given content. Dnet.Blazor takes a component `Type` and a parameter dictionary; NetWasm has no reflection, so the content is built here: `Open(reference => new MyForm { OnSaved = () => reference.Detach(CloseReason.Ok) }, config)`.
