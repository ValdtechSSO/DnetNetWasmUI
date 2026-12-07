# Dnet.NetWasm.Components.Dialog

Assembly `Dnet.NetWasm`. [Index](../README.md)

## DnetDialog

```csharp
public sealed class DnetDialog : Component
```

The Dnet dialog frame: title, close icon and content. Port of Dnet.Blazor's `DnetDialog`.

- `public DnetDialog()`
- `public Slot ChildContent { get; set; }`: The dialog content.
- `public string DialogClass { get; set; }`: Extra classes for the container.
- `public OverlayReference Reference { get; set; }`: The overlay that hosts the dialog.
- `public Func<string, string> TextLocalizer { get; set; }`: Translates the title with the app's own catalog.
- `public string Title { get; set; }`: The title.
- `public void CloseDialog()`: Closes the dialog (the close icon does this).
