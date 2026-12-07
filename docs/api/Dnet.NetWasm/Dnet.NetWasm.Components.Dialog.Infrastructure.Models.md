# Dnet.NetWasm.Components.Dialog.Infrastructure.Models

Assembly `Dnet.NetWasm`. [Index](../README.md)

## ContentOptions<TItem>

```csharp
public sealed class ContentOptions<TItem>
```

Options passed to dialog content (Dnet.Blazor's `ContentOptions<TItem>`).

- `public ContentOptions()`
- `public TItem Options { get; set; }`: The options.
- `public int OverlayReferenceId { get; set; }`: The overlay id.

## DialogConfig

```csharp
public sealed class DialogConfig
```

The options of a dialog. Port of Dnet.Blazor's `DialogConfig` (same defaults).

- `public DialogConfig()`
- `public string BackdropClass { get; set; }`: Extra classes for the backdrop.
- `public bool CloseOnEscape { get; set; }`: Escape closes the dialog.
- `public string DialogClass { get; set; }`: Extra classes for the dialog container.
- `public bool DisableBackdropClick { get; set; }`: Clicking the backdrop does not close.
- `public bool HasBackdrop { get; set; }`: Whether a backdrop is shown.
- `public bool HasTransparentBackdrop { get; set; }`: A transparent backdrop.
- `public string Height { get; set; }`: Pane height.
- `public string InitialFocusSelector { get; set; }`: The element to focus first.
- `public string MaxHeight { get; set; }`: Pane maximum height.
- `public string MaxWidth { get; set; }`: Pane maximum width.
- `public string MinHeight { get; set; }`: Pane minimum height.
- `public string MinWidth { get; set; }`: Pane minimum width.
- `public int OverlayReferenceId { get; set; }`: The overlay id, once open.
- `public string PanelClass { get; set; }`: Extra classes for the pane.
- `public string PanelStyle { get; set; }`: Extra inline style for the pane.
- `public bool RestoreFocus { get; set; }`: Focus returns to the trigger on close.
- `public Func<string, string> TextLocalizer { get; set; }`: Translates the title with the app's own catalog; read inside a binding, so it follows language changes.
- `public string ThemeScope { get; set; }`: The theme the dialog keeps (`data-dnet-theme` on its host).
- `public string Title { get; set; }`: The title.
- `public bool TrapFocus { get; set; }`: Tab stays inside the dialog.
- `public string Width { get; set; }`: Pane width.
