# Dnet.NetWasm.Components.Dialog.Infrastructure.Interfaces

Assembly `Dnet.NetWasm`. [Index](../README.md)

## IDialogService

```csharp
public interface IDialogService
```

Opens Dnet dialogs. Port of Dnet.Blazor's `IDialogService`.

- `void Close(OverlayResult overlayDataResult)`: Closes a dialog.
- `OverlayReference Open(Func<OverlayReference, Content> content, DialogConfig dialogConfig)`: Opens a dialog with the given content. Dnet.Blazor takes a component `Type` and a parameter dictionary; NetWasm has no reflection, so the content is built here: `Open(reference => new MyForm { OnSaved = () => reference.Detach(CloseReason.Ok) }, config)`.
