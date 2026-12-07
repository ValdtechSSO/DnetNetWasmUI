# Dnet.NetWasm.Components.Toast.Infrastructure.Models

Assembly `Dnet.NetWasm`. [Index](../README.md)

## ToastAction

```csharp
public sealed class ToastAction
```

A button in a toast (at most two are shown).

- `public ToastAction()`
- `public string Label { get; set; }`: The label.
- `public Func<Task> OnClick { get; set; }`: Runs before the toast closes.
- `public bool Quiet { get; set; }`: A quieter look.

## ToastConfig

```csharp
public sealed class ToastConfig
```

The options of a toast. Port of Dnet.Blazor's `ToastConfig` (same defaults and spellings).

- `public ToastConfig()`
- `public IReadOnlyList<ToastAction> Actions { get; set; }`: Up to two actions.
- `public string BackdropClass { get; set; }`: Extra backdrop classes.
- `public int? Duration { get; set; }`: Milliseconds before closing; null or ≤ 0 keeps the toast open.
- `public int ExcutionTime { get; set; }`: Seconds before closing (when `ToastConfig.Duration` is not set).
- `public bool HasBackdrop { get; set; }`: Whether a backdrop is shown.
- `public bool HasTransparentBackdrop { get; set; }`: A transparent backdrop.
- `public int Height { get; set; }`: The pane height in px (0: auto).
- `public int Margin { get; set; }`: Kept for API compatibility.
- `public int MaxVisible { get; set; }`: Toasts shown at once per stack; the rest wait.
- `public int? OffsetBottom { get; set; }`: Bottom offset in px.
- `public int? OffsetLeft { get; set; }`: Left offset in px.
- `public int? OffsetRight { get; set; }`: Right offset in px.
- `public int? OffsetTop { get; set; }`: Top offset in px.
- `public string PanelClass { get; set; }`: Extra classes for the stack's pane.
- `public string PanelStyle { get; set; }`: Extra inline style for the stack's pane.
- `public bool ShowExcutionTime { get; set; }`: Kept for API compatibility.
- `public ToastStrings Strings { get; set; }`: Text overrides.
- `public string Text { get; set; }`: The message.
- `public Func<string, string> TextLocalizer { get; set; }`: Translates title, text and action labels with the app's catalog.
- `public string ThemeScope { get; set; }`: The theme the stack keeps.
- `public string Title { get; set; }`: The title.
- `public string ToastClass { get; set; }`: Extra classes for the toast.
- `public string ToastCloseIconClass { get; set; }`: The close icon class.
- `public ToastPostion ToastPostion { get; set; }`: The stack position.
- `public ToastType ToastType { get; set; }`: The severity.
- `public string ToastTypeColor { get; set; }`: An accent colour (`--_accent`).
- `public string ToastTypeIconClass { get; set; }`: The icon class for the severity.
- `public int Width { get; set; }`: The stack width in px.
